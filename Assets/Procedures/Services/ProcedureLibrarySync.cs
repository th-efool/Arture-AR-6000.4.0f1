using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using OpenAI;
using OpenAI.RAG;
using UnityEngine;

namespace Arture.Procedures
{
    /// <summary>
    /// Keeps <see cref="ProcedureLibrary"/> in step with arture-appsite:
    /// GET /api/device/procedures?assetCode=…[&amp;since=cursor] (x-arture-ingest-key).
    /// Pulls shortly after start, then every <see cref="RefreshSeconds"/>. Offline-first: the cached library keeps
    /// working without a backend; failures only delay the next pull.
    /// </summary>
    public sealed class ProcedureLibrarySync : MonoBehaviour
    {
        public const float RefreshSeconds = 600f;
        private const float RetrySeconds = 60f;

        /// <summary>Raised on the main thread after a pull changed the library.</summary>
        public event Action LibraryChanged;

        private ProcedureLibrary _library;
        private Func<OpenAIConfig> _config;
        private float _nextAttempt;
        private bool _busy;
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public void Initialize(ProcedureLibrary library, Func<OpenAIConfig> config)
        {
            _library = library;
            _config = config;
            _nextAttempt = Time.realtimeSinceStartup + 2f;
        }

        /// <summary>Pull now (e.g. after the asset or backend settings changed).</summary>
        public void Kick() => _nextAttempt = 0f;

        private void Update()
        {
            if (_library == null || _busy || Time.realtimeSinceStartup < _nextAttempt) return;
            _nextAttempt = Time.realtimeSinceStartup + RetrySeconds;
            _ = PullAsync();
        }

        private void OnDestroy()
        {
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        }

        private async Task PullAsync()
        {
            _busy = true;
            try
            {
                var cfg = _config?.Invoke();
                string baseUrl = cfg != null ? cfg.websiteApiBaseUrl?.Trim().TrimEnd('/') : null;
                string key = cfg != null ? cfg.websiteIngestKey?.Trim() : null;
                string asset = cfg != null ? cfg.assetCode?.Trim() : null;
                if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(asset))
                {
                    _nextAttempt = Time.realtimeSinceStartup + RefreshSeconds; // not configured: keep the cache, check again later
                    return;
                }

                bool full = _library.NeedsFullPull(asset);
                string url = $"{baseUrl}/api/device/procedures?assetCode={Uri.EscapeDataString(asset)}";
                if (!full) url += "&since=" + Uri.EscapeDataString(_library.Cursor);

                var headers = new List<RagHttpHeader> { new RagHttpHeader { name = "x-arture-ingest-key", value = key } };
                var resp = await RagHttp.SendAsync("GET", url, null, headers, 20, _cts.Token);
                if (this == null) return;

                if (!resp.Ok)
                {
                    if (resp.PermanentFailure) Debug.LogWarning($"[Procedure] Library pull refused: {resp.Error}");
                    // Permanent failures (bad key, unknown asset) wait a full cycle; transient ones retry sooner.
                    if (resp.PermanentFailure) _nextAttempt = Time.realtimeSinceStartup + RefreshSeconds;
                    return;
                }

                int changes = _library.ApplyResponse(asset, resp.Body, !full);
                _library.Save();
                _nextAttempt = Time.realtimeSinceStartup + RefreshSeconds;
                if (changes > 0)
                {
                    Debug.Log($"[Procedure] Library synced: {_library.Procedures.Count} stored procedures ({changes} changed).");
                    LibraryChanged?.Invoke();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Procedure] Library pull failed: {ex.Message}");
            }
            finally
            {
                _busy = false;
            }
        }
    }
}
