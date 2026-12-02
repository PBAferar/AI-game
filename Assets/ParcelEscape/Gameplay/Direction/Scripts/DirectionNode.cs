using UnityEngine;

namespace ParcelEscape
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class DirectionNode : MonoBehaviour
    {
        [SerializeField] private bool _showDirectionGizmos = true;
        [SerializeField, Min(0)] private float _directionGizmoLength = 3f;

        private void OnTriggerEnter(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (body && body.TryGetComponent(out ParcelMovement movement))
            {
                movement.SetDirection(transform);
            }
        }

        private void OnDrawGizmos()
        {
            if (_showDirectionGizmos)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawRay(transform.position, transform.forward * _directionGizmoLength);
            }
        }
    }
}
