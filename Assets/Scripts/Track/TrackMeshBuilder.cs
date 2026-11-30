using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ParcelEscape.Track
{
    /// <summary>
    /// Sweeps the track cross-section along the centerline samples. The cross-section is kept perpendicular to the
    /// slope (sample.Up), so border stripes and floor normals follow hills. Every profile face is its own strip with
    /// flat normals (hard edges). Gaps split the track into separate solid runs, each closed with end caps.
    /// Submeshes: 0 = floor, 1 = borders, 2 = deck (sides below floor level, bottom, deck end caps).
    /// </summary>
    public static class TrackMeshBuilder
    {
        public const int FloorSubmesh = 0;
        public const int BorderSubmesh = 1;
        public const int DeckSubmesh = 2;
        private const int SubmeshCount = 3;
        private const float GapEpsilon = 0.0005f;

        private struct Strip
        {
            public Vector2 A;
            public Vector2 B;
            public Vector2 Normal;
            public int Submesh;
            public float UStart;
            public float UEnd;
            public float VScale;
            /// <summary>Lateral offset of the line whose length drives V. Shared by all faces of one border.</summary>
            public float VLateral;
            public bool IsCollision;
        }

        private sealed class Buffers
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> UVs = new List<Vector2>();
            public readonly List<int>[] Triangles = { new List<int>(), new List<int>(), new List<int>() };
            public readonly List<Vector3> CollisionVertices = new List<Vector3>();
            public readonly List<int> CollisionTriangles = new List<int>();

            public void Clear()
            {
                Vertices.Clear();
                Normals.Clear();
                UVs.Clear();
                CollisionVertices.Clear();
                CollisionTriangles.Clear();
                foreach (List<int> list in Triangles)
                {
                    list.Clear();
                }
            }
        }

        private static readonly List<Strip> s_strips = new List<Strip>();
        private static readonly List<float> s_distances = new List<float>();
        private static readonly List<Vector2Int> s_runs = new List<Vector2Int>();
        private static readonly Buffers s_buffers = new Buffers();

        /// <param name="gaps">Station ranges (x = start, y = end) where the track is removed.</param>
        public static void Build(IReadOnlyList<TrackSample> samples, TrackProfile profile, IReadOnlyList<Vector2> gaps,
            Mesh renderMesh, Mesh collisionMesh)
        {
            Buffers buffers = s_buffers;
            buffers.Clear();

            if (samples.Count >= 2)
            {
                BuildStrips(profile, s_strips);
                FindSolidRuns(samples, gaps, s_runs);
                foreach (Strip strip in s_strips)
                {
                    ComputeStripDistances(samples, strip);
                    foreach (Vector2Int run in s_runs)
                    {
                        AddStrip(samples, strip, run.x, run.y, buffers);
                    }
                }

                foreach (Vector2Int run in s_runs)
                {
                    AddCaps(samples[run.x], -1f, profile, buffers);
                    AddCaps(samples[run.y], 1f, profile, buffers);
                }
            }

            renderMesh.Clear();
            renderMesh.indexFormat = buffers.Vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            renderMesh.SetVertices(buffers.Vertices);
            renderMesh.SetNormals(buffers.Normals);
            renderMesh.SetUVs(0, buffers.UVs);
            renderMesh.subMeshCount = SubmeshCount;
            for (int i = 0; i < SubmeshCount; i++)
            {
                renderMesh.SetTriangles(buffers.Triangles[i], i, false);
            }

            renderMesh.RecalculateBounds();
            renderMesh.RecalculateTangents();

            if (collisionMesh)
            {
                collisionMesh.Clear();
                collisionMesh.indexFormat = buffers.CollisionVertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                collisionMesh.SetVertices(buffers.CollisionVertices);
                collisionMesh.SetTriangles(buffers.CollisionTriangles, 0, true);
            }
        }

        /// <summary>Splits samples into runs of consecutive solid segments (segment midpoint outside every gap).</summary>
        private static void FindSolidRuns(IReadOnlyList<TrackSample> samples, IReadOnlyList<Vector2> gaps, List<Vector2Int> runs)
        {
            runs.Clear();
            int runStart = -1;
            for (int i = 0; i < samples.Count - 1; i++)
            {
                float middle = (samples[i].Station + samples[i + 1].Station) * 0.5f;
                bool isSolid = !IsInGap(middle, gaps);
                if (isSolid && runStart < 0)
                {
                    runStart = i;
                }
                else if (!isSolid && runStart >= 0)
                {
                    runs.Add(new Vector2Int(runStart, i));
                    runStart = -1;
                }
            }

            if (runStart >= 0)
            {
                runs.Add(new Vector2Int(runStart, samples.Count - 1));
            }
        }

        private static bool IsInGap(float station, IReadOnlyList<Vector2> gaps)
        {
            if (gaps == null)
            {
                return false;
            }

            foreach (Vector2 gap in gaps)
            {
                if (station > gap.x + GapEpsilon && station < gap.y - GapEpsilon)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Cross-section in (lateral X, height Y) relative to the floor surface centerline.
        /// Border U runs 0..1 from the inner bottom edge, over the top, down the outer side to the deck bottom.
        /// </summary>
        private static void BuildStrips(TrackProfile profile, List<Strip> strips)
        {
            strips.Clear();

            float halfFloor = profile.HalfFloorWidth;
            float halfOuter = profile.HalfOuterWidth;
            float thickness = profile.FloorThickness;
            float floorV = 1f / profile.FloorTileLength;
            float deckV = 1f / profile.DeckTileLength;
            // World-scale by default: the texture center sits on the track axis, size in meters stays constant.
            float floorUStart = profile.FitFloorUVToWidth ? 0f : 0.5f - (halfFloor / profile.FloorTileLength);
            float floorUEnd = profile.FitFloorUVToWidth ? 1f : 0.5f + (halfFloor / profile.FloorTileLength);

            strips.Add(new Strip
            {
                A = new Vector2(-halfFloor, 0f),
                B = new Vector2(halfFloor, 0f),
                Normal = Vector2.up,
                Submesh = FloorSubmesh,
                UStart = floorUStart,
                UEnd = floorUEnd,
                VScale = floorV,
                IsCollision = true,
            });

            if (profile.HasBorders)
            {
                AddBorderStrips(profile, 1f, strips);
                AddBorderStrips(profile, -1f, strips);
            }

            // Without borders the deck sides need their own faces; with borders the border wraps over them.
            for (int side = -1; side <= 1 && !profile.HasBorders; side += 2)
            {
                float x = halfOuter * side;
                strips.Add(new Strip
                {
                    A = new Vector2(x, 0f),
                    B = new Vector2(x, -thickness),
                    Normal = new Vector2(side, 0f),
                    Submesh = DeckSubmesh,
                    UStart = 0f,
                    UEnd = thickness * deckV,
                    VScale = deckV,
                    IsCollision = false,
                });
            }

            strips.Add(new Strip
            {
                A = new Vector2(halfOuter, -thickness),
                B = new Vector2(-halfOuter, -thickness),
                Normal = Vector2.down,
                Submesh = DeckSubmesh,
                UStart = 0f,
                UEnd = halfOuter * 2f * deckV,
                VScale = deckV,
                IsCollision = false,
            });
        }

        private static void AddBorderStrips(TrackProfile profile, float side, List<Strip> strips)
        {
            float inner = profile.HalfFloorWidth * side;
            float outer = profile.HalfOuterWidth * side;
            float height = profile.BorderHeight;
            float chamfer = profile.BorderChamfer;
            float step = chamfer * side;
            float vScale = 1f / profile.BorderTileLength;
            const float Diagonal = 0.70710678f;

            var points = new List<Vector2>(6) { new Vector2(inner, 0f), new Vector2(inner, height - chamfer) };
            var normals = new List<Vector2>(5) { new Vector2(-side, 0f) };
            if (chamfer > 0.0001f)
            {
                points.Add(new Vector2(inner + step, height));
                normals.Add(new Vector2(-side * Diagonal, Diagonal));
            }

            points.Add(new Vector2(outer - step, height));
            normals.Add(Vector2.up);
            if (chamfer > 0.0001f)
            {
                points.Add(new Vector2(outer, height - chamfer));
                normals.Add(new Vector2(side * Diagonal, Diagonal));
            }

            // The outer face runs all the way down the deck side, so the UV seam (U = 1) sits on the
            // bottom outer edge, out of sight, and the trim unwraps continuously over the visible faces.
            points.Add(new Vector2(outer, -profile.FloorThickness));
            normals.Add(new Vector2(side, 0f));

            float perimeter = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                perimeter += Vector2.Distance(points[i - 1], points[i]);
            }

            float u = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                float length = Vector2.Distance(points[i - 1], points[i]);
                if (length < 0.0001f)
                {
                    continue;
                }

                // World-scale by default (meters / tile length); optionally fit one texture to the whole profile.
                float uScale = profile.FitBorderUVToProfile ? 1f / perimeter : vScale;
                strips.Add(new Strip
                {
                    A = points[i - 1],
                    B = points[i],
                    Normal = normals[i - 1],
                    Submesh = BorderSubmesh,
                    UStart = u * uScale,
                    UEnd = (u + length) * uScale,
                    VScale = vScale,
                    VLateral = (inner + outer) * 0.5f,
                    IsCollision = i != points.Count - 1,
                });
                u += length;
            }
        }

        /// <summary>
        /// V follows the length of the strip's VLateral line. All faces of a border share one line, so the texture
        /// stays continuous across bevels; left and right borders each use their own, so both tile evenly in turns.
        /// </summary>
        private static void ComputeStripDistances(IReadOnlyList<TrackSample> samples, Strip strip)
        {
            float lateral = strip.VLateral;
            s_distances.Clear();
            float distance = 0f;
            Vector3 previous = Vector3.zero;
            for (int i = 0; i < samples.Count; i++)
            {
                Vector3 current = samples[i].Position + (samples[i].Right * lateral);
                if (i > 0)
                {
                    distance += Vector3.Distance(previous, current);
                }

                s_distances.Add(distance);
                previous = current;
            }
        }

        private static void AddStrip(IReadOnlyList<TrackSample> samples, Strip strip, int from, int to, Buffers buffers)
        {
            // Winding whose geometric normal matches the intended normal (Unity: clockwise = front face).
            Vector2 edge = strip.B - strip.A;
            bool keepOrder = (-edge.y * strip.Normal.x) + (edge.x * strip.Normal.y) >= 0f;

            int start = buffers.Vertices.Count;
            int collisionStart = buffers.CollisionVertices.Count;
            for (int i = from; i <= to; i++)
            {
                TrackSample sample = samples[i];
                Vector3 a = ToWorld(sample, strip.A);
                Vector3 b = ToWorld(sample, strip.B);
                Vector3 normal = (sample.Right * strip.Normal.x) + (sample.Up * strip.Normal.y);
                float v = s_distances[i] * strip.VScale;

                buffers.Vertices.Add(a);
                buffers.Vertices.Add(b);
                buffers.Normals.Add(normal);
                buffers.Normals.Add(normal);
                buffers.UVs.Add(new Vector2(strip.UStart, v));
                buffers.UVs.Add(new Vector2(strip.UEnd, v));

                if (strip.IsCollision)
                {
                    buffers.CollisionVertices.Add(a);
                    buffers.CollisionVertices.Add(b);
                }
            }

            List<int> triangles = buffers.Triangles[strip.Submesh];
            for (int i = 0; i < to - from; i++)
            {
                AddQuad(triangles, start + (i * 2), keepOrder);
                if (strip.IsCollision)
                {
                    AddQuad(buffers.CollisionTriangles, collisionStart + (i * 2), keepOrder);
                }
            }
        }

        private static void AddQuad(List<int> triangles, int a0, bool keepOrder)
        {
            int b0 = a0 + 1;
            int a1 = a0 + 2;
            int b1 = a0 + 3;
            if (keepOrder)
            {
                triangles.Add(a0); triangles.Add(a1); triangles.Add(b0);
                triangles.Add(b0); triangles.Add(a1); triangles.Add(b1);
            }
            else
            {
                triangles.Add(a0); triangles.Add(b0); triangles.Add(a1);
                triangles.Add(b0); triangles.Add(b1); triangles.Add(a1);
            }
        }

        /// <summary>Closes a run end: deck block plus each border block, flat-mapped in meters.</summary>
        private static void AddCaps(TrackSample sample, float facing, TrackProfile profile, Buffers buffers)
        {
            float halfFloor = profile.HalfFloorWidth;
            float halfOuter = profile.HalfOuterWidth;
            float thickness = profile.FloorThickness;

            AddCapPolygon(sample, facing, DeckSubmesh, 1f / profile.DeckTileLength, buffers,
                new Vector2(-halfOuter, -thickness),
                new Vector2(halfOuter, -thickness),
                new Vector2(halfOuter, 0f),
                new Vector2(-halfOuter, 0f));

            if (!profile.HasBorders)
            {
                return;
            }

            float height = profile.BorderHeight;
            float chamfer = profile.BorderChamfer;
            float borderV = 1f / profile.BorderTileLength;
            for (int side = -1; side <= 1; side += 2)
            {
                float inner = halfFloor * side;
                float outer = halfOuter * side;
                float step = chamfer * side;
                AddCapPolygon(sample, facing, BorderSubmesh, borderV, buffers,
                    new Vector2(inner, 0f),
                    new Vector2(outer, 0f),
                    new Vector2(outer, height - chamfer),
                    new Vector2(outer - step, height),
                    new Vector2(inner + step, height),
                    new Vector2(inner, height - chamfer));
            }
        }

        private static void AddCapPolygon(TrackSample sample, float facing, int submesh, float uvScale, Buffers buffers, params Vector2[] polygon)
        {
            Vector3 normal = sample.Tangent * facing;
            int start = buffers.Vertices.Count;
            foreach (Vector2 point in polygon)
            {
                buffers.Vertices.Add(ToWorld(sample, point));
                buffers.Normals.Add(normal);
                buffers.UVs.Add(point * uvScale);
            }

            Vector3 geometric = Vector3.Cross(
                buffers.Vertices[start + 1] - buffers.Vertices[start],
                buffers.Vertices[start + 2] - buffers.Vertices[start]);
            bool keepOrder = Vector3.Dot(geometric, normal) >= 0f;

            List<int> triangles = buffers.Triangles[submesh];
            for (int i = 1; i < polygon.Length - 1; i++)
            {
                triangles.Add(start);
                triangles.Add(start + (keepOrder ? i : i + 1));
                triangles.Add(start + (keepOrder ? i + 1 : i));
            }
        }

        private static Vector3 ToWorld(TrackSample sample, Vector2 profilePoint)
        {
            return sample.Position + (sample.Right * profilePoint.x) + (sample.Up * profilePoint.y);
        }
    }
}
