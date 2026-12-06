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

        [Header("Slide (pressed flat)")]
        [Tooltip("Extra squash on top of the controller's press while sliding (+ flatter).")]
        [SerializeField, Range(-0.2f, 0.2f)] private float _slideExtraPress = 0f;
        [Tooltip("Splat when the box presses down to slide.")]
        [SerializeField, Min(0f)] private float _slidePressKick = 2f;
        [Tooltip("Stretch pop when it stands back up.")]
        [SerializeField, Min(0f)] private float _slideReleaseKick = 4.5f;
        [Tooltip("Top trails back with slide speed, metres per 1 m/s.")]
        [SerializeField, Min(0f)] private float _slideLagPerSpeed = 0.035f;
        [Tooltip("Friction jitter while sliding.")]
        [SerializeField, Min(0f)] private float _slideJitter = 0.018f;

        [Header("Bulge (middle swells / pinches)")]
        [SerializeField, Min(0f)] private float _bulge = 0.9f;
        [Tooltip("SLIDE ONLY. Where the mass goes when pressed: 0 = middle swells (barrel), 1 = spreads at the base. Normal tumbles always use the barrel.")]
        [SerializeField, Range(0f, 1f)] private float _squashToBase = 1f;
        [Tooltip("Top narrows when squashed (trapezoid), per unit of squash.")]
        [SerializeField, Min(0f)] private float _squashTaper = 0.4f;
        [Tooltip("Sides pulled in when squashed (concave 'skirt' look), per unit of squash.")]
        [SerializeField, Min(0f)] private float _squashPinch = 0.35f;
        [Tooltip("Height of the deepest point of the inward curve (0 floor .. 1 top).")]
        [SerializeField, Range(0.2f, 0.9f)] private float _pinchHeight = 0.62f;
        [Tooltip("How wide/soft the inward curve is (fraction of the height).")]
        [SerializeField, Range(0.08f, 0.6f)] private float _pinchSoftness = 0.25f;

        [Header("Mesh deformation")]
        [Tooltip("Deform the mesh vertices directly (smooth curves at any height). Off = old 3x3x3 lattice bones.")]
        [SerializeField] private bool _vertexDeform = false;
        [Tooltip("How much wider the base gets (relative to Bulge).")]
        [SerializeField, Min(0f)] private float _baseSpread = 0.7f;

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
        private float _squashCap;
        private float _slideShape;      // 0 = classic squash, 1 = slide 'skirt' shape
        private Mesh _deformMesh;
        private Transform _deformTransform;
        private Vector3[] _restVertices, _workVertices;
        private SkinnedMeshRenderer _skin;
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
            if (_vertexDeform && Application.isPlaying) SetupVertexMesh();
        }

        private void OnEnable()
        {
            if (!_controller) return;
            _controller.Impact += OnImpact;
            _controller.FlipStarted += OnFlipStarted;
            _controller.SlideStarted += OnSlideStarted;
            _controller.SlideEnded += OnSlideEnded;
        }

        private void OnDisable()
        {
            if (_controller)
            {
                _controller.Impact -= OnImpact;
                _controller.FlipStarted -= OnFlipStarted;
                _controller.SlideStarted -= OnSlideStarted;
                _controller.SlideEnded -= OnSlideEnded;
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

        private void OnSlideStarted() { _squashVelocity += _slidePressKick; _slideShape = 1f; }
        private void OnSlideEnded() => _squashVelocity -= _slideReleaseKick;

        private void LateUpdate()
        {
            if (_bones.Count == 0 && _latticeRoot) CollectBones(); // e.g. after a script reload in play mode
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
            bool sliding = _controller && _controller.IsSliding;
            _slideShape = sliding ? 1f : Mathf.MoveTowards(_slideShape, 0f, dt * 4f); // fades out while it pops back up
            if (sliding && _body)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(_controller.Forward, _up).normalized;
                lagTarget += -fwd * (Vector3.Dot(_body.linearVelocity, fwd) * _slideLagPerSpeed); // jelly top trails the slide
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
            if (sliding)
                squashTarget = _controller.SlidePress + _slideExtraPress
                             + Mathf.Sin(Time.time * 41f) * _slideJitter * Mathf.Clamp01(_controller.SlideSpeed01); // rubbing on the floor
            float yawTarget = 0f, rollTarget = 0f;
            if (_body && _controller && (_controller.State == ParcelTumbleController.TumbleState.Hop || sliding))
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
            _squashCap = sliding ? Mathf.Max(_maxSquash, squashTarget + 0.12f) : Mathf.MoveTowards(_squashCap, _maxSquash, dt * 1.5f);
            _squash = Mathf.Clamp(_squash, -_maxStretch, Mathf.Max(_maxSquash, _squashCap));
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
            // Normal movement = the original lattice bones (the feel Taras tuned). Vertex deformation only while the slide shape is on.
            bool vertexMode = _deformMesh && _slideShape > 0f;
            SetVertexMode(vertexMode);
            if (vertexMode) { ApplyVertices(); return; }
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
                float sideScale;
                if (_squash > 0f)
                {
                    // Squash: mass settles down onto the floor — wide base, narrower top.
                    float baseWeight = (1f - h01) * (1f - h01);                    // flares out at the floor like a skirt
                    float toBase = _squashToBase * _slideShape;
                    float profile = Mathf.Lerp(middle, baseWeight * _baseSpread, toBase);
                    sideScale = scaleSide * (1f + _bulge * _squash * profile)
                              * (1f - _squashTaper * _squash * h01 * toBase)
                              * (1f - _squashPinch * _squash * middle * toBase);   // waist pulled in: concave sides
                }
                else sideScale = scaleSide * (1f + _bulge * _squash * middle); // stretch: waist pinches in the middle
                Vector3 moved = _up * (along * scaleUp) + side * sideScale + _lag * (h01 * h01);
                _bones[i].position = centre + floor + moved;
            }
        }

        /// <summary>Side scale at height h01 (0 floor .. 1 top) for the current squash.</summary>
        private float SideScale(float h01, float scaleSide)
        {
            float middle = 4f * h01 * (1f - h01);
            if (_squash <= 0f) return scaleSide * (1f + _bulge * _squash * middle); // stretch: waist pinches in the middle
            float baseWeight = (1f - h01) * (1f - h01);                               // flares out at the floor like a skirt
            float toBase = _squashToBase * _slideShape;                               // slide-only shape; normal tumbles keep the classic barrel
            float profile = Mathf.Lerp(middle, baseWeight * _baseSpread, toBase);
            float x = (h01 - _pinchHeight) / _pinchSoftness;
            float pinch = Mathf.Exp(-x * x);                                         // soft inward curve, deepest at _pinchHeight
            return scaleSide * (1f + _bulge * _squash * profile)
                             * (1f - _squashTaper * _squash * h01 * toBase)
                             * (1f - _squashPinch * _squash * pinch * toBase);
        }

        /// <summary>Replace the skinned mesh with a plain mesh we deform per vertex (same look at rest).</summary>
        private void SetupVertexMesh()
        {
            _skin = GetComponentInChildren<SkinnedMeshRenderer>();
            if (!_skin) return;
            for (int i = 0; i < _bones.Count; i++) _bones[i].localPosition = _rest[i];
            var baked = new Mesh { name = _skin.sharedMesh.name + "_Deformed" };
            _skin.BakeMesh(baked, true);
            baked.MarkDynamic();
            var go = new GameObject(_skin.name + "_Deformed");
            _deformTransform = go.transform;
            _deformTransform.SetParent(_skin.transform.parent, false);
            _deformTransform.localPosition = _skin.transform.localPosition;
            _deformTransform.localRotation = _skin.transform.localRotation;
            _deformTransform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = baked;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = _skin.sharedMaterials;
            r.shadowCastingMode = _skin.shadowCastingMode;
            r.receiveShadows = _skin.receiveShadows;
            r.enabled = false;            // starts hidden: lattice bones drive normal movement
            _deformMesh = baked;
            _restVertices = baked.vertices;
            _workVertices = new Vector3[_restVertices.Length];
        }

        private bool _vertexActive;
        private MeshRenderer _deformRenderer;

        private void SetVertexMode(bool on)
        {
            if (!_deformMesh || on == _vertexActive) return;
            _vertexActive = on;
            if (!_deformRenderer) _deformRenderer = _deformTransform.GetComponent<MeshRenderer>();
            _deformRenderer.enabled = on;
            _skin.enabled = !on;
        }

        private void ApplyVertices()
        {
            Vector3 centre = _deformTransform.position;
            float half = 0f;
            for (int i = 0; i < _restVertices.Length; i++)
                half = Mathf.Max(half, Mathf.Abs(Vector3.Dot(_deformTransform.TransformVector(_restVertices[i]), _up)));
            if (half < 1e-4f) return;
            Vector3 floor = -_up * half;
            float scaleUp = 1f - _squash;
            float scaleSide = 1f / Mathf.Sqrt(Mathf.Max(0.2f, scaleUp));
            for (int i = 0; i < _restVertices.Length; i++)
            {
                Vector3 dd = _deformTransform.TransformVector(_restVertices[i]) - floor;
                float along = Vector3.Dot(dd, _up);
                Vector3 side = dd - _up * along;
                float h01 = Mathf.Clamp01(along / (2f * half));
                Vector3 moved = _up * (along * scaleUp) + side * SideScale(h01, scaleSide) + _lag * (h01 * h01);
                _workVertices[i] = _deformTransform.InverseTransformPoint(centre + floor + moved);
            }
            _deformMesh.vertices = _workVertices;
            _deformMesh.RecalculateNormals();
            _deformMesh.RecalculateBounds();
        }

        private void RestorePose()
        {
            if (_deformMesh && _restVertices != null) { _deformMesh.vertices = _restVertices; _deformMesh.RecalculateNormals(); }
            for (int i = 0; i < _bones.Count; i++)
                if (_bones[i]) _bones[i].localPosition = _rest[i];
            _squash = _squashVelocity = 0f;
            _lag = _lagVelocity = Vector3.zero;
            _yaw = _yawVelocity = _roll = _rollVelocity = 0f;
            if (_visual) _visual.localRotation = _visualRest;
        }
    }
}
