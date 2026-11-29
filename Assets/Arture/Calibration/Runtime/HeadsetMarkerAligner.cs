using System.Collections.Generic;
using Arture.Procedures;
using Arture.Spatial;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Hands;

namespace Arture.Calibration
{
    /// <summary>
    /// Quest (headset) alignment: no image tracking is available, so the worker touches three spots on the printed marker with a
    /// controller tip or a fingertip and confirms each with the trigger or a pinch:
    /// 1) the CENTRE of the marker, 2) the MIDDLE OF ITS TOP EDGE (where the TOP arrow points), 3) the MIDDLE OF ITS RIGHT EDGE.
    /// From those, <see cref="MarkerAlignment.PoseFromThreePoints"/> gives the same marker frame the phone's image tracking uses,
    /// so calibration numbers tuned on a phone apply unchanged. The machine is then locked in space.
    /// Starts by itself once a machine exists; Y (left controller) starts it again, B (right controller) cancels.
    /// </summary>
    public sealed class HeadsetMarkerAligner : MonoBehaviour
    {
        private enum Step { Idle, Center, Top, Right }

        /// <summary>Metres from the controller's tracked position to its useful "tip"; tune if touches look biased.</summary>
        public const float ControllerTipForward = 0.05f;
        private const float PinchDistance = 0.025f;

        private static readonly string[] Titles = { "", "Align machine (1/3)", "Align machine (2/3)", "Align machine (3/3)" };
        private static readonly string[] Bodies =
        {
            "",
            "Touch the CENTRE of the printed marker with a controller tip or a fingertip, then pull the trigger or pinch.",
            "Touch the middle of the marker's TOP edge (where the TOP arrow points), then pull the trigger or pinch.",
            "Touch the middle of the marker's RIGHT edge (as you face it), then pull the trigger or pinch."
        };

        private Step _step = Step.Idle;
        private readonly Vector3[] _points = new Vector3[3];
        private readonly List<GameObject> _dots = new List<GameObject>();
        private GameObject _tip;
        private MaterialPropertyBlock _mpb;
        private TextPanelIndicator _card;
        private XROrigin _origin;
        private XRHandSubsystem _hands;
        private float _nextHandLookup, _startAt = -1f;
        private bool _prevConfirm, _prevCancel, _prevRestart, _autoStarted, _restartRequested;
        private string _alignedFor = "";

        private MarkerAlignment Alignment => MarkerAlignment.Instance;

        /// <summary>Starts the three-touch alignment again (voice "re-align", HUD).</summary>
        public void Restart() => _restartRequested = true;

        public bool InProgress => _step != Step.Idle;

        private void OnDisable() => Cleanup();
        private void OnDestroy() => Cleanup();

        private void Update()
        {
            var alignment = Alignment;
            if (alignment == null) return;
            if (_origin == null) _origin = FindAnyObjectByType<XROrigin>();
            if (_origin == null) return;

            bool haveTip = TryReadTip(out Vector3 tip, out bool confirmDown);
            bool confirmEdge = confirmDown && !_prevConfirm;
            _prevConfirm = confirmDown;

            ReadButtons(out bool cancelDown, out bool restartDown);
            bool cancelEdge = cancelDown && !_prevCancel; _prevCancel = cancelDown;
            bool restartEdge = restartDown && !_prevRestart; _prevRestart = restartDown;

            if (alignment.MachineId != _alignedFor)
            {
                // Another machine was summoned: it needs its own alignment.
                _alignedFor = alignment.MachineId;
                _autoStarted = false;
                _startAt = Time.unscaledTime + 1.5f;
            }

            if (_restartRequested) { _restartRequested = false; restartEdge = true; }

            if (_step == Step.Idle)
            {
                if (_startAt < 0f) _startAt = Time.unscaledTime + 3f;
                bool canStart = alignment.HasMachine && !alignment.HasMarkerPose;
                if ((!_autoStarted && canStart && Time.unscaledTime >= _startAt) || restartEdge)
                {
                    _autoStarted = true;
                    Begin();
                }
                return;
            }

            if (cancelEdge) { Finish("Alignment cancelled. Press Y (left controller) to start again.", false); return; }

            UpdateTipDot(haveTip, tip);
            if (!haveTip || !confirmEdge) return;

            int index = (int)_step - 1;
            _points[index] = tip;
            AddDot(tip);
            if (_step == Step.Right) Complete();
            else
            {
                _step = _step == Step.Center ? Step.Top : Step.Right;
                Show(Titles[(int)_step], Bodies[(int)_step]);
            }
        }

        // ------------------------------------------------------------------ flow

        private void Begin()
        {
            ClearDots();
            _step = Step.Center;
            Show(Titles[1], Bodies[1]);
        }

        private void Complete()
        {
            if (!MarkerAlignment.PoseFromThreePoints(_points[0], _points[1], _points[2], out Pose pose))
            {
                ClearDots();
                _step = Step.Center;
                Show(Titles[1], "Those points were too close or in a line. " + Bodies[1]);
                return;
            }
            Alignment.SetMarkerPose(pose, true);
            Finish("Machine aligned and locked. Y restarts alignment.", true);
        }

        private void Finish(string message, bool success)
        {
            _step = Step.Idle;
            ClearDots();
            if (_tip != null) _tip.SetActive(false);
            DismissCard();
            try
            {
                SpatialPresenter.GetOrCreate().ShowText(new TextSpec
                {
                    Channel = SpatialChannels.Notes,
                    Title = success ? "Aligned" : "Alignment",
                    Body = message,
                    Tone = success ? Tone.Success : Tone.Notice,
                    ChipText = "Align",
                    Intent = PlacementIntent.Reading,
                    Seconds = 6
                });
            }
            catch (System.Exception ex) { Debug.LogWarning("[HeadsetMarkerAligner] " + ex.Message); }
        }

        private void Show(string title, string body)
        {
            var presenter = SpatialPresenter.GetOrCreate();
            if (_card == null || _card.Removing)
            {
                _card = presenter.ShowText(new TextSpec
                {
                    Channel = "align",
                    Title = title,
                    Body = body,
                    Tone = Tone.Direction,
                    ChipText = "Align",
                    Intent = PlacementIntent.Reading,
                    Lifetime = LifetimeMode.UntilDismissed
                });
            }
            else
            {
                _card.SetContent(title, body, "B cancels", Tone.Direction, "Align");
            }
        }

        private void DismissCard()
        {
            if (_card != null && SpatialPresenter.Instance != null) SpatialPresenter.Instance.Dismiss(_card);
            _card = null;
        }

        // ------------------------------------------------------------------ input

        /// <summary>World position of the touching tip (controller first, tracked hand second) and whether confirm is held.</summary>
        private bool TryReadTip(out Vector3 worldTip, out bool confirm)
        {
            worldTip = default;
            confirm = false;
            Transform space = _origin.Origin != null ? _origin.Origin.transform : _origin.transform;

            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (right.isValid &&
                right.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos) &&
                right.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot) &&
                right.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked)
            {
                worldTip = space.TransformPoint(pos + rot * Vector3.forward * ControllerTipForward);
                confirm = right.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigger) && trigger;
                return true;
            }

            if (_hands == null && Time.unscaledTime >= _nextHandLookup)
            {
                _nextHandLookup = Time.unscaledTime + 1f;
                var list = new List<XRHandSubsystem>();
                SubsystemManager.GetSubsystems(list);
                if (list.Count > 0) _hands = list[0];
            }
            if (_hands != null && _hands.running)
            {
                var hand = _hands.rightHand;
                if (hand.isTracked &&
                    hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose index) &&
                    hand.GetJoint(XRHandJointID.ThumbTip).TryGetPose(out Pose thumb))
                {
                    worldTip = space.TransformPoint(index.position);
                    confirm = Vector3.Distance(index.position, thumb.position) < PinchDistance;
                    return true;
                }
            }
            return false;
        }

        private static void ReadButtons(out bool cancel, out bool restart)
        {
            cancel = restart = false;
            var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (right.isValid && right.TryGetFeatureValue(CommonUsages.secondaryButton, out bool b)) cancel = b;   // B
            var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (left.isValid && left.TryGetFeatureValue(CommonUsages.secondaryButton, out bool y)) restart = y;    // Y
        }

        // ------------------------------------------------------------------ feedback dots

        private GameObject MakeDot(Color color, float size)
        {
            var go = new GameObject("AlignDot", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = SymbolMeshes.Dot();
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = SpatialStyle.SymbolMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.SetColor("_Color", color);
            mr.SetPropertyBlock(_mpb);
            go.transform.localScale = Vector3.one * size;
            return go;
        }

        private void UpdateTipDot(bool have, Vector3 tip)
        {
            if (_tip == null) _tip = MakeDot(new Color(1f, 0.54f, 0.12f, 0.9f), 0.012f);
            _tip.SetActive(have);
            if (have) _tip.transform.position = tip;
        }

        private void AddDot(Vector3 where)
        {
            var dot = MakeDot(new Color(0.29f, 0.87f, 0.5f, 0.95f), 0.014f);
            dot.transform.position = where;
            _dots.Add(dot);
        }

        private void ClearDots()
        {
            foreach (var d in _dots) if (d != null) Destroy(d);
            _dots.Clear();
        }

        private void Cleanup()
        {
            ClearDots();
            if (_tip != null) Destroy(_tip);
            DismissCard();
        }
    }
}
