using System;
using System.Collections.Generic;
using System.Linq;
using Arture.Procedures;
using OpenAI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Arture.Spatial
{
    /// <summary>
    /// The one place that shows indicators: text/media/web panels and 3D arrows, signs and hands.
    /// <list type="bullet">
    /// <item>Callers ask for an indicator with a spec; they get back a component with an <see cref="Indicator.Id"/>.</item>
    /// <item><see cref="IndicatorLedger"/> applies channel replacement, per-kind budgets, expiry and clear-on-speech.</item>
    /// <item><see cref="SpatialLayoutSolver"/> places every panel each frame for the medium (phone AR vs headset).</item>
    /// <item>Hidden during POV snapshots; never covers the procedure HUD (reserved regions).</item>
    /// </list>
    /// One per scene (anchors are scene objects). Works in edit mode too (the machine validator uses it).
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class SpatialPresenter : MonoBehaviour
    {
        private static SpatialPresenter _instance;
        private static readonly List<RectTransform> ReservedRegions = new List<RectTransform>();

        private readonly IndicatorLedger _ledger = new IndicatorLedger();
        private readonly Dictionary<int, Indicator> _live = new Dictionary<int, Indicator>();
        private readonly Dictionary<int, OffscreenCue> _cues = new Dictionary<int, OffscreenCue>();
        private readonly List<Indicator> _ordered = new List<Indicator>();
        private SpatialLayoutSolver _solver;
        private RealtimeConversationManager _conversation;
        private Canvas _overlay;
        private CanvasScaler _scaler;
        private bool _captureHidden;

        public SpatialMedium Medium { get; private set; }
        public Transform WorldRoot { get; private set; }
        public RectTransform OverlaySafeArea { get; private set; }

        /// <summary>Raised after an indicator was removed (dismissed, replaced, expired or closed by the user).</summary>
        public event Action<Indicator> IndicatorRemoved;

        public static SpatialPresenter Instance => _instance != null ? _instance : null;

        public static double Now => Time.realtimeSinceStartupAsDouble;

        /// <summary>Forces the medium for presenters created afterwards (snapshot harness, tests). Null = resolve normally.</summary>
        public static SpatialMedium? MediumOverride;

        private Camera _forcedCamera;

        /// <summary>Camera used to project the screen overlay (null for a normal screen-space overlay).</summary>
        internal Camera OverlayEventCamera => _overlay != null && _overlay.renderMode != RenderMode.ScreenSpaceOverlay ? _overlay.worldCamera : null;

        /// <summary>
        /// Renders everything through <paramref name="cam"/> (snapshots / render textures): the phone overlay becomes a
        /// camera-space canvas so it shows up in the camera's target texture.
        /// </summary>
        public void UseCaptureCamera(Camera cam)
        {
            if (WorldRoot == null) Initialize();
            _forcedCamera = cam;
            if (_overlay != null)
            {
                _overlay.renderMode = RenderMode.ScreenSpaceCamera;
                _overlay.worldCamera = cam;
                // Not too close: TMP's SDF scale collapses on a canvas squeezed into the near plane and text vanishes.
                _overlay.planeDistance = Mathf.Max(cam.nearClipPlane + 0.05f, 0.6f);
            }
            UpdateScaler();
            ApplySafeArea();
        }

        public Camera ViewCamera
        {
            get
            {
                if (_forcedCamera != null) return _forcedCamera;
                if (Camera.main != null && Camera.main.gameObject.scene == gameObject.scene) return Camera.main;
                foreach (var root in gameObject.scene.IsValid() ? gameObject.scene.GetRootGameObjects() : Array.Empty<GameObject>())
                {
                    var cam = root.GetComponentInChildren<Camera>();
                    if (cam != null && cam.isActiveAndEnabled) return cam;
                }
                return Camera.main;
            }
        }

        /// <summary>Phone card width in reference units (short side = 1080).</summary>
        public float PhoneCardWidth
        {
            get
            {
                float safeWidth = OverlaySafeArea != null && OverlaySafeArea.rect.width > 10f ? OverlaySafeArea.rect.width : 1080f;
                return Mathf.Min(safeWidth - 64f, 980f);
            }
        }

        public IReadOnlyCollection<Indicator> Active => _live.Values;

        /// <summary>Finds the presenter of <paramref name="scene"/> (default: active scene) or creates it.</summary>
        public static SpatialPresenter GetOrCreate(Scene scene = default)
        {
            if (!scene.IsValid()) scene = SceneManager.GetActiveScene();
            if (_instance != null && _instance.gameObject.scene == scene) return _instance;

            foreach (var p in FindObjectsByType<SpatialPresenter>(FindObjectsInactive.Exclude))
                if (p.gameObject.scene == scene) { _instance = p; return p; }

            var go = new GameObject("[Arture Spatial Presenter]");
            if (scene.IsValid() && go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
            var created = go.AddComponent<SpatialPresenter>();
            created.Initialize();
            return created;
        }

        /// <summary>Areas other UI owns (procedure panel/dock, debug console). Panels never overlap them.</summary>
        public static void RegisterReserved(RectTransform region)
        {
            if (region != null && !ReservedRegions.Contains(region)) ReservedRegions.Add(region);
        }

        public static void UnregisterReserved(RectTransform region) => ReservedRegions.Remove(region);

        internal static IEnumerable<RectTransform> Reserved
        {
            get
            {
                ReservedRegions.RemoveAll(r => r == null);
                return ReservedRegions.Where(r => r.gameObject.activeInHierarchy);
            }
        }

        private void Awake()
        {
            if (WorldRoot == null) Initialize();
        }

        private void Initialize()
        {
            if (WorldRoot != null) return;
            _instance = this;
            Medium = MediumOverride ?? SpatialMediumResolver.Resolve();

            var world = new GameObject("World");
            world.transform.SetParent(transform, false);
            WorldRoot = world.transform;

            var overlayGo = new GameObject("Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlayGo.layer = 5;
            overlayGo.transform.SetParent(transform, false);
            _overlay = overlayGo.GetComponent<Canvas>();
            _overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlay.sortingOrder = 350; // above the camera view, below the procedure HUD (400) and debug console (500)
            _scaler = overlayGo.GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            UpdateScaler();
            OverlaySafeArea = ArtureUiKit.Rect(overlayGo.transform, "SafeArea");
            ApplySafeArea();

            _solver = new SpatialLayoutSolver(this);
            PovCaptureService.CaptureVisibilityChanged += OnCaptureVisibility;
            WorkerPreferenceStore.Changed += ApplyGlobalScale;
            BindConversation();
        }

        private void OnEnable()
        {
            if (_instance == null) _instance = this;
        }

        private void OnDestroy()
        {
            PovCaptureService.CaptureVisibilityChanged -= OnCaptureVisibility;
            WorkerPreferenceStore.Changed -= ApplyGlobalScale;
            if (_conversation != null) _conversation.onUserSpeaking.RemoveListener(OnUserSpeaking);
            foreach (var cue in _cues.Values) cue.Dispose();
            _cues.Clear();
            if (_instance == this) _instance = null;
        }

        private void BindConversation()
        {
            if (_conversation != null || !Application.isPlaying) return;
            _conversation = FindAnyObjectByType<RealtimeConversationManager>();
            if (_conversation != null) _conversation.onUserSpeaking.AddListener(OnUserSpeaking);
        }

        // ------------------------------------------------------------------ show

        public TextPanelIndicator ShowText(TextSpec spec) =>
            Create<TextPanelIndicator>(spec, spec.Buttons != null && spec.Buttons.Count > 0 ? IndicatorKind.Confirm : IndicatorKind.Text, i => i.Configure(spec), spec.Title ?? spec.Body);

        public SymbolIndicator ShowSymbol(SymbolSpec spec) =>
            Create<SymbolIndicator>(spec, spec.Kind, i => i.Configure(spec), spec.Describe());

        public HandIndicator ShowHand(SymbolSpec spec) =>
            Create<HandIndicator>(spec, IndicatorKind.Hand, i => i.Configure(spec), spec.Describe());

        public MediaPanelIndicator ShowMedia(MediaSpec spec) =>
            Create<MediaPanelIndicator>(spec, IndicatorKind.Media, i => i.Configure(spec), spec.Caption);

        public WebPanelIndicator ShowWeb(WebSpec spec) =>
            Create<WebPanelIndicator>(spec, IndicatorKind.Web, i => i.Configure(spec), spec.Uri?.Host);

        public LinkIndicator ShowLink(SymbolSpec spec) =>
            Create<LinkIndicator>(spec, IndicatorKind.Link, i => i.Configure(spec), spec.Describe());

        /// <summary>Arrows, signs, hands, tags and links through one call.</summary>
        public Indicator ShowGuidance(SymbolSpec spec)
        {
            Indicator shown = spec.Kind == IndicatorKind.Hand ? ShowHand(spec)
                : spec.Kind == IndicatorKind.Link ? ShowLink(spec)
                : (Indicator)ShowSymbol(spec);
            if (shown is SymbolIndicator s) s.UserScale = GlobalScale;
            return shown;
        }

        // ------------------------------------------------------------------ selection, size, preferences

        /// <summary>The panel/indicator the user (tap, pointer) or the AI (Spatial_Select) focused. Voice controls default to it.</summary>
        public Indicator Selected { get; private set; }

        public event Action<Indicator> SelectionChanged;

        /// <summary>Worker preference: global size of panels and symbols.</summary>
        public float GlobalScale => WorkerPreferenceStore.Current.panelScale;

        public void Select(Indicator indicator)
        {
            if (Selected == indicator) return;
            if (Selected is PanelIndicator oldPanel && oldPanel != null) oldPanel.SetSelected(false);
            Selected = indicator != null && !indicator.Removing ? indicator : null;
            if (Selected is PanelIndicator newPanel) newPanel.SetSelected(true);
            try { SelectionChanged?.Invoke(Selected); }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }

        /// <summary>The selected indicator if it is a <typeparamref name="T"/>, else the newest live <typeparamref name="T"/>.</summary>
        public T FocusedOrNewest<T>() where T : Indicator
        {
            if (Selected is T s && s != null && !s.Removing) return s;
            T newest = null;
            foreach (var i in _live.Values)
                if (i is T t && t != null && (newest == null || t.Id > newest.Id)) newest = t;
            return newest;
        }

        /// <summary>Applies the global scale to everything on screen (preferences changed).</summary>
        private void ApplyGlobalScale(WorkerPreferences prefs)
        {
            foreach (var i in _live.Values)
            {
                if (i is PanelIndicator p) p.ApplyScale();
                else if (i is SymbolIndicator s) s.UserScale = prefs.panelScale * s.LocalScale;
            }
        }

        private T Create<T>(IndicatorSpec spec, IndicatorKind kind, Action<T> configure, string summary) where T : Indicator
        {
            if (WorldRoot == null) Initialize();
            BindConversation();
            var entry = _ledger.Add(spec.Channel, kind, Now, out var evicted, spec.Lifetime, spec.Seconds, spec.Priority, summary);
            foreach (int id in evicted) RemoveLive(id);

            var go = new GameObject($"{kind}#{entry.Id}");
            go.transform.SetParent(WorldRoot, false);
            var indicator = go.AddComponent<T>();
            indicator.Id = entry.Id;
            indicator.Channel = entry.Channel;
            indicator.Priority = entry.Priority;
            indicator.ShownAt = entry.ShownAt;
            indicator.Attach(this, spec);
            try
            {
                configure(indicator);
                indicator.Build();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex, this);
                _ledger.Remove(entry.Id);
                SpatialStyle.DestroySafe(go);
                return null;
            }

            _live[entry.Id] = indicator;
            _solver.PlaceNow(indicator, ViewCamera);
            indicator.PlayIn();
            if (_captureHidden) SetRootsVisible(false);
            return indicator;
        }

        // ------------------------------------------------------------------ query / dismiss

        public Indicator Find(int id) => _live.TryGetValue(id, out var i) && i != null ? i : null;

        public T Find<T>(int id) where T : Indicator => Find(id) as T;

        public bool Dismiss(int id)
        {
            bool known = _ledger.Remove(id) | _live.ContainsKey(id);
            RemoveLive(id);
            return known;
        }

        public bool Dismiss(Indicator indicator) => indicator != null && Dismiss(indicator.Id);

        public int DismissChannel(string channel)
        {
            var ids = _ledger.RemoveChannel(channel);
            foreach (int id in ids) RemoveLive(id);
            return ids.Count;
        }

        public int DismissAll(bool includePinned)
        {
            var ids = _ledger.RemoveAll(includePinned);
            foreach (int id in ids) RemoveLive(id);
            return ids.Count;
        }

        /// <summary>Content changed: restart the indicator's timer.</summary>
        public void Touch(int id, double? seconds = null) => _ledger.Touch(id, Now, seconds);

        public LedgerEntry Entry(int id) => _ledger.Find(id);

        private void RemoveLive(int id)
        {
            if (_cues.TryGetValue(id, out var cue)) { cue.Dispose(); _cues.Remove(id); }
            if (!_live.TryGetValue(id, out var indicator)) return;
            _live.Remove(id);
            if (indicator == null) return;
            if (Selected == indicator) Select(null);
            indicator.Removing = true;
            indicator.RaiseRemoved();
            try { IndicatorRemoved?.Invoke(indicator); }
            catch (Exception ex) { Debug.LogException(ex, this); }
            indicator.PlayOutAndDestroy();
        }

        // ------------------------------------------------------------------ frame

        private void LateUpdate()
        {
            if (WorldRoot == null) return;
            var expired = _ledger.Tick(Now);
            foreach (int id in expired) RemoveLive(id);

            // Indicators destroyed by someone else (scene unload, parent destroyed) leave the ledger too.
            foreach (var kv in _live.ToArray())
                if (kv.Value == null) { _ledger.Remove(kv.Key); _live.Remove(kv.Key); }

            UpdateScaler();
            ApplySafeArea();
            if (_captureHidden || _live.Count == 0) return;

            var cam = ViewCamera;
            if (cam == null) return;
            float dt = Application.isPlaying ? Time.unscaledDeltaTime : 1f;

            _ordered.Clear();
            _ordered.AddRange(_live.Values);
            _solver.Solve(_ordered, cam, dt);
            foreach (var indicator in _ordered)
            {
                if (indicator == null) continue;
                indicator.Tick(cam, dt);
                UpdateCue(indicator, cam);
            }
        }

        /// <summary>Runs layout now (edit-mode callers and tests).</summary>
        public void RelayoutNow()
        {
            var cam = ViewCamera;
            if (cam == null) return;
            _ordered.Clear();
            _ordered.AddRange(_live.Values);
            _solver.Solve(_ordered, cam, 1f);
            foreach (var i in _ordered) if (i != null) i.Tick(cam, 0f);
        }

        private void UpdateCue(Indicator indicator, Camera cam)
        {
            bool wantsCue = !SpatialStyle.IsPanel(indicator.Kind) || (Medium == SpatialMedium.PhoneAR && indicator.Anchor != null);
            if (!wantsCue || indicator.Anchor == null || !indicator.Anchor.TryGetCenter(out var center))
            {
                if (_cues.TryGetValue(indicator.Id, out var stale)) stale.Hide();
                return;
            }
            if (!_cues.TryGetValue(indicator.Id, out var cue))
            {
                cue = new OffscreenCue(this);
                _cues[indicator.Id] = cue;
            }
            cue.UpdateFor(cam, center, SpatialStyle.ToneColor(indicator.Tone), OverlaySafeArea);
        }

        private void OnUserSpeaking(bool speaking)
        {
            if (!speaking) return;
            foreach (int id in _ledger.OnUserSpeech(Now)) RemoveLive(id);
        }

        private void OnCaptureVisibility(bool hidden)
        {
            _captureHidden = hidden;
            SetRootsVisible(!hidden);
        }

        private void SetRootsVisible(bool visible)
        {
            if (WorldRoot != null) WorldRoot.gameObject.SetActive(visible);
            if (_overlay != null) _overlay.gameObject.SetActive(visible);
        }

        // Short side is always 1080 units (same rule as the procedure HUD).
        private void UpdateScaler()
        {
            if (_scaler == null) return;
            bool landscape = _forcedCamera != null ? _forcedCamera.pixelWidth > _forcedCamera.pixelHeight : Screen.width > Screen.height;
            _scaler.referenceResolution = landscape ? new Vector2(1920f, 1080f) : new Vector2(1080f, 1920f);
            _scaler.matchWidthOrHeight = landscape ? 1f : 0f;
        }

        private void ApplySafeArea()
        {
            if (OverlaySafeArea == null) return;
            if (_forcedCamera != null)
            {
                OverlaySafeArea.anchorMin = Vector2.zero;
                OverlaySafeArea.anchorMax = Vector2.one;
                OverlaySafeArea.offsetMin = new Vector2(0f, 0f);
                OverlaySafeArea.offsetMax = new Vector2(0f, -90f); // emulate a status-bar inset
                return;
            }
            if (Screen.width <= 0 || Screen.height <= 0) return;
            Rect s = Screen.safeArea;
            OverlaySafeArea.anchorMin = new Vector2(s.xMin / Screen.width, s.yMin / Screen.height);
            OverlaySafeArea.anchorMax = new Vector2(s.xMax / Screen.width, s.yMax / Screen.height);
            OverlaySafeArea.offsetMin = OverlaySafeArea.offsetMax = Vector2.zero;
        }
    }
}
