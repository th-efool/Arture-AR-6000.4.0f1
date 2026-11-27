using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Arture.Procedures
{
    /// <summary>
    /// Head-locked-lazy world-space panels for VR/MR headsets (also usable on a phone for testing).
    /// Left: procedure panel (header, estimate, chips, source, step header, windowed step list, AI activity,
    /// AI assistant voice card, controls). Right: toast panel ("Capturing POV Snapshot for AI").
    /// Works with XR controller rays (TrackedDeviceGraphicRaycaster) and touch/mouse (GraphicRaycaster).
    /// </summary>
    public sealed class ProcedureHudSpatial : IProcedureView
    {
        private const float PanelWidth = 640f;
        private const float UnitsToMeters = 0.0011f;

        private readonly UiMetrics _m = UiMetrics.Spatial;
        private readonly ProcedureViewActions _actions;
        private readonly GameObject _panelGo, _toastGo;
        private readonly Canvas _panelCanvas;
        private readonly CanvasGroup _panelGroup;
        private readonly RectTransform _panel;

        private readonly GameObject _proposedSection, _runningSection, _summarySection;
        private readonly PreStartWidget _preStart;
        private readonly TextMeshProUGUI _runTitle, _estimate, _statusChip, _difficultyChip, _source;
        private readonly Image _statusChipBg;
        private readonly GameObject _sourceRow;
        private readonly StepHeaderWidget _header;
        private readonly StepListWidget _list;
        private readonly ActivityWidget _activity;
        private readonly VoiceWidget _voiceRunning, _voiceProposed;
        private readonly ControlBarWidget _controls;
        private readonly SummaryWidget _summary;
        private readonly ConfirmDialogWidget _confirm;
        private readonly ToastWidget _toast;
        private readonly SpatialFollower _panelFollower;

        private ProcedureState _shownState = ProcedureState.Idle;
        private int _shownStep = -1;
        private readonly System.Collections.Generic.List<ActivityItem> _activityItems = new System.Collections.Generic.List<ActivityItem>();

        public ProcedureHudSpatial(Transform parent, ProcedureViewActions actions)
        {
            _actions = actions;
            var cam = SpatialFollower.ResolveCamera();

            // ---------------- procedure panel canvas
            _panelGo = CreateWorldCanvas(parent, "Procedure Panel (Spatial)", new Vector2(PanelWidth, 1600f), cam, out _panelCanvas);
            _panelFollower = _panelGo.AddComponent<SpatialFollower>();
            _panelFollower.YawOffsetDegrees = -32f;
            _panelFollower.Distance = 0.9f;
            _panelFollower.Height = -0.08f;

            var panel = ArtureUiKit.Panel(_panelGo.transform, ArtureUiTheme.Panel, _m.Radius, "Panel");
            _panel = panel.rectTransform;
            _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 1f);
            _panel.pivot = new Vector2(0.5f, 1f);
            _panel.sizeDelta = new Vector2(PanelWidth, 0f);
            _panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
            var col = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset((int)_m.Padding, (int)_m.Padding, (int)_m.Padding, (int)_m.Padding);
            col.spacing = _m.Gap;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(panel);

            // Proposed
            var proposed = ArtureUiKit.Column(_panel, "Proposed", _m.Gap);
            _proposedSection = proposed.gameObject;
            _preStart = new PreStartWidget(proposed.transform, _m, actions, true);
            _voiceProposed = new VoiceWidget(proposed.transform, _m, false);

            // Running
            var running = ArtureUiKit.Column(_panel, "Running", _m.Gap);
            _runningSection = running.gameObject;
            var head = ArtureUiKit.Row(running.transform, "Head", _m.Gap, TextAnchor.MiddleLeft);
            ArtureUiKit.Icon(head.transform, IconKind.Tools, ArtureUiTheme.Accent, _m.Title * 1.5f);
            _runTitle = ArtureUiKit.Label(head.transform, "", _m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _runTitle.maxVisibleLines = 2;
            ArtureUiKit.Flex(_runTitle, 1f);

            var est = ArtureUiKit.Row(running.transform, "Estimate", _m.Gap * 0.6f);
            ArtureUiKit.Icon(est.transform, IconKind.Clock, ArtureUiTheme.Accent, _m.Body * 1.1f);
            _estimate = ArtureUiKit.Label(est.transform, "", _m.Body, ArtureUiTheme.TextPrimary);
            _estimate.textWrappingMode = TextWrappingModes.NoWrap;

            var chips = ArtureUiKit.Row(running.transform, "Chips", _m.Gap * 0.6f);
            _statusChip = ArtureUiKit.Chip(chips.transform, _m, IconKind.Check, "Running", ArtureUiTheme.Success, out _statusChipBg);
            _difficultyChip = ArtureUiKit.Chip(chips.transform, _m, IconKind.Gauge, "", ArtureUiTheme.Warning, out _);

            var src = ArtureUiKit.Row(running.transform, "Source", _m.Gap * 0.6f, TextAnchor.UpperLeft);
            _sourceRow = src.gameObject;
            ArtureUiKit.Icon(src.transform, IconKind.Document, ArtureUiTheme.TextSecondary, _m.Small * 1.2f);
            var srcCol = ArtureUiKit.Column(src.transform, "SourceText", 0f);
            ArtureUiKit.Flex(srcCol, 1f);
            ArtureUiKit.Label(srcCol.transform, "Knowledge Source:", _m.Caption, ArtureUiTheme.TextSecondary);
            _source = ArtureUiKit.Label(srcCol.transform, "", _m.Small, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _source.maxVisibleLines = 1;

            ArtureUiKit.Divider(running.transform);
            _header = new StepHeaderWidget(running.transform, _m, true, true);
            _list = new StepListWidget(running.transform, _m, actions, (_m.RowHeight + _m.Gap * 0.3f) * 5f);
            ArtureUiKit.Divider(running.transform);
            _activity = new ActivityWidget(running.transform, _m, 3, true);
            _voiceRunning = new VoiceWidget(running.transform, _m, false);
            _controls = new ControlBarWidget(running.transform, _m, actions, false, () => _confirm.Show());

            // Summary
            var summary = ArtureUiKit.Column(_panel, "Summary", _m.Gap);
            _summarySection = summary.gameObject;
            _summary = new SummaryWidget(summary.transform, _m, actions);

            // Confirm dialog covers the panel only
            _confirm = new ConfirmDialogWidget(_panel, _m, "End this procedure?", "Everything done so far stays in the log.", "End", () => _actions.EndConfirmed?.Invoke());
            _confirm.Root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            // ---------------- toast canvas (to the right of view)
            _toastGo = CreateWorldCanvas(parent, "Procedure Toast (Spatial)", new Vector2(560f, 200f), cam, out _);
            var toastFollower = _toastGo.AddComponent<SpatialFollower>();
            toastFollower.YawOffsetDegrees = 26f;
            toastFollower.Distance = 0.95f;
            toastFollower.Height = 0.02f;
            toastFollower.Anchor = new Vector2(0.5f, 0.5f);
            _toast = new ToastWidget(_toastGo.transform, _m);
            _toast.Root.anchorMin = _toast.Root.anchorMax = _toast.Root.pivot = new Vector2(0f, 0.5f);

            SetSection(ProcedureState.Idle);
            _panelGroup.alpha = 0f;
            _panelGo.SetActive(false);
        }

        private static GameObject CreateWorldCanvas(Transform parent, string name, Vector2 size, Camera cam, out Canvas canvas)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(TrackedDeviceGraphicRaycaster));
            go.transform.SetParent(parent, false);
            go.layer = 5;
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvas.sortingOrder = 300;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f; // crisp text at arm's length
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * UnitsToMeters;
            return go;
        }

        // ------------------------------------------------------------------ IProcedureView

        public void Render(ProcedureViewModel vm)
        {
            var state = vm.State;
            bool visible = state != ProcedureState.Idle;
            if (visible && !_panelGo.activeSelf)
            {
                _panelGo.SetActive(true);
                _panelFollower.SnapToView();
                UiMotion.Fade(_panelGroup, 1f);
                UiMotion.Scale(_panel, 0.96f, 1f);
            }
            else if (!visible && _panelGo.activeSelf)
            {
                _confirm.Hide();
                UiMotion.Fade(_panelGroup, 0f, ArtureUiTheme.FastSeconds, () => { if (_shownState == ProcedureState.Idle) _panelGo.SetActive(false); });
            }

            if (visible) SetSection(state);

            switch (state)
            {
                case ProcedureState.Proposed:
                    _preStart.Render(vm);
                    break;
                case ProcedureState.Running:
                    _runTitle.text = vm.Title;
                    _estimate.text = $"Estimated Time: <color=#FF8A1F><b>{vm.Estimate}</b></color>";
                    _statusChip.text = vm.Busy ? "Logging…" : "Running";
                    _statusChipBg.color = new Color(ArtureUiTheme.Success.r, ArtureUiTheme.Success.g, ArtureUiTheme.Success.b, 0.14f);
                    _difficultyChip.text = vm.Difficulty;
                    _sourceRow.SetActive(!string.IsNullOrWhiteSpace(vm.KnowledgeSource));
                    _source.text = vm.KnowledgeSource;
                    _header.Render(vm, _shownState == ProcedureState.Running);
                    _list.Render(vm);
                    _controls.Render(vm);
                    if (vm.Current != _shownStep) _list.ScrollToCurrent(vm.Current, _shownStep >= 0);
                    break;
                case ProcedureState.Summary:
                    _confirm.Hide();
                    _summary.Render(vm);
                    break;
            }

            _shownState = state;
            _shownStep = state == ProcedureState.Running ? vm.Current : -1;
        }

        public void Tick(VoiceState voice, ProcedureViewModel vm)
        {
            _toast.Tick();
            if (!_panelGo.activeSelf) return;
            if (_shownState == ProcedureState.Running)
            {
                _voiceRunning.Tick(voice);
                if (vm != null) _header.SetElapsed(vm.DurationText);
            }
            else if (_shownState == ProcedureState.Proposed)
            {
                _voiceProposed.Tick(voice);
            }
        }

        public void PushActivity(ActivityItem item)
        {
            if (item == null) return;
            if (_activityItems.Count > 0 && _activityItems[_activityItems.Count - 1].InProgress) _activityItems.RemoveAt(_activityItems.Count - 1);
            _activityItems.Add(item);
            if (_activityItems.Count > 6) _activityItems.RemoveAt(0);
            _activity.Render(_activityItems);
        }

        public void ShowToast(ToastKind kind, string text) => _toast.Show(kind, text);

        public void SetCaptureHidden(bool hidden)
        {
            // In VR the panels are in the rendered frame; hide them so the snapshot shows the work, not the UI.
            if (_panelGo != null) _panelCanvas.enabled = !hidden;
            if (_toastGo != null) _toastGo.GetComponent<Canvas>().enabled = !hidden;
        }

        public void Dispose()
        {
            _summary.ReleaseTextures();
            if (_panelGo != null) Object.Destroy(_panelGo);
            if (_toastGo != null) Object.Destroy(_toastGo);
        }

        private void SetSection(ProcedureState state)
        {
            _proposedSection.SetActive(state == ProcedureState.Proposed);
            _runningSection.SetActive(state == ProcedureState.Running);
            _summarySection.SetActive(state == ProcedureState.Summary);
        }
    }

    /// <summary>
    /// Keeps a world-space canvas at a comfortable spot relative to the head and only re-centres it when the user
    /// turns away (lazy follow), so it never swims with small head motion. Faces the user, upright.
    /// </summary>
    public sealed class SpatialFollower : MonoBehaviour
    {
        public float YawOffsetDegrees;
        public float Distance = 0.9f;
        public float Height = -0.05f;
        /// <summary>Pivot of the canvas to place at the target point (default: top-centre of the panel at eye height).</summary>
        public Vector2 Anchor = new Vector2(0.5f, 0.78f);
        public float RecenterAngle = 38f;
        public float RecenterDistance = 0.6f;
        public float Smoothing = 6f;

        private float _targetYaw;
        private Vector3 _targetHead;
        private bool _initialized;

        public static Camera ResolveCamera()
        {
            if (Camera.main != null) return Camera.main;
            return FindAnyObjectByType<Camera>();
        }

        public void SnapToView()
        {
            var cam = ResolveCamera();
            if (cam == null) return;
            Retarget(cam.transform);
            Apply(1f);
        }

        private void LateUpdate()
        {
            var cam = ResolveCamera();
            if (cam == null) return;
            var head = cam.transform;
            if (!_initialized) { Retarget(head); Apply(1f); return; }

            float yaw = head.eulerAngles.y;
            if (Mathf.Abs(Mathf.DeltaAngle(_targetYaw, yaw)) > RecenterAngle || Vector3.Distance(_targetHead, head.position) > RecenterDistance)
                Retarget(head);
            Apply(1f - Mathf.Exp(-Smoothing * Time.unscaledDeltaTime));

            var canvas = GetComponent<Canvas>();
            if (canvas != null && canvas.worldCamera != cam) canvas.worldCamera = cam;
        }

        private void Retarget(Transform head)
        {
            _targetYaw = head.eulerAngles.y;
            _targetHead = head.position;
            _initialized = true;
        }

        private void Apply(float t)
        {
            var rot = Quaternion.Euler(0f, _targetYaw + YawOffsetDegrees, 0f);
            Vector3 point = _targetHead + rot * Vector3.forward * Distance + Vector3.up * Height;

            var rt = (RectTransform)transform;
            Vector3 size = new Vector3(rt.rect.width * rt.lossyScale.x, rt.rect.height * rt.lossyScale.y, 0f);
            Quaternion face = Quaternion.LookRotation(Flat(point - _targetHead), Vector3.up);
            Vector3 pivotOffset = face * new Vector3((rt.pivot.x - Anchor.x) * size.x, (rt.pivot.y - Anchor.y) * size.y, 0f);
            Vector3 pos = point + pivotOffset;

            transform.position = Vector3.Lerp(transform.position, pos, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, face, t);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized;
        }
    }
}
