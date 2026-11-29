using UnityEngine;

namespace Arture.Spatial
{
    /// <summary>
    /// Coach "ghost hand" (Osso VR style): a translucent hand at the target performing the motion: press, grab, twist,
    /// pull or point. Built from procedural capsules (no downloaded model), so it scales and tints freely.
    /// Local frame of the rig: fingers along +Y, palm facing -Z.
    /// </summary>
    public sealed class HandIndicator : SymbolIndicator
    {
        private sealed class Finger
        {
            public Transform[] Joints;
            public float CurlScale = 1f;
        }

        private Transform _rig;
        private Finger[] _fingers;
        private Finger _thumb;

        public override void Build()
        {
            Kind = IndicatorKind.Hand;
            base.Build();
        }

        protected override void BuildVisual()
        {
            BaseSize = 0.19f;
            var rig = new GameObject("GhostHand");
            rig.transform.SetParent(Visual, false);
            _rig = rig.transform;
            Color ghost = SpatialStyle.Ghost;

            var palm = new GameObject("Palm");
            palm.transform.SetParent(_rig, false);
            AddMesh(palm.transform, SymbolMeshes.Palm(), ghost);

            float[] xs = { 0.03f, 0.01f, -0.01f, -0.03f };
            float[][] lengths =
            {
                new[] { 0.042f, 0.026f, 0.02f },
                new[] { 0.046f, 0.029f, 0.021f },
                new[] { 0.043f, 0.027f, 0.02f },
                new[] { 0.034f, 0.021f, 0.018f }
            };
            _fingers = new Finger[4];
            for (int f = 0; f < 4; f++)
                _fingers[f] = BuildFinger(_rig, new Vector3(xs[f], 0.09f, 0f), Quaternion.identity, lengths[f], 0.0085f, ghost);

            _thumb = BuildFinger(_rig, new Vector3(0.042f, 0.025f, -0.008f), Quaternion.Euler(0f, 0f, -48f), new[] { 0.034f, 0.026f }, 0.0095f, ghost);
            _thumb.CurlScale = 0.6f;
        }

        private Finger BuildFinger(Transform parent, Vector3 root, Quaternion rotation, float[] lengths, float radius, Color color)
        {
            var finger = new Finger { Joints = new Transform[lengths.Length] };
            Transform p = parent;
            Vector3 offset = root;
            for (int i = 0; i < lengths.Length; i++)
            {
                var joint = new GameObject("Joint" + i).transform;
                joint.SetParent(p, false);
                joint.localPosition = offset;
                if (i == 0) joint.localRotation = rotation;
                var seg = new GameObject("Bone");
                seg.transform.SetParent(joint, false);
                AddMesh(seg.transform, SymbolMeshes.Capsule(lengths[i], radius * (1f - i * 0.08f)), color);
                finger.Joints[i] = joint;
                p = joint;
                offset = new Vector3(0f, lengths[i], 0f);
            }
            return finger;
        }

        /// <summary>0 = open, 1 = fist. Index curl separately for pointing poses.</summary>
        private void SetCurl(float others, float index, float thumb)
        {
            for (int f = 0; f < _fingers.Length; f++)
            {
                float c = f == 0 ? index : others;
                for (int j = 0; j < _fingers[f].Joints.Length; j++)
                    _fingers[f].Joints[j].localRotation = Quaternion.Euler(-c * (j == 0 ? 70f : 85f), 0f, 0f);
            }
            for (int j = 0; j < _thumb.Joints.Length; j++)
            {
                var baseRot = j == 0 ? Quaternion.Euler(0f, 0f, -48f) : Quaternion.identity;
                _thumb.Joints[j].localRotation = baseRot * Quaternion.Euler(-thumb * 55f, 0f, 0f);
            }
        }

        protected override void Pose(Transform head, float t, float dt)
        {
            Vector3 p = Point, n = Normal;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(head.up, n);
            up.Normalize();
            float scale = Size / 0.19f;
            float cycle = Mathf.Repeat(t / 1.6f, 1f);
            float wave = 0.5f - 0.5f * Mathf.Cos(cycle * Mathf.PI * 2f); // 0 → 1 → 0

            // "Palm forward" for finger-first poses; on a horizontal surface use the viewer's forward instead of world up.
            Vector3 palmForward = Mathf.Abs(Vector3.Dot(n, Vector3.up)) > 0.9f
                ? Vector3.ProjectOnPlane(head.forward, n).normalized
                : Vector3.ProjectOnPlane(Vector3.up, n).normalized;

            Vector3 pos;
            Quaternion rot;
            switch (Spec.Hand)
            {
                case HandVariant.Press:
                    // Fingers toward the surface, palm down; the index fingertip (~0.18 m along +Y) taps the point.
                    SetCurl(0.95f, 0.05f, 0.7f);
                    rot = Quaternion.LookRotation(palmForward, -n);
                    pos = p + n * ((0.2f + 0.03f * (1f - wave)) * scale);
                    break;
                case HandVariant.Grab:
                    SetCurl(wave * 0.85f, wave * 0.85f, wave * 0.8f);
                    rot = Quaternion.LookRotation(n, up);
                    pos = p + n * ((0.05f + 0.04f * (1f - wave)) * scale) - up * (0.06f * scale);
                    break;
                case HandVariant.Twist:
                    SetCurl(0.6f, 0.6f, 0.55f);
                    float angle = Mathf.Sin(t * Mathf.PI * 2f / 1.6f) * 35f;
                    rot = Quaternion.AngleAxis(angle, n) * Quaternion.LookRotation(palmForward, -n);
                    pos = p + n * (0.17f * scale);
                    break;
                case HandVariant.Pull:
                    SetCurl(0.85f, 0.85f, 0.75f);
                    rot = Quaternion.LookRotation(n, up);
                    pos = p + n * ((0.04f + 0.07f * wave) * scale) - up * (0.06f * scale);
                    break;
                default: // Point
                    SetCurl(0.95f, 0f, 0.7f);
                    Vector3 from = p + n * (0.16f * scale) + up * (0.08f * scale);
                    rot = Quaternion.LookRotation(Vector3.Cross(head.right, (p - from).normalized), (p - from).normalized);
                    pos = from + (p - from).normalized * (0.015f * wave * scale);
                    break;
            }

            Visual.SetPositionAndRotation(pos, rot);
            Visual.localScale = Vector3.one * scale;
        }

        public override string Describe() => SymbolSpec != null ? SymbolSpec.Describe() : "hand";
    }
}
