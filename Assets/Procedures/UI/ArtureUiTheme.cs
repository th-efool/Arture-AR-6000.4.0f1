using System.Collections.Generic;
using UnityEngine;

namespace Arture.Procedures
{
    /// <summary>Design tokens shared by the mobile and spatial HUDs (graphite glass + Arture orange).</summary>
    public static class ArtureUiTheme
    {
        public static readonly Color Panel = new Color32(0x26, 0x28, 0x2D, 0xF0);
        public static readonly Color PanelRaised = new Color32(0x31, 0x34, 0x3A, 0xFF);
        public static readonly Color PanelSunken = new Color32(0x1C, 0x1E, 0x22, 0xFF);
        public static readonly Color Stroke = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color Scrim = new Color(0f, 0f, 0f, 0.28f); // light: the camera view stays readable behind sheets
        public static readonly Color Accent = new Color32(0xFF, 0x8A, 0x1F, 0xFF);
        public static readonly Color AccentSoft = new Color32(0xFF, 0x8A, 0x1F, 0x33);
        public static readonly Color Success = new Color32(0x4A, 0xDE, 0x80, 0xFF);
        public static readonly Color SuccessSoft = new Color32(0x4A, 0xDE, 0x80, 0x29);
        public static readonly Color Danger = new Color32(0xF8, 0x71, 0x71, 0xFF);
        public static readonly Color DangerSoft = new Color32(0xF8, 0x71, 0x71, 0x29);
        public static readonly Color Warning = new Color32(0xFB, 0xBF, 0x24, 0xFF);
        public static readonly Color Info = new Color32(0x60, 0xA5, 0xFA, 0xFF);
        public static readonly Color TextPrimary = new Color32(0xF4, 0xF4, 0xF5, 0xFF);
        public static readonly Color TextSecondary = new Color32(0xA1, 0xA1, 0xAA, 0xFF);
        public static readonly Color TextMuted = new Color32(0x71, 0x71, 0x7A, 0xFF);
        public static readonly Color Track = new Color(1f, 1f, 1f, 0.10f);

        public const float FastSeconds = 0.18f;
        public const float NormalSeconds = 0.26f;
    }

    /// <summary>Size tokens; one instance per layout so both HUDs share widget code.</summary>
    public sealed class UiMetrics
    {
        public float Title, Body, Small, Caption, Padding, Gap, Radius, ButtonHeight, RowHeight, IconSize, BadgeSize;

        /// <summary>Screen-space canvas, reference short side = 1080 units.</summary>
        public static readonly UiMetrics Mobile = new UiMetrics
        {
            Title = 46f, Body = 36f, Small = 30f, Caption = 25f,
            Padding = 40f, Gap = 22f, Radius = 40f, ButtonHeight = 124f, RowHeight = 96f, IconSize = 44f, BadgeSize = 56f
        };

        /// <summary>World-space panel, 640 units wide.</summary>
        public static readonly UiMetrics Spatial = new UiMetrics
        {
            Title = 34f, Body = 23f, Small = 20f, Caption = 17f,
            Padding = 28f, Gap = 14f, Radius = 30f, ButtonHeight = 72f, RowHeight = 46f, IconSize = 30f, BadgeSize = 30f
        };
    }

    /// <summary>Runtime-generated, anti-aliased UI sprites (no art assets needed). Cached per shape.</summary>
    public static class ArtureUiSprites
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private const int Size = 128;

        /// <summary>9-sliced rounded rectangle; set Image.pixelsPerUnitMultiplier to scale the visual radius.</summary>
        public static Sprite RoundedRect()
        {
            const string key = "rounded";
            if (Cache.TryGetValue(key, out var s) && s != null) return s;
            const float r = 48f;
            var tex = NewTexture();
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, r, Size - r);
                float cy = Mathf.Clamp(y + 0.5f, r, Size - r);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                px[y * Size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(r - d + 0.5f) * 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            s.name = key;
            Cache[key] = s;
            return s;
        }

        public static Sprite Circle() => Radial("circle", 0f);

        /// <summary>Ring with the given thickness ratio (0..1 of the radius).</summary>
        public static Sprite Ring(float thickness = 0.16f) => Radial("ring" + thickness.ToString("F2"), thickness);

        private static Sprite Radial(string key, float ringThickness)
        {
            if (Cache.TryGetValue(key, out var s) && s != null) return s;
            var tex = NewTexture();
            var px = new Color32[Size * Size];
            float R = Size * 0.5f - 1f;
            float inner = ringThickness > 0f ? R * (1f - ringThickness) : -1f;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(Size * 0.5f, Size * 0.5f));
                float a = Mathf.Clamp01(R - d + 0.5f);
                if (inner > 0f) a *= Mathf.Clamp01(d - inner + 0.5f);
                px[y * Size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            s.name = key;
            Cache[key] = s;
            return s;
        }

        private static Texture2D NewTexture()
        {
            return new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
        }
    }
}
