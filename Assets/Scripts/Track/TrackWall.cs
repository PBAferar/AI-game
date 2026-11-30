using UnityEngine;

namespace ParcelEscape.Track
{
    /// <summary>
    /// Put on the root of a wall prefab. Pivot: bottom center, Z = travel direction.
    /// Width/Height are the real size of the model. The track scales X so three walls exactly fill the floor width,
    /// and Y to the track's Wall Height (independent of the width).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrackWall : MonoBehaviour
    {
        [SerializeField] private TrackWallType _type = TrackWallType.Glass;
        [SerializeField, Min(0.01f)] private float _width = 4f / 3f;
        [SerializeField, Min(0.01f)] private float _height = 2f;

        public TrackWallType Type => _type;
        public float Width => _width;
        public float Height => _height;
        public bool IsBreakable => _type != TrackWallType.Metal && _type != TrackWallType.None;
    }
}
