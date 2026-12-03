using UnityEngine;

namespace ParcelEscape
{
    /// <summary>Spins a transform around its local up axis (fan blades etc.). Boost() spins it up for a moment.</summary>
    public sealed class ParcelSpin : MonoBehaviour
    {
        [SerializeField] private float _degreesPerSecond = 720f;
        [SerializeField, Min(1f)] private float _boostMultiplier = 4f;
        private float _boost;

        public void Boost(float seconds) => _boost = Mathf.Max(_boost, seconds);

        private void Update()
        {
            float k = _boost > 0f ? Mathf.Lerp(1f, _boostMultiplier, Mathf.Clamp01(_boost)) : 1f;
            _boost = Mathf.Max(0f, _boost - Time.deltaTime);
            transform.Rotate(0f, _degreesPerSecond * k * Time.deltaTime, 0f, Space.Self);
        }
    }
}
