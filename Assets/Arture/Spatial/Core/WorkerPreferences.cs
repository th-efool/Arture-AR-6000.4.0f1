using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Arture.Spatial
{
    /// <summary>
    /// One technician's display and answer preferences. Changed by voice/text (Preferences_Set) today; a website
    /// channel can write the same fields later. Values are always clamped/normalized, so stored data stays valid.
    /// </summary>
    [Serializable]
    public sealed class WorkerPreferences
    {
        /// <summary>Global size of panels and symbols (0.7–1.6).</summary>
        public float panelScale = 1f;
        /// <summary>brief | normal | detailed — how long spoken and written answers are.</summary>
        public string responseStyle = "normal";
        /// <summary>minimal | balanced | rich — how many indicators the assistant shows at once.</summary>
        public string density = "balanced";
        /// <summary>auto | left | right — preferred side for media/web/side panels.</summary>
        public string panelSide = "auto";
        /// <summary>Show pictures/video on its own when it clearly helps (otherwise only when asked).</summary>
        public bool autoShowMedia = true;
        /// <summary>Default video playback speed (0.5–2).</summary>
        public float mediaSpeed = 1f;
        /// <summary>Spoken answer language hint (free text, e.g. "English", "Hindi"; empty = follow the user).</summary>
        public string language = "";

        public static readonly string[] Keys = { "panel_scale", "response_style", "density", "panel_side", "auto_show_media", "media_speed", "language" };

        public WorkerPreferences Clone() => (WorkerPreferences)MemberwiseClone();

        /// <summary>Sets one preference from a spoken/typed value. Relative sizes ("bigger", "smaller") are accepted.</summary>
        public bool TrySet(string key, string value, out string error)
        {
            error = null;
            string v = (value ?? string.Empty).Trim();
            string n = SpatialParse.Normalize(v);
            switch (SpatialParse.Normalize(key))
            {
                case "panelscale": case "size": case "scale": case "textsize":
                    if (n == "bigger" || n == "larger" || n == "increase") panelScale = Clamp(panelScale * 1.15f, 0.7f, 1.6f);
                    else if (n == "smaller" || n == "decrease") panelScale = Clamp(panelScale / 1.15f, 0.7f, 1.6f);
                    else if (n == "reset" || n == "default" || n == "normal") panelScale = 1f;
                    else if (TryFloat(v.TrimEnd('x', 'X', '%'), out float f)) panelScale = Clamp(v.EndsWith("%") ? f / 100f : f, 0.7f, 1.6f);
                    else { error = "panel_scale takes a number 0.7–1.6, or bigger / smaller / reset"; return false; }
                    return true;
                case "responsestyle": case "style": case "answers": case "verbosity":
                    if (n == "brief" || n == "short" || n == "concise") responseStyle = "brief";
                    else if (n == "normal" || n == "default" || n == "medium") responseStyle = "normal";
                    else if (n == "detailed" || n == "long" || n == "thorough" || n == "verbose") responseStyle = "detailed";
                    else { error = "response_style is brief, normal or detailed"; return false; }
                    return true;
                case "density": case "indicators": case "visuals":
                    if (n == "minimal" || n == "few" || n == "less" || n == "clean") density = "minimal";
                    else if (n == "balanced" || n == "normal" || n == "default") density = "balanced";
                    else if (n == "rich" || n == "more" || n == "many" || n == "full") density = "rich";
                    else { error = "density is minimal, balanced or rich"; return false; }
                    return true;
                case "panelside": case "side": case "handedness":
                    if (n == "left" || n == "lefthanded") panelSide = n == "lefthanded" ? "right" : "left";
                    else if (n == "right" || n == "righthanded") panelSide = n == "righthanded" ? "left" : "right";
                    else if (n == "auto" || n == "default") panelSide = "auto";
                    else { error = "panel_side is auto, left or right"; return false; }
                    return true;
                case "autoshowmedia": case "automedia":
                    if (n == "true" || n == "yes" || n == "on") autoShowMedia = true;
                    else if (n == "false" || n == "no" || n == "off") autoShowMedia = false;
                    else { error = "auto_show_media is true or false"; return false; }
                    return true;
                case "mediaspeed": case "playbackspeed": case "videospeed":
                    if (!TryFloat(v.TrimEnd('x', 'X'), out float s)) { error = "media_speed is a number 0.5–2"; return false; }
                    mediaSpeed = Clamp(s, 0.5f, 2f);
                    return true;
                case "language":
                    language = v.Length > 40 ? v.Substring(0, 40) : v;
                    return true;
                default:
                    error = "unknown preference '" + key + "'. Known: " + string.Join(", ", Keys);
                    return false;
            }
        }

        /// <summary>Re-clamps everything (after loading a file someone may have edited).</summary>
        public void Normalize()
        {
            panelScale = float.IsNaN(panelScale) ? 1f : Clamp(panelScale, 0.7f, 1.6f);
            mediaSpeed = float.IsNaN(mediaSpeed) ? 1f : Clamp(mediaSpeed, 0.5f, 2f);
            if (!TrySet("response_style", responseStyle, out _)) responseStyle = "normal";
            if (!TrySet("density", density, out _)) density = "balanced";
            if (panelSide != "left" && panelSide != "right") panelSide = "auto";
            language = language ?? "";
        }

        /// <summary>Prompt block the assistant follows.</summary>
        public string ToPrompt(string workerName)
        {
            var sb = new StringBuilder();
            sb.Append("\n\nTECHNICIAN PREFERENCES (").Append(string.IsNullOrWhiteSpace(workerName) ? "current user" : workerName).Append("):");
            sb.Append("\n- Answers: ").Append(responseStyle == "brief" ? "brief: one or two sentences, spoken and on cards"
                : responseStyle == "detailed" ? "detailed: explain reasons and steps fully" : "normal length");
            sb.Append("\n- Indicators: ").Append(density == "minimal" ? "minimal: at most one panel and one symbol per answer"
                : density == "rich" ? "rich: use several panels, tags, links and symbols when they help" : "balanced: only what the question needs");
            sb.Append("\n- Pictures/video: ").Append(autoShowMedia ? "offer or show them when they clearly help" : "only when asked");
            if (!string.IsNullOrWhiteSpace(language)) sb.Append("\n- Speak in ").Append(language).Append('.');
            sb.Append("\n- Change these only through Preferences_Set when the user asks (e.g. 'make everything bigger', 'keep answers short').");
            return sb.ToString();
        }

        public Dictionary<string, object> ToDictionary() => new Dictionary<string, object>
        {
            ["panel_scale"] = Math.Round(panelScale, 2),
            ["response_style"] = responseStyle,
            ["density"] = density,
            ["panel_side"] = panelSide,
            ["auto_show_media"] = autoShowMedia,
            ["media_speed"] = Math.Round(mediaSpeed, 2),
            ["language"] = language
        };

        private static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        private static bool TryFloat(string s, out float f) =>
            float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out f);
    }
}
