using System;
using UnityEngine;
using UnityEngine.InputSystem;
using ParcelEscape.Track;

namespace ParcelEscape
{
    /// <summary>
    /// Layer 1 of the stylized parcel physics: rhythmic edge-to-edge tumbles ("slinky" beat),
    /// swipe = one tumble sideways, no yaw drift, face snapping, no wall bounce, fall = death.
    /// Rigidbody stays dynamic (gravity, contacts, walls work), the controller only steers velocities.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public sealed class ParcelTumbleController : MonoBehaviour, IParcelHeading
    {
        public enum TumbleState { Rest, Flip, Hop, Air, Slide }

        [Header("Track")]
        [SerializeField] private TrackPath _track;
        [SerializeField] private Vector3 _fallbackForward = Vector3.forward;
        [Tooltip("Use whichever track is under the box (several tracks / levels, e.g. after a fan launch).")]
        [SerializeField] private bool _autoSwitchTracks = true;

        [Header("Rhythm (slinky)")]
        [SerializeField] private bool _autoForward = true;
        [Tooltip("Time of one forward tumble, seconds.")]
        [SerializeField, Min(0.05f)] private float _flipDuration = 0.18f;
        [Tooltip("Pause on a face between tumbles — the 'beat'.")]
        [SerializeField, Min(0f)] private float _restTime = 0.03f;
        [Tooltip("From this angle the tumble brakes before touching the next face.")]
        [SerializeField, Range(45f, 89f)] private float _brakeAngle = 70f;
        [Tooltip("Rotation speed at touchdown, as a fraction of the cruise speed. Lower = softer landing.")]
        [SerializeField, Range(0.1f, 1f)] private float _landingSpeed = 0.45f;
        [Tooltip("How strictly the body follows the ideal edge pivot motion (per physics step).")]
        [SerializeField, Range(0.05f, 1f)] private float _flipGrip = 0.85f;
        [SerializeField] private bool _stopAtObstacles = true;

        [Header("Push = hop (forward)")]
        [Tooltip("Height of the little hop each push gives. 0 = plain tumble on the floor.")]
        [SerializeField, Min(0f)] private float _hopHeight = 0.45f;
        [Tooltip("How many faces the box turns per push (1 face = one box length forward).")]
        [SerializeField, Range(1, 4)] private int _facesPerPush = 2;
        [SerializeField, Range(0.05f, 1f)] private float _hopSpinGrip = 0.5f;

        [Header("Jump (swipe up / W / Up)")]
        [Tooltip("How high the box centre rises. 1.5 clears a 0.7 m barrier and reaches a window 1.0-2.6 m.")]
        [SerializeField, Min(0.1f)] private float _jumpHeight = 1.5f;
        [Tooltip("Jump length in box lengths.")]
        [SerializeField, Min(0.5f)] private float _jumpLength = 4f;
        [Tooltip("Quarter-turns during the jump (4 = one full somersault).")]
        [SerializeField, Range(0, 8)] private int _jumpFaces = 4;
        [Tooltip("A jump pressed mid-hop is kept this long and fires on the next touchdown.")]
        [SerializeField, Min(0f)] private float _jumpBuffer = 0.9f;
        [Tooltip("Pressed right after a hop took off: turn that hop into the jump instead of waiting.")]
        [SerializeField, Min(0f)] private float _jumpTakeoffGrace = 0.1f;
        [Tooltip("Runner-style assist: if a low barrier / window wall is ahead, stretch the jump so its highest point is right above it.")]
        [SerializeField] private bool _jumpAssist = true;
        [Tooltip("How far ahead the assist looks, metres.")]
        [SerializeField, Min(1f)] private float _jumpAssistRange = 7f;
        [Tooltip("Longest assisted jump, in box lengths.")]
        [SerializeField, Min(1f)] private float _jumpAssistMaxLength = 7f;

        [Header("Slide (swipe down / S / Down)")]
        [Tooltip("Speed the slide starts with, m/s (a faster run-up keeps its own speed).")]
        [SerializeField, Min(0.5f)] private float _slideStartSpeed = 8f;
        [Tooltip("Extra speed the slide gains right after the press (a 'whoosh' to shoot under obstacles), m/s.")]
        [SerializeField, Min(0f)] private float _slideBoost = 2.5f;
        [Tooltip("How long the slide speeds up, seconds.")]
        [SerializeField, Min(0.01f)] private float _slideBoostTime = 0.2f;
        [Tooltip("How long it holds the top speed before slowing down, seconds.")]
        [SerializeField, Min(0f)] private float _slideHoldTime = 0.25f;
        [Tooltip("How fast the slide slows down after the hold, m/s per second.")]
        [SerializeField, Min(0f)] private float _slideFriction = 9f;
        [Tooltip("Below this speed the box pops back up (never while something is overhead).")]
        [SerializeField, Min(0.1f)] private float _slideMinSpeed = 2.5f;
        [Tooltip("Collider height while pressed flat, fraction of the box (0.5 = half).")]
        [SerializeField, Range(0.3f, 0.95f)] private float _slidePressHeight = 0.72f;
        [Tooltip("A swipe down is kept this long (e.g. made mid-hop) and fires as soon as possible.")]
        [SerializeField, Min(0f)] private float _slideBuffer = 0.5f;
        [Tooltip("Swipe down in the air slams the box to the floor at this speed, m/s, then it slides.")]
        [SerializeField, Min(1f)] private float _slamSpeed = 14f;
        [SerializeField, Min(1f)] private float _slamAcceleration = 140f;

        [Header("Bonk (hit an obstacle wall)")]
        [Tooltip("Hitting an obstacle wall knocks the box back with a cartoon backflip.")]
        [SerializeField] private bool _bonkEnabled = true;
        [SerializeField, Min(0.1f)] private float _bonkHeight = 0.6f;
        [Tooltip("Quarter-turns during the knock-back. Each 90° reads as one tumble on a cube: 2 = two tumbles.")]
        [SerializeField, Range(1, 12)] private int _bonkFaces = 2;
        [Tooltip("How far back the box flies, metres.")]
        [SerializeField, Min(0f)] private float _bonkDistance = 1.1f;
        [Tooltip("Only walls with a TrackWall component (metal/glass/wood) trigger the bonk; borders don't.")]
        [SerializeField] private bool _bonkOnlyTrackWalls = true;

        [Header("Lanes (runner steering)")]
        [Tooltip("Swipe/tap changes the target lane; hops fly diagonally into it. Swipes work in the air too.")]
        [SerializeField] private bool _useLanes = true;
        [Tooltip("0 = use the track's lane width (floor width / 3).")]
        [SerializeField, Min(0f)] private float _laneWidthOverride = 0f;
        [SerializeField, Range(1, 5)] private int _laneCount = 3;
        [Tooltip("Max sideways speed when steering into a lane, m/s.")]
        [SerializeField, Min(0.5f)] private float _maxLateralSpeed = 12f;
        [Tooltip("A swipe later than this before touchdown is applied to the next hop.")]
        [SerializeField, Min(0f)] private float _minSteerTime = 0.06f;
        [Tooltip("How fast the sideways speed can change in the air (m/s²). Lower = softer, more floaty lane change.")]
        [SerializeField, Min(1f)] private float _lateralAcceleration = 45f;
        [Tooltip("EXPERIMENTAL: physically tilt the somersault axis toward the flight direction. Off = clean face landings; the diagonal look comes from ParcelSquashStretch (visual lean).")]
        [SerializeField] private bool _spinFollowsFlight = false;

        [Header("Side step (swipe)")]
        [SerializeField, Min(0.05f)] private float _sideFlipDuration = 0.15f;
        [Tooltip("A swipe made during a tumble is kept this long and executed on the next face.")]
        [SerializeField, Min(0f)] private float _inputBuffer = 0.4f;

        [Header("Settle on a face")]
        [SerializeField, Min(0f)] private float _settleStrength = 10f;
        [SerializeField, Range(1f, 30f)] private float _settledAngle = 8f;
        [SerializeField, Range(0f, 1f)] private float _restSlideDamping = 0.3f;
        [Tooltip("If the box can't lie down on a face this long (edge landing, leaning on a wall), it snaps onto the nearest face.")]
        [SerializeField, Min(0.1f)] private float _stuckTime = 0.35f;
        [Tooltip("Lying flat but turned sideways: straighten the heading this fast, degrees per second.")]
        [SerializeField, Min(30f)] private float _headingFixSpeed = 720f;

        [Header("Air")]
        [SerializeField, Min(1f)] private float _fallGravityMultiplier = 1.8f;
        [SerializeField, Min(0f)] private float _airSpinDamping = 3f;
        [SerializeField, Min(0f)] private float _airDelay = 0.12f;

        [Header("Walls")]
        [SerializeField, Range(0f, 1f)] private float _wallBounce = 0f;

        [Header("Death")]
        [Tooltip("Metres below the nearest track point that count as a fall.")]
        [SerializeField, Min(1f)] private float _killDepth = 10f;

        [Header("Input")]
        [SerializeField, Range(0.01f, 0.3f)] private float _swipeScreenFraction = 0.06f;
        [SerializeField, Min(0.05f)] private float _tapMaxTime = 0.25f;
        [Tooltip("Holding a screen half (or A/D) keeps stepping to that side.")]
        [SerializeField] private bool _holdToRepeat = true;
        [Tooltip("How long a press must be held before it counts as 'hold' (repeat lane changes).")]
        [SerializeField, Min(0.05f)] private float _holdDelay = 0.3f;

        [Header("Debug")]
        [SerializeField] private bool _drawDebug = true;

        /// <summary>Ground impact: speed into the surface (m/s) and the surface normal. For squash &amp; stretch.</summary>
        public event Action<float, Vector3> Impact;
        /// <summary>A tumble started: direction and duration.</summary>
        public event Action<Vector3, float> FlipStarted;
        /// <summary>Swipe up / Space — reserved for the jump.</summary>
        public event Action JumpRequested;
        public event Action Died;

        public Vector3 Forward { get; private set; } = Vector3.forward;
        public TumbleState State => _state;
        public bool Grounded => _grounded;
        public Vector3 GroundNormal => _groundNormal;
        public int TargetLane => _targetLane;
        public float LaneWidth => _laneWidthOverride > 0f ? _laneWidthOverride : (_track ? _track.LaneWidth : 2.33f);
        /// <summary>Sideways offset from the track centre line, metres (+ = right).</summary>
        public float Lateral => _lateral;
        public event Action<int> LaneChanged;
        /// <summary>The box hit an obstacle wall and is knocked back.</summary>
        public event Action Bonked;
        public event Action Jumped;
        public bool IsJumping => _isJump && _state == TumbleState.Hop;
        public bool IsLaunching => _isLaunch && _state == TumbleState.Hop;
        /// <summary>0..1 progress of a fan lift.</summary>
        public float LiftProgress => IsLaunching ? Mathf.Clamp01((Time.time - _hopStart) / Mathf.Max(0.01f, _liftDuration)) : 0f;
        /// <summary>True during the crouch before the fan pops the box up.</summary>
        public bool LiftAnticipating => IsLaunching && Time.time - _hopStart < _liftAnticipation;
        public TrackPath CurrentTrack => _track;
        public event Action Launched;
        public event Action SlideStarted;
        public event Action SlideEnded;
        public bool IsSliding => _state == TumbleState.Slide;
        public bool IsSlamming => _slamming;
        /// <summary>Slide speed relative to the start speed (1 = fresh slide, more = boosted).</summary>
        public float SlideSpeed01 => IsSliding ? _slideSpeed / Mathf.Max(0.1f, _slideStartSpeed) : 0f;
        /// <summary>How flat the box is pressed while sliding (visual target for the deformer).</summary>
        public float SlidePress => 1f - _slidePressHeight;

        private Rigidbody _body;
        private BoxCollider _box;
        private TumbleState _state;

        private Vector3 _surfaceForward = Vector3.forward;
        private Vector3 _trackUp = Vector3.up;
        private Vector3 _trackPoint;
        private bool _hasTrackPoint;
        private Vector3 _trackRight = Vector3.right;
        private float _lateral;
        private int _targetLane;
        private bool _lanesReady;

        private int _groundContacts;
        private Vector3 _groundNormalSum;
        private int _wallContacts;
        private Vector3 _wallNormalSum;
        private bool _grounded;
        private Vector3 _groundNormal = Vector3.up;
        private bool _touchingWall;
        private Vector3 _wallNormal;

        private float _restTimer;
        private float _unsettledTimer;
        private bool _recovering;
        private Quaternion _lastFaceRotation = Quaternion.identity;
        private float _airTimer;

        private Vector3 _flipDir;
        private Vector3 _flipAxis;
        private Vector3 _flipPivot;
        private float _flipOmega;
        private float _flipAngle;
        private float _flipTime;
        private float _flipLength;
        private bool _flipIsSide;
        private Vector3 _hopSpin;
        private float _hopStart;
        private Vector3 _hopPrevVelocity;
        private float _hopAngle;
        private float _hopTargetAngle;
        private bool _isBonk;
        private bool _isJump;
        private bool _isLaunch;
        private float _hopLandRise;
        private Vector3 _liftStart, _liftTarget, _liftRight, _liftAnchor;
        private Quaternion _liftUpright;
        private float _liftApexY, _liftDuration, _liftTargetLateral;
        private TrackPath[] _tracks;
        private float _jumpRequestTime = -10f;
        private bool _bonkPending;
        private float _lastImpactTime = -1f;
        private float _slideRequestTime = -10f;
        private float _slideSpeed;
        private float _slideAir;
        private bool _slamming;
        private float _slamStart;
        private bool _pressed;
        private float _slideStart, _slidePeak;
        private PhysicsMaterial _slideMaterial, _savedMaterial;
        private RigidbodyConstraints _savedConstraints;
        private Vector3 _boxSize, _boxCenter;

        private int _pendingSide;
        private float _pendingTime;

        private Vector2 _pointerStart;
        private float _pointerStartTime;
        private bool _pointerDown;
        private int _pointerSide;
        private bool _pointerMoved;
        private int _holdSide;
        private float _keyPressTime;

        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _box = GetComponent<BoxCollider>();
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _body.maxAngularVelocity = 25f;
            _boxSize = _box.size;
            _boxCenter = _box.center;
            _body.centerOfMass = _body.centerOfMass; // lock it: the collider changes size while pressed flat
            _spawnPosition = _body.position;
            _spawnRotation = _body.rotation;
            Vector3 flat = Vector3.ProjectOnPlane(_fallbackForward, Vector3.up);
            if (flat.sqrMagnitude > 1e-4f) Forward = flat.normalized;
            if (!_track) _track = FindFirstObjectByType<TrackPath>();
            _tracks = FindObjectsByType<TrackPath>(FindObjectsSortMode.None);
        }

        // ---------------------------------------------------------------- input

        private void Update()
        {
            Touchscreen touch = Touchscreen.current;
            bool touchActive = false;
            if (touch != null)
            {
                var primary = touch.primaryTouch;
                touchActive = primary.press.isPressed || primary.press.wasReleasedThisFrame;
                if (primary.press.wasPressedThisFrame) PointerDown(primary.position.ReadValue());
                else if (primary.press.isPressed) PointerHeld(primary.position.ReadValue());
                else if (primary.press.wasReleasedThisFrame) PointerUp(primary.position.ReadValue());
            }

            Mouse mouse = Mouse.current;
            if (mouse != null && !touchActive)
            {
                if (mouse.leftButton.wasPressedThisFrame) PointerDown(mouse.position.ReadValue());
                else if (mouse.leftButton.isPressed) PointerHeld(mouse.position.ReadValue());
                else if (mouse.leftButton.wasReleasedThisFrame) PointerUp(mouse.position.ReadValue());
            }

            int keyHold = 0;
            Keyboard keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.aKey.wasPressedThisFrame || keys.leftArrowKey.wasPressedThisFrame) { QueueSide(-1); _keyPressTime = Time.unscaledTime; }
                if (keys.dKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame) { QueueSide(1); _keyPressTime = Time.unscaledTime; }
                bool heldLongEnough = Time.unscaledTime - _keyPressTime > _holdDelay;
                if (heldLongEnough && (keys.aKey.isPressed || keys.leftArrowKey.isPressed)) keyHold = -1;
                else if (heldLongEnough && (keys.dKey.isPressed || keys.rightArrowKey.isPressed)) keyHold = 1;
                if (keys.wKey.wasPressedThisFrame || keys.upArrowKey.wasPressedThisFrame) RequestJump(); // Space = pause (review camera)
                if (keys.sKey.wasPressedThisFrame || keys.downArrowKey.wasPressedThisFrame) RequestSlide();
            }

            int pointerHold = _pointerDown && !_pointerMoved && Time.unscaledTime - _pointerStartTime > Mathf.Max(_tapMaxTime, _holdDelay) ? _pointerSide : 0;
            _holdSide = _holdToRepeat ? (pointerHold != 0 ? pointerHold : keyHold) : 0;
        }

        private float SwipeThreshold => Mathf.Min(Screen.width, Screen.height) * _swipeScreenFraction;

        private void PointerDown(Vector2 position)
        {
            _pointerDown = true;
            _pointerMoved = false;
            _pointerStart = position;
            _pointerStartTime = Time.unscaledTime;
            _pointerSide = position.x < Screen.width * 0.5f ? -1 : 1;
        }

        private void PointerHeld(Vector2 position)
        {
            if (_pointerDown && (position - _pointerStart).magnitude > SwipeThreshold) _pointerMoved = true;
        }

        private void PointerUp(Vector2 position)
        {
            if (!_pointerDown) return;
            _pointerDown = false;
            Vector2 delta = position - _pointerStart;
            float threshold = SwipeThreshold;
            bool quick = Time.unscaledTime - _pointerStartTime <= _tapMaxTime;

            if (delta.magnitude > threshold)
            {
                if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y)) QueueSide(delta.x > 0f ? 1 : -1); // swipe left/right
                else if (delta.y > 0f) RequestJump();                                 // swipe up
                else RequestSlide();                                                  // swipe down
            }
            else if (quick)
            {
                QueueSide(_pointerSide); // tap on a screen half = one step to that side
            }
        }

        private void QueueSide(int side)
        {
            if (UsesLanes) { ShiftLane(side); return; }
            _pendingSide = side;
            _pendingTime = Time.time;
        }

        // ---------------------------------------------------------------- physics

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            SampleTrack();

            _grounded = _groundContacts > 0;
            if (_grounded) _groundNormal = _groundNormalSum.normalized;
            _touchingWall = _wallContacts > 0;
            if (_touchingWall) _wallNormal = _wallNormalSum.normalized;
            _groundContacts = 0; _groundNormalSum = Vector3.zero;
            _wallContacts = 0; _wallNormalSum = Vector3.zero;

            if (_grounded) _airTimer = 0f;
            else _airTimer += dt;

            if (_bonkPending)
            {
                _bonkPending = false;
                if (_state == TumbleState.Slide) EndSlide(false);
                _slamming = false;
                StartBonk();
            }
            if (SlidePending && !_slamming && _state != TumbleState.Slide)
            {
                if (_state == TumbleState.Rest && _grounded) StartSlide(0f);
                else if ((_state == TumbleState.Hop && !_isLaunch && !_isBonk) || _state == TumbleState.Air) { _slamming = true; _slamStart = Time.time; }
            }
            if (JumpPending && _state == TumbleState.Hop && !_slamming && !_isBonk && !_isJump && Time.time - _hopStart <= _jumpTakeoffGrace)
                DoJump(_hopAngle); // just took off: upgrade this hop into the jump (keeping the part of the turn already done)

            if (_pressed && _state != TumbleState.Slide) PressCollider(false, _trackUp); // never stay flat/frictionless/frozen outside a slide

            switch (_state)
            {
                case TumbleState.Flip: StepFlip(dt); break;
                case TumbleState.Rest: StepRest(dt); break;
                case TumbleState.Hop: StepHop(dt); break;
                case TumbleState.Air: StepAir(dt); break;
                case TumbleState.Slide: StepSlide(dt); break;
            }

            if (_touchingWall) ApplyWall();
            CheckDeath();
        }

        private void SampleTrack()
        {
            Vector3 forward = _fallbackForward;
            Vector3 up = Vector3.up;
            _hasTrackPoint = false;
            TrackPath picked = PickTrack();
            if (picked) _track = picked;
            if (_track && _track.Samples.Count > 1)
            {
                Transform t = _track.transform;
                float station = _track.FindNearestStation(t.InverseTransformPoint(_body.position));
                _track.Evaluate(station, out Vector3 point, out Vector3 tangent, out Vector3 trackUp, out Vector3 trackRight);
                _trackPoint = t.TransformPoint(point);
                forward = t.TransformDirection(tangent);
                up = t.TransformDirection(trackUp);
                _trackRight = t.TransformDirection(trackRight).normalized;
                _hasTrackPoint = true;
            }

            _trackUp = up.sqrMagnitude > 1e-4f ? up.normalized : Vector3.up;
            Vector3 surface = Vector3.ProjectOnPlane(forward, _trackUp);
            if (surface.sqrMagnitude > 1e-4f) _surfaceForward = surface.normalized;
            Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flat.sqrMagnitude > 1e-4f) Forward = flat.normalized;

            if (!_hasTrackPoint)
            {
                _trackRight = Vector3.Cross(_trackUp, _surfaceForward).normalized;
                _trackPoint = _spawnPosition;
            }
            _lateral = Vector3.Dot(_body.position - _trackPoint, _trackRight);
            if (!_lanesReady)
            {
                _lanesReady = true;
                _targetLane = ClampLane(Mathf.RoundToInt(_lateral / LaneWidth));
            }
        }

        /// <summary>The track under the box: closest surface below it within the track width; otherwise the nearest one.</summary>
        private TrackPath PickTrack()
        {
            if (!_autoSwitchTracks || _tracks == null || _tracks.Length <= 1) return _track;
            Vector3 position = _body.position;
            TrackPath best = null, nearest = null;
            float bestHeight = float.MaxValue, nearestDistance = float.MaxValue;
            foreach (TrackPath track in _tracks)
            {
                if (!track || !track.isActiveAndEnabled || track.Samples.Count < 2) continue;
                Transform t = track.transform;
                float station = track.FindNearestStation(t.InverseTransformPoint(position));
                track.Evaluate(station, out Vector3 point, out _, out Vector3 trackUp, out _);
                Vector3 surface = t.TransformPoint(point);
                Vector3 up = t.TransformDirection(trackUp).normalized;
                Vector3 offset = position - surface;
                float height = Vector3.Dot(offset, up);
                float side = (offset - up * height).magnitude;
                if (offset.magnitude < nearestDistance) { nearestDistance = offset.magnitude; nearest = track; }
                if (side <= track.Profile.HalfOuterWidth + 1f && height > -1f && height < bestHeight) { bestHeight = height; best = track; }
            }
            return best ? best : nearest;
        }

        private bool UsesLanes => _useLanes && _hopHeight > 0.01f;
        private int ClampLane(int lane) { int half = (_laneCount - 1) / 2; return Mathf.Clamp(lane, -half, _laneCount - 1 - half); }
        private float TargetLateral => _targetLane * LaneWidth;

        private void ShiftLane(int side)
        {
            int lane = ClampLane(_targetLane + side);
            if (lane == _targetLane) return;
            _targetLane = lane;
            LaneChanged?.Invoke(lane);
        }

        private void StepRest(float dt)
        {
            if (_airTimer > _airDelay) { _state = TumbleState.Air; return; }
            if (!_grounded) return;

            float angle = Settle(_groundNormal);
            if (angle > _settledAngle)
            {
                // Flat on a face, only the heading is off (e.g. after a jump with a lane change): floor friction would hold
                // the turn and the box would 'stick' until the stuck-snap. Turn it straight quickly instead and go on.
                NearestAxis(_body.rotation, _groundNormal, -1, out _);
                float faceTilt = Vector3.Angle(NearestAxis(_body.rotation, _groundNormal, -1, out _), _groundNormal);
                if (faceTilt <= _settledAngle)
                {
                    _body.angularVelocity = Vector3.zero;
                    _body.MoveRotation(Quaternion.RotateTowards(_body.rotation, NearestFaceRotation(_groundNormal), _headingFixSpeed * dt));
                    angle = faceTilt;
                }
            }
            if (angle > _settledAngle)
            {
                _unsettledTimer += dt;
                // Can't lie down on a face (edge landing, leaning on something): snap onto the nearest face.
                // (The old 'roll back to the previous face' aimed 180° away after a hop and could hang forever.)
                if (_unsettledTimer > _stuckTime)
                {
                    SnapToFace(_groundNormal);
                    _unsettledTimer = 0f;
                    angle = 0f;
                }
            }
            else
            {
                _unsettledTimer = 0f;
            }

            Vector3 velocity = _body.linearVelocity;
            Vector3 slide = Vector3.ProjectOnPlane(velocity, _groundNormal);
            _body.linearVelocity = velocity - slide * _restSlideDamping;

            if (angle <= _settledAngle) _restTimer += dt;
            if (_restTimer >= _restTime) TryStartNextFlip();
        }

        private void TryStartNextFlip()
        {
            Vector3 up = _groundNormal;
            Vector3 forward = Vector3.ProjectOnPlane(_surfaceForward, up).normalized;

            if (JumpPending) { DoJump(); return; }

            if (UsesLanes)
            {
                if (_holdSide != 0 && Mathf.Abs(TargetLateral - _lateral) < LaneWidth * 0.25f) ShiftLane(_holdSide);
                if (!_autoForward) return;
                Vector3 right = Vector3.Cross(up, forward).normalized;
                float reachForward = 2f * ExtentAlong(forward) * _facesPerPush;
                float laneError = TargetLateral - _lateral;
                Vector3 path = forward * reachForward + right * laneError;
                if (_stopAtObstacles && IsPathBlocked(path, up))
                {
                    // Wall ahead: the diagonal is blocked, but a pure sideways hop into the chosen lane may be free.
                    Vector3 sidePath = right * laneError;
                    if (Mathf.Abs(laneError) > LaneWidth * 0.25f && !IsPathBlocked(sidePath, up))
                        StartHop(right * Mathf.Sign(laneError), up, _hopHeight, _facesPerPush, 0f, 0f, false);
                    return;
                }
                StartHop(forward, up);
                return;
            }

            if (_pendingSide != 0)
            {
                bool fresh = Time.time - _pendingTime <= _inputBuffer;
                int side = _pendingSide;
                _pendingSide = 0;
                if (fresh)
                {
                    Vector3 sideDir = Vector3.Cross(up, forward).normalized * side;
                    if (!IsBlocked(sideDir, up))
                    {
                        StartFlip(sideDir, up, _sideFlipDuration, true);
                        return;
                    }
                }
            }

            if (_holdSide != 0)
            {
                Vector3 holdDir = Vector3.Cross(up, forward).normalized * _holdSide;
                if (!IsBlocked(holdDir, up))
                {
                    StartFlip(holdDir, up, _sideFlipDuration, true);
                    return;
                }
            }

            if (!_autoForward) return;
            bool hop = _hopHeight > 0.01f;
            if (_stopAtObstacles && IsBlocked(forward, up, hop ? _facesPerPush : 1)) return;
            if (hop) StartHop(forward, up);
            else StartFlip(forward, up, _flipDuration, false);
        }

        private void StartFlip(Vector3 direction, Vector3 up, float duration, bool isSide)
        {
            _flipDir = direction;
            _lastFaceRotation = _body.rotation;
            _unsettledTimer = 0f;
            _recovering = false;
            _flipAxis = Vector3.Cross(up, direction).normalized;
            _flipPivot = _body.worldCenterOfMass - up * ExtentAlong(up) + direction * ExtentAlong(direction);
            _flipOmega = Mathf.PI * 0.5f / duration;
            _flipAngle = 0f;
            _flipTime = 0f;
            _flipLength = duration;
            _flipIsSide = isSide;
            _restTimer = 0f;
            _state = TumbleState.Flip;
            FlipStarted?.Invoke(direction, duration);
        }

        private void StepFlip(float dt)
        {
            float angle = FlipAngle();
            _flipTime += dt;
            if (angle >= 88.5f || _flipTime > _flipLength * 3f)
            {
                Touchdown();
                return;
            }

            float t = Mathf.InverseLerp(_brakeAngle, 90f, angle);
            float speed = _flipOmega * Mathf.Lerp(1f, _landingSpeed, t);
            Vector3 omega = _flipAxis * speed;
            Vector3 lever = _body.worldCenterOfMass - _flipPivot;
            Vector3 pivotVelocity = Vector3.Cross(omega, lever);

            _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, omega, _flipGrip);
            _body.linearVelocity = Vector3.Lerp(_body.linearVelocity, pivotVelocity, _flipGrip);
        }

        /// <summary>Rotation done since the tumble started, around the tumble axis (degrees).</summary>
        private float FlipAngle()
        {
            Quaternion delta = _body.rotation * Quaternion.Inverse(_lastFaceRotation);
            delta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x)) return 0f;
            return angle * Vector3.Dot(axis.normalized, _flipAxis);
        }

        /// <summary>Edge tumble reached the next face.</summary>
        private void Touchdown()
        {
            Land(_flipOmega * _landingSpeed * ExtentAlong(_flipDir));
        }

        /// <summary>The box lands on a face: kill spin and slide, report the impact (for squash).</summary>
        private void Land(float impact)
        {
            Vector3 up = _grounded ? _groundNormal : _trackUp;
            _body.angularVelocity = Vector3.zero;
            float vertical = Mathf.Min(0f, Vector3.Dot(_body.linearVelocity, up));
            _body.linearVelocity = up * vertical;
            _restTimer = 0f;
            _isBonk = false;
            _isJump = false;
            _isLaunch = false;
            _state = TumbleState.Rest;
            _lastImpactTime = Time.time;
            Impact?.Invoke(impact, up);
        }

        /// <summary>Push = small ballistic hop that turns the box N faces and lands it exactly N box-lengths ahead.</summary>
        private void StartHop(Vector3 direction, Vector3 up)
        {
            StartHop(direction, up, _hopHeight, _facesPerPush, 2f * ExtentAlong(direction) * _facesPerPush, 0f, false);
        }

        /// <summary>Ballistic hop: height, faces turned, distance along direction. extraAngle squares up a box that is already part-way rotated.</summary>
        private void StartHop(Vector3 direction, Vector3 up, float height, int faces, float distance, float extraAngle, bool bonk, float landRise = 0f)
        {
            float g = Mathf.Abs(Physics.gravity.y);
            float rise = Mathf.Sqrt(2f * g * height);
            float drop = Mathf.Max(0.05f, height - landRise);
            float flight = rise / g + Mathf.Sqrt(2f * drop / (g * _fallGravityMultiplier));
            _hopLandRise = landRise;

            _flipDir = direction;
            _flipAxis = Vector3.Cross(up, direction).normalized;
            if (!bonk) _lastFaceRotation = _body.rotation;
            _unsettledTimer = 0f;
            _recovering = false;
            _restTimer = 0f;
            _flipLength = flight;
            _hopTargetAngle = faces * 90f + extraAngle;
            _hopSpin = _flipAxis * (_hopTargetAngle * Mathf.Deg2Rad / flight);
            _isBonk = bonk;

            Vector3 launch = direction * (distance / flight) + up * rise;
            if (UsesLanes)
            {
                Vector3 laneRight = Vector3.Cross(up, _surfaceForward).normalized;
                float launchError = TargetLateral - _lateral;
                float launchSide = Mathf.Clamp(launchError / flight, -_maxLateralSpeed, _maxLateralSpeed);
                launchSide = Mathf.Sign(launchError) * Mathf.Min(Mathf.Abs(launchSide), Mathf.Sqrt(2f * _lateralAcceleration * Mathf.Abs(launchError)));
                launch += laneRight * launchSide;
                Vector3 travel = Vector3.ProjectOnPlane(launch, up);
                if (_spinFollowsFlight && !bonk && travel.sqrMagnitude > 0.01f)
                    _hopSpin = Vector3.Cross(up, travel.normalized) * _hopSpin.magnitude;
            }
            _body.linearVelocity = launch;
            _body.angularVelocity = _hopSpin;
            _hopPrevVelocity = _body.linearVelocity;
            _hopStart = Time.time;
            _hopAngle = 0f;
            _state = TumbleState.Hop;
            FlipStarted?.Invoke(direction, flight);
        }

        // A jump pressed during a knock-back waits for the landing, otherwise it is kept for Jump Buffer seconds.
        /// <summary>
        /// Fan / air lift: the box is carried up softly along a curve (ease in/out), turns lazily and floats down
        /// onto the landing point (e.g. a higher track). Cartoon lift, not a trampoline. Lane changes still work.
        /// </summary>
        public void Launch(Vector3 landingPoint, float apexAboveLanding, int faces, float duration = 2.2f, Vector3? liftAnchor = null)
        {
            if (_state == TumbleState.Slide || _pressed) EndSlide(false); // fan grabbed a sliding box: back to the normal box first
            _slamming = false;
            _slideRequestTime = -10f;
            Vector3 up = Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(_surfaceForward, up).normalized;
            float halfHeight = ExtentAlong(up);
            _liftStart = _body.position;
            _liftAnchor = liftAnchor ?? _liftStart;
            _liftUpright = NearestFaceRotation(Vector3.up); // straighten up in the air stream
            _liftTarget = landingPoint + up * halfHeight;
            _liftApexY = Mathf.Max(_liftStart.y, _liftTarget.y) + apexAboveLanding;
            _liftDuration = Mathf.Max(0.5f, duration);
            _liftRight = Vector3.Cross(up, forward).normalized;
            _liftTargetLateral = Vector3.Dot(_liftTarget - _trackPoint, _trackRight);

            _flipDir = forward;
            _flipAxis = _liftRight;
            _lastFaceRotation = _body.rotation;
            _hopTargetAngle = faces * 90f;
            _hopAngle = 0f;
            _hopSpin = _flipAxis * (_hopTargetAngle * Mathf.Deg2Rad / _liftDuration);
            _hopStart = Time.time;
            _flipLength = _liftDuration;
            _restTimer = 0f;
            _isBonk = false;
            _isJump = false;
            _isLaunch = true;
            _jumpRequestTime = -10f;
            _state = TumbleState.Hop;
            FlipStarted?.Invoke(forward, _liftDuration);
            Launched?.Invoke();
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        [Header("Fan lift (cartoon)")]
        [Tooltip("Crouch on the fan before it pops the box up, seconds.")]
        [SerializeField, Min(0f)] private float _liftAnticipation = 0.18f;
        [Tooltip("Hang time at the top: 0 = even speed, 0.9 = very fast pop and long float at the apex.")]
        [SerializeField, Range(0f, 0.95f)] private float _liftHang = 0.55f;
        [Tooltip("The arc first curls back over the fan by this much, metres (wind-up built into the arc).")]
        [SerializeField] private float _liftCurlBack = 0.6f;
        [Tooltip("Extra height of the arc top above the fan's apex setting, metres.")]
        [SerializeField] private float _liftArcExtra = 0.3f;
        [Tooltip("Somersault over the whole flight, degrees (multiple of 90). Slows down at the apex with the motion.")]
        [SerializeField] private float _liftFlip = 90f;
        [Tooltip("Lazy twirl around the vertical, overlapping the flip, degrees (multiple of 90).")]
        [SerializeField] private float _liftTwirl = 180f;
        [Tooltip("Wobble tilt in the air stream, degrees (fades out).")]
        [SerializeField, Min(0f)] private float _liftWobble = 8f;
        [Tooltip("Side-to-side sway in the air stream, metres (fades out).")]
        [SerializeField, Min(0f)] private float _liftSway = 0.15f;

        /// <summary>Flight time 0..1 after the crouch (-1 while crouching).</summary>
        private float LiftFlightT(float t)
        {
            float a = Mathf.Clamp01(_liftAnticipation / _liftDuration);
            return t < a ? -1f : (t - a) / Mathf.Max(0.01f, 1f - a);
        }

        /// <summary>Time warp: fast pop, slow float at the apex, speeding up into the landing (continuous speed, never stops).</summary>
        private float LiftWarp(float f)
        {
            f = Mathf.Clamp01(f);
            return f + _liftHang * Mathf.Sin(f * Mathf.PI * 2f) / (Mathf.PI * 2f);
        }

        /// <summary>Current flight speed 0..1 (1 = the pop / the drop, low = floating at the apex).</summary>
        public float LiftSpeed01
        {
            get
            {
                if (!IsLaunching) return 0f;
                float f = LiftFlightT(LiftProgress);
                if (f < 0f) return 0f;
                return (1f + _liftHang * Mathf.Cos(f * Mathf.PI * 2f)) / (1f + _liftHang);
            }
        }

        /// <summary>Arc at warped time u: two half-parabolas meeting at the apex (u = 0.5, where the motion is slowest); horizontally it curls back, then glides over.</summary>
        private Vector3 LiftBezier(float u, out Vector3 p0)
        {
            Vector3 fwd = Vector3.Cross(_liftRight, Vector3.up).normalized;
            Vector3 target = _liftTarget + _liftRight * (TargetLateral - _liftTargetLateral);
            p0 = new Vector3(_liftAnchor.x, _liftStart.y - 0.12f, _liftAnchor.z);
            float top = _liftApexY + _liftArcExtra;
            const float ua = 0.5f;
            float y = u < ua ? top - (top - p0.y) * Sq(1f - u / ua)
                             : top - (top - target.y) * Sq((u - ua) / (1f - ua));
            Vector3 flat = Vector3.Lerp(p0, target, Smooth(u));                   // glide over, slow out of the fan, slow into the landing
            flat -= fwd * (_liftCurlBack * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.6f)) * (1f - u)); // curl back over the fan first
            flat.y = y;
            return flat;
        }

        private static float Sq(float x) => x * x;

        /// <summary>One continuous cartoon arc: crouch -> pop up (curl back) -> float at the apex -> drop onto the landing.</summary>
        private Vector3 LiftPoint(float t)
        {
            t = Mathf.Clamp01(t);
            float f = LiftFlightT(t);
            Vector3 p0;
            if (f < 0f)                                                           // crouch: slide onto the fan centre and sink
            {
                LiftBezier(0f, out p0);
                float a = Mathf.Clamp01(_liftAnticipation / _liftDuration);
                float k = Smooth(t / a);
                Vector3 low = new Vector3(p0.x, _liftStart.y, p0.z);
                return Vector3.Lerp(_liftStart, low, k) - Vector3.up * (0.12f * k);
            }
            Vector3 p = LiftBezier(LiftWarp(f), out p0);
            p += _liftRight * (Mathf.Sin(f * Mathf.PI * 3f) * _liftSway * (1f - f));
            return p;
        }

        /// <summary>Overlapping rotation: flip over the whole flight (eased with the motion), twirl and wobble offset in time.</summary>
        private Quaternion LiftRotation(float t)
        {
            float f = Mathf.Max(0f, LiftFlightT(Mathf.Clamp01(t)));
            float u = LiftWarp(f);
            float pitch = _liftFlip * u;
            float yaw = _liftTwirl * Smooth((u - 0.08f) / 0.75f);
            float roll = Mathf.Sin(f * Mathf.PI * 3f + 0.8f) * _liftWobble * (1f - f) * Mathf.Clamp01(f * 6f);
            return Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, _liftRight) * Quaternion.AngleAxis(roll, _flipDir) * _liftUpright;
        }

        private static Vector3 AngularVelocityBetween(Quaternion from, Quaternion to, float dt)
        {
            Quaternion delta = to * Quaternion.Inverse(from);
            delta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            if (float.IsNaN(axis.x) || Mathf.Abs(angle) < 1e-4f) return Vector3.zero;
            return axis.normalized * (angle * Mathf.Deg2Rad / dt);
        }

        private void StepLift(float dt)
        {
            float t = (Time.time - _hopStart) / _liftDuration;
            if (t >= 1f || (t > 0.97f && _grounded))
            {
                if (_hopTargetAngle < 1f) _body.MoveRotation(LiftRotation(1f)); // land square on a face
                Land(3.5f); // cartoon 'plop' on the upper track
                return;
            }
            // Position along the curve with an eased speed profile; the rigidbody is steered there by velocity.
            float next = Mathf.Min(1f, t + dt / _liftDuration);
            Vector3 wanted = (LiftPoint(next) - _body.position) / dt;
            _body.linearVelocity = Vector3.Lerp(_body.linearVelocity, wanted, 0.85f);

            if (_hopTargetAngle < 1f)
            {
                // Cartoon turn: follow the scripted orientation (feed-forward) and pull back onto it (correction).
                Quaternion now = LiftRotation(t);
                Quaternion ahead = LiftRotation(Mathf.Min(1f, t + dt / _liftDuration));
                Vector3 feed = AngularVelocityBetween(now, ahead, dt);
                Vector3 correct = AngularVelocityBetween(_body.rotation, now, 1f) * 6f;
                _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, feed + correct, 0.8f);
                return;
            }
            // Lazy somersault, eased like the path.
            _hopAngle += Vector3.Dot(_body.angularVelocity, _flipAxis) * Mathf.Rad2Deg * dt;
            float angleNext = _hopTargetAngle * Smooth(Mathf.Min(1f, t + dt / _liftDuration));
            float spin = Mathf.Max(0f, (angleNext - _hopAngle) / dt) * Mathf.Deg2Rad;
            _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, _flipAxis * spin, 0.6f);
        }

        private bool JumpPending => Time.time - _jumpRequestTime <= _jumpBuffer
                                    || (_isBonk && _state == TumbleState.Hop && _jumpRequestTime >= _hopStart);

        private void RequestJump()
        {
            _jumpRequestTime = Time.time;
            JumpRequested?.Invoke();
        }

        /// <summary>Big hop: clears low barriers and gaps, reaches window glass. Lane steering still works in the air.</summary>
        private void DoJump(float alreadyTurned = 0f)
        {
            _jumpRequestTime = -10f;
            Vector3 up = _grounded ? _groundNormal : _trackUp;
            Vector3 forward = Vector3.ProjectOnPlane(_surfaceForward, up).normalized;
            float boxLength = 2f * ExtentAlong(forward);
            float distance = boxLength * _jumpLength;
            if (_jumpAssist && FindJumpObstacle(forward, up, out float toObstacle))
            {
                // Put the top of the arc over the obstacle, and always land past it.
                float g = Mathf.Abs(Physics.gravity.y);
                float rise = Mathf.Sqrt(2f * g * _jumpHeight);
                float up_t = rise / g;
                float flight = up_t + Mathf.Sqrt(2f * _jumpHeight / (g * _fallGravityMultiplier));
                float apexShare = up_t / flight;
                distance = Mathf.Max(toObstacle / apexShare, toObstacle + boxLength + 0.8f);
                distance = Mathf.Min(distance, boxLength * _jumpAssistMaxLength);
            }
            StartHop(forward, up, _jumpHeight, _jumpFaces, distance, -alreadyTurned, false); // ends square on a face
            _isJump = true;
            Jumped?.Invoke();
        }

        /// <summary>Distance (box centre -> obstacle centre) to the next jumpable obstacle in front: low barrier or window wall.</summary>
        private bool FindJumpObstacle(Vector3 forward, Vector3 up, out float distance)
        {
            distance = 0f;
            Vector3 half = new Vector3(ExtentAlong(Vector3.Cross(up, forward)) * 0.9f, 0.25f, 0.05f);
            Quaternion frame = Quaternion.LookRotation(forward, up);
            RaycastHit[] hits = Physics.BoxCastAll(_body.worldCenterOfMass, half, forward, frame, _jumpAssistRange, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (RaycastHit hit in hits)
            {
                if (hit.rigidbody == _body || hit.distance <= 0f) continue;
                var obstacle = hit.collider.GetComponentInParent<ParcelObstacle>();
                if (!obstacle || obstacle.Kind == ParcelObstacleKind.Wall || obstacle.Kind == ParcelObstacleKind.Overhead) continue;
                float thickness = Mathf.Abs(Vector3.Dot(hit.collider.bounds.size, forward));
                float d = hit.distance + 0.05f + thickness * 0.5f;
                if (d < best) best = d;
            }
            if (best == float.MaxValue) return false;
            distance = best;
            return true;
        }

        // ---------------------------------------------------------------- slide

        private bool SlidePending => Time.time - _slideRequestTime <= _slideBuffer
                                     || (_isBonk && _state == TumbleState.Hop && _slideRequestTime >= _hopStart);

        private void RequestSlide() => _slideRequestTime = Time.time;

        /// <summary>For boosters / pads: start sliding (or speed up the current slide) with at least this speed.</summary>
        public void SlideBoost(float speed)
        {
            if (_state == TumbleState.Slide) { _slideSpeed = Mathf.Max(_slideSpeed, speed); return; }
            if (_grounded && !_isLaunch) StartSlide(speed);
        }

        /// <summary>Press flat onto the floor and slide forward. Keeps the run-up speed if it is faster.</summary>
        private void StartSlide(float entrySpeed)
        {
            Vector3 up = _grounded ? _groundNormal : _trackUp;
            Vector3 forward = Vector3.ProjectOnPlane(_surfaceForward, up).normalized;
            float along = Vector3.Dot(_body.linearVelocity, forward);
            _slideRequestTime = -10f;
            _slamming = false;
            _isBonk = _isJump = _isLaunch = false;
            _body.angularVelocity = Vector3.zero;
            _body.rotation = NearestFaceRotation(up);
            PressCollider(true, up);
            _slideSpeed = Mathf.Max(_slideStartSpeed, along, entrySpeed);
            _slidePeak = _slideSpeed + _slideBoost;
            _slideStart = Time.time;
            _slideAir = 0f;
            if (Physics.Raycast(_body.position + up * 0.3f, -up, out RaycastHit floorHit, 2f, ~0, QueryTriggerInteraction.Ignore) && floorHit.rigidbody != _body)
            {
                Vector3 v0 = _body.linearVelocity;
                _body.position = floorHit.point + up * (FullExtentAlong(up) + 0.005f); // sit flat on the floor: no depenetration pop after the snap
                _body.linearVelocity = v0 - up * Mathf.Max(0f, Vector3.Dot(v0, up));
            }
            _state = TumbleState.Slide;
            SlideStarted?.Invoke();
        }

        private void EndSlide(bool popUp)
        {
            PressCollider(false, _grounded ? _groundNormal : _trackUp);
            if (popUp) SlideEnded?.Invoke();
        }

        private void StepSlide(float dt)
        {
            Vector3 up = _grounded ? _groundNormal : _trackUp;
            if (_grounded) _slideAir = 0f;
            else
            {
                _slideAir += dt;
                if (_slideAir > _airDelay * 2f) { EndSlide(false); _state = TumbleState.Air; return; } // slid off an edge
            }
            Vector3 forward = Vector3.ProjectOnPlane(_surfaceForward, up).normalized;
            Vector3 right = Vector3.Cross(up, forward).normalized;
            bool covered = !CanStandUp();

            float age = Time.time - _slideStart;
            if (age < _slideBoostTime) _slideSpeed = Mathf.MoveTowards(_slideSpeed, _slidePeak, _slideBoost / _slideBoostTime * dt); // whoosh
            else if (age > _slideBoostTime + _slideHoldTime) _slideSpeed = Mathf.MoveTowards(_slideSpeed, 0f, _slideFriction * dt);
            if (covered) _slideSpeed = Mathf.Max(_slideSpeed, _slideMinSpeed); // never get stuck under a beam

            if (!covered && JumpPending) { EndSlide(true); DoJump(); return; }
            if (!covered && _slideSpeed <= _slideMinSpeed)
            {
                EndSlide(true);
                _state = TumbleState.Rest;
                _restTimer = _restTime; // straight into the next hop: keep the rhythm
                return;
            }

            Vector3 v = _body.linearVelocity;
            float lateral = Vector3.Dot(v, right);
            if (UsesLanes)
            {
                float error = TargetLateral - _lateral;
                float wanted = Mathf.Sign(error) * Mathf.Min(_maxLateralSpeed, Mathf.Sqrt(2f * _lateralAcceleration * Mathf.Abs(error)));
                lateral = Mathf.MoveTowards(lateral, wanted, _lateralAcceleration * dt);
                if (Mathf.Abs(error) <= Mathf.Abs(lateral) * dt) lateral = error / dt * 0.5f;
                if (Mathf.Abs(error) < 0.02f) lateral = 0f;
            }
            float vertical = Mathf.Min(0f, Vector3.Dot(v, up)); // never upward: no hops while sliding
            if (Physics.Raycast(_body.position, -up, out RaycastHit hit, 1.5f, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody != _body)
            {
                float gap = hit.distance - FullExtentAlong(up);
                if (gap > 0.003f && gap < 0.5f) vertical = Mathf.Min(vertical, -gap / dt * 0.7f); // glue to the floor (seams, small dips)
                _slideAir = 0f;
            }
            _body.linearVelocity = forward * _slideSpeed + right * lateral + up * vertical;
            _body.angularVelocity = Vector3.zero; // rotation frozen while sliding
        }

        /// <summary>Swipe down in the air: drop hard onto the floor, squaring up on the way, then slide.</summary>
        private void StepSlam(float dt)
        {
            Vector3 up = _trackUp;
            Vector3 v = _body.linearVelocity;
            float vu = Vector3.Dot(v, up);
            _body.linearVelocity = v + up * (Mathf.MoveTowards(vu, -_slamSpeed, _slamAcceleration * dt) - vu);
            Quaternion square = NearestFaceRotation(up);
            Quaternion fix = square * Quaternion.Inverse(_body.rotation);
            fix.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            _body.angularVelocity = float.IsNaN(axis.x) || Mathf.Abs(angle) < 0.5f ? Vector3.zero : axis.normalized * (angle * Mathf.Deg2Rad * 18f);
            if (_grounded && Time.time - _slamStart > 0.02f)
            {
                _lastImpactTime = Time.time;
                Impact?.Invoke(Mathf.Max(2f, -vu), up); // the splat
                StartSlide(0f);
            }
            else if (Time.time - _slamStart > 1.5f) { _slamming = false; _state = TumbleState.Air; }
        }

        /// <summary>Resize the collider: flat while sliding (bottom stays on the floor), full otherwise.</summary>
        private void PressCollider(bool press, Vector3 up)
        {
            if (!press)
            {
                _box.size = _boxSize; _box.center = _boxCenter;
                if (_pressed) { _box.sharedMaterial = _savedMaterial; _body.constraints = _savedConstraints; }
                _pressed = false;
                return;
            }
            if (!_pressed)
            {
                _savedMaterial = _box.sharedMaterial;
                _savedConstraints = _body.constraints;
                if (!_slideMaterial) _slideMaterial = new PhysicsMaterial("Parcel_Slide") { dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
                _box.sharedMaterial = _slideMaterial; // glide: contact friction would brake and tip the box
                _body.constraints = _savedConstraints | RigidbodyConstraints.FreezeRotation;
            }
            Vector3 localUp = Quaternion.Inverse(_body.rotation) * up;
            int axis = Mathf.Abs(localUp.x) > Mathf.Abs(localUp.y) ? (Mathf.Abs(localUp.x) > Mathf.Abs(localUp.z) ? 0 : 2) : (Mathf.Abs(localUp.y) > Mathf.Abs(localUp.z) ? 1 : 2);
            float sign = Mathf.Sign(localUp[axis]);
            Vector3 size = _boxSize, centre = _boxCenter;
            float full = size[axis], h = full * _slidePressHeight;
            size[axis] = h;
            centre[axis] -= sign * (full - h) * 0.5f;
            _box.size = size;
            _box.center = centre;
            _pressed = true;
        }

        /// <summary>Half-extent of the FULL (unpressed) box along a direction — centre to the floor face.</summary>
        private float FullExtentAlong(Vector3 direction)
        {
            Vector3 half = Vector3.Scale(_boxSize, transform.lossyScale) * 0.5f;
            Quaternion q = _body.rotation;
            return Mathf.Abs(Vector3.Dot(q * Vector3.right, direction)) * half.x
                 + Mathf.Abs(Vector3.Dot(q * Vector3.up, direction)) * half.y
                 + Mathf.Abs(Vector3.Dot(q * Vector3.forward, direction)) * half.z;
        }

        /// <summary>Is there room to stand up to full height (nothing overhead)?</summary>
        private bool CanStandUp()
        {
            Vector3 half = Vector3.Scale(_boxSize, transform.lossyScale) * 0.5f * 0.94f;
            Vector3 centre = _body.position + _body.rotation * Vector3.Scale(_boxCenter, transform.lossyScale) + (_grounded ? _groundNormal : _trackUp) * 0.03f;
            foreach (Collider c in Physics.OverlapBox(centre, half, _body.rotation, ~0, QueryTriggerInteraction.Ignore))
                if (c.attachedRigidbody != _body) return false;
            return true;
        }

        /// <summary>Knock-back from an obstacle wall: up and back with a backflip that still lands on a face.</summary>
        private void StartBonk()
        {
            // If the box was mid-somersault, add the leftover part so the backflip ends square.
            float partial = _state == TumbleState.Hop ? Mathf.Repeat(_hopAngle, 90f) : 0f;
            StartHop(-_surfaceForward, _trackUp, _bonkHeight, _bonkFaces, _bonkDistance, partial, true);
            Bonked?.Invoke();
        }

        private void StepHop(float dt)
        {
            if (_slamming) { StepSlam(dt); return; }
            if (_isLaunch) { StepLift(dt); return; }
            float age = Time.time - _hopStart;
            _hopAngle += Vector3.Dot(_body.angularVelocity, _flipAxis) * Mathf.Rad2Deg * dt;
            float missing = _hopTargetAngle - _hopAngle;
            float cruise = _hopSpin.magnitude * Mathf.Rad2Deg;

            // A touch while the somersault is far from done is the trailing edge brushing the floor at take-off
            // (or a glancing contact) — ignore it and keep flying. Only the last part of the turn may finish on the ground.
            if (age > 0.08f && _grounded && (missing < 60f || age > _flipLength * 1.6f))
            {
                // Done -> land. Nearly done -> finish the turn gently ON the ground:
                // capped spin and no upward push, so the edge can't catapult the box (old multi-flip bug).
                if (missing < 10f || age > _flipLength * 1.6f)
                {
                    Land(Mathf.Max(0f, -Vector3.Dot(_hopPrevVelocity, _groundNormal)));
                    return;
                }
                float roll = Mathf.Min(cruise, missing / 0.12f) * Mathf.Deg2Rad;
                _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, _flipAxis * roll, _hopSpinGrip);
                Vector3 v0 = _body.linearVelocity;
                float lift = Vector3.Dot(v0, _groundNormal);
                if (lift > 0f) _body.linearVelocity = v0 - _groundNormal * lift;
                _hopPrevVelocity = _body.linearVelocity;
                return;
            }
            if (age > _flipLength * 3f) { _state = TumbleState.Air; return; }

            if (_body.linearVelocity.y < 0f)
                _body.AddForce(Physics.gravity * (_fallGravityMultiplier - 1f), ForceMode.Acceleration);
            if (_spinFollowsFlight && !_isBonk)
                _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, _hopSpin, _hopSpinGrip);
            else
            {
                // Spin timed to the flight: exactly the target angle at the predicted touchdown (capped, no wild spin).
                float timeLeft = Mathf.Max(0.05f, _flipLength - age);
                float speed = Mathf.Clamp(missing / timeLeft, 0f, cruise * 1.3f) * Mathf.Deg2Rad;
                _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, _flipAxis * speed, _hopSpinGrip);
            }
            if (UsesLanes)
            {
                float remaining = _flipLength - age;
                if (remaining > _minSteerTime)
                {
                    Vector3 right = Vector3.Cross(_trackUp, _surfaceForward).normalized;
                    float error = TargetLateral - _lateral;
                    float wanted = Mathf.Clamp(error / remaining, -_maxLateralSpeed, _maxLateralSpeed);
                    // Braking distance: never faster than what can still stop exactly at the lane centre.
                    wanted = Mathf.Sign(error) * Mathf.Min(Mathf.Abs(wanted), Mathf.Sqrt(2f * _lateralAcceleration * Mathf.Abs(error)));
                    Vector3 v = _body.linearVelocity;
                    float current = Vector3.Dot(v, right);
                    float next = Mathf.MoveTowards(current, wanted, _lateralAcceleration * dt);
                    // Arrival: within one step of the lane centre -> stop sideways motion right there (no overshoot, no back-and-forth).
                    if (Mathf.Abs(error) <= Mathf.Abs(next) * dt || Mathf.Abs(error) < 0.02f) next = error / dt * 0.5f;
                    if (Mathf.Abs(error) < 0.02f) next = 0f;
                    _body.linearVelocity = v + right * (next - current);
                }
                else
                {
                    // Too late to steer: don't carry sideways speed past the lane centre.
                    Vector3 right2 = Vector3.Cross(_trackUp, _surfaceForward).normalized;
                    float error2 = TargetLateral - _lateral;
                    Vector3 v2 = _body.linearVelocity;
                    float side2 = Vector3.Dot(v2, right2);
                    if (side2 * error2 <= 0f || Mathf.Abs(error2) < 0.02f) _body.linearVelocity = v2 - right2 * side2;
                }
                if (_spinFollowsFlight && !_isBonk)
                {
                    Vector3 travel = Vector3.ProjectOnPlane(_body.linearVelocity, _trackUp);
                    if (travel.sqrMagnitude > 0.01f)
                        _hopSpin = Vector3.Cross(_trackUp, travel.normalized) * _hopSpin.magnitude;
                }
            }
            _hopPrevVelocity = _body.linearVelocity;
        }

        private void StepAir(float dt)
        {
            if (_slamming) { StepSlam(dt); return; }
            if (_body.linearVelocity.y < 0f)
                _body.AddForce(Physics.gravity * (_fallGravityMultiplier - 1f), ForceMode.Acceleration);
            _body.angularVelocity *= 1f / (1f + _airSpinDamping * dt);

            if (_grounded) Land(Mathf.Max(0f, -_body.linearVelocity.y));
        }

        private void ApplyWall()
        {
            Vector3 velocity = _body.linearVelocity;
            float into = Vector3.Dot(velocity, _wallNormal);
            if (into < 0f) _body.linearVelocity = velocity - _wallNormal * into * (1f + _wallBounce);

            Vector3 spin = _body.angularVelocity;
            _body.angularVelocity = spin - _trackUp * Vector3.Dot(spin, _trackUp); // no yaw kick from walls

            if (_state == TumbleState.Flip && _flipIsSide && Vector3.Dot(_flipDir, _wallNormal) < -0.5f)
            {
                _restTimer = 0f;
                _state = TumbleState.Rest;
            }
        }

        private void CheckDeath()
        {
            float floor = _hasTrackPoint ? _trackPoint.y : _spawnPosition.y;
            if (_body.position.y < floor - _killDepth) Respawn();
        }

        public void Respawn()
        {
            if (_pressed) PressCollider(false, Vector3.up);
            _slamming = false;
            _slideRequestTime = -10f;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.position = _spawnPosition;
            _body.rotation = _spawnRotation;
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            _state = TumbleState.Rest;
            _restTimer = 0f;
            _pendingSide = 0;
            _lanesReady = false;
            Died?.Invoke();
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>Rotates the box toward the nearest face-down, heading-aligned orientation. Returns the error angle.</summary>
        private float Settle(Vector3 up)
        {
            Quaternion rotation = _body.rotation;
            Vector3 forward = Vector3.ProjectOnPlane(_surfaceForward, up);
            if (forward.sqrMagnitude < 1e-4f) return 0f;
            forward.Normalize();

            Vector3 bodyUp = NearestAxis(rotation, up, -1, out int upIndex);
            Vector3 bodyForward = NearestAxis(rotation, forward, upIndex, out _);
            Quaternion fix = Quaternion.LookRotation(forward, up) * Quaternion.Inverse(Quaternion.LookRotation(bodyForward, bodyUp));

            fix.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x) || Mathf.Abs(angle) < 0.01f) return 0f;

            Vector3 desired = axis.normalized * (angle * Mathf.Deg2Rad * _settleStrength);
            _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, desired, 0.5f);
            return Mathf.Abs(angle);
        }

        /// <summary>Orientation with the nearest face down and the nearest side facing along the track.</summary>
        private Quaternion NearestFaceRotation(Vector3 up)
        {
            Quaternion rotation = _body.rotation;
            Vector3 forward = Vector3.ProjectOnPlane(_surfaceForward, up);
            if (forward.sqrMagnitude < 1e-4f) return rotation;
            forward.Normalize();
            Vector3 bodyUp = NearestAxis(rotation, up, -1, out int upIndex);
            Vector3 bodyForward = NearestAxis(rotation, forward, upIndex, out _);
            Quaternion fix = Quaternion.LookRotation(forward, up) * Quaternion.Inverse(Quaternion.LookRotation(bodyForward, bodyUp));
            return fix * rotation;
        }

        private void SnapToFace(Vector3 up)
        {
            Quaternion target = NearestFaceRotation(up);
            _body.angularVelocity = Vector3.zero;
            _body.linearVelocity = Vector3.zero;
            _body.rotation = target;
            _body.position += up * 0.02f;
            _restTimer = 0f;
        }

        private float SettleTo(Quaternion target)
        {
            Quaternion fix = target * Quaternion.Inverse(_body.rotation);
            fix.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x) || Mathf.Abs(angle) < 0.01f) return 0f;
            Vector3 desired = axis.normalized * (angle * Mathf.Deg2Rad * _settleStrength);
            _body.angularVelocity = Vector3.Lerp(_body.angularVelocity, desired, 0.5f);
            return Mathf.Abs(angle);
        }

        private static Vector3 NearestAxis(Quaternion rotation, Vector3 target, int skip, out int index)
        {
            Vector3 best = Vector3.up;
            float bestDot = -1f;
            index = 0;
            for (int i = 0; i < 3; i++)
            {
                if (i == skip) continue;
                Vector3 axis = rotation * (i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward);
                float dot = Vector3.Dot(axis, target);
                if (Mathf.Abs(dot) > bestDot)
                {
                    bestDot = Mathf.Abs(dot);
                    best = dot >= 0f ? axis : -axis;
                    index = i;
                }
            }
            return best;
        }

        private float ExtentAlong(Vector3 direction)
        {
            Vector3 half = Vector3.Scale(_box.size, transform.lossyScale) * 0.5f;
            Quaternion q = _body.rotation;
            return Mathf.Abs(Vector3.Dot(q * Vector3.right, direction)) * half.x
                 + Mathf.Abs(Vector3.Dot(q * Vector3.up, direction)) * half.y
                 + Mathf.Abs(Vector3.Dot(q * Vector3.forward, direction)) * half.z;
        }

        /// <summary>Is anything (wall, obstacle) along the hop path, including the landing spot?</summary>
        private bool IsPathBlocked(Vector3 path, Vector3 up)
        {
            float length = path.magnitude;
            if (length < 1e-3f) return false;
            Vector3 direction = path / length;
            float reach = length + ExtentAlong(direction) + 0.05f;
            Vector3 side = Vector3.Cross(up, direction).normalized;
            float sideOffset = ExtentAlong(side) * 0.8f;
            Vector3 centre = _body.worldCenterOfMass;
            for (int i = -1; i <= 1; i++)
            {
                if (Physics.Raycast(centre + side * (sideOffset * i), direction, out RaycastHit hit, reach, ~0, QueryTriggerInteraction.Ignore)
                    && hit.rigidbody != _body
                    && Mathf.Abs(Vector3.Dot(hit.normal, up)) < 0.5f)
                    return true;
            }
            return false;
        }

        private bool IsBlocked(Vector3 direction, Vector3 up, int cells = 1)
        {
            // Check every cell the box will pass/land on, centre + both sides.
            float reach = ExtentAlong(direction) * (2f * cells + 1f) + 0.05f;
            Vector3 side = Vector3.Cross(up, direction).normalized;
            float sideOffset = ExtentAlong(side) * 0.8f;
            Vector3 centre = _body.worldCenterOfMass;
            for (int i = -1; i <= 1; i++)
            {
                Vector3 origin = centre + side * (sideOffset * i);
                if (Physics.Raycast(origin, direction, out RaycastHit hit, reach, ~0, QueryTriggerInteraction.Ignore)
                    && hit.rigidbody != _body
                    && Mathf.Abs(Vector3.Dot(hit.normal, up)) < 0.5f)
                    return true;
            }
            return false;
        }

        /// <summary>Head-on hit into an obstacle while hopping -> knock-back. Checked on enter AND stay (box resting against it).</summary>
        private void CheckBonk(Collision collision)
        {
            if (_bonkEnabled && !_isBonk && (_state == TumbleState.Hop || _state == TumbleState.Flip || _state == TumbleState.Slide))
            {
                var parcelObstacle = collision.collider.GetComponentInParent<ParcelObstacle>();
                bool isObstacle = !_bonkOnlyTrackWalls || parcelObstacle != null || collision.collider.GetComponentInParent<TrackWall>() != null;
                Vector3 centre = _body.worldCenterOfMass;
                for (int i = 0; isObstacle && i < collision.contactCount; i++)
                {
                    ContactPoint contact = collision.GetContact(i);
                    Vector3 wallNormal = contact.normal;
                    bool faceHit = Mathf.Abs(Vector3.Dot(wallNormal, _trackUp)) < 0.5f && Vector3.Dot(wallNormal, _surfaceForward) < -0.5f;
                    // Low obstacles: catching the top edge with the front of the box also counts (no climbing over without a jump).
                    Vector3 offset = contact.point - centre;
                    bool edgeHit = parcelObstacle != null && !_isJump
                                   && Vector3.Dot(offset, _surfaceForward) > 0.2f
                                   && Vector3.Dot(offset, _trackUp) < 0.15f;
                    bool overheadHit = parcelObstacle != null && parcelObstacle.Kind == ParcelObstacleKind.Overhead; // beam: only sliding gets under
                    if (faceHit || edgeHit || overheadHit)
                    {
                        _bonkPending = true;
                        break;
                    }
                }
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            Collect(collision);
            CheckBonk(collision);
            float impact = 0f;
            Vector3 normal = Vector3.up;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint contact = collision.GetContact(i);
                if (Vector3.Dot(contact.normal, _trackUp) > 0.6f)
                {
                    float speed = Vector3.Dot(collision.relativeVelocity, contact.normal);
                    if (speed > impact) { impact = speed; normal = contact.normal; }
                }
            }
            // Landings driven by the controller report their own impact; here only 'free' hits (falls, bumps).
            if (impact > 0.2f && Time.time - _lastImpactTime > 0.12f && _state != TumbleState.Hop && _state != TumbleState.Flip && _state != TumbleState.Slide)
            {
                _lastImpactTime = Time.time;
                Impact?.Invoke(impact, normal);
            }
        }

        private void OnCollisionStay(Collision collision)
        {
            Collect(collision);
            if (!_bonkPending && (_state == TumbleState.Slide || (_state == TumbleState.Hop && Time.time - _hopStart > 0.02f))) CheckBonk(collision);
        }

        private void Collect(Collision collision)
        {
            for (int i = 0; i < collision.contactCount; i++)
            {
                Vector3 normal = collision.GetContact(i).normal;
                float upDot = Vector3.Dot(normal, _trackUp);
                if (upDot > 0.6f) { _groundContacts++; _groundNormalSum += normal; }
                else if (Mathf.Abs(upDot) < 0.5f) { _wallContacts++; _wallNormalSum += normal; }
            }
        }

        private void OnDrawGizmos()
        {
            if (!_drawDebug || !Application.isPlaying) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(transform.position, Forward * 1.5f);
            if (_state == TumbleState.Flip)
            {
                Gizmos.color = Color.yellow;
                Gizmos.DrawSphere(_flipPivot, 0.06f);
                Gizmos.DrawRay(_flipPivot, _flipAxis * 0.6f);
            }
            if (_hasTrackPoint)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawWireSphere(_trackPoint, 0.15f);
            }
        }
    }
}
