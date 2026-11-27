using System;
using System.Collections.Generic;

namespace Arture.Procedures
{
    public enum ProcedureChangeKind
    {
        Proposed,
        SettingsChanged,
        Started,
        StepChanged,
        LogChanged,
        Finished,
        Closed,
        Discarded
    }

    public readonly struct ProcedureChange
    {
        public readonly ProcedureChangeKind Kind;
        public readonly CommandOrigin Origin;
        public readonly int PreviousStep;
        public readonly int CurrentStep;

        public ProcedureChange(ProcedureChangeKind kind, CommandOrigin origin, int previousStep, int currentStep)
        {
            Kind = kind;
            Origin = origin;
            PreviousStep = previousStep;
            CurrentStep = currentStep;
        }
    }

    public readonly struct CommandResult
    {
        public readonly bool Ok;
        /// <summary>Stable machine-readable code (e.g. procedure_active, not_running, step_mismatch).</summary>
        public readonly string Code;
        public readonly string Message;

        private CommandResult(bool ok, string code, string message)
        {
            Ok = ok;
            Code = code;
            Message = message;
        }

        public static CommandResult Success(string code = "ok") => new CommandResult(true, code, null);
        public static CommandResult Fail(string code, string message) => new CommandResult(false, code, message);
    }

    /// <summary>
    /// Unity-free procedure state machine. The single source of truth for the run; views and the AI only read it.
    /// Every mutation validates the current state, updates <see cref="Run"/> and raises exactly one <see cref="Changed"/>.
    /// Not thread-safe: call from one thread (the Unity main thread).
    /// </summary>
    public sealed class ProcedureSession
    {
        public const int MaxTranscriptLines = 400;
        public const int MaxNoteLength = 500;

        public ProcedureRunLog Run { get; private set; }
        public ProcedureState State => Run?.state ?? ProcedureState.Idle;
        public bool IsActive => State == ProcedureState.Proposed || State == ProcedureState.Running;

        public event Action<ProcedureChange> Changed;

        // ------------------------------------------------------------------ lifecycle

        public CommandResult Propose(ProcedurePlan plan, OperatorInfo op, bool screenshotLogging, DateTime nowUtc, CommandOrigin origin)
        {
            if (State == ProcedureState.Proposed || State == ProcedureState.Running)
                return CommandResult.Fail("procedure_active", $"'{Run.title}' is already {(State == ProcedureState.Running ? "in progress" : "waiting to start")}. It must be finished or cancelled first.");
            if (plan == null || plan.steps == null || plan.steps.Count == 0)
                return CommandResult.Fail("invalid_plan", "A procedure needs at least one step.");

            var run = new ProcedureRunLog
            {
                runId = Guid.NewGuid().ToString("N"),
                plan = plan,
                title = plan.title,
                operatorInfo = op ?? new OperatorInfo(),
                screenshotLogging = screenshotLogging,
                state = ProcedureState.Proposed,
                outcome = ProcedureOutcome.None,
                currentStep = 0,
                createdAtUtc = nowUtc,
                updatedAtUtc = nowUtc
            };
            for (int i = 0; i < plan.steps.Count; i++)
                run.steps.Add(new StepRecord { index = i, status = StepStatus.Pending });

            Run = run; // replaces a lingering Summary/Idle run
            Raise(ProcedureChangeKind.Proposed, origin, -1);
            return CommandResult.Success();
        }

        /// <summary>Puts an unfinished run loaded from disk back on the pre-start card as a resume offer.</summary>
        public CommandResult OfferResume(ProcedureRunLog run, DateTime nowUtc)
        {
            if (IsActive) return CommandResult.Fail("procedure_active", "Another procedure is active.");
            if (run?.plan?.steps == null || run.plan.steps.Count == 0 || run.steps.Count != run.plan.steps.Count)
                return CommandResult.Fail("invalid_plan", "Saved run is incomplete.");

            run.resumable = true;
            run.state = ProcedureState.Proposed;
            run.currentStep = Clamp(run.currentStep, 0, run.StepCount - 1);
            run.updatedAtUtc = nowUtc;
            Run = run;
            Raise(ProcedureChangeKind.Proposed, CommandOrigin.System, -1);
            return CommandResult.Success();
        }

        public CommandResult Start(DateTime nowUtc, CommandOrigin origin)
        {
            if (State == ProcedureState.Running) return CommandResult.Fail("already_running", "The procedure is already running.");
            if (State != ProcedureState.Proposed) return CommandResult.Fail("not_proposed", "There is no procedure waiting to start.");

            var run = Run;
            bool resume = run.resumable;
            run.resumable = false;
            run.state = ProcedureState.Running;
            if (run.startedAtUtc == null) run.startedAtUtc = nowUtc;
            if (!resume) run.currentStep = 0;
            Activate(run.currentStep, nowUtc);
            run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.Started, origin, -1);
            return CommandResult.Success(resume ? "resumed" : "started");
        }

        /// <summary>
        /// Completes the current step (optionally with a note/media id) and advances. Completing the last step finishes the run.
        /// <paramref name="expectedStep"/> is the 0-based step the caller believes is current; -1 skips the check.
        /// The check makes duplicate "next" commands (button tap + voice) harmless.
        /// </summary>
        public CommandResult CompleteCurrent(int expectedStep, string note, string mediaId, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            var run = Run;
            if (expectedStep >= 0 && expectedStep != run.currentStep)
                return CommandResult.Fail("step_mismatch", $"Step {expectedStep + 1} is not current; the current step is {run.currentStep + 1}.");

            var rec = run.CurrentRecord;
            if (!string.IsNullOrWhiteSpace(note)) rec.notes.Add(Trim(note, MaxNoteLength));
            if (!string.IsNullOrEmpty(mediaId) && !rec.mediaIds.Contains(mediaId)) rec.mediaIds.Add(mediaId);
            rec.status = StepStatus.Done;
            rec.completedAtUtc = nowUtc;

            int previous = run.currentStep;
            int next = NextOpenStep(run, previous);
            run.updatedAtUtc = nowUtc;

            if (next < 0)
            {
                Finish(ProcedureOutcome.Completed, null, nowUtc);
                Raise(ProcedureChangeKind.Finished, origin, previous);
                return CommandResult.Success("completed");
            }

            run.currentStep = next;
            Activate(next, nowUtc);
            Raise(ProcedureChangeKind.StepChanged, origin, previous);
            return CommandResult.Success("advanced");
        }

        /// <summary>Jumps to any step (back or forward). Leaving an unfinished step forward marks it Skipped; backward resets it to Pending.</summary>
        public CommandResult GoTo(int index, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            var run = Run;
            if (index < 0 || index >= run.StepCount)
                return CommandResult.Fail("out_of_range", $"Step must be between 1 and {run.StepCount}.");
            if (index == run.currentStep) return CommandResult.Success("unchanged");

            int previous = run.currentStep;
            var prevRec = run.steps[previous];
            if (prevRec.status == StepStatus.Active)
                prevRec.status = index > previous ? StepStatus.Skipped : StepStatus.Pending;

            if (index > previous)
            {
                for (int i = previous + 1; i < index; i++)
                    if (run.steps[i].status == StepStatus.Pending) run.steps[i].status = StepStatus.Skipped;
            }

            run.currentStep = index;
            Activate(index, nowUtc);
            run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.StepChanged, origin, previous);
            return CommandResult.Success("moved");
        }

        public CommandResult Cancel(string reason, DateTime nowUtc, CommandOrigin origin)
        {
            var run = Run;
            switch (State)
            {
                case ProcedureState.Proposed when run.resumable:
                    // Discarding a resumable run still produces an auditable (abandoned) log.
                    Finish(ProcedureOutcome.Abandoned, reason, nowUtc);
                    run.state = ProcedureState.Idle;
                    Raise(ProcedureChangeKind.Discarded, origin, -1);
                    return CommandResult.Success("discarded");

                case ProcedureState.Proposed:
                    run.state = ProcedureState.Idle;
                    run.outcome = ProcedureOutcome.None;
                    run.updatedAtUtc = nowUtc;
                    Raise(ProcedureChangeKind.Discarded, origin, -1);
                    return CommandResult.Success("dismissed");

                case ProcedureState.Running:
                    int previous = run.currentStep;
                    Finish(ProcedureOutcome.Cancelled, reason, nowUtc);
                    Raise(ProcedureChangeKind.Finished, origin, previous);
                    return CommandResult.Success("cancelled");

                default:
                    return CommandResult.Fail("not_active", "No procedure is active.");
            }
        }

        public CommandResult CloseSummary(DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Summary) return CommandResult.Fail("not_summary", "No procedure log is open.");
            Run.state = ProcedureState.Idle;
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.Closed, origin, -1);
            return CommandResult.Success();
        }

        // ------------------------------------------------------------------ settings & log

        public CommandResult SetTitle(string title, DateTime nowUtc, CommandOrigin origin)
        {
            if (!IsActive) return CommandResult.Fail("not_active", "No procedure is active.");
            string clean = Trim(title, ProcedurePlanParser.MaxTitleLength);
            if (string.IsNullOrWhiteSpace(clean)) return CommandResult.Fail("invalid_title", "Title cannot be empty.");
            if (clean == Run.title) return CommandResult.Success("unchanged");
            Run.title = clean;
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.SettingsChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        public CommandResult SetScreenshotLogging(bool enabled, DateTime nowUtc, CommandOrigin origin)
        {
            if (!IsActive) return CommandResult.Fail("not_active", "No procedure is active.");
            if (Run.screenshotLogging == enabled) return CommandResult.Success("unchanged");
            Run.screenshotLogging = enabled;
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.SettingsChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        public CommandResult AddNote(string note, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            if (string.IsNullOrWhiteSpace(note)) return CommandResult.Fail("invalid_note", "Note is empty.");
            Run.CurrentRecord.notes.Add(Trim(note, MaxNoteLength));
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.LogChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        public CommandResult AddSnapshot(SnapshotRecord snapshot, DateTime nowUtc, CommandOrigin origin)
        {
            if (State != ProcedureState.Running) return NotRunning();
            if (snapshot == null || string.IsNullOrEmpty(snapshot.mediaId)) return CommandResult.Fail("invalid_snapshot", "Snapshot is missing.");
            snapshot.stepIndex = Run.currentStep;
            Run.snapshots.Add(snapshot);
            if (snapshot.kind == "step_log" && !Run.CurrentRecord.mediaIds.Contains(snapshot.mediaId))
                Run.CurrentRecord.mediaIds.Add(snapshot.mediaId);
            Run.updatedAtUtc = nowUtc;
            Raise(ProcedureChangeKind.LogChanged, origin, Run.currentStep);
            return CommandResult.Success();
        }

        /// <summary>Records a conversation line. Silent (no Changed event) to avoid re-rendering on every utterance.</summary>
        public void AddTranscript(string role, string text, DateTime nowUtc)
        {
            if (State != ProcedureState.Running || string.IsNullOrWhiteSpace(text)) return;
            var t = Run.transcript;
            t.Add(new TranscriptLine { role = role, text = Trim(text, 2000), atUtc = nowUtc, stepIndex = Run.currentStep });
            if (t.Count > MaxTranscriptLines) t.RemoveRange(0, t.Count - MaxTranscriptLines);
            Run.updatedAtUtc = nowUtc;
        }

        public void MarkUploadState(string state)
        {
            if (Run != null) Run.uploadState = state;
        }

        // ------------------------------------------------------------------ helpers

        private void Activate(int index, DateTime nowUtc)
        {
            var rec = Run.steps[index];
            rec.status = StepStatus.Active;
            if (rec.startedAtUtc == null) rec.startedAtUtc = nowUtc;
        }

        private void Finish(ProcedureOutcome outcome, string reason, DateTime nowUtc)
        {
            var run = Run;
            foreach (var s in run.steps)
            {
                if (outcome == ProcedureOutcome.Completed)
                {
                    // Finished: anything not done was skipped by the worker.
                    if (s.status == StepStatus.Pending || s.status == StepStatus.Active) s.status = StepStatus.Skipped;
                }
                else if (s.status == StepStatus.Active)
                {
                    // Cancelled/abandoned: the open step was not done; untouched steps stay Pending, jumped-over stay Skipped.
                    s.status = StepStatus.Pending;
                }
            }
            run.outcome = outcome;
            run.cancelReason = string.IsNullOrWhiteSpace(reason) ? null : Trim(reason, 300);
            run.endedAtUtc = nowUtc;
            run.state = ProcedureState.Summary;
            run.resumable = false;
            run.uploadState = "pending";
            run.updatedAtUtc = nowUtc;
        }

        /// <summary>
        /// First step after <paramref name="from"/> that is not Done; -1 when none remain (the run finishes).
        /// Deliberately never wraps back to steps the worker skipped: those stay Skipped in the log.
        /// </summary>
        private static int NextOpenStep(ProcedureRunLog run, int from)
        {
            for (int i = from + 1; i < run.steps.Count; i++)
                if (run.steps[i].status != StepStatus.Done) return i;
            return -1;
        }

        private void Raise(ProcedureChangeKind kind, CommandOrigin origin, int previousStep)
        {
            Changed?.Invoke(new ProcedureChange(kind, origin, previousStep, Run?.currentStep ?? -1));
        }

        private static CommandResult NotRunning() => CommandResult.Fail("not_running", "No procedure is running.");

        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;

        internal static string Trim(string s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            s = s.Trim();
            return s.Length <= max ? s : s.Substring(0, max).TrimEnd() + "…";
        }
    }
}
