using System.Collections.Generic;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>Accumulates vertices/triangles/colours; every primitive is closed and double-sided-safe (shader uses Cull Off).</summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> _v = new List<Vector3>();
        private readonly List<Color32> _c = new List<Color32>();
        private readonly List<int> _t = new List<int>();

        public Color32 Color = new Color32(255, 255, 255, 255);

        public int Vertex(Vector3 p)
        {
            _v.Add(p);
            _c.Add(Color);
            return _v.Count - 1;
        }

        public void Tri(int a, int b, int c) { _t.Add(a); _t.Add(b); _t.Add(c); }
        public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (_v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(_v);
            m.SetColors(_c);
            m.SetTriangles(_t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ 3D primitives

        /// <summary>Ring of <paramref name="sides"/> vertices around <paramref name="axis"/> at <paramref name="center"/>.</summary>
        private int[] Ring(Vector3 center, Vector3 axis, float radius, int sides)
        {
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(axis, u).normalized;
            var ring = new int[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                ring[i] = Vertex(center + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * radius);
            }
            return ring;
        }

        private void Bridge(int[] a, int[] b)
        {
            int n = a.Length;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Quad(a[i], a[j], b[j], b[i]);
            }
        }

        private void Cap(int[] ring, Vector3 center)
        {
            int c = Vertex(center);
            for (int i = 0; i < ring.Length; i++) Tri(c, ring[(i + 1) % ring.Length], ring[i]);
        }

        public void Cylinder(Vector3 a, Vector3 b, float radius, int sides = 16)
        {
            Vector3 axis = (b - a).normalized;
            var r0 = Ring(a, axis, radius, sides);
            var r1 = Ring(b, axis, radius, sides);
            Bridge(r0, r1);
            Cap(r0, a);
            Cap(r1, b);
        }

        public void Cone(Vector3 baseCenter, Vector3 tip, float radius, int sides = 20)
        {
            Vector3 axis = (tip - baseCenter).normalized;
            var r = Ring(baseCenter, axis, radius, sides);
            Cap(r, baseCenter);
            int t = Vertex(tip);
            for (int i = 0; i < sides; i++) Tri(r[i], r[(i + 1) % sides], t);
        }

        /// <summary>Tube along a polyline with rounded joints (rings oriented by the averaged tangent).</summary>
        public void Tube(IReadOnlyList<Vector3> path, float radius, int sides = 12)
        {
            if (path.Count < 2) return;
            int[] prev = null;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 tangent = i == 0 ? path[1] - path[0]
                    : i == path.Count - 1 ? path[i] - path[i - 1]
                    : (path[i + 1] - path[i - 1]);
                var ring = RingStable(path[i], tangent.normalized, radius, sides, i == 0 ? (Vector3?)null : _lastU);
                if (prev != null) Bridge(prev, ring);
                else Cap(ring, path[0]);
                prev = ring;
            }
            Cap(prev, path[path.Count - 1]);
        }

        private Vector3 _lastU;

        // Parallel-transport the ring frame so tubes do not twist.
        private int[] RingStable(Vector3 center, Vector3 axis, float radius, int sides, Vector3? previousU)
        {
            Vector3 u = previousU.HasValue
                ? Vector3.ProjectOnPlane(previousU.Value, axis).normalized
                : Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            if (u.sqrMagnitude < 1e-6f) u = Vector3.Cross(axis, Vector3.right).normalized;
            _lastU = u;
            Vector3 w = Vector3.Cross(axis, u).normalized;
            var ring = new int[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                ring[i] = Vertex(center + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * radius);
            }
            return ring;
        }

        public void Sphere(Vector3 center, float radius, int lat = 8, int lon = 12)
        {
            int[] prev = null;
            int top = Vertex(center + Vector3.up * radius);
            for (int i = 1; i < lat; i++)
            {
                float phi = Mathf.PI * i / lat;
                var ring = new int[lon];
                for (int j = 0; j < lon; j++)
                {
                    float th = 2f * Mathf.PI * j / lon;
                    ring[j] = Vertex(center + new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th)) * radius);
                }
                if (prev == null) for (int j = 0; j < lon; j++) Tri(top, ring[(j + 1) % lon], ring[j]);
                else Bridge(prev, ring);
                prev = ring;
            }
            int bottom = Vertex(center + Vector3.down * radius);
            for (int j = 0; j < lon; j++) Tri(bottom, prev[j], prev[(j + 1) % lon]);
        }

        /// <summary>Rounded-ish box (plain box; good enough for a palm at this size).</summary>
        public void Box(Vector3 center, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            int[] c = new int[8];
            for (int i = 0; i < 8; i++)
                c[i] = Vertex(center + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z));
            Quad(c[0], c[2], c[3], c[1]); Quad(c[4], c[5], c[7], c[6]);
            Quad(c[0], c[1], c[5], c[4]); Quad(c[2], c[6], c[7], c[3]);
            Quad(c[0], c[4], c[6], c[2]); Quad(c[1], c[3], c[7], c[5]);
        }

        // ------------------------------------------------------------------ flat (extruded) shapes in the XY plane

        /// <summary>Extrudes a convex polygon (XY, any winding) between z0 and z1.</summary>
        public void ConvexPrism(IReadOnlyList<Vector2> poly, float z0, float z1)
        {
            int n = poly.Count;
            var front = new int[n];
            var back = new int[n];
            for (int i = 0; i < n; i++)
            {
                front[i] = Vertex(new Vector3(poly[i].x, poly[i].y, z0));
                back[i] = Vertex(new Vector3(poly[i].x, poly[i].y, z1));
            }
            for (int i = 1; i < n - 1; i++) { Tri(front[0], front[i], front[i + 1]); Tri(back[0], back[i + 1], back[i]); }
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; Quad(front[i], back[i], back[j], front[j]); }
        }

        /// <summary>Flat ring (annulus) between z0 and z1.</summary>
        public void FlatRing(Vector2 center, float inner, float outer, float z0, float z1, int segments = 40)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                var quad = new[]
                {
                    center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * inner,
                    center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * outer,
                    center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * outer,
                    center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * inner
                };
                ConvexPrism(quad, z0, z1);
            }
        }

        public void FlatBar(Vector2 a, Vector2 b, float width, float z0, float z1)
        {
            Vector2 d = (b - a).normalized;
            Vector2 n = new Vector2(-d.y, d.x) * (width * 0.5f);
            Vector2 e = d * (width * 0.5f);
            ConvexPrism(new[] { a - e - n, a - e + n, b + e + n, b + e - n }, z0, z1);
        }

        /// <summary>Pill outline (convex) centred on the origin.</summary>
        public static Vector2[] Stadium(float width, float height, int arcSegments = 10)
        {
            float r = height * 0.5f, cx = width * 0.5f - r;
            var p = new List<Vector2>();
            for (int i = 0; i <= arcSegments; i++)
            {
                float a = -Mathf.PI * 0.5f + Mathf.PI * i / arcSegments;
                p.Add(new Vector2(cx + Mathf.Cos(a) * r, Mathf.Sin(a) * r));
            }
            for (int i = 0; i <= arcSegments; i++)
            {
                float a = Mathf.PI * 0.5f + Mathf.PI * i / arcSegments;
                p.Add(new Vector2(-cx + Mathf.Cos(a) * r, Mathf.Sin(a) * r));
            }
            return p.ToArray();
        }

        public static Vector2[] RegularPolygon(int sides, float radius, float rotationDeg = 0f)
        {
            var p = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (rotationDeg + i * 360f / sides) * Mathf.Deg2Rad;
                p[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            }
            return p;
        }
    }

    /// <summary>Cached procedural meshes. Arrows are revolved 3D shapes so they read from any angle.</summary>
    public static class SymbolMeshes
    {
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        private static Mesh Cached(string key, System.Func<Mesh> build)
        {
            if (Cache.TryGetValue(key, out var m) && m != null) return m;
            m = build();
            Cache[key] = m;
            return m;
        }

        /// <summary>Straight arrow along +Y, base at origin, length 1.</summary>
        public static Mesh StraightArrow() => Cached("arrow", () =>
        {
            var b = new MeshBuilder();
            b.Cylinder(Vector3.zero, new Vector3(0f, 0.62f, 0f), 0.075f);
            b.Cone(new Vector3(0f, 0.6f, 0f), new Vector3(0f, 1f, 0f), 0.19f);
            return b.ToMesh("Arrow");
        });

        /// <summary>Curved arrow around +Z (counter-clockwise when viewed from +Z looking down -Z), radius 0.5.</summary>
        public static Mesh CurvedArrow() => Cached("curved", () =>
        {
            var b = new MeshBuilder();
            const float r = 0.5f;
            const float start = -40f, sweep = 250f;
            var path = new List<Vector3>();
            int steps = 36;
            for (int i = 0; i <= steps; i++)
            {
                float a = (start + sweep * i / steps) * Mathf.Deg2Rad;
                path.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * r);
            }
            b.Tube(path, 0.055f);
            float end = (start + sweep) * Mathf.Deg2Rad;
            Vector3 p = new Vector3(Mathf.Cos(end), Mathf.Sin(end), 0f) * r;
            Vector3 tangent = new Vector3(-Mathf.Sin(end), Mathf.Cos(end), 0f);
            b.Cone(p - tangent * 0.02f, p + tangent * 0.26f, 0.15f);
            return b.ToMesh("CurvedArrow");
        });

        /// <summary>Small round marker (leader-line end dot, "press here" target centre).</summary>
        public static Mesh Dot() => Cached("dot", () =>
        {
            var b = new MeshBuilder();
            b.Sphere(Vector3.zero, 0.5f);
            return b.ToMesh("Dot");
        });

        /// <summary>Flat target ring in XY (radius 0.5), shown under push/press arrows.</summary>
        public static Mesh TargetRing() => Cached("target", () =>
        {
            var b = new MeshBuilder();
            b.FlatRing(Vector2.zero, 0.38f, 0.5f, -0.01f, 0.01f);
            return b.ToMesh("TargetRing");
        });

        /// <summary>Flat "›" chevron in the XY plane (points +Y, faces -Z): direction marks along a link path.</summary>
        public static Mesh FlatChevron() => Cached("flatchevron", () =>
        {
            var b = new MeshBuilder();
            b.FlatBar(new Vector2(-0.5f, -0.32f), new Vector2(0f, 0.22f), 0.24f, -0.02f, 0.02f);
            b.FlatBar(new Vector2(0.5f, -0.32f), new Vector2(0f, 0.22f), 0.24f, -0.02f, 0.02f);
            return b.ToMesh("FlatChevron");
        });

        /// <summary>Chevron cone for off-screen cues (points +Y).</summary>
        public static Mesh Chevron() => Cached("chevron", () =>
        {
            var b = new MeshBuilder();
            b.Cone(new Vector3(0f, -0.5f, 0f), new Vector3(0f, 0.5f, 0f), 0.42f, 3);
            return b.ToMesh("Chevron");
        });

        public static Mesh Capsule(float length, float radius) => Cached($"capsule{length:F3}_{radius:F3}", () =>
        {
            var b = new MeshBuilder();
            b.Cylinder(Vector3.zero, new Vector3(0f, length, 0f), radius, 10);
            b.Sphere(Vector3.zero, radius, 6, 10);
            b.Sphere(new Vector3(0f, length, 0f), radius, 6, 10);
            return b.ToMesh("Capsule");
        });

        public static Mesh Palm() => Cached("palm", () =>
        {
            var b = new MeshBuilder();
            b.Box(new Vector3(0f, 0.045f, 0f), new Vector3(0.082f, 0.09f, 0.026f));
            return b.ToMesh("Palm");
        });

        /// <summary>Sign plate + glyph, unit size (about 1 across), facing -Z (towards a viewer looking along +Z).</summary>
        public static Mesh Sign(SignVariant v) => Cached("sign" + v, () =>
        {
            var b = new MeshBuilder();
            Color32 plate = SafetyColor(v);
            Color32 dark = new Color32(24, 26, 30, 255);
            Color32 light = new Color32(0xF2, 0xF4, 0xF8, 255);
            const float z0 = -0.02f, z1 = 0.02f;   // plate
            const float g0 = -0.045f, g1 = -0.02f; // glyph sits in front of the plate

            switch (v)
            {
                case SignVariant.Stop:
                    b.Color = light; b.ConvexPrism(MeshBuilder.RegularPolygon(8, 0.52f, 22.5f), z0 + 0.005f, z1 + 0.005f);
                    b.Color = plate; b.ConvexPrism(MeshBuilder.RegularPolygon(8, 0.47f, 22.5f), z0, z1 - 0.01f);
                    break; // "STOP" is a TMP label added by SignIndicator
                case SignVariant.Warning:
                case SignVariant.Hot:
                case SignVariant.Electrical:
                    b.Color = dark; b.ConvexPrism(MeshBuilder.RegularPolygon(3, 0.6f, 90f), z0 + 0.005f, z1 + 0.005f);
                    b.Color = plate; b.ConvexPrism(MeshBuilder.RegularPolygon(3, 0.5f, 90f), z0, z1 - 0.01f);
                    b.Color = dark;
                    if (v == SignVariant.Electrical)
                    {
                        b.ConvexPrism(new[] { new Vector2(0.02f, 0.26f), new Vector2(-0.1f, -0.02f), new Vector2(-0.01f, -0.02f), new Vector2(0.08f, 0.26f) }, g0, g1);
                        b.ConvexPrism(new[] { new Vector2(-0.01f, -0.02f), new Vector2(-0.1f, -0.02f), new Vector2(-0.02f, -0.2f), new Vector2(0.1f, 0.02f), new Vector2(0.01f, 0.02f) }, g0, g1);
                    }
                    else if (v == SignVariant.Hot)
                    {
                        for (int i = -1; i <= 1; i++)
                        {
                            float x = i * 0.1f;
                            b.FlatBar(new Vector2(x - 0.02f, -0.14f), new Vector2(x + 0.02f, 0.0f), 0.035f, g0, g1);
                            b.FlatBar(new Vector2(x + 0.02f, 0.0f), new Vector2(x - 0.02f, 0.14f), 0.035f, g0, g1);
                        }
                    }
                    else
                    {
                        b.FlatBar(new Vector2(0f, 0.2f), new Vector2(0f, -0.04f), 0.07f, g0, g1);
                        b.ConvexPrism(Offset(MeshBuilder.RegularPolygon(16, 0.045f), new Vector2(0f, -0.14f)), g0, g1);
                    }
                    break;
                case SignVariant.NoTouch:
                    b.Color = plate;
                    b.FlatRing(Vector2.zero, 0.4f, 0.5f, z0, z1);
                    b.FlatBar(new Vector2(-0.33f, -0.33f), new Vector2(0.33f, 0.33f), 0.1f, z0, z1);
                    b.Color = light; b.ConvexPrism(MeshBuilder.RegularPolygon(32, 0.4f), z0 + 0.02f, z1 + 0.01f);
                    break;
                default: // Alert, Notice, Info, Ok: filled disc + glyph
                    b.Color = plate; b.ConvexPrism(MeshBuilder.RegularPolygon(40, 0.5f), z0, z1);
                    b.Color = v == SignVariant.Notice ? dark : light;
                    if (v == SignVariant.Ok)
                    {
                        b.FlatBar(new Vector2(-0.22f, 0.0f), new Vector2(-0.06f, -0.16f), 0.09f, g0, g1);
                        b.FlatBar(new Vector2(-0.06f, -0.16f), new Vector2(0.24f, 0.18f), 0.09f, g0, g1);
                    }
                    else if (v == SignVariant.Info)
                    {
                        b.FlatBar(new Vector2(0f, 0.08f), new Vector2(0f, -0.24f), 0.085f, g0, g1);
                        b.ConvexPrism(Offset(MeshBuilder.RegularPolygon(16, 0.055f), new Vector2(0f, 0.22f)), g0, g1);
                    }
                    else
                    {
                        b.FlatBar(new Vector2(0f, 0.26f), new Vector2(0f, -0.06f), 0.085f, g0, g1);
                        b.ConvexPrism(Offset(MeshBuilder.RegularPolygon(16, 0.055f), new Vector2(0f, -0.22f)), g0, g1);
                    }
                    break;
            }
            return b.ToMesh("Sign_" + v);
        });

        /// <summary>ISO 7010-style safety colours: signal red, safety yellow, signal blue, safety green.</summary>
        public static Color32 SafetyColor(SignVariant v)
        {
            switch (v)
            {
                case SignVariant.Stop: case SignVariant.Alert: case SignVariant.NoTouch: return new Color32(0xD3, 0x2F, 0x2F, 0xFF);
                case SignVariant.Warning: case SignVariant.Hot: case SignVariant.Electrical: return new Color32(0xF6, 0xB9, 0x00, 0xFF);
                case SignVariant.Ok: return new Color32(0x1F, 0x9D, 0x55, 0xFF);
                case SignVariant.Notice: return new Color32(0xF6, 0xB9, 0x00, 0xFF);
                default: return new Color32(0x1E, 0x6F, 0xD9, 0xFF);
            }
        }

        private static Vector2[] Offset(Vector2[] p, Vector2 by)
        {
            for (int i = 0; i < p.Length; i++) p[i] += by;
            return p;
        }
    }
}
