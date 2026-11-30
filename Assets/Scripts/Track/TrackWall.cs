using UnityEngine;

namespace ParcelEscape.Track
{
    /// <summary>
    /// Put on the root of a wall prefab. Pivot: bottom center, Z = travel direction.
    /// Width/Height are the real size of the model. The track scales X so three walls exactly fill the floor width,
    /// and Y to the track's Wall Height (independent of the width).
    /// Test breaking: when the parcel hits a breakable wall with enough mass, the Breakable Part (e.g. the glass
    /// panel) shatters into big chunks and the wall's main collider turns off, so the parcel passes through the opening
    /// while the frame (with its own colliders) stays. Without a Breakable Part the whole wall shatters.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrackWall : MonoBehaviour
    {
        private const string PanelName = "Panel";

        [SerializeField] private TrackWallType _type = TrackWallType.Glass;
        [SerializeField, Min(0.01f)] private float _width = 4f / 3f;
        [SerializeField, Min(0.01f)] private float _height = 2f;

        [Header("Breaking (test)")]
        [SerializeField] private bool _breakable = true;
        [Tooltip("The part that shatters (glass panel). Empty = the whole wall shatters.")]
        [SerializeField] private Transform _breakablePart;
        [Tooltip("Parcel mass (kg) needed to break this wall. Metal never breaks.")]
        [SerializeField, Min(0f)] private float _breakMinMass;
        [Tooltip("How many chunks across (x) and up (y).")]
        [SerializeField] private Vector2Int _shardGrid = new Vector2Int(3, 4);
        [SerializeField, Min(0.1f)] private float _shardLifetime = 2.5f;
        [SerializeField, Min(0.001f)] private float _shardMass = 0.05f;
        [Tooltip("Share of the parcel's speed kept after breaking through.")]
        [SerializeField, Range(0f, 1f)] private float _keepSpeed = 0.8f;

        private bool _isBroken;

        public TrackWallType Type => _type;
        public float Width => _width;
        public float Height => _height;
        public bool IsBreakable => _breakable && _type != TrackWallType.Metal && _type != TrackWallType.None;
        public float BreakMinMass => _breakMinMass;

        private void OnCollisionEnter(Collision collision)
        {
            if (_isBroken || !IsBreakable)
            {
                return;
            }

            Rigidbody body = collision.rigidbody;
            if (!body || !body.TryGetComponent(out ParcelMovement movement) || body.mass < _breakMinMass)
            {
                return;
            }

            Break(body, movement, collision.relativeVelocity.magnitude);
        }

        public void Break(Rigidbody parcel, ParcelMovement movement, float impactSpeed)
        {
            _isBroken = true;

            // The hit already stopped the parcel; give it back most of its speed along the track.
            Vector3 forward = movement ? movement.Forward : transform.forward;
            Vector3 velocity = forward * (impactSpeed * _keepSpeed);
            velocity.y = parcel.linearVelocity.y;
            parcel.linearVelocity = velocity;

            Transform part = _breakablePart ? _breakablePart : transform;
            SpawnShards(part, parcel, forward, impactSpeed);

            if (_breakablePart)
            {
                // Keep the frame: drop the full-size blocking collider, hide the panel, frame colliders stay.
                if (TryGetComponent(out Collider mainCollider))
                {
                    mainCollider.enabled = false;
                }

                _breakablePart.gameObject.SetActive(false);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Splits a part into a grid of chunks. The part is treated as a unit cube in its own space (like a scaled
        /// Cube primitive); for the whole wall the space is the wall's Width x Height x collider depth.
        /// </summary>
        private void SpawnShards(Transform part, Rigidbody parcel, Vector3 forward, float impactSpeed)
        {
            Material material = FindShardMaterial(part);
            Collider[] parcelColliders = parcel.GetComponentsInChildren<Collider>();

            bool isWholeWall = part == transform;
            float depth = TryGetComponent(out BoxCollider box) ? box.size.z : 0.2f;
            Vector3 partSize = isWholeWall ? new Vector3(_width, _height, depth) : Vector3.one;
            Vector3 partOrigin = isWholeWall ? new Vector3(0f, _height * 0.5f, 0f) : Vector3.zero;

            int columns = Mathf.Max(1, _shardGrid.x);
            int rows = Mathf.Max(1, _shardGrid.y);
            var localSize = new Vector3(partSize.x / columns, partSize.y / rows, partSize.z);
            Vector3 worldSize = Vector3.Scale(part.lossyScale, localSize) * 0.96f;

            for (int x = 0; x < columns; x++)
            {
                for (int y = 0; y < rows; y++)
                {
                    Vector3 localCenter = partOrigin + new Vector3(
                        (-partSize.x * 0.5f) + ((x + 0.5f) * localSize.x),
                        (-partSize.y * 0.5f) + ((y + 0.5f) * localSize.y),
                        0f);

                    GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    shard.name = $"{name}_Shard";
                    shard.transform.SetPositionAndRotation(part.TransformPoint(localCenter), part.rotation);
                    shard.transform.localScale = worldSize;
                    if (material)
                    {
                        shard.GetComponent<MeshRenderer>().sharedMaterial = material;
                    }

                    Collider shardCollider = shard.GetComponent<Collider>();
                    foreach (Collider parcelCollider in parcelColliders)
                    {
                        Physics.IgnoreCollision(shardCollider, parcelCollider);
                    }

                    var body = shard.AddComponent<Rigidbody>();
                    body.mass = _shardMass;
                    Vector3 spread = (transform.right * Random.Range(-1.5f, 1.5f)) + (Vector3.up * Random.Range(0.5f, 2.5f));
                    body.linearVelocity = (forward * (impactSpeed * Random.Range(0.4f, 0.9f))) + spread;
                    body.angularVelocity = Random.insideUnitSphere * 8f;

                    Destroy(shard, _shardLifetime * Random.Range(0.8f, 1.2f));
                }
            }
        }

        private Material FindShardMaterial(Transform part)
        {
            if (part.TryGetComponent(out Renderer partRenderer))
            {
                return partRenderer.sharedMaterial;
            }

            Transform panel = transform.Find(PanelName);
            if (panel && panel.TryGetComponent(out Renderer panelRenderer))
            {
                return panelRenderer.sharedMaterial;
            }

            Renderer any = GetComponentInChildren<Renderer>();
            return any ? any.sharedMaterial : null;
        }
    }
}
