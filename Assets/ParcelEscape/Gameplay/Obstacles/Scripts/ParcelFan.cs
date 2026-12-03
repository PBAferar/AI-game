using UnityEngine;

namespace ParcelEscape
{
    /// <summary>
    /// Fan / air elevator (blockout). The parcel rolling onto the fan is lifted straight up softly, hovers,
    /// then drifts over and settles onto the Landing Target (e.g. the start of a higher track right next to it).
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ParcelFan : MonoBehaviour
    {
        [Tooltip("Where the parcel should land (a point on the floor of the target track).")]
        [SerializeField] private Transform _landingTarget;
        [Tooltip("How much higher than the landing point the arc goes.")]
        [SerializeField, Min(0.2f)] private float _apexAboveLanding = 1.2f;
        [Tooltip("Quarter-turns in the air (4 = one somersault).")]
        [SerializeField, Range(0, 12)] private int _faces = 0;
        [Tooltip("How long the lift takes, seconds. Longer = floatier.")]
        [SerializeField, Min(0.5f)] private float _duration = 2.6f;
        [SerializeField, Min(0f)] private float _cooldown = 1f;

        private float _lastLaunch = -10f;

        private void Reset()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other) => TryLaunch(other);
        private void OnTriggerStay(Collider other) => TryLaunch(other);

        private void TryLaunch(Collider other)
        {
            if (!_landingTarget || Time.time - _lastLaunch < _cooldown) return;
            Rigidbody body = other.attachedRigidbody;
            if (!body || !body.TryGetComponent(out ParcelTumbleController parcel)) return;
            if (parcel.IsLaunching) return;
            _lastLaunch = Time.time;
            parcel.Launch(_landingTarget.position, _apexAboveLanding, _faces, _duration, transform.position);
            foreach (var spin in GetComponentsInChildren<ParcelSpin>()) spin.Boost(1.5f);
        }

        private void OnDrawGizmos()
        {
            if (!_landingTarget) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position, _landingTarget.position);
            Gizmos.DrawWireSphere(_landingTarget.position, 0.4f);
        }
    }
}
