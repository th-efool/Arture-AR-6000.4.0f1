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
        private TextMeshProUGUI _status, _title, _url;
        private IWebSurfaceProvider _provider;
        private readonly System.Collections.Generic.List<Uri> _history = new System.Collections.Generic.List<Uri>();
        private int _historyIndex = -1;

        public Uri Uri => _spec?.Uri;
        public bool CanGoBack => _historyIndex > 0;
        public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;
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
            _title = AddTitle(string.IsNullOrWhiteSpace(_spec.Title) ? host : _spec.Title);
            if (!string.IsNullOrWhiteSpace(_spec.Reason))
                AddBody(Content, _spec.Reason, M.Body, SpatialStyle.TextSecondary, 3, out _);

            _url = ArtureUiKit.Label(Content, Shorten(_spec.Uri?.AbsoluteUri), M.Caption, SpatialStyle.TextMuted);
            _url.textWrappingMode = TextWrappingModes.NoWrap;
            _url.overflowMode = TextOverflowModes.Ellipsis;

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
            var row = ArtureUiKit.Row(Content, "Actions", M.Gap * 0.6f, TextAnchor.MiddleRight);
            var back = ArtureButton.Create(row.transform, M, ButtonStyle.Secondary, IconKind.ChevronLeft, null, () => GoBack());
            SizeIconButton(back, M.ButtonHeight * 0.8f);
            var fwd = ArtureButton.Create(row.transform, M, ButtonStyle.Secondary, IconKind.ChevronRight, null, () => GoForward());
            SizeIconButton(fwd, M.ButtonHeight * 0.8f);
            var open = ArtureButton.Create(row.transform, M, ButtonStyle.Secondary, IconKind.Globe, _provider.CanEmbed ? "Reload" : "Open again", () => Reload());
            ArtureUiKit.Flex(open, 1f);
            SpatialStyle.ForceLayout(Root);
            Navigate(_spec.Uri, _spec.Title);
        }

        /// <summary>Goes to a new address in this panel (adds to its history).</summary>
        public bool Navigate(Uri uri, string title = null)
        {
            if (uri == null) return false;
            if (_historyIndex < _history.Count - 1) _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            _history.Add(uri);
            _historyIndex = _history.Count - 1;
            return Show(uri, title);
        }

        public bool GoBack()
        {
            if (_provider is IWebNavigation nav && nav.GoBack(this)) return true;
            if (!CanGoBack) return false;
            _historyIndex--;
            return Show(_history[_historyIndex], null);
        }

        public bool GoForward()
        {
            if (_provider is IWebNavigation nav && nav.GoForward(this)) return true;
            if (!CanGoForward) return false;
            _historyIndex++;
            return Show(_history[_historyIndex], null);
        }

        public bool Reload()
        {
            if (_provider is IWebNavigation nav && nav.Reload(this)) return true;
            return _spec.Uri != null && Show(_spec.Uri, null);
        }

        public bool Scroll(float pages) => _provider is IWebNavigation nav && nav.Scroll(this, pages);

        private bool Show(Uri uri, string title)
        {
            _spec.Uri = uri;
            string host = WebPolicy.NormalizeHost(uri.Host);
            if (_title != null) _title.text = string.IsNullOrWhiteSpace(title) ? (_history.Count > 1 ? host : (_title.text.Length > 0 ? _title.text : host)) : title;
            if (_url != null) _url.text = Shorten(uri.AbsoluteUri);
            OpenNow();
            if (Presenter != null) Presenter.Touch(Id);
            return Opened;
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

        public override string Describe() =>
            $"web {(_spec?.Uri != null ? _spec.Uri.AbsoluteUri : "")} ({(Opened ? "open" : "not opened")}, {(_provider != null && _provider.CanEmbed ? "in app" : "in the device browser")}, history {_historyIndex + 1}/{_history.Count})";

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
