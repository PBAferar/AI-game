using System.Collections.Generic;
using UnityEngine;

namespace ParcelEscape.Track
{
    /// <summary>One sampled point of the track centerline, in the track's local space.</summary>
    public struct TrackSample
    {
        public Vector3 Position;
        /// <summary>Horizontal direction of travel (Y = 0, normalized).</summary>
        public Vector3 Forward;
        /// <summary>Horizontal right vector (Y = 0, normalized).</summary>
        public Vector3 Right;
        /// <summary>3D direction of travel including slope.</summary>
        public Vector3 Tangent;
        /// <summary>Floor normal: perpendicular to the slope, never banked sideways.</summary>
        public Vector3 Up;
        /// <summary>Distance from the start along the centerline (3D), meters.</summary>
        public float Distance;
        /// <summary>Distance from the start measured in plan view, meters.</summary>
        public float Station;
        /// <summary>Slope dy/dx at this sample (0.1 = 10% grade).</summary>
        public float Grade;
    }

    /// <summary>Plan-view rounding of one corner with a circular arc.</summary>
    public struct TrackCorner
    {
        public bool IsValid;
        public Vector3 Center;
        public Vector3 ArcStart;
        public Vector3 ArcEnd;
        public float Radius;
        public float RequestedRadius;
        public float AngleDegrees;
        public bool TurnsRight;
        public bool IsClamped;
    }

    /// <summary>Vertical curve that softens a change of slope at one control point.</summary>
    public struct TrackSlopeCurve
    {
        public bool IsValid;
        public float StartStation;
        public float EndStation;
        public float StartHeight;
        public float GradeIn;
        public float GradeOut;
        public float Length;
        public float RequestedLength;
        public bool IsClamped;
    }

    /// <summary>
    /// Builds the track centerline like a road alignment:
    /// plan view = straight lines joined by true circular arcs (per-point radius);
    /// profile view = straight grades between control heights joined by parabolic vertical curves
    /// (per-point smoothing length). The two are independent, so turns and hills can overlap freely.
    /// The track never banks sideways.
    /// </summary>
    public static class TrackCenterline
    {
        private const float Epsilon = 0.0001f;
        private const float StationMergeDistance = 0.001f;
        private const float MinCornerAngle = 0.5f;
        private const float MaxCornerAngle = 175f;

        private struct Element
        {
            public bool IsArc;
            public Vector3 Start;
            public Vector3 Direction;
            public Vector3 Center;
            public Vector3 StartOffset;
            public float SignedAngle;
            public float StartStation;
            public float Length;
        }

        private static readonly List<Element> s_elements = new List<Element>();
        private static readonly List<float> s_pointStations = new List<float>();
        private static readonly List<float> s_stations = new List<float>();
        private static readonly List<float> s_tangents = new List<float>();
        private static bool s_smoothProfile;

        public static void Build(
            IReadOnlyList<TrackPoint> points,
            float minRadius,
            float arcAngleStep,
            float maxStraightLength,
            float slopeSampleStep,
            bool smoothProfile,
            IReadOnlyList<float> extraStations,
            List<TrackSample> samples,
            List<TrackCorner> corners,
            List<TrackSlopeCurve> slopes)
        {
            samples.Clear();
            corners.Clear();
            slopes.Clear();
            s_elements.Clear();
            s_pointStations.Clear();
            s_tangents.Clear();
            s_smoothProfile = smoothProfile;

            int count = points.Count;
            for (int i = 0; i < count; i++)
            {
                corners.Add(default);
                slopes.Add(default);
            }

            if (count < 2)
            {
                return;
            }

            for (int i = 1; i < count - 1; i++)
            {
                corners[i] = ComputeCorner(points, i, minRadius);
            }

            BuildPlan(points, corners);
            float totalStation = TotalStation();
            if (totalStation < Epsilon)
            {
                return;
            }

            if (smoothProfile)
            {
                BuildSmoothTangents(points);
            }
            else
            {
                BuildProfile(points, slopes);
            }

            CollectStations(points, arcAngleStep, maxStraightLength, slopeSampleStep, slopes, extraStations, totalStation);

            float distance = 0f;
            Vector3 previous = Vector3.zero;
            for (int i = 0; i < s_stations.Count; i++)
            {
                float station = s_stations[i];
                EvaluatePlan(station, out Vector3 position, out Vector3 forward);
                position.y = EvaluateHeight(station, points, slopes, out float grade);

                if (i > 0)
                {
                    distance += Vector3.Distance(previous, position);
                }

                previous = position;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                Vector3 tangent = (forward + (Vector3.up * grade)).normalized;
                samples.Add(new TrackSample
                {
                    Position = position,
                    Forward = forward,
                    Right = right,
                    Tangent = tangent,
                    Up = Vector3.Cross(tangent, right).normalized,
                    Distance = distance,
                    Station = station,
                    Grade = grade,
                });
            }

            LiftCornersToProfile(points, corners, slopes);
        }

        // ---------- Plan view ----------

        private static TrackCorner ComputeCorner(IReadOnlyList<TrackPoint> points, int index, float minRadius)
        {
            Vector3 p0 = Flat(points[index - 1].Position);
            Vector3 p1 = Flat(points[index].Position);
            Vector3 p2 = Flat(points[index + 1].Position);

            Vector3 flatIn = p1 - p0;
            Vector3 flatOut = p2 - p1;
            float lengthIn = flatIn.magnitude;
            float lengthOut = flatOut.magnitude;
            if (lengthIn < Epsilon || lengthOut < Epsilon)
            {
                return default;
            }

            Vector3 dirIn = flatIn / lengthIn;
            Vector3 dirOut = flatOut / lengthOut;
            float angle = Vector3.Angle(dirIn, dirOut);
            if (angle < MinCornerAngle)
            {
                return default;
            }

            angle = Mathf.Min(angle, MaxCornerAngle);
            float halfTan = Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad);
            float requestedRadius = Mathf.Max(points[index].CornerRadius, minRadius);
            float tangentLength = requestedRadius * halfTan;

            // A segment shared by two corners gives each half; a segment touching an end point belongs to this corner.
            float allowedIn = index - 1 == 0 ? lengthIn : lengthIn * 0.5f;
            float allowedOut = index + 1 == points.Count - 1 ? lengthOut : lengthOut * 0.5f;
            float maxTangentLength = Mathf.Min(allowedIn, allowedOut);
            bool isClamped = tangentLength > maxTangentLength;
            if (isClamped)
            {
                tangentLength = maxTangentLength;
            }

            float radius = tangentLength / halfTan;
            bool turnsRight = Vector3.Cross(dirIn, dirOut).y > 0f;
            Vector3 arcStart = p1 - (dirIn * tangentLength);
            Vector3 rightOfIn = Vector3.Cross(Vector3.up, dirIn);

            return new TrackCorner
            {
                IsValid = true,
                Center = arcStart + (rightOfIn * (turnsRight ? radius : -radius)),
                ArcStart = arcStart,
                ArcEnd = p1 + (dirOut * tangentLength),
                Radius = radius,
                RequestedRadius = requestedRadius,
                AngleDegrees = angle,
                TurnsRight = turnsRight,
                IsClamped = isClamped || radius < minRadius - Epsilon,
            };
        }

        private static void BuildPlan(IReadOnlyList<TrackPoint> points, List<TrackCorner> corners)
        {
            int count = points.Count;
            Vector3 cursor = Flat(points[0].Position);
            s_pointStations.Add(0f);

            for (int i = 1; i < count; i++)
            {
                TrackCorner corner = i < count - 1 ? corners[i] : default;
                if (corner.IsValid)
                {
                    AddLine(cursor, corner.ArcStart);
                    s_pointStations.Add(AddArc(corner));
                    cursor = corner.ArcEnd;
                }
                else
                {
                    Vector3 target = Flat(points[i].Position);
                    AddLine(cursor, target);
                    s_pointStations.Add(TotalStation());
                    cursor = target;
                }
            }
        }

        private static void AddLine(Vector3 from, Vector3 to)
        {
            Vector3 delta = to - from;
            float length = delta.magnitude;
            if (length < Epsilon)
            {
                return;
            }

            s_elements.Add(new Element
            {
                IsArc = false,
                Start = from,
                Direction = delta / length,
                StartStation = TotalStation(),
                Length = length,
            });
        }

        /// <summary>Adds the arc and returns the station of its midpoint (where the control point "sits").</summary>
        private static float AddArc(TrackCorner corner)
        {
            float signedAngle = corner.TurnsRight ? corner.AngleDegrees : -corner.AngleDegrees;
            Vector3 startOffset = corner.ArcStart - corner.Center;
            Vector3 startForward = Vector3.Cross(startOffset, Vector3.up).normalized * (corner.TurnsRight ? -1f : 1f);
            float length = corner.Radius * corner.AngleDegrees * Mathf.Deg2Rad;
            float start = TotalStation();

            s_elements.Add(new Element
            {
                IsArc = true,
                Center = corner.Center,
                StartOffset = startOffset,
                Direction = startForward,
                SignedAngle = signedAngle,
                StartStation = start,
                Length = length,
            });

            return start + (length * 0.5f);
        }

        private static void EvaluatePlan(float station, out Vector3 position, out Vector3 forward)
        {
            int index = s_elements.Count - 1;
            for (int i = 0; i < s_elements.Count; i++)
            {
                if (station <= s_elements[i].StartStation + s_elements[i].Length)
                {
                    index = i;
                    break;
                }
            }

            Element element = s_elements[index];
            float local = Mathf.Clamp(station - element.StartStation, 0f, element.Length);
            if (!element.IsArc)
            {
                position = element.Start + (element.Direction * local);
                forward = element.Direction;
                return;
            }

            Quaternion rotation = Quaternion.AngleAxis(element.SignedAngle * (local / element.Length), Vector3.up);
            position = element.Center + (rotation * element.StartOffset);
            forward = rotation * element.Direction;
        }

        private static float TotalStation()
        {
            if (s_elements.Count == 0)
            {
                return 0f;
            }

            Element last = s_elements[s_elements.Count - 1];
            return last.StartStation + last.Length;
        }

        // ---------- Profile view ----------

        private static void BuildProfile(IReadOnlyList<TrackPoint> points, List<TrackSlopeCurve> slopes)
        {
            int count = points.Count;
            for (int i = 1; i < count - 1; i++)
            {
                float spanIn = s_pointStations[i] - s_pointStations[i - 1];
                float spanOut = s_pointStations[i + 1] - s_pointStations[i];
                float requested = points[i].SlopeSmoothing;
                if (spanIn < Epsilon || spanOut < Epsilon || requested < Epsilon)
                {
                    continue;
                }

                float gradeIn = (points[i].Position.y - points[i - 1].Position.y) / spanIn;
                float gradeOut = (points[i + 1].Position.y - points[i].Position.y) / spanOut;
                if (Mathf.Abs(gradeOut - gradeIn) < Epsilon)
                {
                    continue;
                }

                // Same sharing rule as corners: half of a span shared with another curve, all of a span touching an end.
                float allowedIn = i - 1 == 0 ? spanIn : spanIn * 0.5f;
                float allowedOut = i + 1 == count - 1 ? spanOut : spanOut * 0.5f;
                float halfLength = Mathf.Min(requested * 0.5f, allowedIn, allowedOut);
                float station = s_pointStations[i];

                slopes[i] = new TrackSlopeCurve
                {
                    IsValid = true,
                    StartStation = station - halfLength,
                    EndStation = station + halfLength,
                    StartHeight = points[i].Position.y - (gradeIn * halfLength),
                    GradeIn = gradeIn,
                    GradeOut = gradeOut,
                    Length = halfLength * 2f,
                    RequestedLength = requested,
                    IsClamped = halfLength * 2f < requested - Epsilon,
                };
            }
        }

        /// <summary>
        /// Monotone cubic (Fritsch-Carlson / PCHIP) tangents: the curve passes exactly through every point height,
        /// never overshoots above a hilltop or below a dip, and hilltops/dips come out flat and rounded.
        /// </summary>
        private static void BuildSmoothTangents(IReadOnlyList<TrackPoint> points)
        {
            int count = points.Count;
            var spans = new float[count - 1];
            var grades = new float[count - 1];
            for (int k = 0; k < count - 1; k++)
            {
                spans[k] = Mathf.Max(Epsilon, s_pointStations[k + 1] - s_pointStations[k]);
                grades[k] = (points[k + 1].Position.y - points[k].Position.y) / spans[k];
            }

            for (int k = 0; k < count; k++)
            {
                s_tangents.Add(0f);
            }

            if (count == 2)
            {
                s_tangents[0] = grades[0];
                s_tangents[1] = grades[0];
                return;
            }

            for (int k = 1; k < count - 1; k++)
            {
                float d0 = grades[k - 1];
                float d1 = grades[k];
                if (d0 * d1 <= 0f)
                {
                    continue;
                }

                float w0 = (2f * spans[k]) + spans[k - 1];
                float w1 = spans[k] + (2f * spans[k - 1]);
                s_tangents[k] = (w0 + w1) / ((w0 / d0) + (w1 / d1));
            }

            s_tangents[0] = EndTangent(spans[0], spans[1], grades[0], grades[1]);
            s_tangents[count - 1] = EndTangent(spans[count - 2], spans[count - 3], grades[count - 2], grades[count - 3]);
        }

        private static float EndTangent(float h0, float h1, float d0, float d1)
        {
            float m = (((2f * h0) + h1) * d0 - (h0 * d1)) / (h0 + h1);
            if (Mathf.Sign(m) != Mathf.Sign(d0))
            {
                return 0f;
            }

            if (Mathf.Sign(d0) != Mathf.Sign(d1) && Mathf.Abs(m) > Mathf.Abs(3f * d0))
            {
                return 3f * d0;
            }

            return m;
        }

        private static float EvaluateHeight(float station, IReadOnlyList<TrackPoint> points, List<TrackSlopeCurve> slopes, out float grade)
        {
            if (s_smoothProfile)
            {
                return EvaluateSmoothHeight(station, points, out grade);
            }

            for (int i = 0; i < slopes.Count; i++)
            {
                TrackSlopeCurve curve = slopes[i];
                if (curve.IsValid && station >= curve.StartStation && station <= curve.EndStation)
                {
                    float x = station - curve.StartStation;
                    float change = (curve.GradeOut - curve.GradeIn) / curve.Length;
                    grade = curve.GradeIn + (change * x);
                    return curve.StartHeight + (curve.GradeIn * x) + (0.5f * change * x * x);
                }
            }

            int last = s_pointStations.Count - 1;
            int segment = last - 1;
            for (int i = 0; i < last; i++)
            {
                if (station <= s_pointStations[i + 1])
                {
                    segment = i;
                    break;
                }
            }

            float span = s_pointStations[segment + 1] - s_pointStations[segment];
            float y0 = points[segment].Position.y;
            float y1 = points[segment + 1].Position.y;
            if (span < Epsilon)
            {
                grade = 0f;
                return y1;
            }

            grade = (y1 - y0) / span;
            return y0 + (grade * (station - s_pointStations[segment]));
        }

        private static float EvaluateSmoothHeight(float station, IReadOnlyList<TrackPoint> points, out float grade)
        {
            int segment = FindSegment(station);
            float s0 = s_pointStations[segment];
            float h = s_pointStations[segment + 1] - s0;
            float y0 = points[segment].Position.y;
            float y1 = points[segment + 1].Position.y;
            if (h < Epsilon)
            {
                grade = 0f;
                return y1;
            }

            float m0 = s_tangents[segment] * h;
            float m1 = s_tangents[segment + 1] * h;
            float t = Mathf.Clamp01((station - s0) / h);
            float t2 = t * t;
            float t3 = t2 * t;

            float value = ((2f * t3) - (3f * t2) + 1f) * y0
                + (t3 - (2f * t2) + t) * m0
                + ((-2f * t3) + (3f * t2)) * y1
                + (t3 - t2) * m1;
            float derivative = ((6f * t2) - (6f * t)) * y0
                + ((3f * t2) - (4f * t) + 1f) * m0
                + ((-6f * t2) + (6f * t)) * y1
                + ((3f * t2) - (2f * t)) * m1;
            grade = derivative / h;
            return value;
        }

        private static int FindSegment(float station)
        {
            int last = s_pointStations.Count - 1;
            for (int i = 0; i < last; i++)
            {
                if (station <= s_pointStations[i + 1])
                {
                    return i;
                }
            }

            return last - 1;
        }

        // ---------- Sampling ----------

        private static void CollectStations(IReadOnlyList<TrackPoint> points, float arcAngleStep, float maxStraightLength, float slopeStep, List<TrackSlopeCurve> slopes,
            IReadOnlyList<float> extraStations, float total)
        {
            s_stations.Clear();
            foreach (Element element in s_elements)
            {
                int steps = element.IsArc
                    ? Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(element.SignedAngle) / Mathf.Max(0.5f, arcAngleStep)))
                    : Mathf.Max(1, Mathf.CeilToInt(element.Length / Mathf.Max(0.1f, maxStraightLength)));
                for (int k = 0; k <= steps; k++)
                {
                    s_stations.Add(element.StartStation + (element.Length * k / steps));
                }
            }

            foreach (TrackSlopeCurve curve in slopes)
            {
                if (!curve.IsValid)
                {
                    continue;
                }

                int steps = Mathf.Max(2, Mathf.CeilToInt(curve.Length / Mathf.Max(0.1f, slopeStep)));
                for (int k = 0; k <= steps; k++)
                {
                    s_stations.Add(curve.StartStation + (curve.Length * k / steps));
                }
            }

            if (s_smoothProfile)
            {
                for (int k = 0; k < s_pointStations.Count - 1; k++)
                {
                    bool isFlat = Mathf.Abs(points[k + 1].Position.y - points[k].Position.y) < Epsilon
                        && Mathf.Abs(s_tangents[k]) < Epsilon && Mathf.Abs(s_tangents[k + 1]) < Epsilon;
                    if (isFlat)
                    {
                        continue;
                    }

                    float span = s_pointStations[k + 1] - s_pointStations[k];
                    int steps = Mathf.Max(2, Mathf.CeilToInt(span / Mathf.Max(0.1f, slopeStep)));
                    for (int j = 0; j <= steps; j++)
                    {
                        s_stations.Add(s_pointStations[k] + (span * j / steps));
                    }
                }
            }

            s_stations.AddRange(s_pointStations);
            if (extraStations != null)
            {
                foreach (float station in extraStations)
                {
                    s_stations.Add(station);
                }
            }

            s_stations.Sort();

            int write = 0;
            for (int read = 0; read < s_stations.Count; read++)
            {
                float value = Mathf.Clamp(s_stations[read], 0f, total);
                if (write == 0 || value - s_stations[write - 1] > StationMergeDistance)
                {
                    s_stations[write++] = value;
                }
            }

            s_stations.RemoveRange(write, s_stations.Count - write);
        }

        private static void LiftCornersToProfile(IReadOnlyList<TrackPoint> points, List<TrackCorner> corners, List<TrackSlopeCurve> slopes)
        {
            for (int i = 1; i < corners.Count - 1; i++)
            {
                TrackCorner corner = corners[i];
                if (!corner.IsValid)
                {
                    continue;
                }

                float halfArc = corner.Radius * corner.AngleDegrees * Mathf.Deg2Rad * 0.5f;
                float middle = s_pointStations[i];
                corner.ArcStart.y = EvaluateHeight(middle - halfArc, points, slopes, out _);
                corner.ArcEnd.y = EvaluateHeight(middle + halfArc, points, slopes, out _);
                corner.Center.y = EvaluateHeight(middle, points, slopes, out _);
                corners[i] = corner;
            }
        }

        private static Vector3 Flat(Vector3 v)
        {
            return new Vector3(v.x, 0f, v.z);
        }
    }
}
