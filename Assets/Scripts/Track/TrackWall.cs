using UnityEngine;

namespace ParcelEscape.Track
{
    /// <summary>
    /// Put on the root of a wall prefab. Pivot: bottom center, Z = travel direction.
    /// Width is the real width of the model; the track scales X so three walls exactly fill the floor width.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrackWall : MonoBehaviour
    {
        [SerializeField] private TrackWallType _type = TrackWallType.Glass;
        [SerializeField, Min(0.01f)] private float _width = 4f / 3f;

        public TrackWallType Type => _type;
        public float Width => _width;
        public bool IsBreakable => _type != TrackWallType.Metal && _type != TrackWallType.None;
    }
}
