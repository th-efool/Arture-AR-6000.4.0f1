using System;
using Arture.Procedures;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace Arture.Calibration
{
    public enum MarkerState { NoLibrary, NoTracking, Searching, Tracking, Locked, Simulated }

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
    /// <item>The machine follows the marker (smoothed) until it is locked in space; it auto-locks after
    /// <see cref="autoLockSeconds"/> of steady tracking, so a moving camera or a covered marker no longer moves it.</item>
    /// <item>The calibration (offset, rotation, size relative to the marker) can be edited live; it is applied even when locked.</item>
    /// <item>Phone (ARCore/ARKit) only: headsets have no image tracking in this project yet. <see cref="SimulateMarker"/> lets you
    /// test in the Editor.</item>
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

        private ARTrackedImageManager _manager;
        private MachineInteraction _machine;
        private Vector3 _baseScale = Vector3.one;
        private string _machineId = "";
        private MachineCalibration _calibration = new MachineCalibration();
        private float _nextFind;

        private bool _hasRaw, _hasLive;
        private Pose _raw, _live, _locked;
        private float _lastSeen = -999f, _stableSince = -1f;
        private bool _dirty, _simulated;
        private string _lastLoggedImage;

        private bool _external; // marker pose came from touch alignment (headsets), not from image tracking

        public bool Locked { get; private set; }

        /// <summary>Where the current marker pose came from: "image tracking", "touch" (headset) or "simulated".</summary>
        public string Source => _simulated ? "simulated" : _external ? "touch" : "image tracking";
        public string MachineId => _machineId;
        public MachineCalibration Calibration => _calibration;
        public bool HasMachine => _machine != null;
        public bool HasMarkerPose => _hasLive;
        public Pose ActiveMarkerPose => Locked ? _locked : _live;
        public Action Changed;

        public MarkerState State
        {
            get
            {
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

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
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
            string name = image.referenceImage.name ?? "";
            if (_machine != null && !string.Equals(name, _machineId, StringComparison.OrdinalIgnoreCase))
            {
                if (_lastLoggedImage != name)
                {
                    _lastLoggedImage = name;
                    Debug.Log($"[MarkerAlignment] Marker '{name}' seen, but this machine is '{_machineId}': ignored.");
                }
                return;
            }
            if (image.trackingState != TrackingState.Tracking) return;

            _raw = new Pose(image.transform.position, image.transform.rotation);
            _hasRaw = true;
            _lastSeen = Time.unscaledTime;
            if (!_hasLive) { _live = _raw; _hasLive = true; _dirty = true; }
            if (_stableSince < 0f) _stableSince = Time.unscaledTime;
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

            if (_hasRaw && !Locked && !_simulated)
            {
                float k = 1f - Mathf.Exp(-followRate * Time.unscaledDeltaTime);
                _live = new Pose(Vector3.Lerp(_live.position, _raw.position, k), Quaternion.Slerp(_live.rotation, _raw.rotation, k));
                _dirty = true;
                if (autoLockSeconds > 0f && _stableSince >= 0f && Time.unscaledTime - _stableSince >= autoLockSeconds) Lock();
            }

            if (_dirty && _machine != null && _hasLive) ApplyNow();
        }

        private void FindMachine()
        {
            var found = FindAnyObjectByType<MachineInteraction>();
            if (found == _machine) return;
            _machine = found;
            if (_machine == null) { _machineId = ""; return; }
            _baseScale = _machine.transform.localScale; // authored size; calibration scale multiplies this
            var profile = _machine.GetComponent<MachineProfile>();
            _machineId = profile != null && !string.IsNullOrWhiteSpace(profile.MachineID) ? profile.MachineID.Trim() : _machine.name;
            _calibration = CalibrationStores.Store.Get(_machineId);
            _dirty = true;
            Changed?.Invoke();
        }

        private void ApplyNow()
        {
            _dirty = false;
            Compose(ActiveMarkerPose, _calibration, _baseScale, out var pos, out var rot, out var scale);
            _machine.transform.SetPositionAndRotation(pos, rot);
            _machine.transform.localScale = scale;
        }

        // ------------------------------------------------------------------ controls (voice-free; used by the debug panel)

        /// <summary>Freezes the machine where the marker put it (it stays put even if the marker is covered).</summary>
        public void Lock()
        {
            if (!_hasLive) return;
            _locked = _live;
            Locked = true;
            Changed?.Invoke();
        }

        /// <summary>Lets the machine follow the marker again.</summary>
        public void Unlock()
        {
            Locked = false;
            _stableSince = -1f;
            _dirty = true;
            Changed?.Invoke();
        }

        /// <summary>Sets the marker pose from any other source (headset touch alignment). Locks by default.</summary>
        public void SetMarkerPose(Pose pose, bool lockNow = true)
        {
            _simulated = false;
            _external = true;
            _raw = _live = _locked = pose;
            _hasRaw = _hasLive = true;
            Locked = lockNow;
            _dirty = true;
            Changed?.Invoke();
        }

        /// <summary>Unlock and snap to the next sighting of the marker.</summary>
        public void Reacquire()
        {
            _external = false;
            Locked = false;
            _hasLive = _hasRaw = false;
            _simulated = false;
            _stableSince = -1f;
            _lastSeen = -999f;
            Changed?.Invoke();
        }

        /// <summary>Editor/testing: pretend a marker sits at <paramref name="pose"/> (frame as for a real marker).</summary>
        public void SimulateMarker(Pose pose)
        {
            _simulated = true;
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
