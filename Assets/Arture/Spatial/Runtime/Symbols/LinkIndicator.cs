using System.Collections.Generic;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// A 3D link between two targets (two components, a part and the motor, ...), drawn so the direction reads at a
    /// glance and nothing towers over the machine:
    /// <list type="bullet">
    /// <item>a thin, low path that hugs the parts (lifted only a few centimetres and nudged toward the viewer);</item>
    /// <item>a target ring on each end, so it is clear which two things are connected;</item>
    /// <item>chevrons that march from the source to the destination (Arrow, Flow), static chevrons both ways (Both),
    /// or none (Line);</item>
    /// <item>an optional label sitting on the path's midpoint.</item>
    /// </list>
    /// Used for "how is X connected to Y", "where does the water go", "which way does the belt run".
    /// </summary>
    public sealed class LinkIndicator : SymbolIndicator
    {
        private const int Segments = 28;
        private const float ChevronSpacing = 0.075f; // metres between chevrons
        private const float ChevronSpeed = 0.11f;    // metres per second along the path

        private MeshFilter _tube;
        private Mesh _tubeMesh;
        private Transform _ringFrom, _ringTo, _headTo, _headFrom;
        private readonly List<Transform> _chevrons = new List<Transform>();
        private readonly List<Vector3> _path = new List<Vector3>(Segments + 1);
        private Vector3 _builtA, _builtB;
        private float _builtRadius;
        private Vector3 _mid;
        private Color _color;

        public override void Build()
        {
            Kind = IndicatorKind.Link;
            base.Build();
        }

        protected override void BuildVisual()
        {
            BaseSize = 0.05f;
            _color = SpatialStyle.ToneColor(Tone);
            var tubeGo = new GameObject("Path", typeof(MeshFilter));
            tubeGo.transform.SetParent(Visual, false);
            _tube = tubeGo.GetComponent<MeshFilter>();
            _tubeMesh = new Mesh { name = "LinkPath", hideFlags = HideFlags.DontSave };
            _tube.sharedMesh = _tubeMesh;
            var mr = tubeGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = SpatialStyle.SymbolMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var pathColor = Color.Lerp(_color, Color.white, 0.2f);
            pathColor.a = 0.55f;
            RegisterRenderer(mr, pathColor);
            tubeGo.AddComponent<MeshOwner>().Mesh = _tubeMesh;

            _ringFrom = Part("RingFrom", SymbolMeshes.TargetRing(), Color.Lerp(_color, Color.white, 0.35f));
            _ringTo = Part("RingTo", SymbolMeshes.TargetRing(), _color);

            var style = Spec.LinkStyle;
            if (style == LinkStyle.Arrow || style == LinkStyle.Flow) _headTo = Part("HeadTo", SymbolMeshes.FlatChevron(), _color);
            if (style == LinkStyle.Both)
            {
                _headTo = Part("HeadTo", SymbolMeshes.FlatChevron(), _color);
                _headFrom = Part("HeadFrom", SymbolMeshes.FlatChevron(), _color);
            }
        }

        private Transform Part(string name, Mesh mesh, Color c)
        {
            var t = new GameObject(name).transform;
            t.SetParent(Visual, false);
            AddMesh(t, mesh, c);
            return t;
        }

        private Transform Chevron(int i)
        {
            while (_chevrons.Count <= i)
            {
                var c = Color.Lerp(_color, Color.white, 0.15f);
                _chevrons.Add(Part("Chevron" + _chevrons.Count, SymbolMeshes.FlatChevron(), c));
            }
            return _chevrons[i];
        }

        protected override void Pose(Transform head, float t, float dt)
        {
            Vector3 eye = head.position;
            Vector3 a = Point;
            if (Spec.To == null || !Spec.To.IsAlive || !Spec.To.TryGetFacingPoint(eye, out var b, out _)) b = a + Vector3.right * 0.2f;

            float dist = Mathf.Max(0.01f, Vector3.Distance(a, b));
            Vector3 mid = (a + b) * 0.5f;
            float eyeDist = Vector3.Distance(eye, mid);
            float radius = Mathf.Max(0.0016f, eyeDist * 0.0021f) * UserScale; // ~0.12°: a fine line, not a pipe
            // Low and close: lift a little (more for long links, capped) and pull toward the viewer so it clears the parts.
            Vector3 toEye = (eye - mid).normalized;
            Vector3 c = mid + Vector3.up * Mathf.Min(0.025f + dist * 0.12f, 0.14f) + toEye * Mathf.Min(dist * 0.1f, 0.09f);
            _mid = Bezier(a, c, b, 0.5f);

            Visual.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Visual.localScale = Vector3.one;

            bool moved = (a - _builtA).sqrMagnitude > 1e-5f || (b - _builtB).sqrMagnitude > 1e-5f || Mathf.Abs(radius - _builtRadius) > 0.0004f;
            if (moved)
            {
                _builtA = a; _builtB = b; _builtRadius = radius;
                _path.Clear();
                float ringGap = radius * 7f; // the path starts and ends at the rings, not inside them
                for (int i = 0; i <= Segments; i++) _path.Add(Bezier(a, c, b, i / (float)Segments));
                Trim(_path, ringGap);
                _path.Reverse(); Trim(_path, ringGap); _path.Reverse();
                var mb = new MeshBuilder { Color = new Color32(255, 255, 255, 255) };
                mb.Tube(_path, radius, 8);
                var built = mb.ToMesh("LinkPath");
                _tubeMesh.Clear();
                _tubeMesh.SetVertices(built.vertices);
                _tubeMesh.SetColors(built.colors32);
                _tubeMesh.SetTriangles(built.triangles, 0);
                _tubeMesh.SetNormals(built.normals);
                _tubeMesh.RecalculateBounds();
                SpatialStyle.DestroySafe(built);
            }

            float ringSize = radius * 11f;
            Face(_ringFrom, a, eye, ringSize);
            Face(_ringTo, b, eye, ringSize * 1.15f);

            float chevronSize = radius * 8.5f;
            if (_headTo != null) PlaceChevron(_headTo, Bezier(a, c, b, 0.93f), Tangent(a, c, b, 0.93f), eye, chevronSize * 1.4f, 1f);
            if (_headFrom != null) PlaceChevron(_headFrom, Bezier(a, c, b, 0.07f), -Tangent(a, c, b, 0.07f), eye, chevronSize * 1.4f, 1f);

            // Marching chevrons: direction you can read without labels. Static for Both, none for Line.
            var style = Spec.LinkStyle;
            int count = style == LinkStyle.Line || style == LinkStyle.Both ? 0 : Mathf.Clamp(Mathf.RoundToInt(dist / ChevronSpacing), 2, 18);
            float shift = style == LinkStyle.Flow || style == LinkStyle.Arrow ? t * ChevronSpeed / dist : 0f;
            for (int i = 0; i < Mathf.Max(count, _chevrons.Count); i++)
            {
                var ch = Chevron(i);
                if (i >= count) { ch.gameObject.SetActive(false); continue; }
                ch.gameObject.SetActive(true);
                float u = Mathf.Repeat(shift + (i + 0.5f) / count, 1f);
                u = Mathf.Lerp(0.1f, 0.86f, u); // keep clear of the rings and the end chevron
                // Fade in after the start, out before the end, so the motion loops without popping.
                float fade = Mathf.Clamp01((u - 0.1f) / 0.12f) * Mathf.Clamp01((0.86f - u) / 0.12f);
                PlaceChevron(ch, Bezier(a, c, b, u), Tangent(a, c, b, u), eye, chevronSize * (0.55f + 0.45f * fade), fade);
            }
        }

        private static void Face(Transform tr, Vector3 at, Vector3 eye, float size)
        {
            tr.position = at + (eye - at).normalized * 0.004f;
            tr.rotation = Quaternion.LookRotation(at - eye, Vector3.up);
            tr.localScale = Vector3.one * size;
        }

        private static void PlaceChevron(Transform tr, Vector3 at, Vector3 dir, Vector3 eye, float size, float visible)
        {
            Vector3 away = Vector3.ProjectOnPlane(at - eye, dir);
            if (away.sqrMagnitude < 1e-8f) away = Vector3.forward;
            tr.position = at;
            tr.rotation = Quaternion.LookRotation(away.normalized, dir.normalized);
            tr.localScale = Vector3.one * Mathf.Max(0.0001f, size * Mathf.Max(0.0001f, visible));
        }

        private static void Trim(List<Vector3> path, float length)
        {
            if (path.Count < 3) return;
            float remaining = length;
            while (path.Count > 2 && remaining > 0f)
            {
                float seg = Vector3.Distance(path[path.Count - 1], path[path.Count - 2]);
                if (seg > remaining)
                {
                    path[path.Count - 1] = Vector3.MoveTowards(path[path.Count - 1], path[path.Count - 2], remaining);
                    break;
                }
                remaining -= seg;
                path.RemoveAt(path.Count - 1);
            }
        }

        private static Vector3 Bezier(Vector3 a, Vector3 c, Vector3 b, float u)
        {
            float v = 1f - u;
            return v * v * a + 2f * v * u * c + u * u * b;
        }

        private static Vector3 Tangent(Vector3 a, Vector3 c, Vector3 b, float u) => (2f * (1f - u) * (c - a) + 2f * u * (b - c)).normalized;

        protected override Vector3 LabelPosition(Vector3 eye, out float scale)
        {
            float dist = Vector3.Distance(eye, _mid);
            scale = Mathf.Max(0.05f, dist * 0.085f) * UserScale; // ~14 dmm text, above the 13 dmm floor
            // On the path, just above it and toward the viewer: reads as the path's name.
            return _mid + Vector3.up * (scale * 0.28f) + (eye - _mid).normalized * 0.03f;
        }
    }
}
