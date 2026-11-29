using System.Collections.Generic;
using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// Decides where every panel goes, every frame.
    /// <para><b>Headset</b> (angles in degrees, relative to a lazily-following reading frame):
    /// candidate slots per panel (beside the machine, beside the part, reading arc, side arc); the first slot that does
    /// not overlap a higher-priority panel, a reserved region (procedure panel, debug console) or the part itself wins.
    /// A slot is kept until it has been invalid for 0.4 s, so panels do not jump. Panels sit 1.0–1.35 m away (never
    /// under 0.85 m), pitch 0..-15°, are yaw-billboarded, and keep their angular size (dmm canvases).</para>
    /// <para><b>Phone</b>: text cards stack in the top band; a card that would cover its own target moves to the
    /// bottom band; media/web cards stack above the procedure dock. Leader lines join cards to their targets.</para>
    /// User-placed panels are never moved.
    /// </summary>
    public sealed class SpatialLayoutSolver
    {
        private struct ARect
        {
            public float YMin, YMax, PMin, PMax;
            public bool Valid;

            public static ARect Around(float yaw, float pitch, float halfW, float halfH) =>
                new ARect { YMin = yaw - halfW, YMax = yaw + halfW, PMin = pitch - halfH, PMax = pitch + halfH, Valid = true };

            public bool Overlaps(ARect o, float gap) =>
                Valid && o.Valid && YMin - gap < o.YMax && YMax + gap > o.YMin && PMin - gap < o.PMax && PMax + gap > o.PMin;

            public float CenterYaw => (YMin + YMax) * 0.5f;
            public float CenterPitch => (PMin + PMax) * 0.5f;
        }

        private struct Candidate
        {
            public float Yaw, Pitch, Distance;
        }

        private const float GapDeg = 2f;
        private const float FollowDeadZoneDeg = 15f;   // lazy-follow dead zone for unanchored panels
        private const float FollowMoveMeters = 0.5f;
        private const float KeepInvalidSlotSeconds = 0.4f;
        private const float MaxYaw = 55f, MinPitch = -35f, MaxPitch = 12f;
        private const float ReadingPitch = -8f;

        private readonly SpatialPresenter _presenter;
        private readonly List<ARect> _occupied = new List<ARect>();
        private readonly List<Candidate> _candidates = new List<Candidate>();
        private readonly List<PanelIndicator> _panels = new List<PanelIndicator>();
        private readonly Vector3[] _corners = new Vector3[4];

        private bool _frameInit;
        private float _frameYaw, _targetFrameYaw;
        private Vector3 _framePos;

        public SpatialLayoutSolver(SpatialPresenter presenter)
        {
            _presenter = presenter;
        }

        /// <summary>Places a freshly built indicator immediately (no smoothing) so it never appears at the origin.</summary>
        public void PlaceNow(Indicator indicator, Camera cam)
        {
            if (indicator is PanelIndicator panel)
            {
                SpatialStyle.ForceLayout(panel.Root);
                panel.Placed = false;
                var list = new List<Indicator>(_presenter.Active) { };
                if (!list.Contains(indicator)) list.Add(indicator);
                Solve(list, cam, 1f);
            }
            else if (cam != null)
            {
                indicator.Tick(cam, 0f);
            }
        }

        public void Solve(List<Indicator> indicators, Camera cam, float dt)
        {
            if (cam == null) return;
            _panels.Clear();
            foreach (var i in indicators)
                if (i is PanelIndicator p && p != null && p.Root != null) _panels.Add(p);
            if (_panels.Count == 0) return;

            // Highest priority first; older first among equals (a newer panel does not push an older one away).
            _panels.Sort((a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : a.ShownAt.CompareTo(b.ShownAt));

            if (_presenter.Medium == SpatialMedium.Headset) SolveHeadset(cam, dt);
            else SolvePhone(cam, dt);
        }

        // ================================================================== headset

        private void SolveHeadset(Camera cam, float dt)
        {
            Transform head = cam.transform;
            Vector3 eye = head.position;
            float headYaw = head.eulerAngles.y;

            if (!_frameInit) { _frameYaw = _targetFrameYaw = headYaw; _framePos = eye; _frameInit = true; }
            if (Mathf.Abs(Mathf.DeltaAngle(_targetFrameYaw, headYaw)) > FollowDeadZoneDeg || Vector3.Distance(_framePos, eye) > FollowMoveMeters)
            {
                _targetFrameYaw = headYaw;
                _framePos = eye;
            }
            float follow = dt >= 1f ? 1f : 1f - Mathf.Exp(-4f * dt);
            _frameYaw = Mathf.LerpAngle(_frameYaw, _targetFrameYaw, follow);

            _occupied.Clear();
            foreach (var region in SpatialPresenter.Reserved)
            {
                var r = WorldRectAngles(region, eye);
                if (r.Valid) _occupied.Add(r);
            }

            float now = Time.realtimeSinceStartup;
            float smoothing = dt >= 1f ? 1f : 1f - Mathf.Exp(-10f * dt);

            foreach (var panel in _panels)
            {
                Vector2 size = panel.SizeUnits;
                if (size.x < 1f) { SpatialStyle.ForceLayout(panel.Root); size = panel.SizeUnits; }
                // Canvases are in dmm, so half-angles do not depend on distance.
                float halfW = Mathf.Atan(size.x / 2000f) * Mathf.Rad2Deg;
                float halfH = Mathf.Atan(size.y / 2000f) * Mathf.Rad2Deg;

                if (panel.UserPlaced && panel.Placed)
                {
                    var placed = WorldRectAngles(panel.Root, eye);
                    if (placed.Valid) _occupied.Add(placed);
                    UpdateLeaderHeadset(panel, eye);
                    continue;
                }

                ARect anchorRect = default, contextRect = default;
                float anchorDistance = SpatialStyle.ReadingDistance;
                bool anchored = panel.Anchor != null && panel.Anchor.IsAlive && TryAnchorRects(panel.Anchor, eye, out anchorRect, out contextRect, out anchorDistance);
                BuildHeadsetCandidates(panel, anchored, anchorRect, contextRect, anchorDistance, halfW, halfH);

                int chosen = -1;
                if (panel.Slot >= 0 && panel.Slot < _candidates.Count)
                {
                    if (IsValid(_candidates[panel.Slot], halfW, halfH, anchored, anchorRect))
                    {
                        chosen = panel.Slot;
                        panel.SlotInvalidSince = -1f;
                    }
                    else
                    {
                        if (panel.SlotInvalidSince < 0f) panel.SlotInvalidSince = now;
                        if (now - panel.SlotInvalidSince < KeepInvalidSlotSeconds && panel.Placed) chosen = panel.Slot;
                    }
                }
                if (chosen < 0)
                {
                    for (int c = 0; c < _candidates.Count; c++)
                        if (IsValid(_candidates[c], halfW, halfH, anchored, anchorRect)) { chosen = c; break; }
                    if (chosen < 0) chosen = 0;
                    panel.Slot = chosen;
                    panel.SlotInvalidSince = -1f;
                }

                var cand = _candidates[chosen];
                _occupied.Add(ARect.Around(cand.Yaw, cand.Pitch, halfW, halfH));

                Vector3 dir = Quaternion.Euler(-cand.Pitch, _frameYaw + cand.Yaw, 0f) * Vector3.forward;
                Vector3 pos = eye + dir * cand.Distance;
                Vector3 flat = Vector3.ProjectOnPlane(pos - eye, Vector3.up);
                Quaternion rot = flat.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : Quaternion.identity;
                panel.ApplyHeadsetPose(pos, rot, cand.Distance, smoothing);
                if (panel.WorldCanvas != null && panel.WorldCanvas.worldCamera != cam) panel.WorldCanvas.worldCamera = cam;
                UpdateLeaderHeadset(panel, eye);
            }
        }

        private void BuildHeadsetCandidates(PanelIndicator panel, bool anchored, ARect anchorRect, ARect contextRect, float anchorDistance, float halfW, float halfH)
        {
            _candidates.Clear();
            var intent = panel.Intent;
            if (intent == PlacementIntent.Auto)
                intent = panel.Kind == IndicatorKind.Media || panel.Kind == IndicatorKind.Web ? PlacementIntent.Peripheral
                    : anchored ? PlacementIntent.NearTarget : PlacementIntent.Reading;

            float gap = GapDeg * 1.5f;
            if (intent == PlacementIntent.NearTarget && anchored)
            {
                float d = Mathf.Clamp(anchorDistance, SpatialStyle.MinReadingDistance, SpatialStyle.MaxReadingDistance);
                float pitch = Mathf.Clamp(anchorRect.CenterPitch, -20f, 5f);
                // Beside the whole machine first (the panel never hides any of it), then beside the part.
                Add(contextRect.YMax + gap + halfW, Mathf.Clamp(contextRect.CenterPitch, -20f, 5f), d);
                Add(contextRect.YMin - gap - halfW, Mathf.Clamp(contextRect.CenterPitch, -20f, 5f), d);
                Add(anchorRect.YMax + gap + halfW, pitch, d);
                Add(anchorRect.YMin - gap - halfW, pitch, d);
                Add(anchorRect.CenterYaw, Mathf.Min(anchorRect.PMax + gap + halfH, MaxPitch), d);
                Add(anchorRect.CenterYaw, Mathf.Max(anchorRect.PMin - gap - halfH, MinPitch), d);
            }

            if (intent == PlacementIntent.Peripheral)
            {
                float d = SpatialStyle.SurfaceDistance;
                // Right side first: the procedure panel lives on the left (-24 deg).
                Add(36f + halfW * 0.5f, -6f, d);
                Add(36f + halfW * 0.5f + halfW * 2f + gap, -6f, d);
                Add(-40f - halfW * 0.5f, -6f, d);
                Add(0f, -22f, d);
            }

            // Reading arc (also the fallback for everything).
            float rd = SpatialStyle.ReadingDistance;
            Add(0f, ReadingPitch, rd);
            Add(halfW * 2f + gap, ReadingPitch, rd);
            Add(-(halfW * 2f + gap), ReadingPitch, rd);
            Add(0f, ReadingPitch - halfH * 2f - gap, rd);
            Add(halfW * 2f + gap, ReadingPitch - halfH * 2f - gap, rd);
        }

        private void Add(float yaw, float pitch, float distance) =>
            _candidates.Add(new Candidate { Yaw = yaw, Pitch = pitch, Distance = Mathf.Max(0.85f, distance) });

        private bool IsValid(Candidate c, float halfW, float halfH, bool anchored, ARect anchorRect)
        {
            var r = ARect.Around(c.Yaw, c.Pitch, halfW, halfH);
            if (r.YMin < -MaxYaw || r.YMax > MaxYaw || r.PMin < MinPitch - 10f || r.PMax > MaxPitch + 8f) return false;
            if (anchored && r.Overlaps(anchorRect, GapDeg)) return false;
            foreach (var o in _occupied)
                if (r.Overlaps(o, GapDeg)) return false;
            return true;
        }

        /// <summary>Angular rects (relative to the reading frame) of the anchor and its wider context (whole machine).</summary>
        private bool TryAnchorRects(SpatialAnchor anchor, Vector3 eye, out ARect part, out ARect context, out float distance)
        {
            part = context = default;
            distance = SpatialStyle.ReadingDistance;
            if (!anchor.TryGetBounds(out var b)) return false;
            part = BoundsAngles(b, eye);
            distance = Vector3.Distance(eye, b.ClosestPoint(eye));
            context = anchor is BoundsAnchor ba && ba.TryGetContextBounds(out var cb) ? BoundsAngles(cb, eye) : part;
            return part.Valid;
        }

        private ARect BoundsAngles(Bounds b, Vector3 eye)
        {
            var r = new ARect { YMin = float.MaxValue, YMax = float.MinValue, PMin = float.MaxValue, PMax = float.MinValue };
            Vector3 c = b.center, e = b.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Accumulate(ref r, p, eye);
            }
            r.Valid = r.YMin <= r.YMax;
            return r;
        }

        private ARect WorldRectAngles(RectTransform rt, Vector3 eye)
        {
            var r = new ARect { YMin = float.MaxValue, YMax = float.MinValue, PMin = float.MaxValue, PMax = float.MinValue };
            var canvas = rt.GetComponentInParent<Canvas>();
            if (canvas == null || canvas.renderMode != RenderMode.WorldSpace) return default;
            rt.GetWorldCorners(_corners);
            foreach (var p in _corners) Accumulate(ref r, p, eye);
            r.Valid = r.YMin <= r.YMax;
            return r;
        }

        private void Accumulate(ref ARect r, Vector3 p, Vector3 eye)
        {
            Vector3 d = p - eye;
            if (d.sqrMagnitude < 1e-6f) return;
            float yaw = Mathf.DeltaAngle(_frameYaw, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            float pitch = Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            r.YMin = Mathf.Min(r.YMin, yaw); r.YMax = Mathf.Max(r.YMax, yaw);
            r.PMin = Mathf.Min(r.PMin, pitch); r.PMax = Mathf.Max(r.PMax, pitch);
        }

        private void UpdateLeaderHeadset(PanelIndicator panel, Vector3 eye)
        {
            bool want = panel.Anchor != null && panel.Anchor.IsAlive && panel.Kind != IndicatorKind.Media && panel.Kind != IndicatorKind.Web;
            if (!want || !panel.Anchor.TryGetFacingPoint(eye, out var target, out _))
            {
                if (panel.Leader != null) panel.Leader.SetVisible(false);
                return;
            }
            if (panel.Leader == null) panel.Leader = LeaderLine.CreateWorld(_presenter.WorldRoot);

            // Exit point = card edge point nearest to the target (in the canvas plane).
            Vector3 local = panel.Root.InverseTransformPoint(target);
            Rect rect = panel.Card != null ? panel.Card.rect : panel.Root.rect;
            Vector3 cardOffset = panel.Card != null ? panel.Root.InverseTransformPoint(panel.Card.TransformPoint(rect.center)) : Vector3.zero;
            float hw = rect.width * 0.5f, hh = rect.height * 0.5f;
            Vector2 rel = new Vector2(local.x - cardOffset.x, local.y - cardOffset.y);
            Vector2 exit;
            if (Mathf.Abs(rel.x) / Mathf.Max(1f, hw) >= Mathf.Abs(rel.y) / Mathf.Max(1f, hh))
                exit = new Vector2(Mathf.Sign(rel.x) * hw, Mathf.Clamp(rel.y, -hh + 30f, hh - 30f));
            else
                exit = new Vector2(Mathf.Clamp(rel.x, -hw + 30f, hw - 30f), Mathf.Sign(rel.y) * hh);
            Vector3 from = panel.Root.TransformPoint(new Vector3(exit.x + cardOffset.x, exit.y + cardOffset.y, 0f));
            panel.Leader.UpdateWorld(from, target, eye, SpatialStyle.ToneColor(panel.Tone));
        }

        // ================================================================== phone

        private void SolvePhone(Camera cam, float dt)
        {
            RectTransform safe = _presenter.OverlaySafeArea;
            if (safe == null) return;
            Rect area = safe.rect;
            const float margin = 28f;
            float topY = area.yMax - 150f;      // below the debug pill
            float bottomY = area.yMin + margin;

            foreach (var region in SpatialPresenter.Reserved)
            {
                var canvas = region.GetComponentInParent<Canvas>();
                if (canvas == null || canvas.renderMode == RenderMode.WorldSpace) continue;
                region.GetWorldCorners(_corners);
                float top = float.MinValue;
                foreach (var c in _corners)
                {
                    Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, c);
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screen, null, out var local)) top = Mathf.Max(top, local.y);
                }
                // Reserved regions in the lower half (procedure dock / sheet) push the bottom band up.
                if (top > float.MinValue && top < area.center.y + area.height * 0.25f) bottomY = Mathf.Max(bottomY, top + margin);
            }

            float smoothing = dt >= 1f ? 1f : 1f - Mathf.Exp(-12f * dt);
            float cursorTop = topY;
            float cursorBottom = bottomY;

            foreach (var panel in _panels)
            {
                var root = panel.Root;
                root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
                root.pivot = new Vector2(0.5f, 1f);
                if (root.rect.height < 1f) SpatialStyle.ForceLayout(root);
                float h = root.rect.height;

                bool hasTarget = TryProjectAnchor(panel, cam, safe, out Vector2 targetLocal);

                if (panel.UserPlaced && panel.Placed)
                {
                    UpdateLeaderPhone(panel, hasTarget, targetLocal);
                    continue;
                }

                bool surface = panel.Kind == IndicatorKind.Media || panel.Kind == IndicatorKind.Web;
                Vector2 pos;
                if (!surface)
                {
                    pos = new Vector2(0f, cursorTop);
                    // Never cover the thing the card is about: drop to the bottom band instead.
                    bool covers = hasTarget && targetLocal.y <= pos.y && targetLocal.y >= pos.y - h && Mathf.Abs(targetLocal.x) <= root.rect.width * 0.5f;
                    if (covers)
                    {
                        pos = new Vector2(0f, cursorBottom + h);
                        cursorBottom += h + margin;
                    }
                    else cursorTop -= h + margin;
                }
                else
                {
                    pos = new Vector2(0f, cursorBottom + h);
                    cursorBottom += h + margin;
                }

                if (!panel.Placed || smoothing >= 1f) { root.anchoredPosition = pos; panel.Placed = true; }
                else root.anchoredPosition = Vector2.Lerp(root.anchoredPosition, pos, smoothing);
                panel.TargetScreen = pos;
                UpdateLeaderPhone(panel, hasTarget, targetLocal);
            }
        }

        private bool TryProjectAnchor(PanelIndicator panel, Camera cam, RectTransform safe, out Vector2 local)
        {
            local = default;
            if (panel.Anchor == null || !panel.Anchor.IsAlive || !panel.Anchor.TryGetFacingPoint(cam.transform.position, out var p, out _)) return false;
            Vector3 sp = cam.WorldToScreenPoint(p);
            if (sp.z <= 0f) return false;
            if (sp.x < 0f || sp.y < 0f || sp.x > Screen.width || sp.y > Screen.height) return false;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, sp, null, out local);
        }

        private void UpdateLeaderPhone(PanelIndicator panel, bool hasTarget, Vector2 target)
        {
            bool want = hasTarget && panel.Kind != IndicatorKind.Media && panel.Kind != IndicatorKind.Web;
            if (!want)
            {
                if (panel.Leader != null) panel.Leader.SetVisible(false);
                return;
            }
            if (panel.Leader == null) panel.Leader = LeaderLine.CreateScreen(_presenter.OverlaySafeArea);
            var root = panel.Root;
            Vector2 topCenter = root.anchoredPosition;
            float h = root.rect.height, hw = root.rect.width * 0.5f;
            // Exit from the card's bottom edge (or top edge when the target is above the card).
            bool below = target.y < topCenter.y - h;
            float y = below ? topCenter.y - h : topCenter.y;
            float x = Mathf.Clamp(target.x, topCenter.x - hw + 40f, topCenter.x + hw - 40f);
            if (!below && target.y < topCenter.y) { panel.Leader.SetVisible(false); return; } // target behind the card
            panel.Leader.UpdateScreen(new Vector2(x, y), target, SpatialStyle.ToneColor(panel.Tone));
        }
    }
}
