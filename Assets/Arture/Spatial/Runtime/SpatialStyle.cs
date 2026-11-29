using System.Collections.Generic;
using Arture.Procedures;
using UnityEngine;

namespace Arture.Spatial
{
    public enum SpatialMedium { PhoneAR, Headset }

    /// <summary>
    /// Picks the medium once, with the same rule as the procedure HUD (PlayerPrefs override, then the controller's layout
    /// mode, then "is an XR display running"), so the procedure panel and the spatial presenter never disagree.
    /// </summary>
    public static class SpatialMediumResolver
    {
        public static SpatialMedium Resolve()
        {
            var controller = ProcedureController.Instance;
            var layout = ProcedureHud.ResolveLayout(controller != null ? controller.LayoutMode : ProcedureLayoutMode.Auto);
            return layout == ProcedureLayoutMode.Spatial ? SpatialMedium.Headset : SpatialMedium.PhoneAR;
        }
    }

    /// <summary>
    /// Visual tokens (idiot-xr-ui, Track A "Matte Precision Slate"). Headset canvases are authored in dmm:
    /// 1 canvas unit = 1 mm at 1 m, so a canvas at distance d gets localScale d / 1000 and keeps its angular size.
    /// </summary>
    public static class SpatialStyle
    {
        public static readonly Color Slate = new Color(18f / 255f, 21f / 255f, 26f / 255f, 0.90f);
        public static readonly Color SlateRaised = new Color(30f / 255f, 34f / 255f, 41f / 255f, 0.96f);
        public static readonly Color Rim = new Color(1f, 1f, 1f, 0.10f);
        public static readonly Color Text = new Color32(0xF2, 0xF4, 0xF8, 0xFF); // off-white, never pure white
        public static readonly Color TextSecondary = new Color32(0xB4, 0xB9, 0xC2, 0xFF);
        public static readonly Color TextMuted = new Color32(0x86, 0x8C, 0x96, 0xFF);
        public static readonly Color Ghost = new Color(0.90f, 0.93f, 0.97f, 0.55f);

        /// <summary>Headset panel sizes in dmm.</summary>
        public static readonly UiMetrics HeadsetMetrics = new UiMetrics
        {
            Title = 30f, Body = 18f, Small = 15f, Caption = 13f,
            Padding = 24f, Gap = 14f, Radius = 32f, ButtonHeight = 60f, RowHeight = 48f, IconSize = 22f, BadgeSize = 28f
        };

        public static UiMetrics Metrics(SpatialMedium medium) => medium == SpatialMedium.Headset ? HeadsetMetrics : UiMetrics.Mobile;

        // dmm token scale (idiot-xr-ui §1)
        public const float DmmTextFloor = 13f;
        public const float DmmHitMin = 60f;
        public const float DmmRim = 1.4f;
        public const float DmmLeaderLine = 1.6f;
        public const float DmmLeaderDot = 6f;

        public const float HeadsetTextWidth = 460f;
        public const float HeadsetMediaWidth = 520f;
        public const float HeadsetWebWidth = 560f;
        public const float HeadsetBarGap = 22f;

        /// <summary>Reading distance band (Shell 3, never closer than 0.85 m).</summary>
        public const float ReadingDistance = 1.15f;
        public const float SurfaceDistance = 1.3f;
        public const float MinReadingDistance = 1.0f;
        public const float MaxReadingDistance = 1.35f;

        public static float DmmToMeters(float dmm, float distance) => dmm * distance / 1000f;

        public static Color ToneColor(Tone tone)
        {
            switch (tone)
            {
                case Tone.Success: return ArtureUiTheme.Success;
                case Tone.Warning: return ArtureUiTheme.Warning;
                case Tone.Alert: return ArtureUiTheme.Danger;
                case Tone.Stop: return new Color32(0xE5, 0x48, 0x4D, 0xFF);
                case Tone.Direction: return ArtureUiTheme.Accent;
                case Tone.Notice: return new Color32(0xF5, 0x9E, 0x0B, 0xFF);
                default: return ArtureUiTheme.Info;
            }
        }

        public static IconKind ToneIcon(Tone tone)
        {
            switch (tone)
            {
                case Tone.Success: return IconKind.Check;
                case Tone.Warning: case Tone.Notice: return IconKind.Warning;
                case Tone.Alert: return IconKind.Warning;
                case Tone.Stop: return IconKind.Stop;
                case Tone.Direction: return IconKind.ChevronRight;
                default: return IconKind.Info;
            }
        }

        private static Material _symbolMaterial;

        /// <summary>Shared unlit material for symbols, leader lines and the ghost hand (drawn faintly when occluded).</summary>
        public static Material SymbolMaterial
        {
            get
            {
                if (_symbolMaterial != null) return _symbolMaterial;
                var shader = Resources.Load<Shader>("SpatialSymbol");
                if (shader == null) shader = Shader.Find("Arture/SpatialSymbol");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                _symbolMaterial = new Material(shader) { name = "Arture Spatial Symbol", hideFlags = HideFlags.DontSave };
                return _symbolMaterial;
            }
        }

        public static bool IsPanel(IndicatorKind kind) =>
            kind == IndicatorKind.Text || kind == IndicatorKind.Media || kind == IndicatorKind.Web || kind == IndicatorKind.Confirm;

        /// <summary>Rebuilds layout now (needed before reading a panel's size the same frame it changed).</summary>
        public static void ForceLayout(RectTransform rt)
        {
            if (rt != null) UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        }

        public static void DestroySafe(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        internal static readonly List<Vector3> CornerBuffer = new List<Vector3>(8);
    }
}
