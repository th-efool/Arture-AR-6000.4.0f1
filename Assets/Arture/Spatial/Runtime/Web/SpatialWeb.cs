using System;
using System.Collections.Generic;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// How a web page is shown. The default opens the system browser (Meta Browser on Quest, Chrome/Safari on phones).
    /// A texture-based webview plugin can implement this with <see cref="CanEmbed"/> = true and render into
    /// <see cref="WebPanelIndicator.Surface"/>; set it once at start-up: <c>SpatialWeb.Provider = new MyWebViewProvider();</c>
    /// </summary>
    public interface IWebSurfaceProvider
    {
        string Name { get; }
        bool CanEmbed { get; }
        bool Open(Uri uri, WebPanelIndicator panel, out string error);
        void Close(WebPanelIndicator panel);
    }

    /// <summary>Optional: providers that host the page themselves can navigate natively.</summary>
    public interface IWebNavigation
    {
        bool GoBack(WebPanelIndicator panel);
        bool GoForward(WebPanelIndicator panel);
        bool Reload(WebPanelIndicator panel);
        bool Scroll(WebPanelIndicator panel, float pages);
    }

    /// <summary>Opens pages in the platform browser. Works on every target with no plugin; the app keeps running.</summary>
    public sealed class ExternalBrowserProvider : IWebSurfaceProvider
    {
        public string Name => "system browser";
        public bool CanEmbed => false;

        public bool Open(Uri uri, WebPanelIndicator panel, out string error)
        {
            error = null;
            if (uri == null) { error = "no address"; return false; }
            if (!Application.isPlaying) return true; // never launch a browser from edit-mode tests
            Application.OpenURL(uri.AbsoluteUri);
            return true;
        }

        public void Close(WebPanelIndicator panel) { }
    }

    public static class SpatialWeb
    {
        private static IWebSurfaceProvider _provider;
        private static WebPolicy _policy;

        public static IWebSurfaceProvider Provider
        {
            get => _provider ?? (_provider = new ExternalBrowserProvider());
            set => _provider = value;
        }

        /// <summary>Allow-list and search engine from <see cref="SpatialSettings"/> (+ the backend host when configured).</summary>
        public static WebPolicy Policy
        {
            get
            {
                if (_policy != null) return _policy;
                var s = SpatialSettings.Load();
                _policy = new WebPolicy(s.allowedHosts != null && s.allowedHosts.Count > 0 ? s.allowedHosts : null);
                if (!string.IsNullOrWhiteSpace(s.searchUrlPrefix)) _policy.SearchUrlPrefix = s.searchUrlPrefix.Trim();
                return _policy;
            }
        }

        public static void ResetPolicy() => _policy = null;
    }
}
