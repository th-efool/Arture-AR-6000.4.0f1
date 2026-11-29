using Arture.Machines;
using Arture.Procedures;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Calibration
{
    /// <summary>
    /// The worker-facing alignment status on phones (shipped builds too, unlike the CAL debug panel). One compact pill at
    /// the top of the screen:
    /// <list type="bullet">
    /// <item>Searching: "Point at the marker on &lt;machine&gt;" + <b>Place here</b> (no marker at hand).</item>
    /// <item>Tracking: "Hold steady" with a progress bar toward the auto-lock.</item>
    /// <item>Locked: green confirmation + a short vibration, then it shrinks to a small "Aligned" chip whose
    /// <b>Re-align</b> needs two taps (gloves, pockets: one stray tap must not throw the overlay away).</item>
    /// <item>Notices (machine switched, marker of another machine during a procedure) appear for a few seconds.</item>
    /// </list>
    /// Hidden on headsets (they use spatial cards), in the Editor without tracking, and during POV snapshots.
    /// </summary>
    public sealed class AlignmentStatusHud : MonoBehaviour
    {
        private const float ConfirmSeconds = 2.5f, NoticeSeconds = 4f, ArmSeconds = 3f, OfferPlaceAfter = 6f;

        private readonly UiMetrics _m = UiMetrics.Mobile;
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _pill;
        private CanvasGroup _group;
        private Image _pillBg, _progressFill;
        private GameObject _progressGo;
        private ArtureIcon _icon;
        private TextMeshProUGUI _title, _detail;
        private ArtureButton _primary;
        private MarkerAlignment _alignment;
        private float _lockedAt = -99f, _noticeUntil = -1f, _armedUntil = -1f, _searchingSince = -1f;
        private string _notice;
        private bool _captureHidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (FindAnyObjectByType<AlignmentStatusHud>() != null) return;
            if (MarkerAlignment.Instance == null && FindAnyObjectByType<MarkerAlignment>() == null) return;
            var go = new GameObject("[Arture Alignment HUD]");
            DontDestroyOnLoad(go);
            go.AddComponent<AlignmentStatusHud>();
        }

        private void Awake() { if (_canvas == null) Build(); }

        private void OnEnable() => PovCaptureService.CaptureVisibilityChanged += OnCaptureVisibility;

        private void OnDisable()
        {
            PovCaptureService.CaptureVisibilityChanged -= OnCaptureVisibility;
            Bind(null);
        }

        private void OnCaptureVisibility(bool hidden) => _captureHidden = hidden;

        private void Bind(MarkerAlignment a)
        {
            if (_alignment == a) return;
            if (_alignment != null) { _alignment.LockedOn -= OnLocked; _alignment.Notice -= OnNotice; }
            _alignment = a;
            if (_alignment != null) { _alignment.LockedOn += OnLocked; _alignment.Notice += OnNotice; }
        }

        private void OnLocked()
        {
            _lockedAt = Time.unscaledTime;
            Vibrate();
        }

        private void OnNotice(string message)
        {
            _notice = message;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private static void Vibrate()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        // ------------------------------------------------------------------ build

        private void Build()
        {
            var root = new GameObject("Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.layer = 5;
            root.transform.SetParent(transform, false);
            _canvas = root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 470; // under the debug console (500) and CAL panel (520)
            _scaler = root.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

            _pillBg = ArtureUiKit.Panel(root.transform, ArtureUiTheme.Panel, _m.Radius, "AlignmentPill");
            _pill = (RectTransform)_pillBg.transform;
            _pill.anchorMin = _pill.anchorMax = new Vector2(0.5f, 1f);
            _pill.pivot = new Vector2(0.5f, 1f);
            _pill.anchoredPosition = new Vector2(0f, -36f);
            _group = _pill.gameObject.AddComponent<CanvasGroup>();

            var row = _pill.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(30, 18, 16, 16);
            row.spacing = 20;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fitter = _pill.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _icon = ArtureUiKit.Icon(_pill, IconKind.Spinner, ArtureUiTheme.Accent, _m.IconSize);

            var col = ArtureUiKit.Column(_pill, "Text", 6f);
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            var colLayout = col.gameObject.AddComponent<LayoutElement>();
            colLayout.minWidth = 380f;
            colLayout.preferredWidth = 560f;
            _title = ArtureUiKit.Label(col.transform, "", _m.Small, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _detail = ArtureUiKit.Label(col.transform, "", _m.Caption, ArtureUiTheme.TextSecondary);
            _progressFill = ArtureUiKit.ProgressBar(col.transform, 8f);
            _progressGo = _progressFill.transform.parent != null && _progressFill.transform.parent != col.transform
                ? _progressFill.transform.parent.gameObject
                : _progressFill.gameObject;

            _primary = ArtureButton.Create(_pill, _m, ButtonStyle.Secondary, IconKind.Pin, "Place here", OnPrimary);
            _primary.Layout.minHeight = _primary.Layout.preferredHeight = 96f;
            _primary.Layout.minWidth = 240f;

            UpdateScaler();
        }

        private void UpdateScaler()
        {
            bool landscape = Screen.width > Screen.height;
            _scaler.referenceResolution = landscape ? new Vector2(1920f, 1080f) : new Vector2(1080f, 1920f);
            _scaler.matchWidthOrHeight = landscape ? 1f : 0f;
        }

        // ------------------------------------------------------------------ frame

        public enum Mode { Hidden, Searching, Tracking, Confirm, Aligned, Placed }
        private Mode _mode = Mode.Hidden;

        /// <summary>Snapshots: render through a camera at 1 unit = 1 px and show a given state without live tracking.</summary>
        public void RenderPreview(Camera cam, Mode mode, string machine, float progress = 0.6f)
        {
            if (_canvas == null) Build(); // edit mode: Awake has not run
            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.worldCamera = cam;
            _canvas.planeDistance = Mathf.Max(cam.nearClipPlane + 0.05f, 0.5f);
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _scaler.scaleFactor = 1f;
            _canvas.enabled = true;
            _mode = mode;
            switch (mode)
            {
                case Mode.Searching:
                    Set(IconKind.Camera, ArtureUiTheme.Accent, "Point at the marker", $"on {machine}. Keep it flat, lit and fully in view.", -1f);
                    SetButton(true, IconKind.Pin, "Place here");
                    break;
                case Mode.Tracking:
                    Set(IconKind.Spinner, ArtureUiTheme.Info, $"Found {machine}", "Hold steady to lock…", progress);
                    SetButton(false, IconKind.None, null);
                    break;
                case Mode.Confirm:
                    Set(IconKind.Check, ArtureUiTheme.Success, $"Locked on {machine}", "You can move freely now.", -1f);
                    SetButton(false, IconKind.None, null);
                    break;
                default:
                    Set(IconKind.Check, ArtureUiTheme.Success, "Aligned", machine, -1f);
                    SetButton(true, IconKind.Gauge, "Re-align");
                    break;
            }
            _group.alpha = 1f;
            _previewOnly = true;
        }

        private bool _previewOnly;

        private void Update()
        {
            if (_previewOnly) return;
            Bind(MarkerAlignment.Instance);
            UpdateScaler();
            var a = _alignment;
            bool show = a != null && a.HasMachine && !_captureHidden && !ProcedureHud.IsHeadMountedDisplayRunning()
                        && (a.ImageTrackingAvailable || a.State == MarkerState.Placed);
            _canvas.enabled = show;
            if (!show) { _mode = Mode.Hidden; return; }

            string machine = a.MachineLabel;
            Mode mode = a.State switch
            {
                MarkerState.Placed => Mode.Placed,
                MarkerState.Locked => Time.unscaledTime - _lockedAt < ConfirmSeconds ? Mode.Confirm : Mode.Aligned,
                MarkerState.Tracking => Mode.Tracking,
                _ => a.HasMarkerPose && a.Locked ? Mode.Aligned : Mode.Searching
            };
            if (mode == Mode.Searching && _mode != Mode.Searching) _searchingSince = Time.unscaledTime;
            _mode = mode;
            bool armed = Time.unscaledTime < _armedUntil;

            switch (mode)
            {
                case Mode.Searching:
                    Set(IconKind.Camera, ArtureUiTheme.Accent, "Point at the marker", $"on {machine}. Keep it flat, lit and fully in view.", -1f);
                    SetButton(Time.unscaledTime - _searchingSince > OfferPlaceAfter, IconKind.Pin, "Place here");
                    break;
                case Mode.Tracking:
                    Set(IconKind.Spinner, ArtureUiTheme.Info, $"Found {machine}", "Hold steady to lock…", a.LockProgress);
                    SetButton(false, IconKind.None, null);
                    break;
                case Mode.Confirm:
                    Set(IconKind.Check, ArtureUiTheme.Success, $"Locked on {machine}", "You can move freely now.", -1f);
                    SetButton(false, IconKind.None, null);
                    break;
                case Mode.Aligned:
                    Set(IconKind.Check, ArtureUiTheme.Success, "Aligned", machine, -1f);
                    SetButton(true, armed ? IconKind.Warning : IconKind.Gauge, armed ? "Tap to confirm" : "Re-align");
                    break;
                case Mode.Placed:
                    Set(IconKind.Pin, ArtureUiTheme.Warning, "Placed by hand", "Approximate. Scan the marker for an exact fit.", -1f);
                    SetButton(a.ImageTrackingAvailable, armed ? IconKind.Warning : IconKind.Camera, armed ? "Tap to confirm" : "Use marker");
                    break;
            }

            if (Time.unscaledTime < _noticeUntil && !string.IsNullOrEmpty(_notice))
                _detail.text = _notice;

            // The settled "Aligned" chip is quieter so the camera view stays clear.
            _group.alpha = Mathf.MoveTowards(_group.alpha, mode == Mode.Aligned && !armed && Time.unscaledTime >= _noticeUntil ? 0.72f : 1f, Time.unscaledDeltaTime * 3f);
        }

        private void Set(IconKind icon, Color tint, string title, string detail, float progress)
        {
            if (_icon.Kind != icon)
            {
                _icon.Kind = icon;
                _icon.rectTransform.localRotation = Quaternion.identity;
            }
            _icon.color = tint;
            if (_title.text != title) _title.text = title;
            if (_detail.text != detail) _detail.text = detail;
            bool showProgress = progress >= 0f;
            if (_progressGo.activeSelf != showProgress) _progressGo.SetActive(showProgress);
            if (showProgress) ArtureUiKit.SetProgress(_progressFill, progress, false);
        }

        private void SetButton(bool visible, IconKind icon, string label)
        {
            if (_primary.gameObject.activeSelf != visible) _primary.gameObject.SetActive(visible);
            if (!visible) return;
            if (_primary.Icon != null && _primary.Icon.Kind != icon) _primary.Icon.Kind = icon;
            if (_primary.Label != null && _primary.Label.text != label) _primary.Label.text = label;
        }

        private void OnPrimary()
        {
            var a = _alignment;
            if (a == null) return;
            switch (_mode)
            {
                case Mode.Searching:
                    a.PlaceInFront();
                    break;
                case Mode.Aligned:
                case Mode.Placed:
                    if (Time.unscaledTime < _armedUntil) { _armedUntil = -1f; a.Reacquire(); }
                    else _armedUntil = Time.unscaledTime + ArmSeconds;
                    break;
            }
        }
    }
}
