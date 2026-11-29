using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

namespace Arture.Spatial
{
    public sealed class SymbolSpec : IndicatorSpec
    {
        public IndicatorKind Kind = IndicatorKind.Arrow;
        public ArrowVariant Arrow = ArrowVariant.Point;
        public SignVariant Sign = SignVariant.Info;
        public HandVariant Hand = HandVariant.Press;
        /// <summary>Viewer-relative direction: left, right, up, down, toward_me, away. Optional.</summary>
        public string Direction;
        /// <summary>Rotate-arrow axis: view (default), machine_x, machine_y, machine_z.</summary>
        public string Axis;
        /// <summary>Short label shown on a slate plate under the symbol (e.g. "Isolate here").</summary>
        public string Label;
        /// <summary>Links only: the second target.</summary>
        public SpatialAnchor To;
        /// <summary>Links only: line, arrow (from → to), flow (animated), both.</summary>
        public LinkStyle LinkStyle = LinkStyle.Arrow;

        public string Describe()
        {
            string v = Kind == IndicatorKind.Arrow ? Arrow.ToString() : Kind == IndicatorKind.Sign ? Sign.ToString()
                : Kind == IndicatorKind.Hand ? Hand.ToString() : Kind == IndicatorKind.Link ? LinkStyle.ToString() : "";
            string where = Kind == IndicatorKind.Link
                ? $" {Anchor?.Label ?? "?"} → {To?.Label ?? "?"}"
                : Anchor != null ? " on " + Anchor.Label : "";
            return $"{Kind.ToString().ToLowerInvariant()} {v}{where}{(string.IsNullOrWhiteSpace(Label) ? "" : " \"" + Label + "\"")}";
        }
    }

    /// <summary>
    /// 3D arrow or sign placed on its target. Keeps a readable angular size (3.5–14° headset, 5–16° phone), animates
    /// the motion it describes, draws faintly through the machine when occluded, and for stop/alert/warning plays an
    /// audio cue plus a controller haptic pulse (danger always gets a second channel).
    /// </summary>
    public class SymbolIndicator : Indicator
    {
        protected SymbolSpec Spec;
        protected Transform Visual;
        protected readonly List<Renderer> Renderers = new List<Renderer>();
        private MaterialPropertyBlock _mpb; // created lazily: Unity forbids it in MonoBehaviour field initializers
        private TextMeshPro _label;
        private Transform _labelRoot;
        private Transform _ring;
        private float _alpha;
        private float _targetAlpha = 1f;
        private float _born;
        private float _spin;
        private bool _destroyWhenFaded;
        private Vector3 _lastPoint, _lastNormal = Vector3.up;
        private bool _hasPoint;

        protected float BaseSize = 0.14f;
        protected float Size { get; private set; }
        protected Vector3 Point => _lastPoint;
        protected Vector3 Normal => _lastNormal;

        public SymbolSpec SymbolSpec => Spec;

        internal void Configure(SymbolSpec spec)
        {
            Spec = spec;
            Kind = spec.Kind;
            if (spec.Kind == IndicatorKind.Sign) Tone = SpatialParse.ToneOf(spec.Sign);
            else if (spec.Kind == IndicatorKind.Tag || spec.Kind == IndicatorKind.Link) Tone = spec.Tone;
            else if (spec.Tone == Tone.Info) Tone = Tone.Direction;
        }

        public override void Build()
        {
            gameObject.layer = 0;
            var visual = new GameObject("Visual");
            visual.transform.SetParent(transform, false);
            Visual = visual.transform;
            BuildVisual();
            BuildLabel();
            _born = Time.realtimeSinceStartup;
            _alpha = Application.isPlaying ? 0f : 1f;
            ApplyColor();

            if (Application.isPlaying && SpatialParse.NeedsAudioCue(Tone))
                SpatialAudioCue.Play(transform.position, Tone);
        }

        protected virtual void BuildVisual()
        {
            if (Kind == IndicatorKind.Tag)
            {
                BaseSize = 0.06f;
                AddMesh(Visual, SymbolMeshes.Dot(), SpatialStyle.ToneColor(Tone));
                return;
            }
            if (Kind == IndicatorKind.Sign)
            {
                BaseSize = 0.12f;
                AddMesh(Visual, SymbolMeshes.Sign(Spec.Sign), Color.white);
                string text = Spec.Sign == SignVariant.Stop ? "STOP" : null;
                if (text != null) AddGlyphText(text, new Vector2(0.72f, 0.3f), new Color32(0xF2, 0xF4, 0xF8, 0xFF));
            }
            else if (IsRotate(Spec.Arrow))
            {
                BaseSize = 0.16f;
                AddMesh(Visual, SymbolMeshes.CurvedArrow(), SpatialStyle.ToneColor(Tone));
            }
            else
            {
                BaseSize = 0.14f;
                AddMesh(Visual, SymbolMeshes.StraightArrow(), SpatialStyle.ToneColor(Tone));
                if (Spec.Arrow == ArrowVariant.Push)
                {
                    var ring = new GameObject("TargetRing");
                    ring.transform.SetParent(transform, false);
                    AddMesh(ring.transform, SymbolMeshes.TargetRing(), SpatialStyle.ToneColor(Tone));
                    _ring = ring.transform;
                }
            }
        }

        protected Renderer AddMesh(Transform parent, Mesh mesh, Color color)
        {
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = SpatialStyle.SymbolMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            Renderers.Add(mr);
            _baseColors[mr] = color;
            return mr;
        }

        private readonly Dictionary<Renderer, Color> _baseColors = new Dictionary<Renderer, Color>();

        /// <summary>Adds a renderer the subclass built itself so fades and tint apply to it.</summary>
        protected void RegisterRenderer(Renderer r, Color color)
        {
            if (r == null) return;
            Renderers.Add(r);
            _baseColors[r] = color;
        }
        private readonly HashSet<Renderer> _plates = new HashSet<Renderer>();
        private TextMeshPro _glyph;

        /// <summary>Rim-lit translucent look (coach hand).</summary>
        protected bool Ghost;

        // Text sizes are explicit (not auto-sized): autosizing on tiny 3D text never resolves in edit mode.
        // TMP 3D: fontSize 10 ≈ 1 world unit line height at scale 1 (the symbol's unit space).
        private TextMeshPro MakeText(Transform parent, string text, Vector2 box, float fontSize, Color color, bool bold)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshPro>();
            t.text = text;
            t.alignment = TextAlignmentOptions.Center;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.color = color;
            t.enableAutoSizing = false;
            t.fontSize = fontSize;
            t.characterSpacing = bold ? 2f : 1f;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.rectTransform.sizeDelta = box;
            // Draw after the translucent plates/symbol meshes (they sit in a later queue) so text is never dimmed.
            var mr = t.GetComponent<MeshRenderer>();
            if (mr != null) mr.sortingOrder = 10;
            if (t.fontSharedMaterial != null)
            {
                var mat = new Material(t.fontSharedMaterial) { renderQueue = 3100, hideFlags = HideFlags.DontSave };
                t.fontSharedMaterial = mat;
                go.AddComponent<MaterialOwner>().Material = mat;
            }
            t.ForceMeshUpdate();
            return t;
        }

        private void AddGlyphText(string text, Vector2 box, Color color)
        {
            _glyph = MakeText(Visual, text, box, 2.6f, color, true);
            // In front of the plate (the plate faces -Z); flipped so it reads correctly from the viewer side.
            _glyph.transform.localPosition = new Vector3(0f, 0f, -0.05f);
        }

        private void BuildLabel()
        {
            string text = Spec.Label;
            if (string.IsNullOrWhiteSpace(text) && Kind == IndicatorKind.Tag) text = PrettyName(Anchor?.Label);
            if (string.IsNullOrWhiteSpace(text))
            {
                if (Kind == IndicatorKind.Sign && Spec.Sign == SignVariant.NoTouch) text = "Do not touch";
                else if (Kind == IndicatorKind.Sign && Spec.Sign == SignVariant.Hot) text = "Hot surface";
                else if (Kind == IndicatorKind.Sign && Spec.Sign == SignVariant.Electrical) text = "Electrical hazard";
            }
            if (string.IsNullOrWhiteSpace(text)) return;

            var root = new GameObject("Label");
            root.transform.SetParent(transform, false);
            _labelRoot = root.transform;
            // Text over passthrough always gets a slate backing plate.
            var plate = new MeshBuilder { Color = new Color(SpatialStyle.Slate.r, SpatialStyle.Slate.g, SpatialStyle.Slate.b, 0.92f) };
            plate.ConvexPrism(MeshBuilder.Stadium(1.6f, 0.34f), 0f, 0.01f);
            var plateMesh = plate.ToMesh("LabelPlate");
            var pr = AddMesh(_labelRoot, plateMesh, Color.white);
            pr.gameObject.AddComponent<MeshOwner>().Mesh = plateMesh;
            _plates.Add(pr);

            _label = MakeText(_labelRoot, text.Trim(), new Vector2(1.5f, 0.3f), 1.7f, SpatialStyle.Text, true);
            _label.transform.localPosition = new Vector3(0f, -0.01f, -0.012f);
            // Size the plate to the text so short labels get a short pill.
            float w = Mathf.Clamp(_label.preferredWidth + 0.24f, 0.5f, 1.8f);
            pr.transform.localScale = new Vector3(w / 1.6f, 1f, 1f);
        }

        public override void Tick(Camera cam, float dt)
        {
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            if (Anchor != null && Anchor.IsAlive && Anchor.TryGetFacingPoint(eye, out var p, out var n))
            {
                _lastPoint = p;
                _lastNormal = n;
                _hasPoint = true;
            }
            else if (!_hasPoint)
            {
                // No target: float a little below eye level in front of the user.
                _lastPoint = eye + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 1.1f - Vector3.up * 0.15f;
                _lastNormal = (eye - _lastPoint).normalized;
                _hasPoint = true;
            }

            float dist = Mathf.Max(0.2f, Vector3.Distance(eye, _lastPoint));
            bool headset = Medium == SpatialMedium.Headset;
            float minDeg = headset ? 3.5f : 5f, maxDeg = headset ? 14f : 16f;
            float minSize = 2f * dist * Mathf.Tan(minDeg * 0.5f * Mathf.Deg2Rad);
            float maxSize = 2f * dist * Mathf.Tan(maxDeg * 0.5f * Mathf.Deg2Rad);
            if (Kind == IndicatorKind.Tag) minSize *= 0.25f;
            Size = Mathf.Clamp(BaseSize, minSize, maxSize) * UserScale;

            // Edit-mode previews (validator, snapshots) show a representative mid-motion frame.
            float t = Application.isPlaying ? Time.realtimeSinceStartup - _born : 0.6f;
            Pose(cam.transform, t, dt);
            PoseLabel(cam.transform);

            if (Application.isPlaying)
            {
                float target = _targetAlpha;
                // Stop/alert flash twice when they appear.
                if ((Tone == Tone.Stop || Tone == Tone.Alert) && t < 1.2f) target *= Mathf.Repeat(t, 0.6f) < 0.3f ? 1f : 0.35f;
                _alpha = Mathf.MoveTowards(_alpha, target, dt / 0.18f);
                ApplyColor();
                if (_destroyWhenFaded && _alpha <= 0.001f) SpatialStyle.DestroySafe(gameObject);
            }
        }

        /// <summary>Places and animates the visual. <paramref name="t"/> = seconds since shown.</summary>
        protected virtual void Pose(Transform head, float t, float dt)
        {
            Vector3 eye = head.position;
            Vector3 p = _lastPoint, n = _lastNormal;
            Vector3 up = Vector3.up;
            Vector3 right = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;
            if (right.sqrMagnitude < 1e-4f) right = head.right;
            float s = Size;

            if (Kind == IndicatorKind.Tag)
            {
                Vector3 toEye = (eye - p).normalized;
                Visual.SetPositionAndRotation(p + toEye * 0.01f, Quaternion.identity);
                Visual.localScale = Vector3.one * Mathf.Max(0.008f, s * 0.22f);
                return;
            }

            if (Kind == IndicatorKind.Sign)
            {
                Vector3 pos = p + (eye - p).normalized * Mathf.Max(s * 0.6f, 0.04f) + up * (s * 0.3f);
                float pulse = 1f + 0.04f * Mathf.Sin(t * 3f);
                Visual.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye, up));
                Visual.localScale = Vector3.one * s * pulse;
                return;
            }

            if (IsRotate(Spec.Arrow))
            {
                Vector3 axis = ResolveAxis(n);
                if (Vector3.Dot(axis, eye - p) < 0f) axis = -axis;
                Vector3 refUp = Vector3.ProjectOnPlane(up, axis);
                if (refUp.sqrMagnitude < 1e-4f) refUp = Vector3.ProjectOnPlane(head.up, axis);
                bool clockwise = Spec.Arrow == ArrowVariant.RotateClockwise || Spec.Arrow == ArrowVariant.Tighten;
                _spin += (clockwise ? -1f : 1f) * 45f * (Application.isPlaying ? dt : 0f);
                Quaternion baseRot = Quaternion.LookRotation(axis, refUp.normalized);
                Visual.SetPositionAndRotation(p + axis * (s * 0.2f), baseRot * Quaternion.AngleAxis(_spin, Vector3.forward));
                Visual.localScale = new Vector3(clockwise ? -s : s, s, s); // mirrored mesh = clockwise as seen by the viewer
                return;
            }

            Vector3 dir = ArrowDirection(n, right, head);
            float travel = Mathf.Sin(t * Mathf.PI * 2f / 1.2f) * 0.12f * s;
            Vector3 tip, start;
            switch (Spec.Arrow)
            {
                case ArrowVariant.Push:
                    tip = p + n * (s * 0.08f);
                    start = tip - dir * s;
                    if (_ring != null)
                    {
                        _ring.SetPositionAndRotation(p + n * 0.004f, Quaternion.LookRotation(n, up));
                        _ring.localScale = Vector3.one * s * 0.55f;
                    }
                    break;
                case ArrowVariant.Pull:
                    start = p + n * (s * 0.12f);
                    break;
                case ArrowVariant.Lift:
                case ArrowVariant.Lower:
                    start = p + right * (s * 0.55f) + n * (s * 0.2f) - dir * (s * 0.5f);
                    break;
                case ArrowVariant.SlideLeft:
                case ArrowVariant.SlideRight:
                    start = p + n * (s * 0.25f) - dir * (s * 0.5f);
                    break;
                default: // Point: tip just off the surface
                    tip = p + n * (s * 0.06f);
                    start = tip - dir * s;
                    break;
            }
            Visual.SetPositionAndRotation(start + dir * travel, Quaternion.FromToRotation(Vector3.up, dir));
            Visual.localScale = Vector3.one * s;
        }

        private void PoseLabel(Transform head)
        {
            if (_labelRoot == null) return;
            Vector3 eye = head.position;
            Vector3 pos = LabelPosition(eye, out float scale);
            _labelRoot.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - eye, Vector3.up));
            _labelRoot.localScale = Vector3.one * scale;
        }

        /// <summary>Where the label plate goes. Steps toward the viewer so it never sinks into the machine.</summary>
        protected virtual Vector3 LabelPosition(Vector3 eye, out float scale)
        {
            Vector3 toEye = (eye - _lastPoint).normalized;
            float dist = Vector3.Distance(eye, _lastPoint);
            if (Kind == IndicatorKind.Tag)
            {
                // Tag label floats just above its dot, at a readable constant angular size.
                // Label text is ~0.17 units tall, so dist*0.085 keeps it at ~14 dmm (above the 13 dmm floor).
                scale = Mathf.Max(0.05f, dist * 0.085f) * UserScale;
                return _lastPoint + toEye * 0.03f + Vector3.up * (scale * 0.45f);
            }
            scale = Size * 0.9f;
            return _lastPoint + toEye * Mathf.Max(Size * 0.9f, 0.06f) - Vector3.up * (Size * 0.7f);
        }

        /// <summary>Effective size multiplier = worker's global scale × <see cref="LocalScale"/>.</summary>
        public float UserScale { get; set; } = 1f;

        /// <summary>This indicator's own size multiplier (Spatial_Resize), 0.5–2.5.</summary>
        public float LocalScale { get; private set; } = 1f;

        public void SetLocalScale(float scale, float global)
        {
            LocalScale = Mathf.Clamp(scale, 0.5f, 2.5f);
            UserScale = LocalScale * global;
        }

        protected static string PrettyName(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return string.Empty;
            var sb = new System.Text.StringBuilder(id.Length + 4);
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(id[i - 1])) sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString();
        }

        protected Vector3 ArrowDirection(Vector3 n, Vector3 right, Transform head)
        {
            Vector3 up = Vector3.up;
            if (!string.IsNullOrWhiteSpace(Spec.Direction) && TryViewerDirection(Spec.Direction, n, right, out var explicitDir)) return explicitDir;
            switch (Spec.Arrow)
            {
                case ArrowVariant.Push: return (Quaternion.AngleAxis(25f, right) * -n).normalized; // tilted so it reads obliquely
                case ArrowVariant.Pull: return (Quaternion.AngleAxis(-25f, right) * n).normalized;
                case ArrowVariant.Lift: return up;
                case ArrowVariant.Lower: return -up;
                case ArrowVariant.SlideLeft: return -right;
                case ArrowVariant.SlideRight: return right;
                default: return -(n * 0.5f + up * 0.866f).normalized; // from above-front onto the point
            }
        }

        internal static bool TryViewerDirection(string direction, Vector3 n, Vector3 right, out Vector3 dir)
        {
            switch (SpatialParse.Normalize(direction))
            {
                case "left": dir = -right; return true;
                case "right": dir = right; return true;
                case "up": dir = Vector3.up; return true;
                case "down": dir = Vector3.down; return true;
                case "towardme": case "toward": case "out": case "towardsme": case "back": dir = n; return true;
                case "away": case "forward": case "into": case "in": dir = -n; return true;
                default: dir = default; return false;
            }
        }

        private Vector3 ResolveAxis(Vector3 n)
        {
            Transform space = Anchor != null ? Anchor.Space : null;
            switch (SpatialParse.Normalize(Spec.Axis))
            {
                case "machinex": case "x": return space != null ? space.right : Vector3.right;
                case "machiney": case "y": case "vertical": return space != null ? space.up : Vector3.up;
                case "machinez": case "z": return space != null ? space.forward : Vector3.forward;
                default: return n;
            }
        }

        private static bool IsRotate(ArrowVariant v) =>
            v == ArrowVariant.RotateClockwise || v == ArrowVariant.RotateCounterClockwise || v == ArrowVariant.Tighten || v == ArrowVariant.Loosen;

        private void ApplyColor()
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            foreach (var r in Renderers)
            {
                if (r == null) continue;
                Color c = _baseColors.TryGetValue(r, out var bc) ? bc : Color.white;
                c.a *= _alpha;
                _mpb.SetColor("_Color", c);
                _mpb.SetFloat("_Ghost", Ghost && !_plates.Contains(r) ? 1f : 0f);
                _mpb.SetFloat("_Shade", _plates.Contains(r) ? 0f : 0.32f);
                r.SetPropertyBlock(_mpb);
            }
            if (_label != null) _label.alpha = _alpha;
            if (_glyph != null) _glyph.alpha = _alpha;
        }

        public override string Describe() => Spec != null ? Spec.Describe() : Kind.ToString();

        internal override void PlayOutAndDestroy()
        {
            if (!Application.isPlaying) { SpatialStyle.DestroySafe(gameObject); return; }
            _targetAlpha = 0f;
            _destroyWhenFaded = true;
            // The presenter no longer ticks removed indicators: fade on our own.
            gameObject.AddComponent<SymbolFadeOut>().Init(this);
        }

        internal void FadeStep(float dt)
        {
            _alpha = Mathf.MoveTowards(_alpha, 0f, dt / 0.18f);
            ApplyColor();
            if (_alpha <= 0.001f) SpatialStyle.DestroySafe(gameObject);
        }
    }

    /// <summary>Drives the fade-out after the presenter let go of a symbol.</summary>
    public sealed class SymbolFadeOut : MonoBehaviour
    {
        private SymbolIndicator _symbol;
        public void Init(SymbolIndicator symbol) => _symbol = symbol;
        private void Update() { if (_symbol != null) _symbol.FadeStep(Time.unscaledDeltaTime); }
    }

    /// <summary>Destroys a runtime-generated material with its object.</summary>
    public sealed class MaterialOwner : MonoBehaviour
    {
        public Material Material;
        private void OnDestroy() { if (Material != null) SpatialStyle.DestroySafe(Material); }
    }

    /// <summary>Destroys a runtime-generated mesh with its object.</summary>
    public sealed class MeshOwner : MonoBehaviour
    {
        public Mesh Mesh;
        private void OnDestroy() { if (Mesh != null) SpatialStyle.DestroySafe(Mesh); }
    }

    /// <summary>Second channel for danger: a short two-tone chime at the symbol plus a controller haptic pulse.</summary>
    public static class SpatialAudioCue
    {
        private static AudioClip _alert, _warning;
        private static readonly List<InputDevice> Devices = new List<InputDevice>();

        public static void Play(Vector3 position, Tone tone)
        {
            var clip = tone == Tone.Warning ? (_warning ?? (_warning = Build("ArtureWarning", 660f, 520f))) : (_alert ?? (_alert = Build("ArtureAlert", 880f, 660f)));
            AudioSource.PlayClipAtPoint(clip, position, tone == Tone.Warning ? 0.45f : 0.6f);

            Devices.Clear();
            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.Controller, Devices);
            foreach (var d in Devices)
                if (d.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                    d.SendHapticImpulse(0u, tone == Tone.Warning ? 0.4f : 0.65f, 0.08f);
        }

        private static AudioClip Build(string name, float f1, float f2)
        {
            const int rate = 24000;
            const float note = 0.16f, gap = 0.04f;
            int n = (int)(rate * (note * 2f + gap));
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float f = t < note ? f1 : t < note + gap ? 0f : f2;
                float local = t < note ? t : t - note - gap;
                if (f <= 0f || local < 0f) continue;
                float env = Mathf.Clamp01(local / 0.01f) * Mathf.Clamp01((note - local) / 0.04f);
                data[i] = Mathf.Sin(2f * Mathf.PI * f * t) * 0.5f * env;
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
