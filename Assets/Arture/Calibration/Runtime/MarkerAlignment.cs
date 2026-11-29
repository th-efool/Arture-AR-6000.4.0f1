using System;
using System.Collections.Generic;
using Arture.Machines;
using Arture.Procedures;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Arture.Calibration
{
    // Appended values only (keeps serialized/int values stable).
    public enum MarkerState { NoLibrary, NoTracking, Searching, Tracking, Locked, Simulated, Placed }

    /// <summary>Where the calibrations live: shipped defaults (Resources/MachineCalibrations.json) + overrides on the device.</summary>
    public static class CalibrationStores
    {
        private static CalibrationStore _store;

        public static CalibrationStore Store
        {
            get
            {
                if (_store != null) return _store;
                var defaults = Resources.Load<TextAsset>("MachineCalibrations");
                _store = new CalibrationStore(System.IO.Path.Combine(Application.persistentDataPath, "machine_calibration.json"), defaults != null ? defaults.text : "");
                return _store;
            }
        }

        /// <summary>The debug panel is for development: Editor, development builds, or PlayerPrefs "arture.calibration.ui" = 1.</summary>
        public static bool DebugUiEnabled => Application.isEditor || Debug.isDebugBuild || PlayerPrefs.GetInt("arture.calibration.ui", 0) == 1;
    }

    /// <summary>
    /// Locks the 3D machine onto the real one using a printed marker: AR Foundation image tracking finds the marker (named
    /// after the machine id) and the machine is placed at <c>marker pose × calibration</c>. The marker frame is the tracked
    /// image's own frame: origin = marker centre, +Y out of the surface, +Z toward the top edge of the print, +X to its right.
    /// <list type="bullet">
    /// <item>Any machine in <c>Resources/MachineCatalog.json</c> can be recognised: seeing another machine's marker summons that
    /// machine (<see cref="MachineSummoner"/>), unless a procedure is running.</item>
    /// <item>The machine follows the marker (smoothed) until it is locked; it auto-locks after <see cref="autoLockSeconds"/> of
    /// steady tracking (marker pose still within <see cref="steadyMeters"/>), so a moving camera or a covered marker no longer moves it.</item>
    /// <item>While locked and the marker is in clear view, a consistent offset (tracking drift) is corrected slowly.</item>
    /// <item>On phones the model stays hidden until the marker places it (no floating machine in the wrong spot);
    /// <see cref="PlaceInFront"/> is the no-marker fallback.</item>
    /// <item>The calibration (offset, rotation, size relative to the marker) can be edited live; it is applied even when locked.</item>
    /// </list>
    /// </summary>
    public sealed class MarkerAlignment : MonoBehaviour
    {
        public static MarkerAlignment Instance { get; private set; }

        [Tooltip("Reference images named after machine ids (one per machine). Referenced here so the AR build includes it.")]
        [SerializeField] private XRReferenceImageLibrary library;
        [Tooltip("Lock the machine in space after this many seconds of steady tracking. 0 = never auto-lock.")]
        [SerializeField] [Min(0f)] private float autoLockSeconds = 3f;
        [Tooltip("How fast the machine follows the marker while unlocked (per second).")]
        [SerializeField] [Min(1f)] private float followRate = 10f;
        [Tooltip("The marker counts as steady while its tracked pose stays within this distance (m).")]
        [SerializeField] [Min(0.002f)] private float steadyMeters = 0.015f;
        [Tooltip("Phones: hide the model until the marker has placed it.")]
        [SerializeField] private bool hideUntilAligned = true;
        [Tooltip("While locked, slowly correct a consistent offset when the marker is clearly in view (fixes tracking drift).")]
        [SerializeField] private bool refineWhileLocked = true;

        private const float SteadyDegrees = 2f;
        private const float RefineMeters = 0.02f, RefineDegrees = 2.5f, RefineAfterSteadySeconds = 1f;

        private ARTrackedImageManager _manager;
        private MachineInteraction _machine;
        private Vector3 _baseScale = Vector3.one;
        private string _machineId = "";
        private MachineCalibration _calibration = new MachineCalibration();
        private float _nextFind;

        private bool _hasRaw, _hasLive;
        private Pose _raw, _live, _locked, _steadyAnchor;
        private float _lastSeen = -999f, _stableSince = -1f;
        private bool _dirty, _simulated;
        private string _lastLoggedImage;

        private bool _external; // marker pose came from touch alignment (headsets), not from image tracking
        private bool _manual;   // placed in front of the worker without a marker
        private bool _subscribed;
        private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
        private bool _hidden;

        public bool Locked { get; private set; }

        /// <summary>Where the current marker pose came from.</summary>
        public string Source => _manual ? "placed by hand" : _simulated ? "simulated" : _external ? "touch" : "image tracking";
        public string MachineId => _machineId;
        public string MachineLabel => _machine != null ? MachineSummoner.LabelOf(_machine) : "";
        public MachineCalibration Calibration => _calibration;
        public bool HasMachine => _machine != null;
        public bool HasMarkerPose => _hasLive;
        public Pose ActiveMarkerPose => Locked ? _locked : _live;
        /// <summary>True when this device can find the marker by itself (phone image tracking).</summary>
        public bool ImageTrackingAvailable => _manager != null;
        /// <summary>0..1 progress toward the auto-lock while the marker is steady in view.</summary>
        public float LockProgress => Locked ? 1f : autoLockSeconds <= 0f || _stableSince < 0f ? 0f : Mathf.Clamp01((Time.unscaledTime - _stableSince) / autoLockSeconds);
        /// <summary>Corrections applied while locked (drift fixes) since the last lock.</summary>
        public int DriftCorrections { get; private set; }

        public Action Changed;
        /// <summary>Raised once each time the machine locks onto the marker (HUD: haptic + confirmation).</summary>
        public event Action LockedOn;
        /// <summary>Short worker-facing messages (another machine's marker seen during a procedure, model missing, ...).</summary>
        public event Action<string> Notice;

        public MarkerState State
        {
            get
            {
                if (_manual) return MarkerState.Placed;
                if (_simulated) return Locked ? MarkerState.Locked : MarkerState.Simulated;
                if (Locked) return MarkerState.Locked;
                if (library == null) return MarkerState.NoLibrary;
                if (_manager == null) return MarkerState.NoTracking;
                return Time.unscaledTime - _lastSeen < 0.6f ? MarkerState.Tracking : MarkerState.Searching;
            }
        }

        public string CalibrationSource =>
            CalibrationStores.Store.HasOverride(_machineId) ? "saved on this device" : CalibrationStores.Store.HasDefault(_machineId) ? "app default" : "none yet";

        // ------------------------------------------------------------------ pure math (tested)

        /// <summary>
        /// Marker pose from three touched points: the marker centre, the middle of its top edge, the middle of its right edge
        /// (seen from the front). +Z = centre to top, +X = right (made perpendicular to Z), +Y = cross(Z, X), out of the surface
        /// toward the viewer. False when the points are too close or nearly in one line.
        /// </summary>
        public static bool PoseFromThreePoints(Vector3 center, Vector3 top, Vector3 right, out Pose pose)
        {
            pose = default;
            Vector3 z = top - center;
            Vector3 x = right - center;
            if (z.magnitude < 0.03f || x.magnitude < 0.03f) return false;
            z.Normalize();
            x = Vector3.ProjectOnPlane(x, z);
            if (x.magnitude < 0.02f) return false; // nearly collinear
            x.Normalize();
            Vector3 y = Vector3.Cross(z, x);
            pose = new Pose(center, Quaternion.LookRotation(z, y));
            return true;
        }

        /// <summary>Machine transform for a marker pose and calibration. <paramref name="baseScale"/> is the machine's authored scale.</summary>
        public static void Compose(Pose marker, MachineCalibration c, Vector3 baseScale, out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            position = marker.position + marker.rotation * new Vector3(c.posX, c.posY, c.posZ);
            rotation = marker.rotation * Quaternion.Euler(c.rotX, c.rotY, c.rotZ);
            scale = baseScale * c.scale;
        }

        /// <summary>True when two poses differ by more than the given distance or angle.</summary>
        public static bool PosesDiffer(Pose a, Pose b, float meters, float degrees) =>
            Vector3.Distance(a.position, b.position) > meters || Quaternion.Angle(a.rotation, b.rotation) > degrees;

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        private void OnEnable()
        {
            if (_subscribed) return;
            MachineSummoner.ActiveChanged += OnActiveMachineChanged;
            _subscribed = true;
        }

        private void OnDisable()
        {
            if (!_subscribed) return;
            MachineSummoner.ActiveChanged -= OnActiveMachineChanged;
            _subscribed = false;
        }

        private void Start() => SetupTracking();

        private float _nextHeadsetCheck;

        // Headsets have no image tracking here: offer touch alignment instead (see HeadsetMarkerAligner).
        private void EnsureHeadsetAligner()
        {
            if (Time.unscaledTime < _nextHeadsetCheck) return;
            _nextHeadsetCheck = Time.unscaledTime + 2f;
            if (GetComponent<HeadsetMarkerAligner>() == null && ProcedureHud.IsHeadMountedDisplayRunning())
                gameObject.AddComponent<HeadsetMarkerAligner>();
        }

        private void OnDestroy()
        {
            ShowMachine();
            if (Instance == this) Instance = null;
            if (_manager != null) _manager.trackablesChanged.RemoveListener(OnTrackablesChanged);
        }

        private void SetupTracking()
        {
            if (library == null || ProcedureHud.IsHeadMountedDisplayRunning()) return;
            if (Application.platform != RuntimePlatform.Android && Application.platform != RuntimePlatform.IPhonePlayer) return;
            var origin = FindAnyObjectByType<XROrigin>();
            if (origin == null) return;

            // Created inactive so the library is set before the subsystem starts; parented under the XR Origin so tracked
            // images come out in world space.
            var go = new GameObject("[Arture Marker Tracking]");
            go.SetActive(false);
            go.transform.SetParent(origin.transform, false);
            _manager = go.AddComponent<ARTrackedImageManager>();
            _manager.referenceLibrary = library;
            _manager.requestedMaxNumberOfMovingImages = 1;
            _manager.trackablesChanged.AddListener(OnTrackablesChanged);
            go.SetActive(true);
        }

        private void OnTrackablesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> args)
        {
            foreach (var image in args.added) HandleImage(image);
            foreach (var image in args.updated) HandleImage(image);
        }

        private void HandleImage(ARTrackedImage image)
        {
            if (image == null || _simulated) return;
            if (image.trackingState != TrackingState.Tracking) return;
            string name = image.referenceImage.name ?? "";
            var entry = MachineSummoner.Resolve(name);
            string seenId = entry != null ? entry.machineId : name.Trim();

            if (!string.Equals(seenId, _machineId, StringComparison.OrdinalIgnoreCase))
            {
                // Another machine's marker: summon that machine (the summoner refuses during a running procedure).
                if (!TrySwitchTo(seenId, name)) return;
            }

            var pose = new Pose(image.transform.position, image.transform.rotation);
            AcceptMarkerPose(pose);
        }

        private bool TrySwitchTo(string seenId, string imageName)
        {
            var summoner = MachineSummoner.Instance;
            if (summoner == null || MachineSummoner.Resolve(seenId) == null)
            {
                LogOnce(imageName, $"[MarkerAlignment] Marker '{imageName}' is not in MachineCatalog.json: ignored.");
                return false;
            }
            var next = summoner.Summon(seenId, false, out string error);
            if (next == null)
            {
                if (LogOnce(imageName, "[MarkerAlignment] " + error)) Notice?.Invoke(error);
                return false;
            }
            Adopt(next); // usually already adopted (and reset) by OnActiveMachineChanged during Summon; the pose follows below
            Notice?.Invoke("Switched to " + MachineSummoner.LabelOf(next));
            return true;
        }

        private bool LogOnce(string key, string message)
        {
            if (_lastLoggedImage == key) return false;
            _lastLoggedImage = key;
            Debug.Log(message);
            return true;
        }

        /// <summary>Feeds one tracked marker pose (world space). Image tracking calls this; other detectors may too.</summary>
        public void AcceptMarkerPose(Pose pose)
        {
            _manual = false;
            _raw = pose;
            _hasRaw = true;
            _lastSeen = Time.unscaledTime;
            if (!_hasLive) { _live = _raw; _hasLive = true; _dirty = true; }

            // Steadiness: the auto-lock (and drift refinement) needs the marker pose to sit still, not just be visible.
            if (_stableSince < 0f || PosesDiffer(_steadyAnchor, pose, steadyMeters, SteadyDegrees))
            {
                _steadyAnchor = pose;
                _stableSince = Time.unscaledTime;
            }
        }

        // ------------------------------------------------------------------ frame

        private void Update()
        {
            EnsureHeadsetAligner();
            if (Time.unscaledTime >= _nextFind)
            {
                _nextFind = Time.unscaledTime + 0.5f;
                FindMachine();
            }

            bool seen = !_simulated && Time.unscaledTime - _lastSeen < 0.6f;
            if (!seen && !_simulated) _stableSince = -1f; // steady tracking must be continuous

            if (_hasRaw && !Locked && !_simulated && !_manual)
            {
                float k = 1f - Mathf.Exp(-followRate * Time.unscaledDeltaTime);
                _live = new Pose(Vector3.Lerp(_live.position, _raw.position, k), Quaternion.Slerp(_live.rotation, _raw.rotation, k));
                _dirty = true;
                if (autoLockSeconds > 0f && _stableSince >= 0f && Time.unscaledTime - _stableSince >= autoLockSeconds) Lock();
            }
            else if (Locked && refineWhileLocked && seen && !_external && !_manual && _stableSince >= 0f
                     && Time.unscaledTime - _stableSince >= RefineAfterSteadySeconds
                     && PosesDiffer(_locked, _raw, RefineMeters, RefineDegrees))
            {
                // Consistent offset with the marker clearly in view: the world map drifted. Ease back onto the marker.
                float k = 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime);
                _locked = new Pose(Vector3.Lerp(_locked.position, _raw.position, k), Quaternion.Slerp(_locked.rotation, _raw.rotation, k));
                _live = _locked;
                _dirty = true;
                if (!PosesDiffer(_locked, _raw, RefineMeters * 0.5f, RefineDegrees * 0.5f)) DriftCorrections++;
            }

            UpdateVisibility();
            if (_dirty && _machine != null && _hasLive) ApplyNow();
        }

        private void FindMachine()
        {
            var summoner = MachineSummoner.Instance;
            var found = summoner != null && summoner.Active != null ? summoner.Active : FindAnyObjectByType<MachineInteraction>();
            if (found == _machine) return;
            Adopt(found);
        }

        private void OnActiveMachineChanged(MachineInteraction machine, MachineCatalogEntry entry)
        {
            if (machine == _machine) return;
            Adopt(machine);
            // A switch by voice/menu: the new machine needs its own marker (or touch alignment) before it is placed.
            Reacquire();
        }

        private void Adopt(MachineInteraction machine)
        {
            if (machine == _machine) return;
            ShowMachine(); // give the previous machine its renderers back
            _machine = machine;
            _lastLoggedImage = null;
            if (_machine == null) { _machineId = ""; Changed?.Invoke(); return; }
            _baseScale = _machine.transform.localScale; // authored size; calibration scale multiplies this
            _machineId = MachineSummoner.IdOf(_machine);
            _calibration = CalibrationStores.Store.Get(_machineId);
            _dirty = true;
            Changed?.Invoke();
        }

        private void ApplyNow()
        {
            _dirty = false;
            if (_manual)
            {
                _machine.transform.SetPositionAndRotation(_locked.position, _locked.rotation);
                _machine.transform.localScale = _baseScale;
                return;
            }
            Compose(ActiveMarkerPose, _calibration, _baseScale, out var pos, out var rot, out var scale);
            _machine.transform.SetPositionAndRotation(pos, rot);
            _machine.transform.localScale = scale;
        }

        // ------------------------------------------------------------------ hide until aligned (phones)

        private void UpdateVisibility()
        {
            bool hide = hideUntilAligned && _machine != null && _manager != null && !_hasLive && !_manual && !_simulated;
            if (hide == _hidden) return;
            if (hide) HideMachine(); else ShowMachine();
        }

        private void HideMachine()
        {
            if (_machine == null) return;
            _hiddenRenderers.Clear();
            foreach (var r in _machine.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled) continue;
                r.enabled = false;
                _hiddenRenderers.Add(r);
            }
            _hidden = true;
        }

        private void ShowMachine()
        {
            foreach (var r in _hiddenRenderers) if (r != null) r.enabled = true;
            _hiddenRenderers.Clear();
            _hidden = false;
        }

        // ------------------------------------------------------------------ controls (debug panel, HUD, voice)

        /// <summary>Freezes the machine where the marker put it (it stays put even if the marker is covered).</summary>
        public void Lock()
        {
            if (!_hasLive) return;
            bool wasLocked = Locked;
            _locked = _live;
            Locked = true;
            DriftCorrections = 0;
            Changed?.Invoke();
            if (!wasLocked) LockedOn?.Invoke();
        }

        /// <summary>Lets the machine follow the marker again.</summary>
        public void Unlock()
        {
            Locked = false;
            _manual = false;
            _stableSince = -1f;
            _dirty = true;
            Changed?.Invoke();
        }

        /// <summary>Sets the marker pose from any other source (headset touch alignment). Locks by default.</summary>
        public void SetMarkerPose(Pose pose, bool lockNow = true)
        {
            _simulated = false;
            _manual = false;
            _external = true;
            _raw = _live = _locked = pose;
            _hasRaw = _hasLive = true;
            bool wasLocked = Locked;
            Locked = lockNow;
            _dirty = true;
            Changed?.Invoke();
            if (lockNow && !wasLocked) LockedOn?.Invoke();
        }

        /// <summary>
        /// No marker at hand: put the machine about 1.5 m in front of the worker, upright, facing them, and lock it there.
        /// Rough placement for "show me the parts"; re-align with the marker for an exact overlay.
        /// </summary>
        public void PlaceInFront()
        {
            if (_machine == null) return;
            var t = _machine.transform;
            MachineSummoner.PlaceInFrontOfViewer(t);
            _locked = _live = _raw = new Pose(t.position, t.rotation);
            _hasLive = _hasRaw = true;
            _manual = true;
            _simulated = _external = false;
            Locked = true;
            _dirty = true;
            ShowMachine();
            Changed?.Invoke();
        }

        /// <summary>Unlock and snap to the next sighting of the marker.</summary>
        public void Reacquire()
        {
            _external = false;
            _manual = false;
            Locked = false;
            _hasLive = _hasRaw = false;
            _simulated = false;
            _stableSince = -1f;
            _lastSeen = -999f;
            DriftCorrections = 0;
            Changed?.Invoke();
        }

        /// <summary>Editor/testing: pretend a marker sits at <paramref name="pose"/> (frame as for a real marker).</summary>
        public void SimulateMarker(Pose pose)
        {
            _simulated = true;
            _manual = false;
            _raw = _live = pose;
            _hasRaw = _hasLive = true;
            Locked = false;
            _dirty = true;
            Changed?.Invoke();
        }

        /// <summary>A vertical marker 1.2 m in front of the camera, facing the viewer (+Y toward them, +Z up).</summary>
        public void SimulateMarkerInFront()
        {
            var cam = Camera.main != null ? Camera.main.transform : transform;
            Vector3 flatForward = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;
            Vector3 position = cam.position + flatForward * 1.2f - Vector3.up * 0.25f;
            SimulateMarker(new Pose(position, Quaternion.LookRotation(Vector3.up, -flatForward)));
        }

        /// <summary>Call after changing <see cref="Calibration"/> fields.</summary>
        public void MarkCalibrationEdited()
        {
            _calibration.Normalize();
            _dirty = true;
        }

        public void ResetToSaved()
        {
            _calibration = CalibrationStores.Store.Get(_machineId);
            _dirty = true;
            Changed?.Invoke();
        }

        public void ZeroCalibration()
        {
            _calibration = new MachineCalibration { machineId = _machineId, markerWidthMeters = _calibration.markerWidthMeters };
            _dirty = true;
            Changed?.Invoke();
        }

        public void SaveAsDefault()
        {
            _calibration.machineId = _machineId;
            CalibrationStores.Store.SaveOverride(_calibration);
            Changed?.Invoke();
        }

        public string ExportJson()
        {
            _calibration.machineId = _machineId;
            return CalibrationStores.Store.ExportJson(_calibration);
        }
    }
}
