using System;
using System.Collections.Generic;

namespace Arture.Spatial
{
    /// <summary>What an indicator is. Panels carry 2D content; symbols are 3D meshes on or near a target.</summary>
    public enum IndicatorKind { Text, Media, Web, Confirm, Arrow, Sign, Hand, Tag, Link }

    /// <summary>How a link between two targets is drawn.</summary>
    public enum LinkStyle { Line, Arrow, Flow, Both }

    /// <summary>How long an indicator lives when nobody dismisses it.</summary>
    public enum LifetimeMode
    {
        /// <summary>Removed after <see cref="ChannelPolicy.DefaultSeconds"/> (or the request's own seconds).</summary>
        Transient,
        /// <summary>Removed when the user starts speaking (after a short grace) or after the timeout, whichever is first.</summary>
        UntilSpeech,
        /// <summary>Stays until its owner dismisses it (procedure step, machine card owned by MachineInteraction).</summary>
        Pinned,
        /// <summary>Stays until the user or the AI closes it (media, web).</summary>
        UntilDismissed
    }

    /// <summary>Where the layout solver should try to put an indicator.</summary>
    public enum PlacementIntent
    {
        /// <summary>Solver decides from the kind and anchor.</summary>
        Auto,
        /// <summary>Exactly on the target (3D symbols).</summary>
        OnTarget,
        /// <summary>Beside the target, joined to it by a leader line.</summary>
        NearTarget,
        /// <summary>Comfortable reading position in front of the user (headset) / top band (phone).</summary>
        Reading,
        /// <summary>Off to the side (media, web).</summary>
        Peripheral
    }

    /// <summary>Semantic tone. Colour lives on the chip and a thin edge only; the body stays neutral.</summary>
    public enum Tone { Info, Notice, Success, Warning, Alert, Stop, Direction }

    public enum ArrowVariant { Point, Push, Pull, Lift, Lower, SlideLeft, SlideRight, RotateClockwise, RotateCounterClockwise, Tighten, Loosen }

    public enum SignVariant { Stop, Alert, Warning, Notice, Info, Ok, NoTouch, Hot, Electrical }

    public enum HandVariant { Press, Grab, Twist, Pull, Point }

    /// <summary>Well-known channel names. Any other string is allowed and gets <see cref="ChannelPolicies.Default"/>.</summary>
    public static class SpatialChannels
    {
        public const string Answer = "answer";       // Machine_ShowAnswer card (owned by MachineInteraction)
        public const string Message = "message";     // Machine_ShowMessage card + Spatial_ShowText
        public const string Guidance = "guidance";   // arrows, signs, hands
        public const string Marks = "marks";         // tags on parts, links between parts
        public const string AnswerTags = "answer.tags"; // tags owned by Machine_Highlight (pinned, cleared with the answer)
        public const string Notes = "notes";         // several text panels at once (Spatial_Compose)
        public const string Procedure = "procedure"; // pinned step card
        public const string Tour = "tour";
        public const string Media = "media";
        public const string Web = "web";
        public const string Confirm = "confirm";
    }

    /// <summary>Lenient parsers for model-supplied strings ("point_arrow", "Rotate CW", "counter-clockwise" ...).</summary>
    public static class SpatialParse
    {
        public static string Normalize(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var chars = new char[value.Length];
            int n = 0;
            foreach (char c in value)
                if (char.IsLetterOrDigit(c)) chars[n++] = char.ToLowerInvariant(c);
            return new string(chars, 0, n);
        }

        private static readonly Dictionary<string, Tone> ToneAliases = new Dictionary<string, Tone>
        {
            ["info"] = Tone.Info, ["information"] = Tone.Info, ["tip"] = Tone.Info,
            ["notice"] = Tone.Notice, ["note"] = Tone.Notice,
            ["success"] = Tone.Success, ["ok"] = Tone.Success, ["done"] = Tone.Success, ["check"] = Tone.Success,
            ["warning"] = Tone.Warning, ["warn"] = Tone.Warning, ["caution"] = Tone.Warning,
            ["alert"] = Tone.Alert, ["danger"] = Tone.Alert, ["error"] = Tone.Alert,
            ["stop"] = Tone.Stop,
            ["direction"] = Tone.Direction, ["pointarrow"] = Tone.Direction, ["turnarrow"] = Tone.Direction, ["arrow"] = Tone.Direction
        };

        public static bool TryTone(string value, out Tone tone) => ToneAliases.TryGetValue(Normalize(value), out tone);

        public static Tone ToneOr(string value, Tone fallback) => TryTone(value, out var t) ? t : fallback;

        private static readonly Dictionary<string, ArrowVariant> ArrowAliases = new Dictionary<string, ArrowVariant>
        {
            ["point"] = ArrowVariant.Point, ["pointarrow"] = ArrowVariant.Point, ["direction"] = ArrowVariant.Point, ["here"] = ArrowVariant.Point,
            ["push"] = ArrowVariant.Push, ["press"] = ArrowVariant.Push, ["into"] = ArrowVariant.Push, ["in"] = ArrowVariant.Push,
            ["pull"] = ArrowVariant.Pull, ["out"] = ArrowVariant.Pull, ["remove"] = ArrowVariant.Pull,
            ["lift"] = ArrowVariant.Lift, ["up"] = ArrowVariant.Lift, ["raise"] = ArrowVariant.Lift,
            ["lower"] = ArrowVariant.Lower, ["down"] = ArrowVariant.Lower,
            ["slideleft"] = ArrowVariant.SlideLeft, ["left"] = ArrowVariant.SlideLeft,
            ["slideright"] = ArrowVariant.SlideRight, ["right"] = ArrowVariant.SlideRight,
            ["rotateclockwise"] = ArrowVariant.RotateClockwise, ["clockwise"] = ArrowVariant.RotateClockwise, ["rotatecw"] = ArrowVariant.RotateClockwise, ["cw"] = ArrowVariant.RotateClockwise, ["turnarrow"] = ArrowVariant.RotateClockwise, ["rotate"] = ArrowVariant.RotateClockwise, ["turn"] = ArrowVariant.RotateClockwise,
            ["rotatecounterclockwise"] = ArrowVariant.RotateCounterClockwise, ["counterclockwise"] = ArrowVariant.RotateCounterClockwise, ["anticlockwise"] = ArrowVariant.RotateCounterClockwise, ["rotateccw"] = ArrowVariant.RotateCounterClockwise, ["ccw"] = ArrowVariant.RotateCounterClockwise,
            ["tighten"] = ArrowVariant.Tighten, ["close"] = ArrowVariant.Tighten,
            ["loosen"] = ArrowVariant.Loosen, ["open"] = ArrowVariant.Loosen, ["undo"] = ArrowVariant.Loosen
        };

        public static bool TryArrow(string value, out ArrowVariant v) => ArrowAliases.TryGetValue(Normalize(value), out v);

        private static readonly Dictionary<string, SignVariant> SignAliases = new Dictionary<string, SignVariant>
        {
            ["stop"] = SignVariant.Stop, ["halt"] = SignVariant.Stop,
            ["alert"] = SignVariant.Alert, ["danger"] = SignVariant.Alert,
            ["warning"] = SignVariant.Warning, ["caution"] = SignVariant.Warning, ["warn"] = SignVariant.Warning,
            ["notice"] = SignVariant.Notice, ["attention"] = SignVariant.Notice, ["note"] = SignVariant.Notice,
            ["info"] = SignVariant.Info, ["information"] = SignVariant.Info,
            ["ok"] = SignVariant.Ok, ["check"] = SignVariant.Ok, ["done"] = SignVariant.Ok, ["good"] = SignVariant.Ok,
            ["notouch"] = SignVariant.NoTouch, ["donottouch"] = SignVariant.NoTouch, ["donttouch"] = SignVariant.NoTouch, ["forbidden"] = SignVariant.NoTouch,
            ["hot"] = SignVariant.Hot, ["hotsurface"] = SignVariant.Hot, ["heat"] = SignVariant.Hot,
            ["electrical"] = SignVariant.Electrical, ["electric"] = SignVariant.Electrical, ["voltage"] = SignVariant.Electrical, ["highvoltage"] = SignVariant.Electrical, ["shock"] = SignVariant.Electrical
        };

        public static bool TrySign(string value, out SignVariant v) => SignAliases.TryGetValue(Normalize(value), out v);

        private static readonly Dictionary<string, HandVariant> HandAliases = new Dictionary<string, HandVariant>
        {
            ["press"] = HandVariant.Press, ["push"] = HandVariant.Press, ["tap"] = HandVariant.Press, ["button"] = HandVariant.Press,
            ["grab"] = HandVariant.Grab, ["grip"] = HandVariant.Grab, ["hold"] = HandVariant.Grab, ["take"] = HandVariant.Grab,
            ["twist"] = HandVariant.Twist, ["turn"] = HandVariant.Twist, ["rotate"] = HandVariant.Twist, ["screw"] = HandVariant.Twist,
            ["pull"] = HandVariant.Pull, ["lever"] = HandVariant.Pull, ["pulllever"] = HandVariant.Pull,
            ["point"] = HandVariant.Point, ["here"] = HandVariant.Point
        };

        public static bool TryHand(string value, out HandVariant v) => HandAliases.TryGetValue(Normalize(value), out v);

        public static LinkStyle LinkStyleOr(string value, LinkStyle fallback)
        {
            switch (Normalize(value))
            {
                case "line": case "connection": case "relation": return LinkStyle.Line;
                case "arrow": case "direction": case "to": return LinkStyle.Arrow;
                case "flow": case "fluid": case "power": case "signal": return LinkStyle.Flow;
                case "both": case "bidirectional": case "twoway": case "compare": return LinkStyle.Both;
                default: return fallback;
            }
        }

        /// <summary>The tone a sign implies (drives colour and whether an audio cue plays).</summary>
        public static Tone ToneOf(SignVariant sign)
        {
            switch (sign)
            {
                case SignVariant.Stop: return Tone.Stop;
                case SignVariant.Alert: case SignVariant.NoTouch: return Tone.Alert;
                case SignVariant.Warning: case SignVariant.Hot: case SignVariant.Electrical: return Tone.Warning;
                case SignVariant.Ok: return Tone.Success;
                case SignVariant.Notice: return Tone.Notice;
                default: return Tone.Info;
            }
        }

        /// <summary>Danger tones always get a second channel (audio, and haptics on controllers).</summary>
        public static bool NeedsAudioCue(Tone tone) => tone == Tone.Stop || tone == Tone.Alert || tone == Tone.Warning;

        public static string ToneWord(Tone tone)
        {
            switch (tone)
            {
                case Tone.Notice: return "Notice";
                case Tone.Success: return "Done";
                case Tone.Warning: return "Warning";
                case Tone.Alert: return "Alert";
                case Tone.Stop: return "Stop";
                case Tone.Direction: return "Guide";
                default: return "Info";
            }
        }
    }
}
