using System;
using Arture.Procedures;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Arture.Spatial
{
    /// <summary>Common request fields for every indicator.</summary>
    public class IndicatorSpec
    {
        public string Channel = "default";
        public SpatialAnchor Anchor;
        public PlacementIntent Intent = PlacementIntent.Auto;
        public LifetimeMode? Lifetime;
        public double? Seconds;
        public int? Priority;
        public Tone Tone = Tone.Info;
    }

    /// <summary>
    /// Base of everything the <see cref="SpatialPresenter"/> shows. Knows nothing about machines: it may have an
    /// <see cref="Anchor"/>, and the layout solver decides where it goes for the current medium.
    /// </summary>
    public abstract class Indicator : MonoBehaviour
    {
        public int Id { get; internal set; }
        public IndicatorKind Kind { get; protected set; }
        public string Channel { get; internal set; }
        public int Priority { get; internal set; }
        public SpatialAnchor Anchor { get; set; }
        public PlacementIntent Intent { get; set; }
        public Tone Tone { get; protected set; }
        public SpatialPresenter Presenter { get; private set; }
        public SpatialMedium Medium => Presenter != null ? Presenter.Medium : SpatialMedium.PhoneAR;
        public double ShownAt { get; internal set; }

        /// <summary>Dragged or pinned by the user: world-locked (headset) / kept where dropped (phone); the solver leaves it alone.</summary>
        public bool UserPlaced { get; set; }

        /// <summary>Raised once when the indicator is being removed (by anyone).</summary>
        public event Action<Indicator> Removed;

        /// <summary>True once the presenter has let go of it (it may still be fading out).</summary>
        public bool Removing { get; internal set; }

        internal void Attach(SpatialPresenter presenter, IndicatorSpec spec)
        {
            Presenter = presenter;
            Anchor = spec.Anchor;
            Intent = spec.Intent;
            Tone = spec.Tone;
        }

        /// <summary>Builds the visuals for <see cref="Medium"/>. Called once, right after <see cref="Attach"/>.</summary>
        public abstract void Build();

        /// <summary>Per-frame update after layout (symbols place themselves here).</summary>
        public virtual void Tick(Camera cam, float deltaTime) { }

        /// <summary>One-line description for Spatial_List.</summary>
        public virtual string Describe() => Kind.ToString();

        /// <summary>User or AI closes it: goes through the presenter so the ledger stays in sync.</summary>
        public void Close()
        {
            if (Presenter != null) Presenter.Dismiss(Id);
        }

        internal virtual void PlayIn() { }

        /// <summary>Animates out, then destroys. In edit mode it destroys at once.</summary>
        internal virtual void PlayOutAndDestroy()
        {
            SpatialStyle.DestroySafe(gameObject);
        }

        internal void RaiseRemoved()
        {
            try { Removed?.Invoke(this); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        protected virtual void OnDestroy() { }
    }

    /// <summary>
    /// A 2D card. Headset: its own world canvas authored in dmm, scaled by distance so its angular size is constant,
    /// with a bottom grab bar (close · grab · pin). Phone: a card on the presenter's screen overlay with a close button.
    /// Subclasses add rows to <see cref="Content"/>.
    /// </summary>
    public abstract class PanelIndicator : Indicator
    {
        protected UiMetrics M;
        protected CanvasGroup Group;
        protected Image AccentEdge;
        protected TextMeshProUGUI ChipLabel;
        protected ArtureIcon ChipIcon;
        protected HorizontalLayoutGroup HeaderRow;
        private ArtureButton _pinButton;

        /// <summary>Canvas root (headset) or card container (phone). Its pivot is the panel centre.</summary>
        public RectTransform Root { get; private set; }
        /// <summary>The visible card (rim + slate body).</summary>
        public RectTransform Card { get; private set; }
        /// <summary>Column inside the card where content rows go.</summary>
        public RectTransform Content { get; private set; }
        public Canvas WorldCanvas { get; private set; }
        public float WidthUnits { get; private set; }

        // ---- layout state owned by the solver
        internal int Slot = -1;
        internal float SlotInvalidSince = -1f;
        internal bool Placed;
        internal Vector3 TargetPosition;
        internal Quaternion TargetRotation = Quaternion.identity;
        internal float TargetDistance = SpatialStyle.ReadingDistance;
        internal Vector2 TargetScreen;
        internal LeaderLine Leader;

        /// <summary>Size in canvas units (dmm on the headset, reference units on the phone).</summary>
        public Vector2 SizeUnits => Root != null ? Root.rect.size : Vector2.zero;

        // ---- selection & size
        private Image _rimImage;
        private bool _selected;

        /// <summary>This panel's own size multiplier (Spatial_Resize / +− buttons), 0.6–1.8.</summary>
        public float LocalScale { get; private set; } = 1f;

        /// <summary>Local × the worker's global size preference.</summary>
        public float EffectiveScale => LocalScale * FitScale * (Presenter != null ? Presenter.GlobalScale : 1f);

        /// <summary>Set by the layout solver when many panels share the view (0.75–1).</summary>
        internal float FitScale = 1f;

        public bool IsSelected => _selected;

        public void SetLocalScale(float scale)
        {
            LocalScale = Mathf.Clamp(scale, 0.6f, 1.8f);
            ApplyScale();
        }

        public void Grow() => SetLocalScale(LocalScale * 1.15f);
        public void Shrink() => SetLocalScale(LocalScale / 1.15f);

        /// <summary>Re-applies <see cref="EffectiveScale"/> (phone: card scale; headset: used by the next pose).</summary>
        public void ApplyScale()
        {
            if (Root == null) return;
            if (Medium == SpatialMedium.PhoneAR) Root.localScale = Vector3.one * EffectiveScale;
            else transform.localScale = Vector3.one * (Mathf.Max(0.3f, TargetDistance) / 1000f) * EffectiveScale;
        }

        internal void SetSelected(bool selected)
        {
            _selected = selected;
            if (_rimImage == null) return;
            Color tint = SpatialStyle.ToneColor(Tone);
            _rimImage.color = selected ? new Color(tint.r, tint.g, tint.b, 0.95f) : SpatialStyle.Rim;
            var layout = _rimImage.GetComponent<VerticalLayoutGroup>();
            if (layout != null)
            {
                int r = Mathf.CeilToInt(selected ? (Medium == SpatialMedium.Headset ? 3f : 5f) : (Medium == SpatialMedium.Headset ? SpatialStyle.DmmRim : 2f));
                layout.padding = new RectOffset(r, r, r, r);
            }
        }

        /// <summary>Width available to content rows (card width minus rim and padding).</summary>
        protected float ContentWidth => M == null ? WidthUnits : WidthUnits - 2f * (Medium == SpatialMedium.Headset ? SpatialStyle.DmmRim : 2f) - M.Padding * 2f - M.Gap * 0.4f;

        protected void BuildShell(float headsetWidth, string chipText, IconKind chipIcon, Color tint)
        {
            M = SpatialStyle.Metrics(Medium);
            bool headset = Medium == SpatialMedium.Headset;
            float width = headset ? headsetWidth : Presenter.PhoneCardWidth;
            WidthUnits = width;

            if (headset)
            {
                gameObject.layer = 5;
                Root = gameObject.GetComponent<RectTransform>();
                if (Root == null) Root = gameObject.AddComponent<RectTransform>();
                WorldCanvas = gameObject.AddComponent<Canvas>();
                WorldCanvas.renderMode = RenderMode.WorldSpace;
                WorldCanvas.worldCamera = Presenter.ViewCamera;
                WorldCanvas.sortingOrder = 250;
                var scaler = gameObject.AddComponent<CanvasScaler>();
                scaler.dynamicPixelsPerUnit = 4f; // >= ~1000 px per metre at reading distance
                gameObject.AddComponent<GraphicRaycaster>();
                gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
                Root.pivot = new Vector2(0.5f, 0.5f);
                Root.localScale = Vector3.one * (SpatialStyle.ReadingDistance / 1000f);
            }
            else
            {
                Root = ArtureUiKit.Rect(Presenter.OverlaySafeArea, "Panel_" + Kind);
                transform.SetParent(Root, false); // keep this component's GameObject as the logical owner
                Root.anchorMin = Root.anchorMax = new Vector2(0.5f, 1f);
                Root.pivot = new Vector2(0.5f, 1f);
            }

            var stack = Root.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.childAlignment = TextAnchor.UpperCenter;
            stack.spacing = headset ? SpatialStyle.HeadsetBarGap : 0f;
            stack.childControlWidth = stack.childControlHeight = true;
            stack.childForceExpandWidth = stack.childForceExpandHeight = false;
            var fit = Root.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Group = Root.gameObject.AddComponent<CanvasGroup>();

            // Card = thin light rim around the slate body (reads as a physical plate, no glow).
            float rim = headset ? SpatialStyle.DmmRim : 2f;
            var rimImage = ArtureUiKit.Panel(Root, SpatialStyle.Rim, M.Radius, "Card");
            _rimImage = rimImage;
            rimImage.gameObject.AddComponent<PanelSelectHandler>().Panel = this;
            Card = rimImage.rectTransform;
            var cardLe = rimImage.gameObject.AddComponent<LayoutElement>();
            cardLe.minWidth = cardLe.preferredWidth = width;
            var cardCol = rimImage.gameObject.AddComponent<VerticalLayoutGroup>();
            int r = Mathf.CeilToInt(rim);
            cardCol.padding = new RectOffset(r, r, r, r);
            cardCol.childControlWidth = cardCol.childControlHeight = true;
            cardCol.childForceExpandWidth = true;
            cardCol.childForceExpandHeight = false;

            var body = ArtureUiKit.Panel(Card, SpatialStyle.Slate, Mathf.Max(8f, M.Radius - rim), "Body");
            var col = body.gameObject.AddComponent<VerticalLayoutGroup>();
            int p = (int)M.Padding;
            col.padding = new RectOffset(p + (int)(M.Gap * 0.4f), p, p, p);
            col.spacing = M.Gap;
            col.childControlWidth = col.childControlHeight = true;
            col.childForceExpandWidth = true;
            col.childForceExpandHeight = false;
            Content = body.rectTransform;

            // Tone lives on the chip and this thin edge only.
            AccentEdge = ArtureUiKit.Image(body.transform, tint, null, "ToneEdge");
            AccentEdge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var edge = AccentEdge.rectTransform;
            edge.anchorMin = new Vector2(0f, 0f);
            edge.anchorMax = new Vector2(0f, 1f);
            edge.pivot = new Vector2(0f, 0.5f);
            float inset = M.Radius * 0.75f;
            edge.offsetMin = new Vector2(0f, inset);
            edge.offsetMax = new Vector2(headset ? 4f : 7f, -inset);

            HeaderRow = ArtureUiKit.Row(Content, "Header", M.Gap * 0.6f);
            ChipLabel = ArtureUiKit.Chip(HeaderRow.transform, M, chipIcon, chipText, tint, out var chipBg);
            ChipIcon = ChipLabel.transform.parent.GetComponentInChildren<ArtureIcon>();
            // Compact pill: fixed height, fully rounded ends, never stretched by the row.
            float chipH = headset ? 34f : 66f;
            chipBg.pixelsPerUnitMultiplier = 48f / (chipH * 0.5f);
            var chipLe = chipBg.gameObject.AddComponent<LayoutElement>();
            chipLe.minHeight = chipLe.preferredHeight = chipH;
            chipLe.flexibleHeight = 0f;
            ChipLabel.fontSize = headset ? 14f : M.Caption * 1.05f;
            ChipLabel.fontStyle = FontStyles.Bold;
            ChipLabel.characterSpacing = 4f;
            var spacer = ArtureUiKit.Rect(HeaderRow.transform, "Flex");
            ArtureUiKit.Flex(spacer);

            if (headset) BuildBottomBar();
            else
            {
                var smaller = ArtureButton.Create(HeaderRow.transform, M, ButtonStyle.Ghost, IconKind.None, "A−", Shrink);
                SizeTextButton(smaller, M.ButtonHeight * 0.62f);
                var bigger = ArtureButton.Create(HeaderRow.transform, M, ButtonStyle.Ghost, IconKind.None, "A+", Grow);
                SizeTextButton(bigger, M.ButtonHeight * 0.62f);
                var close = ArtureButton.Create(HeaderRow.transform, M, ButtonStyle.Ghost, IconKind.Close, null, Close);
                SizeIconButton(close, M.ButtonHeight * 0.62f);
                var drag = HeaderRow.gameObject.AddComponent<PanelDragHandle>();
                drag.Panel = this;
            }
        }

        private void BuildBottomBar()
        {
            var bar = ArtureUiKit.Row(Root, "Bar", 16f, TextAnchor.MiddleCenter);
            var close = ArtureButton.Create(bar.transform, M, ButtonStyle.Secondary, IconKind.Close, null, Close);
            SizeIconButton(close, 40f);

            // Grab handle: thin pill visual inside a full-size (>= 48 dmm tall) hit area.
            var hit = ArtureUiKit.Image(bar.transform, new Color(1f, 1f, 1f, 0.001f), null, "GrabArea");
            hit.raycastTarget = true;
            var le = hit.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = 160f;
            le.minHeight = le.preferredHeight = 48f;
            var pill = ArtureUiKit.Panel(hit.transform, new Color(1f, 1f, 1f, 0.38f), 5f, "GrabPill");
            pill.raycastTarget = false;
            var prt = pill.rectTransform;
            prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(140f, 10f);
            var drag = hit.gameObject.AddComponent<PanelDragHandle>();
            drag.Panel = this;
            drag.Visual = pill;

            _pinButton = ArtureButton.Create(bar.transform, M, ButtonStyle.Secondary, IconKind.Pin, null, TogglePin);
            SizeIconButton(_pinButton, 40f);

            // Size: − / + (hit targets stay >= 40 dmm; the bar sits outside the card so it never covers content).
            var smaller = ArtureButton.Create(bar.transform, M, ButtonStyle.Secondary, IconKind.None, "−", Shrink);
            SizeTextButton(smaller, 40f);
            var bigger = ArtureButton.Create(bar.transform, M, ButtonStyle.Secondary, IconKind.None, "+", Grow);
            SizeTextButton(bigger, 40f);
        }

        protected static void SizeTextButton(ArtureButton b, float size)
        {
            b.Layout.minWidth = b.Layout.preferredWidth = size * 1.15f;
            b.Layout.minHeight = b.Layout.preferredHeight = size;
            var row = b.GetComponent<HorizontalLayoutGroup>();
            if (row != null) row.padding = new RectOffset(0, 0, 0, 0);
            if (b.Label != null) { b.Label.fontSize = size * 0.42f; b.Label.characterSpacing = 0f; }
        }

        protected static void SizeIconButton(ArtureButton b, float size)
        {
            b.Layout.minWidth = b.Layout.preferredWidth = size;
            b.Layout.minHeight = b.Layout.preferredHeight = size;
            var row = b.GetComponent<HorizontalLayoutGroup>();
            if (row != null) row.padding = new RectOffset(0, 0, 0, 0);
            if (b.Icon != null)
            {
                var ile = b.Icon.GetComponent<LayoutElement>();
                ile.minWidth = ile.preferredWidth = ile.minHeight = ile.preferredHeight = size * 0.5f;
            }
        }

        public void TogglePin() => SetUserPlaced(!UserPlaced);

        public void SetUserPlaced(bool placed)
        {
            UserPlaced = placed;
            if (_pinButton != null) _pinButton.SetStyle(placed ? ButtonStyle.Primary : ButtonStyle.Secondary);
        }

        protected void SetTone(Tone tone, string chipText)
        {
            Tone = tone;
            Color tint = SpatialStyle.ToneColor(tone);
            if (AccentEdge != null) AccentEdge.color = tint;
            if (ChipIcon != null) { ChipIcon.Kind = SpatialStyle.ToneIcon(tone); ChipIcon.color = tint; }
            if (ChipLabel != null) ChipLabel.text = chipText;
        }

        protected TextMeshProUGUI AddTitle(string text)
        {
            var t = ArtureUiKit.Label(Content, text, M.Title, SpatialStyle.Text, FontStyles.Bold);
            t.overflowMode = TextOverflowModes.Overflow;
            t.lineSpacing = 4f;
            return t;
        }

        /// <summary>Body text: fixed size (never auto-shrunk), 1.4 line height, slight tracking, scroll past maxLines.</summary>
        protected TextMeshProUGUI AddBody(Transform parent, string text, float size, Color color, int maxLines, out LayoutElement viewport)
        {
            var scroll = ArtureUiKit.Rect(parent, "BodyScroll");
            viewport = scroll.gameObject.AddComponent<LayoutElement>();
            scroll.gameObject.AddComponent<RectMask2D>();
            var sr = scroll.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 20f;
            var hitBg = scroll.gameObject.AddComponent<Image>();
            hitBg.color = new Color(0f, 0f, 0f, 0.001f); // receives drag-to-scroll

            var label = ArtureUiKit.Label(scroll, text, size, color);
            label.overflowMode = TextOverflowModes.Overflow;
            label.lineSpacing = 20f;       // ~1.4x line height
            label.characterSpacing = 2f;   // +0.02 em
            var lrt = label.rectTransform;
            lrt.anchorMin = new Vector2(0f, 1f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0.5f, 1f);
            lrt.offsetMin = new Vector2(0f, lrt.offsetMin.y); // exactly the viewport width (a default sizeDelta clipped both sides)
            lrt.offsetMax = new Vector2(0f, lrt.offsetMax.y);
            lrt.anchoredPosition = Vector2.zero;
            ArtureUiKit.FitHeight(label);
            sr.content = lrt;
            sr.viewport = scroll;
            label.gameObject.AddComponent<BodyHeightLimiter>().Init(label, viewport, maxLines, size, ContentWidth);
            return label;
        }

        protected TextMeshProUGUI AddFooter(string text)
        {
            var row = ArtureUiKit.Row(Content, "Footer", M.Gap * 0.5f, TextAnchor.UpperLeft);
            ArtureUiKit.Icon(row.transform, IconKind.Document, SpatialStyle.TextMuted, M.Caption * 1.1f);
            var t = ArtureUiKit.Label(row.transform, text, M.Caption, SpatialStyle.TextMuted);
            ArtureUiKit.Flex(t);
            return t;
        }

        /// <summary>Called by the solver after it moved/scaled a headset panel.</summary>
        internal void ApplyHeadsetPose(Vector3 position, Quaternion rotation, float distance, float smoothing)
        {
            if (smoothing >= 1f || !Placed)
            {
                transform.SetPositionAndRotation(position, rotation);
                Placed = true;
            }
            else
            {
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, position, smoothing), Quaternion.Slerp(transform.rotation, rotation, smoothing));
            }
            TargetDistance = distance;
            transform.localScale = Vector3.one * (Mathf.Max(0.3f, distance) / 1000f) * EffectiveScale;
        }

        internal override void PlayIn()
        {
            if (Group == null) return;
            if (!Application.isPlaying) { Group.alpha = 1f; return; }
            Group.alpha = 0f;
            UiMotion.Fade(Group, 1f, ArtureUiTheme.FastSeconds);
            if (Card != null) UiMotion.Scale(Card, 0.96f, 1f, ArtureUiTheme.FastSeconds);
        }

        internal override void PlayOutAndDestroy()
        {
            if (Leader != null) { Leader.Dispose(); Leader = null; }
            GameObject root = Medium == SpatialMedium.PhoneAR && Root != null ? Root.gameObject : gameObject;
            if (!Application.isPlaying || Group == null) { SpatialStyle.DestroySafe(root); return; }
            Group.blocksRaycasts = false;
            UiMotion.Fade(Group, 0f, ArtureUiTheme.FastSeconds, () => SpatialStyle.DestroySafe(root));
        }

        protected override void OnDestroy()
        {
            if (Leader != null) { Leader.Dispose(); Leader = null; }
            // Phone: this component lives under Root; if something destroyed it directly, take the card too.
            if (!Removing && Medium == SpatialMedium.PhoneAR && Root != null && Root.gameObject != gameObject && Application.isPlaying)
                Destroy(Root.gameObject);
        }
    }

    /// <summary>Tap / trigger on a card selects it (focus target for voice controls and resizing).</summary>
    public sealed class PanelSelectHandler : MonoBehaviour, IPointerClickHandler
    {
        public PanelIndicator Panel;

        public void OnPointerClick(PointerEventData e)
        {
            if (Panel == null || Panel.Presenter == null) return;
            Panel.Presenter.Select(Panel.IsSelected ? null : Panel);
        }
    }

    /// <summary>Caps a body label's visible height at N lines; longer text scrolls inside the viewport.</summary>
    public sealed class BodyHeightLimiter : MonoBehaviour
    {
        private TextMeshProUGUI _label;
        private LayoutElement _viewport;
        private int _maxLines;
        private float _size;
        private float _fallbackWidth;
        private string _lastText;
        private float _lastWidth;

        public void Init(TextMeshProUGUI label, LayoutElement viewport, int maxLines, float size, float expectedWidth)
        {
            _label = label;
            _viewport = viewport;
            _maxLines = Mathf.Max(1, maxLines);
            _size = size;
            _fallbackWidth = expectedWidth;
            Refresh();
        }

        private void LateUpdate()
        {
            if (_label == null) return;
            float w = ((RectTransform)_viewport.transform).rect.width;
            if (_label.text != _lastText || !Mathf.Approximately(w, _lastWidth)) Refresh();
        }

        public void Refresh()
        {
            if (_label == null || _viewport == null) return;
            var vrt = (RectTransform)_viewport.transform;
            float width = vrt.rect.width > 1f ? vrt.rect.width : Mathf.Max(100f, _fallbackWidth);
            _lastText = _label.text;
            _lastWidth = vrt.rect.width;
            float preferred;
            if (_label.rectTransform.rect.width > 1f)
            {
                _label.ForceMeshUpdate();
                preferred = _label.preferredHeight; // laid out at its real width: exact
            }
            else preferred = _label.GetPreferredValues(_label.text, width, 0f).y;
            float lineHeight = _size * 1.4f;
            float max = lineHeight * _maxLines;
            _viewport.minHeight = _viewport.preferredHeight = Mathf.Min(Mathf.Max(preferred, lineHeight), max);
        }
    }

    /// <summary>
    /// Drag a panel. Headset: keeps the panel's distance from the head and follows the pointer ray (XRI tracked device,
    /// or the mouse in the Editor). Phone: moves the card on screen. Either way the panel becomes user-placed.
    /// </summary>
    public sealed class PanelDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public PanelIndicator Panel;
        public Image Visual;
        private Vector3 _grabOffset;
        private float _radius;

        public void OnBeginDrag(PointerEventData e)
        {
            if (Panel == null) return;
            Panel.SetUserPlaced(true);
            if (Visual != null) Visual.color = new Color(1f, 1f, 1f, 0.75f);
            if (Panel.Medium != SpatialMedium.Headset) return;
            var cam = Panel.Presenter.ViewCamera;
            if (cam == null || !TryGetRay(e, cam, out var ray)) return;
            _radius = Vector3.Distance(cam.transform.position, Panel.transform.position);
            Vector3 hit = ray.origin + ray.direction * _radius;
            _grabOffset = Panel.transform.position - hit;
        }

        public void OnDrag(PointerEventData e)
        {
            if (Panel == null) return;
            if (Panel.Medium == SpatialMedium.Headset)
            {
                var cam = Panel.Presenter.ViewCamera;
                if (cam == null || !TryGetRay(e, cam, out var ray)) return;
                Vector3 head = cam.transform.position;
                Vector3 hit = ray.origin + ray.direction * Mathf.Max(0.85f, _radius);
                Vector3 pos = hit + _grabOffset;
                // Keep it at reading distance (VAC-safe) and upright, facing the head.
                Vector3 fromHead = pos - head;
                float d = Mathf.Clamp(fromHead.magnitude, 0.85f, 2.2f);
                pos = head + fromHead.normalized * d;
                Vector3 flat = Vector3.ProjectOnPlane(pos - head, Vector3.up);
                var rot = flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : Panel.transform.rotation;
                Panel.ApplyHeadsetPose(pos, rot, d, 1f);
            }
            else if (Panel.Root != null)
            {
                var canvas = Panel.Root.GetComponentInParent<Canvas>();
                float scale = canvas != null ? canvas.scaleFactor : 1f;
                Panel.Root.anchoredPosition += e.delta / Mathf.Max(0.01f, scale);
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (Visual != null) Visual.color = new Color(1f, 1f, 1f, 0.38f);
        }

        private static bool TryGetRay(PointerEventData e, Camera cam, out Ray ray)
        {
            if (e is TrackedDeviceEventData tracked && tracked.rayPoints != null && tracked.rayPoints.Count >= 2)
            {
                Vector3 a = tracked.rayPoints[0], b = tracked.rayPoints[1];
                ray = new Ray(a, (b - a).normalized);
                return true;
            }
            ray = cam.ScreenPointToRay(e.position);
            return true;
        }
    }
}
