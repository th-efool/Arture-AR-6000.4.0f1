using Arture.Procedures;
using UnityEngine;
using UnityEngine.UI;

namespace Arture.Spatial
{
    /// <summary>
    /// Line from a panel to the exact point it talks about, ending in a dot (idiot-xr-ui: 1.6 dmm line, 6 dmm dot).
    /// Headset: world LineRenderer, width scaled with distance so it keeps its angular size.
    /// Phone: a UI line on the overlay canvas between the card edge and the projected anchor point.
    /// </summary>
    public sealed class LeaderLine
    {
        private readonly GameObject _root;
        private readonly LineRenderer _line;
        private readonly Transform _dot;
        private readonly MaterialPropertyBlock _mpb;
        private readonly RectTransform _uiLine;
        private readonly RectTransform _uiDot;
        private readonly Image _uiLineImage, _uiDotImage;

        public static LeaderLine CreateWorld(Transform parent)
        {
            return new LeaderLine(parent, true);
        }

        public static LeaderLine CreateScreen(RectTransform parent)
        {
            return new LeaderLine(parent, false);
        }

        private LeaderLine(Transform parent, bool world)
        {
            _root = new GameObject("Leader");
            _root.transform.SetParent(parent, false);
            if (world)
            {
                _line = _root.AddComponent<LineRenderer>();
                _line.useWorldSpace = true;
                _line.positionCount = 2;
                _line.numCapVertices = 4;
                _line.sharedMaterial = SpatialStyle.SymbolMaterial;
                _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _line.receiveShadows = false;
                var dotGo = new GameObject("Dot", typeof(MeshFilter), typeof(MeshRenderer));
                dotGo.transform.SetParent(_root.transform, false);
                dotGo.GetComponent<MeshFilter>().sharedMesh = SymbolMeshes.Dot();
                var mr = dotGo.GetComponent<MeshRenderer>();
                mr.sharedMaterial = SpatialStyle.SymbolMaterial;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _dot = dotGo.transform;
                _mpb = new MaterialPropertyBlock();
            }
            else
            {
                _root.layer = 5;
                var rt = _root.AddComponent<RectTransform>();
                ArtureUiKit.Stretch(rt);
                _uiLineImage = ArtureUiKit.Image(rt, Color.white, null, "Line");
                _uiLine = _uiLineImage.rectTransform;
                _uiLine.anchorMin = _uiLine.anchorMax = new Vector2(0.5f, 0.5f);
                _uiLine.pivot = new Vector2(0f, 0.5f);
                _uiDotImage = ArtureUiKit.Image(rt, Color.white, ArtureUiSprites.Circle(), "Dot");
                _uiDot = _uiDotImage.rectTransform;
                _uiDot.anchorMin = _uiDot.anchorMax = new Vector2(0.5f, 0.5f);
                _uiDot.sizeDelta = new Vector2(22f, 22f);
                _root.transform.SetAsFirstSibling(); // under the cards
            }
        }

        public void SetVisible(bool visible)
        {
            if (_root != null && _root.activeSelf != visible) _root.SetActive(visible);
        }

        /// <summary>Headset: from a panel edge point to the anchor point; <paramref name="eye"/> drives the width.</summary>
        public void UpdateWorld(Vector3 from, Vector3 to, Vector3 eye, Color color)
        {
            if (_line == null) return;
            SetVisible(true);
            float dTo = Vector3.Distance(eye, to);
            float dFrom = Vector3.Distance(eye, from);
            _line.SetPosition(0, from);
            _line.SetPosition(1, to);
            _line.startWidth = SpatialStyle.DmmToMeters(SpatialStyle.DmmLeaderLine, dFrom);
            _line.endWidth = SpatialStyle.DmmToMeters(SpatialStyle.DmmLeaderLine, dTo);
            var c = new Color(color.r, color.g, color.b, 0.85f);
            _line.startColor = _line.endColor = c;
            _dot.position = to;
            _dot.localScale = Vector3.one * SpatialStyle.DmmToMeters(SpatialStyle.DmmLeaderDot, dTo);
            _mpb.SetColor("_Color", c);
            _dot.GetComponent<MeshRenderer>().SetPropertyBlock(_mpb);
        }

        /// <summary>Phone: points are local positions in the overlay safe-area rect (centre origin).</summary>
        public void UpdateScreen(Vector2 from, Vector2 to, Color color, float width = 4f)
        {
            if (_uiLine == null) return;
            SetVisible(true);
            Vector2 d = to - from;
            _uiLine.anchoredPosition = from;
            _uiLine.sizeDelta = new Vector2(d.magnitude, width);
            _uiLine.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            _uiDot.anchoredPosition = to;
            var c = new Color(color.r, color.g, color.b, 0.9f);
            _uiLineImage.color = c;
            _uiDotImage.color = c;
        }

        public void Dispose()
        {
            if (_root != null) SpatialStyle.DestroySafe(_root);
        }
    }

    /// <summary>
    /// Tells the user where an off-view target is. Phone: a chevron at the screen edge. Headset: a small chevron
    /// low in the field of view (never head-locked text), pointing toward the target.
    /// </summary>
    public sealed class OffscreenCue
    {
        private readonly GameObject _root;
        private readonly RectTransform _ui;
        private readonly ArtureIcon _icon;
        private readonly Transform _world;
        private readonly MeshRenderer _worldRenderer;
        private readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();

        public OffscreenCue(SpatialPresenter presenter)
        {
            if (presenter.Medium == SpatialMedium.Headset)
            {
                _root = new GameObject("OffscreenCue", typeof(MeshFilter), typeof(MeshRenderer));
                _root.transform.SetParent(presenter.WorldRoot, false);
                _root.GetComponent<MeshFilter>().sharedMesh = SymbolMeshes.Chevron();
                _worldRenderer = _root.GetComponent<MeshRenderer>();
                _worldRenderer.sharedMaterial = SpatialStyle.SymbolMaterial;
                _worldRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _world = _root.transform;
            }
            else
            {
                _ui = ArtureUiKit.Rect(presenter.OverlaySafeArea, "OffscreenCue");
                _ui.anchorMin = _ui.anchorMax = new Vector2(0.5f, 0.5f);
                _ui.sizeDelta = new Vector2(96f, 96f);
                var bg = ArtureUiKit.Image(_ui, SpatialStyle.Slate, ArtureUiSprites.Circle(), "Bg");
                ArtureUiKit.Stretch(bg.rectTransform);
                _icon = ArtureUiKit.Icon(_ui, IconKind.ChevronRight, Color.white, 56f);
                _icon.rectTransform.anchorMin = _icon.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                _icon.rectTransform.anchoredPosition = Vector2.zero;
                _root = _ui.gameObject;
            }
            _root.SetActive(false);
        }

        public void Hide()
        {
            if (_root != null && _root.activeSelf) _root.SetActive(false);
        }

        /// <summary>Shows the cue if <paramref name="target"/> is outside the view; returns true when shown.</summary>
        public bool UpdateFor(Camera cam, Vector3 target, Color color, RectTransform safeArea)
        {
            if (_root == null || cam == null) return false;
            Vector3 vp = cam.WorldToViewportPoint(target);
            bool behind = vp.z < 0f;
            bool inside = !behind && vp.x > 0.04f && vp.x < 0.96f && vp.y > 0.04f && vp.y < 0.96f;
            if (inside) { Hide(); return false; }

            Vector3 local = cam.transform.InverseTransformPoint(target);
            Vector2 dir2 = new Vector2(local.x, local.y);
            if (behind && dir2.sqrMagnitude < 1e-4f) dir2 = Vector2.right;
            dir2.Normalize();
            if (!_root.activeSelf) _root.SetActive(true);

            if (_world != null)
            {
                // 22 degrees off the view centre, 0.9 m away, biased low (comfortable glance zone).
                Transform head = cam.transform;
                Vector3 offsetDir = (head.right * dir2.x + head.up * (dir2.y * 0.8f - 0.25f)).normalized;
                Vector3 pos = head.position + Quaternion.AngleAxis(22f, Vector3.Cross(head.forward, offsetDir)) * head.forward * 0.9f;
                _world.position = pos;
                Vector3 pointing = (head.right * dir2.x + head.up * dir2.y).normalized;
                _world.rotation = Quaternion.LookRotation(head.forward, pointing);
                _world.localScale = Vector3.one * 0.03f;
                _mpb.SetColor("_Color", new Color(color.r, color.g, color.b, 0.9f));
                _worldRenderer.SetPropertyBlock(_mpb);
            }
            else if (_ui != null && safeArea != null)
            {
                Rect r = safeArea.rect;
                float margin = 70f;
                float hx = r.width * 0.5f - margin, hy = r.height * 0.5f - margin;
                float t = Mathf.Min(hx / Mathf.Max(1e-4f, Mathf.Abs(dir2.x)), hy / Mathf.Max(1e-4f, Mathf.Abs(dir2.y)));
                _ui.anchoredPosition = dir2 * t + r.center;
                _icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir2.y, dir2.x) * Mathf.Rad2Deg);
                _icon.color = color;
            }
            return true;
        }

        public void Dispose()
        {
            if (_root != null) SpatialStyle.DestroySafe(_root);
        }
    }
}
