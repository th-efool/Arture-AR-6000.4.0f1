using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;

namespace Arture.Procedures
{
    /// <summary>
    /// Uploads finished procedure runs (snapshots first, then the run record) to arture-appsite:
    /// POST /api/device/procedure-media and POST /api/device/procedure-runs (x-arture-ingest-key).
    /// Retries every <see cref="RetrySeconds"/>; works fully offline (runs stay on the device until uploaded).
    /// </summary>
    public sealed class ProcedureRunUploader : MonoBehaviour
    {
        public const float RetrySeconds = 45f;

        /// <summary>(runId, uploadState) — uploadState is pending | uploaded | rejected | local_only.</summary>
        public event Action<string, string> UploadStateChanged;

        private ProcedureRunStore _store;
        private Func<OpenAIConfig> _config;
        private Func<string, ProcedureRunLog> _liveRun;
        private Action<ProcedureRunLog> _saveLive;
        private float _nextAttempt;
        private bool _busy;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public void Initialize(ProcedureRunStore store, Func<OpenAIConfig> config, Func<string, ProcedureRunLog> liveRun, Action<ProcedureRunLog> saveLive)
        {
            _store = store;
            _config = config;
            _liveRun = liveRun;
            _saveLive = saveLive;
            _nextAttempt = Time.realtimeSinceStartup + 3f;
        }

        /// <summary>Attempt uploads now (e.g. right after a run ends).</summary>
        public void Kick() => _nextAttempt = 0f;

        private void Update()
        {
            if (_store == null || _busy || Time.realtimeSinceStartup < _nextAttempt) return;
            _nextAttempt = Time.realtimeSinceStartup + RetrySeconds;
            _ = UploadPendingAsync();
        }

        private void OnDestroy()
        {
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        }

        private async Task UploadPendingAsync()
        {
            _busy = true;
            try
            {
                var cfg = _config?.Invoke();
                string baseUrl = cfg != null ? cfg.websiteApiBaseUrl?.Trim().TrimEnd('/') : null;
                string key = cfg != null ? cfg.websiteIngestKey?.Trim() : null;

                foreach (var stored in _store.PendingUploads())
                {
                    var run = _liveRun?.Invoke(stored.runId) ?? stored;
                    if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(key))
                    {
                        SetState(run, "local_only");
                        continue;
                    }

                    var headers = new List<RagHttpHeader> { new RagHttpHeader { name = "x-arture-ingest-key", value = key } };
                    string result = await UploadRunAsync(run, baseUrl, headers);
                    if (this == null) return;
                    if (result == "offline") break; // stop the pass; retry later
                    SetState(run, result);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Procedure] Upload pass failed: {ex.Message}");
            }
            finally
            {
                _busy = false;
            }
        }

        /// <returns>uploaded | rejected | offline</returns>
        private async Task<string> UploadRunAsync(ProcedureRunLog run, string baseUrl, List<RagHttpHeader> headers)
        {
            var ct = _cts.Token;
            foreach (var snap in run.snapshots)
            {
                if (snap.uploaded) continue;
                byte[] bytes = _store.ReadMedia(run.runId, snap.fileName);
                if (bytes == null) { snap.uploaded = true; continue; } // file lost: do not block the run

                var body = new JObject
                {
                    ["runId"] = run.runId,
                    ["mediaId"] = snap.mediaId,
                    ["stepIndex"] = snap.stepIndex,
                    ["kind"] = snap.kind,
                    ["capturedAt"] = snap.capturedAtUtc.ToString("o"),
                    ["contentType"] = "image/jpeg",
                    ["width"] = snap.width,
                    ["height"] = snap.height,
                    ["caption"] = snap.caption ?? string.Empty,
                    ["dataBase64"] = Convert.ToBase64String(bytes)
                };
                var resp = await RagHttp.SendAsync("POST", baseUrl + "/api/device/procedure-media", body.ToString(Formatting.None), headers, 60, ct);
                if (resp.Ok) { snap.uploaded = true; Persist(run); continue; }
                if (resp.PermanentFailure)
                {
                    Debug.LogWarning($"[Procedure] Snapshot {snap.mediaId} rejected: {resp.Error}");
                    snap.uploaded = true; // never retry a payload the server refuses
                    Persist(run);
                    continue;
                }
                return "offline";
            }

            string json = JsonConvert.SerializeObject(new { run }, new JsonSerializerSettings { DateTimeZoneHandling = DateTimeZoneHandling.Utc });
            var runResp = await RagHttp.SendAsync("POST", baseUrl + "/api/device/procedure-runs", json, headers, 30, ct);
            if (runResp.Ok) return "uploaded";
            if (runResp.PermanentFailure)
            {
                Debug.LogWarning($"[Procedure] Run {run.runId} rejected: {runResp.Error}");
                return "rejected";
            }
            return "offline";
        }

        private void SetState(ProcedureRunLog run, string state)
        {
            if (run.uploadState == state) return;
            run.uploadState = state;
            Persist(run);
            UploadStateChanged?.Invoke(run.runId, state);
        }

        private void Persist(ProcedureRunLog run)
        {
            if (_liveRun?.Invoke(run.runId) == run) _saveLive?.Invoke(run);
            else _store.Save(run);
        }
    }
}
