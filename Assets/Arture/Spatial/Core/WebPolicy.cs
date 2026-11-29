using System;
using System.Collections.Generic;

namespace Arture.Spatial
{
    public enum WebDecision { Allowed, NeedsConfirmation, Blocked }

    /// <summary>
    /// Safety rules for AI-initiated browsing. Only http(s) is ever opened; script/file/data/intent URLs are blocked.
    /// Allow-listed hosts open straight away; any other host needs the technician's yes first.
    /// </summary>
    public sealed class WebPolicy
    {
        public static readonly string[] DefaultAllowedHosts =
        {
            "youtube.com", "youtu.be", "youtube-nocookie.com",
            "wikipedia.org", "wikimedia.org",
            "duckduckgo.com", "google.com", "bing.com"
        };

        private readonly List<string> _allowed = new List<string>();

        /// <summary>Search page used for "search the web for ..." (query is appended URL-encoded).</summary>
        public string SearchUrlPrefix = "https://duckduckgo.com/?q=";

        public WebPolicy(IEnumerable<string> allowedHosts = null)
        {
            foreach (var h in allowedHosts ?? DefaultAllowedHosts) Allow(h);
        }

        public IReadOnlyList<string> AllowedHosts => _allowed;

        public void Allow(string host)
        {
            string h = NormalizeHost(host);
            if (h.Length > 0 && !_allowed.Contains(h)) _allowed.Add(h);
        }

        /// <summary>Parses and normalizes a model-supplied URL. Adds https:// when the scheme is missing.</summary>
        public static bool TryNormalize(string raw, out Uri uri, out string error)
        {
            uri = null;
            error = null;
            string s = (raw ?? string.Empty).Trim();
            if (s.Length == 0) { error = "url is empty"; return false; }
            if (s.Length > 2048) { error = "url is too long"; return false; }

            int colon = s.IndexOf(':');
            int slash = s.IndexOf('/');
            bool hasScheme = colon > 0 && (slash < 0 || colon < slash);
            if (hasScheme)
            {
                string scheme = s.Substring(0, colon).ToLowerInvariant();
                if (scheme != "http" && scheme != "https") { error = $"scheme '{scheme}' is not allowed"; return false; }
            }
            else
            {
                s = "https://" + s.TrimStart('/');
            }

            if (!Uri.TryCreate(s, UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https") || string.IsNullOrEmpty(uri.Host))
            {
                uri = null;
                error = "not a valid web address";
                return false;
            }
            if (!string.IsNullOrEmpty(uri.UserInfo)) { uri = null; error = "addresses with credentials are not allowed"; return false; }
            return true;
        }

        public WebDecision Decide(Uri uri)
        {
            if (uri == null) return WebDecision.Blocked;
            return IsAllowedHost(uri.Host) ? WebDecision.Allowed : WebDecision.NeedsConfirmation;
        }

        public bool IsAllowedHost(string host)
        {
            string h = NormalizeHost(host);
            foreach (var a in _allowed)
                if (h == a || h.EndsWith("." + a, StringComparison.Ordinal)) return true;
            return false;
        }

        public string BuildSearchUrl(string query) => SearchUrlPrefix + Uri.EscapeDataString((query ?? string.Empty).Trim());

        public static string BuildYouTubeSearchUrl(string query) =>
            "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString((query ?? string.Empty).Trim());

        /// <summary>Extracts the 11-character id from watch, youtu.be, shorts and embed URLs.</summary>
        public static bool TryGetYouTubeId(Uri uri, out string id)
        {
            id = null;
            if (uri == null) return false;
            string host = NormalizeHost(uri.Host);
            string path = uri.AbsolutePath.Trim('/');
            if (host == "youtu.be") id = FirstSegment(path);
            else if (host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal) || host == "youtube-nocookie.com")
            {
                if (path == "watch") id = QueryValue(uri.Query, "v");
                else if (path.StartsWith("shorts/", StringComparison.Ordinal) || path.StartsWith("embed/", StringComparison.Ordinal) || path.StartsWith("live/", StringComparison.Ordinal))
                    id = FirstSegment(path.Substring(path.IndexOf('/') + 1));
            }
            if (id == null || id.Length != 11) { id = null; return false; }
            foreach (char c in id)
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) { id = null; return false; }
            return true;
        }

        public static string NormalizeHost(string host)
        {
            string h = (host ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
            if (h.StartsWith("www.", StringComparison.Ordinal)) h = h.Substring(4);
            if (h.StartsWith("m.", StringComparison.Ordinal)) h = h.Substring(2);
            return h;
        }

        private static string FirstSegment(string path)
        {
            int i = path.IndexOf('/');
            return i < 0 ? path : path.Substring(0, i);
        }

        private static string QueryValue(string query, string key)
        {
            foreach (var part in (query ?? string.Empty).TrimStart('?').Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && part.Substring(0, eq) == key) return Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            return null;
        }
    }
}
