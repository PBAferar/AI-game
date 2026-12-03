using System.Collections.Generic;
using UnityEngine;

namespace ParcelEscape
{
    /// <summary>
    /// Layers 2-3 of the stylized parcel: cartoon deformation, visual only (the collider never changes).
    /// Drives the 3x3x3 lattice bones (L_ijk) of the parcel rig in WORLD axes, so it works whatever face is down:
    ///  - squash on impact / stretch on push-off and in the air, volume preserved, anchored at the floor;
    ///  - bulge: the middle swells when squashed and pinches in when stretched;
    ///  - slinky lag: the top trails behind the rotation and overshoots after landing (spring).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class ParcelSquashStretch : MonoBehaviour
    {
        [SerializeField] private ParcelTumbleController _controller;
        [SerializeField] private Transform _latticeRoot;

        [Header("Squash / stretch (spring)")]
        [Tooltip("Squash added per 1 m/s of landing speed.")]
        [SerializeField, Min(0f)] private float _impactSquash = 1.3f;
        [Tooltip("Stretch kick when a push / tumble starts.")]
        [SerializeField, Min(0f)] private float _pushStretch = 1.2f;
        [SerializeField, Min(1f)] private float _squashStiffness = 260f;
        [Tooltip("Lower = more wobbles after a hit.")]
        [SerializeField, Min(0f)] private float _squashDamping = 9f;
        [SerializeField, Range(0.05f, 0.6f)] private float _maxSquash = 0.35f;
        [SerializeField, Range(0.05f, 0.6f)] private float _maxStretch = 0.3f;

        [Tooltip("How stretched the box is while a fan carries it up.")]
        [SerializeField, Range(0f, 0.4f)] private float _liftStretch = 0.15f;
        [Tooltip("Crouch (squash) on the fan just before the pop.")]
        [SerializeField, Range(0f, 0.4f)] private float _liftCrouch = 0.25f;

        [Header("Bulge (middle swells / pinches)")]
        [SerializeField, Min(0f)] private float _bulge = 0.9f;

        [Header("Slinky lag (top trails the rotation)")]
        [SerializeField, Min(0f)] private float _lagFromSpin = 0.035f;
        [Tooltip("Top trails sideways motion (lane change lean).")]
        [SerializeField, Min(0f)] private float _lagFromSideSpeed = 0.03f;
        [SerializeField, Min(1f)] private float _lagStiffness = 170f;
        [SerializeField, Min(0f)] private float _lagDamping = 6f;
        [SerializeField, Range(0f, 0.6f)] private float _maxLag = 0.3f;

        [Header("Lane change lean (visual only)")]
        [Tooltip("The model turns its nose toward the flight direction (fraction of the real angle).")]
        [SerializeField, Range(0f, 1f)] private float _yawToFlight = 0.6f;
        [SerializeField, Range(0f, 60f)] private float _maxYaw = 30f;
        [Tooltip("Bank into the lane change, degrees per 1 m/s of sideways speed.")]
        [SerializeField, Min(0f)] private float _rollPerSpeed = 4f;
        [SerializeField, Range(0f, 45f)] private float _maxRoll = 18f;
        [SerializeField, Min(1f)] private float _leanStiffness = 140f;
        [SerializeField, Min(0f)] private float _leanDamping = 24f;
        [SerializeField] private Transform _visual;

        [Header("Debug")]
        [SerializeField] private bool _enabledInEditMode;

        private readonly List<Transform> _bones = new List<Transform>();
        private readonly List<Vector3> _rest = new List<Vector3>();
        private Rigidbody _body;
        private float _squash;          // + squashed, - stretched
        private float _squashVelocity;
        private Vector3 _lag;           // world offset of the top, perpendicular to up
        private Vector3 _lagVelocity;
        private Vector3 _up = Vector3.up;
        private Quaternion _visualRest = Quaternion.identity;
        private float _yaw, _yawVelocity, _roll, _rollVelocity;

        public float Squash => _squash;

        private void Awake()
        {
            if (!_controller) _controller = GetComponent<ParcelTumbleController>();
            _body = GetComponent<Rigidbody>();
            CollectBones();
        }

        private void OnEnable()
        {
            if (!_controller) return;
            _controller.Impact += OnImpact;
            _controller.FlipStarted += OnFlipStarted;
        }

        private void OnDisable()
        {
            if (_controller)
            {
                _controller.Impact -= OnImpact;
                _controller.FlipStarted -= OnFlipStarted;
            }
            RestorePose();
        }

        private void CollectBones()
        {
            _bones.Clear();
            _rest.Clear();
            if (!_latticeRoot)
            {
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    if (t.name == "Root" && t.parent && t.parent.name.Contains("Rig")) { _latticeRoot = t; break; }
            }
            if (!_latticeRoot) { Debug.LogWarning("[ParcelSquashStretch] Lattice root not found", this); enabled = false; return; }

            foreach (Transform t in _latticeRoot)
            {
                if (!t.name.StartsWith("L_")) continue;
                _bones.Add(t);
                _rest.Add(t.localPosition);
            }

            if (!_visual) _visual = transform.Find("Model");
            if (_visual) _visualRest = _visual.localRotation;

            var skin = GetComponentInChildren<SkinnedMeshRenderer>();
            if (skin)
            {
                Bounds b = skin.localBounds;
                b.extents *= 1.6f; // room for the deformation, no culling pops
                skin.localBounds = b;
            }
        }

        private void OnImpact(float speed, Vector3 normal)
        {
            _squashVelocity += speed * _impactSquash;
        }

        private void OnFlipStarted(Vector3 direction, float duration)
        {
            _squashVelocity -= _pushStretch;
        }

        private void LateUpdate()
        {
            if (_bones.Count == 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // -- frame: up = the floor we stand on (world), smoothed
            Vector3 targetUp = _controller && _controller.Grounded ? _controller.GroundNormal : Vector3.up;
            _up = Vector3.Slerp(_up, targetUp, 1f - Mathf.Exp(-dt * 12f)).normalized;

            // -- squash spring (semi-implicit Euler, a few substeps for stability)
            int steps = Mathf.CeilToInt(dt / 0.005f);
            float h = dt / steps;
            Vector3 spin = _body ? _body.angularVelocity : Vector3.zero;
            Vector3 lagTarget = -Vector3.Cross(spin, _up) * _lagFromSpin;            // top trails the rotation
            if (_body && _controller)
            {
                Vector3 v = Vector3.ProjectOnPlane(_body.linearVelocity, _up);
                Vector3 fwd = Vector3.ProjectOnPlane(_controller.Forward, _up).normalized;
                Vector3 sideways = v - fwd * Vector3.Dot(v, fwd);
                lagTarget += -sideways * _lagFromSideSpeed;
            }
            lagTarget = Vector3.ProjectOnPlane(lagTarget, _up);
            lagTarget = Vector3.ClampMagnitude(lagTarget, _maxLag);
            float squashTarget = 0f;
            if (_controller && _controller.IsLaunching)
            {
                if (_controller.LiftAnticipating) squashTarget = _liftCrouch;                 // crouch on the fan
                else squashTarget = -_liftStretch * _controller.LiftSpeed01                  // stretched by speed: pop / drop, relaxed at the apex
                     + Mathf.Sin(Time.time * 13f) * 0.025f * (1f - _controller.LiftProgress); // light jelly
            }
            float yawTarget = 0f, rollTarget = 0f;
            if (_body && _controller && _controller.State == ParcelTumbleController.TumbleState.Hop)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(_controller.Forward, _up).normalized;
                Vector3 v = Vector3.ProjectOnPlane(_body.linearVelocity, _up);
                Vector3 right = Vector3.Cross(_up, fwd);
                float side = Vector3.Dot(v, right);
                float ahead = Mathf.Max(0.5f, Vector3.Dot(v, fwd));
                yawTarget = Mathf.Clamp(Mathf.Atan2(side, ahead) * Mathf.Rad2Deg * _yawToFlight, -_maxYaw, _maxYaw);
                rollTarget = Mathf.Clamp(-side * _rollPerSpeed, -_maxRoll, _maxRoll);
            }
            for (int i = 0; i < steps; i++)
            {
                _yawVelocity += (_leanStiffness * (yawTarget - _yaw) - _leanDamping * _yawVelocity) * h;
                _yaw += _yawVelocity * h;
                _rollVelocity += (_leanStiffness * (rollTarget - _roll) - _leanDamping * _rollVelocity) * h;
                _roll += _rollVelocity * h;
                _squashVelocity += (-_squashStiffness * (_squash - squashTarget) - _squashDamping * _squashVelocity) * h;
                _squash += _squashVelocity * h;
                _lagVelocity += (_lagStiffness * (lagTarget - _lag) - _lagDamping * _lagVelocity) * h;
                _lag += _lagVelocity * h;
            }
            _squash = Mathf.Clamp(_squash, -_maxStretch, _maxSquash);
            _lag = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(_lag, _up), _maxLag);

            ApplyLean();
            Apply();
        }

        /// <summary>Extra visual rotation of the model around the box centre (world axes). Physics never sees it.</summary>
        private void ApplyLean()
        {
            if (!_visual) return;
            _visual.localRotation = _visualRest;
            if (Mathf.Abs(_yaw) < 0.01f && Mathf.Abs(_roll) < 0.01f) return;
            Vector3 fwd = _controller ? Vector3.ProjectOnPlane(_controller.Forward, _up).normalized : transform.forward;
            Quaternion extra = Quaternion.AngleAxis(_yaw, _up) * Quaternion.AngleAxis(_roll, fwd);
            _visual.rotation = extra * _visual.rotation;
        }

        private void Apply()
        {
            Vector3 centre = _latticeRoot.position;
            float half = 0f;
            for (int i = 0; i < _bones.Count; i++)
                half = Mathf.Max(half, Mathf.Abs(Vector3.Dot(_latticeRoot.TransformVector(_rest[i]), _up)));
            if (half < 1e-4f) return;

            Vector3 floor = -_up * half;                       // anchor: the face on the ground stays put
            float scaleUp = 1f - _squash;
            float scaleSide = 1f / Mathf.Sqrt(Mathf.Max(0.2f, scaleUp)); // volume preservation

            for (int i = 0; i < _bones.Count; i++)
            {
                Vector3 d = _latticeRoot.TransformVector(_rest[i]) - floor;
                float along = Vector3.Dot(d, _up);
                Vector3 side = d - _up * along;
                float h01 = Mathf.Clamp01(along / (2f * half));    // 0 floor .. 1 top
                float middle = 4f * h01 * (1f - h01);              // 0 at floor/top, 1 in the middle
                float sideScale = scaleSide * (1f + _bulge * _squash * middle);
                Vector3 moved = _up * (along * scaleUp) + side * sideScale + _lag * (h01 * h01);
                _bones[i].position = centre + floor + moved;
            }
        }

        private void RestorePose()
        {
            for (int i = 0; i < _bones.Count; i++)
                if (_bones[i]) _bones[i].localPosition = _rest[i];
            _squash = _squashVelocity = 0f;
            _lag = _lagVelocity = Vector3.zero;
            _yaw = _yawVelocity = _roll = _rollVelocity = 0f;
            if (_visual) _visual.localRotation = _visualRest;
        }
    }
}
