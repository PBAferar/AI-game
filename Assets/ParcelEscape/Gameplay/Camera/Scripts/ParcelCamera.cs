using UnityEngine;

namespace ParcelEscape
{
    public sealed class ParcelCamera : MonoBehaviour
    {
        [SerializeField] private ParcelMovement _target;
        [SerializeField, Min(0)] private float _followLag = 0.18f;
        private Vector3 _offset;
        private Vector3 _velocity;
        private Quaternion _view;
        private Quaternion _heading;
        private Vector3 _focus;

        private void Start()
        {
            _focus = _target.transform.position;
            _heading = Quaternion.LookRotation(_target.Forward);
            _offset = Quaternion.Inverse(_heading) * (transform.position - _focus);
            _view = Quaternion.Inverse(_heading) * transform.rotation;
        }

        private void LateUpdate()
        {
            if (Time.deltaTime <= 0f) return;
            Vector3 position = _target.transform.position;
            Quaternion direction = Quaternion.LookRotation(_target.Forward);
            if (_followLag > 0f)
            {
                _focus = Vector3.SmoothDamp(_focus, position, ref _velocity, _followLag);
                float blend = 1f - Mathf.Exp(-Time.deltaTime / _followLag);
                _heading = Quaternion.Slerp(_heading, direction, blend);
            }
            else
            {
                _focus = position;
                _heading = direction;
                _velocity = Vector3.zero;
            }
            transform.SetPositionAndRotation(_focus + _heading * _offset, _heading * _view);
        }
    }
}
