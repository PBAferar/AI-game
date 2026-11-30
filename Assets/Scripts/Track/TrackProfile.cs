using System;
using UnityEngine;

namespace ParcelEscape.Track
{
    /// <summary>
    /// Cross-section and UV settings of the track. All sizes are in meters.
    /// </summary>
    [Serializable]
    public sealed class TrackProfile
    {
        [Header("Shape")]
        [SerializeField, Min(0.5f)] private float _floorWidth = 4f;
        [SerializeField, Min(0.01f)] private float _floorThickness = 0.3f;
        [SerializeField, Min(0f)] private float _borderWidth = 0.2f;
        [SerializeField, Min(0f)] private float _borderHeight = 0.6f;
        [SerializeField, Min(0f)] private float _borderChamfer = 0.03f;

        [Header("UV (meters per one texture repeat along the track)")]
        [SerializeField, Min(0.01f)] private float _floorTileLength = 4f;
        [Tooltip("Off (default): world-scale, U tiles by meters like V, centered on the track axis. On: U covers exactly the floor width.")]
        [SerializeField] private bool _fitFloorUVToWidth;
        [SerializeField, Min(0.01f)] private float _borderTileLength = 1f;
        [Tooltip("Off (default): world-scale, U tiles by meters around the border. On: one texture covers the whole border profile.")]
        [SerializeField] private bool _fitBorderUVToProfile;
        [SerializeField, Min(0.01f)] private float _deckTileLength = 2f;

        public float FloorWidth => _floorWidth;
        public float FloorThickness => _floorThickness;
        public float BorderWidth => _borderWidth;
        public float BorderHeight => _borderHeight;
        public float FloorTileLength => _floorTileLength;
        public bool FitFloorUVToWidth => _fitFloorUVToWidth;
        public float BorderTileLength => _borderTileLength;
        public bool FitBorderUVToProfile => _fitBorderUVToProfile;
        public float DeckTileLength => _deckTileLength;
        public float HalfFloorWidth => _floorWidth * 0.5f;
        public float HalfOuterWidth => HalfFloorWidth + _borderWidth;
        public bool HasBorders => _borderWidth > 0.001f && _borderHeight > 0.001f;

        /// <summary>Chamfer clamped so it never exceeds half the border width or its height.</summary>
        public float BorderChamfer => Mathf.Min(_borderChamfer, _borderWidth * 0.5f, _borderHeight);
    }
}
