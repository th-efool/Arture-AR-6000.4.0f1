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
        private const float MaxYaw = 58f, MinPitch = -40f, MaxPitch = 26f; // inside a Quest's ~110° horizontal field of view
        private const float ReadingPitch = -8f;
        private const float ComfortYaw = 35f; // panel centre beyond this = turning the head to read: avoid for anchored cards

        private readonly SpatialPresenter _presenter;
        private readonly List<ARect> _occupied = new List<ARect>();
        private readonly List<ARect> _work = new List<ARect>(); // the machine(s) being worked on: panels keep clear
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
            _work.Clear();
            foreach (var i in _presenter.Active)
                if (i != null && i.Anchor is BoundsAnchor ba && ba.IsAlive && ba.TryGetContextBounds(out var cb))
                {
                    var r = BoundsAngles(cb, eye);
                    if (r.Valid && !_work.Exists(w => Mathf.Approximately(w.YMin, r.YMin) && Mathf.Approximately(w.PMin, r.PMin))) _work.Add(r);
                }

            // Many panels: shrink them all a little (never below 0.75 so body text stays above the 13 dmm floor) so they fit the view.
            float needed = 0f;
            foreach (var panel in _panels)
            {
                if (panel.UserPlaced && panel.Placed) continue;
                Vector2 sz = panel.SizeUnits;
                if (sz.x < 1f) { SpatialStyle.ForceLayout(panel.Root); sz = panel.SizeUnits; }
                float k = panel.LocalScale * panel.Presenter.GlobalScale;
                needed += (Mathf.Atan(sz.x * k / 1000f) * Mathf.Rad2Deg + GapDeg) * (Mathf.Atan(sz.y * k / 1000f) * Mathf.Rad2Deg + GapDeg);
            }
            float viewArea = 2f * MaxYaw * 0.85f * (MaxPitch - MinPitch) * 0.8f;
            foreach (var w in _work) viewArea -= Mathf.Max(0f, (w.YMax - w.YMin + 6f) * (w.PMax - w.PMin + 6f));
            float fit = needed > 1f ? Mathf.Clamp(Mathf.Sqrt(Mathf.Max(viewArea, 400f) / needed), 0.75f, 1f) : 1f;
            foreach (var panel in _panels)
                panel.FitScale = (panel.UserPlaced && panel.Placed) ? 1f : fit;

            float now = Time.realtimeSinceStartup;
            float smoothing = dt >= 1f ? 1f : 1f - Mathf.Exp(-10f * dt);

            foreach (var panel in _panels)
            {
                Vector2 size = panel.SizeUnits;
                if (size.x < 1f) { SpatialStyle.ForceLayout(panel.Root); size = panel.SizeUnits; }
                // Canvases are in dmm, so half-angles do not depend on distance (only on the user's size choice).
                float k = panel.EffectiveScale;
                float halfW = Mathf.Atan(size.x * k / 2000f) * Mathf.Rad2Deg;
                float halfH = Mathf.Atan(size.y * k / 2000f) * Mathf.Rad2Deg;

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
                    if (chosen < 0) chosen = LeastOverlap(halfW, halfH);
                    panel.Slot = chosen;
                    panel.SlotInvalidSince = -1f;
                }

                var cand = _candidates[chosen];
                _occupied.Add(ARect.Around(cand.Yaw, cand.Pitch, halfW, halfH));

                Vector3 dir = Quaternion.Euler(-cand.Pitch, _frameYaw + cand.Yaw, 0f) * Vector3.forward;
                Vector3 pos = eye + dir * cand.Distance;
                // Face the eye (yaw and pitch) with world-up kept: no roll, readable when it sits below eye level.
                Vector3 look = pos - eye;
                Quaternion rot = look.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(look.normalized, Vector3.up) : Quaternion.identity;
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
                // Beside the whole machine first (the panel never hides any of it), then beside the part. On large machines
                // (lathes, conveyors) "beside the machine" can be at the edge of vision: only use it within a comfortable glance.
                float right = contextRect.YMax + gap + halfW, left = contextRect.YMin - gap - halfW;
                if (Mathf.Abs(right) <= ComfortYaw) Add(right, Mathf.Clamp(contextRect.CenterPitch, -20f, 5f), d);
                if (Mathf.Abs(left) <= ComfortYaw) Add(left, Mathf.Clamp(contextRect.CenterPitch, -20f, 5f), d);
                Add(anchorRect.YMax + gap + halfW, pitch, d);
                Add(anchorRect.YMin - gap - halfW, pitch, d);
                Add(anchorRect.CenterYaw, Mathf.Min(anchorRect.PMax + gap + halfH, MaxPitch), d);
                Add(anchorRect.CenterYaw, Mathf.Max(anchorRect.PMin - gap - halfH, MinPitch), d);
            }

            if (intent == PlacementIntent.Peripheral)
            {
                float d = SpatialStyle.SurfaceDistance;
                // Right side first (the procedure panel lives on the left, -24°) unless the worker prefers the left.
                float side = WorkerPreferenceStore.Current.panelSide == "left" ? -1f : 1f;
                Add(side * (14f + halfW), -6f, d);
                Add(side * (14f + halfW * 3f + gap), -6f, d);
                Add(-side * (30f + halfW), -6f, d);
                Add(0f, -22f, d);
            }

            // Reading grid (also the fallback for everything): rows above / at / below the reading line, columns outward
            // from the centre, nearest slots first, so any number of panels find a free spot.
            float rd = SpatialStyle.ReadingDistance;
            float colStep = halfW * 2f + gap, rowStep = halfH * 2f + gap;
            var grid = new List<Candidate>();
            for (int row = -2; row <= 2; row++)
            for (int col = -3; col <= 3; col++)
                grid.Add(new Candidate { Yaw = col * colStep, Pitch = ReadingPitch - row * rowStep, Distance = Mathf.Max(0.85f, rd) });
            grid.Sort((a, b) => (Mathf.Abs(a.Yaw) + Mathf.Abs(a.Pitch - ReadingPitch) * 0.6f).CompareTo(Mathf.Abs(b.Yaw) + Mathf.Abs(b.Pitch - ReadingPitch) * 0.6f));
            _candidates.AddRange(grid);
        }

        private void Add(float yaw, float pitch, float distance) =>
            _candidates.Add(new Candidate { Yaw = yaw, Pitch = pitch, Distance = Mathf.Max(0.85f, distance) });

        private bool IsValid(Candidate c, float halfW, float halfH, bool anchored, ARect anchorRect)
        {
            var r = ARect.Around(c.Yaw, c.Pitch, halfW, halfH);
            if (r.YMin < -MaxYaw || r.YMax > MaxYaw || r.PMin < MinPitch - 10f || r.PMax > MaxPitch + 8f) return false;
            if (anchored && r.Overlaps(anchorRect, GapDeg)) return false;
            foreach (var w in _work)
                if (r.Overlaps(w, GapDeg * 0.5f)) return false;
            foreach (var o in _occupied)
                if (r.Overlaps(o, GapDeg)) return false;
            return true;
        }

        /// <summary>Nothing fits: take the candidate that covers the least of other panels and the work.</summary>
        private int LeastOverlap(float halfW, float halfH)
        {
            int best = 0;
            float bestScore = float.MaxValue;
            for (int c = 0; c < _candidates.Count; c++)
            {
                var r = ARect.Around(_candidates[c].Yaw, _candidates[c].Pitch, halfW, halfH);
                // A panel outside the field of view is worse than one that overlaps: only consider on-screen slots.
                if (r.YMin < -MaxYaw || r.YMax > MaxYaw || r.PMin < MinPitch - 10f || r.PMax > MaxPitch + 8f) continue;
                float score = Mathf.Abs(_candidates[c].Yaw) * 0.05f; // mild preference for central slots
                foreach (var o in _occupied) score += OverlapArea(r, o) * 3f; // panels on panels is worst
                foreach (var w in _work) score += OverlapArea(r, w);
                if (score < bestScore) { bestScore = score; best = c; }
            }
            if (bestScore == float.MaxValue)
            {
                // No slot is fully on screen: take the one closest to the view centre rather than an arbitrary (maybe invisible) one.
                float nearest = float.MaxValue;
                for (int c = 0; c < _candidates.Count; c++)
                {
                    float d = Mathf.Abs(_candidates[c].Yaw) + Mathf.Abs(_candidates[c].Pitch - ReadingPitch);
                    if (d < nearest) { nearest = d; best = c; }
                }
            }
            return best;
        }

        private static float OverlapArea(ARect a, ARect b)
        {
            float w = Mathf.Min(a.YMax, b.YMax) - Mathf.Max(a.YMin, b.YMin);
            float h = Mathf.Min(a.PMax, b.PMax) - Mathf.Max(a.PMin, b.PMin);
            return w > 0f && h > 0f ? w * h : 0f;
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
                Camera regionCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                foreach (var c in _corners)
                {
                    Vector2 screen = RectTransformUtility.WorldToScreenPoint(regionCam, c);
                    if (RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screen, _presenter.OverlayEventCamera, out var local)) top = Mathf.Max(top, local.y);
                }
                // Reserved regions in the lower half (procedure dock / sheet) push the bottom band up.
                if (top > float.MinValue && top < area.center.y + area.height * 0.25f) bottomY = Mathf.Max(bottomY, top + margin);
            }

            float smoothing = dt >= 1f ? 1f : 1f - Mathf.Exp(-12f * dt);
            Rect work = ProjectWork(cam, safe);

            // ---- pass 1: which band each card goes to (nominal size), and how tall each band wants to be
            var auto = new List<PanelIndicator>();
            var bandOf = new Dictionary<PanelIndicator, bool>(); // true = bottom band
            var natural = new Dictionary<PanelIndicator, Vector2>();
            float topNeed = 0f, bottomNeed = 0f;
            foreach (var panel in _panels)
            {
                var root = panel.Root;
                root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
                root.pivot = new Vector2(0.5f, 1f);
                if (root.rect.height < 1f) SpatialStyle.ForceLayout(root);
                if (panel.UserPlaced && panel.Placed) continue;

                float w = root.rect.width * panel.EffectiveScale, h = root.rect.height * panel.EffectiveScale;
                natural[panel] = new Vector2(w, h);
                bool hasTarget = TryProjectAnchor(panel, cam, safe, out Vector2 targetLocal);
                bool surface = panel.Kind == IndicatorKind.Media || panel.Kind == IndicatorKind.Web;
                bool bottom;
                if (surface) bottom = true;
                else
                {
                    // Whichever band hides less of the machine, never the card's own target.
                    var top = new Rect(-w * 0.5f, topY - topNeed - h, w, h);
                    var low = new Rect(-w * 0.5f, bottomY + bottomNeed, w, h);
                    float topScore = ScreenOverlap(top, work) + (hasTarget && top.Contains(targetLocal) ? 1e9f : 0f);
                    float lowScore = ScreenOverlap(low, work) * 1.05f + (hasTarget && low.Contains(targetLocal) ? 1e9f : 0f);
                    bottom = lowScore < topScore;
                }
                bandOf[panel] = bottom;
                auto.Add(panel);
                if (bottom) bottomNeed += h + margin; else topNeed += h + margin;
            }

            // ---- pass 2: one common scale so both bands fit between the reserved regions, then place
            float room = Mathf.Max(200f, topY - bottomY);
            float fit = Mathf.Clamp((room - margin) / Mathf.Max(1f, topNeed + bottomNeed), 0.5f, 1f);
            float cursorTop = topY;
            float cursorBottom = bottomY;
            foreach (var panel in auto)
            {
                var root = panel.Root;
                float s = panel.EffectiveScale * fit;
                if (!Mathf.Approximately(root.localScale.x, s)) root.localScale = Vector3.one * s;
                float h = natural[panel].y * fit;
                Vector2 pos;
                if (bandOf[panel]) { pos = new Vector2(0f, cursorBottom + h); cursorBottom += h + margin; }
                else { pos = new Vector2(0f, cursorTop); cursorTop -= h + margin; }

                if (!panel.Placed || smoothing >= 1f) { root.anchoredPosition = pos; panel.Placed = true; }
                else root.anchoredPosition = Vector2.Lerp(root.anchoredPosition, pos, smoothing);
                panel.TargetScreen = pos;
            }

            foreach (var panel in _panels)
            {
                bool hasTarget = TryProjectAnchor(panel, cam, safe, out Vector2 targetLocal);
                UpdateLeaderPhone(panel, hasTarget, targetLocal);
            }
        }

        /// <summary>Screen rect (safe-area local) covering every machine an indicator refers to; empty when none.</summary>
        private Rect ProjectWork(Camera cam, RectTransform safe)
        {
            bool any = false;
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (var i in _presenter.Active)
            {
                if (i == null || !(i.Anchor is BoundsAnchor ba) || !ba.IsAlive || !ba.TryGetContextBounds(out var b)) continue;
                Vector3 c = b.center, e = b.extents;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 p = c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z);
                    Vector3 sp = cam.WorldToScreenPoint(p);
                    if (sp.z <= 0f) continue;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, sp, _presenter.OverlayEventCamera, out var l)) continue;
                    xMin = Mathf.Min(xMin, l.x); xMax = Mathf.Max(xMax, l.x);
                    yMin = Mathf.Min(yMin, l.y); yMax = Mathf.Max(yMax, l.y);
                    any = true;
                }
            }
            return any ? Rect.MinMaxRect(xMin, yMin, xMax, yMax) : Rect.zero;
        }

        private static float ScreenOverlap(Rect a, Rect b)
        {
            if (b.width <= 0f || b.height <= 0f) return 0f;
            float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            float h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return w > 0f && h > 0f ? w * h : 0f;
        }

        private bool TryProjectAnchor(PanelIndicator panel, Camera cam, RectTransform safe, out Vector2 local)
        {
            local = default;
            if (panel.Anchor == null || !panel.Anchor.IsAlive || !panel.Anchor.TryGetFacingPoint(cam.transform.position, out var p, out _)) return false;
            Vector3 sp = cam.WorldToScreenPoint(p);
            if (sp.z <= 0f) return false;
            if (sp.x < 0f || sp.y < 0f || sp.x > cam.pixelWidth || sp.y > cam.pixelHeight) return false;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, sp, _presenter.OverlayEventCamera, out local);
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
            float h = root.rect.height * root.localScale.y, hw = root.rect.width * root.localScale.x * 0.5f;
            // Exit from the card's bottom edge (or top edge when the target is above the card).
            bool below = target.y < topCenter.y - h;
            float y = below ? topCenter.y - h : topCenter.y;
            float x = Mathf.Clamp(target.x, topCenter.x - hw + 40f, topCenter.x + hw - 40f);
            if (!below && target.y < topCenter.y) { panel.Leader.SetVisible(false); return; } // target behind the card
            panel.Leader.UpdateScreen(new Vector2(x, y), target, SpatialStyle.ToneColor(panel.Tone));
        }
    }
}
