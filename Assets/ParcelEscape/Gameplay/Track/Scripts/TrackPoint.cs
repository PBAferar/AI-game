using System;
using UnityEngine;

namespace ParcelEscape.Track
{
    /// <summary>
    /// Control point of a track. Position is in the track's local space; Y is the floor surface height.
    /// CornerRadius rounds the turn at this point with a circular arc (plan view).
    /// SlopeSmoothing is the length in meters of the vertical curve that softens the change of slope here.
    /// </summary>
    [Serializable]
    public struct TrackPoint
    {
        public Vector3 Position;
        [Min(0f)] public float CornerRadius;
        [Min(0f)] public float SlopeSmoothing;

        public TrackPoint(Vector3 position, float cornerRadius, float slopeSmoothing)
        {
            Position = position;
            CornerRadius = cornerRadius;
            SlopeSmoothing = slopeSmoothing;
        }
    }
}
