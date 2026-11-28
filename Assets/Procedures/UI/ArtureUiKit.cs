using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Arture.Procedures
{
    /// <summary>Minimal tween runner (unscaled time, ease-out cubic). One tween per (target, channel); a new one replaces the old.</summary>
    public sealed class UiMotion : MonoBehaviour
    {
        private static UiMotion _runner;
        private readonly Dictionary<(UnityEngine.Object, string), Coroutine> _running = new Dictionary<(UnityEngine.Object, string), Coroutine>();

        private static UiMotion Runner
        {
            get
            {
                if (_runner != null) return _runner;
                var go = new GameObject("[Arture UiMotion]") { hideFlags = HideFlags.HideInHierarchy };
                DontDestroyOnLoad(go);
                _runner = go.AddComponent<UiMotion>();
                return _runner;
            }
        }

        public static void Tween(UnityEngine.Object target, string channel, float seconds, Action<float> apply, Action done = null)
        {
            if (target == null) return;
            var r = Runner;
            var key = (target, channel);
            if (r._running.TryGetValue(key, out var c) && c != null) r.StopCoroutine(c);
            r._running[key] = r.StartCoroutine(r.Run(key, target, seconds, apply, done));
        }

        public static void Fade(CanvasGroup group, float to, float seconds = ArtureUiTheme.NormalSeconds, Action done = null)
        {
            if (group == null) return;
            float from = group.alpha;
            Tween(group, "alpha", seconds, t => group.alpha = Mathf.Lerp(from, to, t), done);
        }

        public static void Scale(Transform t, float from, float to, float seconds = ArtureUiTheme.NormalSeconds)
        {
            if (t == null) return;
            Tween(t, "scale", seconds, k => t.localScale = Vector3.one * Mathf.Lerp(from, to, k));
        }

        private IEnumerator Run((UnityEngine.Object, string) key, UnityEngine.Object target, float seconds, Action<float> apply, Action done)
        {
            float start = Time.unscaledTime;
            while (target != null)
            {
                float k = seconds <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / seconds);
                float eased = 1f - Mathf.Pow(1f - k, 3f);
                apply(eased);
                if (k >= 1f) break;
                yield return null;
            }
            _running.Remove(key);
            if (target != null) done?.Invoke();
        }
    }

    public enum ButtonStyle { Primary, Secondary, Ghost, Danger, Icon }

    /// <summary>Rounded button with icon + label, press scale feedback and an interactable state.</summary>
    public sealed class ArtureButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Button Button { get; private set; }
        public Image Background { get; private set; }
        public ArtureIcon Icon { get; private set; }
        public TextMeshProUGUI Label { get; private set; }
        public LayoutElement Layout { get; private set; }
        private ButtonStyle _style;
        private float _lastClick = -10f;
        private Action _onClick;

        /// <summary>Clicks closer together than this are ignored (prevents double-submit).</summary>
        public float DebounceSeconds = 0.35f;

        public static ArtureButton Create(Transform parent, UiMetrics m, ButtonStyle style, IconKind icon, string label, Action onClick)
        {
            var bg = ArtureUiKit.Panel(parent, StyleBg(style), m.ButtonHeight * 0.5f, "Button");
            var go = bg.gameObject;
            var b = go.AddComponent<ArtureButton>();
            b._style = style;
            b.Background = bg;
            b.Button = go.AddComponent<Button>();
            b.Button.transition = Selectable.Transition.None;
            b.Button.onClick.AddListener(b.HandleClick);
            b._onClick = onClick;
            b.Layout = go.AddComponent<LayoutElement>();
            b.Layout.minHeight = b.Layout.preferredHeight = style == ButtonStyle.Icon ? m.ButtonHeight : m.ButtonHeight;
            if (style == ButtonStyle.Icon) b.Layout.minWidth = b.Layout.preferredWidth = m.ButtonHeight;

            var row = go.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.spacing = m.Gap * 0.6f;
            row.padding = new RectOffset((int)m.Padding / 2, (int)m.Padding / 2, 0, 0);
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;

            Color fg = StyleFg(style);
            if (icon != IconKind.None) b.Icon = ArtureUiKit.Icon(go.transform, icon, fg, style == ButtonStyle.Icon ? m.IconSize * 1.05f : m.IconSize * 0.9f);
            if (!string.IsNullOrEmpty(label) && style != ButtonStyle.Icon)
            {
                b.Label = ArtureUiKit.Label(go.transform, label, m.Body, fg, FontStyles.Bold, TextAlignmentOptions.Center);
                b.Label.textWrappingMode = TextWrappingModes.NoWrap;
            }
            return b;
        }

        public void Set(IconKind icon, string label)
        {
            if (Icon != null) Icon.Kind = icon;
            if (Label != null) Label.text = label;
        }

        public void SetInteractable(bool interactable)
        {
            Button.interactable = interactable;
            var cg = GetComponent<CanvasGroup>();
            if (cg == null) cg = gameObject.AddComponent<CanvasGroup>();
            cg.alpha = interactable ? 1f : 0.45f;
            cg.blocksRaycasts = interactable;
        }

        public void SetStyle(ButtonStyle style)
        {
            _style = style;
            Background.color = StyleBg(style);
            Color fg = StyleFg(style);
            if (Icon != null) Icon.color = fg;
            if (Label != null) Label.color = fg;
        }

        private void HandleClick()
        {
            if (Time.unscaledTime - _lastClick < DebounceSeconds) return;
            _lastClick = Time.unscaledTime;
            _onClick?.Invoke();
        }

        public void OnPointerDown(PointerEventData e) { if (Button.interactable) UiMotion.Scale(transform, transform.localScale.x, 0.96f, ArtureUiTheme.FastSeconds * 0.6f); }
        public void OnPointerUp(PointerEventData e) => UiMotion.Scale(transform, transform.localScale.x, 1f, ArtureUiTheme.FastSeconds);
        public void OnPointerExit(PointerEventData e) => UiMotion.Scale(transform, transform.localScale.x, 1f, ArtureUiTheme.FastSeconds);

        private static Color StyleBg(ButtonStyle s)
        {
            switch (s)
            {
                case ButtonStyle.Primary: return ArtureUiTheme.Accent;
                case ButtonStyle.Danger: return ArtureUiTheme.DangerSoft;
                case ButtonStyle.Ghost: return new Color(1f, 1f, 1f, 0.06f);
                default: return ArtureUiTheme.PanelRaised;
            }
        }

        private static Color StyleFg(ButtonStyle s)
        {
            switch (s)
            {
                case ButtonStyle.Primary: return new Color32(0x1A, 0x12, 0x08, 0xFF);
                case ButtonStyle.Danger: return ArtureUiTheme.Danger;
                default: return ArtureUiTheme.TextPrimary;
            }
        }
    }

    /// <summary>Pill switch with animated knob.</summary>
    public sealed class ArtureSwitch : MonoBehaviour, IPointerClickHandler
    {
        private Image _track;
        private RectTransform _knob;
        private bool _on;
        private float _w, _h;
        public event Action<bool> Toggled;
        public bool IsOn => _on;

        public static ArtureSwitch Create(Transform parent, UiMetrics m)
        {
            float h = m.ButtonHeight * 0.48f, w = h * 1.75f;
            var track = ArtureUiKit.Panel(parent, ArtureUiTheme.Track, h * 0.5f, "Switch");
            var le = track.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = w;
            le.minHeight = le.preferredHeight = h;
            var sw = track.gameObject.AddComponent<ArtureSwitch>();
            sw._track = track;
            sw._w = w;
            sw._h = h;
            var knob = ArtureUiKit.Image(track.transform, Color.white, ArtureUiSprites.Circle(), "Knob");
            sw._knob = knob.rectTransform;
            sw._knob.anchorMin = sw._knob.anchorMax = new Vector2(0f, 0.5f);
            sw._knob.sizeDelta = new Vector2(h - 8f, h - 8f);
            sw.Set(false, false);
            return sw;
        }

        public void Set(bool on, bool animate = true)
        {
            _on = on;
            float x0 = _knob.anchoredPosition.x;
            float x1 = on ? _w - _h * 0.5f : _h * 0.5f;
            Color c0 = _track.color, c1 = on ? ArtureUiTheme.Success : ArtureUiTheme.Track;
            if (!animate) { _knob.anchoredPosition = new Vector2(x1, 0f); _track.color = c1; return; }
            UiMotion.Tween(_knob, "x", ArtureUiTheme.FastSeconds, k =>
            {
                _knob.anchoredPosition = new Vector2(Mathf.Lerp(x0, x1, k), 0f);
                _track.color = Color.Lerp(c0, c1, k);
            });
        }

        public void OnPointerClick(PointerEventData e)
        {
            Set(!_on);
            Toggled?.Invoke(_on);
        }
    }

    /// <summary>Animated voice waveform; feed <see cref="Level"/> 0..1 every frame.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArtureWaveform : MaskableGraphic
    {
        public int Bars = 28;
        public float Level;
        public bool Active;
        private float[] _heights;

        private void Update()
        {
            if (_heights == null || _heights.Length != Bars) _heights = new float[Bars];
            float t = Time.unscaledTime;
            for (int i = 0; i < Bars; i++)
            {
                float idle = 0.12f + 0.05f * Mathf.Sin(t * 2f + i * 0.7f);
                float live = Mathf.Clamp01(Level) * (0.35f + 0.65f * Mathf.Abs(Mathf.Sin(t * 9f + i * 1.3f) * Mathf.Cos(t * 4.3f + i * 0.4f)));
                float target = Active ? Mathf.Max(idle, live) : idle * 0.6f;
                _heights[i] = Mathf.Lerp(_heights[i], target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 18f));
            }
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_heights == null) return;
            Rect r = GetPixelAdjustedRect();
            float slot = r.width / Bars;
            float barW = slot * 0.5f;
            Color32 c = color;
            for (int i = 0; i < Bars; i++)
            {
                float h = Mathf.Max(2f, _heights[i] * r.height);
                float x = r.xMin + i * slot + (slot - barW) * 0.5f;
                float y0 = r.center.y - h * 0.5f, y1 = r.center.y + h * 0.5f;
                int v = vh.currentVertCount;
                vh.AddVert(new Vector3(x, y0), c, Vector2.zero);
                vh.AddVert(new Vector3(x, y1), c, Vector2.zero);
                vh.AddVert(new Vector3(x + barW, y1), c, Vector2.zero);
                vh.AddVert(new Vector3(x + barW, y0), c, Vector2.zero);
                vh.AddTriangle(v, v + 1, v + 2);
                vh.AddTriangle(v, v + 2, v + 3);
            }
        }
    }

    /// <summary>Procedural UGUI builders shared by both HUD layouts.</summary>
    public static class ArtureUiKit
    {
        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static void Stretch(RectTransform rt, float inset = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        public static Image Image(Transform parent, Color color, Sprite sprite, string name)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Rounded panel. Radius is in canvas units.</summary>
        public static Image Panel(Transform parent, Color color, float radius, string name)
        {
            var img = Image(parent, color, ArtureUiSprites.RoundedRect(), name);
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 48f / Mathf.Max(1f, radius);
            img.raycastTarget = true; // panels swallow clicks so the AR scene behind is not touched
            return img;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color, FontStyles style = FontStyles.Normal, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var rt = Rect(parent, "Text");
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text ?? string.Empty;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = style;
            t.alignment = align;
            t.raycastTarget = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.richText = true;
            return t;
        }

        public static ArtureIcon Icon(Transform parent, IconKind kind, Color color, float size)
        {
            var rt = Rect(parent, "Icon_" + kind);
            var icon = rt.gameObject.AddComponent<ArtureIcon>();
            icon.Kind = kind;
            icon.color = color;
            icon.raycastTarget = false;
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = size;
            le.minHeight = le.preferredHeight = size;
            rt.sizeDelta = new Vector2(size, size);
            return icon;
        }

        public static VerticalLayoutGroup Column(Transform parent, string name, float spacing, RectOffset padding = null, TextAnchor align = TextAnchor.UpperLeft)
        {
            var rt = Rect(parent, name);
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = padding ?? new RectOffset();
            v.childAlignment = align;
            v.childControlWidth = v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Row(Transform parent, string name, float spacing, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = Rect(parent, name);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childAlignment = align;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            return h;
        }

        public static LayoutElement Flex(Component c, float flexibleWidth = 1f, float minHeight = -1f)
        {
            var le = c.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = flexibleWidth;
            if (minHeight >= 0f) le.minHeight = minHeight;
            return le;
        }

        public static void FitHeight(Component c)
        {
            var f = c.GetComponent<ContentSizeFitter>();
            if (f == null) f = c.gameObject.AddComponent<ContentSizeFitter>();
            f.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            f.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        /// <summary>Icon + short text pill.</summary>
        public static TextMeshProUGUI Chip(Transform parent, UiMetrics m, IconKind icon, string text, Color tint, out Image background)
        {
            // Neutral surface; the icon carries the tint, so a row of chips never turns into a colour salad.
            background = Panel(parent, new Color(1f, 1f, 1f, 0.06f), m.ButtonHeight * 0.3f, "Chip");
            background.raycastTarget = false;
            var row = background.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset((int)(m.Gap * 0.9f), (int)(m.Gap * 1.1f), (int)(m.Gap * 0.45f), (int)(m.Gap * 0.45f));
            row.spacing = m.Gap * 0.5f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            Icon(background.transform, icon, tint, m.Caption * 1.1f);
            var label = Label(background.transform, text, m.Small, ArtureUiTheme.TextPrimary, FontStyles.Normal);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            return label;
        }

        /// <summary>Horizontal progress bar; returns the fill image (fillAmount 0..1).</summary>
        public static Image ProgressBar(Transform parent, float height)
        {
            var track = Panel(parent, ArtureUiTheme.Track, height * 0.5f, "Progress");
            track.raycastTarget = false;
            var le = track.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = height;
            var fill = Panel(track.transform, ArtureUiTheme.Accent, height * 0.5f, "Fill");
            fill.raycastTarget = false;
            fill.rectTransform.anchorMin = new Vector2(0f, 0f);
            fill.rectTransform.anchorMax = new Vector2(0f, 1f);
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            return fill;
        }

        public static void SetProgress(Image fill, float value, bool animate = true)
        {
            var rt = fill.rectTransform;
            float from = rt.anchorMax.x;
            float to = Mathf.Clamp01(value);
            if (!animate) { rt.anchorMax = new Vector2(to, 1f); return; }
            UiMotion.Tween(rt, "progress", ArtureUiTheme.NormalSeconds, k => rt.anchorMax = new Vector2(Mathf.Lerp(from, to, k), 1f));
        }

        /// <summary>Circle badge holding a number or an icon.</summary>
        public static Image Badge(Transform parent, float size, out TextMeshProUGUI number, out ArtureIcon icon)
        {
            var bg = Image(parent, ArtureUiTheme.Track, ArtureUiSprites.Circle(), "Badge");
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = size;
            le.minHeight = le.preferredHeight = size;
            number = Label(bg.transform, string.Empty, size * 0.48f, ArtureUiTheme.TextPrimary, FontStyles.Bold, TextAlignmentOptions.Center);
            Stretch(number.rectTransform);
            number.textWrappingMode = TextWrappingModes.NoWrap;
            icon = Icon(bg.transform, IconKind.Check, ArtureUiTheme.TextPrimary, size * 0.62f);
            var irt = icon.rectTransform;
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            icon.GetComponent<LayoutElement>().ignoreLayout = true;
            return bg;
        }

        public static void Spacer(Transform parent, float height)
        {
            var rt = Rect(parent, "Spacer");
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = height;
        }

        public static Image Divider(Transform parent)
        {
            var img = Image(parent, ArtureUiTheme.Stroke, null, "Divider");
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 2f;
            return img;
        }

        public static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string a = parts[0].Substring(0, 1);
            string b = parts.Length > 1 ? parts[parts.Length - 1].Substring(0, 1) : string.Empty;
            return (a + b).ToUpperInvariant();
        }

        public static string FormatDuration(TimeSpan t)
        {
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
            return $"{t.Minutes}:{t.Seconds:00}";
        }
    }
}
