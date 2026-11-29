using System;
using System.Collections.Generic;
using System.Globalization;
using Arture.Procedures;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Arture.Calibration
{
    /// <summary>
    /// Debug-only controls to dial the machine onto the real one: position / rotation / size relative to the marker, lock,
    /// save as the machine's default, copy as JSON for the app defaults. Shown in the Editor, development builds, or with
    /// PlayerPrefs "arture.calibration.ui" = 1; never in a normal build. Tap CAL to open or close it.
    /// </summary>
    public sealed class CalibrationDebugPanel : MonoBehaviour
    {
        private sealed class Field
        {
            public string Label, Format;
            public float Fine, Medium, Coarse;
            public Func<MachineCalibration, float> Get;
            public Action<MachineCalibration, float> Set;
            public TextMeshProUGUI Value;
        }

        private static readonly string[] StepNames = { "Fine", "Medium", "Coarse" };

        private readonly UiMetrics _m = UiMetrics.Mobile;
        private readonly List<Field> _fields = new List<Field>();
        private Canvas _canvas;
        private CanvasScaler _scaler;
        private RectTransform _panel, _scrollContent;
        private GameObject _panelGo;
        private TextMeshProUGUI _status, _toast;
        private ArtureButton _lockButton, _stepButton;
        private int _step = 1; // medium
        private float _nextRefresh, _toastUntil;
        private bool _open;
        private MarkerAlignment _alignment;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (!CalibrationStores.DebugUiEnabled) return;
            if (FindAnyObjectByType<CalibrationDebugPanel>() != null || FindAnyObjectByType<MarkerAlignment>() == null) return;
            var go = new GameObject("[Arture Calibration Panel]");
            DontDestroyOnLoad(go);
            go.AddComponent<CalibrationDebugPanel>();
        }

        /// <summary>Snapshots/tests: render through a camera and optionally open the panel.</summary>
        public void UseCaptureCamera(Camera cam, bool open)
        {
            if (_canvas == null) Build();
            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.worldCamera = cam;
            _canvas.planeDistance = Mathf.Max(cam.nearClipPlane + 0.05f, 0.6f);
            // The scaler sizes itself to the editor window, not a render texture: for captures use 1 unit = 1 pixel
            // of the target (a 1080-wide target then matches a real phone at the 1080 reference).
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            _scaler.scaleFactor = 1f;
            SetOpen(open);
        }

        private void Awake() => Build();

        private void OnEnable() => PovCaptureService.CaptureVisibilityChanged += OnCaptureVisibility;
        private void OnDisable() => PovCaptureService.CaptureVisibilityChanged -= OnCaptureVisibility;
        private void OnCaptureVisibility(bool hidden) { if (_canvas != null) _canvas.enabled = !hidden; }

        // ------------------------------------------------------------------ build

        private void Build()
        {
            if (_canvas != null) return;
            var root = new GameObject("Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.layer = 5;
            root.transform.SetParent(transform, false);
            _canvas = root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 520; // above the debug console (500)
            _scaler = root.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            UpdateScaler();

            // CAL chip: always reachable, small, left edge.
            var chip = ArtureButton.Create(root.transform, _m, ButtonStyle.Secondary, IconKind.Gauge, "CAL", () => SetOpen(!_open));
            var chipRt = (RectTransform)chip.transform;
            chipRt.anchorMin = chipRt.anchorMax = new Vector2(0f, 0.5f);
            chipRt.pivot = new Vector2(0f, 0.5f);
            chipRt.anchoredPosition = new Vector2(12f, 0f);
            chip.Layout.ignoreLayout = true;
            chipRt.sizeDelta = new Vector2(190f, 104f);

            _panelGo = ArtureUiKit.Panel(root.transform, ArtureUiTheme.Panel, _m.Radius, "CalibrationPanel").gameObject;
            _panel = (RectTransform)_panelGo.transform;
            _panel.anchorMin = _panel.anchorMax = new Vector2(0f, 0.5f);
            _panel.pivot = new Vector2(0f, 0.5f);
            _panel.anchoredPosition = new Vector2(214f, 0f);
            _panel.sizeDelta = new Vector2(760f, 1200f);

            var col = _panelGo.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset(28, 28, 24, 24);
            col.spacing = 14;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;

            var header = ArtureUiKit.Row(_panel, "Header", 14f);
            var title = ArtureUiKit.Label(header.transform, "Calibration", _m.Title * 0.8f, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            ArtureUiKit.Flex(title, 1f);
            var close = ArtureButton.Create(header.transform, _m, ButtonStyle.Ghost, IconKind.Close, null, () => SetOpen(false));
            close.Layout.minWidth = close.Layout.preferredWidth = close.Layout.minHeight = close.Layout.preferredHeight = 76f;

            _status = ArtureUiKit.Label(_panel, "", _m.Caption, ArtureUiTheme.TextSecondary);

            // Scrollable body (landscape phones are short).
            var scrollGo = ArtureUiKit.Rect(_panel, "Scroll");
            var scrollLe = scrollGo.gameObject.AddComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 300f;
            var viewport = ArtureUiKit.Rect(scrollGo, "Viewport");
            ArtureUiKit.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vpImage = viewport.gameObject.AddComponent<Image>();
            vpImage.color = new Color(0f, 0f, 0f, 0.001f);
            var content = ArtureUiKit.Column(viewport, "Content", 12f);
            _scrollContent = (RectTransform)content.transform;
            _scrollContent.anchorMin = new Vector2(0f, 1f);
            _scrollContent.anchorMax = new Vector2(1f, 1f);
            _scrollContent.pivot = new Vector2(0.5f, 1f);
            _scrollContent.offsetMin = new Vector2(0f, _scrollContent.offsetMin.y);
            _scrollContent.offsetMax = new Vector2(0f, 0f);
            ArtureUiKit.FitHeight(content);
            var sr = scrollGo.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.viewport = viewport;
            sr.content = _scrollContent;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30f;

            _stepButton = ArtureButton.Create(_scrollContent, _m, ButtonStyle.Secondary, IconKind.Gauge, "Step size: " + StepNames[_step], CycleStep);
            RefreshStepLabel();

            AddField("Position X (m)", "0.000", 0.002f, 0.01f, 0.05f, c => c.posX, (c, v) => c.posX = v);
            AddField("Position Y (m)", "0.000", 0.002f, 0.01f, 0.05f, c => c.posY, (c, v) => c.posY = v);
            AddField("Position Z (m)", "0.000", 0.002f, 0.01f, 0.05f, c => c.posZ, (c, v) => c.posZ = v);
            AddField("Rotation X (°)", "0.0", 0.5f, 2f, 10f, c => c.rotX, (c, v) => c.rotX = v);
            AddField("Rotation Y (°)", "0.0", 0.5f, 2f, 10f, c => c.rotY, (c, v) => c.rotY = v);
            AddField("Rotation Z (°)", "0.0", 0.5f, 2f, 10f, c => c.rotZ, (c, v) => c.rotZ = v);
            AddField("Scale (×)", "0.000", 0.005f, 0.02f, 0.1f, c => c.scale, (c, v) => c.scale = v);

            var row1 = ArtureUiKit.Row(_scrollContent, "Actions1", 12f);
            _lockButton = ArtureButton.Create(row1.transform, _m, ButtonStyle.Primary, IconKind.Check, "Lock", ToggleLock);
            ArtureUiKit.Flex(_lockButton, 1f);
            ArtureUiKit.Flex(ArtureButton.Create(row1.transform, _m, ButtonStyle.Secondary, IconKind.Play, "Re-acquire", () => { Alignment()?.Reacquire(); Toast("Looking for the marker again"); }), 1f);

            var row2 = ArtureUiKit.Row(_scrollContent, "Actions2", 12f);
            ArtureUiKit.Flex(ArtureButton.Create(row2.transform, _m, ButtonStyle.Secondary, IconKind.Edit, "Reset", () => { Alignment()?.ResetToSaved(); Toast("Back to the saved values"); }), 1f);
            ArtureUiKit.Flex(ArtureButton.Create(row2.transform, _m, ButtonStyle.Secondary, IconKind.Trash, "Zero", () => { Alignment()?.ZeroCalibration(); Toast("Machine centred on the marker"); }), 1f);

            var row3 = ArtureUiKit.Row(_scrollContent, "Actions3", 12f);
            ArtureUiKit.Flex(ArtureButton.Create(row3.transform, _m, ButtonStyle.Primary, IconKind.Document, "Save default", SaveDefault), 1f);
            ArtureUiKit.Flex(ArtureButton.Create(row3.transform, _m, ButtonStyle.Secondary, IconKind.Note, "Copy JSON", CopyJson), 1f);

            ArtureUiKit.Flex(ArtureButton.Create(_scrollContent, _m, ButtonStyle.Ghost, IconKind.Camera, "Simulate marker in front of me", () => { Alignment()?.SimulateMarkerInFront(); Toast("Simulated marker placed"); }), 1f);

            _toast = ArtureUiKit.Label(_scrollContent, "", _m.Caption, ArtureUiTheme.Accent);
            SetOpen(false);
        }

        private void AddField(string label, string format, float fine, float medium, float coarse, Func<MachineCalibration, float> get, Action<MachineCalibration, float> set)
        {
            var field = new Field { Label = label, Format = format, Fine = fine, Medium = medium, Coarse = coarse, Get = get, Set = set };
            _fields.Add(field);

            var row = ArtureUiKit.Row(_scrollContent, "Row_" + label, 10f);
            var rowLe = row.gameObject.AddComponent<LayoutElement>();
            rowLe.minHeight = rowLe.preferredHeight = 92f;
            var name = ArtureUiKit.Label(row.transform, label, _m.Small, ArtureUiTheme.TextSecondary);
            ArtureUiKit.Flex(name, 1.3f);
            field.Value = ArtureUiKit.Label(row.transform, "0", _m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Right);
            field.Value.textWrappingMode = TextWrappingModes.NoWrap;
            var vLe = field.Value.gameObject.AddComponent<LayoutElement>();
            vLe.minWidth = vLe.preferredWidth = 150f;
            foreach (int dir in new[] { -1, 1 })
            {
                int d = dir;
                var b = ArtureButton.Create(row.transform, _m, ButtonStyle.Secondary, IconKind.None, d < 0 ? "−" : "+", null);
                b.Layout.minWidth = b.Layout.preferredWidth = 104f;
                b.Layout.minHeight = b.Layout.preferredHeight = 84f;
                if (b.Label != null) { b.Label.fontSize = 44f; b.Label.characterSpacing = 0f; }
                b.gameObject.AddComponent<HoldRepeat>().Init(() => Adjust(field, d));
            }
        }

        // ------------------------------------------------------------------ actions

        private MarkerAlignment Alignment()
        {
            if (_alignment == null) _alignment = MarkerAlignment.Instance;
            return _alignment;
        }

        private void Adjust(Field f, int direction)
        {
            var a = Alignment();
            if (a == null || !a.HasMachine) { Toast("No machine in the scene yet"); return; }
            float step = _step == 0 ? f.Fine : _step == 1 ? f.Medium : f.Coarse;
            f.Set(a.Calibration, f.Get(a.Calibration) + direction * step);
            a.MarkCalibrationEdited();
        }

        private void CycleStep()
        {
            _step = (_step + 1) % 3;
            RefreshStepLabel();
        }

        private void RefreshStepLabel() { if (_stepButton != null) _stepButton.Set(IconKind.Gauge, "Step size: " + StepNames[_step]); }

        private void ToggleLock()
        {
            var a = Alignment();
            if (a == null) return;
            if (a.Locked) { a.Unlock(); Toast("Unlocked: following the marker"); }
            else if (a.HasMarkerPose) { a.Lock(); Toast("Locked in space"); }
            else Toast("No marker seen yet");
        }

        private void SaveDefault()
        {
            var a = Alignment();
            if (a == null || !a.HasMachine) { Toast("No machine to save"); return; }
            a.SaveAsDefault();
            Toast("Saved as this machine's default on this device");
        }

        private void CopyJson()
        {
            var a = Alignment();
            if (a == null || !a.HasMachine) { Toast("No machine to copy"); return; }
            string json = a.ExportJson();
            GUIUtility.systemCopyBuffer = json;
            Debug.Log("[Calibration] Copied to clipboard (paste into Resources/MachineCalibrations.json to ship as the default):\n" + json);
            Toast("Copied JSON (also in the log)");
        }

        private void Toast(string text)
        {
            if (_toast == null) return;
            _toast.text = text;
            _toastUntil = Time.unscaledTime + 3.5f;
        }

        private void SetOpen(bool open)
        {
            _open = open;
            if (_panelGo != null) _panelGo.SetActive(open);
        }

        // ------------------------------------------------------------------ frame

        private void Update()
        {
            UpdateScaler();
            if (!_open) return;
            if (_toast != null && Time.unscaledTime > _toastUntil && _toast.text.Length > 0) _toast.text = "";
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.15f;
            Refresh();
        }

        /// <summary>Update the texts now (snapshots / tests; at runtime this happens a few times a second).</summary>
        public void RefreshNow()
        {
            Canvas.ForceUpdateCanvases();
            Refresh();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_panel);
            Canvas.ForceUpdateCanvases();
            Refresh();
        }

        private void Refresh()
        {
            var a = Alignment();
            string state = a == null ? "no alignment object in this scene" : a.State.ToString();
            string machine = a != null && a.HasMachine ? a.MachineId : "no machine found";
            string source = a != null && a.HasMachine ? a.CalibrationSource : "-";
            if (_status != null)
                _status.text = $"Marker: <b>{state}</b>" + (a != null && a.HasMarkerPose ? $" ({a.Source})" : "") + $"\nMachine: {machine}\nCalibration: {source}";
            if (_lockButton != null) _lockButton.Set(a != null && a.Locked ? IconKind.Play : IconKind.Check, a != null && a.Locked ? "Unlock" : "Lock");
            if (a != null)
                foreach (var f in _fields)
                    f.Value.text = f.Get(a.Calibration).ToString(f.Format, CultureInfo.InvariantCulture);

            // Keep the panel within the screen: as tall as its content, at most 92% of the canvas height.
            var canvasRt = (RectTransform)_canvas.transform;
            float canvasW = canvasRt.rect.width > 100f ? canvasRt.rect.width : (_scaler != null ? _scaler.referenceResolution.x : 1080f);
            float canvasH = canvasRt.rect.height > 100f ? canvasRt.rect.height : (_scaler != null ? _scaler.referenceResolution.y : 1920f);
            float maxHeight = canvasH * 0.92f;
            float want = 24f + 24f + 76f + 70f + Mathf.Max(_scrollContent.rect.height, 900f) + 56f;
            _panel.sizeDelta = new Vector2(Mathf.Clamp(canvasW - 260f, 520f, 760f), Mathf.Clamp(want, 420f, maxHeight));
        }

        // Short side is always 1080 units, like the other overlays.
        private void UpdateScaler()
        {
            if (_scaler == null || _scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize) return; // capture mode
            bool landscape = _canvas != null && _canvas.renderMode == RenderMode.ScreenSpaceCamera && _canvas.worldCamera != null
                ? _canvas.worldCamera.pixelWidth > _canvas.worldCamera.pixelHeight
                : Screen.width > Screen.height;
            _scaler.referenceResolution = landscape ? new Vector2(1920f, 1080f) : new Vector2(1080f, 1920f);
            _scaler.matchWidthOrHeight = landscape ? 1f : 0f;
        }
    }

    /// <summary>Fires once on press, then repeats while held (0.4 s delay, 9 per second).</summary>
    public sealed class HoldRepeat : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private Action _step;
        private bool _down;
        private float _next;

        public void Init(Action step) => _step = step;

        public void OnPointerDown(PointerEventData e)
        {
            _down = true;
            _step?.Invoke();
            _next = Time.unscaledTime + 0.4f;
        }

        public void OnPointerUp(PointerEventData e) => _down = false;
        public void OnPointerExit(PointerEventData e) => _down = false;
        private void OnDisable() => _down = false;

        private void Update()
        {
            if (!_down || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.11f;
            _step?.Invoke();
        }
    }
}
