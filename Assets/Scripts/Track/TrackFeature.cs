using System;
using System.Collections.Generic;
using UnityEngine;

namespace ParcelEscape.Track
{
    public enum TrackFeatureType
    {
        /// <summary>Removes the track (a drop the parcel has to jump over).</summary>
        Gap,
        /// <summary>Rows of walls across the three lanes.</summary>
        Walls,
    }

    public enum TrackFeatureMode
    {
        /// <summary>The generator fills the zone using the rules and the seed.</summary>
        Auto,
        /// <summary>Gap: the whole zone is the gap. Walls: rows are placed by hand.</summary>
        Manual,
    }

    public enum TrackWallType
    {
        None,
        /// <summary>Indestructible.</summary>
        Metal,
        Glass,
        Wood,
    }

    /// <summary>One row of walls across the track. Offset is meters from the zone start.</summary>
    [Serializable]
    public sealed class TrackWallRow
    {
        [Min(0f)] public float Offset;
        public TrackWallType Left = TrackWallType.None;
        public TrackWallType Center = TrackWallType.Glass;
        public TrackWallType Right = TrackWallType.None;

        public TrackWallType GetLane(int lane)
        {
            return lane == 0 ? Left : lane == 1 ? Center : Right;
        }
    }

    /// <summary>
    /// A zone along the track, measured in plan-view meters from the track start (station).
    /// Zones are dragged along the track in the Scene view; Auto zones regenerate their content from the seed.
    /// </summary>
    [Serializable]
    public sealed class TrackFeature
    {
        public string Name = "Zone";
        public TrackFeatureType Type = TrackFeatureType.Gap;
        public TrackFeatureMode Mode = TrackFeatureMode.Auto;
        [Min(0f)] public float StartStation;
        [Min(0f)] public float EndStation = 20f;
        public int Seed = 1;

        [Header("Auto gaps")]
        [Min(0.5f)] public float GapMinLength = 2f;
        [Min(0.5f)] public float GapMaxLength = 4f;
        [Min(1)] public int GapMaxCount = 2;
        [Tooltip("Solid track kept between two gaps, meters.")]
        [Min(0f)] public float GapMinSpacing = 8f;

        [Header("Auto walls")]
        [Min(1f)] public float RowSpacingMin = 6f;
        [Min(1f)] public float RowSpacingMax = 10f;
        [Tooltip("Chance that a row is three walls closing the whole track (always with at least one breakable).")]
        [Range(0f, 1f)] public float FullRowChance = 0.3f;
        [Min(0f)] public float MetalWeight = 1f;
        [Min(0f)] public float GlassWeight = 1f;
        [Min(0f)] public float WoodWeight = 1f;

        [Header("Manual walls")]
        public List<TrackWallRow> Rows = new List<TrackWallRow>();

        public float Length => Mathf.Max(0f, EndStation - StartStation);
    }
}
