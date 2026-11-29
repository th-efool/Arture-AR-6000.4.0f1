using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Arture.Procedures
{
    public enum ToastKind { Capturing, Logged, Info, Error }

    public sealed class ActivityItem
    {
        public string Text;
        public bool InProgress;
        public float Time;
    }

    public struct VoiceState
    {
        public bool UserSpeaking;
        public bool AgentSpeaking;
        public bool Thinking;
        public bool Connected;
        public bool MicMuted;
        public float MicLevel; // 0..1
    }

    /// <summary>
    /// Owns the single procedure run. Every mutation (UI button or AI tool) goes through one async gate,
    /// so commands apply strictly in order and a duplicate "next" (tap + voice) cannot double-advance.
    /// Responsibilities: AI tools, persistence, step highlight (pinned focus), narration, reconnect recap,
    /// transcript capture, activity feed, POV capture and upload kick-off. Views only read state and call commands.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class ProcedureController : MonoBehaviour
    {
        public const string KnowledgeSourceId = "procedures";
        private const string LoggingPrefKey = "arture.procedure.screenshotLogging";
        private const float NarrationDelay = 0.6f;
        private const float NarrationMaxWait = 10f;

        public static ProcedureController Instance { get; private set; }

        [Tooltip("Auto = spatial panels when an XR head-mounted display is running, mobile HUD otherwise.")]
        [SerializeField] private ProcedureLayoutMode layoutMode = ProcedureLayoutMode.Auto;

        public ProcedureSession Session { get; } = new ProcedureSession();
        public ProcedureRunLog Run => Session.Run;
        public ProcedureRunStore Store => _store;
        public bool IsBusy => _busyDepth > 0;
        public ProcedureLayoutMode LayoutMode => layoutMode;

        /// <summary>Raised after the change was persisted and the step focus updated.</summary>
        public event Action<ProcedureChange> Changed;
        public event Action<bool> BusyChanged;
        public event Action<ActivityItem> ActivityAdded;
        public event Action<ToastKind, string> ToastRequested;
        public event Action<string, string> UploadStateChanged;

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly List<ActivityItem> _activity = new List<ActivityItem>();
        private ProcedureRunStore _store;
        private PovCaptureService _capture;
        private ProcedureRunUploader _uploader;
        private ProcedureLibrary _library;
        private ProcedureLibrarySync _librarySync;
        private RealtimeConversationManager _manager;
        private RagConversationBridge _rag;
        private ProcedureHud _hud;
        private int _busyDepth;
        private bool _userSpeaking;
        private bool _wasSessionReady;
        private bool _lastStartWasResume;
        private string _pendingNarration;
        private float _narrationDueAt;
        private float _narrationExpiresAt;
        private string _appliedFocusKey;
        private float _nextFocusCheckAt;
        private bool _transcriptDirty;
        private float _nextTranscriptSaveAt;

        public IReadOnlyList<ActivityItem> Activity => _activity;

        /// <summary>Stored standard procedures for this asset (offline cache of the backend library), in display order.</summary>
        public IReadOnlyList<LibraryProcedure> LibraryProcedures => _library != null ? _library.Procedures : (IReadOnlyList<LibraryProcedure>)Array.Empty<LibraryProcedure>();

        /// <summary>Raised after the stored procedure library changed (synced from the backend).</summary>
        public event Action LibraryChanged;

        // ================================================================== lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            _store = new ProcedureRunStore(Path.Combine(Application.persistentDataPath, "procedure_runs"));
            _capture = PovCaptureService.Ensure(gameObject);
            _uploader = gameObject.GetComponent<ProcedureRunUploader>();
            if (_uploader == null) _uploader = gameObject.AddComponent<ProcedureRunUploader>(); // no '??': Unity fake-null
            _uploader.Initialize(_store, ResolveConfig, id => Run != null && Run.runId == id ? Run : null, SaveRun);
            _uploader.UploadStateChanged += (id, state) => UploadStateChanged?.Invoke(id, state);

            _library = new ProcedureLibrary(Path.Combine(Application.persistentDataPath, "procedure_library.json"));
            _library.Load();
            _librarySync = gameObject.GetComponent<ProcedureLibrarySync>();
            if (_librarySync == null) _librarySync = gameObject.AddComponent<ProcedureLibrarySync>(); // no '??': Unity fake-null
            _librarySync.Initialize(_library, ResolveConfig);
            _librarySync.LibraryChanged += OnLibraryChanged;
            Session.Changed += OnSessionChanged;

            RegisterTools();
            ConvoAIMicPermissionStarter.RegisterInstructionProvider(BuildInstructionBlock);
            _hud = ProcedureHud.Create(this);
        }

        private void Start()
        {
            BindConversation();
            var now = DateTime.UtcNow;
            _store.Housekeep(now);
            var resumable = _store.FindResumable(now);
            if (resumable != null) Session.OfferResume(resumable, now);
            _uploader.Kick();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            Session.Changed -= OnSessionChanged;
            if (_librarySync != null) _librarySync.LibraryChanged -= OnLibraryChanged;
            ConvoAIMicPermissionStarter.UnregisterInstructionProvider(BuildInstructionBlock);
            foreach (var spec in ProcedurePrompt.AllSpecs()) AgentToolRegistry.Unregister(spec.Value<string>("name"));
            UnbindConversation();
            if (Run != null && Session.IsActive) SaveRun(Run);
            ClearFocus();
            if (_hud != null) Destroy(_hud.gameObject);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && Run != null) SaveRun(Run);
        }

        public void SetLayoutMode(ProcedureLayoutMode mode)
        {
            layoutMode = mode;
            if (_hud != null) _hud.Rebuild();
        }

        private void Update()
        {
            if (_manager == null) BindConversation();
            PumpNarration();
            DetectReconnect();

            if (Session.State == ProcedureState.Running && Time.unscaledTime >= _nextFocusCheckAt)
            {
                _nextFocusCheckAt = Time.unscaledTime + 1f;
                ApplyStepFocus(false); // picks up a machine placed (or re-placed) after the step began
            }

            if (_transcriptDirty && Time.unscaledTime >= _nextTranscriptSaveAt)
            {
                _transcriptDirty = false;
                _nextTranscriptSaveAt = Time.unscaledTime + 5f;
                if (Run != null) SaveRun(Run);
            }
        }

        // ================================================================== public commands (UI + tools)

        public Task<JObject> ProposeAsync(JObject args) => Exclusive(() =>
        {
            CancelNarration();
            var machine = ResolveMachine();
            if (!ProcedurePlanParser.TryParse(args, n => machine != null ? machine.ResolveComponentIdentifier(n) : null, out var plan, out var error, out var warnings))
                return Fail("invalid_plan", error);

            var profile = machine != null ? machine.GetComponent<MachineProfile>() : null;
            if (string.IsNullOrEmpty(plan.machineName)) plan.machineName = profile != null ? profile.Name : string.Empty;
            plan.assetCode = profile != null && !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID : ResolveConfig()?.assetCode;

            var result = Session.Propose(plan, BuildOperator(), PlayerPrefs.GetInt(LoggingPrefKey, 1) == 1, DateTime.UtcNow, CommandOrigin.Voice);
            if (!result.Ok) return FailWithState(result);

            var json = Ok("awaiting_start");
            json["title"] = plan.title;
            json["steps"] = plan.steps.Count;
            json["estimate"] = EstimateText(plan);
            if (warnings.Count > 0) json["warnings"] = new JArray(warnings);
            return json;
        });

        /// <summary>
        /// Opens the pre-start card for a stored library procedure (by procedureKey, or by title as a fallback).
        /// Same gate, validation and one-run-at-a-time rule as <see cref="ProposeAsync"/>; usable from UI or the AI tool.
        /// </summary>
        public Task<JObject> ProposeFromLibraryAsync(string procedureKeyOrTitle, CommandOrigin origin) => Exclusive(() =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            var stored = _library?.Find(procedureKeyOrTitle);
            if (stored == null)
            {
                var missing = Fail("not_found", $"No stored procedure matches '{procedureKeyOrTitle}'. Use Procedure_Propose with manual-grounded steps instead.");
                missing["available"] = new JArray(LibraryProcedures.Select(p => p.procedureKey));
                return missing;
            }

            var machine = ResolveMachine();
            if (!ProcedureLibrary.TryBuildPlan(stored, n => machine != null ? machine.ResolveComponentIdentifier(n) : null, out var plan, out var error, out var warnings))
                return Fail("invalid_plan", error);

            var profile = machine != null ? machine.GetComponent<MachineProfile>() : null;
            if (profile != null && !string.IsNullOrEmpty(profile.Name)) plan.machineName = profile.Name;
            if (string.IsNullOrEmpty(plan.assetCode))
                plan.assetCode = profile != null && !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID : ResolveConfig()?.assetCode;

            var result = Session.Propose(plan, BuildOperator(), PlayerPrefs.GetInt(LoggingPrefKey, 1) == 1, DateTime.UtcNow, origin);
            if (!result.Ok) return FailWithState(result);

            var json = Ok("awaiting_start");
            json["source"] = "stored_procedure";
            json["procedure_key"] = stored.procedureKey;
            json["title"] = plan.title;
            json["steps"] = plan.steps.Count;
            json["estimate"] = EstimateText(plan);
            if (stored.tools.Count > 0) json["tools"] = new JArray(stored.tools);
            if (warnings.Count > 0) json["warnings"] = new JArray(warnings);
            return json;
        });

        public Task<JObject> StartAsync(CommandOrigin origin) => Exclusive(() =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            _lastStartWasResume = Run != null && Run.resumable;
            var r = Session.Start(DateTime.UtcNow, origin);
            return r.Ok ? StepPayload(r.Code) : FailWithState(r);
        });

        /// <param name="stepOneBased">Step the caller believes is current (1-based); 0 = whatever is current.</param>
        public Task<JObject> CompleteStepAsync(CommandOrigin origin, int stepOneBased, bool captureLog, string note) => ExclusiveAsync(async () =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            if (Session.State != ProcedureState.Running) return FailWithState(CommandResult.Fail("not_running", "No procedure is running."));

            int expected = stepOneBased > 0 ? stepOneBased - 1 : Run.currentStep;
            if (expected != Run.currentStep)
                return FailWithState(CommandResult.Fail("step_mismatch", $"Step {stepOneBased} is not current; nothing changed."));

            string mediaId = null;
            if (captureLog && Run.screenshotLogging)
            {
                var snap = await CaptureSnapshotAsync("step_log", Run.CurrentDef?.title);
                mediaId = snap?.mediaId;
                if (Session.State != ProcedureState.Running || Run.currentStep != expected)
                    return FailWithState(CommandResult.Fail("state_changed", "The procedure changed while the snapshot was taken."));
            }

            var r = Session.CompleteCurrent(expected, note, mediaId, DateTime.UtcNow, origin);
            if (!r.Ok) return FailWithState(r);
            ToastRequested?.Invoke(ToastKind.Logged, mediaId != null ? $"Step {expected + 1} logged with snapshot" : $"Step {expected + 1} done");
            return r.Code == "completed" ? SummaryPayload() : StepPayload(r.Code);
        });

        public Task<JObject> GoToStepAsync(CommandOrigin origin, int stepOneBased) => Exclusive(() =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            var r = Session.GoTo(stepOneBased - 1, DateTime.UtcNow, origin);
            return r.Ok ? StepPayload(r.Code) : FailWithState(r);
        });

        public Task<JObject> CancelAsync(CommandOrigin origin, string reason) => Exclusive(() =>
        {
            if (origin == CommandOrigin.Voice) CancelNarration();
            var r = Session.Cancel(reason, DateTime.UtcNow, origin);
            if (!r.Ok) return FailWithState(r);
            return r.Code == "cancelled" ? SummaryPayload() : Ok(r.Code);
        });

        public Task<JObject> AddNoteAsync(CommandOrigin origin, string note) => Exclusive(() =>
        {
            var r = Session.AddNote(note, DateTime.UtcNow, origin);
            if (!r.Ok) return FailWithState(r);
            ToastRequested?.Invoke(ToastKind.Logged, "Note added to step " + (Run.currentStep + 1));
            PushActivity("Note saved", false);
            return Ok("noted");
        });

        public Task<JObject> SetTitleAsync(CommandOrigin origin, string title) => Exclusive(() =>
        {
            var r = Session.SetTitle(title, DateTime.UtcNow, origin);
            return r.Ok ? Ok(r.Code) : FailWithState(r);
        });

        public Task<JObject> SetScreenshotLoggingAsync(CommandOrigin origin, bool enabled) => Exclusive(() =>
        {
            var r = Session.SetScreenshotLogging(enabled, DateTime.UtcNow, origin);
            if (r.Ok) PlayerPrefs.SetInt(LoggingPrefKey, enabled ? 1 : 0);
            return r.Ok ? Ok(r.Code) : FailWithState(r);
        });

        public Task<JObject> CloseSummaryAsync(CommandOrigin origin) => Exclusive(() =>
        {
            var r = Session.CloseSummary(DateTime.UtcNow, origin);
            return r.Ok ? Ok("closed") : FailWithState(r);
        });

        /// <summary>Tool: capture the worker's view and attach it to the conversation (also logged when a run with logging is active).</summary>
        public Task<JObject> CaptureForQueryAsync(string question) => ExclusiveAsync(async () =>
        {
            PushActivity("Capturing POV snapshot…", true);
            bool logIt = Session.State == ProcedureState.Running && Run.screenshotLogging;
            SnapshotResult snap = logIt ? await CaptureSnapshotAsync("query", question) : null;
            PovFrame frame = snap != null ? snap.frame : await CaptureFrameAsync("Capturing POV snapshot for AI");
            if (frame == null)
            {
                PushActivity("Snapshot failed", false);
                return Fail("camera_unavailable", "The view could not be captured. Answer without the image and say so.");
            }

            bool attached = _manager != null && await _manager.SendUserImageAsync(frame.ToDataUrl(), true);
            PushActivity(attached ? "Snapshot sent to AI" : "Snapshot not sent", false);
            var json = Ok(attached ? "attached" : "not_attached");
            json["attached"] = attached;
            json["logged"] = snap != null;
            json["note"] = attached
                ? "The user's current view is attached as the latest image. Answer the question from it."
                : "The image could not be sent (not connected). Answer without it and say so.";
            return json;
        });

        public JObject GetStateJson()
        {
            var run = Run;
            var json = new JObject { ["ok"] = true, ["state"] = Session.State.ToString() };
            if (run == null || Session.State == ProcedureState.Idle) return json;
            json["title"] = run.title;
            json["step"] = run.currentStep + 1;
            json["total"] = run.StepCount;
            json["snapshot_logging"] = run.screenshotLogging;
            json["outcome"] = run.outcome.ToString();
            var steps = new JArray();
            for (int i = 0; i < run.StepCount; i++)
            {
                var def = run.plan.steps[i];
                var rec = run.steps[i];
                steps.Add(new JObject
                {
                    ["step"] = i + 1,
                    ["title"] = def.title,
                    ["component"] = def.component,
                    ["status"] = rec.status.ToString(),
                    ["notes"] = new JArray(rec.notes)
                });
            }
            json["steps"] = steps;
            return json;
        }

        public VoiceState GetVoiceState()
        {
            var starter = ConvoAIMicPermissionStarter.Instance;
            return new VoiceState
            {
                Connected = _manager != null && _manager.IsSessionReady,
                AgentSpeaking = _manager != null && _manager.IsAgentSpeaking,
                Thinking = _manager != null && (_manager.IsResponseActive || _manager.HasToolsInFlight) && !_manager.IsAgentSpeaking,
                UserSpeaking = _userSpeaking || (starter != null && starter.IsListening),
                MicMuted = starter != null && starter.IsMicMuted,
                MicLevel = starter != null ? Mathf.Clamp01(starter.CurrentMicRms * 18f) : 0f
            };
        }

        /// <summary>Elapsed run time (excludes nothing; wall clock since start).</summary>
        public TimeSpan Elapsed
        {
            get
            {
                var run = Run;
                if (run?.startedAtUtc == null) return TimeSpan.Zero;
                var end = run.endedAtUtc ?? DateTime.UtcNow;
                return end - run.startedAtUtc.Value;
            }
        }

        public static string EstimateText(ProcedurePlan plan)
        {
            if (plan == null) return string.Empty;
            return plan.estimatedMinutesMin == plan.estimatedMinutesMax
                ? $"{plan.estimatedMinutesMin} min"
                : $"{plan.estimatedMinutesMin}–{plan.estimatedMinutesMax} min";
        }

        // ================================================================== state change pipeline

        private void OnSessionChanged(ProcedureChange change)
        {
            var run = Run;
            if (change.Kind == ProcedureChangeKind.Discarded && run != null && run.startedAtUtc == null) _store.Delete(run.runId);
            else if (run != null) SaveRun(run);

            switch (Session.State)
            {
                case ProcedureState.Running: ApplyStepFocus(change.Kind == ProcedureChangeKind.Started || change.Kind == ProcedureChangeKind.StepChanged); break;
                default: ClearFocus(); break;
            }

            if (change.Kind != ProcedureChangeKind.LogChanged) ConvoAIMicPermissionStarter.RequestSessionRefresh();

            switch (change.Kind)
            {
                case ProcedureChangeKind.Proposed:
                    PushActivity(run.resumable ? "Interrupted procedure found" : "Procedure loaded", false);
                    break;
                case ProcedureChangeKind.Started:
                    PushActivity(_lastStartWasResume ? "Procedure resumed" : "Procedure started", false);
                    if (change.Origin == CommandOrigin.Ui) ScheduleNarration(ProcedurePrompt.BuildStepNarrationRequest(run, true, _lastStartWasResume));
                    break;
                case ProcedureChangeKind.StepChanged:
                    if (change.Origin == CommandOrigin.Ui) ScheduleNarration(ProcedurePrompt.BuildStepNarrationRequest(run, false, false));
                    break;
                case ProcedureChangeKind.Finished:
                    PushActivity(run.outcome == ProcedureOutcome.Completed ? "Procedure completed" : "Procedure ended", false);
                    WriteKnowledgeRecord(run);
                    _uploader.Kick();
                    if (change.Origin == CommandOrigin.Ui)
                        ScheduleNarration($"[Procedure] The technician {(run.outcome == ProcedureOutcome.Completed ? "completed" : "ended")} '{run.title}' using the on-screen controls ({run.CountSteps(StepStatus.Done)} of {run.StepCount} steps done). Acknowledge in one short sentence. Do not call any procedure tool.");
                    break;
                case ProcedureChangeKind.Discarded:
                    if (run.outcome == ProcedureOutcome.Abandoned) { WriteKnowledgeRecord(run); _uploader.Kick(); }
                    if (change.Origin == CommandOrigin.Ui)
                        SendSilentContext($"[Procedure] The technician dismissed '{run.title}' without starting it.");
                    break;
            }

            Changed?.Invoke(change);
        }

        private void SaveRun(ProcedureRunLog run)
        {
            try { _store.Save(run); }
            catch (Exception ex) { Debug.LogWarning($"[Procedure] Could not save run: {ex.Message}"); }
        }

        // ================================================================== step focus

        private void ApplyStepFocus(bool force)
        {
            var run = Run;
            var def = run?.CurrentDef;
            if (def == null) return;
            string key = run.runId + ":" + run.currentStep;
            if (!force && key == _appliedFocusKey) return;

            var machine = ResolveMachine();
            if (machine == null) { _appliedFocusKey = null; return; }

            string header = $"Step {run.currentStep + 1}/{run.StepCount} · {def.title}";
            string body = string.IsNullOrEmpty(def.caution) ? def.instruction : $"{def.instruction}\n<b>Caution:</b> {def.caution}";
            var result = machine.SetPinnedFocus(def.component, header, body, ProcedurePlanParser.VisualToMessageType(def.visual), def.direction);
            _appliedFocusKey = key;
            if (!string.IsNullOrEmpty(def.component))
                PushActivity($"Highlighting {Humanize(def.component)}", result != null && !result.Value<bool>("ok"));
        }

        private void ClearFocus()
        {
            _appliedFocusKey = null;
            var machine = ResolveMachine();
            if (machine != null) machine.ClearPinnedFocus();
        }

        // ================================================================== capture

        private sealed class SnapshotResult
        {
            public string mediaId;
            public PovFrame frame;
        }

        private async Task<PovFrame> CaptureFrameAsync(string toast)
        {
            SetBusy(true);
            ToastRequested?.Invoke(ToastKind.Capturing, toast);
            try { return await _capture.CaptureAsync(); }
            finally { SetBusy(false); }
        }

        private async Task<SnapshotResult> CaptureSnapshotAsync(string kind, string caption)
        {
            var frame = await CaptureFrameAsync(kind == "query" ? "Capturing POV snapshot for AI" : "Logging step snapshot");
            if (frame == null || Run == null)
            {
                ToastRequested?.Invoke(ToastKind.Error, "Snapshot unavailable");
                return null;
            }

            string mediaId = Guid.NewGuid().ToString("N");
            string runId = Run.runId;
            string fileName = mediaId + ".jpg";
            try
            {
                await Task.Run(() => _store.SaveMedia(runId, fileName, frame.Jpeg));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Procedure] Could not store snapshot: {ex.Message}");
                ToastRequested?.Invoke(ToastKind.Error, "Snapshot could not be saved");
                return new SnapshotResult { frame = frame };
            }

            var record = new SnapshotRecord
            {
                mediaId = mediaId,
                kind = kind,
                capturedAtUtc = frame.CapturedAtUtc,
                fileName = fileName,
                width = frame.Width,
                height = frame.Height,
                caption = caption
            };
            var r = Session.AddSnapshot(record, DateTime.UtcNow, CommandOrigin.System);
            return new SnapshotResult { mediaId = r.Ok ? mediaId : null, frame = frame };
        }

        private void SetBusy(bool busy)
        {
            bool before = _busyDepth > 0;
            _busyDepth = Mathf.Max(0, _busyDepth + (busy ? 1 : -1));
            bool after = _busyDepth > 0;
            if (before != after) BusyChanged?.Invoke(after);
        }

        // ================================================================== narration & context

        private void ScheduleNarration(string text)
        {
            _pendingNarration = text; // newest wins: rapid taps narrate only the final step
            _narrationDueAt = Time.unscaledTime + NarrationDelay;
            _narrationExpiresAt = Time.unscaledTime + NarrationMaxWait;
        }

        private void CancelNarration() => _pendingNarration = null;

        private void PumpNarration()
        {
            if (_pendingNarration == null) return;
            if (Time.unscaledTime > _narrationExpiresAt) { _pendingNarration = null; return; }
            if (Time.unscaledTime < _narrationDueAt || _manager == null || !_manager.IsSessionReady || _manager.HasToolsInFlight) return;
            string text = _pendingNarration;
            _pendingNarration = null;
            _ = _manager.SendContextAsync(text, true, true);
        }

        private void SendSilentContext(string text)
        {
            if (_manager != null && _manager.IsSessionReady) _ = _manager.SendContextAsync(text, false, false);
        }

        private void DetectReconnect()
        {
            bool ready = _manager != null && _manager.IsSessionReady;
            if (ready && !_wasSessionReady && Run != null && Session.IsActive && Run.startedAtUtc != null)
                SendSilentContext(ProcedurePrompt.BuildRecap(Run));
            _wasSessionReady = ready;
        }

        /// <summary>
        /// Stored procedures for the assistant and the UI. Always answers: the list, or why it is empty. Optionally shows a card
        /// (works during a running procedure; it is a read-only side panel).
        /// </summary>
        public JObject ListStoredJson(bool show)
        {
            var list = LibraryProcedures;
            string outcome = _librarySync != null ? _librarySync.LastOutcome : "pending";
            var items = new JArray(list.Select(p => new JObject
            {
                ["procedure_key"] = p.procedureKey,
                ["title"] = p.Title,
                ["steps"] = p.StepCount,
                ["minutes"] = p.MinutesMax > 0 ? $"{p.MinutesMin}-{p.MinutesMax}" : "",
                ["category"] = p.category ?? "",
                ["summary"] = p.summary ?? ""
            }));

            string hint = null;
            if (list.Count == 0)
            {
                hint = outcome == "not_configured" ? "No stored procedures: the plant backend (URL, ingest key or asset code) is not configured on this device."
                     : outcome != null && outcome.StartsWith("failed", StringComparison.Ordinal) ? "No stored procedures yet: the last sync failed (" + outcome.Substring(Math.Min(outcome.Length, 8)) + ")."
                     : outcome == "pending" ? "No stored procedures yet: the first sync has not finished."
                     : "The plant system has no approved procedures for this machine yet.";
                hint += " You can still build one from the manual with Procedure_Propose.";
            }

            if (show) ShowStoredCard(list, hint);

            var json = Ok(list.Count == 0 ? "empty" : "listed");
            json["count"] = list.Count;
            json["procedures"] = items;
            json["sync"] = outcome;
            if (_librarySync?.LastSuccessUtc != null) json["last_synced_utc"] = _librarySync.LastSuccessUtc.Value.ToString("o");
            if (hint != null) json["hint"] = hint;
            json["procedure_open"] = Session.State != ProcedureState.Idle;
            return json;
        }

        private void ShowStoredCard(IReadOnlyList<LibraryProcedure> list, string hint)
        {
            try
            {
                var presenter = Arture.Spatial.SpatialPresenter.GetOrCreate();
                var body = new System.Text.StringBuilder();
                if (list.Count == 0) body.Append(hint);
                else
                    foreach (var p in list.Take(8))
                    {
                        if (body.Length > 0) body.Append('\n');
                        body.Append("• ").Append(p.Title).Append(" — ").Append(p.StepCount).Append(" steps");
                        if (p.MinutesMax > 0) body.Append(" · ").Append(p.MinutesMin).Append('–').Append(p.MinutesMax).Append(" min");
                    }
                presenter.ShowText(new Arture.Spatial.TextSpec
                {
                    Channel = Arture.Spatial.SpatialChannels.Notes,
                    Title = list.Count == 0 ? "No stored procedures" : "Available procedures",
                    Body = body.ToString(),
                    Footer = list.Count > 8 ? $"{list.Count - 8} more · say a name to open one" : list.Count > 0 ? "Say a name to open one" : null,
                    Tone = list.Count == 0 ? Arture.Spatial.Tone.Notice : Arture.Spatial.Tone.Info,
                    ChipText = "Procedures",
                    Intent = Arture.Spatial.PlacementIntent.Reading,
                    Seconds = 60
                });
            }
            catch (Exception ex) { Debug.LogWarning("[Procedure] Could not show the procedure list card: " + ex.Message); }
        }

        private string BuildInstructionBlock()
        {
            // The stored list only matters while no procedure is open; keep the instructions short otherwise.
            string library = Session.State == ProcedureState.Idle && _library != null ? _library.BuildPromptList() : string.Empty;
            return ProcedurePrompt.Rules + library + ProcedurePrompt.BuildStateBlock(Session.State == ProcedureState.Idle ? null : Run);
        }

        private void OnLibraryChanged()
        {
            if (Session.State == ProcedureState.Idle) ConvoAIMicPermissionStarter.RequestSessionRefresh();
            PushActivity($"{LibraryProcedures.Count} stored procedures available", false);
            LibraryChanged?.Invoke();
        }

        // ================================================================== conversation wiring

        private void BindConversation()
        {
            if (_manager != null) return;
            _manager = FindAnyObjectByType<RealtimeConversationManager>();
            if (_manager == null) return;
            _manager.onUserTranscript.AddListener(OnUserTranscript);
            _manager.onUserSpeaking.AddListener(OnUserSpeaking);
            _manager.AgentItemFinished += OnAgentItemFinished;
            _manager.ToolCallCompleted += OnToolCallCompleted;

            _rag = FindAnyObjectByType<RagConversationBridge>();
            if (_rag != null) _rag.onRagQueryStarted.AddListener(OnRagQueryStarted);
        }

        private void UnbindConversation()
        {
            if (_manager != null)
            {
                _manager.onUserTranscript.RemoveListener(OnUserTranscript);
                _manager.onUserSpeaking.RemoveListener(OnUserSpeaking);
                _manager.AgentItemFinished -= OnAgentItemFinished;
                _manager.ToolCallCompleted -= OnToolCallCompleted;
            }
            if (_rag != null) _rag.onRagQueryStarted.RemoveListener(OnRagQueryStarted);
            _manager = null;
            _rag = null;
        }

        private void OnUserSpeaking(bool speaking) => _userSpeaking = speaking;

        private void OnUserTranscript(string text)
        {
            Session.AddTranscript("user", text, DateTime.UtcNow);
            _transcriptDirty = Session.State == ProcedureState.Running;
        }

        private void OnAgentItemFinished(string itemId, string text, bool incomplete)
        {
            Session.AddTranscript("assistant", incomplete ? text + " [interrupted]" : text, DateTime.UtcNow);
            _transcriptDirty = Session.State == ProcedureState.Running;
        }

        private void OnRagQueryStarted(string query) => PushActivity("Searching manual…", true);

        private void OnToolCallCompleted(string callId, string toolName, string argsJson, string resultJson)
        {
            string label;
            switch (toolName)
            {
                case "search_knowledge_base": label = "Manual consulted"; break;
                case "Machine_GetComponents": label = "Machine identified"; break;
                case "Machine_ShowAnswer": label = "Answer shown on machine"; break;
                case "Machine_ShowMessage": label = "Card shown"; break;
                case "Machine_Highlight": label = "Parts highlighted"; break;
                case "Spatial_Compose": label = "Visual answer shown"; break;
                case "Spatial_ShowText": case "Spatial_ShowImage": case "Spatial_ShowSymbol": label = "Shown on screen"; break;
                case "Spatial_OpenWeb": label = "Web page requested"; break;
                case "Procedure_ListStored": label = "Procedures listed"; break;
                case "save_field_note": label = "Note saved"; break;
                default: return; // procedure tools report their own activity
            }
            PushActivity(label, false);
        }

        public void PushActivity(string text, bool inProgress)
        {
            // An in-progress item is replaced by the next item instead of stacking.
            if (_activity.Count > 0 && _activity[_activity.Count - 1].InProgress) _activity.RemoveAt(_activity.Count - 1);
            var item = new ActivityItem { Text = text, InProgress = inProgress, Time = Time.unscaledTime };
            _activity.Add(item);
            if (_activity.Count > 12) _activity.RemoveAt(0);
            ActivityAdded?.Invoke(item);
        }

        // ================================================================== AI tools

        private void RegisterTools()
        {
            var specs = new Dictionary<string, JObject>();
            foreach (var spec in ProcedurePrompt.AllSpecs()) specs[spec.Value<string>("name")] = spec;

            Register(specs, ProcedurePrompt.ToolPropose, args => Instance != null ? Instance.ProposeAsync(args) : Unavailable());
            Register(specs, ProcedurePrompt.ToolProposeStored, args => Instance != null ? Instance.ProposeFromLibraryAsync(args?.Value<string>("procedure_key"), CommandOrigin.Voice) : Unavailable());
            Register(specs, ProcedurePrompt.ToolStart, args => Instance != null ? Instance.StartAsync(CommandOrigin.Voice) : Unavailable());
            Register(specs, ProcedurePrompt.ToolCompleteStep, args => Instance != null
                ? Instance.CompleteStepAsync(CommandOrigin.Voice, ReadInt(args, "step"), args?["capture_log"]?.Type == JTokenType.Boolean ? (bool)args["capture_log"] : true, args?.Value<string>("note"))
                : Unavailable());
            Register(specs, ProcedurePrompt.ToolGoToStep, args => Instance != null ? Instance.GoToStepAsync(CommandOrigin.Voice, ReadInt(args, "step")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolCancel, args => Instance != null ? Instance.CancelAsync(CommandOrigin.Voice, args?.Value<string>("reason")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolAddNote, args => Instance != null ? Instance.AddNoteAsync(CommandOrigin.Voice, args?.Value<string>("note")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolSetTitle, args => Instance != null ? Instance.SetTitleAsync(CommandOrigin.Voice, args?.Value<string>("title")) : Unavailable());
            Register(specs, ProcedurePrompt.ToolGetState, args => Task.FromResult(Instance != null ? Instance.GetStateJson() : new JObject { ["ok"] = false, ["error"] = "unavailable" }));
            Register(specs, ProcedurePrompt.ToolListStored, args => Task.FromResult(Instance != null ? Instance.ListStoredJson(args?["show"]?.Type != JTokenType.Boolean || (bool)args["show"]) : new JObject { ["ok"] = false, ["error"] = "unavailable" }));
            Register(specs, ProcedurePrompt.ToolCapture, args => Instance != null ? Instance.CaptureForQueryAsync(args?.Value<string>("question")) : Unavailable());
        }

        private static void Register(Dictionary<string, JObject> specs, string name, AgentToolRegistry.ToolHandler handler)
        {
            AgentToolRegistry.Register(name, handler, specs[name]);
        }

        private static Task<JObject> Unavailable() => Task.FromResult(new JObject { ["ok"] = false, ["error"] = "Procedure mode is unavailable in this scene." });

        private static int ReadInt(JObject args, string key)
        {
            var t = args?[key];
            if (t == null) return 0;
            if (t.Type == JTokenType.Integer) return (int)t;
            if (t.Type == JTokenType.Float) return (int)Math.Round((double)t);
            return int.TryParse(t.ToString(), out int v) ? v : 0;
        }

        // ================================================================== gate & payloads

        private Task<JObject> Exclusive(Func<JObject> body) => ExclusiveAsync(() => Task.FromResult(body()));

        private async Task<JObject> ExclusiveAsync(Func<Task<JObject>> body)
        {
            await _gate.WaitAsync();
            try
            {
                if (this == null) return Fail("unavailable", "Procedure controller was destroyed.");
                return await body();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Procedure] Command failed: {ex}");
                return Fail("error", ex.Message);
            }
            finally
            {
                _gate.Release();
            }
        }

        private JObject StepPayload(string status)
        {
            var run = Run;
            var def = run.CurrentDef;
            var json = Ok(status);
            json["step"] = run.currentStep + 1;
            json["total"] = run.StepCount;
            json["title"] = def?.title;
            json["instruction"] = def?.instruction;
            json["component"] = def?.component;
            if (!string.IsNullOrEmpty(def?.caution)) json["caution"] = def.caution;
            json["snapshot_logging"] = run.screenshotLogging;
            return json;
        }

        private JObject SummaryPayload()
        {
            var run = Run;
            var json = Ok(run.outcome == ProcedureOutcome.Completed ? "completed" : "cancelled");
            json["done"] = run.CountSteps(StepStatus.Done);
            json["skipped"] = run.CountSteps(StepStatus.Skipped);
            json["total"] = run.StepCount;
            json["snapshots"] = run.snapshots.Count;
            json["notes"] = run.CountNotes();
            return json;
        }

        private JObject FailWithState(CommandResult r)
        {
            var json = Fail(r.Code, r.Message);
            json["procedure"] = GetStateJson();
            return json;
        }

        private static JObject Ok(string status) => new JObject { ["ok"] = true, ["status"] = status };
        private static JObject Fail(string code, string message) => new JObject { ["ok"] = false, ["status"] = code, ["error"] = message ?? code };

        // ================================================================== resolution helpers

        private MachineInteraction ResolveMachine() => FindAnyObjectByType<MachineInteraction>();

        private OpenAIConfig ResolveConfig()
        {
            if (_manager != null && _manager.Config != null) return _manager.Config;
            return Resources.Load<OpenAIConfig>("OpenAIConfig");
        }

        private OperatorInfo BuildOperator()
        {
            var cfg = ResolveConfig();
            string name = _manager != null && !string.IsNullOrWhiteSpace(_manager.WorkerName) && _manager.WorkerName != "Unassigned"
                ? _manager.WorkerName
                : cfg?.workerName;
            return new OperatorInfo
            {
                name = string.IsNullOrWhiteSpace(name) ? "Technician" : name.Trim(),
                phone = cfg?.workerPhone,
                corporationCode = cfg?.corporationCode,
                corporationName = cfg?.corporationName,
                factoryCode = cfg?.factoryCode,
                factoryName = cfg?.factoryName,
                taskType = cfg?.defaultTaskType
            };
        }

        private void WriteKnowledgeRecord(ProcedureRunLog run)
        {
            RagConversationBridge bridge = _rag;
            if (bridge == null) bridge = FindAnyObjectByType<RagConversationBridge>();
            if (bridge == null || bridge.LocalCache == null) return;

            var sb = new System.Text.StringBuilder();
            sb.Append($"Procedure '{run.title}' on {run.plan.assetCode ?? run.plan.machineName} by {run.operatorInfo?.name}, ");
            sb.Append($"{run.outcome.ToString().ToLowerInvariant()} {run.endedAtUtc?.ToLocalTime():yyyy-MM-dd HH:mm}: ");
            sb.Append($"{run.CountSteps(StepStatus.Done)} of {run.StepCount} steps done.");
            for (int i = 0; i < run.StepCount; i++)
            {
                var rec = run.steps[i];
                if (rec.status != StepStatus.Done || rec.notes.Count > 0)
                    sb.Append($" Step {i + 1} '{run.plan.steps[i].title}' {rec.status.ToString().ToLowerInvariant()}{(rec.notes.Count > 0 ? ": " + string.Join("; ", rec.notes) : string.Empty)}.");
            }

            var meta = new JObject { ["run_id"] = run.runId, ["outcome"] = run.outcome.ToString(), ["snapshots"] = run.snapshots.Count };
            var chunk = new DocumentChunk(run.runId, "procedure-runs", "Procedure log", 0, sb.ToString(), null,
                meta.ToString(Newtonsoft.Json.Formatting.None), tags: "procedure log, " + run.title, machineName: run.plan.assetCode);
            bridge.UpsertLocalKnowledge(chunk, KnowledgeSourceId);
        }

        private static string Humanize(string identifier)
        {
            if (string.IsNullOrEmpty(identifier)) return identifier;
            var sb = new System.Text.StringBuilder(identifier.Length + 6);
            for (int i = 0; i < identifier.Length; i++)
            {
                char c = identifier[i];
                if (i > 0 && char.IsUpper(c) && char.IsLower(identifier[i - 1])) { sb.Append(' '); sb.Append(char.ToLowerInvariant(c)); }
                else sb.Append(i == 0 ? char.ToLowerInvariant(c) : c);
            }
            return sb.ToString();
        }
    }

    /// <summary>Adds the procedure controller to the voice-assistant GameObject after every scene load.</summary>
    public static class ProcedureBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (ProcedureController.Instance != null) return;
            var manager = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();
            if (manager == null) return;
            manager.gameObject.AddComponent<ProcedureController>();
        }
    }
}
