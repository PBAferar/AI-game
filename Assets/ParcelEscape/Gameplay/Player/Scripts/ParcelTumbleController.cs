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
        public enum TumbleState { Rest, Flip, Hop, Air }

        [Header("Track")]
        [SerializeField] private TrackPath _track;
        [SerializeField] private Vector3 _fallbackForward = Vector3.forward;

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
        private bool _bonkPending;
        private float _lastImpactTime = -1f;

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
            _spawnPosition = _body.position;
            _spawnRotation = _body.rotation;
            Vector3 flat = Vector3.ProjectOnPlane(_fallbackForward, Vector3.up);
            if (flat.sqrMagnitude > 1e-4f) Forward = flat.normalized;
            if (!_track) _track = FindFirstObjectByType<TrackPath>();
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
                if (keys.wKey.wasPressedThisFrame || keys.upArrowKey.wasPressedThisFrame) JumpRequested?.Invoke(); // Space = pause (review camera)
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
                else if (delta.y > 0f) JumpRequested?.Invoke();                                 // swipe up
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

            if (_bonkPending) { _bonkPending = false; StartBonk(); }

            switch (_state)
            {
                case TumbleState.Flip: StepFlip(dt); break;
                case TumbleState.Rest: StepRest(dt); break;
                case TumbleState.Hop: StepHop(dt); break;
                case TumbleState.Air: StepAir(dt); break;
            }

            if (_touchingWall) ApplyWall();
            CheckDeath();
        }

        private void SampleTrack()
        {
            Vector3 forward = _fallbackForward;
            Vector3 up = Vector3.up;
            _hasTrackPoint = false;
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
        private void StartHop(Vector3 direction, Vector3 up, float height, int faces, float distance, float extraAngle, bool bonk)
        {
            float g = Mathf.Abs(Physics.gravity.y);
            float rise = Mathf.Sqrt(2f * g * height);
            float flight = rise / g + Mathf.Sqrt(2f * height / (g * _fallGravityMultiplier));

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

        private void OnCollisionEnter(Collision collision)
        {
            Collect(collision);
            if (_bonkEnabled && !_isBonk && (_state == TumbleState.Hop || _state == TumbleState.Flip))
            {
                bool isObstacle = !_bonkOnlyTrackWalls || collision.collider.GetComponentInParent<TrackWall>() != null;
                for (int i = 0; isObstacle && i < collision.contactCount; i++)
                {
                    Vector3 wallNormal = collision.GetContact(i).normal;
                    if (Mathf.Abs(Vector3.Dot(wallNormal, _trackUp)) < 0.5f && Vector3.Dot(wallNormal, _surfaceForward) < -0.5f)
                    {
                        _bonkPending = true;
                        break;
                    }
                }
            }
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
            if (impact > 0.2f && Time.time - _lastImpactTime > 0.12f && _state != TumbleState.Hop && _state != TumbleState.Flip)
            {
                _lastImpactTime = Time.time;
                Impact?.Invoke(impact, normal);
            }
        }

        private void OnCollisionStay(Collision collision) => Collect(collision);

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
