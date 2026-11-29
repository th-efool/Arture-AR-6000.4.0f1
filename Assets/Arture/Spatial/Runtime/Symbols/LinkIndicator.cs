using System.Collections.Generic;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// A 3D link between two targets (two components, a part and the motor, ...): an arched tube with an arrowhead
    /// (Arrow), arrowheads at both ends (Both), animated flow beads (Flow) or a plain line (Line), and an optional label
    /// at the top of the arch. Used for "how is X connected to Y", "where does the water go", comparisons.
    /// </summary>
    public sealed class LinkIndicator : SymbolIndicator
    {
        private const int Segments = 28;

        private MeshFilter _tube;
        private Mesh _tubeMesh;
        private Transform _headTo, _headFrom;
        private readonly List<Transform> _beads = new List<Transform>();
        private readonly List<Vector3> _path = new List<Vector3>(Segments + 1);
        private Vector3 _builtA, _builtB;
        private float _builtRadius;
        private Vector3 _mid;

        public override void Build()
        {
            Kind = IndicatorKind.Link;
            base.Build();
        }

        protected override void BuildVisual()
        {
            BaseSize = 0.05f;
            Color c = SpatialStyle.ToneColor(Tone);
            var tubeGo = new GameObject("Tube", typeof(MeshFilter));
            tubeGo.transform.SetParent(Visual, false);
            _tube = tubeGo.GetComponent<MeshFilter>();
            _tubeMesh = new Mesh { name = "LinkTube", hideFlags = HideFlags.DontSave };
            _tube.sharedMesh = _tubeMesh;
            var mr = tubeGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = SpatialStyle.SymbolMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            RegisterRenderer(mr, c);
            tubeGo.AddComponent<MeshOwner>().Mesh = _tubeMesh;

            var style = Spec.LinkStyle;
            if (style == LinkStyle.Arrow || style == LinkStyle.Both || style == LinkStyle.Flow)
                _headTo = Head("HeadTo", c);
            if (style == LinkStyle.Both)
                _headFrom = Head("HeadFrom", c);
            if (style == LinkStyle.Flow)
                for (int i = 0; i < 4; i++)
                {
                    var bead = new GameObject("Bead" + i).transform;
                    bead.SetParent(Visual, false);
                    AddMesh(bead, SymbolMeshes.Dot(), Color.Lerp(c, Color.white, 0.45f));
                    _beads.Add(bead);
                }
        }

        private Transform Head(string name, Color c)
        {
            var t = new GameObject(name).transform;
            t.SetParent(Visual, false);
            var b = new MeshBuilder();
            b.Cone(Vector3.zero, Vector3.up, 0.5f, 18);
            var mesh = b.ToMesh("LinkHead");
            var r = AddMesh(t, mesh, c);
            r.gameObject.AddComponent<MeshOwner>().Mesh = mesh;
            return t;
        }

        protected override void Pose(Transform head, float t, float dt)
        {
            Vector3 eye = head.position;
            Vector3 a = Point;
            if (Spec.To == null || !Spec.To.IsAlive || !Spec.To.TryGetFacingPoint(eye, out var b, out _)) b = a + Vector3.right * 0.2f;

            float dist = Vector3.Distance(a, b);
            float eyeDist = Vector3.Distance(eye, (a + b) * 0.5f);
            float radius = Mathf.Max(0.0025f, eyeDist * 0.0032f) * UserScale; // ~0.18° thick: visible, not heavy
            // Arch upward (and slightly toward the viewer) so the line clears the machine between the two parts.
            Vector3 lift = Vector3.up * (0.06f + dist * 0.35f) + (eye - (a + b) * 0.5f).normalized * (dist * 0.1f);
            Vector3 c = (a + b) * 0.5f + lift;
            _mid = Bezier(a, c, b, 0.5f);

            Visual.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Visual.localScale = Vector3.one;

            bool moved = (a - _builtA).sqrMagnitude > 1e-5f || (b - _builtB).sqrMagnitude > 1e-5f || Mathf.Abs(radius - _builtRadius) > 0.0005f;
            if (moved)
            {
                _builtA = a; _builtB = b; _builtRadius = radius;
                // Leave room for the arrowheads so the tube does not poke through them.
                float headLen = radius * 7f;
                _path.Clear();
                for (int i = 0; i <= Segments; i++) _path.Add(Bezier(a, c, b, i / (float)Segments));
                TrimEnd(_path, headLen, _headTo != null);
                if (_headFrom != null) { _path.Reverse(); TrimEnd(_path, headLen, true); _path.Reverse(); }
                var mb = new MeshBuilder { Color = new Color32(255, 255, 255, 255) };
                mb.Tube(_path, radius, 10);
                var built = mb.ToMesh("LinkTube");
                _tubeMesh.Clear();
                _tubeMesh.SetVertices(built.vertices);
                _tubeMesh.SetColors(built.colors32);
                _tubeMesh.SetTriangles(built.triangles, 0);
                _tubeMesh.SetNormals(built.normals);
                _tubeMesh.RecalculateBounds();
                SpatialStyle.DestroySafe(built);
            }

            float headSize = radius * 7f;
            if (_headTo != null) PlaceHead(_headTo, Bezier(a, c, b, 0.97f), b, headSize);
            if (_headFrom != null) PlaceHead(_headFrom, Bezier(a, c, b, 0.03f), a, headSize);

            for (int i = 0; i < _beads.Count; i++)
            {
                float u = Mathf.Repeat(t * 0.45f + i / (float)_beads.Count, 1f);
                _beads[i].position = Bezier(a, c, b, u);
                _beads[i].localScale = Vector3.one * radius * 3.2f;
            }
        }

        private static void PlaceHead(Transform headT, Vector3 from, Vector3 tip, float size)
        {
            Vector3 dir = (tip - from).normalized;
            headT.position = tip - dir * size;
            headT.rotation = Quaternion.FromToRotation(Vector3.up, dir);
            headT.localScale = new Vector3(size * 0.75f, size, size * 0.75f);
        }

        private static void TrimEnd(List<Vector3> path, float length, bool trim)
        {
            if (!trim || path.Count < 3) return;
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

        protected override Vector3 LabelPosition(Vector3 eye, out float scale)
        {
            float dist = Vector3.Distance(eye, _mid);
            scale = Mathf.Max(0.05f, dist * 0.085f) * UserScale; // ~14 dmm text, above the 13 dmm floor
            return _mid + Vector3.up * (scale * 0.4f) + (eye - _mid).normalized * 0.02f;
        }
    }
}
