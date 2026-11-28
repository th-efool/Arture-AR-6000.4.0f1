using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Arture.Procedures
{
    /// <summary>Pre-start card: editable title, estimate, operator, source, logging switch, Start/Cancel. Also the resume offer.</summary>
    public sealed class PreStartWidget
    {
        public readonly RectTransform Root;
        private readonly TMP_InputField _title;
        private readonly TextMeshProUGUI _estimate, _stepCount, _difficulty, _resume, _operatorName, _operatorSub, _initials, _source, _when;
        private readonly GameObject _resumeChip, _sourceRow, _previewRoot;
        private readonly List<TextMeshProUGUI> _preview = new List<TextMeshProUGUI>();
        private readonly TextMeshProUGUI _previewMore;
        private readonly ArtureSwitch _logging;
        private readonly ArtureButton _start, _cancel;
        private readonly ProcedureViewActions _actions;

        public PreStartWidget(Transform parent, UiMetrics m, ProcedureViewActions actions, bool showStepPreview)
        {
            _actions = actions;
            var col = ArtureUiKit.Column(parent, "PreStart", m.Gap * 1.2f);
            Root = (RectTransform)col.transform;

            // Header: icon tile + editable title
            var header = ArtureUiKit.Row(Root, "Header", m.Gap, TextAnchor.MiddleLeft);
            var tile = ArtureUiKit.Panel(header.transform, ArtureUiTheme.AccentSoft, m.Radius * 0.6f, "IconTile");
            tile.raycastTarget = false;
            var tileLe = tile.gameObject.AddComponent<LayoutElement>();
            tileLe.minWidth = tileLe.preferredWidth = tileLe.minHeight = tileLe.preferredHeight = m.Title * 2f;
            var tileIcon = ArtureUiKit.Icon(tile.transform, IconKind.Tools, ArtureUiTheme.Accent, m.Title * 1.15f);
            tileIcon.GetComponent<LayoutElement>().ignoreLayout = true;
            tileIcon.rectTransform.anchorMin = tileIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _title = CreateTitleInput(header.transform, m);
            ArtureUiKit.Flex(_title, 1f);

            // Meta chips
            var chips = ArtureUiKit.Row(Root, "Chips", m.Gap * 0.6f);
            _estimate = ArtureUiKit.Chip(chips.transform, m, IconKind.Clock, "", ArtureUiTheme.Accent, out _);
            _stepCount = ArtureUiKit.Chip(chips.transform, m, IconKind.Steps, "", ArtureUiTheme.TextSecondary, out _);
            _difficulty = ArtureUiKit.Chip(chips.transform, m, IconKind.Gauge, "", ArtureUiTheme.TextSecondary, out _);
            _resume = ArtureUiKit.Chip(Root, m, IconKind.Play, "", ArtureUiTheme.Success, out var resumeBg);
            _resumeChip = resumeBg.gameObject;
            ArtureUiKit.Flex(resumeBg, 0f);

            // Operator
            var op = ArtureUiKit.Row(Root, "Operator", m.Gap);
            var avatar = ArtureUiKit.Image(op.transform, ArtureUiTheme.Accent, ArtureUiSprites.Circle(), "Avatar");
            var avLe = avatar.gameObject.AddComponent<LayoutElement>();
            avLe.minWidth = avLe.preferredWidth = avLe.minHeight = avLe.preferredHeight = m.BadgeSize * 1.35f;
            _initials = ArtureUiKit.Label(avatar.transform, "", m.Body * 0.85f, new Color32(0x1A, 0x12, 0x08, 0xFF), FontStyles.Bold, TextAlignmentOptions.Center);
            ArtureUiKit.Stretch(_initials.rectTransform);
            var opText = ArtureUiKit.Column(op.transform, "OperatorText", 2f);
            ArtureUiKit.Flex(opText, 1f);
            _operatorName = ArtureUiKit.Label(opText.transform, "", m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _operatorSub = ArtureUiKit.Label(opText.transform, "", m.Caption, ArtureUiTheme.TextSecondary);
            _operatorName.maxVisibleLines = _operatorSub.maxVisibleLines = 1;
            _when = ArtureUiKit.Label(op.transform, "", m.Caption, ArtureUiTheme.TextMuted, FontStyles.Normal, TextAlignmentOptions.Right);
            _when.textWrappingMode = TextWrappingModes.NoWrap;

            // Knowledge source
            var src = ArtureUiKit.Row(Root, "Source", m.Gap * 0.6f);
            _sourceRow = src.gameObject;
            ArtureUiKit.Icon(src.transform, IconKind.Document, ArtureUiTheme.TextSecondary, m.Caption * 1.2f);
            _source = ArtureUiKit.Label(src.transform, "", m.Small, ArtureUiTheme.TextSecondary);
            _source.maxVisibleLines = 1;
            ArtureUiKit.Flex(_source, 1f);

            // Optional step preview (spatial layout has the room)
            if (showStepPreview)
            {
                var prev = ArtureUiKit.Column(Root, "Preview", m.Gap * 0.45f);
                _previewRoot = prev.gameObject;
                for (int i = 0; i < 5; i++)
                {
                    var t = ArtureUiKit.Label(prev.transform, "", m.Small, ArtureUiTheme.TextPrimary);
                    t.maxVisibleLines = 1;
                    _preview.Add(t);
                }
                _previewMore = ArtureUiKit.Label(prev.transform, "", m.Caption, ArtureUiTheme.TextMuted);
            }

            ArtureUiKit.Divider(Root);

            // Logging switch
            var log = ArtureUiKit.Row(Root, "Logging", m.Gap);
            ArtureUiKit.Icon(log.transform, IconKind.Camera, ArtureUiTheme.TextPrimary, m.IconSize);
            var logText = ArtureUiKit.Column(log.transform, "LogText", 0f);
            ArtureUiKit.Flex(logText, 1f);
            ArtureUiKit.Label(logText.transform, "Snapshot log", m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            ArtureUiKit.Label(logText.transform, "Photo saved with each logged step", m.Caption, ArtureUiTheme.TextSecondary).maxVisibleLines = 1;
            _logging = ArtureSwitch.Create(log.transform, m);
            _logging.Toggled += on => _actions.SetLogging?.Invoke(on);

            // Buttons
            var buttons = ArtureUiKit.Row(Root, "Buttons", m.Gap, TextAnchor.MiddleCenter);
            buttons.childForceExpandWidth = true;
            _cancel = ArtureButton.Create(buttons.transform, m, ButtonStyle.Ghost, IconKind.Close, "Cancel", () => _actions.Dismiss?.Invoke());
            _start = ArtureButton.Create(buttons.transform, m, ButtonStyle.Primary, IconKind.Play, "Start", () =>
            {
                CommitTitle();
                _actions.Start?.Invoke();
            });
            ArtureUiKit.Flex(_cancel, 1f);
            ArtureUiKit.Flex(_start, 1.6f);
        }

        public void Render(ProcedureViewModel vm)
        {
            if (!_title.isFocused) _title.SetTextWithoutNotify(vm.Title ?? string.Empty);
            _estimate.text = vm.Estimate;
            _stepCount.text = vm.StepCount == 1 ? "1 step" : vm.StepCount + " steps";
            _difficulty.text = vm.Difficulty;
            _resumeChip.SetActive(vm.Resumable);
            _resume.text = vm.Resumable ? $"Resume at step {vm.Current + 1} of {vm.StepCount}" : string.Empty;
            _operatorName.text = vm.OperatorName;
            _operatorSub.text = string.IsNullOrEmpty(vm.OperatorSubtitle) ? "Field technician" : vm.OperatorSubtitle;
            _initials.text = vm.OperatorInitials;
            _when.text = vm.StartedText;
            _sourceRow.SetActive(!string.IsNullOrWhiteSpace(vm.KnowledgeSource));
            _source.text = vm.KnowledgeSource;
            if (_logging.IsOn != vm.Logging) _logging.Set(vm.Logging, false);

            if (_previewRoot != null)
            {
                for (int i = 0; i < _preview.Count; i++)
                {
                    bool has = i < vm.Steps.Count;
                    _preview[i].gameObject.SetActive(has);
                    if (has) _preview[i].text = $"<color=#FF8A1F>{i + 1}</color>   {vm.Steps[i].Title}";
                }
                int more = vm.Steps.Count - _preview.Count;
                _previewMore.gameObject.SetActive(more > 0);
                _previewMore.text = more > 0 ? $"+{more} more steps" : string.Empty;
            }

            _cancel.Set(IconKind.Close, vm.Resumable ? "Discard" : "Cancel");
            _start.Set(IconKind.Play, vm.Resumable ? "Resume" : "Start");
            _start.SetInteractable(!vm.Busy);
        }

        private void CommitTitle()
        {
            string t = _title.text;
            if (!string.IsNullOrWhiteSpace(t)) _actions.Rename?.Invoke(t);
        }

        private TMP_InputField CreateTitleInput(Transform parent, UiMetrics m)
        {
            var bg = ArtureUiKit.Panel(parent, new Color(1f, 1f, 1f, 0.05f), m.Radius * 0.5f, "TitleInput");
            // TMP_InputField reports its own (often tiny) preferred height at layout priority 1, which would
            // collapse this background to a thin bar; pin the height to the text area plus padding.
            var bgLe = bg.gameObject.AddComponent<LayoutElement>();
            bgLe.minHeight = bgLe.preferredHeight = m.Title * 2.5f + m.Gap;
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.8f), (int)(m.Gap * 0.8f), (int)(m.Gap * 0.5f), (int)(m.Gap * 0.5f));
            row.spacing = m.Gap * 0.5f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;

            var area = ArtureUiKit.Rect(bg.transform, "TextArea");
            area.gameObject.AddComponent<RectMask2D>();
            var areaLe = area.gameObject.AddComponent<LayoutElement>();
            areaLe.flexibleWidth = 1f;
            areaLe.minHeight = areaLe.preferredHeight = m.Title * 2.5f;

            var text = ArtureUiKit.Label(area, "", m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            ArtureUiKit.Stretch(text.rectTransform);
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.maxVisibleLines = 2;

            var placeholder = ArtureUiKit.Label(area, "Name this operation", m.Title, ArtureUiTheme.TextMuted, FontStyles.Bold | FontStyles.Italic);
            ArtureUiKit.Stretch(placeholder.rectTransform);
            placeholder.alignment = TextAlignmentOptions.MidlineLeft;

            ArtureUiKit.Icon(bg.transform, IconKind.Edit, ArtureUiTheme.TextSecondary, m.IconSize * 0.75f);

            // Add the input field while inactive so its OnEnable never runs without a text component.
            bool wasActive = bg.gameObject.activeSelf;
            bg.gameObject.SetActive(false);
            var input = bg.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.lineType = TMP_InputField.LineType.MultiLineSubmit;
            input.characterLimit = ProcedurePlanParser.MaxTitleLength;
            input.richText = false;
            input.caretColor = ArtureUiTheme.Accent;
            input.selectionColor = ArtureUiTheme.AccentSoft;
            input.onEndEdit.AddListener(_ => CommitTitle());
            bg.gameObject.SetActive(wasActive);
            return input;
        }
    }

    /// <summary>STEP i / N, progress, current step title, instruction and caution.</summary>
    public sealed class StepHeaderWidget
    {
        public readonly RectTransform Root;
        /// <summary>The "STEP i / N · elapsed" row; layouts may append compact status items to it.</summary>
        public readonly RectTransform TopRow;
        private readonly TextMeshProUGUI _counter, _elapsed, _title, _instruction, _caution;
        private readonly GameObject _cautionRow;
        private readonly Image _progress;
        private readonly bool _showInstruction;

        public StepHeaderWidget(Transform parent, UiMetrics m, bool showInstruction, bool showElapsed)
        {
            _showInstruction = showInstruction;
            var col = ArtureUiKit.Column(parent, "StepHeader", m.Gap * 0.6f);
            Root = (RectTransform)col.transform;

            var top = ArtureUiKit.Row(Root, "Top", m.Gap * 0.5f);
            TopRow = (RectTransform)top.transform;
            _counter = ArtureUiKit.Label(top.transform, "", m.Small, ArtureUiTheme.Accent, FontStyles.Bold | FontStyles.UpperCase);
            _counter.textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Flex(_counter, 1f);
            if (showElapsed)
            {
                ArtureUiKit.Icon(top.transform, IconKind.Clock, ArtureUiTheme.TextMuted, m.Caption);
                _elapsed = ArtureUiKit.Label(top.transform, "", m.Caption, ArtureUiTheme.TextMuted);
                _elapsed.textWrappingMode = TextWrappingModes.NoWrap;
            }

            _progress = ArtureUiKit.ProgressBar(Root, Mathf.Max(4f, m.Gap * 0.45f));
            _title = ArtureUiKit.Label(Root, "", m.Title * 0.92f, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _title.maxVisibleLines = 2;
            _instruction = ArtureUiKit.Label(Root, "", m.Body * 0.9f, ArtureUiTheme.TextSecondary);
            _instruction.maxVisibleLines = 3;

            var caution = ArtureUiKit.Row(Root, "Caution", m.Gap * 0.5f);
            _cautionRow = caution.gameObject;
            ArtureUiKit.Icon(caution.transform, IconKind.Warning, ArtureUiTheme.Warning, m.Caption * 1.2f);
            _caution = ArtureUiKit.Label(caution.transform, "", m.Small, ArtureUiTheme.Warning);
            _caution.maxVisibleLines = 2;
            ArtureUiKit.Flex(_caution, 1f);
        }

        public void Render(ProcedureViewModel vm, bool animate)
        {
            var s = vm.CurrentStep;
            _counter.text = $"Step {vm.Current + 1} / {vm.StepCount}";
            ArtureUiKit.SetProgress(_progress, vm.StepCount > 0 ? (float)(vm.Current + 1) / vm.StepCount : 0f, animate);
            _title.text = s?.Title ?? string.Empty;
            _instruction.gameObject.SetActive(_showInstruction && !string.IsNullOrEmpty(s?.Instruction) && s.Instruction != s.Title);
            _instruction.text = s?.Instruction ?? string.Empty;
            _cautionRow.SetActive(!string.IsNullOrEmpty(s?.Caution));
            _caution.text = s?.Caution ?? string.Empty;
        }

        public void SetElapsed(string text)
        {
            if (_elapsed != null && _elapsed.text != text) _elapsed.text = text;
        }
    }

    /// <summary>Scrollable step list with status badges; tap a row to jump. Keeps the current step in view.</summary>
    public sealed class StepListWidget
    {
        public readonly RectTransform Root;
        private readonly RectTransform _content;
        private readonly ScrollRect _scroll;
        private readonly UiMetrics _m;
        private readonly ProcedureViewActions _actions;
        private readonly List<Row> _rows = new List<Row>();
        private readonly LayoutElement _layout;

        private sealed class Row
        {
            public GameObject Go;
            public Image Bg, Badge;
            public TextMeshProUGUI Number, Title;
            public ArtureIcon Icon;
            public int Index;
        }

        public StepListWidget(Transform parent, UiMetrics m, ProcedureViewActions actions, float viewportHeight)
        {
            _m = m;
            _actions = actions;
            Root = ArtureUiKit.Rect(parent, "StepList");
            _layout = Root.gameObject.AddComponent<LayoutElement>();
            _layout.minHeight = _layout.preferredHeight = viewportHeight;

            _scroll = Root.gameObject.AddComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 30f;
            var viewport = ArtureUiKit.Rect(Root, "Viewport");
            ArtureUiKit.Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewport.gameObject.AddComponent<Image>();
            vpImg.color = new Color(0, 0, 0, 0.001f); // receives drags
            _scroll.viewport = viewport;

            var content = ArtureUiKit.Column(viewport, "Content", m.Gap * 0.3f);
            _content = (RectTransform)content.transform;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            ArtureUiKit.FitHeight(content);
            _scroll.content = _content;
        }

        public void SetViewportHeight(float h) => _layout.minHeight = _layout.preferredHeight = h;

        public float ContentHeight => _rows.Count * (_m.RowHeight + _m.Gap * 0.3f);

        public void Render(ProcedureViewModel vm)
        {
            while (_rows.Count < vm.Steps.Count) _rows.Add(CreateRow(_rows.Count));
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                bool has = i < vm.Steps.Count;
                row.Go.SetActive(has);
                if (!has) continue;

                var step = vm.Steps[i];
                bool current = vm.State == ProcedureState.Running && i == vm.Current;
                row.Title.text = step.Title;
                row.Title.color = step.Status == StepStatus.Done ? ArtureUiTheme.TextSecondary
                                 : step.Status == StepStatus.Skipped ? ArtureUiTheme.TextMuted
                                 : ArtureUiTheme.TextPrimary;
                row.Title.fontStyle = current ? FontStyles.Bold : FontStyles.Normal;
                row.Bg.color = current ? ArtureUiTheme.AccentSoft : new Color(0, 0, 0, 0);

                bool showIcon = step.Status == StepStatus.Done || step.Status == StepStatus.Skipped;
                row.Icon.gameObject.SetActive(showIcon);
                row.Number.gameObject.SetActive(!showIcon);
                row.Number.text = (i + 1).ToString();
                if (step.Status == StepStatus.Done) { row.Badge.color = ArtureUiTheme.Success; row.Icon.Kind = IconKind.Check; row.Icon.color = new Color32(0x0B, 0x24, 0x12, 0xFF); }
                else if (step.Status == StepStatus.Skipped) { row.Badge.color = ArtureUiTheme.Track; row.Icon.Kind = IconKind.ChevronRight; row.Icon.color = ArtureUiTheme.TextMuted; }
                else if (current) { row.Badge.color = ArtureUiTheme.Accent; row.Number.color = new Color32(0x1A, 0x12, 0x08, 0xFF); }
                else { row.Badge.color = ArtureUiTheme.Track; row.Number.color = ArtureUiTheme.TextSecondary; }
            }
        }

        /// <summary>Scrolls so the current row sits in the upper third of the viewport.</summary>
        public void ScrollToCurrent(int current, bool animate)
        {
            Canvas.ForceUpdateCanvases();
            float viewport = ((RectTransform)_scroll.viewport).rect.height;
            float rowH = _m.RowHeight + _m.Gap * 0.3f;
            float target = Mathf.Clamp(current * rowH - viewport * 0.33f, 0f, Mathf.Max(0f, _content.rect.height - viewport));
            float from = _content.anchoredPosition.y;
            if (!animate) { _content.anchoredPosition = new Vector2(0f, target); return; }
            UiMotion.Tween(_content, "scroll", ArtureUiTheme.NormalSeconds, k => _content.anchoredPosition = new Vector2(0f, Mathf.Lerp(from, target, k)));
        }

        private Row CreateRow(int index)
        {
            var bg = ArtureUiKit.Panel(_content, new Color(0, 0, 0, 0), _m.Radius * 0.4f, "Row" + (index + 1));
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = _m.RowHeight;
            var h = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset((int)(_m.Gap * 0.6f), (int)(_m.Gap * 0.6f), 0, 0);
            h.spacing = _m.Gap * 0.8f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;

            var badge = ArtureUiKit.Badge(bg.transform, _m.BadgeSize, out var number, out var icon);
            var title = ArtureUiKit.Label(bg.transform, "", _m.Body, ArtureUiTheme.TextPrimary);
            title.maxVisibleLines = 1;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Flex(title, 1f);

            var button = bg.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            int captured = index;
            button.onClick.AddListener(() => _actions.Jump?.Invoke(captured));

            return new Row { Go = bg.gameObject, Bg = bg, Badge = badge, Number = number, Title = title, Icon = icon, Index = index };
        }
    }

    /// <summary>Back / primary (Log &amp; next, Finish) / end-or-more controls.</summary>
    public sealed class ControlBarWidget
    {
        public readonly RectTransform Root;
        private readonly ArtureButton _back, _primary, _secondary;

        public ControlBarWidget(Transform parent, UiMetrics m, ProcedureViewActions actions, bool secondaryIsMoreMenu, System.Action onSecondary)
        {
            var row = ArtureUiKit.Row(parent, "Controls", m.Gap, TextAnchor.MiddleCenter);
            Root = (RectTransform)row.transform;
            _back = ArtureButton.Create(Root, m, ButtonStyle.Icon, IconKind.ChevronLeft, null, () => actions.Back?.Invoke());
            _primary = ArtureButton.Create(Root, m, ButtonStyle.Primary, IconKind.Camera, "Log & next", () => actions.Next?.Invoke());
            _primary.DebounceSeconds = 0.6f;
            ArtureUiKit.Flex(_primary, 1f);
            _secondary = ArtureButton.Create(Root, m, ButtonStyle.Icon, secondaryIsMoreMenu ? IconKind.More : IconKind.Stop, null, onSecondary);
            if (!secondaryIsMoreMenu) _secondary.SetStyle(ButtonStyle.Danger);
        }

        public void Render(ProcedureViewModel vm)
        {
            bool last = vm.IsLastStep;
            if (vm.Busy) _primary.Set(IconKind.Spinner, "Logging…");
            else if (vm.Logging) _primary.Set(IconKind.Camera, last ? "Log & finish" : "Log & next");
            else _primary.Set(IconKind.Check, last ? "Finish" : "Next step");
            _primary.SetInteractable(!vm.Busy);
            _back.SetInteractable(!vm.Busy && vm.Current > 0);
            _secondary.SetInteractable(!vm.Busy);
        }
    }

    /// <summary>"AI Assistant · Listening…" with mic badge and live waveform.</summary>
    public sealed class VoiceWidget
    {
        public readonly RectTransform Root;
        private readonly TextMeshProUGUI _status;
        private readonly ArtureIcon _mic;
        private readonly Image _micBg;
        private readonly ArtureWaveform _wave;

        public VoiceWidget(Transform parent, UiMetrics m, bool compact)
        {
            var bg = ArtureUiKit.Panel(parent, ArtureUiTheme.PanelSunken, m.Radius * (compact ? 0.9f : 0.6f), "Voice");
            bg.raycastTarget = false;
            Root = bg.rectTransform;
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.8f), (int)(m.Gap * 0.8f), (int)(m.Gap * 0.5f), (int)(m.Gap * 0.5f));
            row.spacing = m.Gap * 0.8f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;

            _micBg = ArtureUiKit.Image(bg.transform, ArtureUiTheme.AccentSoft, ArtureUiSprites.Circle(), "MicBg");
            var mle = _micBg.gameObject.AddComponent<LayoutElement>();
            mle.minWidth = mle.preferredWidth = mle.minHeight = mle.preferredHeight = m.BadgeSize * (compact ? 0.95f : 1.25f);
            _mic = ArtureUiKit.Icon(_micBg.transform, IconKind.Mic, ArtureUiTheme.Accent, m.IconSize * (compact ? 0.65f : 0.8f));
            _mic.GetComponent<LayoutElement>().ignoreLayout = true;
            _mic.rectTransform.anchorMin = _mic.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

            var text = ArtureUiKit.Column(bg.transform, "VoiceText", 0f);
            if (!compact) ArtureUiKit.Label(text.transform, "AI Assistant", m.Caption, ArtureUiTheme.TextSecondary).textWrappingMode = TextWrappingModes.NoWrap;
            _status = ArtureUiKit.Label(text.transform, "", compact ? m.Small : m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            _status.textWrappingMode = TextWrappingModes.NoWrap;

            var waveRt = ArtureUiKit.Rect(bg.transform, "Wave");
            _wave = waveRt.gameObject.AddComponent<ArtureWaveform>();
            _wave.color = ArtureUiTheme.Accent;
            _wave.raycastTarget = false;
            _wave.Bars = compact ? 16 : 30;
            var wle = waveRt.gameObject.AddComponent<LayoutElement>();
            wle.flexibleWidth = 1f;
            wle.minHeight = wle.preferredHeight = m.BadgeSize * (compact ? 0.7f : 0.9f);
        }

        public void Tick(VoiceState v)
        {
            string text;
            if (!v.Connected) text = "Connecting…";
            else if (v.MicMuted && !v.AgentSpeaking) text = "Mic muted";
            else if (v.UserSpeaking) text = "Listening…";
            else if (v.AgentSpeaking) text = "Speaking";
            else if (v.Thinking) text = "Thinking…";
            else text = "Ready — just talk";
            if (_status.text != text) _status.text = text;

            _mic.Kind = v.MicMuted ? IconKind.MicOff : IconKind.Mic;
            _wave.Active = v.UserSpeaking || v.AgentSpeaking;
            _wave.Level = v.UserSpeaking ? Mathf.Max(0.25f, v.MicLevel) : v.AgentSpeaking ? 0.55f : 0f;
            _micBg.color = v.UserSpeaking ? ArtureUiTheme.Accent : ArtureUiTheme.AccentSoft;
            _mic.color = v.UserSpeaking ? new Color32(0x1A, 0x12, 0x08, 0xFF) : ArtureUiTheme.Accent;
        }
    }

    /// <summary>
    /// Compact voice status for crowded layouts: a coloured dot + one short word ("Ready", "Listening").
    /// AI activity briefly replaces the word ("Highlighting pump casing"), so no separate activity pill is needed.
    /// </summary>
    public sealed class VoiceChipWidget
    {
        public readonly RectTransform Root;
        private readonly Image _dot;
        private readonly ArtureIcon _icon;
        private readonly TextMeshProUGUI _label;
        private string _activityText;
        private bool _activityBusy;
        private float _activityUntil = -1f;

        /// <param name="textSize">Label size; defaults to the layout's caption size.</param>
        public VoiceChipWidget(Transform parent, UiMetrics m, float textSize = -1f)
        {
            float t = textSize > 0f ? textSize : m.Caption;
            var bg = ArtureUiKit.Panel(parent, new Color(1f, 1f, 1f, 0.06f), m.ButtonHeight * 0.3f, "VoiceChip");
            bg.raycastTarget = false;
            Root = bg.rectTransform;
            // Pinned height: without it the pill stretched to several times its text height next to the chevron.
            var chipLe = bg.gameObject.AddComponent<LayoutElement>();
            chipLe.minHeight = chipLe.preferredHeight = t * 1.9f;
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.6f), (int)(m.Gap * 0.8f), 0, 0);
            row.spacing = m.Gap * 0.4f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;

            _dot = ArtureUiKit.Image(bg.transform, ArtureUiTheme.TextMuted, ArtureUiSprites.Circle(), "Dot");
            var dle = _dot.gameObject.AddComponent<LayoutElement>();
            dle.minWidth = dle.preferredWidth = dle.minHeight = dle.preferredHeight = t * 0.55f;
            _icon = ArtureUiKit.Icon(bg.transform, IconKind.Check, ArtureUiTheme.Success, t * 0.95f);
            _icon.gameObject.SetActive(false);
            _label = ArtureUiKit.Label(bg.transform, "", t, ArtureUiTheme.TextSecondary, FontStyles.Bold);
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            var lle = _label.gameObject.AddComponent<LayoutElement>();
            lle.preferredWidth = -1f;
            _maxLabelWidth = t * 14f;
        }

        private readonly float _maxLabelWidth;

        public void ShowActivity(ActivityItem item)
        {
            if (item == null) return;
            _activityText = item.Text;
            _activityBusy = item.InProgress;
            _activityUntil = Time.unscaledTime + (item.InProgress ? 6f : 2.6f);
        }

        public void Tick(VoiceState v)
        {
            bool activity = _activityUntil > Time.unscaledTime && !string.IsNullOrEmpty(_activityText) && !v.UserSpeaking;
            string text;
            Color dot;
            if (activity) { text = _activityText; dot = ArtureUiTheme.Accent; }
            else if (!v.Connected) { text = "Offline"; dot = ArtureUiTheme.TextMuted; }
            else if (v.MicMuted && !v.AgentSpeaking) { text = "Mic off"; dot = ArtureUiTheme.TextMuted; }
            else if (v.UserSpeaking) { text = "Listening"; dot = ArtureUiTheme.Accent; }
            else if (v.AgentSpeaking) { text = "Speaking"; dot = ArtureUiTheme.Accent; }
            else if (v.Thinking) { text = "Thinking"; dot = ArtureUiTheme.Warning; }
            else { text = "Ready"; dot = ArtureUiTheme.Success; }

            _icon.gameObject.SetActive(activity);
            _dot.gameObject.SetActive(!activity);
            if (activity)
            {
                _icon.Kind = _activityBusy ? IconKind.Spinner : IconKind.Check;
                _icon.color = _activityBusy ? ArtureUiTheme.Accent : ArtureUiTheme.Success;
                if (!_activityBusy) _icon.rectTransform.localRotation = Quaternion.identity;
            }

            // Breathing dot while someone is speaking, so the state reads at a glance without words.
            float a = v.UserSpeaking || v.AgentSpeaking ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) : 1f;
            _dot.color = new Color(dot.r, dot.g, dot.b, a);
            if (_label.text != text)
            {
                _label.text = text;
                var le = _label.GetComponent<LayoutElement>();
                le.preferredWidth = Mathf.Min(_label.GetPreferredValues(text).x, _maxLabelWidth);
            }
        }
    }

    /// <summary>"AI Activity" feed (last N items; in-progress item shows a spinner).</summary>
    public sealed class ActivityWidget
    {
        public readonly RectTransform Root;
        private readonly List<(ArtureIcon icon, TextMeshProUGUI text, GameObject go)> _rows = new List<(ArtureIcon, TextMeshProUGUI, GameObject)>();

        public ActivityWidget(Transform parent, UiMetrics m, int rows, bool showHeader)
        {
            var col = ArtureUiKit.Column(parent, "Activity", m.Gap * 0.4f);
            Root = (RectTransform)col.transform;
            if (showHeader) ArtureUiKit.Label(Root, "AI Activity", m.Body, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            for (int i = 0; i < rows; i++)
            {
                var r = ArtureUiKit.Row(Root, "Item", m.Gap * 0.5f);
                var icon = ArtureUiKit.Icon(r.transform, IconKind.Check, ArtureUiTheme.Success, m.Small);
                var t = ArtureUiKit.Label(r.transform, "", m.Small, ArtureUiTheme.TextPrimary);
                t.maxVisibleLines = 1;
                ArtureUiKit.Flex(t, 1f);
                _rows.Add((icon, t, r.gameObject));
                r.gameObject.SetActive(false);
            }
        }

        public void Render(IReadOnlyList<ActivityItem> items)
        {
            int start = Mathf.Max(0, items.Count - _rows.Count);
            for (int i = 0; i < _rows.Count; i++)
            {
                int idx = start + i;
                var (icon, text, go) = _rows[i];
                bool has = idx < items.Count;
                go.SetActive(has);
                if (!has) continue;
                var item = items[idx];
                text.text = item.Text;
                text.color = item.InProgress ? ArtureUiTheme.Accent : ArtureUiTheme.TextPrimary;
                icon.Kind = item.InProgress ? IconKind.Spinner : IconKind.Check;
                icon.color = item.InProgress ? ArtureUiTheme.Accent : ArtureUiTheme.Success;
                if (!item.InProgress) icon.rectTransform.localRotation = Quaternion.identity;
            }
        }
    }

    /// <summary>End-of-procedure log: outcome, duration, stats, snapshot strip, sync state, Done.</summary>
    public sealed class SummaryWidget
    {
        public readonly RectTransform Root;
        private readonly Image _badge;
        private readonly ArtureIcon _badgeIcon;
        private readonly TextMeshProUGUI _title, _subtitle, _done, _snaps, _notes, _sync;
        private readonly ArtureIcon _syncIcon;
        private readonly RectTransform _thumbs;
        private readonly UiMetrics _m;
        private readonly List<Texture2D> _textures = new List<Texture2D>();
        private string _thumbKey;

        public SummaryWidget(Transform parent, UiMetrics m, ProcedureViewActions actions)
        {
            _m = m;
            var col = ArtureUiKit.Column(parent, "Summary", m.Gap * 1.1f, null, TextAnchor.UpperCenter);
            Root = (RectTransform)col.transform;

            _badge = ArtureUiKit.Image(Root, ArtureUiTheme.SuccessSoft, ArtureUiSprites.Circle(), "OutcomeBadge");
            var ble = _badge.gameObject.AddComponent<LayoutElement>();
            ble.minHeight = ble.preferredHeight = m.Title * 2.6f;
            _badge.preserveAspect = true;
            _badgeIcon = ArtureUiKit.Icon(_badge.transform, IconKind.Check, ArtureUiTheme.Success, m.Title * 1.4f);
            _badgeIcon.GetComponent<LayoutElement>().ignoreLayout = true;
            _badgeIcon.rectTransform.anchorMin = _badgeIcon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);

            _title = ArtureUiKit.Label(Root, "", m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
            _title.maxVisibleLines = 2;
            _subtitle = ArtureUiKit.Label(Root, "", m.Body, ArtureUiTheme.TextSecondary, FontStyles.Normal, TextAlignmentOptions.Center);

            var stats = ArtureUiKit.Row(Root, "Stats", m.Gap, TextAnchor.MiddleCenter);
            stats.childForceExpandWidth = true;
            _done = Stat(stats.transform, "Steps done");
            _snaps = Stat(stats.transform, "Snapshots");
            _notes = Stat(stats.transform, "Notes");

            _thumbs = (RectTransform)ArtureUiKit.Row(Root, "Thumbs", m.Gap * 0.5f, TextAnchor.MiddleCenter).transform;

            var sync = ArtureUiKit.Row(Root, "Sync", m.Gap * 0.5f, TextAnchor.MiddleCenter);
            _syncIcon = ArtureUiKit.Icon(sync.transform, IconKind.Check, ArtureUiTheme.Success, m.Caption * 1.2f);
            _sync = ArtureUiKit.Label(sync.transform, "", m.Small, ArtureUiTheme.TextSecondary);
            _sync.textWrappingMode = TextWrappingModes.NoWrap;

            var done = ArtureButton.Create(Root, m, ButtonStyle.Primary, IconKind.Check, "Done", () => actions.CloseSummary?.Invoke());
            done.Layout.minWidth = done.Layout.preferredWidth = m.ButtonHeight * 4f;
        }

        private TextMeshProUGUI Stat(Transform parent, string caption)
        {
            var tile = ArtureUiKit.Panel(parent, ArtureUiTheme.PanelRaised, _m.Radius * 0.5f, "Stat");
            tile.raycastTarget = false;
            var v = tile.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset((int)_m.Gap, (int)_m.Gap, (int)(_m.Gap * 0.8f), (int)(_m.Gap * 0.8f));
            v.childAlignment = TextAnchor.MiddleCenter;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            var value = ArtureUiKit.Label(tile.transform, "0", _m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
            value.textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Label(tile.transform, caption, _m.Caption, ArtureUiTheme.TextSecondary, FontStyles.Normal, TextAlignmentOptions.Center).textWrappingMode = TextWrappingModes.NoWrap;
            ArtureUiKit.Flex(tile, 1f);
            return value;
        }

        public void Render(ProcedureViewModel vm)
        {
            bool completed = vm.Outcome == ProcedureOutcome.Completed;
            _badge.color = completed ? ArtureUiTheme.SuccessSoft : ArtureUiTheme.Track;
            _badgeIcon.Kind = completed ? IconKind.Check : IconKind.Stop;
            _badgeIcon.color = completed ? ArtureUiTheme.Success : ArtureUiTheme.TextSecondary;
            _title.text = vm.Title;
            _subtitle.text = completed
                ? $"Completed in {vm.DurationText}" + (vm.Skipped > 0 ? $" · {vm.Skipped} skipped" : string.Empty)
                : $"Ended at step {vm.Current + 1} of {vm.StepCount} · {vm.DurationText}";
            _done.text = $"{vm.Done}/{vm.StepCount}";
            _snaps.text = vm.Snapshots.ToString();
            _notes.text = vm.Notes.ToString();

            switch (vm.UploadState)
            {
                case "uploaded": _sync.text = "Synced to plant system"; _syncIcon.Kind = IconKind.Check; _syncIcon.color = ArtureUiTheme.Success; break;
                case "rejected": _sync.text = "Saved on device · upload refused"; _syncIcon.Kind = IconKind.Warning; _syncIcon.color = ArtureUiTheme.Danger; break;
                case "local_only": _sync.text = "Saved on device"; _syncIcon.Kind = IconKind.Document; _syncIcon.color = ArtureUiTheme.TextSecondary; break;
                default: _sync.text = "Saved · syncing when online"; _syncIcon.Kind = IconKind.Spinner; _syncIcon.color = ArtureUiTheme.Accent; break;
            }

            string key = vm.RunId + ":" + string.Join("|", vm.RecentSnapshotPaths);
            if (key != _thumbKey)
            {
                _thumbKey = key;
                RebuildThumbs(vm.RecentSnapshotPaths);
            }
        }

        private void RebuildThumbs(List<string> paths)
        {
            ReleaseTextures();
            for (int i = _thumbs.childCount - 1; i >= 0; i--) Object.Destroy(_thumbs.GetChild(i).gameObject);
            _thumbs.gameObject.SetActive(paths.Count > 0);
            float h = _m.ButtonHeight * 1.05f;
            for (int i = paths.Count - 1; i >= 0; i--)
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(paths[i]); }
                catch (IOException) { continue; }
                var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                if (!ImageConversion.LoadImage(tex, bytes)) { Object.Destroy(tex); continue; }
                _textures.Add(tex);

                var frame = ArtureUiKit.Panel(_thumbs, ArtureUiTheme.PanelRaised, _m.Radius * 0.3f, "Thumb");
                frame.raycastTarget = false;
                frame.gameObject.AddComponent<RectMask2D>();
                var le = frame.gameObject.AddComponent<LayoutElement>();
                le.minHeight = le.preferredHeight = h;
                le.minWidth = le.preferredWidth = h * tex.width / Mathf.Max(1f, tex.height);
                var raw = ArtureUiKit.Rect(frame.transform, "Image").gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                raw.raycastTarget = false;
                ArtureUiKit.Stretch(raw.rectTransform);
            }
        }

        public void ReleaseTextures()
        {
            foreach (var t in _textures) if (t != null) Object.Destroy(t);
            _textures.Clear();
        }
    }

    /// <summary>Modal confirmation ("End this procedure?") with a scrim.</summary>
    public sealed class ConfirmDialogWidget
    {
        public readonly RectTransform Root;
        private readonly CanvasGroup _group;
        private readonly RectTransform _card;

        public ConfirmDialogWidget(Transform parent, UiMetrics m, string title, string body, string confirmLabel, System.Action onConfirm)
        {
            var scrim = ArtureUiKit.Image(parent, ArtureUiTheme.Scrim, null, "ConfirmScrim");
            scrim.raycastTarget = true;
            Root = scrim.rectTransform;
            ArtureUiKit.Stretch(Root);
            _group = scrim.gameObject.AddComponent<CanvasGroup>();

            var card = ArtureUiKit.Panel(Root, ArtureUiTheme.PanelRaised, m.Radius, "ConfirmCard");
            _card = card.rectTransform;
            _card.anchorMin = _card.anchorMax = new Vector2(0.5f, 0.5f);
            _card.sizeDelta = new Vector2(Mathf.Min(m.ButtonHeight * 7.2f, 980f), 0f);
            var col = card.gameObject.AddComponent<VerticalLayoutGroup>();
            col.padding = new RectOffset((int)m.Padding, (int)m.Padding, (int)m.Padding, (int)m.Padding);
            col.spacing = m.Gap;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            ArtureUiKit.FitHeight(card);

            ArtureUiKit.Label(card.transform, title, m.Title, ArtureUiTheme.TextPrimary, FontStyles.Bold);
            ArtureUiKit.Label(card.transform, body, m.Body, ArtureUiTheme.TextSecondary);
            var buttons = ArtureUiKit.Row(card.transform, "Buttons", m.Gap, TextAnchor.MiddleCenter);
            buttons.childForceExpandWidth = true;
            var keep = ArtureButton.Create(buttons.transform, m, ButtonStyle.Ghost, IconKind.None, "Keep going", Hide);
            var end = ArtureButton.Create(buttons.transform, m, ButtonStyle.Danger, IconKind.Stop, confirmLabel, () => { Hide(); onConfirm?.Invoke(); });
            ArtureUiKit.Flex(keep, 1f);
            ArtureUiKit.Flex(end, 1f);
            Root.gameObject.SetActive(false);
        }

        public bool IsVisible => Root.gameObject.activeSelf;

        public void Show()
        {
            Root.SetAsLastSibling();
            Root.gameObject.SetActive(true);
            _group.alpha = 0f;
            UiMotion.Fade(_group, 1f, ArtureUiTheme.FastSeconds);
            UiMotion.Scale(_card, 0.94f, 1f, ArtureUiTheme.NormalSeconds);
        }

        public void Hide()
        {
            if (!IsVisible) return;
            UiMotion.Fade(_group, 0f, ArtureUiTheme.FastSeconds, () => Root.gameObject.SetActive(false));
        }
    }

    /// <summary>Transient pill toast (capturing / logged / info / error).</summary>
    public sealed class ToastWidget
    {
        public readonly RectTransform Root;
        private readonly CanvasGroup _group;
        private readonly ArtureIcon _icon;
        private readonly Image _iconBg;
        private readonly TextMeshProUGUI _text;
        private float _hideAt = -1f;

        public ToastWidget(Transform parent, UiMetrics m)
        {
            var bg = ArtureUiKit.Panel(parent, ArtureUiTheme.PanelRaised, m.Radius * 0.7f, "Toast");
            bg.raycastTarget = false;
            Root = bg.rectTransform;
            _group = bg.gameObject.AddComponent<CanvasGroup>();
            _group.blocksRaycasts = false;
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.8f), (int)(m.Gap * 1.3f), (int)(m.Gap * 0.7f), (int)(m.Gap * 0.7f));
            row.spacing = m.Gap * 0.8f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            var fitter = bg.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _iconBg = ArtureUiKit.Image(bg.transform, ArtureUiTheme.Info, ArtureUiSprites.Circle(), "IconBg");
            var le = _iconBg.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = le.minHeight = le.preferredHeight = m.BadgeSize;
            _icon = ArtureUiKit.Icon(_iconBg.transform, IconKind.Camera, Color.white, m.BadgeSize * 0.55f);
            _icon.GetComponent<LayoutElement>().ignoreLayout = true;
            _icon.rectTransform.anchorMin = _icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _text = ArtureUiKit.Label(bg.transform, "", m.Body, ArtureUiTheme.TextPrimary);
            _text.textWrappingMode = TextWrappingModes.NoWrap;
            _group.alpha = 0f;
            Root.gameObject.SetActive(false);
        }

        public void Show(ToastKind kind, string text)
        {
            switch (kind)
            {
                case ToastKind.Capturing: _iconBg.color = ArtureUiTheme.Info; _icon.Kind = IconKind.Camera; break;
                case ToastKind.Logged: _iconBg.color = ArtureUiTheme.Success; _icon.Kind = IconKind.Check; break;
                case ToastKind.Error: _iconBg.color = ArtureUiTheme.Danger; _icon.Kind = IconKind.Warning; break;
                default: _iconBg.color = ArtureUiTheme.Accent; _icon.Kind = IconKind.Sparkle; break;
            }
            _text.text = text;
            Root.gameObject.SetActive(true);
            Root.SetAsLastSibling();
            UiMotion.Fade(_group, 1f, ArtureUiTheme.FastSeconds);
            UiMotion.Scale(Root, 0.92f, 1f, ArtureUiTheme.NormalSeconds);
            _hideAt = Time.unscaledTime + (kind == ToastKind.Capturing ? 1.6f : 2.4f);
        }

        public void Tick()
        {
            if (_hideAt < 0f || Time.unscaledTime < _hideAt) return;
            _hideAt = -1f;
            UiMotion.Fade(_group, 0f, ArtureUiTheme.NormalSeconds, () => Root.gameObject.SetActive(false));
        }
    }
}
