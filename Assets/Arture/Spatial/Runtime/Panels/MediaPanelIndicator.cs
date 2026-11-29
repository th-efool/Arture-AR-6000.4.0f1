using System.Collections;
using System.Collections.Generic;
using Arture.Procedures;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Arture.Spatial
{
    /// <summary>Drag on a zoomed image to pan it (touch on phones, ray/poke drag in the headset).</summary>
    public sealed class MediaPanHandler : MonoBehaviour, UnityEngine.EventSystems.IDragHandler
    {
        public MediaPanelIndicator Media;

        public void OnDrag(UnityEngine.EventSystems.PointerEventData e)
        {
            if (Media == null) return;
            var canvas = GetComponentInParent<Canvas>();
            float k = canvas != null && canvas.renderMode != RenderMode.WorldSpace ? canvas.scaleFactor : 1f;
            Media.Pan(e.delta / Mathf.Max(0.01f, k));
        }
    }

    public sealed class MediaItem
    {
        public string Url;
        public string Title;
        /// <summary>Attribution line (author · licence · source). Shown under the image.</summary>
        public string Credit;
    }

    public sealed class MediaSpec : IndicatorSpec
    {
        public string Caption;
        public List<MediaItem> Items = new List<MediaItem>();
    }

    /// <summary>
    /// Image gallery (and direct .mp4/.webm video). Images are downloaded with a size cap and scaled down to 2048 px;
    /// every texture is released when the panel goes away. Attribution is always shown.
    /// </summary>
    public sealed class MediaPanelIndicator : PanelIndicator
    {
        private const long MaxBytes = 12L * 1024 * 1024;
        private const int MaxSide = 2048;

        private MediaSpec _spec;
        private RawImage _image;
        private AspectRatioFitter _aspect;
        private TextMeshProUGUI _status, _credit, _counter, _caption;
        private ArtureButton _prev, _next, _play, _back10, _fwd10, _speed, _zoomIn, _zoomOut;
        private RectTransform _holder;
        private float _zoom = 1f;
        private Vector2 _pan;
        private float _speedValue = 1f;
        private static readonly float[] SpeedSteps = { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f };
        private RenderTexture _videoTarget;
        private VideoPlayer _video;
        private readonly Dictionary<int, Texture2D> _textures = new Dictionary<int, Texture2D>();
        private int _index;
        private Coroutine _loading;

        public int Count => _spec?.Items.Count ?? 0;
        public int Index => _index;

        internal void Configure(MediaSpec spec)
        {
            _spec = spec;
            Kind = IndicatorKind.Media;
        }

        public override void Build()
        {
            BuildShell(SpatialStyle.HeadsetMediaWidth, "Media", IconKind.Image, ArtureUiTheme.Info);
            if (ChipIcon != null) ChipIcon.Kind = IconKind.Image;

            if (!string.IsNullOrWhiteSpace(_spec.Caption))
            {
                _caption = ArtureUiKit.Label(Content, _spec.Caption, M.Small * 1.1f, SpatialStyle.Text, FontStyles.Bold);
            }

            // 16:10 frame; the image letterboxes inside it.
            var frame = ArtureUiKit.Panel(Content, new Color(0f, 0f, 0f, 0.55f), M.Radius * 0.5f, "Frame");
            var frameLe = frame.gameObject.AddComponent<LayoutElement>();
            float innerWidth = WidthUnits - M.Padding * 2f - M.Gap;
            frameLe.minHeight = frameLe.preferredHeight = innerWidth * 0.625f;
            frame.gameObject.AddComponent<RectMask2D>();

            var holder = ArtureUiKit.Rect(frame.transform, "Holder");
            ArtureUiKit.Stretch(holder);
            _holder = holder;
            frame.gameObject.AddComponent<MediaPanHandler>().Media = this;
            _image = holder.gameObject.AddComponent<RawImage>();
            _image.color = new Color(1f, 1f, 1f, 0f);
            _image.raycastTarget = false;
            _aspect = holder.gameObject.AddComponent<AspectRatioFitter>();
            _aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

            _status = ArtureUiKit.Label(frame.transform, "Loading…", M.Small, SpatialStyle.TextSecondary, FontStyles.Normal, TextAlignmentOptions.Center);
            ArtureUiKit.Stretch(_status.rectTransform);

            _credit = ArtureUiKit.Label(Content, string.Empty, M.Caption, SpatialStyle.TextMuted);

            var nav = ArtureUiKit.Row(Content, "Nav", M.Gap * 0.5f, TextAnchor.MiddleCenter);
            float bh = M.ButtonHeight * 0.8f;
            _prev = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.ChevronLeft, null, () => Show(_index - 1));
            SizeIconButton(_prev, bh);
            _back10 = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.None, "−10s", () => Seek(-10));
            SizeTextButton(_back10, bh);
            _play = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.Play, null, TogglePlay);
            SizeIconButton(_play, bh);
            _fwd10 = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.None, "+10s", () => Seek(10));
            SizeTextButton(_fwd10, bh);
            _speed = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.None, "1×", CycleSpeed);
            SizeTextButton(_speed, bh);
            _counter = ArtureUiKit.Label(nav.transform, string.Empty, M.Small, SpatialStyle.TextSecondary, FontStyles.Normal, TextAlignmentOptions.Center);
            ArtureUiKit.Flex(_counter);
            _zoomOut = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.None, "−", () => SetZoom(_zoom / 1.4f));
            SizeTextButton(_zoomOut, bh);
            _zoomIn = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.None, "+", () => SetZoom(_zoom * 1.4f));
            SizeTextButton(_zoomIn, bh);
            _next = ArtureButton.Create(nav.transform, M, ButtonStyle.Secondary, IconKind.ChevronRight, null, () => Show(_index + 1));
            SizeIconButton(_next, bh);
            _speedValue = Mathf.Clamp(WorkerPreferenceStore.Current.mediaSpeed, 0.5f, 2f);

            SpatialStyle.ForceLayout(Root);
            Show(0);
        }

        /// <summary>Shows an already-loaded texture (local images, snapshots, tests). The caller keeps ownership.</summary>
        public void ShowTexture(Texture texture, string credit = null)
        {
            if (texture == null) return;
            if (!string.IsNullOrEmpty(credit)) _credit.text = credit;
            Display(texture);
        }

        public void Show(int index)
        {
            if (_spec.Items.Count == 0) { _status.text = "Nothing to show"; UpdateNav(); return; }
            _index = (index % _spec.Items.Count + _spec.Items.Count) % _spec.Items.Count;
            var item = _spec.Items[_index];
            _credit.text = string.IsNullOrWhiteSpace(item.Credit) ? HostOf(item.Url) : item.Credit;
            StopVideo();
            SetZoom(1f);
            UpdateNav();

            if (IsVideo(item.Url)) { StartVideo(item.Url); return; }
            if (_textures.TryGetValue(_index, out var cached) && cached != null) { Display(cached); return; }
            if (!Application.isPlaying) { _status.text = "Preview in play mode"; return; }
            if (_loading != null) StopCoroutine(_loading);
            _loading = StartCoroutine(Load(_index, item.Url));
        }

        private IEnumerator Load(int index, string url)
        {
            _image.color = new Color(1f, 1f, 1f, 0f);
            _status.text = "Loading…";
            _status.gameObject.SetActive(true);
            using (var req = UnityWebRequestTexture.GetTexture(url, true))
            {
                req.SetRequestHeader("Api-User-Agent", "Arture-Spatial/1.0");
                req.timeout = 20;
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if ((long)req.downloadedBytes > MaxBytes) { req.Abort(); break; }
                    yield return null;
                }
                if (this == null) yield break;
                if (req.result != UnityWebRequest.Result.Success)
                {
                    _status.text = req.downloadedBytes > (ulong)MaxBytes ? "Image is too large" : "Couldn't load the image";
                    yield break;
                }
                var tex = DownloadHandlerTexture.GetContent(req);
                tex = Downscale(tex);
                _textures[index] = tex;
                if (index == _index) Display(tex);
            }
            _loading = null;
        }

        private void Display(Texture tex)
        {
            _image.texture = tex;
            _aspect.aspectRatio = tex.height > 0 ? (float)tex.width / tex.height : 1.6f;
            _status.gameObject.SetActive(false);
            if (Application.isPlaying) UiMotion.Tween(_image, "alpha", ArtureUiTheme.FastSeconds, k => _image.color = new Color(1f, 1f, 1f, k));
            else _image.color = Color.white;
        }

        private static Texture2D Downscale(Texture2D tex)
        {
            if (tex == null || (tex.width <= MaxSide && tex.height <= MaxSide)) return tex;
            float k = (float)MaxSide / Mathf.Max(tex.width, tex.height);
            int w = Mathf.Max(1, Mathf.RoundToInt(tex.width * k)), h = Mathf.Max(1, Mathf.RoundToInt(tex.height * k));
            var rt = RenderTexture.GetTemporary(w, h, 0);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var small = new Texture2D(w, h, TextureFormat.RGBA32, true);
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply(true, true);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(tex);
            return small;
        }

        // ------------------------------------------------------------------ video (direct files only)

        private static bool IsVideo(string url)
        {
            string u = (url ?? string.Empty).ToLowerInvariant();
            int q = u.IndexOf('?');
            if (q >= 0) u = u.Substring(0, q);
            return u.EndsWith(".mp4") || u.EndsWith(".webm") || u.EndsWith(".mov") || u.EndsWith(".m4v");
        }

        private void StartVideo(string url)
        {
            if (!Application.isPlaying) { _status.text = "Video plays in play mode"; return; }
            if (_video == null)
            {
                _video = gameObject.AddComponent<VideoPlayer>();
                _video.playOnAwake = false;
                _video.renderMode = VideoRenderMode.RenderTexture;
                _video.audioOutputMode = VideoAudioOutputMode.Direct;
                _video.prepareCompleted += vp =>
                {
                    if (this == null) return;
                    int w = (int)Mathf.Max(16, vp.width), h = (int)Mathf.Max(16, vp.height);
                    if (_videoTarget == null || _videoTarget.width != w || _videoTarget.height != h)
                    {
                        if (_videoTarget != null) _videoTarget.Release();
                        _videoTarget = new RenderTexture(w, h, 0);
                    }
                    vp.targetTexture = _videoTarget;
                    Display(_videoTarget);
                    if (vp.canSetPlaybackSpeed) vp.playbackSpeed = _speedValue;
                    vp.Play();
                    _play.Set(IconKind.Stop, null);
                };
                _video.errorReceived += (vp, msg) => { if (this != null) _status.text = "Couldn't play this video"; };
            }
            _status.text = "Loading video…";
            _status.gameObject.SetActive(true);
            _video.source = VideoSource.Url;
            _video.url = url;
            _video.Prepare();
        }

        private void TogglePlay()
        {
            if (_video == null || string.IsNullOrEmpty(_video.url)) return;
            if (_video.isPlaying) { _video.Pause(); _play.Set(IconKind.Play, null); }
            else { _video.Play(); _play.Set(IconKind.Stop, null); }
        }

        private void StopVideo()
        {
            if (_video != null && _video.isPlaying) _video.Stop();
            if (_play != null) _play.Set(IconKind.Play, null);
        }

        private void UpdateNav()
        {
            int n = _spec.Items.Count;
            bool many = n > 1;
            if (_prev != null) _prev.gameObject.SetActive(many);
            if (_next != null) _next.gameObject.SetActive(many);
            if (_counter != null) _counter.text = many ? $"{_index + 1} / {n}" : string.Empty;
            bool video = IsVideoShowing;
            foreach (var b in new[] { _play, _back10, _fwd10, _speed }) if (b != null) b.gameObject.SetActive(video);
            foreach (var b in new[] { _zoomIn, _zoomOut }) if (b != null) b.gameObject.SetActive(!video);
            if (_speed != null) _speed.Set(IconKind.None, FormatSpeed(_speedValue));
        }

        public bool IsVideoShowing => _spec != null && _spec.Items.Count > 0 && IsVideo(_spec.Items[_index].Url);

        // ------------------------------------------------------------------ control (voice + buttons)

        public float Zoom => _zoom;
        public float Speed => _speedValue;

        public void SetZoom(float zoom)
        {
            _zoom = Mathf.Clamp(zoom, 1f, 5f);
            if (_zoom <= 1.001f) _pan = Vector2.zero;
            ApplyZoom();
        }

        /// <summary>Pans the zoomed image (drag on the frame or "move left/right/up/down").</summary>
        public void Pan(Vector2 delta)
        {
            if (_holder == null || _zoom <= 1.001f) return;
            var frame = (RectTransform)_holder.parent;
            Vector2 limit = frame.rect.size * (_zoom - 1f) * 0.5f;
            _pan = new Vector2(Mathf.Clamp(_pan.x + delta.x, -limit.x, limit.x), Mathf.Clamp(_pan.y + delta.y, -limit.y, limit.y));
            ApplyZoom();
        }

        private void ApplyZoom()
        {
            if (_holder == null) return;
            _holder.localScale = Vector3.one * _zoom;
            _holder.anchoredPosition = _pan;
        }

        public void Play()
        {
            if (_video == null || string.IsNullOrEmpty(_video.url)) return;
            _video.playbackSpeed = _speedValue;
            _video.Play();
            _play?.Set(IconKind.Stop, null);
        }

        public void Pause()
        {
            if (_video == null) return;
            _video.Pause();
            _play?.Set(IconKind.Play, null);
        }

        public void Seek(double seconds)
        {
            if (_video == null || !_video.isPrepared) return;
            double len = _video.length > 0 ? _video.length : double.MaxValue;
            _video.time = System.Math.Max(0, System.Math.Min(len - 0.1, _video.time + seconds));
        }

        public void SeekTo(double seconds)
        {
            if (_video == null || !_video.isPrepared) return;
            double len = _video.length > 0 ? _video.length : double.MaxValue;
            _video.time = System.Math.Max(0, System.Math.Min(len - 0.1, seconds));
        }

        public void SetSpeed(float speed)
        {
            _speedValue = Mathf.Clamp(speed, 0.5f, 2f);
            if (_video != null && _video.canSetPlaybackSpeed) _video.playbackSpeed = _speedValue;
            _speed?.Set(IconKind.None, FormatSpeed(_speedValue));
        }

        private void CycleSpeed()
        {
            int i = System.Array.FindIndex(SpeedSteps, s => s > _speedValue + 0.01f);
            SetSpeed(i < 0 ? SpeedSteps[0] : SpeedSteps[i]);
        }

        public void SetMuted(bool muted)
        {
            if (_video == null) return;
            for (ushort t = 0; t < _video.audioTrackCount; t++) _video.SetDirectAudioMute(t, muted);
        }

        /// <summary>Video position text for Spatial_List / control replies.</summary>
        public string PlaybackState()
        {
            if (!IsVideoShowing || _video == null) return $"image {_index + 1}/{Count}, zoom {_zoom:0.#}x";
            return $"video {(_video.isPlaying ? "playing" : "paused")} at {_video.time:0}s of {_video.length:0}s, speed {_speedValue:0.##}x";
        }

        private static string FormatSpeed(float s) => s.ToString(Mathf.Approximately(s, Mathf.Round(s)) ? "0" : "0.##", System.Globalization.CultureInfo.InvariantCulture) + "×";

        private static string HostOf(string url)
        {
            return System.Uri.TryCreate(url, System.UriKind.Absolute, out var u) ? WebPolicy.NormalizeHost(u.Host) : string.Empty;
        }

        public override string Describe()
        {
            string what = _spec != null && !string.IsNullOrWhiteSpace(_spec.Caption) ? _spec.Caption : "images";
            return $"media \"{what}\" ({Count} item{(Count == 1 ? "" : "s")}; {PlaybackState()})";
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            foreach (var t in _textures.Values) if (t != null) SpatialStyle.DestroySafe(t);
            _textures.Clear();
            if (_videoTarget != null) { _videoTarget.Release(); SpatialStyle.DestroySafe(_videoTarget); }
        }
    }
}
