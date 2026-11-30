using System.Collections.Generic;
using UnityEngine;

namespace ParcelEscape.Track
{
    public struct TrackWallPlacement
    {
        public float Station;
        /// <summary>0 = left, 1 = center, 2 = right.</summary>
        public int Lane;
        public TrackWallType Type;
    }

    /// <summary>
    /// Turns zones into concrete gap ranges and wall placements. Deterministic: the same zones and seed
    /// always give the same result, so the level does not change unless you ask for a new seed.
    /// </summary>
    public static class TrackFeatureResolver
    {
        public const int LaneCount = 3;
        private const float TrackEndMargin = 1f;
        private const float WallGapClearance = 1.5f;

        public static void Resolve(IReadOnlyList<TrackFeature> features, float totalStation,
            List<Vector2> gaps, List<TrackWallPlacement> walls)
        {
            gaps.Clear();
            walls.Clear();
            if (features == null || totalStation <= TrackEndMargin * 2f)
            {
                return;
            }

            foreach (TrackFeature feature in features)
            {
                if (feature.Type == TrackFeatureType.Gap)
                {
                    ResolveGaps(feature, totalStation, gaps);
                }
            }

            MergeGaps(gaps);

            foreach (TrackFeature feature in features)
            {
                if (feature.Type == TrackFeatureType.Walls)
                {
                    ResolveWalls(feature, totalStation, gaps, walls);
                }
            }
        }

        private static void ResolveGaps(TrackFeature feature, float total, List<Vector2> gaps)
        {
            float start = Mathf.Clamp(feature.StartStation, TrackEndMargin, total - TrackEndMargin);
            float end = Mathf.Clamp(feature.EndStation, TrackEndMargin, total - TrackEndMargin);
            if (end - start < 0.1f)
            {
                return;
            }

            if (feature.Mode == TrackFeatureMode.Manual)
            {
                gaps.Add(new Vector2(start, end));
                return;
            }

            // Auto: split the zone into equal slots, one candidate gap per slot, random length and position.
            var random = new System.Random(feature.Seed);
            int count = random.Next(1, Mathf.Max(1, feature.GapMaxCount) + 1);
            float slot = (end - start) / count;
            float minLength = Mathf.Min(feature.GapMinLength, feature.GapMaxLength);
            float maxLength = Mathf.Max(feature.GapMinLength, feature.GapMaxLength);

            for (int i = 0; i < count; i++)
            {
                float room = slot - feature.GapMinSpacing;
                float length = Mathf.Min(Lerp(random, minLength, maxLength), room);
                if (length < minLength * 0.999f)
                {
                    continue;
                }

                float slotStart = start + (slot * i) + (feature.GapMinSpacing * 0.5f);
                float position = slotStart + Lerp(random, 0f, room - length);
                gaps.Add(new Vector2(position, position + length));
            }
        }

        private static void ResolveWalls(TrackFeature feature, float total, List<Vector2> gaps, List<TrackWallPlacement> walls)
        {
            float start = Mathf.Clamp(feature.StartStation, 0f, total);
            float end = Mathf.Clamp(feature.EndStation, 0f, total);

            if (feature.Mode == TrackFeatureMode.Manual)
            {
                foreach (TrackWallRow row in feature.Rows)
                {
                    float station = start + row.Offset;
                    if (station > end || IsNearGap(station, gaps))
                    {
                        continue;
                    }

                    for (int lane = 0; lane < LaneCount; lane++)
                    {
                        AddWall(walls, station, lane, row.GetLane(lane));
                    }
                }

                return;
            }

            var random = new System.Random(feature.Seed);
            float minSpacing = Mathf.Min(feature.RowSpacingMin, feature.RowSpacingMax);
            float maxSpacing = Mathf.Max(feature.RowSpacingMin, feature.RowSpacingMax);
            float rowStation = start + Lerp(random, 0f, minSpacing * 0.5f);
            var row3 = new TrackWallType[LaneCount];

            while (rowStation <= end)
            {
                if (!IsNearGap(rowStation, gaps))
                {
                    BuildAutoRow(feature, random, row3);
                    for (int lane = 0; lane < LaneCount; lane++)
                    {
                        AddWall(walls, rowStation, lane, row3[lane]);
                    }
                }

                rowStation += Lerp(random, minSpacing, maxSpacing);
            }
        }

        private static void BuildAutoRow(TrackFeature feature, System.Random random, TrackWallType[] row)
        {
            for (int lane = 0; lane < LaneCount; lane++)
            {
                row[lane] = TrackWallType.None;
            }

            bool isFull = random.NextDouble() < feature.FullRowChance;
            int wallCount = isFull ? LaneCount : random.Next(1, LaneCount);
            int placed = 0;
            while (placed < wallCount)
            {
                int lane = random.Next(0, LaneCount);
                if (row[lane] != TrackWallType.None)
                {
                    continue;
                }

                row[lane] = PickType(feature, random);
                placed++;
            }

            // A fully closed row must stay passable: at least one wall in it has to be breakable.
            if (isFull && row[0] == TrackWallType.Metal && row[1] == TrackWallType.Metal && row[2] == TrackWallType.Metal)
            {
                bool hasGlass = feature.GlassWeight > 0f;
                bool hasWood = feature.WoodWeight > 0f;
                TrackWallType breakable = hasGlass && (!hasWood || random.NextDouble() < 0.5) ? TrackWallType.Glass : TrackWallType.Wood;
                row[random.Next(0, LaneCount)] = breakable;
            }
        }

        private static TrackWallType PickType(TrackFeature feature, System.Random random)
        {
            float total = feature.MetalWeight + feature.GlassWeight + feature.WoodWeight;
            if (total <= 0f)
            {
                return TrackWallType.Glass;
            }

            float roll = (float)random.NextDouble() * total;
            if (roll < feature.MetalWeight)
            {
                return TrackWallType.Metal;
            }

            return roll < feature.MetalWeight + feature.GlassWeight ? TrackWallType.Glass : TrackWallType.Wood;
        }

        private static void AddWall(List<TrackWallPlacement> walls, float station, int lane, TrackWallType type)
        {
            if (type != TrackWallType.None)
            {
                walls.Add(new TrackWallPlacement { Station = station, Lane = lane, Type = type });
            }
        }

        private static bool IsNearGap(float station, List<Vector2> gaps)
        {
            foreach (Vector2 gap in gaps)
            {
                if (station > gap.x - WallGapClearance && station < gap.y + WallGapClearance)
                {
                    return true;
                }
            }

            return false;
        }

        private static void MergeGaps(List<Vector2> gaps)
        {
            gaps.Sort((a, b) => a.x.CompareTo(b.x));
            for (int i = gaps.Count - 2; i >= 0; i--)
            {
                if (gaps[i + 1].x <= gaps[i].y)
                {
                    gaps[i] = new Vector2(gaps[i].x, Mathf.Max(gaps[i].y, gaps[i + 1].y));
                    gaps.RemoveAt(i + 1);
                }
            }
        }

        private static float Lerp(System.Random random, float a, float b)
        {
            return a + ((b - a) * (float)random.NextDouble());
        }
    }
}
