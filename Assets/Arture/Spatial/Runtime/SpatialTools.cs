using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Arture.Procedures;
using Newtonsoft.Json.Linq;
using OpenAI;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace Arture.Spatial
{
    /// <summary>
    /// Spatial_* voice tools (text, symbols, images, web) and their prompt rules. Installed on every scene load,
    /// idempotent. Everything goes through <see cref="SpatialPresenter"/>; components resolve through the scene's
    /// <see cref="MachineInteraction"/> so the model can use the same identifiers as the Machine_* tools.
    /// </summary>
    public static partial class SpatialTools
    {
        private static readonly Dictionary<int, PendingWeb> Pending = new Dictionary<int, PendingWeb>();
        private static bool _promptRegistered;

        private sealed class PendingWeb
        {
            public Uri Uri;
            public string Title, Reason;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Register();

        /// <summary>Registers the tools and the prompt block. Safe to call repeatedly.</summary>
        public static void Register()
        {
            foreach (var spec in Specs().Concat(InteractionSpecs()))
            {
                string name = spec.Value<string>("name");
                if (AgentToolRegistry.IsRegistered(name)) continue;
                AgentToolRegistry.Register(name, HandlerFor(name), spec);
            }
            if (!_promptRegistered)
            {
                ConvoAIMicPermissionStarter.RegisterInstructionProvider(Instructions);
                ConvoAIMicPermissionStarter.RegisterInstructionProvider(WorkerPreferenceStore.Instructions);
                _promptRegistered = true;
            }
        }

        private static AgentToolRegistry.ToolHandler HandlerFor(string name)
        {
            var extra = InteractionHandler(name);
            if (extra != null) return extra;
            switch (name)
            {
                case "Spatial_ShowText": return a => Task.FromResult(Safe(() => ShowText(a)));
                case "Spatial_ShowSymbol": return a => Task.FromResult(Safe(() => ShowSymbol(a)));
                case "Spatial_ShowImage": return ShowImageAsync;
                case "Spatial_OpenWeb": return a => Task.FromResult(Safe(() => OpenWeb(a)));
                case "Spatial_Confirm": return a => Task.FromResult(Safe(() => Confirm(a)));
                case "Spatial_Dismiss": return a => Task.FromResult(Safe(() => Dismiss(a)));
                default: return a => Task.FromResult(Safe(() => List(a)));
            }
        }

        private static JObject Safe(Func<JObject> f)
        {
            try { return f(); }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return Error(ex.Message);
            }
        }

        private static JObject Error(string message) => new JObject { ["ok"] = false, ["error"] = message };

        // ================================================================== tools

        public static JObject ShowText(JObject a)
        {
            string text = a?.Value<string>("text")?.Trim();
            if (string.IsNullOrWhiteSpace(text)) return Error("text is required");
            var anchor = ResolveAnchor(a.Value<string>("component"), out string canonical, out string anchorError);
            if (anchorError != null) return Error(anchorError);

            var spec = new TextSpec
            {
                // "stack" keeps earlier notes (several panels at once); otherwise a new note replaces the last one.
                Channel = a.Value<bool?>("stack") == true ? SpatialChannels.Notes : SpatialChannels.Message,
                Title = a.Value<string>("title")?.Trim(),
                Body = text,
                Tone = SpatialParse.ToneOr(a.Value<string>("type"), Tone.Info),
                Anchor = anchor,
                Intent = ParsePlacement(a.Value<string>("placement")),
                Lifetime = a.Value<bool?>("keep") == true ? LifetimeMode.UntilDismissed : (LifetimeMode?)null,
                Seconds = Seconds(a)
            };
            var panel = SpatialPresenter.GetOrCreate().ShowText(spec);
            if (panel == null) return Error("the text panel could not be created");
            return new JObject
            {
                ["ok"] = true,
                ["id"] = panel.Id,
                ["component"] = canonical ?? "",
                ["placement"] = anchor != null ? "beside the component with a pointer line" : "in front of the user",
                ["staysUntil"] = spec.Lifetime == LifetimeMode.UntilDismissed ? "dismissed" : "user speaks or timeout"
            };
        }

        public static JObject ShowSymbol(JObject a)
        {
            string symbol = SpatialParse.Normalize(a?.Value<string>("symbol"));
            string variant = a?.Value<string>("variant");
            var spec = new SymbolSpec
            {
                Channel = SpatialChannels.Guidance,
                Direction = a?.Value<string>("direction"),
                Axis = a?.Value<string>("axis"),
                Label = a?.Value<string>("label")?.Trim(),
                Seconds = Seconds(a)
            };
            switch (symbol)
            {
                case "arrow":
                    spec.Kind = IndicatorKind.Arrow;
                    if (!SpatialParse.TryArrow(string.IsNullOrWhiteSpace(variant) ? "point" : variant, out spec.Arrow))
                        return Error("Unknown arrow variant. Use point, push, pull, lift, lower, slide_left, slide_right, rotate_clockwise, rotate_counterclockwise, tighten or loosen.");
                    break;
                case "sign":
                    spec.Kind = IndicatorKind.Sign;
                    if (!SpatialParse.TrySign(variant, out spec.Sign))
                        return Error("Unknown sign variant. Use stop, alert, warning, notice, info, ok, no_touch, hot or electrical.");
                    break;
                case "hand":
                    spec.Kind = IndicatorKind.Hand;
                    if (!SpatialParse.TryHand(string.IsNullOrWhiteSpace(variant) ? "press" : variant, out spec.Hand))
                        return Error("Unknown hand variant. Use press, grab, twist, pull or point.");
                    break;
                case "tag":
                    spec.Kind = IndicatorKind.Tag;
                    spec.Channel = SpatialChannels.Marks;
                    spec.Tone = SpatialParse.ToneOr(a?.Value<string>("type"), Tone.Info);
                    break;
                case "link":
                    spec.Kind = IndicatorKind.Link;
                    spec.Channel = SpatialChannels.Marks;
                    spec.LinkStyle = SpatialParse.LinkStyleOr(variant, LinkStyle.Arrow);
                    spec.Tone = SpatialParse.ToneOr(a?.Value<string>("type"), Tone.Direction);
                    var to = ResolveAnchor(a?.Value<string>("to"), out _, out string toError);
                    if (toError != null) return Error(toError);
                    if (to == null) return Error("a link needs 'to' (the second component)");
                    spec.To = to;
                    break;
                default:
                    return Error("symbol must be arrow, sign, hand, tag or link");
            }

            var anchor = ResolveAnchor(a.Value<string>("component"), out string canonical, out string anchorError);
            if (anchorError != null) return Error(anchorError);
            if ((spec.Kind == IndicatorKind.Tag || spec.Kind == IndicatorKind.Link) && anchor == null)
                return Error("tags and links need a component");
            spec.Anchor = anchor;

            var shown = SpatialPresenter.GetOrCreate().ShowGuidance(spec);
            if (shown == null) return Error("the symbol could not be created");
            return new JObject
            {
                ["ok"] = true,
                ["id"] = shown.Id,
                ["symbol"] = spec.Kind.ToString().ToLowerInvariant(),
                ["variant"] = spec.Kind == IndicatorKind.Arrow ? spec.Arrow.ToString() : spec.Kind == IndicatorKind.Sign ? spec.Sign.ToString()
                    : spec.Kind == IndicatorKind.Hand ? spec.Hand.ToString() : spec.Kind == IndicatorKind.Link ? spec.LinkStyle.ToString() : "tag",
                ["component"] = canonical ?? "",
                ["audioCue"] = SpatialParse.NeedsAudioCue(shown.Tone)
            };
        }

        public static async Task<JObject> ShowImageAsync(JObject a)
        {
            try
            {
                var items = new List<MediaItem>();
                foreach (string raw in Urls(a))
                {
                    if (!WebPolicy.TryNormalize(raw, out var uri, out string err)) return Error($"bad image url '{raw}': {err}");
                    items.Add(new MediaItem { Url = uri.AbsoluteUri, Credit = WebPolicy.NormalizeHost(uri.Host) });
                }

                string query = a?.Value<string>("query")?.Trim();
                if (items.Count == 0 && !string.IsNullOrWhiteSpace(query))
                {
                    if (!SpatialSettings.Load().enableImageSearch) return Error("image search is turned off on this device; pass a url instead");
                    items = await SearchCommonsAsync(query, 6);
                    if (items.Count == 0) return new JObject { ["ok"] = false, ["error"] = $"no images found for '{query}'", ["status"] = "no_results" };
                }
                if (items.Count == 0) return Error("pass url, urls or query");

                var spec = new MediaSpec
                {
                    Channel = SpatialChannels.Media,
                    Caption = a?.Value<string>("caption")?.Trim() ?? query,
                    Items = items,
                    Anchor = ResolveAnchor(a?.Value<string>("component"), out _, out _)
                };
                var panel = SpatialPresenter.GetOrCreate().ShowMedia(spec);
                if (panel == null) return Error("the media panel could not be created");
                return new JObject
                {
                    ["ok"] = true,
                    ["id"] = panel.Id,
                    ["count"] = items.Count,
                    ["titles"] = new JArray(items.Select(i => i.Title ?? i.Url).Take(6)),
                    ["source"] = string.IsNullOrWhiteSpace(query) || Urls(a).Any() ? "url" : "Wikimedia Commons"
                };
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return Error(ex.Message);
            }
        }

        public static JObject OpenWeb(JObject a)
        {
            if (!SpatialSettings.Load().enableWeb) return Error("web browsing is turned off on this device");
            var policy = SpatialWeb.Policy;
            AllowBackendHost(policy);

            string url = a?.Value<string>("url")?.Trim();
            string search = a?.Value<string>("search")?.Trim();
            string yt = a?.Value<string>("youtube_search")?.Trim();
            string raw = !string.IsNullOrWhiteSpace(url) ? url
                : !string.IsNullOrWhiteSpace(yt) ? WebPolicy.BuildYouTubeSearchUrl(yt)
                : !string.IsNullOrWhiteSpace(search) ? policy.BuildSearchUrl(search)
                : null;
            if (raw == null) return Error("pass url, search or youtube_search");
            if (!WebPolicy.TryNormalize(raw, out var uri, out string err))
                return new JObject { ["ok"] = false, ["status"] = "blocked", ["error"] = err };

            string title = a.Value<string>("title")?.Trim();
            string reason = a.Value<string>("reason")?.Trim();
            var decision = policy.Decide(uri);
            if (decision == WebDecision.Blocked) return new JObject { ["ok"] = false, ["status"] = "blocked", ["error"] = "address not allowed" };
            if (decision == WebDecision.Allowed) return OpenNow(uri, title, reason);

            // Not on the allow-list: the technician decides (tap or voice → Spatial_Confirm).
            var presenter = SpatialPresenter.GetOrCreate();
            int pendingId = 0;
            var card = presenter.ShowText(new TextSpec
            {
                Channel = SpatialChannels.Confirm,
                Tone = Tone.Notice,
                ChipText = "Open page?",
                Title = "Open " + WebPolicy.NormalizeHost(uri.Host) + "?",
                Body = string.IsNullOrWhiteSpace(reason) ? "The assistant wants to open this page in the browser." : reason,
                Footer = uri.AbsoluteUri.Length > 120 ? uri.AbsoluteUri.Substring(0, 117) + "…" : uri.AbsoluteUri,
                Buttons = new List<PanelButton>
                {
                    new PanelButton { Label = "Not now", Style = ButtonStyle.Secondary, OnClick = () => Resolve(pendingId, false) },
                    new PanelButton { Label = "Open", Icon = IconKind.Globe, Style = ButtonStyle.Primary, OnClick = () => Resolve(pendingId, true) }
                }
            });
            if (card == null) return Error("could not show the confirmation card");
            pendingId = card.Id;
            Pending[pendingId] = new PendingWeb { Uri = uri, Title = title, Reason = reason };
            card.Removed += c => Pending.Remove(c.Id);
            return new JObject
            {
                ["ok"] = true,
                ["status"] = "awaiting_confirmation",
                ["confirmation_id"] = pendingId,
                ["host"] = WebPolicy.NormalizeHost(uri.Host),
                ["note"] = "Ask the user whether to open it, then call Spatial_Confirm with their answer. They can also tap the card."
            };
        }

        public static JObject Confirm(JObject a)
        {
            int id = a?.Value<int?>("confirmation_id") ?? 0;
            bool accept = a?.Value<bool?>("accept") ?? false;
            if (!Pending.ContainsKey(id)) return Error("no pending confirmation with that id (it may have expired or been answered on the card)");
            return Resolve(id, accept);
        }

        private static JObject Resolve(int id, bool accept)
        {
            if (!Pending.TryGetValue(id, out var p)) return Error("already answered");
            Pending.Remove(id);
            var presenter = SpatialPresenter.Instance;
            if (presenter != null) presenter.Dismiss(id);
            if (!accept) return new JObject { ["ok"] = true, ["status"] = "declined" };
            return OpenNow(p.Uri, p.Title, p.Reason);
        }

        private static JObject OpenNow(Uri uri, string title, string reason)
        {
            var provider = SpatialWeb.Provider;
            var panel = SpatialPresenter.GetOrCreate().ShowWeb(new WebSpec
            {
                Channel = SpatialChannels.Web,
                Uri = uri,
                Title = title,
                Reason = reason,
                // A receipt for the external browser only needs to stay briefly; an embedded page stays until closed.
                Lifetime = provider.CanEmbed ? (LifetimeMode?)null : LifetimeMode.Transient,
                Seconds = provider.CanEmbed ? (double?)null : 12
            });
            if (panel == null) return Error("the web panel could not be created");
            if (!panel.Opened) return new JObject { ["ok"] = false, ["status"] = "failed", ["error"] = panel.LastError ?? "could not open" };
            return new JObject
            {
                ["ok"] = true,
                ["status"] = "opened",
                ["id"] = panel.Id,
                ["url"] = uri.AbsoluteUri,
                ["where"] = provider.CanEmbed ? "panel in the app" : provider.Name
            };
        }

        public static JObject Dismiss(JObject a)
        {
            var presenter = SpatialPresenter.Instance;
            if (presenter == null) return new JObject { ["ok"] = true, ["dismissed"] = 0 };
            int count;
            if (a?.Value<bool?>("all") == true) count = presenter.DismissAll(false);
            else if (a?["id"] != null) count = presenter.Dismiss(a.Value<int>("id")) ? 1 : 0;
            else if (!string.IsNullOrWhiteSpace(a?.Value<string>("channel"))) count = presenter.DismissChannel(ChannelOf(a.Value<string>("channel")));
            else return Error("pass id, channel or all=true");

            // "Clear everything" also clears the machine card/highlight (a pinned procedure step comes back by itself).
            if (a?.Value<bool?>("all") == true)
            {
                var machine = UnityEngine.Object.FindAnyObjectByType<MachineInteraction>();
                if (machine != null) machine.ClearAnswer();
            }
            return new JObject { ["ok"] = true, ["dismissed"] = count };
        }

        public static JObject List(JObject a)
        {
            var presenter = SpatialPresenter.Instance;
            var items = new JArray();
            if (presenter != null)
            {
                double now = SpatialPresenter.Now;
                foreach (var i in presenter.Active.Where(x => x != null).OrderBy(x => x.Id))
                {
                    var o = new JObject
                    {
                        ["id"] = i.Id,
                        ["kind"] = i.Kind.ToString().ToLowerInvariant(),
                        ["channel"] = i.Channel,
                        ["what"] = i.Describe(),
                        ["anchor"] = i.Anchor?.Label ?? "",
                        ["secondsOnScreen"] = Math.Round(now - i.ShownAt, 1),
                        ["placedByUser"] = i.UserPlaced,
                        ["selected"] = presenter.Selected == i
                    };
                    if (i is TextPanelIndicator text)
                        o["content"] = string.Join("\n", new[] { text.Title, text.Body, text.Footer }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    if (i is PanelIndicator panel) o["size"] = Math.Round(panel.LocalScale, 2);
                    items.Add(o);
                }
            }
            return new JObject
            {
                ["ok"] = true,
                ["medium"] = presenter != null ? presenter.Medium.ToString() : SpatialMediumResolver.Resolve().ToString(),
                ["global_size"] = Math.Round(WorkerPreferenceStore.Current.panelScale, 2),
                ["items"] = items
            };
        }

        // ================================================================== helpers

        internal static SpatialAnchor ResolveAnchor(string component, out string canonical, out string error)
        {
            canonical = null;
            error = null;
            if (string.IsNullOrWhiteSpace(component)) return null;
            var machine = UnityEngine.Object.FindAnyObjectByType<MachineInteraction>();
            if (machine == null) { error = "No machine is placed yet; omit component or ask the user to place the machine."; return null; }
            string n = SpatialParse.Normalize(component);
            if (n == "machine" || n == "wholemachine" || n == "all")
            {
                canonical = "machine";
                return machine.CreateMachineAnchor();
            }
            var anchor = machine.CreateComponentAnchor(component, out canonical);
            if (anchor == null) error = $"Unknown component '{component}'. Call Machine_GetComponents and use an exact identifier.";
            return anchor;
        }

        private static PlacementIntent ParsePlacement(string value)
        {
            switch (SpatialParse.Normalize(value))
            {
                case "neartarget": case "near": case "beside": case "component": return PlacementIntent.NearTarget;
                case "reading": case "front": case "infront": case "view": return PlacementIntent.Reading;
                case "side": case "peripheral": return PlacementIntent.Peripheral;
                default: return PlacementIntent.Auto;
            }
        }

        private static string ChannelOf(string value)
        {
            switch (SpatialParse.Normalize(value))
            {
                case "text": case "message": case "messages": return SpatialChannels.Message;
                case "symbols": case "symbol": case "arrows": case "signs": case "hands": case "guidance": return SpatialChannels.Guidance;
                case "images": case "image": case "media": return SpatialChannels.Media;
                case "web": case "browser": case "pages": return SpatialChannels.Web;
                default: return value.Trim();
            }
        }

        private static double? Seconds(JObject a)
        {
            double? s = a?.Value<double?>("seconds");
            return s.HasValue ? Math.Max(3, Math.Min(600, s.Value)) : (double?)null;
        }

        private static IEnumerable<string> Urls(JObject a)
        {
            string url = a?.Value<string>("url");
            if (!string.IsNullOrWhiteSpace(url)) yield return url.Trim();
            if (a?["urls"] is JArray arr)
                foreach (var t in arr.Take(8))
                {
                    string s = t?.ToString();
                    if (!string.IsNullOrWhiteSpace(s)) yield return s.Trim();
                }
        }

        private static void AllowBackendHost(WebPolicy policy)
        {
            var manager = UnityEngine.Object.FindAnyObjectByType<RealtimeConversationManager>();
            string baseUrl = manager != null && manager.Config != null ? manager.Config.websiteApiBaseUrl : null;
            if (!string.IsNullOrWhiteSpace(baseUrl) && Uri.TryCreate(baseUrl, UriKind.Absolute, out var u)) policy.Allow(u.Host);
        }

        /// <summary>Keyless image search on Wikimedia Commons (free-licence images, attribution included).</summary>
        private static async Task<List<MediaItem>> SearchCommonsAsync(string query, int limit)
        {
            string url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&origin=*" +
                         "&generator=search&gsrnamespace=6&gsrlimit=" + limit +
                         "&gsrsearch=" + Uri.EscapeDataString(query + " filetype:bitmap") +
                         "&prop=imageinfo&iiprop=url|extmetadata&iiurlwidth=1280";
            var items = new List<MediaItem>();
            using (var req = UnityWebRequest.Get(url))
            {
                req.SetRequestHeader("Api-User-Agent", "Arture-Spatial/1.0");
                req.timeout = 15;
                var tcs = new TaskCompletionSource<bool>();
                req.SendWebRequest().completed += _ => tcs.TrySetResult(true);
                await tcs.Task;
                if (req.result != UnityWebRequest.Result.Success) throw new Exception("image search failed: " + req.error);

                var root = JObject.Parse(req.downloadHandler.text);
                if (!(root["query"]?["pages"] is JObject pages)) return items;
                foreach (var page in pages.Properties().Select(p => p.Value as JObject).Where(p => p != null).OrderBy(p => p.Value<int?>("index") ?? 999))
                {
                    var info = (page["imageinfo"] as JArray)?.FirstOrDefault() as JObject;
                    string img = info?.Value<string>("thumburl") ?? info?.Value<string>("url");
                    if (string.IsNullOrWhiteSpace(img)) continue;
                    string title = (page.Value<string>("title") ?? "").Replace("File:", "");
                    int dot = title.LastIndexOf('.');
                    if (dot > 0) title = title.Substring(0, dot);
                    string artist = StripHtml(info["extmetadata"]?["Artist"]?.Value<string>("value"));
                    string license = StripHtml(info["extmetadata"]?["LicenseShortName"]?.Value<string>("value"));
                    var credit = new List<string>();
                    if (!string.IsNullOrWhiteSpace(artist)) credit.Add(artist.Length > 60 ? artist.Substring(0, 57) + "…" : artist);
                    if (!string.IsNullOrWhiteSpace(license)) credit.Add(license);
                    credit.Add("Wikimedia Commons");
                    items.Add(new MediaItem { Url = img, Title = title, Credit = string.Join(" · ", credit) });
                }
            }
            return items;
        }

        private static string StripHtml(string html) =>
            string.IsNullOrWhiteSpace(html) ? null : Regex.Replace(html, "<.*?>", string.Empty).Trim();

        // ================================================================== prompt + schemas

        private static string Instructions()
        {
            return
                "\n\nSPATIAL INDICATORS — choose what the moment needs, nothing more:" +
                "\nS1. Pick the visual by the question:" +
                "\n  - 'what is / what does X do' (one part) → Machine_ShowAnswer." +
                "\n  - several parts, comparisons, 'which parts…', parts working together → Machine_Highlight (components[], tags) or Spatial_Compose with highlight[]." +
                "\n  - how parts connect, where flow/power/force goes, 'from X to Y' → link (Spatial_ShowSymbol symbol=link, variant arrow|flow|both|line, component=from, to=to)." +
                "\n  - how/where to act → arrow (point, push, pull, lift, lower, slide_left/right, rotate_clockwise/counterclockwise, tighten, loosen) or hand (press, grab, twist, pull, point) on the exact part, plus at most one short text." +
                "\n  - hazards → sign (stop, alert, warning, hot, electrical, no_touch; these play a sound, use only for real hazards); notice/info/ok for status." +
                "\n  - naming spots without explaining → tag (component, label)." +
                "\n  - 'show me', unfamiliar shape, what good/bad looks like → Spatial_ShowImage (url, or query for Wikimedia Commons)." +
                "\n  - 'open/search/watch' → Spatial_OpenWeb (youtube_search for videos)." +
                "\n  - an answer needing several of these → ONE Spatial_Compose call with highlight[] and items[]." +
                "\nS2. Text panels: under 60 words each, one idea per panel; use several panels (Compose) only for genuinely separate points. Respect the technician's density and answer-length preferences." +
                "\nS3. Voice control of what is on screen: Spatial_Control (media: play, pause, forward/back seconds, speed, zoom, next…; web: open, search, back, forward, reload). " +
                "'This/that' means the selected panel (Spatial_Select focuses one). Spatial_Resize for bigger/smaller (global=true for everything, saved for this worker)." +
                "\nS4. Questions about what is on screen ('what does that card say', 'which video is this') → Spatial_List (it returns every indicator's content and state). " +
                "Questions about the real world in view → capture_pov_snapshot." +
                "\nS5. Spatial_OpenWeb: if status is awaiting_confirmation, ask whether to open that site and call Spatial_Confirm with the answer. Never claim a page opened unless status is opened." +
                "\nS6. 'Clear', 'hide', 'close that' → Spatial_Dismiss (id, channel or all). 'Remember I like…' / 'always…' → Preferences_Set.";
        }

        private static IEnumerable<JObject> Specs()
        {
            JObject Str(string d) => new JObject { ["type"] = "string", ["description"] = d };
            JObject Enum(string d, params string[] v) => new JObject { ["type"] = "string", ["enum"] = new JArray(v), ["description"] = d };
            JObject Fn(string name, string description, JObject props, params string[] required) => new JObject
            {
                ["type"] = "function",
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = new JObject
                {
                    ["type"] = "object",
                    ["properties"] = props,
                    ["required"] = new JArray(required)
                }
            };

            yield return Fn("Spatial_ShowSymbol",
                "Show a 3D arrow, hazard sign, coach hand, name tag, or a link line between two components. Use it to show where or how to act, or how parts relate. Returns ok and id.",
                new JObject
                {
                    ["symbol"] = Enum("Kind of symbol.", "arrow", "sign", "hand", "tag", "link"),
                    ["variant"] = Str("arrow: point|push|pull|lift|lower|slide_left|slide_right|rotate_clockwise|rotate_counterclockwise|tighten|loosen. sign: stop|alert|warning|notice|info|ok|no_touch|hot|electrical. hand: press|grab|twist|pull|point. link: arrow|flow|both|line. tag: (none)."),
                    ["component"] = Str("Exact identifier from Machine_GetComponents, or 'machine' (for a link: the FROM part). Omit (arrows/signs/hands only) to show it in front of the user."),
                    ["to"] = Str("Links only: the TO component."),
                    ["type"] = Enum("Optional colour tone for tags/links.", "info", "notice", "success", "warning", "alert", "direction"),
                    ["direction"] = Enum("Optional viewer-relative direction for straight arrows.", "left", "right", "up", "down", "toward_me", "away"),
                    ["axis"] = Enum("Optional rotation axis for rotate/tighten/loosen arrows. Default: facing the user.", "view", "machine_x", "machine_y", "machine_z"),
                    ["label"] = Str("Optional 1–4 word label under the symbol."),
                    ["seconds"] = new JObject { ["type"] = "number", ["description"] = "Optional time on screen (default 25)." }
                }, "symbol", "variant");

            yield return Fn("Spatial_ShowText",
                "Show a short text panel (not a component answer; use Machine_ShowAnswer for those). Placed beside a component with a pointer line, or in front of the user.",
                new JObject
                {
                    ["text"] = Str("The text, plain, under 60 words."),
                    ["title"] = Str("Optional short title."),
                    ["type"] = Enum("Tone of the panel.", "info", "notice", "success", "warning", "alert", "direction"),
                    ["component"] = Str("Optional exact component identifier to place it beside."),
                    ["placement"] = Enum("Optional placement.", "auto", "near_target", "reading", "side"),
                    ["keep"] = new JObject { ["type"] = "boolean", ["description"] = "true = stays until dismissed (e.g. a checklist). Default: clears when the user speaks again." },
                    ["stack"] = new JObject { ["type"] = "boolean", ["description"] = "true = keep earlier notes on screen (several panels); default replaces the last note." }
                }, "text");

            yield return Fn("Spatial_ShowImage",
                "Show pictures in a panel: direct image url(s), or a search query (Wikimedia Commons, free-licence images with attribution).",
                new JObject
                {
                    ["url"] = Str("Direct image or .mp4 url."),
                    ["urls"] = new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "string" }, ["description"] = "Several direct image urls (max 8)." },
                    ["query"] = Str("Search words when no url is known, e.g. 'centrifugal pump impeller'."),
                    ["caption"] = Str("Optional caption.")
                });

            yield return Fn("Spatial_OpenWeb",
                "Open a web page, a web search or a YouTube search in the device browser. Allow-listed sites open directly; others return awaiting_confirmation.",
                new JObject
                {
                    ["url"] = Str("Page address."),
                    ["search"] = Str("Web search words (instead of url)."),
                    ["youtube_search"] = Str("YouTube search words (instead of url)."),
                    ["title"] = Str("Short title for the panel."),
                    ["reason"] = Str("One sentence: why this page helps.")
                });

            yield return Fn("Spatial_Confirm",
                "Answer a pending Spatial_OpenWeb confirmation with the user's spoken yes or no.",
                new JObject
                {
                    ["confirmation_id"] = new JObject { ["type"] = "integer" },
                    ["accept"] = new JObject { ["type"] = "boolean" }
                }, "confirmation_id", "accept");

            yield return Fn("Spatial_Dismiss",
                "Remove indicators: one id, a channel (text, symbols, images, web) or all.",
                new JObject
                {
                    ["id"] = new JObject { ["type"] = "integer" },
                    ["channel"] = Enum("Channel to clear.", "text", "symbols", "images", "web"),
                    ["all"] = new JObject { ["type"] = "boolean" }
                });

            yield return Fn("Spatial_List", "List what is on screen now: every indicator's id, kind, content (card text, image captions, page address, video position) and which one is selected.", new JObject());
        }
    }
}
