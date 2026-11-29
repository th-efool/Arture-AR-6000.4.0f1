using UnityEngine;
using UnityEngine.UI;

namespace Arture.Procedures
{
    public enum IconKind
    {
        None, Tools, Clock, Document, Camera, Mic, MicOff, Check, ChevronDown, ChevronUp, ChevronLeft, ChevronRight,
        Play, Close, Edit, More, Steps, Gauge, Warning, Stop, User, Spinner, Note, Sparkle,
        Send, Trash, Terminal,
        // Spatial presentation (appended so serialized values never shift)
        Pin, Globe, Image, Info
    }

    /// <summary>
    /// Resolution-independent vector icons drawn as mesh primitives on a 0..1 grid (y up).
    /// Works in screen-space and world-space canvases; tint with <see cref="Graphic.color"/>.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ArtureIcon : MaskableGraphic
    {
        [SerializeField] private IconKind kind;
        [SerializeField] [Range(0.04f, 0.2f)] private float stroke = 0.1f;
        private float _spin;

        public IconKind Kind
        {
            get => kind;
            set { if (kind == value) return; kind = value; SetVerticesDirty(); }
        }

        public float Stroke
        {
            get => stroke;
            set { stroke = value; SetVerticesDirty(); }
        }

        private void Update()
        {
            if (kind != IconKind.Spinner) return;
            _spin = (_spin + Time.unscaledDeltaTime * 360f) % 360f;
            rectTransform.localRotation = Quaternion.Euler(0f, 0f, -_spin);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Rect r = GetPixelAdjustedRect();
            float s = Mathf.Min(r.width, r.height);
            var o = new Vector2(r.center.x - s * 0.5f, r.center.y - s * 0.5f);
            var p = new Painter(vh, o, s, color, stroke * s);

            switch (kind)
            {
                case IconKind.Tools:
                    p.Line(0.22f, 0.22f, 0.78f, 0.78f, 1.3f);
                    p.Line(0.22f, 0.78f, 0.78f, 0.22f, 1.3f);
                    p.Ring(0.78f, 0.78f, 0.14f);
                    p.Ring(0.22f, 0.78f, 0.14f);
                    p.Disc(0.2f, 0.2f, 0.09f);
                    p.Disc(0.8f, 0.2f, 0.09f);
                    break;
                case IconKind.Clock:
                    p.Ring(0.5f, 0.5f, 0.4f);
                    p.Line(0.5f, 0.5f, 0.5f, 0.76f);
                    p.Line(0.5f, 0.5f, 0.68f, 0.4f);
                    break;
                case IconKind.Document:
                    p.Line(0.26f, 0.12f, 0.26f, 0.88f); p.Line(0.26f, 0.88f, 0.6f, 0.88f); p.Line(0.6f, 0.88f, 0.76f, 0.72f);
                    p.Line(0.76f, 0.72f, 0.76f, 0.12f); p.Line(0.76f, 0.12f, 0.26f, 0.12f);
                    p.Line(0.38f, 0.58f, 0.64f, 0.58f, 0.8f); p.Line(0.38f, 0.42f, 0.64f, 0.42f, 0.8f); p.Line(0.38f, 0.26f, 0.56f, 0.26f, 0.8f);
                    break;
                case IconKind.Camera:
                    p.RectOutline(0.1f, 0.22f, 0.9f, 0.74f);
                    p.Line(0.34f, 0.74f, 0.42f, 0.86f); p.Line(0.42f, 0.86f, 0.58f, 0.86f); p.Line(0.58f, 0.86f, 0.66f, 0.74f);
                    p.Ring(0.5f, 0.48f, 0.16f);
                    break;
                case IconKind.Mic:
                case IconKind.MicOff:
                    p.Capsule(0.5f, 0.42f, 0.5f, 0.78f, 0.13f);
                    p.Arc(0.5f, 0.5f, 0.27f, 200f, 340f);
                    p.Line(0.5f, 0.23f, 0.5f, 0.1f);
                    p.Line(0.36f, 0.1f, 0.64f, 0.1f);
                    if (kind == IconKind.MicOff) p.Line(0.18f, 0.86f, 0.82f, 0.14f);
                    break;
                case IconKind.Check:
                    p.Line(0.2f, 0.52f, 0.42f, 0.3f, 1.2f);
                    p.Line(0.42f, 0.3f, 0.82f, 0.72f, 1.2f);
                    break;
                case IconKind.ChevronDown: p.Line(0.24f, 0.62f, 0.5f, 0.36f, 1.1f); p.Line(0.5f, 0.36f, 0.76f, 0.62f, 1.1f); break;
                case IconKind.ChevronUp: p.Line(0.24f, 0.38f, 0.5f, 0.64f, 1.1f); p.Line(0.5f, 0.64f, 0.76f, 0.38f, 1.1f); break;
                case IconKind.ChevronLeft: p.Line(0.62f, 0.24f, 0.36f, 0.5f, 1.1f); p.Line(0.36f, 0.5f, 0.62f, 0.76f, 1.1f); break;
                case IconKind.ChevronRight: p.Line(0.38f, 0.24f, 0.64f, 0.5f, 1.1f); p.Line(0.64f, 0.5f, 0.38f, 0.76f, 1.1f); break;
                case IconKind.Play: p.Triangle(0.3f, 0.18f, 0.3f, 0.82f, 0.84f, 0.5f); break;
                case IconKind.Stop: p.Fill(0.24f, 0.24f, 0.76f, 0.76f); break;
                case IconKind.Close: p.Line(0.25f, 0.25f, 0.75f, 0.75f, 1.1f); p.Line(0.25f, 0.75f, 0.75f, 0.25f, 1.1f); break;
                case IconKind.Edit:
                    p.Line(0.24f, 0.24f, 0.72f, 0.72f, 1.4f);
                    p.Line(0.68f, 0.82f, 0.82f, 0.68f, 1.4f);
                    p.Triangle(0.14f, 0.14f, 0.3f, 0.2f, 0.2f, 0.3f);
                    break;
                case IconKind.More: p.Disc(0.22f, 0.5f, 0.08f); p.Disc(0.5f, 0.5f, 0.08f); p.Disc(0.78f, 0.5f, 0.08f); break;
                case IconKind.Steps:
                    p.Disc(0.18f, 0.76f, 0.07f); p.Line(0.34f, 0.76f, 0.86f, 0.76f);
                    p.Disc(0.18f, 0.5f, 0.07f); p.Line(0.34f, 0.5f, 0.86f, 0.5f);
                    p.Disc(0.18f, 0.24f, 0.07f); p.Line(0.34f, 0.24f, 0.86f, 0.24f);
                    break;
                case IconKind.Gauge:
                    p.Fill(0.14f, 0.16f, 0.3f, 0.42f); p.Fill(0.42f, 0.16f, 0.58f, 0.62f); p.Fill(0.7f, 0.16f, 0.86f, 0.84f);
                    break;
                case IconKind.Warning:
                    p.Line(0.5f, 0.88f, 0.1f, 0.14f); p.Line(0.1f, 0.14f, 0.9f, 0.14f); p.Line(0.9f, 0.14f, 0.5f, 0.88f);
                    p.Line(0.5f, 0.62f, 0.5f, 0.38f); p.Disc(0.5f, 0.26f, 0.05f);
                    break;
                case IconKind.User:
                    p.Ring(0.5f, 0.66f, 0.17f);
                    p.Arc(0.5f, 0.14f, 0.34f, 20f, 160f);
                    break;
                case IconKind.Spinner:
                    p.Arc(0.5f, 0.5f, 0.36f, 0f, 270f);
                    break;
                case IconKind.Note:
                    p.RectOutline(0.2f, 0.14f, 0.8f, 0.86f);
                    p.Line(0.32f, 0.66f, 0.68f, 0.66f, 0.8f); p.Line(0.32f, 0.5f, 0.68f, 0.5f, 0.8f); p.Line(0.32f, 0.34f, 0.54f, 0.34f, 0.8f);
                    break;
                case IconKind.Sparkle:
                    p.Triangle(0.5f, 0.92f, 0.42f, 0.5f, 0.58f, 0.5f); p.Triangle(0.5f, 0.08f, 0.42f, 0.5f, 0.58f, 0.5f);
                    p.Triangle(0.08f, 0.5f, 0.5f, 0.42f, 0.5f, 0.58f); p.Triangle(0.92f, 0.5f, 0.5f, 0.42f, 0.5f, 0.58f);
                    break;
                case IconKind.Send:
                    p.Line(0.5f, 0.2f, 0.5f, 0.8f, 1.2f);
                    p.Line(0.26f, 0.56f, 0.5f, 0.8f, 1.2f);
                    p.Line(0.74f, 0.56f, 0.5f, 0.8f, 1.2f);
                    break;
                case IconKind.Trash:
                    p.Line(0.18f, 0.76f, 0.82f, 0.76f);
                    p.Line(0.4f, 0.76f, 0.4f, 0.88f); p.Line(0.4f, 0.88f, 0.6f, 0.88f); p.Line(0.6f, 0.88f, 0.6f, 0.76f);
                    p.Line(0.28f, 0.7f, 0.33f, 0.14f); p.Line(0.33f, 0.14f, 0.67f, 0.14f); p.Line(0.67f, 0.14f, 0.72f, 0.7f);
                    p.Line(0.5f, 0.6f, 0.5f, 0.28f, 0.8f);
                    break;
                case IconKind.Terminal:
                    p.RectOutline(0.1f, 0.18f, 0.9f, 0.82f);
                    p.Line(0.25f, 0.62f, 0.41f, 0.5f); p.Line(0.41f, 0.5f, 0.25f, 0.38f);
                    p.Line(0.5f, 0.36f, 0.72f, 0.36f);
                    break;
                case IconKind.Pin:
                    p.Ring(0.5f, 0.64f, 0.2f);
                    p.Line(0.5f, 0.44f, 0.5f, 0.1f, 1.1f);
                    break;
                case IconKind.Globe:
                    p.Ring(0.5f, 0.5f, 0.38f);
                    p.Line(0.14f, 0.5f, 0.86f, 0.5f, 0.8f);
                    p.Arc(0.14f, 0.5f, 0.52f, -46f, 46f); p.Arc(0.86f, 0.5f, 0.52f, 134f, 226f);
                    break;
                case IconKind.Image:
                    p.RectOutline(0.12f, 0.18f, 0.88f, 0.82f);
                    p.Triangle(0.2f, 0.26f, 0.44f, 0.58f, 0.62f, 0.26f);
                    p.Triangle(0.5f, 0.26f, 0.66f, 0.46f, 0.8f, 0.26f);
                    p.Disc(0.68f, 0.64f, 0.07f);
                    break;
                case IconKind.Info:
                    p.Ring(0.5f, 0.5f, 0.38f);
                    p.Line(0.5f, 0.28f, 0.5f, 0.54f, 1.1f);
                    p.Disc(0.5f, 0.68f, 0.05f);
                    break;
            }
        }

        /// <summary>Tiny immediate-mode painter on a unit square.</summary>
        private readonly struct Painter
        {
            private readonly VertexHelper _vh;
            private readonly Vector2 _o;
            private readonly float _s;
            private readonly Color32 _c;
            private readonly float _w;

            public Painter(VertexHelper vh, Vector2 origin, float size, Color color, float width)
            {
                _vh = vh; _o = origin; _s = size; _c = color; _w = width;
            }

            private Vector2 P(float x, float y) => new Vector2(_o.x + x * _s, _o.y + y * _s);

            private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
            {
                int i = _vh.currentVertCount;
                _vh.AddVert(a, _c, Vector2.zero); _vh.AddVert(b, _c, Vector2.zero);
                _vh.AddVert(c, _c, Vector2.zero); _vh.AddVert(d, _c, Vector2.zero);
                _vh.AddTriangle(i, i + 1, i + 2); _vh.AddTriangle(i, i + 2, i + 3);
            }

            public void Line(float x0, float y0, float x1, float y1, float widthScale = 1f)
            {
                Vector2 a = P(x0, y0), b = P(x1, y1);
                Vector2 dir = (b - a).normalized;
                Vector2 n = new Vector2(-dir.y, dir.x) * (_w * widthScale * 0.5f);
                Vector2 ext = dir * (_w * widthScale * 0.5f); // square caps keep joints closed
                Quad(a - ext - n, a - ext + n, b + ext + n, b + ext - n);
            }

            public void Fill(float x0, float y0, float x1, float y1) => Quad(P(x0, y0), P(x0, y1), P(x1, y1), P(x1, y0));

            public void RectOutline(float x0, float y0, float x1, float y1)
            {
                Line(x0, y0, x0, y1); Line(x0, y1, x1, y1); Line(x1, y1, x1, y0); Line(x1, y0, x0, y0);
            }

            public void Triangle(float x0, float y0, float x1, float y1, float x2, float y2)
            {
                int i = _vh.currentVertCount;
                _vh.AddVert(P(x0, y0), _c, Vector2.zero); _vh.AddVert(P(x1, y1), _c, Vector2.zero); _vh.AddVert(P(x2, y2), _c, Vector2.zero);
                _vh.AddTriangle(i, i + 1, i + 2);
            }

            public void Disc(float cx, float cy, float r, int segments = 20)
            {
                int center = _vh.currentVertCount;
                _vh.AddVert(P(cx, cy), _c, Vector2.zero);
                for (int k = 0; k <= segments; k++)
                {
                    float a = k * Mathf.PI * 2f / segments;
                    _vh.AddVert(P(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r), _c, Vector2.zero);
                    if (k > 0) _vh.AddTriangle(center, center + k, center + k + 1);
                }
            }

            public void Ring(float cx, float cy, float r, int segments = 28) => Arc(cx, cy, r, 0f, 360f, segments);

            public void Arc(float cx, float cy, float r, float fromDeg, float toDeg, int segments = 24)
            {
                float half = _w * 0.5f / _s;
                for (int k = 0; k < segments; k++)
                {
                    float a0 = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, (float)k / segments);
                    float a1 = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, (float)(k + 1) / segments);
                    Vector2 i0 = P(cx + Mathf.Cos(a0) * (r - half), cy + Mathf.Sin(a0) * (r - half));
                    Vector2 o0 = P(cx + Mathf.Cos(a0) * (r + half), cy + Mathf.Sin(a0) * (r + half));
                    Vector2 i1 = P(cx + Mathf.Cos(a1) * (r - half), cy + Mathf.Sin(a1) * (r - half));
                    Vector2 o1 = P(cx + Mathf.Cos(a1) * (r + half), cy + Mathf.Sin(a1) * (r + half));
                    Quad(i0, o0, o1, i1);
                }
            }

            public void Capsule(float x, float y0, float x1, float y1, float r)
            {
                Fill(x - r, y0, x + r, y1);
                Disc(x, y0, r);
                Disc(x1, y1, r);
            }
        }
    }
}
