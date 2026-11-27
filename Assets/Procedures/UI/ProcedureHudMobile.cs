using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Procedures
{
    /// <summary>
    /// Phone AR layout. Running: compact top step card (tap chevron to expand the step list) + bottom dock
    /// (activity pill, voice pill, Back / Log &amp; next / More). Proposed and Summary: bottom sheet over a scrim.
    /// Safe-area aware, orientation aware, avoids the debug overlay, lifts the sheet above the keyboard.
    /// </summary>
    public sealed class ProcedureHudMobile : IProcedureView
    {
        private const float MaxContentWidth = 1000f;
        private const float Margin = 28f;

        private readonly UiMetrics _m = UiMetrics.Mobile;
        private readonly ProcedureViewActions _actions;
        private readonly GameObject _canvasGo;
        private readonly Canvas _canvas;
        private readonly CanvasScaler _scaler;
        private readonly RectTransform _safe;

        private readonly RectTransform _top, _dock, _sheet, _sheetBody, _menu, _menuCatcher;
        private readonly CanvasGroup _topGroup, _dockGroup, _sheetScrimGroup, _activityGroup;
        private readonly Image _sheetScrim;
        private readonly StepHeaderWidget _header;
        private readonly StepListWidget _list;
        private readonly ArtureIcon _expandIcon;
        private readonly ControlBarWidget _controls;
        private readonly VoiceWidget _voice;
        private readonly PreStartWidget _preStart;
        private readonly SummaryWidget _summary;
        private readonly ConfirmDialogWidget _confirm;
        private readonly ToastWidget _toast;
        private readonly TextMeshProUGUI _activityText;
        private readonly ArtureIcon _activityIcon;
        private readonly ArtureSwitch _menuLogging;

        private ProcedureState _shownState = ProcedureState.Idle;
        private int _shownStep = -1;
        private bool _listExpanded;
        private float _activityHideAt = -1f;
        private Rect _lastSafe;
        private Vector2Int _lastScreen;
        private float _sheetLift;

        public ProcedureHudMobile(Transform parent, ProcedureViewActions actions)
        {
            _actions = actions;
            _canvasGo = new GameObject("Procedure HUD (Mobile)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            _canvasGo.transform.SetParent(parent, false);
            _canvasGo.layer = 5;
            _canvas = _canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 400;
            _scaler = _canvasGo.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(1080f, 1920f);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

            _safe = ArtureUiKit.Rect(_canvasGo.transform, "SafeArea");

            // ---------------- top step card
            var top = ArtureUiKit.Panel(_safe, ArtureUiTheme.Panel, _m.Radius, "TopCard");
            _top = top.rectTransform;
            _top.anchorMin = _top.anchorMax = new Vector2(0.5f, 1f);
            _top.pivot = new Vector2(0.5f, 1f);
            _topGroup = top.gameObject.AddComponent<CanvasGroup>();
            var topCol = top.gameObject.AddComponent<VerticalLayoutGroup>();
            topCol.padding = new RectOffset((int)_m.Padding, (int)_m.Padding, (int)(_m.Padding * 0.8f), (int)(_m.Padding * 0.8f));
            topCol.spacing = _m.Gap;
            topCol.childControlWidth = topCol.childControlHeight = true;
            topCol.childForceExpandWidth = true;
            topCol.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(top);

            var headRow = ArtureUiKit.Row(_top, "HeadRow", _m.Gap, TextAnchor.UpperLeft);
            _header = new StepHeaderWidget(headRow.transform, _m, true, true);
            ArtureUiKit.Flex(_header.Root, 1f);
            var expand = ArtureButton.Create(headRow.transform, _m, ButtonStyle.Ghost, IconKind.ChevronDown, null, ToggleList);
            expand.Layout.minWidth = expand.Layout.preferredWidth = expand.Layout.minHeight = expand.Layout.preferredHeight = _m.ButtonHeight * 0.72f;
            _expandIcon = expand.Icon;
            _list = new StepListWidget(_top, _m, actions, 0f);
            _list.Root.gameObject.SetActive(false);

            // ---------------- bottom dock
            var dockCol = ArtureUiKit.Column(_safe, "Dock", _m.Gap * 0.8f);
            _dock = (RectTransform)dockCol.transform;
            _dock.anchorMin = _dock.anchorMax = new Vector2(0.5f, 0f);
            _dock.pivot = new Vector2(0.5f, 0f);
            _dockGroup = dockCol.gameObject.AddComponent<CanvasGroup>();
            ArtureUiKit.FitHeight(dockCol);

            var activity = ArtureUiKit.Panel(_dock, ArtureUiTheme.PanelSunken, _m.Radius, "ActivityPill");
            activity.raycastTarget = false;
            _activityGroup = activity.gameObject.AddComponent<CanvasGroup>();
            var actRow = activity.gameObject.AddComponent<HorizontalLayoutGroup>();
            actRow.padding = new RectOffset((int)_m.Gap, (int)_m.Gap, (int)(_m.Gap * 0.5f), (int)(_m.Gap * 0.5f));
            actRow.spacing = _m.Gap * 0.6f;
            actRow.childAlignment = TextAnchor.MiddleLeft;
            actRow.childControlWidth = actRow.childControlHeight = true;
            actRow.childForceExpandWidth = actRow.childForceExpandHeight = false;
            _activityIcon = ArtureUiKit.Icon(activity.transform, IconKind.Sparkle, ArtureUiTheme.Accent, _m.Small);
            _activityText = ArtureUiKit.Label(activity.transform, "", _m.Small, ArtureUiTheme.TextPrimary);
            _activityText.maxVisibleLines = 1;
            ArtureUiKit.Flex(_activityText, 1f);
            _activityGroup.alpha = 0f;

            _voice = new VoiceWidget(_dock, _m, true);

            var controlsCard = ArtureUiKit.Panel(_dock, ArtureUiTheme.Panel, _m.Radius, "ControlsCard");
            var cc = controlsCard.gameObject.AddComponent<VerticalLayoutGroup>();
            cc.padding = new RectOffset((int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f));
            cc.childControlWidth = cc.childControlHeight = true;
            cc.childForceExpandWidth = true;
            cc.childForceExpandHeight = false;
            _controls = new ControlBarWidget(controlsCard.transform, _m, actions, true, ToggleMenu);

            // ---------------- more menu
            // Catcher and menu share a parent so the menu (last sibling) stays above the catcher.
            var catcher = ArtureUiKit.Image(_safe, new Color(0, 0, 0, 0.001f), null, "MenuCatcher");
            catcher.raycastTarget = true;
            _menuCatcher = catcher.rectTransform;
            ArtureUiKit.Stretch(_menuCatcher);
            catcher.gameObject.AddComponent<Button>().onClick.AddListener(CloseMenu);
            catcher.gameObject.SetActive(false);

            var menu = ArtureUiKit.Panel(_safe, ArtureUiTheme.PanelRaised, _m.Radius, "MoreMenu");
            _menu = menu.rectTransform;
            _menu.anchorMin = _menu.anchorMax = new Vector2(1f, 0f);
            _menu.pivot = new Vector2(1f, 0f);
            var mc = menu.gameObject.AddComponent<VerticalLayoutGroup>();
            mc.padding = new RectOffset((int)_m.Gap, (int)_m.Gap, (int)_m.Gap, (int)_m.Gap);
            mc.spacing = _m.Gap * 0.6f;
            mc.childControlWidth = mc.childControlHeight = true;
            mc.childForceExpandWidth = true;
            mc.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(menu);
            _menu.sizeDelta = new Vector2(_m.ButtonHeight * 5.6f, 0f);
            var logRow = ArtureUiKit.Row(_menu, "LogRow", _m.Gap);
            ArtureUiKit.Icon(logRow.transform, IconKind.Camera, ArtureUiTheme.TextPrimary, _m.IconSize * 0.85f);
            ArtureUiKit.Flex(ArtureUiKit.Label(logRow.transform, "Snapshot log", _m.Body, ArtureUiTheme.TextPrimary), 1f);
            _menuLogging = ArtureSwitch.Create(logRow.transform, _m);
            _menuLogging.Toggled += on => _actions.SetLogging?.Invoke(on);
            ArtureButton.Create(_menu, _m, ButtonStyle.Ghost, IconKind.Note, "Add a note", () => { CloseMenu(); _actions.NoteHint?.Invoke(); });
            ArtureButton.Create(_menu, _m, ButtonStyle.Danger, IconKind.Stop, "End procedure", () => { CloseMenu(); _confirm.Show(); });
            menu.gameObject.SetActive(false);

            // ---------------- sheet (pre-start / summary)
            _sheetScrim = ArtureUiKit.Image(_canvasGo.transform, ArtureUiTheme.Scrim, null, "SheetScrim");
            _sheetScrim.raycastTarget = true;
            ArtureUiKit.Stretch(_sheetScrim.rectTransform);
            _sheetScrimGroup = _sheetScrim.gameObject.AddComponent<CanvasGroup>();
            _sheetScrim.transform.SetSiblingIndex(0);

            var sheet = ArtureUiKit.Panel(_safe, ArtureUiTheme.Panel, _m.Radius * 1.2f, "Sheet");
            _sheet = sheet.rectTransform;
            _sheet.anchorMin = _sheet.anchorMax = new Vector2(0.5f, 0f);
            _sheet.pivot = new Vector2(0.5f, 0f);
            var sc = sheet.gameObject.AddComponent<VerticalLayoutGroup>();
            sc.padding = new RectOffset((int)_m.Padding, (int)_m.Padding, (int)(_m.Padding * 0.6f), (int)_m.Padding);
            sc.spacing = _m.Gap;
            sc.childControlWidth = sc.childControlHeight = true;
            sc.childForceExpandWidth = true;
            sc.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(sheet);
            var handle = ArtureUiKit.Panel(_sheet, ArtureUiTheme.Track, 6f, "Handle");
            handle.raycastTarget = false;
            var hle = handle.gameObject.AddComponent<LayoutElement>();
            hle.minHeight = hle.preferredHeight = 10f;
            hle.minWidth = hle.preferredWidth = 120f;
            hle.flexibleWidth = 0f;
            sc.childAlignment = TextAnchor.UpperCenter;
            _sheetBody = (RectTransform)ArtureUiKit.Column(_sheet, "SheetBody", 0f).transform;
            _preStart = new PreStartWidget(_sheetBody, _m, actions, false);
            _summary = new SummaryWidget(_sheetBody, _m, actions);

            // ---------------- overlays
            _confirm = new ConfirmDialogWidget(_canvasGo.transform, _m, "End this procedure?", "Everything done so far stays in the log.", "End", () => _actions.EndConfirmed?.Invoke());
            _toast = new ToastWidget(_canvasGo.transform, _m);
            _toast.Root.anchorMin = _toast.Root.anchorMax = new Vector2(1f, 1f);
            _toast.Root.pivot = new Vector2(1f, 1f);

            HideAllImmediate();
            Relayout(true);
        }

        // ------------------------------------------------------------------ IProcedureView

        public void Render(ProcedureViewModel vm)
        {
            var state = vm.State;
            _canvas.enabled = state != ProcedureState.Idle || _shownState != ProcedureState.Idle;

            switch (state)
            {
                case ProcedureState.Proposed:
                    _preStart.Root.gameObject.SetActive(true);
                    _summary.Root.gameObject.SetActive(false);
                    _preStart.Render(vm);
                    ShowRunning(false);
                    ShowSheet(true);
                    break;

                case ProcedureState.Running:
                    _header.Render(vm, _shownState == ProcedureState.Running);
                    _list.Render(vm);
                    _controls.Render(vm);
                    if (_menuLogging.IsOn != vm.Logging) _menuLogging.Set(vm.Logging, false);
                    ShowSheet(false);
                    ShowRunning(true);
                    if (vm.Current != _shownStep)
                    {
                        if (_listExpanded) _list.ScrollToCurrent(vm.Current, _shownStep >= 0);
                        if (_shownStep >= 0) UiMotion.Scale(_top, 0.985f, 1f, ArtureUiTheme.NormalSeconds); // subtle "step changed" pulse
                    }
                    break;

                case ProcedureState.Summary:
                    _preStart.Root.gameObject.SetActive(false);
                    _summary.Root.gameObject.SetActive(true);
                    _summary.Render(vm);
                    CloseMenu();
                    _confirm.Hide();
                    ShowRunning(false);
                    ShowSheet(true);
                    break;

                default:
                    CloseMenu();
                    _confirm.Hide();
                    ShowRunning(false);
                    ShowSheet(false);
                    _listExpanded = false;
                    break;
            }

            _shownState = state;
            _shownStep = state == ProcedureState.Running ? vm.Current : -1;
        }

        public void Tick(VoiceState voice, ProcedureViewModel vm)
        {
            Relayout(false);
            PositionToast();
            _voice.Tick(voice);
            _toast.Tick();
            if (vm != null && vm.State == ProcedureState.Running) _header.SetElapsed(vm.DurationText);
            if (_activityHideAt > 0f && Time.unscaledTime > _activityHideAt)
            {
                _activityHideAt = -1f;
                UiMotion.Fade(_activityGroup, 0f);
            }
            UpdateKeyboardLift();
            // Idle: switch the canvas off once every fade has finished (zero draw cost when no procedure is open).
            if (_shownState == ProcedureState.Idle && _canvas.enabled && _sheetScrimGroup.alpha <= 0.01f && _topGroup.alpha <= 0.01f
                && !_sheet.gameObject.activeSelf && !_toast.Root.gameObject.activeSelf)
                _canvas.enabled = false;
        }

        public void PushActivity(ActivityItem item)
        {
            if (item == null) return;
            _activityText.text = item.Text;
            _activityIcon.Kind = item.InProgress ? IconKind.Spinner : IconKind.Check;
            _activityIcon.color = item.InProgress ? ArtureUiTheme.Accent : ArtureUiTheme.Success;
            if (!item.InProgress) _activityIcon.rectTransform.localRotation = Quaternion.identity;
            UiMotion.Fade(_activityGroup, 1f, ArtureUiTheme.FastSeconds);
            _activityHideAt = Time.unscaledTime + (item.InProgress ? 6f : 2.8f);
        }

        public void ShowToast(ToastKind kind, string text)
        {
            _canvas.enabled = true;
            _toast.Show(kind, text);
        }

        public void SetCaptureHidden(bool hidden) => _canvasGo.SetActive(!hidden);

        public void Dispose()
        {
            _summary.ReleaseTextures();
            if (_canvasGo != null) Object.Destroy(_canvasGo);
        }

        // ------------------------------------------------------------------ visibility

        private void ShowRunning(bool show)
        {
            SetGroup(_topGroup, show);
            SetGroup(_dockGroup, show);
            if (!show) CloseMenu();
        }

        private void ShowSheet(bool show)
        {
            bool wasShown = _sheet.gameObject.activeSelf;
            SetGroup(_sheetScrimGroup, show);
            if (show)
            {
                _sheet.gameObject.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate(_sheet);
                if (!wasShown)
                {
                    float h = _sheet.rect.height;
                    UiMotion.Tween(_sheet, "slide", ArtureUiTheme.NormalSeconds, k => _sheet.anchoredPosition = new Vector2(0f, Mathf.Lerp(-h - 40f, _sheetLift, k)));
                }
            }
            else if (wasShown)
            {
                float h = _sheet.rect.height;
                UiMotion.Tween(_sheet, "slide", ArtureUiTheme.FastSeconds, k => _sheet.anchoredPosition = new Vector2(0f, Mathf.Lerp(_sheetLift, -h - 40f, k)),
                    () => _sheet.gameObject.SetActive(false));
            }
        }

        private static void SetGroup(CanvasGroup g, bool show)
        {
            g.blocksRaycasts = show;
            g.interactable = show;
            if (show && !g.gameObject.activeSelf) g.gameObject.SetActive(true);
            UiMotion.Fade(g, show ? 1f : 0f, ArtureUiTheme.FastSeconds);
        }

        private void HideAllImmediate()
        {
            _topGroup.alpha = _dockGroup.alpha = _sheetScrimGroup.alpha = 0f;
            _topGroup.blocksRaycasts = _dockGroup.blocksRaycasts = _sheetScrimGroup.blocksRaycasts = false;
            _sheet.gameObject.SetActive(false);
            _canvas.enabled = false;
        }

        private void ToggleList()
        {
            _listExpanded = !_listExpanded;
            _expandIcon.Kind = _listExpanded ? IconKind.ChevronUp : IconKind.ChevronDown;
            float max = Mathf.Min(_list.ContentHeight, _safe.rect.height * 0.42f);
            if (_listExpanded)
            {
                _list.Root.gameObject.SetActive(true);
                UiMotion.Tween(_list.Root, "height", ArtureUiTheme.NormalSeconds, k => _list.SetViewportHeight(Mathf.Lerp(0f, max, k)));
                _list.ScrollToCurrent(_shownStep, false);
            }
            else
            {
                float from = _list.Root.rect.height;
                UiMotion.Tween(_list.Root, "height", ArtureUiTheme.FastSeconds, k => _list.SetViewportHeight(Mathf.Lerp(from, 0f, k)),
                    () => _list.Root.gameObject.SetActive(false));
            }
        }

        private void ToggleMenu()
        {
            bool open = !_menu.gameObject.activeSelf;
            _menu.gameObject.SetActive(open);
            _menuCatcher.gameObject.SetActive(open);
            if (open)
            {
                _menuCatcher.SetAsLastSibling();
                _menu.SetAsLastSibling();
                UiMotion.Scale(_menu, 0.92f, 1f, ArtureUiTheme.FastSeconds);
            }
        }

        private void CloseMenu()
        {
            _menu.gameObject.SetActive(false);
            _menuCatcher.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ layout

        private void Relayout(bool force)
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            if (!force && screen == _lastScreen && safe == _lastSafe) return;
            _lastScreen = screen;
            _lastSafe = safe;
            if (screen.x <= 0 || screen.y <= 0) return;

            _scaler.matchWidthOrHeight = screen.x > screen.y ? 1f : 0f; // short side = 1080 units in both orientations
            _safe.anchorMin = new Vector2(safe.xMin / screen.x, safe.yMin / screen.y);
            _safe.anchorMax = new Vector2(safe.xMax / screen.x, safe.yMax / screen.y);
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            Canvas.ForceUpdateCanvases();

            float scale = Mathf.Max(0.01f, _canvas.scaleFactor);
            float width = Mathf.Min(_safe.rect.width - Margin * 2f, MaxContentWidth);
            float debugInset = ConvoAIDebugOverlay.TopInsetPixels / scale;

            _top.sizeDelta = new Vector2(width, _top.sizeDelta.y);
            _top.anchoredPosition = new Vector2(0f, -(Margin + debugInset));
            _dock.sizeDelta = new Vector2(width, _dock.sizeDelta.y);
            _dock.anchoredPosition = new Vector2(0f, Margin);
            _sheet.sizeDelta = new Vector2(Mathf.Min(_safe.rect.width, MaxContentWidth + Margin * 2f), _sheet.sizeDelta.y);
            _menu.anchoredPosition = new Vector2(-Margin - Mathf.Max(0f, (_safe.rect.width - Margin * 2f - width) * 0.5f), Margin + _m.ButtonHeight * 1.6f + _m.Gap * 2f);
            _debugInset = debugInset;
        }

        private float _debugInset;

        /// <summary>Toast sits just below the top card while running, otherwise near the top edge.</summary>
        private void PositionToast()
        {
            float top = Margin + _debugInset + (_shownState == ProcedureState.Running ? _top.rect.height + _m.Gap : 0f);
            float scale = Mathf.Max(0.01f, _canvas.scaleFactor);
            float safeTopInset = (Screen.height - Screen.safeArea.yMax) / scale;
            _toast.Root.anchoredPosition = new Vector2(-Margin, -(top + safeTopInset));
        }

        private void UpdateKeyboardLift()
        {
            float lift = 0f;
            if (_shownState == ProcedureState.Proposed && TouchScreenKeyboard.visible)
            {
                float scale = Mathf.Max(0.01f, _canvas.scaleFactor);
                lift = TouchScreenKeyboard.area.height / scale;
            }
            if (Mathf.Abs(lift - _sheetLift) < 1f) return;
            _sheetLift = lift;
            if (_sheet.gameObject.activeSelf) _sheet.anchoredPosition = new Vector2(0f, lift);
        }
    }
}
