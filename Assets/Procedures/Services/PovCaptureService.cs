using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;

namespace Arture.Procedures
{
    /// <summary>A captured point-of-view frame (JPEG).</summary>
    public sealed class PovFrame
    {
        public byte[] Jpeg;
        public int Width;
        public int Height;
        public DateTime CapturedAtUtc;

        public string ToDataUrl() => "data:image/jpeg;base64," + Convert.ToBase64String(Jpeg);
    }

    /// <summary>
    /// Captures what the worker sees (camera feed + 3D highlights, without our HUD) as a downsized JPEG.
    /// Single-flight: concurrent requests share one capture. Always restores the HUD, even on failure.
    /// <para>Mobile AR / Editor: ScreenCapture with the HUD hidden for one frame.
    /// VR headsets: assign <see cref="ExternalProvider"/> (e.g. a passthrough-camera reader) to include the real world;
    /// without it the frame shows the rendered scene only.</para>
    /// </summary>
    public sealed class PovCaptureService : MonoBehaviour
    {
        public const int DefaultMaxSize = 1024;
        public const int DefaultJpegQuality = 72;
        /// <summary>Hard limit for one capture (frame wait + encode). Exceeding it yields a null frame, never a hang.</summary>
        public const float TimeoutSeconds = 4f;

        /// <summary>Optional platform capture (e.g. Meta Passthrough Camera API on Quest). Return null to fall back.</summary>
        public static Func<Task<PovFrame>> ExternalProvider;

        /// <summary>Raised with true right before the capture frame (hide overlays) and false after it (restore).</summary>
        public static event Action<bool> CaptureVisibilityChanged;

        /// <summary>True between hide and restore; IMGUI overlays check this to skip drawing.</summary>
        public static bool IsCapturing { get; private set; }

        private static PovCaptureService _instance;
        private TaskCompletionSource<PovFrame> _inFlight;

        public static PovCaptureService Ensure(GameObject host)
        {
            if (_instance != null) return _instance;
            _instance = FindAnyObjectByType<PovCaptureService>();
            if (_instance == null) _instance = host.AddComponent<PovCaptureService>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (IsCapturing) SetHidden(false);
            _inFlight?.TrySetResult(null);
        }

        /// <summary>Captures a frame. Returns null if capture is impossible (e.g. component disabled).</summary>
        public Task<PovFrame> CaptureAsync(int maxSize = DefaultMaxSize, int jpegQuality = DefaultJpegQuality)
        {
            if (_inFlight != null) return _inFlight.Task;
            if (!isActiveAndEnabled) return Task.FromResult<PovFrame>(null);

            var tcs = new TaskCompletionSource<PovFrame>();
            _inFlight = tcs;
            // A capture must never stall the caller (the procedure gate waits on it): give up after a hard timeout.
            StartCoroutine(TimeoutRoutine(tcs, TimeoutSeconds));
            if (ExternalProvider != null)
                _ = CaptureExternalAsync(tcs, maxSize, jpegQuality);
            else
                StartCoroutine(CaptureScreenRoutine(tcs, maxSize, jpegQuality));
            return tcs.Task;
        }

        private async Task CaptureExternalAsync(TaskCompletionSource<PovFrame> tcs, int maxSize, int quality)
        {
            PovFrame frame = null;
            try { frame = await ExternalProvider(); }
            catch (Exception ex) { Debug.LogWarning($"[Procedure] External POV capture failed, using screen capture: {ex.Message}"); }

            if (frame != null && frame.Jpeg != null && frame.Jpeg.Length > 0)
            {
                Complete(tcs, frame);
                return;
            }
            if (this != null && isActiveAndEnabled) StartCoroutine(CaptureScreenRoutine(tcs, maxSize, quality));
            else Complete(tcs, null);
        }

        private IEnumerator CaptureScreenRoutine(TaskCompletionSource<PovFrame> tcs, int maxSize, int quality)
        {
            SetHidden(true);
            yield return null;                       // let canvases rebuild without the HUD
            yield return new WaitForEndOfFrame();     // frame rendered without overlays

            Texture2D shot = null;
            PovFrame frame = null;
            try
            {
                shot = ScreenCapture.CaptureScreenshotAsTexture();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Procedure] Screen capture failed: {ex.Message}");
            }
            finally
            {
                SetHidden(false);
            }

            if (shot != null)
            {
                try { frame = Encode(shot, maxSize, quality); }
                catch (Exception ex) { Debug.LogWarning($"[Procedure] Snapshot encoding failed: {ex.Message}"); }
                finally { Destroy(shot); }
            }

            Complete(tcs, frame);
        }

        private IEnumerator TimeoutRoutine(TaskCompletionSource<PovFrame> tcs, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!tcs.Task.IsCompleted && Time.realtimeSinceStartup < end) yield return null;
            if (tcs.Task.IsCompleted) yield break;
            Debug.LogWarning($"[Procedure] POV capture timed out after {seconds:F0} s; continuing without a snapshot.");
            if (IsCapturing) SetHidden(false);
            Complete(tcs, null);
        }

        private void Complete(TaskCompletionSource<PovFrame> tcs, PovFrame frame)
        {
            if (_inFlight == tcs) _inFlight = null;
            tcs.TrySetResult(frame);
        }

        private static void SetHidden(bool hidden)
        {
            IsCapturing = hidden;
            try { CaptureVisibilityChanged?.Invoke(hidden); }
            catch (Exception ex) { Debug.LogWarning($"[Procedure] Capture visibility listener failed: {ex.Message}"); }
        }

        /// <summary>Downsizes so the longest side is at most <paramref name="maxSize"/> and encodes JPEG.</summary>
        public static PovFrame Encode(Texture2D source, int maxSize, int quality)
        {
            int w = source.width, h = source.height;
            float scale = Mathf.Min(1f, (float)maxSize / Mathf.Max(w, h));
            int dw = Mathf.Max(1, Mathf.RoundToInt(w * scale));
            int dh = Mathf.Max(1, Mathf.RoundToInt(h * scale));

            Texture2D target = source;
            RenderTexture rt = null;
            bool owned = false;
            try
            {
                if (dw != w || dh != h)
                {
                    rt = RenderTexture.GetTemporary(dw, dh, 0, RenderTextureFormat.ARGB32);
                    Graphics.Blit(source, rt);
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    target = new Texture2D(dw, dh, TextureFormat.RGB24, false);
                    owned = true;
                    target.ReadPixels(new Rect(0, 0, dw, dh), 0, 0);
                    target.Apply(false);
                    RenderTexture.active = prev;
                }

                return new PovFrame
                {
                    Jpeg = ImageConversion.EncodeToJPG(target, Mathf.Clamp(quality, 30, 95)),
                    Width = dw,
                    Height = dh,
                    CapturedAtUtc = DateTime.UtcNow
                };
            }
            finally
            {
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (owned && target != null) Destroy(target);
            }
        }
    }
}
