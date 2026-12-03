using UnityEngine;
using UnityEngine.InputSystem;

namespace ParcelEscape
{
    /// <summary>
    /// Review camera for tuning the parcel: follows the target like the game camera,
    /// but the view angle can be changed live (Inspector sliders, hotkeys, right-mouse drag).
    /// Azimuth: 0 = behind, 90 = right profile, 180 = front, -90 = left profile.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class ParcelOrbitCamera : MonoBehaviour
    {
        [Tooltip("Any component implementing IParcelHeading (ParcelTumbleController, ParcelMovement).")]
        [SerializeField] private MonoBehaviour _target;

        [Header("View")]
        [SerializeField, Range(-180f, 180f)] private float _azimuth = 55f;
        [SerializeField, Range(-10f, 85f)] private float _elevation = 30f;
        [SerializeField, Range(2f, 25f)] private float _distance = 7.5f;
        [SerializeField] private float _lookHeight = 0.2f;

        [Header("Follow")]
        [SerializeField, Min(0f)] private float _followLag = 0.12f;
        [Tooltip("Turn with the track. Off = fixed world direction.")]
        [SerializeField] private bool _followHeading = true;
        [Tooltip("Camera height follows the floor the box rests on, not every hop.")]
        [SerializeField] private bool _ignoreHops = true;
        [SerializeField, Min(0f)] private float _verticalLag = 0.25f;
        [Tooltip("How fast presets blend (higher = faster).")]
        [SerializeField, Min(0.5f)] private float _presetBlend = 6f;

        [Header("Controls")]
        [SerializeField] private float _orbitSpeed = 120f;
        [SerializeField] private float _mouseOrbit = 0.25f;
        [SerializeField] private bool _showHelp = true;

        private float _goalAzimuth, _goalElevation, _goalDistance;
        private bool _blending;
        private Vector3 _focus;
        private Vector3 _focusVelocity;
        private float _focusY;
        private float _focusYVelocity;
        private float _restY;
        private bool _paused;
        private float _savedTimeScale = 1f;
        private Quaternion _heading = Quaternion.identity;
        private string _presetName = "3/4";

        private IParcelHeading Heading => _target as IParcelHeading;

        private void Start()
        {
            if (!_target) return;
            _focus = _target.transform.position;
            _focusY = _restY = _focus.y;
            _heading = HeadingRotation();
        }

        private Quaternion HeadingRotation()
        {
            Vector3 f = Heading != null ? Heading.Forward : Vector3.forward;
            f = Vector3.ProjectOnPlane(f, Vector3.up);
            return f.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(f.normalized) : Quaternion.identity;
        }

        private void Preset(string name, float azimuth, float elevation, float distance)
        {
            _presetName = name;
            _goalAzimuth = azimuth; _goalElevation = elevation; _goalDistance = distance;
            _blending = true;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Keyboard k = Keyboard.current;
            Mouse m = Mouse.current;
            if (k != null)
            {
                if (k.digit1Key.wasPressedThisFrame) Preset("Behind", 0f, 25f, 8f);
                if (k.digit2Key.wasPressedThisFrame) Preset("3/4", 55f, 30f, 7.5f);
                if (k.digit3Key.wasPressedThisFrame) Preset("Profile", 90f, 8f, 7f);
                if (k.digit4Key.wasPressedThisFrame) Preset("Front 3/4", 150f, 25f, 8f);
                if (k.digit5Key.wasPressedThisFrame) Preset("Top", 0f, 80f, 10f);
                if (k.digit6Key.wasPressedThisFrame) Preset("Low hero", 35f, 3f, 5f);

                float orbit = 0f, tilt = 0f, zoom = 0f;
                if (k.qKey.isPressed) orbit -= 1f;
                if (k.eKey.isPressed) orbit += 1f;
                if (k.rKey.isPressed) tilt += 1f;
                if (k.fKey.isPressed) tilt -= 1f;
                if (k.zKey.isPressed) zoom -= 1f;
                if (k.xKey.isPressed) zoom += 1f;
                if (orbit != 0f || tilt != 0f || zoom != 0f)
                {
                    _blending = false; _presetName = "Custom";
                    _azimuth += orbit * _orbitSpeed * dt;
                    _elevation += tilt * _orbitSpeed * 0.5f * dt;
                    _distance += zoom * 6f * dt;
                }
                if (k.hKey.wasPressedThisFrame) _showHelp = !_showHelp;
                if (k.spaceKey.wasPressedThisFrame || k.pKey.wasPressedThisFrame) TogglePause();
            }
            if (m != null)
            {
                if (m.rightButton.isPressed)
                {
                    Vector2 d = m.delta.ReadValue();
                    _blending = false; _presetName = "Custom";
                    _azimuth += d.x * _mouseOrbit;
                    _elevation -= d.y * _mouseOrbit;
                }
                float scroll = m.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) { _blending = false; _distance -= Mathf.Sign(scroll) * 0.6f; }
            }

            if (_blending)
            {
                float b = 1f - Mathf.Exp(-_presetBlend * dt);
                _azimuth = Mathf.LerpAngle(_azimuth, _goalAzimuth, b);
                _elevation = Mathf.Lerp(_elevation, _goalElevation, b);
                _distance = Mathf.Lerp(_distance, _goalDistance, b);
                if (Mathf.Abs(Mathf.DeltaAngle(_azimuth, _goalAzimuth)) < 0.1f && Mathf.Abs(_distance - _goalDistance) < 0.01f) _blending = false;
            }

            _azimuth = Mathf.Repeat(_azimuth + 180f, 360f) - 180f;
            _elevation = Mathf.Clamp(_elevation, -10f, 85f);
            _distance = Mathf.Clamp(_distance, 2f, 25f);
        }

        private void TogglePause()
        {
            _paused = !_paused;
            if (_paused) { _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f; Time.timeScale = 0f; }
            else Time.timeScale = _savedTimeScale;
        }

        private void OnDisable()
        {
            if (_paused) { _paused = false; Time.timeScale = _savedTimeScale; }
        }

        private void LateUpdate()
        {
            if (!_target) return;
            float dt = Time.unscaledDeltaTime; // keeps orbiting while paused
            if (dt <= 0f) return;

            Vector3 position = _target.transform.position;

            // Height: hold the resting height during hops, follow freely when falling / on slopes.
            var tumble = _target as ParcelTumbleController;
            if (!_ignoreHops || tumble == null || tumble.State == ParcelTumbleController.TumbleState.Rest || tumble.State == ParcelTumbleController.TumbleState.Air || tumble.IsLaunching)
                _restY = position.y;
            else
                _restY = Mathf.Min(_restY, position.y); // never above the box, catches drops at once

            Quaternion heading = _followHeading ? HeadingRotation() : Quaternion.identity;
            if (!_paused)
            {
                if (_followLag > 0f)
                {
                    Vector3 flat = new Vector3(position.x, _focus.y, position.z);
                    _focus = Vector3.SmoothDamp(_focus, flat, ref _focusVelocity, _followLag, Mathf.Infinity, dt);
                    _heading = Quaternion.Slerp(_heading, heading, 1f - Mathf.Exp(-dt / _followLag));
                }
                else
                {
                    _focus = position;
                    _heading = heading;
                }
                _focusY = _verticalLag > 0f ? Mathf.SmoothDamp(_focusY, _restY, ref _focusYVelocity, _verticalLag, Mathf.Infinity, dt) : _restY;
                _focus.y = _focusY;
            }

            Quaternion view = _heading * Quaternion.Euler(_elevation, -_azimuth, 0f);
            Vector3 look = _focus + Vector3.up * _lookHeight;
            transform.SetPositionAndRotation(look - view * Vector3.forward * _distance, view);
        }

        private void OnGUI()
        {
            if (!_showHelp) return;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(8, 8, 320, 104), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(16, 12, 290, 100),
                $"Camera: {_presetName}  (az {_azimuth:0}°, el {_elevation:0}°, {_distance:0.0} m)\n" +
                "1 behind  2 3/4  3 profile  4 front  5 top  6 low\n" +
                "Q/E orbit   R/F tilt   Z/X zoom   RMB drag   wheel\n" +
                "Space/P pause      H hide this help");
            if (_paused)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(new Rect(Screen.width * 0.5f - 60, 12, 120, 30), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(Screen.width * 0.5f - 30, 17, 100, 24), "⏸ PAUSE");
            }
        }
    }
}
