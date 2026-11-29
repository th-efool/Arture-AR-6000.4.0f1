using System;
using Arture.Procedures;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Spatial
{
    public sealed class WebSpec : IndicatorSpec
    {
        public Uri Uri;
        public string Title;
        /// <summary>Why the page was opened (shown as the body line).</summary>
        public string Reason;
    }

    /// <summary>
    /// A web page. With an embedding provider the page renders into <see cref="Surface"/>; with the default external
    /// browser the card is a short-lived "opened in browser" receipt with an Open-again button.
    /// </summary>
    public sealed class WebPanelIndicator : PanelIndicator
    {
        private WebSpec _spec;
        private TextMeshProUGUI _status;
        private IWebSurfaceProvider _provider;

        public Uri Uri => _spec?.Uri;
        /// <summary>Render target area for embedding providers (null when the provider cannot embed).</summary>
        public RawImage Surface { get; private set; }
        public bool Opened { get; private set; }
        public string LastError { get; private set; }

        internal void Configure(WebSpec spec)
        {
            _spec = spec;
            Kind = IndicatorKind.Web;
        }

        public override void Build()
        {
            _provider = SpatialWeb.Provider;
            BuildShell(SpatialStyle.HeadsetWebWidth, "Web", IconKind.Globe, ArtureUiTheme.Info);
            if (ChipIcon != null) ChipIcon.Kind = IconKind.Globe;

            string host = _spec.Uri != null ? WebPolicy.NormalizeHost(_spec.Uri.Host) : "";
            AddTitle(string.IsNullOrWhiteSpace(_spec.Title) ? host : _spec.Title);
            if (!string.IsNullOrWhiteSpace(_spec.Reason))
                AddBody(Content, _spec.Reason, M.Body, SpatialStyle.TextSecondary, 3, out _);

            var url = ArtureUiKit.Label(Content, Shorten(_spec.Uri?.AbsoluteUri), M.Caption, SpatialStyle.TextMuted);
            url.textWrappingMode = TextWrappingModes.NoWrap;
            url.overflowMode = TextOverflowModes.Ellipsis;

            if (_provider.CanEmbed)
            {
                var frame = ArtureUiKit.Panel(Content, Color.black, M.Radius * 0.4f, "Surface");
                var le = frame.gameObject.AddComponent<LayoutElement>();
                le.minHeight = le.preferredHeight = (WidthUnits - M.Padding * 2f) * 0.625f;
                var raw = ArtureUiKit.Rect(frame.transform, "Page");
                ArtureUiKit.Stretch(raw);
                Surface = raw.gameObject.AddComponent<RawImage>();
                Surface.color = Color.white;
            }

            _status = ArtureUiKit.Label(Content, string.Empty, M.Small, SpatialStyle.TextSecondary);
            var row = ArtureUiKit.Row(Content, "Actions", M.Gap * 0.7f, TextAnchor.MiddleRight);
            var open = ArtureButton.Create(row.transform, M, ButtonStyle.Secondary, IconKind.Globe, "Open again", OpenNow);
            ArtureUiKit.Flex(open, 1f);
            SpatialStyle.ForceLayout(Root);
            OpenNow();
        }

        public void OpenNow()
        {
            if (_spec.Uri == null) return;
            Opened = _provider.Open(_spec.Uri, this, out string error);
            LastError = error;
            if (_status != null)
                _status.text = Opened
                    ? (_provider.CanEmbed ? string.Empty : $"Opened in the {_provider.Name}.")
                    : $"Couldn't open it: {error}";
        }

        public override string Describe() => $"web {(_spec?.Uri != null ? _spec.Uri.Host : "")} ({(Opened ? "open" : "not opened")})";

        protected override void OnDestroy()
        {
            base.OnDestroy();
            try { _provider?.Close(this); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        private static string Shorten(string url)
        {
            if (string.IsNullOrEmpty(url)) return string.Empty;
            return url.Length > 90 ? url.Substring(0, 87) + "…" : url;
        }
    }
}
