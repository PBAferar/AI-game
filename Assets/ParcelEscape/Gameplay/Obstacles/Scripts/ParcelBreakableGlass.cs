using UnityEngine;

namespace ParcelEscape
{
    /// <summary>
    /// Window glass: a trigger the parcel can only reach in the air (the metal sill below blocks it on the ground).
    /// Flying into it shatters it into chunks; the parcel keeps its speed.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class ParcelBreakableGlass : MonoBehaviour
    {
        [SerializeField] private Vector2Int _shardGrid = new Vector2Int(3, 3);
        [SerializeField, Min(0.1f)] private float _shardLifetime = 2.5f;
        [SerializeField, Min(0.001f)] private float _shardMass = 0.05f;
        [Tooltip("Restore the glass after this many seconds (0 = never). Handy for testing loops.")]
        [SerializeField, Min(0f)] private float _respawnAfter = 3f;

        private bool _broken;
        private float _brokenAt;
        private Renderer _renderer;
        private Collider _collider;

        public bool IsBroken => _broken;

        private void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _collider = GetComponent<Collider>();
            _collider.isTrigger = true;
        }

        private void Update()
        {
            if (_broken && _respawnAfter > 0f && Time.time - _brokenAt > _respawnAfter)
            {
                _broken = false;
                if (_renderer) _renderer.enabled = true;
                _collider.enabled = true;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_broken) return;
            Rigidbody body = other.attachedRigidbody;
            if (!body || !body.GetComponent<ParcelTumbleController>()) return;
            Break(body);
        }

        public void Break(Rigidbody parcel)
        {
            _broken = true;
            _brokenAt = Time.time;
            if (_renderer) _renderer.enabled = false;
            _collider.enabled = false;

            Material material = _renderer ? _renderer.sharedMaterial : null;
            Collider[] parcelColliders = parcel.GetComponentsInChildren<Collider>();
            Vector3 velocity = parcel.linearVelocity;
            int columns = Mathf.Max(1, _shardGrid.x), rows = Mathf.Max(1, _shardGrid.y);
            Vector3 size = transform.lossyScale;
            Vector3 shardSize = new Vector3(size.x / columns, size.y / rows, size.z) * 0.95f;

            for (int x = 0; x < columns; x++)
            for (int y = 0; y < rows; y++)
            {
                Vector3 local = new Vector3(-0.5f + (x + 0.5f) / columns, -0.5f + (y + 0.5f) / rows, 0f);
                GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = name + "_Shard";
                shard.transform.SetPositionAndRotation(transform.TransformPoint(local), transform.rotation);
                shard.transform.localScale = shardSize;
                if (material) shard.GetComponent<MeshRenderer>().sharedMaterial = material;
                Collider shardCollider = shard.GetComponent<Collider>();
                foreach (Collider c in parcelColliders) Physics.IgnoreCollision(shardCollider, c);
                var rb = shard.AddComponent<Rigidbody>();
                rb.mass = _shardMass;
                rb.linearVelocity = velocity * Random.Range(0.5f, 1f) + transform.right * Random.Range(-2f, 2f) + Vector3.up * Random.Range(0.5f, 2.5f);
                rb.angularVelocity = Random.insideUnitSphere * 10f;
                Destroy(shard, _shardLifetime * Random.Range(0.8f, 1.2f));
            }
        }
    }
}
