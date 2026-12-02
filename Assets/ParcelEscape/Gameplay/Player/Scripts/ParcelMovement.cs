using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ParcelEscape
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ParcelMovement : MonoBehaviour, IParcelHeading
    {
        [SerializeField] private DirectionNode _initialDirectionNode;
        [SerializeField] private float _forwardImpulseForce = 1.3f;
        [SerializeField, Min(0.02f)] private float _forwardImpulseInterval = 0.3f;
        [SerializeField] private Vector3 _forwardImpulseOffset;
        [SerializeField] private float _sideImpulseForce = 0.8f;
        [SerializeField, Min(0.02f)] private float _sideImpulseInterval = 0.18f;
        [SerializeField] private Vector3 _sideImpulseOffset = new Vector3(0.4f, 0.1f, 0.4f);
        [SerializeField] private bool _enableReleaseBrake = true;
        [SerializeField, Min(0)] private float _releaseBrakeStrength = 0.35f;
        [SerializeField, Min(0.001f)] private float _initialMass = 1f;
        [SerializeField, Min(0.001f)] private float _minMass = 0.1f;
        [SerializeField, Min(0.001f)] private float _maxMass = 20f;
        [SerializeField] private bool _enableAdditionalTorque;
        [SerializeField] private float _forwardTorqueStrength = 0.1f;
        [SerializeField] private float _sideTorqueStrength = 0.1f;
        [SerializeField, Range(0,1)] private float _torqueRandomness;
        private readonly Queue<int> _events = new Queue<int>();
        private Rigidbody _body;
        private int _held;
        private InputAction _touchPress;
        [SerializeField, Min(0.01f)] private float _maxSpeed = 8f;
        public float MaxSpeed
        {
            get => _maxSpeed;
            set => _maxSpeed = Mathf.Max(0.01f, value);
        }
        private float _forwardTimer;
        private float _sideTimer;
        public Vector3 Forward { get; private set; } = Vector3.forward;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.mass = Mathf.Clamp(_initialMass, _minMass, Mathf.Max(_minMass, _maxMass));
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            if (_initialDirectionNode) SetDirection(_initialDirectionNode.transform);
        }

        public void SetDirection(Transform node)
        {
            Vector3 flat = Vector3.ProjectOnPlane(node.forward, Vector3.up);
            if (flat.sqrMagnitude > 0.0001f) Forward = flat.normalized;
        }

        private void OnEnable()
        {
            _touchPress = new InputAction(binding: "<Touchscreen>/primaryTouch/press", type: InputActionType.Button);
            _touchPress.performed += OnTouchPressed;
            _touchPress.canceled += OnTouchReleased;
            _touchPress.Enable();
        }

        private void OnDisable()
        {
            _touchPress.Disable();
            _touchPress.Dispose();
            _events.Clear();
            _held = 0;
        }

        private void OnTouchPressed(InputAction.CallbackContext context)
        {
            var screen = (Touchscreen)context.control.device;
            Press(screen.primaryTouch.position.ReadValue().x);
        }

        private void OnTouchReleased(InputAction.CallbackContext context)
        {
            _events.Enqueue(0);
        }

        private void Press(float x)
        {
            _events.Enqueue(x < Screen.width * 0.5f ? -1 : 1);
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || _touchPress.IsPressed()) return;
            if (mouse.leftButton.wasPressedThisFrame) Press(mouse.position.ReadValue().x);
            if (mouse.leftButton.wasReleasedThisFrame) _events.Enqueue(0);
        }

        private void FixedUpdate()
        {
            _body.maxLinearVelocity = MaxSpeed;
            Vector3 right = Vector3.Cross(Vector3.up, Forward);
            _forwardTimer -= Time.fixedDeltaTime;
            if (_forwardTimer <= 0f)
            {
                Push(Forward, _forwardImpulseForce, _forwardImpulseOffset, right, _forwardTorqueStrength);
                _forwardTimer += Mathf.Max(Time.fixedDeltaTime, _forwardImpulseInterval);
            }
            _sideTimer -= Time.fixedDeltaTime;
            while (_events.Count > 0)
            {
                int side = _events.Dequeue();
                if (side == 0 && _held != 0 && _enableReleaseBrake)
                {
                    float speed = Mathf.Max(0, Vector3.Dot(_body.linearVelocity, right) * _held);
                    float brake = Mathf.Min(_releaseBrakeStrength, speed * _body.mass * 0.8f);
                    _body.AddForce(-right * (_held * brake), ForceMode.Impulse);
                    float spin = Vector3.Dot(_body.angularVelocity, Forward);
                    Vector3 localAxis = Quaternion.Inverse(_body.rotation * _body.inertiaTensorRotation) * Forward;
                    Vector3 inertia = _body.inertiaTensor;
                    float inverseInertia = localAxis.x * localAxis.x / inertia.x + localAxis.y * localAxis.y / inertia.y + localAxis.z * localAxis.z / inertia.z;
                    float torque = Mathf.Min(brake + Mathf.Min(_releaseBrakeStrength, Mathf.Abs(spin)), Mathf.Abs(spin) * 0.5f / inverseInertia);
                    _body.AddTorque(-Forward * (Mathf.Sign(spin) * torque), ForceMode.Impulse);
                }
                _held = side;
                if (side != 0)
                {
                    PushSide(right);
                    _sideTimer = _sideImpulseInterval;
                }
            }
            if (_held != 0 && _sideTimer <= 0f)
            {
                PushSide(right);
                _sideTimer += Mathf.Max(Time.fixedDeltaTime, _sideImpulseInterval);
            }
        }

        private void PushSide(Vector3 right)
        {
            Vector3 offset = _sideImpulseOffset;
            offset.x *= -_held;
            Push(right * _held, _sideImpulseForce, offset, -Forward * _held, _sideTorqueStrength);
        }

        private void Push(Vector3 direction, float strength, Vector3 offset, Vector3 axis, float torque)
        {
            Vector3 point = _body.worldCenterOfMass + Quaternion.LookRotation(Forward) * offset;
            _body.AddForceAtPosition(direction * strength, point, ForceMode.Impulse);
            if (_enableAdditionalTorque)
            {
                float factor = 1f + Random.Range(-_torqueRandomness, _torqueRandomness);
                _body.AddTorque(axis * (torque * factor), ForceMode.Impulse);
            }
        }
    }
}
