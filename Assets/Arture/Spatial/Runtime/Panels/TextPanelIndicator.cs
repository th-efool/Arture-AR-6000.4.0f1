using System;
using System.Collections.Generic;
using Arture.Procedures;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Spatial
{
    public sealed class PanelButton
    {
        public string Label;
        public IconKind Icon = IconKind.None;
        public ButtonStyle Style = ButtonStyle.Secondary;
        public Action OnClick;
    }

    public sealed class TextSpec : IndicatorSpec
    {
        public string Title;
        public string Body;
        /// <summary>Small muted line at the bottom (manual citations, source).</summary>
        public string Footer;
        /// <summary>Chip word; defaults to the tone word (Info, Warning, ...).</summary>
        public string ChipText;
        /// <summary>Optional action row (confirm cards). A card with buttons counts as <see cref="IndicatorKind.Confirm"/>.</summary>
        public List<PanelButton> Buttons;
    }

    /// <summary>
    /// Readable text card: chip (tone icon + one word) · title · body · footer · optional buttons.
    /// Fixed type sizes per medium (no auto-shrink), content-driven height, long bodies scroll.
    /// </summary>
    public sealed class TextPanelIndicator : PanelIndicator
    {
        private TextSpec _spec;
        private TextMeshProUGUI _title, _body, _footer;
        private GameObject _footerRow;

        public string Title => _title != null ? _title.text : _spec?.Title ?? string.Empty;
        public string Body => _body != null ? _body.text : _spec?.Body ?? string.Empty;
        public string Footer => _footer != null && _footerRow != null && _footerRow.activeSelf ? _footer.text : string.Empty;

        internal void Configure(TextSpec spec)
        {
            _spec = spec;
            Kind = spec.Buttons != null && spec.Buttons.Count > 0 ? IndicatorKind.Confirm : IndicatorKind.Text;
        }

        public override void Build()
        {
            var tone = _spec.Tone;
            BuildShell(SpatialStyle.HeadsetTextWidth, ChipWord(_spec.ChipText, tone), SpatialStyle.ToneIcon(tone), SpatialStyle.ToneColor(tone));

            _title = AddTitle(_spec.Title ?? string.Empty);
            _title.gameObject.SetActive(!string.IsNullOrWhiteSpace(_spec.Title));

            int maxLines = Medium == SpatialMedium.Headset ? 9 : 7;
            _body = AddBody(Content, _spec.Body ?? string.Empty, M.Body, SpatialStyle.Text, maxLines, out _);

            _footer = AddFooter(_spec.Footer ?? string.Empty);
            _footerRow = _footer.transform.parent.gameObject;
            _footerRow.SetActive(!string.IsNullOrWhiteSpace(_spec.Footer));

            if (_spec.Buttons != null && _spec.Buttons.Count > 0)
            {
                var row = ArtureUiKit.Row(Content, "Actions", M.Gap * 0.7f, TextAnchor.MiddleRight);
                foreach (var b in _spec.Buttons)
                {
                    var captured = b;
                    var btn = ArtureButton.Create(row.transform, M, b.Style, b.Icon, b.Label, () => captured.OnClick?.Invoke());
                    ArtureUiKit.Flex(btn, 1f);
                }
            }
            SpatialStyle.ForceLayout(Root);
        }

        /// <summary>Replaces the content in place (same panel, same slot, timer restarted by the caller).</summary>
        public void SetContent(string title, string body, string footer, Tone tone, string chipText = null)
        {
            if (_title != null)
            {
                _title.text = title ?? string.Empty;
                _title.gameObject.SetActive(!string.IsNullOrWhiteSpace(title));
            }
            if (_body != null) _body.text = body ?? string.Empty;
            if (_footer != null)
            {
                _footer.text = footer ?? string.Empty;
                _footerRow.SetActive(!string.IsNullOrWhiteSpace(footer));
            }
            SetTone(tone, ChipWord(chipText, tone));
            var limiter = _body != null ? _body.GetComponent<BodyHeightLimiter>() : null;
            if (limiter != null) limiter.Refresh();
            SpatialStyle.ForceLayout(Root);
        }

        public override string Describe()
        {
            string head = string.IsNullOrWhiteSpace(Title) ? Body : Title;
            if (head.Length > 80) head = head.Substring(0, 77) + "...";
            return $"{(Kind == IndicatorKind.Confirm ? "confirm" : "text")} [{SpatialParse.ToneWord(Tone).ToLowerInvariant()}] {head}";
        }

        private static string ChipWord(string chip, Tone tone) => string.IsNullOrWhiteSpace(chip) ? SpatialParse.ToneWord(tone) : chip.Trim();
    }
}
