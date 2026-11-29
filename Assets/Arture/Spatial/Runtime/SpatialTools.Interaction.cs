using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using OpenAI;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// Composition, control, selection, sizing and preference tools:
    /// Spatial_Compose · Spatial_Control · Spatial_Select · Spatial_Resize · Preferences_Get · Preferences_Set.
    /// </summary>
    public static partial class SpatialTools
    {
        private static AgentToolRegistry.ToolHandler InteractionHandler(string name)
        {
            switch (name)
            {
                case "Spatial_Compose": return ComposeAsync;
                case "Spatial_Control": return a => Task.FromResult(Safe(() => Control(a)));
                case "Spatial_Select": return a => Task.FromResult(Safe(() => Select(a)));
                case "Spatial_Resize": return a => Task.FromResult(Safe(() => Resize(a)));
                case "Preferences_Get": return a => Task.FromResult(Safe(() => PreferencesGet(a)));
                case "Preferences_Set": return a => Task.FromResult(Safe(() => PreferencesSet(a)));
                default: return null;
            }
        }

        // ================================================================== compose

        /// <summary>
        /// One call that builds a whole answer scene: optional multi-highlight with a group card, then any mix of
        /// text panels, symbols, tags, links, images and a web page. Earlier notes/guidance/marks are cleared first
        /// unless keep_existing is true.
        /// </summary>
        public static async Task<JObject> ComposeAsync(JObject a)
        {
            var results = new JArray();
            try
            {
                var presenter = SpatialPresenter.GetOrCreate();
                if (a?.Value<bool?>("keep_existing") != true)
                {
                    presenter.DismissChannel(SpatialChannels.Notes);
                    presenter.DismissChannel(SpatialChannels.Message);
                    presenter.DismissChannel(SpatialChannels.Guidance);
                    presenter.DismissChannel(SpatialChannels.Marks);
                }

                if (a?["highlight"] is JArray highlight && highlight.Count > 0)
                {
                    var machine = UnityEngine.Object.FindAnyObjectByType<MachineInteraction>();
                    if (machine == null) results.Add(new JObject { ["type"] = "highlight", ["ok"] = false, ["error"] = "no machine placed" });
                    else
                    {
                        var h = machine.Machine_Highlight(new JObject
                        {
                            ["components"] = highlight,
                            ["title"] = a.Value<string>("title"),
                            ["answer"] = a.Value<string>("answer"),
                            ["labels"] = a["labels"],
                            ["tags"] = a["tags"]
                        });
                        h["type"] = "highlight";
                        results.Add(h);
                    }
                }

                if (a?["items"] is JArray items)
                {
                    int texts = 0;
                    foreach (var token in items)
                    {
                        if (!(token is JObject item)) continue;
                        string type = SpatialParse.Normalize(item.Value<string>("type"));
                        JObject r;
                        switch (type)
                        {
                            case "text": case "note": case "panel":
                                item["stack"] = true; // several notes may coexist in one composition
                                texts++;
                                r = ShowText(item);
                                break;
                            case "symbol": case "arrow": case "sign": case "hand": case "tag": case "link":
                                if (type != "symbol") item["symbol"] = type;
                                r = ShowSymbol(item);
                                break;
                            case "image": case "media": case "video":
                                r = await ShowImageAsync(item);
                                break;
                            case "web": case "page": case "browser":
                                r = OpenWeb(item);
                                break;
                            default:
                                r = Error($"unknown item type '{item.Value<string>("type")}' (text, symbol, tag, link, image, web)");
                                break;
                        }
                        r["type"] = type;
                        results.Add(r);
                    }
                }

                int ok = 0;
                foreach (JObject r in results) if (r.Value<bool?>("ok") == true) ok++;
                return new JObject { ["ok"] = ok > 0, ["shown"] = ok, ["results"] = results };
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return new JObject { ["ok"] = false, ["error"] = ex.Message, ["results"] = results };
            }
        }

        // ================================================================== control (media + web)

        public static JObject Control(JObject a)
        {
            var presenter = SpatialPresenter.Instance;
            if (presenter == null) return Error("nothing is on screen");
            string action = SpatialParse.Normalize(a?.Value<string>("action"));
            double? value = a?.Value<double?>("value");
            string text = a?.Value<string>("text")?.Trim();
            var target = ResolveTarget(presenter, a?["target"], action);
            if (target == null) return Error("no matching panel on screen (open media or a web page first, or select one)");

            if (target is MediaPanelIndicator media)
            {
                switch (action)
                {
                    case "play": case "resume": media.Play(); break;
                    case "pause": case "stop": media.Pause(); break;
                    case "toggle": if (media.PlaybackState().Contains("playing")) media.Pause(); else media.Play(); break;
                    case "forward": case "seekforward": case "skip": media.Seek(value ?? 10); break;
                    case "back": case "backward": case "rewind": case "seekback": media.Seek(-(value ?? 10)); break;
                    case "seek": case "seekto": case "goto": media.SeekTo(value ?? 0); break;
                    case "restart": media.SeekTo(0); media.Play(); break;
                    case "speed": media.SetSpeed((float)(value ?? 1)); break;
                    case "faster": media.SetSpeed(media.Speed + 0.25f); break;
                    case "slower": media.SetSpeed(media.Speed - 0.25f); break;
                    case "zoomin": media.SetZoom(media.Zoom * (float)(value ?? 1.5)); break;
                    case "zoomout": media.SetZoom(media.Zoom / (float)(value ?? 1.5)); break;
                    case "zoom": media.SetZoom((float)(value ?? 2)); break;
                    case "zoomreset": case "fit": media.SetZoom(1f); break;
                    case "panleft": media.Pan(new Vector2(120f, 0f)); break;
                    case "panright": media.Pan(new Vector2(-120f, 0f)); break;
                    case "panup": media.Pan(new Vector2(0f, -120f)); break;
                    case "pandown": media.Pan(new Vector2(0f, 120f)); break;
                    case "next": media.Show(media.Index + 1); break;
                    case "previous": case "prev": media.Show(media.Index - 1); break;
                    case "show": media.Show((int)(value ?? 1) - 1); break;
                    case "mute": media.SetMuted(true); break;
                    case "unmute": media.SetMuted(false); break;
                    case "close": presenter.Dismiss(media); return new JObject { ["ok"] = true, ["closed"] = true };
                    default: return Error("media actions: play, pause, forward/back (seconds), seek (seconds), restart, speed (0.5–2), faster, slower, zoom_in, zoom_out, zoom, zoom_reset, pan_left/right/up/down, next, previous, show (n), mute, unmute, close");
                }
                presenter.Touch(media.Id);
                return new JObject { ["ok"] = true, ["id"] = media.Id, ["state"] = media.PlaybackState() };
            }

            if (target is WebPanelIndicator web)
            {
                bool ok;
                string note = null;
                switch (action)
                {
                    case "open": case "navigate": case "go":
                        if (!TryAllowed(text ?? a?.Value<string>("url"), out var uri, out var err, out bool needsConfirm)) return Error(err);
                        if (needsConfirm) return OpenWeb(new JObject { ["url"] = uri.AbsoluteUri, ["reason"] = "Opening a new page." });
                        ok = web.Navigate(uri);
                        break;
                    case "search":
                        ok = web.Navigate(new Uri(SpatialWeb.Policy.BuildSearchUrl(text ?? "")), "Search: " + text);
                        break;
                    case "youtube": case "searchyoutube":
                        ok = web.Navigate(new Uri(WebPolicy.BuildYouTubeSearchUrl(text ?? "")), "YouTube: " + text);
                        break;
                    case "back": ok = web.GoBack(); if (!ok) note = "no earlier page"; break;
                    case "forward": ok = web.GoForward(); if (!ok) note = "no later page"; break;
                    case "reload": case "refresh": ok = web.Reload(); break;
                    case "scrolldown": ok = web.Scroll((float)(value ?? 1)); if (!ok) note = "scrolling works only for in-app pages; the page is in the device browser"; break;
                    case "scrollup": ok = web.Scroll(-(float)(value ?? 1)); if (!ok) note = "scrolling works only for in-app pages; the page is in the device browser"; break;
                    case "close": presenter.Dismiss(web); return new JObject { ["ok"] = true, ["closed"] = true };
                    default: return Error("web actions: open (text=url), search (text), youtube (text), back, forward, reload, scroll_down, scroll_up, close");
                }
                return new JObject { ["ok"] = ok, ["id"] = web.Id, ["page"] = web.Uri?.AbsoluteUri ?? "", ["note"] = note ?? (ok ? web.Describe() : "failed") };
            }

            return Error("that indicator has no controls; target a media or web panel");
        }

        private static bool TryAllowed(string raw, out Uri uri, out string error, out bool needsConfirm)
        {
            needsConfirm = false;
            if (!WebPolicy.TryNormalize(raw, out uri, out error)) return false;
            needsConfirm = SpatialWeb.Policy.Decide(uri) == WebDecision.NeedsConfirmation;
            return true;
        }

        /// <summary>Target = id, a kind word ("media", "web", "text", ...), "selected"/"focused", or the newest that fits the action.</summary>
        private static Indicator ResolveTarget(SpatialPresenter presenter, JToken target, string action)
        {
            if (target != null && target.Type == JTokenType.Integer) return presenter.Find(target.Value<int>());
            string t = SpatialParse.Normalize(target?.ToString());
            if (int.TryParse(t, out int id)) return presenter.Find(id);
            switch (t)
            {
                case "media": case "video": case "image": case "images": return presenter.FocusedOrNewest<MediaPanelIndicator>();
                case "web": case "browser": case "page": return presenter.FocusedOrNewest<WebPanelIndicator>();
                case "text": case "note": case "card": return presenter.FocusedOrNewest<TextPanelIndicator>();
            }
            if (presenter.Selected != null) return presenter.Selected;
            bool webAction = action == "open" || action == "navigate" || action == "search" || action == "youtube" || action == "reload" || action == "refresh" || action.StartsWith("scroll");
            if (webAction) return presenter.FocusedOrNewest<WebPanelIndicator>();
            return (Indicator)presenter.FocusedOrNewest<MediaPanelIndicator>() ?? presenter.FocusedOrNewest<WebPanelIndicator>();
        }

        // ================================================================== select / resize

        public static JObject Select(JObject a)
        {
            var presenter = SpatialPresenter.Instance;
            if (presenter == null) return Error("nothing is on screen");
            if (a?.Value<bool?>("clear") == true) { presenter.Select(null); return new JObject { ["ok"] = true, ["selected"] = null }; }
            var target = ResolveTarget(presenter, a?["target"], "");
            if (target == null) return Error("no matching indicator on screen");
            presenter.Select(target);
            return new JObject { ["ok"] = true, ["selected"] = target.Id, ["what"] = target.Describe() };
        }

        public static JObject Resize(JObject a)
        {
            var presenter = SpatialPresenter.Instance;
            string how = SpatialParse.Normalize(a?.Value<string>("size"));
            double? factor = a?.Value<double?>("scale");
            bool global = a?.Value<bool?>("global") == true || SpatialParse.Normalize(a?.Value<string>("target")) == "all";

            if (global)
            {
                string v = factor.HasValue ? factor.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : (string.IsNullOrEmpty(how) ? "bigger" : how);
                if (!WorkerPreferenceStore.Set("panel_scale", v, out string err)) return Error(err);
                return new JObject { ["ok"] = true, ["global_scale"] = Math.Round(WorkerPreferenceStore.Current.panelScale, 2), ["saved_for"] = WorkerPreferenceStore.CurrentName };
            }

            if (presenter == null) return Error("nothing is on screen");
            var target = ResolveTarget(presenter, a?["target"], "");
            if (target == null) return Error("no matching indicator; select one or say which (media, web, text, id)");
            if (target is PanelIndicator panel)
            {
                float s = panel.LocalScale;
                s = factor.HasValue ? (float)factor.Value : how == "smaller" ? s / 1.2f : how == "reset" ? 1f : s * 1.2f;
                panel.SetLocalScale(s);
                return new JObject { ["ok"] = true, ["id"] = panel.Id, ["scale"] = Math.Round(panel.LocalScale, 2) };
            }
            if (target is SymbolIndicator symbol)
            {
                float s = symbol.LocalScale;
                s = factor.HasValue ? (float)factor.Value : how == "smaller" ? s / 1.2f : how == "reset" ? 1f : s * 1.2f;
                symbol.SetLocalScale(s, presenter.GlobalScale);
                return new JObject { ["ok"] = true, ["id"] = symbol.Id, ["scale"] = Math.Round(symbol.LocalScale, 2) };
            }
            return Error("that indicator cannot be resized");
        }

        // ================================================================== preferences

        public static JObject PreferencesGet(JObject a)
        {
            var prefs = WorkerPreferenceStore.Current;
            var o = new JObject { ["ok"] = true, ["worker"] = WorkerPreferenceStore.CurrentName };
            foreach (var kv in prefs.ToDictionary()) o[kv.Key] = JToken.FromObject(kv.Value);
            return o;
        }

        public static JObject PreferencesSet(JObject a)
        {
            if (a == null) return Error("pass one or more preferences");
            var changed = new JArray();
            var errors = new JArray();
            foreach (var p in a.Properties())
            {
                if (WorkerPreferenceStore.Set(p.Name, p.Value?.ToString(), out string err)) changed.Add(p.Name);
                else errors.Add(err);
            }
            var result = PreferencesGet(null);
            result["ok"] = changed.Count > 0;
            result["changed"] = changed;
            if (errors.Count > 0) result["errors"] = errors;
            return result;
        }

        // ================================================================== schemas

        private static IEnumerable<JObject> InteractionSpecs()
        {
            JObject Str(string d) => new JObject { ["type"] = "string", ["description"] = d };
            JObject Num(string d) => new JObject { ["type"] = "number", ["description"] = d };
            JObject Bool(string d) => new JObject { ["type"] = "boolean", ["description"] = d };
            JObject Fn(string name, string description, JObject props, params string[] required) => new JObject
            {
                ["type"] = "function",
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = new JObject { ["type"] = "object", ["properties"] = props, ["required"] = new JArray(required) }
            };

            var item = new JObject
            {
                ["type"] = "object",
                ["description"] = "type = text | symbol | arrow | sign | hand | tag | link | image | web, plus that type's fields: " +
                                  "text {text, title?, type?, component?}; arrow/sign/hand {variant, component?, direction?, axis?, label?}; " +
                                  "tag {component, label?}; link {component (from), to, variant: line|arrow|flow|both, label?}; " +
                                  "image {url | query, caption?}; web {url | search | youtube_search, reason?}."
            };

            yield return Fn("Spatial_Compose",
                "Build the whole visual answer in ONE call: optionally highlight several components (with a group card), then add any mix of text panels, arrows/signs/hands, tags, links between parts, images or a web page. Clears the previous notes/symbols/marks unless keep_existing.",
                new JObject
                {
                    ["highlight"] = new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "string" }, ["description"] = "Exact component identifiers to highlight together." },
                    ["title"] = Str("Optional group card title (with highlight)."),
                    ["answer"] = Str("Optional group card text (with highlight)."),
                    ["labels"] = new JObject { ["type"] = "array", ["items"] = new JObject { ["type"] = "string" }, ["description"] = "Optional tag text per highlighted component." },
                    ["items"] = new JObject { ["type"] = "array", ["items"] = item },
                    ["keep_existing"] = Bool("Keep what is already on screen.")
                });

            yield return Fn("Spatial_Control",
                "Control a media or web panel by voice/text. Target defaults to the selected panel, else the newest media/web panel.",
                new JObject
                {
                    ["action"] = Str("media: play, pause, forward, back, seek, restart, speed, faster, slower, zoom_in, zoom_out, zoom, zoom_reset, pan_left/right/up/down, next, previous, show, mute, unmute, close. web: open, search, youtube, back, forward, reload, scroll_down, scroll_up, close."),
                    ["target"] = Str("Optional: panel id, 'media', 'web' or 'selected'."),
                    ["value"] = Num("Seconds for forward/back/seek, speed (0.5–2), zoom factor, picture number for show."),
                    ["text"] = Str("URL for open, words for search/youtube.")
                }, "action");

            yield return Fn("Spatial_Select",
                "Focus an indicator (it gets a highlighted border; later commands like 'bigger' or 'pause' act on it).",
                new JObject
                {
                    ["target"] = Str("Panel id, or media / web / text."),
                    ["clear"] = Bool("Deselect.")
                });

            yield return Fn("Spatial_Resize",
                "Make one indicator (or everything, saved as the worker's preference) bigger or smaller.",
                new JObject
                {
                    ["target"] = Str("Id, media / web / text, 'selected', or 'all' for the global size."),
                    ["size"] = new JObject { ["type"] = "string", ["enum"] = new JArray("bigger", "smaller", "reset") },
                    ["scale"] = Num("Exact factor instead (e.g. 1.3)."),
                    ["global"] = Bool("Resize everything and remember it for this worker.")
                });

            yield return Fn("Preferences_Get", "Read the current technician's saved preferences.", new JObject());

            yield return Fn("Preferences_Set",
                "Save the current technician's preferences when they ask (they persist on this device for this worker).",
                new JObject
                {
                    ["panel_scale"] = Str("0.7–1.6, or bigger / smaller / reset."),
                    ["response_style"] = new JObject { ["type"] = "string", ["enum"] = new JArray("brief", "normal", "detailed") },
                    ["density"] = new JObject { ["type"] = "string", ["enum"] = new JArray("minimal", "balanced", "rich"), ["description"] = "How many indicators to show at once." },
                    ["panel_side"] = new JObject { ["type"] = "string", ["enum"] = new JArray("auto", "left", "right") },
                    ["auto_show_media"] = Bool("Show pictures/video unprompted when they clearly help."),
                    ["media_speed"] = Num("Default video speed 0.5–2."),
                    ["language"] = Str("Language to answer in (empty = follow the user).")
                });
        }
    }
}
