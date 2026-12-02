using System.Collections.Generic;
using UnityEngine;

namespace ParcelEscape.Track
{
    public enum TrackSlopeMode
    {
        /// <summary>One continuous smooth curve through all point heights. Rounded hilltops and dips.</summary>
        Smooth,
        /// <summary>Straight grades between points, softened only near each point by SlopeSmoothing.</summary>
        Road,
    }

    /// <summary>
    /// Procedural track: drag control points, corners are rounded with true circular arcs of a per-point radius,
    /// hills follow a smooth vertical curve, and the floor + borders + deck mesh and its collider are rebuilt
    /// automatically. Zones along the track add gaps and rows of walls, either generated (Auto) or hand-placed (Manual).
    /// The mesh is generated on enable and is not stored in the scene file; generated walls are regular scene objects.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class TrackPath : MonoBehaviour
    {
        private const float MinRadiusMargin = 0.1f;
        private const float NewPointDistance = 10f;
        private const string GeneratedContainerName = "_Generated";

        [SerializeField] private List<TrackPoint> _points = new List<TrackPoint>();
        [SerializeField, Min(0.5f)] private float _defaultCornerRadius = 5f;
        [Tooltip("Smooth: one soft curve through all heights. Road: straight slopes with soft joints (uses Slope Smoothing).")]
        [SerializeField] private TrackSlopeMode _slopeMode = TrackSlopeMode.Smooth;
        [Tooltip("Length in meters of the soft transition where the slope changes. 0 = sharp kink.")]
        [SerializeField, Min(0f)] private float _defaultSlopeSmoothing = 12f;
        [SerializeField] private TrackProfile _profile = new TrackProfile();

        [Header("Zones (gaps, walls)")]
        [SerializeField] private List<TrackFeature> _features = new List<TrackFeature>();
        [SerializeField] private TrackWall _metalWallPrefab;
        [SerializeField] private TrackWall _glassWallPrefab;
        [SerializeField] private TrackWall _woodWallPrefab;
        [Tooltip("Height of the obstacle walls. Their width always follows the floor width (1/3 each).")]
        [SerializeField, Min(0.1f)] private float _wallHeight = 2f;

        [Header("Metrics")]
        [Tooltip("Size of the parcel, shown in the Scene view as a scale reference. Does not affect gameplay.")]
        [SerializeField, Min(0.05f)] private float _parcelReferenceSize = 0.8f;

        [Header("Tessellation")]
        [Tooltip("Max degrees per arc segment. Smaller = smoother turns, more vertices.")]
        [SerializeField, Range(1f, 20f)] private float _arcAngleStep = 5f;
        [SerializeField, Min(0.5f)] private float _maxStraightSegmentLength = 4f;
        [Tooltip("Sample spacing on hills and dips. Smaller = smoother slopes.")]
        [SerializeField, Min(0.1f)] private float _slopeSampleStep = 0.75f;

        [Header("Materials")]
        [SerializeField] private Material _floorMaterial;
        [SerializeField] private Material _borderMaterial;
        [SerializeField] private Material _deckMaterial;

        [Header("Physics")]
        [SerializeField] private bool _generateCollider = true;
        [SerializeField] private PhysicsMaterial _colliderMaterial;

        private readonly List<TrackSample> _samples = new List<TrackSample>();
        private readonly List<TrackCorner> _corners = new List<TrackCorner>();
        private readonly List<TrackSlopeCurve> _slopes = new List<TrackSlopeCurve>();
        private readonly List<Vector2> _gaps = new List<Vector2>();
        private readonly List<TrackWallPlacement> _wallPlacements = new List<TrackWallPlacement>();
        private readonly List<float> _extraStations = new List<float>();
        private Mesh _mesh;
        private Mesh _collisionMesh;

        public IReadOnlyList<TrackPoint> Points => _points;
        public IReadOnlyList<TrackSample> Samples => _samples;
        public IReadOnlyList<TrackCorner> Corners => _corners;
        public IReadOnlyList<TrackSlopeCurve> Slopes => _slopes;
        public IReadOnlyList<Vector2> Gaps => _gaps;
        public IReadOnlyList<TrackWallPlacement> WallPlacements => _wallPlacements;
        public List<TrackFeature> Features => _features;
        public float DefaultSlopeSmoothing => _defaultSlopeSmoothing;
        public TrackSlopeMode SlopeMode => _slopeMode;
        public TrackProfile Profile => _profile;
        public float DefaultCornerRadius => _defaultCornerRadius;
        public float MinCornerRadius => _profile.HalfOuterWidth + MinRadiusMargin;
        public float Length => _samples.Count > 0 ? _samples[_samples.Count - 1].Distance : 0f;
        public float TotalStation => _samples.Count > 0 ? _samples[_samples.Count - 1].Station : 0f;
        public float LaneWidth => _profile.FloorWidth / TrackFeatureResolver.LaneCount;
        public float WallHeight => _wallHeight;
        public float ParcelReferenceSize => _parcelReferenceSize;

        /// <summary>Steepest slope along the track, in percent (100% = 45 degrees).</summary>
        public float MaxGradePercent
        {
            get
            {
                float max = 0f;
                foreach (TrackSample sample in _samples)
                {
                    max = Mathf.Max(max, Mathf.Abs(sample.Grade));
                }

                return max * 100f;
            }
        }

        // ---------- Points ----------

        public void SetPoint(int index, TrackPoint point)
        {
            point.CornerRadius = Mathf.Max(0f, point.CornerRadius);
            point.SlopeSmoothing = Mathf.Max(0f, point.SlopeSmoothing);
            _points[index] = point;
        }

        public void AddPointAtEnd()
        {
            int count = _points.Count;
            if (count == 0)
            {
                _points.Add(NewPoint(Vector3.zero));
                return;
            }

            Vector3 last = _points[count - 1].Position;
            Vector3 direction = Vector3.forward;
            if (count > 1)
            {
                Vector3 flat = last - _points[count - 2].Position;
                flat.y = 0f;
                if (flat.sqrMagnitude > 0.0001f)
                {
                    direction = flat.normalized;
                }
            }

            _points.Add(NewPoint(last + (direction * NewPointDistance)));
        }

        public void AddPoint(Vector3 localPosition)
        {
            _points.Add(NewPoint(localPosition));
        }

        public void InsertPoint(int index, Vector3 localPosition)
        {
            _points.Insert(Mathf.Clamp(index, 0, _points.Count), NewPoint(localPosition));
        }

        /// <summary>Inserts a point halfway to the next one; on the last point extends the track instead.</summary>
        public void InsertPointAfter(int index)
        {
            if (index < 0 || index >= _points.Count - 1)
            {
                AddPointAtEnd();
                return;
            }

            Vector3 middle = (_points[index].Position + _points[index + 1].Position) * 0.5f;
            _points.Insert(index + 1, NewPoint(middle));
        }

        public void RemovePoint(int index)
        {
            if (index >= 0 && index < _points.Count)
            {
                _points.RemoveAt(index);
            }
        }

        // ---------- Queries ----------

        /// <summary>Position and frame on the floor centerline at a plan-view station (local space).</summary>
        public void Evaluate(float station, out Vector3 position, out Vector3 tangent, out Vector3 up, out Vector3 right)
        {
            if (_samples.Count == 0)
            {
                position = Vector3.zero;
                tangent = Vector3.forward;
                up = Vector3.up;
                right = Vector3.right;
                return;
            }

            int high = FindSampleAbove(station);
            int low = Mathf.Max(0, high - 1);
            TrackSample a = _samples[low];
            TrackSample b = _samples[high];
            float span = b.Station - a.Station;
            float t = span > 0.0001f ? Mathf.Clamp01((station - a.Station) / span) : 0f;

            position = Vector3.Lerp(a.Position, b.Position, t);
            tangent = Vector3.Slerp(a.Tangent, b.Tangent, t).normalized;
            up = Vector3.Slerp(a.Up, b.Up, t).normalized;
            right = Vector3.Slerp(a.Right, b.Right, t).normalized;
        }

        /// <summary>Station of the centerline point closest to a local-space position.</summary>
        public float FindNearestStation(Vector3 localPosition)
        {
            float bestDistance = float.MaxValue;
            float bestStation = 0f;
            for (int i = 0; i < _samples.Count - 1; i++)
            {
                Vector3 a = _samples[i].Position;
                Vector3 segment = _samples[i + 1].Position - a;
                float lengthSq = segment.sqrMagnitude;
                float t = lengthSq > 0f ? Mathf.Clamp01(Vector3.Dot(localPosition - a, segment) / lengthSq) : 0f;
                float distance = (a + (segment * t) - localPosition).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestStation = Mathf.Lerp(_samples[i].Station, _samples[i + 1].Station, t);
                }
            }

            return bestStation;
        }

        // ---------- Build ----------

        public void Rebuild()
        {
            if (!this)
            {
                return;
            }

            EnsureMeshes();

            // Pass 1: alignment only, to know the track length for the zones.
            BuildCenterline(null);
            TrackFeatureResolver.Resolve(_features, TotalStation, _gaps, _wallPlacements);

            // Pass 2: add exact samples at gap edges so the track is cut cleanly.
            if (_gaps.Count > 0)
            {
                _extraStations.Clear();
                foreach (Vector2 gap in _gaps)
                {
                    _extraStations.Add(gap.x);
                    _extraStations.Add(gap.y);
                }

                BuildCenterline(_extraStations);
            }

            TrackMeshBuilder.Build(_samples, _profile, _gaps, _mesh, _generateCollider ? _collisionMesh : null);

            GetComponent<MeshFilter>().sharedMesh = _mesh;
            GetComponent<MeshRenderer>().sharedMaterials = new[] { _floorMaterial, _borderMaterial, _deckMaterial };
            UpdateCollider();

#if UNITY_EDITOR
            if (!Application.isPlaying && gameObject.scene.IsValid())
            {
                SyncGeneratedWalls();
            }
#endif
        }

        private void BuildCenterline(List<float> extraStations)
        {
            TrackCenterline.Build(_points, MinCornerRadius, _arcAngleStep, _maxStraightSegmentLength, _slopeSampleStep,
                _slopeMode == TrackSlopeMode.Smooth, extraStations, _samples, _corners, _slopes);
        }

        private TrackPoint NewPoint(Vector3 localPosition)
        {
            return new TrackPoint(localPosition, _defaultCornerRadius, _defaultSlopeSmoothing);
        }

        private void Reset()
        {
            _points = new List<TrackPoint>
            {
                NewPoint(new Vector3(0f, 0f, 0f)),
                NewPoint(new Vector3(0f, 0f, 20f)),
                NewPoint(new Vector3(15f, 0f, 35f)),
                NewPoint(new Vector3(15f, 0f, 55f)),
            };
            Rebuild();
        }

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnDestroy()
        {
            DestroyMesh(ref _mesh);
            DestroyMesh(ref _collisionMesh);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // Mesh/collider/hierarchy changes are not allowed inside OnValidate, so defer the rebuild.
            UnityEditor.EditorApplication.delayCall += Rebuild;
        }

        /// <summary>
        /// Respawns wall prefabs only when the computed layout changed, so opening the scene or moving unrelated
        /// points far away does not dirty the scene or break manual tweaks on the instances.
        /// </summary>
        private void SyncGeneratedWalls()
        {
            int hash = ComputeLayoutHash();
            Transform container = transform.Find(GeneratedContainerName);
            TrackGeneratedContent marker = container ? container.GetComponent<TrackGeneratedContent>() : null;
            if (marker && marker.LayoutHash == hash)
            {
                return;
            }

            if (!container)
            {
                var containerObject = new GameObject(GeneratedContainerName);
                container = containerObject.transform;
                container.SetParent(transform, false);
            }

            if (!marker)
            {
                marker = container.gameObject.AddComponent<TrackGeneratedContent>();
            }

            for (int i = container.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(container.GetChild(i).gameObject);
            }

            float laneWidth = LaneWidth;
            foreach (TrackWallPlacement placement in _wallPlacements)
            {
                TrackWall prefab = GetWallPrefab(placement.Type);
                if (!prefab)
                {
                    continue;
                }

                Evaluate(placement.Station, out Vector3 position, out Vector3 tangent, out Vector3 up, out Vector3 right);
                float lateral = (placement.Lane - 1) * laneWidth;

                var instance = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab.gameObject, container);
                instance.name = $"{prefab.name}_{placement.Station:0}m_L{placement.Lane}";
                instance.transform.localPosition = position + (right * lateral);
                instance.transform.localRotation = Quaternion.LookRotation(tangent, up);
                instance.transform.localScale = new Vector3(laneWidth / prefab.Width, _wallHeight / prefab.Height, 1f);
            }

            marker.LayoutHash = hash;
        }

        private int ComputeLayoutHash()
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + StablePrefabHash(_metalWallPrefab);
                hash = (hash * 31) + StablePrefabHash(_glassWallPrefab);
                hash = (hash * 31) + StablePrefabHash(_woodWallPrefab);
                hash = (hash * 31) + Mathf.RoundToInt(LaneWidth * 1000f);
                hash = (hash * 31) + Mathf.RoundToInt(_wallHeight * 1000f);
                foreach (TrackWallPlacement placement in _wallPlacements)
                {
                    Evaluate(placement.Station, out Vector3 position, out Vector3 tangent, out _, out _);
                    hash = (hash * 31) + (int)placement.Type;
                    hash = (hash * 31) + placement.Lane;
                    hash = (hash * 31) + Mathf.RoundToInt(position.x * 1000f);
                    hash = (hash * 31) + Mathf.RoundToInt(position.y * 1000f);
                    hash = (hash * 31) + Mathf.RoundToInt(position.z * 1000f);
                    hash = (hash * 31) + Mathf.RoundToInt(tangent.y * 1000f);
                    hash = (hash * 31) + Mathf.RoundToInt(tangent.x * 1000f);
                }

                return hash;
            }
        }

        /// <summary>Hash of the prefab asset GUID: stable across editor sessions (instance IDs are not).</summary>
        private static int StablePrefabHash(TrackWall prefab)
        {
            if (!prefab)
            {
                return 0;
            }

            string guid = UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(prefab));
            unchecked
            {
                int hash = (int)2166136261;
                foreach (char c in guid)
                {
                    hash = (hash ^ c) * 16777619;
                }

                return hash;
            }
        }
#endif

        private TrackWall GetWallPrefab(TrackWallType type)
        {
            switch (type)
            {
                case TrackWallType.Metal: return _metalWallPrefab;
                case TrackWallType.Glass: return _glassWallPrefab;
                case TrackWallType.Wood: return _woodWallPrefab;
                default: return null;
            }
        }

        private int FindSampleAbove(float station)
        {
            int low = 0;
            int high = _samples.Count - 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (_samples[middle].Station < station)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low;
        }

        private void EnsureMeshes()
        {
            if (!_mesh)
            {
                _mesh = new Mesh { name = $"{name}_TrackMesh", hideFlags = HideFlags.DontSave };
                _mesh.MarkDynamic();
            }

            if (!_collisionMesh)
            {
                _collisionMesh = new Mesh { name = $"{name}_TrackCollision", hideFlags = HideFlags.DontSave };
            }
        }

        private void UpdateCollider()
        {
            TryGetComponent(out MeshCollider meshCollider);
            if (!_generateCollider)
            {
                if (meshCollider)
                {
                    meshCollider.sharedMesh = null;
                }

                return;
            }

            if (!meshCollider)
            {
                meshCollider = gameObject.AddComponent<MeshCollider>();
            }

            meshCollider.convex = false;
            meshCollider.sharedMaterial = _colliderMaterial;
            meshCollider.sharedMesh = null;
            meshCollider.sharedMesh = _collisionMesh;
        }

        private static void DestroyMesh(ref Mesh mesh)
        {
            if (!mesh)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(mesh);
            }
            else
            {
                DestroyImmediate(mesh);
            }

            mesh = null;
        }
    }
}
