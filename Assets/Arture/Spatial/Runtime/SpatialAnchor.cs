using System;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// What an indicator is about. An indicator may point at something; it never belongs to it. When the anchor dies
    /// (machine removed, part hidden) the indicator stays where it is instead of being destroyed.
    /// </summary>
    public abstract class SpatialAnchor
    {
        /// <summary>Human-readable name (component identifier, "machine", ...).</summary>
        public string Label = string.Empty;

        /// <summary>Transform whose local axes give "machine X/Y/Z" for rotate arrows. May be null.</summary>
        public virtual Transform Space => null;

        public abstract bool IsAlive { get; }

        public abstract bool TryGetBounds(out Bounds bounds);

        public bool TryGetCenter(out Vector3 center)
        {
            if (TryGetBounds(out var b)) { center = b.center; return true; }
            center = default;
            return false;
        }

        /// <summary>Point on the anchor's bounds closest to <paramref name="from"/>, plus an outward normal toward it.</summary>
        public bool TryGetFacingPoint(Vector3 from, out Vector3 point, out Vector3 normal)
        {
            point = default;
            normal = Vector3.up;
            if (!TryGetBounds(out var b)) return false;
            point = b.Contains(from) ? b.center : b.ClosestPoint(from);
            Vector3 toViewer = from - point;
            normal = toViewer.sqrMagnitude > 1e-6f ? toViewer.normalized : Vector3.up;
            // Pull the point slightly inside the box so symbols sit on the visible face, not on a corner far from the mesh.
            point = Vector3.Lerp(point, b.center, 0.15f);
            return true;
        }
    }

    /// <summary>Anchor whose bounds come from a callback (e.g. the renderers of a highlighted machine component).</summary>
    public sealed class BoundsAnchor : SpatialAnchor
    {
        private readonly Func<Bounds?> _provider;
        private readonly Func<Bounds?> _context;
        private readonly Transform _owner;

        /// <param name="context">Optional wider bounds (the whole machine). Panels prefer to sit beside the context so they never hide any of it.</param>
        public BoundsAnchor(Func<Bounds?> provider, Transform owner, string label = null, Func<Bounds?> context = null)
        {
            _provider = provider;
            _context = context;
            _owner = owner;
            Label = label ?? (owner != null ? owner.name : string.Empty);
        }

        public bool TryGetContextBounds(out Bounds bounds)
        {
            bounds = default;
            if (_context == null || !IsAlive) return false;
            Bounds? b = _context();
            if (!b.HasValue) return false;
            bounds = b.Value;
            return true;
        }

        public override Transform Space => _owner;
        public override bool IsAlive => _owner != null && _owner.gameObject.activeInHierarchy && _provider != null;

        public override bool TryGetBounds(out Bounds bounds)
        {
            bounds = default;
            if (!IsAlive) return false;
            Bounds? b = _provider();
            if (!b.HasValue) return false;
            bounds = b.Value;
            return true;
        }
    }

    /// <summary>Anchor on a transform; bounds = its renderers (or a small box at its position).</summary>
    public sealed class TransformAnchor : SpatialAnchor
    {
        private readonly Transform _target;

        public TransformAnchor(Transform target, string label = null)
        {
            _target = target;
            Label = label ?? (target != null ? target.name : string.Empty);
        }

        public override Transform Space => _target;
        public override bool IsAlive => _target != null && _target.gameObject.activeInHierarchy;

        public override bool TryGetBounds(out Bounds bounds)
        {
            bounds = default;
            if (!IsAlive) return false;
            bool any = false;
            foreach (var r in _target.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r is LineRenderer || r.GetComponentInParent<Indicator>() != null) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            if (!any) bounds = new Bounds(_target.position, Vector3.one * 0.05f);
            return true;
        }
    }

    /// <summary>A fixed world point (AR raycast hit, spot that is not a modelled part).</summary>
    public sealed class PointAnchor : SpatialAnchor
    {
        private readonly Vector3 _point;
        private readonly float _size;

        public PointAnchor(Vector3 point, float size = 0.05f, string label = "point")
        {
            _point = point;
            _size = size;
            Label = label;
        }

        public override bool IsAlive => true;

        public override bool TryGetBounds(out Bounds bounds)
        {
            bounds = new Bounds(_point, Vector3.one * _size);
            return true;
        }
    }
}
