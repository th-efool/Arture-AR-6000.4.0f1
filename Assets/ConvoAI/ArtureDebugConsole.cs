using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Procedures
{
    /// <summary>
    /// Voice debug console built as real UI (UGUI) so it works everywhere the app does:
    /// a screen-space canvas on phones and a head-following world-space panel in VR/MR, where the old IMGUI overlay
    /// is not drawn at all. <see cref="ConvoAIDebugOverlay"/> stays the data source (logs, status, commands) and stops
    /// drawing while this console is active.
    ///
    /// Collapsed: one small pill (connection dot, tap-to-speak, logs button with an issue badge).
    /// Expanded: status tiles, live "You / AI" strip, filterable log, quick prompts, talk button, text input.
    /// </summary>
    public sealed class ArtureDebugConsole : MonoBehaviour
    {
        private DebugConsoleView _view;
        private ProcedureLayoutMode _layout = ProcedureLayoutMode.Auto;
        private bool _expanded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (FindAnyObjectByType<ArtureDebugConsole>() != null) return;
            var go = new GameObject("[Arture Debug Console]");
            DontDestroyOnLoad(go);
            go.AddComponent<ArtureDebugConsole>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            ConvoAIDebugOverlay.ExternalUiActive = true;
            PovCaptureService.CaptureVisibilityChanged += OnCaptureVisibility;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            PovCaptureService.CaptureVisibilityChanged -= OnCaptureVisibility;
            ConvoAIDebugOverlay.ExternalUiActive = false;
            ConvoAIDebugOverlay.SetTopInset(0f);
            _view?.Dispose();
            _view = null;
        }

        private void OnCaptureVisibility(bool hidden) => _view?.SetCaptureHidden(hidden);

        public static ArtureDebugConsole Instance { get; private set; }

        /// <summary>Opens or collapses the console (it starts collapsed so it never covers the camera view).</summary>
        public void SetExpanded(bool expanded)
        {
            _expanded = expanded;
            _view?.SetExpanded(expanded);
        }

        public bool IsExpanded => _expanded;

        private void Update()
        {
            var controller = ProcedureController.Instance;
            var wanted = ProcedureHud.ResolveLayout(controller != null ? controller.LayoutMode : ProcedureLayoutMode.Auto);
            if (_view == null || wanted != _layout)
            {
                _view?.Dispose();
                _layout = wanted;
                _view = new DebugConsoleView(transform, wanted == ProcedureLayoutMode.Spatial, _expanded, on => _expanded = on);
            }
            _view.Tick(ConvoAIDebugOverlay.Instance);
        }
    }

    /// <summary>The console's widgets and layout for one layout mode (phone screen or world-space).</summary>
    internal sealed class DebugConsoleView
    {
        private enum Filter { All, Chat, Tools, Issues }
        private enum Kind { Info, User, Ai, Tool, Warn, Error }

        private struct Tile { public Image Dot; public TextMeshProUGUI Value; }

        private sealed class LogRow
        {
            public GameObject Go;
            public Image Bg, Bar;
            public TextMeshProUGUI Label;
        }

        private const float Margin = 28f;
        private const float MaxPanelWidth = 1000f;
        private const float SpatialPanelWidth = 640f;
        // About 0.63 m tall: the bottom edge stays within ~32° below the gaze, so it is readable without tilting the head far.
        private const float SpatialPanelHeight = 700f;

        private static readonly (string label, string prompt)[] Prompts =
        {
            ("Parts", "List the components of this centrifugal water pump."),
            ("Impeller", "Highlight the impeller and describe its maintenance inspection."),
            ("Seal RAG", "Search the manual for mechanical seal troubleshooting and torque specs."),
            ("Procedures", "Which stored procedures do you have for this pump? Name them briefly."),
            ("Rotate 45°", "Rotate the machine 45 degrees on the Y axis.")
        };

        private readonly bool _spatial;
        private readonly UiMetrics _m;
        private readonly Action<bool> _onExpanded;
        private readonly GameObject _root;
        private readonly Canvas _canvas;
        private readonly CanvasScaler _scaler;
        private readonly RectTransform _safe, _pill, _panel;
        private readonly CanvasGroup _pillGroup, _panelGroup;

        private readonly Image _pillDot, _headerDot, _badge;
        private readonly TextMeshProUGUI _badgeText, _stripUser, _stripAi, _emptyText;
        private readonly ArtureButton _pillMic, _pillLogs, _mute, _speak, _mode, _send, _stop;
        private readonly ArtureButton[] _filterButtons = new ArtureButton[4];
        private readonly List<ArtureButton> _promptButtons = new List<ArtureButton>();
        private readonly Tile _relay, _mic, _tools, _voice;
        private readonly GameObject _tilesRow2, _strip, _promptsRow, _empty;
        private readonly ScrollRect _scroll;
        private readonly RectTransform _content;
        private readonly List<LogRow> _rows = new List<LogRow>();
        private readonly TMP_InputField _input;

        private ConvoAIDebugOverlay _overlay;
        private Filter _filter = Filter.All;
        private bool _expanded;
        private bool _logDirty = true;
        private int _seenVersion = -1;
        private int _issues;
        private string _pillKey, _speakKey, _modeText;
        private bool? _canSend, _promptsEnabled, _muteState;
        private Vector2Int _lastScreen;
        private Rect _lastSafe;
        private float _lastLift = -1f;

        public DebugConsoleView(Transform parent, bool spatial, bool startExpanded, Action<bool> onExpanded)
        {
            _spatial = spatial;
            _m = spatial ? UiMetrics.Spatial : UiMetrics.Mobile;
            _onExpanded = onExpanded;
            float g = _m.Gap;

            // ---------------- canvas
            if (spatial)
            {
                var cam = SpatialFollower.ResolveCamera();
                _root = ProcedureHudSpatial.CreateWorldCanvas(parent, "Debug Console (Spatial)", new Vector2(SpatialPanelWidth, 1000f), cam, out _canvas, new Vector2(0.5f, 1f), 320);
                var follower = _root.AddComponent<SpatialFollower>();
                follower.YawOffsetDegrees = 24f;
                follower.Distance = 1.05f;
                follower.Height = -0.04f; // top edge just under eye level; the toast sits above this
                follower.Anchor = new Vector2(0.5f, 1f);
                _safe = (RectTransform)_root.transform;
            }
            else
            {
                _root = new GameObject("Debug Console (Mobile)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                _root.transform.SetParent(parent, false);
                _root.layer = 5;
                _canvas = _root.GetComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 500; // above the procedure HUD (400)
                _scaler = _root.GetComponent<CanvasScaler>();
                _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                _scaler.referenceResolution = new Vector2(1080f, 1920f);
                _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                _safe = ArtureUiKit.Rect(_root.transform, "SafeArea");
            }

            // ---------------- collapsed pill
            var pill = ArtureUiKit.Panel(_safe, ArtureUiTheme.Panel, _m.Radius * 0.9f, "Pill");
            _pill = pill.rectTransform;
            if (spatial) Arture.Spatial.SpatialPresenter.RegisterReserved(_pill); // headset panels keep clear of the console pill
            _pill.anchorMin = _pill.anchorMax = spatial ? new Vector2(0.5f, 1f) : new Vector2(0f, 1f);
            _pill.pivot = spatial ? new Vector2(0.5f, 1f) : new Vector2(0f, 1f);
            _pillGroup = pill.gameObject.AddComponent<CanvasGroup>();
            var pillRow = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
            pillRow.padding = new RectOffset((int)(g * 0.9f), (int)(g * 0.55f), (int)(g * 0.55f), (int)(g * 0.55f));
            pillRow.spacing = g * 0.5f;
            pillRow.childAlignment = TextAnchor.MiddleLeft;
            pillRow.childControlWidth = pillRow.childControlHeight = true;
            pillRow.childForceExpandWidth = pillRow.childForceExpandHeight = false;
            var pillFit = pill.gameObject.AddComponent<ContentSizeFitter>();
            pillFit.horizontalFit = pillFit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _pillDot = Dot(pill.transform, _m.Small * 0.6f);
            _pillMic = ArtureButton.Create(pill.transform, _m, ButtonStyle.Icon, IconKind.Mic, null, ToggleSpeak);
            _pillMic.DebounceSeconds = 0.2f;
            SizeButton(_pillMic, _m.ButtonHeight * 0.72f, _m.ButtonHeight * 0.72f);
            _pillLogs = ArtureButton.Create(pill.transform, _m, ButtonStyle.Icon, IconKind.Terminal, null, () => SetExpanded(true));
            SizeButton(_pillLogs, _m.ButtonHeight * 0.72f, _m.ButtonHeight * 0.72f);
            _badge = ArtureUiKit.Image(_pillLogs.transform, ArtureUiTheme.Danger, ArtureUiSprites.Circle(), "Badge");
            _badge.raycastTarget = false;
            var badgeLe = _badge.gameObject.AddComponent<LayoutElement>();
            badgeLe.ignoreLayout = true;
            var brt = _badge.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 1f);
            brt.sizeDelta = new Vector2(_m.Small * 1.15f, _m.Small * 1.15f);
            brt.anchoredPosition = new Vector2(g * 0.25f, g * 0.25f);
            _badgeText = ArtureUiKit.Label(_badge.transform, "", _m.Caption * 0.95f, new Color32(0x2A, 0x0B, 0x0B, 0xFF), FontStyles.Bold, TextAlignmentOptions.Center);
            ArtureUiKit.Stretch(_badgeText.rectTransform);
            _badgeText.textWrappingMode = TextWrappingModes.NoWrap;
            _badge.gameObject.SetActive(false);

            // ---------------- expanded panel
            // Opaque (the shared panel colour is 94% opaque): the procedure dock underneath must not show through.
            var panel = ArtureUiKit.Panel(_safe, new Color32(0x26, 0x28, 0x2D, 0xFF), _m.Radius, "Panel");
            _panel = panel.rectTransform;
            _panelGroup = panel.gameObject.AddComponent<CanvasGroup>();
            var col = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset((int)(_m.Padding * 0.7f), (int)(_m.Padding * 0.7f), (int)(_m.Padding * 0.6f), (int)(_m.Padding * 0.6f));
            col.spacing = g * 0.8f;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            if (spatial)
            {
                _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 1f);
                _panel.pivot = new Vector2(0.5f, 1f);
                _panel.sizeDelta = new Vector2(SpatialPanelWidth, SpatialPanelHeight);
                _panel.anchoredPosition = Vector2.zero;
            }
            else
            {
                _panel.pivot = new Vector2(0.5f, 0.5f);
            }

            // header
            var header = ArtureUiKit.Row(_panel, "Header", g * 0.6f, TextAnchor.MiddleLeft);
            _headerDot = Dot(header.transform, _m.Small * 0.6f);
            ArtureUiKit.Flex(ArtureUiKit.Label(header.transform, "Voice console", _m.Title * 0.72f, ArtureUiTheme.TextPrimary, FontStyles.Bold), 1f);
            _mute = ArtureButton.Create(header.transform, _m, ButtonStyle.Icon, IconKind.Mic, null, ToggleMute);
            SizeButton(_mute, _m.ButtonHeight * 0.72f, _m.ButtonHeight * 0.72f);
            var clear = ArtureButton.Create(header.transform, _m, ButtonStyle.Icon, IconKind.Trash, null, () => { _overlay?.ClearLogs(); });
            SizeButton(clear, _m.ButtonHeight * 0.72f, _m.ButtonHeight * 0.72f);
            var close = ArtureButton.Create(header.transform, _m, ButtonStyle.Icon, IconKind.Close, null, () => SetExpanded(false));
            SizeButton(close, _m.ButtonHeight * 0.72f, _m.ButtonHeight * 0.72f);

            // status tiles
            var tiles1 = ArtureUiKit.Row(_panel, "Tiles1", g * 0.6f);
            tiles1.childForceExpandWidth = true;
            // Tile heights are fixed per row (a force-expanded row would claim all the free height from the log).
            // Relay and Mic can need two lines; Tools and Voice are always short.
            _relay = MakeTile(tiles1.transform, "Relay", 2);
            _mic = MakeTile(tiles1.transform, "Mic", 2);
            var tiles2 = ArtureUiKit.Row(_panel, "Tiles2", g * 0.6f);
            tiles2.childForceExpandWidth = true;
            _tilesRow2 = tiles2.gameObject;
            _tools = MakeTile(tiles2.transform, "Tools", 1);
            _voice = MakeTile(tiles2.transform, "Voice", 1);

            // live conversation strip
            var strip = ArtureUiKit.Panel(_panel, ArtureUiTheme.PanelSunken, _m.Radius * 0.5f, "Live");
            strip.raycastTarget = false;
            _strip = strip.gameObject;
            var stripCol = strip.gameObject.AddComponent<VerticalLayoutGroup>();
            stripCol.padding = new RectOffset((int)(g * 0.9f), (int)(g * 0.9f), (int)(g * 0.6f), (int)(g * 0.6f));
            stripCol.spacing = 4f;
            stripCol.childControlWidth = stripCol.childControlHeight = true;
            stripCol.childForceExpandWidth = true;
            stripCol.childForceExpandHeight = false;
            _stripUser = ArtureUiKit.Label(strip.transform, "", _m.Small * 0.95f, ArtureUiTheme.TextSecondary);
            _stripUser.maxVisibleLines = 2;
            _stripAi = ArtureUiKit.Label(strip.transform, "", _m.Small * 0.95f, ArtureUiTheme.TextPrimary);
            _stripAi.maxVisibleLines = 2;

            // filters
            var filters = ArtureUiKit.Row(_panel, "Filters", g * 0.5f);
            string[] filterLabels = { "All", "Chat", "Tools", "Issues" };
            for (int i = 0; i < 4; i++)
            {
                var f = (Filter)i;
                var b = ArtureButton.Create(filters.transform, _m, ButtonStyle.Ghost, IconKind.None, filterLabels[i], () => SetFilter(f));
                b.DebounceSeconds = 0.1f;
                b.Label.fontSize = _m.Small * 0.95f;
                SizeButton(b, -1f, _m.ButtonHeight * 0.52f);
                _filterButtons[i] = b;
            }

            // log
            var logBg = ArtureUiKit.Panel(_panel, ArtureUiTheme.PanelSunken, _m.Radius * 0.5f, "Log");
            var logLe = logBg.gameObject.AddComponent<LayoutElement>();
            logLe.flexibleHeight = 1f;
            logLe.minHeight = _m.RowHeight * (spatial ? 2.5f : 3f);
            _scroll = logBg.gameObject.AddComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;
            var viewport = ArtureUiKit.Rect(logBg.transform, "Viewport");
            ArtureUiKit.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            _scroll.viewport = viewport;
            var contentCol = ArtureUiKit.Column(viewport, "Content", g * 0.25f, new RectOffset(0, 0, (int)(g * 0.4f), (int)(g * 0.4f)));
            _content = (RectTransform)contentCol.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            ArtureUiKit.FitHeight(contentCol);
            _scroll.content = _content;
            _emptyText = ArtureUiKit.Label(logBg.transform, "No events yet", _m.Small, ArtureUiTheme.TextMuted, FontStyles.Italic, TextAlignmentOptions.Center);
            ArtureUiKit.Stretch(_emptyText.rectTransform);
            _empty = _emptyText.gameObject;

            // quick prompts (horizontal scroll)
            var promptsRoot = ArtureUiKit.Rect(_panel, "Prompts");
            _promptsRow = promptsRoot.gameObject;
            var promptsLe = promptsRoot.gameObject.AddComponent<LayoutElement>();
            promptsLe.minHeight = promptsLe.preferredHeight = _m.ButtonHeight * 0.6f;
            var promptScroll = promptsRoot.gameObject.AddComponent<ScrollRect>();
            promptScroll.vertical = false;
            promptScroll.horizontal = true;
            promptScroll.movementType = ScrollRect.MovementType.Clamped;
            promptScroll.scrollSensitivity = 30f;
            var pv = ArtureUiKit.Rect(promptsRoot, "Viewport");
            ArtureUiKit.Stretch(pv);
            pv.gameObject.AddComponent<RectMask2D>();
            var pvImg = pv.gameObject.AddComponent<Image>();
            pvImg.color = new Color(0f, 0f, 0f, 0.001f);
            promptScroll.viewport = pv;
            var promptRow = ArtureUiKit.Row(pv, "Chips", g * 0.5f);
            promptRow.childForceExpandHeight = true;
            var prt = (RectTransform)promptRow.transform;
            prt.anchorMin = new Vector2(0f, 0f);
            prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0f, 0.5f);
            prt.offsetMin = prt.offsetMax = Vector2.zero;
            var promptFit = promptRow.gameObject.AddComponent<ContentSizeFitter>();
            promptFit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            promptScroll.content = prt;
            foreach (var p in Prompts)
            {
                string text = p.prompt;
                var b = ArtureButton.Create(promptRow.transform, _m, ButtonStyle.Ghost, IconKind.Sparkle, p.label, () => { _overlay?.SendText(text); });
                b.Label.fontSize = _m.Small;
                SizeButton(b, -1f, _m.ButtonHeight * 0.6f);
                _promptButtons.Add(b);
            }

            // talk row
            var speakRow = ArtureUiKit.Row(_panel, "SpeakRow", g * 0.6f);
            _speak = ArtureButton.Create(speakRow.transform, _m, ButtonStyle.Primary, IconKind.Mic, "Tap to speak", ToggleSpeak);
            _speak.DebounceSeconds = 0.2f;
            ArtureUiKit.Flex(_speak, 1f);
            _mode = ArtureButton.Create(speakRow.transform, _m, ButtonStyle.Ghost, IconKind.None, "Hands-free", TogglePtt);
            _mode.Label.fontSize = _m.Small;

            // input row
            var inputRow = ArtureUiKit.Row(_panel, "InputRow", g * 0.6f);
            _input = CreateInput(inputRow.transform);
            _send = ArtureButton.Create(inputRow.transform, _m, ButtonStyle.Primary, IconKind.Send, null, SendInput);
            SizeButton(_send, _m.ButtonHeight * 0.8f, _m.ButtonHeight * 0.8f);
            _stop = ArtureButton.Create(inputRow.transform, _m, ButtonStyle.Danger, IconKind.Stop, null, () => _overlay?.InterruptAgent());
            SizeButton(_stop, _m.ButtonHeight * 0.8f, _m.ButtonHeight * 0.8f);
            _stop.gameObject.SetActive(false);
            // In a headset the voice is the input (the talk button and quick prompts remain); a typed-message row would
            // only take log space and needs the system keyboard.
            if (spatial) inputRow.gameObject.SetActive(false);

            // initial state, no animation
            _expanded = startExpanded;
            _pill.gameObject.SetActive(!_expanded);
            _pillGroup.alpha = _expanded ? 0f : 1f;
            _panel.gameObject.SetActive(_expanded);
            _panelGroup.alpha = _expanded ? 1f : 0f;
            SetFilter(Filter.All);
            if (!_spatial) Relayout(true);
        }

        // ------------------------------------------------------------------ lifecycle

        public void SetCaptureHidden(bool hidden) => _root.SetActive(!hidden);

        public void Dispose()
        {
            ConvoAIDebugOverlay.SetTopInset(0f);
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }

        public void Tick(ConvoAIDebugOverlay overlay)
        {
            _overlay = overlay;
            if (_scaler != null) Relayout(false);

            var s = overlay != null ? overlay.GetStatus() : default;
            bool has = overlay != null;
            var relayColor = has ? LevelColor(s.RelayLevel) : ArtureUiTheme.Danger;

            if (has && overlay.LogVersion != _seenVersion)
            {
                _seenVersion = overlay.LogVersion;
                CountIssues(overlay);
                _logDirty = true;
            }
            if (_expanded && _logDirty && has) RebuildLog(overlay);

            // pill
            _pillDot.color = relayColor;
            UpdateMicButton(_pillMic, s);
            if (!_spatial && !_expanded)
                ConvoAIDebugOverlay.SetTopInset((Margin + _pill.rect.height + 8f) * Mathf.Max(0.01f, _canvas.scaleFactor));
            else
                ConvoAIDebugOverlay.SetTopInset(0f);

            if (!_expanded) return;

            // header + tiles
            _headerDot.color = relayColor;
            SetTile(_relay, has ? s.RelayText : "No debug overlay", relayColor);
            Color micColor = s.MicMuted ? ArtureUiTheme.Danger : has ? LevelColor(s.MicLevel) : ArtureUiTheme.TextMuted;
            SetTile(_mic, s.MicMuted ? "Muted" : (s.MicText ?? "–"), micColor);
            if (s.ToolCount > 0) SetTile(_tools, s.ToolCount + " bound", ArtureUiTheme.Success);
            else SetTile(_tools, s.ToolCount == 0 ? "None" : "Unknown", s.ToolCount == 0 ? ArtureUiTheme.Danger : ArtureUiTheme.Warning);
            if (s.Listening) SetTile(_voice, $"Listening {s.ListeningSeconds:F1}s", ArtureUiTheme.Success);
            else if (s.UserActive) SetTile(_voice, "You are speaking", ArtureUiTheme.Success);
            else if (s.AgentSpeaking) SetTile(_voice, "AI speaking", ArtureUiTheme.Accent);
            else SetTile(_voice, "Idle", ArtureUiTheme.TextMuted);

            // mute toggle
            if (_muteState != s.MicMuted)
            {
                _muteState = s.MicMuted;
                _mute.Set(s.MicMuted ? IconKind.MicOff : IconKind.Mic, null);
                _mute.SetStyle(s.MicMuted ? ButtonStyle.Danger : ButtonStyle.Icon);
            }

            // live strip
            string u = Tail(Clean(s.LastUser), 140), a = Tail(Clean(s.LastAgent), 160);
            // The strip repeats the newest chat lines of the log, so the short VR panel and landscape phones skip it.
            bool showStrip = !_spatial && !IsCompact() && (u.Length > 0 || a.Length > 0);
            if (_strip.activeSelf != showStrip) _strip.SetActive(showStrip);
            if (showStrip)
            {
                SetText(_stripUser, u.Length > 0 ? $"<color=#71717A>You</color>   <noparse>{u}</noparse>" : string.Empty);
                SetText(_stripAi, a.Length > 0 ? $"<color=#FF8A1F>AI</color>   <noparse>{a}</noparse>" : string.Empty);
                _stripUser.gameObject.SetActive(u.Length > 0);
                _stripAi.gameObject.SetActive(a.Length > 0);
            }

            // talk button
            string speakKey = s.Listening ? "L" : s.AgentSpeaking ? "A" : "I";
            if (s.Listening)
            {
                _speak.Set(IconKind.Stop, $"Stop & send · {s.ListeningSeconds:F1}s");
                _speakKey = "L";
                _speak.SetStyle(ButtonStyle.Danger);
            }
            else if (_speakKey != speakKey)
            {
                _speakKey = speakKey;
                _speak.SetStyle(ButtonStyle.Primary);
                _speak.Set(IconKind.Mic, s.AgentSpeaking ? "Tap to talk" : "Tap to speak");
            }
            string modeText = s.PushToTalk ? "Push to talk" : "Hands-free";
            if (_modeText != modeText) { _modeText = modeText; _mode.Set(IconKind.None, modeText); }

            // input row + prompts
            bool canSend = s.SessionReady;
            if (_promptsEnabled != canSend)
            {
                _promptsEnabled = canSend;
                foreach (var b in _promptButtons) b.SetInteractable(canSend);
            }
            bool sendable = canSend && !string.IsNullOrWhiteSpace(_input.text);
            if (_canSend != sendable) { _canSend = sendable; _send.SetInteractable(sendable); }
            if (_stop.gameObject.activeSelf != s.AgentSpeaking) _stop.gameObject.SetActive(s.AgentSpeaking);
        }

        // ------------------------------------------------------------------ expand / filter

        public void SetExpanded(bool on)
        {
            if (_expanded == on) return;
            _expanded = on;
            _onExpanded?.Invoke(on);
            Show(_pillGroup, !on);
            Show(_panelGroup, on);
            if (on)
            {
                UiMotion.Scale(_panel, 0.97f, 1f, ArtureUiTheme.NormalSeconds);
                if (_overlay != null && _logDirty) RebuildLog(_overlay);
                if (_scaler != null) Relayout(true);
            }
            else if (_input != null)
            {
                _input.DeactivateInputField();
            }
        }

        private static void Show(CanvasGroup g, bool show)
        {
            g.blocksRaycasts = g.interactable = show;
            if (show) g.gameObject.SetActive(true);
            UiMotion.Fade(g, show ? 1f : 0f, ArtureUiTheme.FastSeconds, () => { if (!show && g != null) g.gameObject.SetActive(false); });
        }

        private void SetFilter(Filter f)
        {
            _filter = f;
            for (int i = 0; i < _filterButtons.Length; i++)
            {
                bool active = i == (int)f;
                _filterButtons[i].Background.color = active ? ArtureUiTheme.AccentSoft : new Color(1f, 1f, 1f, 0.06f);
                _filterButtons[i].Label.color = active ? ArtureUiTheme.Accent : ArtureUiTheme.TextSecondary;
            }
            _logDirty = true;
            if (_expanded && _overlay != null) RebuildLog(_overlay);
        }

        // ------------------------------------------------------------------ log

        private void CountIssues(ConvoAIDebugOverlay overlay)
        {
            int n = 0;
            var logs = overlay.Logs;
            for (int i = 0; i < logs.Count; i++)
            {
                var k = Classify(logs[i]);
                if (k == Kind.Warn || k == Kind.Error) n++;
            }
            _issues = n;
            _badge.gameObject.SetActive(n > 0);
            _badgeText.text = n > 9 ? "9+" : n.ToString();
        }

        private bool Passes(Kind k)
        {
            switch (_filter)
            {
                case Filter.Chat: return k == Kind.User || k == Kind.Ai;
                case Filter.Tools: return k == Kind.Tool;
                case Filter.Issues: return k == Kind.Warn || k == Kind.Error;
                default: return true;
            }
        }

        private void RebuildLog(ConvoAIDebugOverlay overlay)
        {
            _logDirty = false;
            var logs = overlay.Logs;
            float viewportH = ((RectTransform)_scroll.viewport).rect.height;
            bool stick = _scroll.verticalNormalizedPosition < 0.03f || _content.rect.height <= viewportH + 4f;

            int shown = 0;
            for (int i = 0; i < logs.Count; i++)
            {
                var e = logs[i];
                var kind = Classify(e);
                if (!Passes(kind)) continue;
                while (_rows.Count <= shown) _rows.Add(CreateRow());
                var row = _rows[shown++];
                row.Go.SetActive(true);
                ApplyRow(row, e, kind);
            }
            for (int j = shown; j < _rows.Count; j++) _rows[j].Go.SetActive(false);

            _empty.SetActive(shown == 0);
            if (shown == 0) _emptyText.text = _filter == Filter.All ? "No events yet" : "Nothing in this view";

            if (stick)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
                _scroll.verticalNormalizedPosition = 0f;
            }
        }

        private LogRow CreateRow()
        {
            float g = _m.Gap;
            var bg = ArtureUiKit.Image(_content, Color.clear, null, "Row");
            bg.raycastTarget = false;
            var col = bg.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset((int)(g * 1.2f), (int)(g * 0.7f), 5, 5);
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;

            var label = ArtureUiKit.Label(bg.transform, "", _m.Small * 0.95f, ArtureUiTheme.TextPrimary);
            label.overflowMode = TextOverflowModes.Overflow;

            var bar = ArtureUiKit.Image(bg.transform, ArtureUiTheme.Track, null, "Bar");
            bar.raycastTarget = false;
            bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var brt = bar.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f);
            brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0f, 0.5f);
            brt.sizeDelta = new Vector2(Mathf.Max(4f, g * 0.28f), -10f);
            brt.anchoredPosition = new Vector2(g * 0.45f, 0f);

            return new LogRow { Go = bg.gameObject, Bg = bg, Bar = bar, Label = label };
        }

        private static void ApplyRow(LogRow row, ConvoAIDebugOverlay.LogItem e, Kind kind)
        {
            Color bar;
            Color text = ArtureUiTheme.TextPrimary;
            Color bg = Color.clear;
            switch (kind)
            {
                case Kind.User: bar = ArtureUiTheme.Info; break;
                case Kind.Ai: bar = ArtureUiTheme.Accent; break;
                case Kind.Tool: bar = ArtureUiTheme.Success; break;
                case Kind.Warn: bar = ArtureUiTheme.Warning; text = ArtureUiTheme.Warning; bg = new Color(ArtureUiTheme.Warning.r, ArtureUiTheme.Warning.g, ArtureUiTheme.Warning.b, 0.07f); break;
                case Kind.Error: bar = ArtureUiTheme.Danger; text = ArtureUiTheme.Danger; bg = ArtureUiTheme.DangerSoft; break;
                default: bar = ArtureUiTheme.TextMuted; text = ArtureUiTheme.TextSecondary; break;
            }
            row.Bar.color = bar;
            row.Bg.color = bg;
            row.Label.color = text;
            row.Label.text = $"<color=#71717A><size=78%>{e.Timestamp}</size></color>   <noparse>{Clean(e.Message)}</noparse>";
        }

        private static Kind Classify(ConvoAIDebugOverlay.LogItem e)
        {
            if (e.Type == LogType.Error || e.Type == LogType.Exception || e.Type == LogType.Assert) return Kind.Error;
            if (e.Type == LogType.Warning) return Kind.Warn;
            string m = e.Message ?? string.Empty;
            if (m.IndexOf("You: \"", StringComparison.Ordinal) >= 0) return Kind.User;
            if (m.StartsWith("AI:", StringComparison.Ordinal) || m.StartsWith("AI (", StringComparison.Ordinal)) return Kind.Ai;
            if (m.IndexOf("Machine_", StringComparison.Ordinal) >= 0 || m.IndexOf("Procedure_", StringComparison.Ordinal) >= 0 || m.IndexOf("Tool", StringComparison.Ordinal) >= 0) return Kind.Tool;
            return Kind.Info;
        }

        /// <summary>Drops emoji and pictographs: the UI font has no glyphs for them (they would render as boxes).</summary>
        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (char.IsSurrogate(c) || c == '️' || c == '‍' || (c >= '☀' && c <= '➿') || (c >= '⬀' && c <= '⯿')) continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static string Tail(string s, int max) => s.Length <= max ? s : "…" + s.Substring(s.Length - max + 1);

        private static Color LevelColor(ConvoAIDebugOverlay.DebugLevel level)
        {
            switch (level)
            {
                case ConvoAIDebugOverlay.DebugLevel.Ok: return ArtureUiTheme.Success;
                case ConvoAIDebugOverlay.DebugLevel.Warn: return ArtureUiTheme.Warning;
                case ConvoAIDebugOverlay.DebugLevel.Bad: return ArtureUiTheme.Danger;
                case ConvoAIDebugOverlay.DebugLevel.Info: return ArtureUiTheme.Info;
                default: return ArtureUiTheme.TextMuted;
            }
        }

        // ------------------------------------------------------------------ widgets

        private Image Dot(Transform parent, float size)
        {
            var dot = ArtureUiKit.Image(parent, ArtureUiTheme.TextMuted, ArtureUiSprites.Circle(), "Dot");
            dot.raycastTarget = false;
            var le = dot.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = size;
            return dot;
        }

        private Tile MakeTile(Transform parent, string title, int valueLines)
        {
            float g = _m.Gap;
            var bg = ArtureUiKit.Panel(parent, ArtureUiTheme.PanelSunken, _m.Radius * 0.5f, "Tile");
            bg.raycastTarget = false;
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredWidth = 0f;
            le.minHeight = le.preferredHeight = _m.Caption * 0.9f * 1.3f + _m.Small * 1.3f * valueLines + g * 1.2f + 4f;
            var col = bg.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset((int)(g * 0.9f), (int)(g * 0.7f), (int)(g * 0.6f), (int)(g * 0.6f));
            col.spacing = 2f;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            var cap = ArtureUiKit.Label(bg.transform, title, _m.Caption * 0.9f, ArtureUiTheme.TextMuted, FontStyles.Bold | FontStyles.UpperCase);
            cap.maxVisibleLines = 1;
            cap.characterSpacing = 4f;
            var row = ArtureUiKit.Row(bg.transform, "Value", g * 0.5f);
            var dot = Dot(row.transform, _m.Small * 0.5f);
            var value = ArtureUiKit.Label(row.transform, "–", _m.Small, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            value.maxVisibleLines = valueLines;
            ArtureUiKit.Flex(value, 1f);
            return new Tile { Dot = dot, Value = value };
        }

        private static void SetTile(Tile t, string text, Color color)
        {
            if (t.Value.text != text) t.Value.text = text;
            if (t.Dot.color != color) t.Dot.color = color;
        }

        private static void SetText(TextMeshProUGUI t, string text)
        {
            if (t.text != text) t.text = text;
        }

        private static void SizeButton(ArtureButton b, float width, float height)
        {
            if (width > 0f) b.Layout.minWidth = b.Layout.preferredWidth = width;
            if (height > 0f) b.Layout.minHeight = b.Layout.preferredHeight = height;
        }

        private TMP_InputField CreateInput(Transform parent)
        {
            float g = _m.Gap;
            float h = _m.ButtonHeight * 0.8f;
            var bg = ArtureUiKit.Panel(parent, new Color(1f, 1f, 1f, 0.06f), _m.Radius * 0.6f, "Input");
            var bgLe = bg.gameObject.AddComponent<LayoutElement>();
            bgLe.flexibleWidth = 1f;
            bgLe.minHeight = bgLe.preferredHeight = h;
            // The input field lives on a child that ignores layout, so its own text-driven preferred size can never
            // stretch this row: the row height is exactly the LayoutElement above.
            var field = ArtureUiKit.Rect(bg.transform, "Field");
            field.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            ArtureUiKit.Stretch(field);
            var area = ArtureUiKit.Rect(field, "TextArea");
            ArtureUiKit.Stretch(area, g * 0.9f);
            area.gameObject.AddComponent<RectMask2D>();
            var text = ArtureUiKit.Label(area, "", _m.Body * 0.95f, ArtureUiTheme.TextPrimary);
            ArtureUiKit.Stretch(text.rectTransform);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            var placeholder = ArtureUiKit.Label(area, "Type a message to the assistant", _m.Body * 0.95f, ArtureUiTheme.TextMuted, FontStyles.Italic);
            ArtureUiKit.Stretch(placeholder.rectTransform);
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;
            placeholder.textWrappingMode = TextWrappingModes.NoWrap;

            // Added while inactive so the field's OnEnable never runs without a text component.
            bool wasActive = field.gameObject.activeSelf;
            field.gameObject.SetActive(false);
            var input = field.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.characterLimit = 400;
            input.richText = false;
            input.caretColor = ArtureUiTheme.Accent;
            input.selectionColor = ArtureUiTheme.AccentSoft;
            input.onSubmit.AddListener(_ => SendInput());
            field.gameObject.SetActive(wasActive);
            return input;
        }

        // ------------------------------------------------------------------ actions

        private void ToggleSpeak()
        {
            var starter = ConvoAIMicPermissionStarter.Instance;
            if (starter != null) starter.ToggleTapToSpeak();
        }

        private void TogglePtt()
        {
            var starter = ConvoAIMicPermissionStarter.Instance;
            if (starter != null) starter.SetPushToTalkMode(!starter.PushToTalkMode);
        }

        private void ToggleMute()
        {
            if (_overlay != null) _overlay.SetMicMuted(!_overlay.IsMicMuted);
        }

        private void SendInput()
        {
            if (_overlay == null) return;
            if (_overlay.SendText(_input.text))
            {
                _input.text = string.Empty;
                _input.ActivateInputField();
            }
        }

        private void UpdateMicButton(ArtureButton b, ConvoAIDebugOverlay.DebugStatus s)
        {
            string key = (s.Listening ? "L" : s.AgentSpeaking ? "A" : "I") + (s.MicMuted ? "m" : "");
            if (key == _pillKey) return;
            _pillKey = key;
            b.Set(s.MicMuted ? IconKind.MicOff : s.Listening ? IconKind.Stop : IconKind.Mic, null);
            if (s.Listening) b.SetStyle(ButtonStyle.Danger);
            else
            {
                b.SetStyle(ButtonStyle.Icon);
                if (s.AgentSpeaking) { b.Background.color = ArtureUiTheme.AccentSoft; b.Icon.color = ArtureUiTheme.Accent; }
            }
        }

        // ------------------------------------------------------------------ layout (phone)

        private bool IsCompact() => Screen.width > Screen.height;

        private void Relayout(bool force)
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            Rect safe = Screen.safeArea;
            float lift = _expanded && TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.height : 0f;
            if (!force && screen == _lastScreen && safe == _lastSafe && Mathf.Approximately(lift, _lastLift)) return;
            _lastScreen = screen;
            _lastSafe = safe;
            _lastLift = lift;
            if (screen.x <= 0 || screen.y <= 0) return;

            bool landscape = screen.x > screen.y;
            // Short side = 1080 units in both orientations (the reference resolution must be flipped too; matching only
            // the height of a 1080x1920 reference would make landscape UI 1.78x smaller).
            _scaler.referenceResolution = landscape ? new Vector2(1920f, 1080f) : new Vector2(1080f, 1920f);
            _scaler.matchWidthOrHeight = landscape ? 1f : 0f;
            _safe.anchorMin = new Vector2(safe.xMin / screen.x, safe.yMin / screen.y);
            _safe.anchorMax = new Vector2(safe.xMax / screen.x, safe.yMax / screen.y);
            _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            Canvas.ForceUpdateCanvases();

            float scale = Mathf.Max(0.01f, _canvas.scaleFactor);
            float width = Mathf.Min(_safe.rect.width - Margin * 2f, MaxPanelWidth);
            float height = _safe.rect.height;

            // Portrait: the panel takes the top ~80% (the procedure dock stays reachable); it shrinks above the keyboard.
            float bottom = Mathf.Max(landscape ? Margin : height * 0.27f, lift / scale + Margin);
            _panel.anchorMin = new Vector2(0.5f, 0f);
            _panel.anchorMax = new Vector2(0.5f, 1f);
            _panel.sizeDelta = new Vector2(width, 0f);
            _panel.offsetMin = new Vector2(_panel.offsetMin.x, bottom);
            _panel.offsetMax = new Vector2(_panel.offsetMax.x, -Margin);

            _pill.anchoredPosition = new Vector2(Margin, -Margin);

            // Landscape phones are short: keep only the essentials.
            _tilesRow2.SetActive(!landscape);
            _promptsRow.SetActive(!landscape);
        }
    }
}
