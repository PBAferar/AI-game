using UnityEditor;
using UnityEngine;

namespace ParcelEscape.Track.Editor
{
    /// <summary>
    /// Scene tools for TrackPath: click a point to select it, drag it with the move gizmo,
    /// drag the cube above a corner to change its radius, Ctrl+click on empty space to add a point at the end.
    /// </summary>
    [CustomEditor(typeof(TrackPath))]
    public sealed class TrackPathEditor : UnityEditor.Editor
    {
        private static readonly Color s_pointColor = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color s_selectedColor = new Color(1f, 0.85f, 0.1f, 1f);
        private static readonly Color s_arcColor = new Color(0.2f, 0.9f, 1f, 0.9f);
        private static readonly Color s_clampedColor = new Color(1f, 0.3f, 0.2f, 1f);
        private static readonly Color s_slopeColor = new Color(0.3f, 1f, 0.4f, 1f);
        private static readonly Color s_gapZoneColor = new Color(1f, 0.25f, 0.2f, 1f);
        private static readonly Color s_wallZoneColor = new Color(0.3f, 0.65f, 1f, 1f);
        private static readonly Color s_metricFloorColor = new Color(1f, 0.55f, 0.15f, 1f);
        private static readonly Color s_metricBorderColor = new Color(1f, 0.9f, 0.2f, 1f);
        private static readonly Color s_metricWallColor = new Color(0.4f, 1f, 0.9f, 1f);
        private static readonly Color s_metricParcelColor = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color s_centerlineColor = new Color(1f, 0.85f, 0.1f, 0.8f);

        private const string ShowMetricsPrefsKey = "ParcelEscape.Track.ShowMetrics";
        private const float MetricSnap = 0.05f;

        private int _selected = -1;
        private bool _isExtruding;

        private TrackPath Track => (TrackPath)target;

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        public override void OnInspectorGUI()
        {
            TrackPath track = Track;

            EditorGUILayout.HelpBox(
                "Клік по точці в Scene - вибрати її. Стрілки - рухати.\n" +
                "Кубик над кутом - тягни, щоб змінити радіус дуги.\n" +
                "Режим схилів Road: зелений кубик над точкою - м'якість переходу.\n" +
                "Shift + тягнути стрілку точки - витягнути з неї нову точку (як Alt+drag в Unreal).\n" +
                "Ctrl+клік на порожньому місці - додати точку в кінець.\n" +
                "Delete - видалити вибрану точку.\n" +
                "Зони: кульки на кінцях - тягни по трасі, кубик посередині - зсунути всю зону.",
                MessageType.Info);

            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            DrawDefaultInspector();
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                track.Rebuild();
                SceneView.RepaintAll();
            }

            EditorGUILayout.Space();
            DrawMetricsPanel(track);
            EditorGUILayout.Space();
            DrawSelectedPoint(track);
            DrawButtons(track);
            DrawZoneButtons(track);
            DrawStats(track);
        }

        private void DrawSelectedPoint(TrackPath track)
        {
            if (_selected < 0 || _selected >= track.Points.Count)
            {
                return;
            }

            EditorGUILayout.LabelField($"Вибрана точка {_selected}", EditorStyles.boldLabel);
            TrackPoint point = track.Points[_selected];

            EditorGUI.BeginChangeCheck();
            Vector3 position = EditorGUILayout.Vector3Field("Позиція", point.Position);
            float radius = EditorGUILayout.FloatField("Радіус кута", point.CornerRadius);
            float smoothing = EditorGUILayout.FloatField("М'якість схилу, м", point.SlopeSmoothing);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(track, "Edit Track Point");
                track.SetPoint(_selected, new TrackPoint(position, radius, smoothing));
                Apply(track);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Вставити після"))
            {
                Undo.RecordObject(track, "Insert Track Point");
                track.InsertPointAfter(_selected);
                _selected++;
                Apply(track);
            }

            if (GUILayout.Button("Видалити"))
            {
                DeleteSelected(track);
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawButtons(TrackPath track)
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Додати точку в кінець"))
            {
                Undo.RecordObject(track, "Add Track Point");
                track.AddPointAtEnd();
                _selected = track.Points.Count - 1;
                Apply(track);
            }

            if (GUILayout.Button("Перебудувати"))
            {
                track.Rebuild();
                SceneView.RepaintAll();
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawZoneButtons(TrackPath track)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Зони", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Обрив"))
            {
                AddZone(track, TrackFeatureType.Gap);
            }

            if (GUILayout.Button("+ Зона стін"))
            {
                AddZone(track, TrackFeatureType.Walls);
            }

            if (GUILayout.Button("Новий варіант авто-зон"))
            {
                Undo.RecordObject(track, "Reseed Track Zones");
                foreach (TrackFeature feature in track.Features)
                {
                    if (feature.Mode == TrackFeatureMode.Auto)
                    {
                        feature.Seed = Random.Range(1, 1000000);
                    }
                }

                Apply(track);
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField($"Обривів: {track.Gaps.Count},  стін: {track.WallPlacements.Count}");
        }

        private void AddZone(TrackPath track, TrackFeatureType type)
        {
            float total = track.TotalStation;
            float center = _selected >= 0 && _selected < track.Points.Count
                ? track.FindNearestStation(track.Points[_selected].Position)
                : total * 0.5f;
            float halfLength = type == TrackFeatureType.Gap ? 8f : 15f;

            Undo.RecordObject(track, "Add Track Zone");
            track.Features.Add(new TrackFeature
            {
                Name = type == TrackFeatureType.Gap ? $"Обрив {track.Features.Count + 1}" : $"Стіни {track.Features.Count + 1}",
                Type = type,
                Mode = TrackFeatureMode.Auto,
                StartStation = Mathf.Clamp(center - halfLength, 0f, total),
                EndStation = Mathf.Clamp(center + halfLength, 0f, total),
                Seed = Random.Range(1, 1000000),
            });
            Apply(track);
        }

        private static void DrawStats(TrackPath track)
        {
            EditorGUILayout.LabelField($"Довжина: {track.Length:0.0} м,  кілець перетину: {track.Samples.Count}");
            EditorGUILayout.LabelField($"Найкрутіший ухил: {track.MaxGradePercent:0.0}%  ({Mathf.Atan(track.MaxGradePercent / 100f) * Mathf.Rad2Deg:0.0}°)");
            for (int i = 0; i < track.Slopes.Count; i++)
            {
                TrackSlopeCurve slope = track.Slopes[i];
                if (slope.IsValid && slope.IsClamped)
                {
                    EditorGUILayout.HelpBox(
                        $"Схил у точці {i}: м'якість {slope.RequestedLength:0.0} м не влазить, фактична {slope.Length:0.0} м. " +
                        "Розсунь сусідні точки або зменш м'якість.",
                        MessageType.Warning);
                }
            }

            for (int i = 0; i < track.Corners.Count; i++)
            {
                TrackCorner corner = track.Corners[i];
                if (corner.IsValid && corner.IsClamped)
                {
                    EditorGUILayout.HelpBox(
                        $"Кут {i}: радіус {corner.RequestedRadius:0.0} м не влазить, фактичний {corner.Radius:0.0} м. " +
                        $"Розсунь сусідні точки або зменш радіус. Мінімум для цієї ширини: {track.MinCornerRadius:0.0} м.",
                        MessageType.Warning);
                }
            }
        }

        private void OnSceneGUI()
        {
            TrackPath track = Track;
            Event current = Event.current;

            using (new Handles.DrawingScope(track.transform.localToWorldMatrix))
            {
                DrawCenterline(track);
                DrawPoints(track);
                DrawCorners(track);
                DrawZones(track);
                if (EditorPrefs.GetBool(ShowMetricsPrefsKey, true))
                {
                    DrawMetrics(track);
                }
            }

            HandleAddPoint(track, current);
            HandleDelete(track, current);
        }

        private static void DrawCenterline(TrackPath track)
        {
            int count = track.Samples.Count;
            if (count > 1)
            {
                var line = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    line[i] = track.Samples[i].Position + (Vector3.up * 0.02f);
                }

                Handles.color = s_centerlineColor;
                Handles.DrawAAPolyLine(3f, line);
            }

            if (track.Points.Count > 1)
            {
                Handles.color = new Color(1f, 1f, 1f, 0.35f);
                for (int i = 1; i < track.Points.Count; i++)
                {
                    Handles.DrawDottedLine(track.Points[i - 1].Position, track.Points[i].Position, 4f);
                }
            }
        }

        private void DrawPoints(TrackPath track)
        {
            for (int i = 0; i < track.Points.Count; i++)
            {
                TrackPoint point = track.Points[i];
                float size = HandleUtility.GetHandleSize(point.Position) * 0.12f;

                Handles.color = i == _selected ? s_selectedColor : s_pointColor;
                if (Handles.Button(point.Position, Quaternion.identity, size, size * 1.3f, Handles.SphereHandleCap))
                {
                    _selected = i;
                    Repaint();
                }

                if (i != _selected)
                {
                    continue;
                }

                EditorGUI.BeginChangeCheck();
                Vector3 position = Handles.PositionHandle(point.Position, Quaternion.identity);
                if (EditorGUI.EndChangeCheck())
                {
                    if (Event.current.shift && !_isExtruding)
                    {
                        // Shift + drag grows a new point out of this one (Alt is taken by Unity's camera orbit).
                        _isExtruding = true;
                        Undo.RecordObject(track, "Extrude Track Point");
                        int newIndex = i == 0 && track.Points.Count > 1 ? 0 : i + 1;
                        track.InsertPoint(newIndex, position);
                        _selected = newIndex;
                        Apply(track);
                        GUIUtility.ExitGUI();
                    }

                    Undo.RecordObject(track, "Move Track Point");
                    point.Position = position;
                    track.SetPoint(i, point);
                    Apply(track);
                }

                if (Event.current.type == EventType.MouseUp)
                {
                    _isExtruding = false;
                }

                if (track.SlopeMode == TrackSlopeMode.Road && i > 0 && i < track.Points.Count - 1)
                {
                    DrawSlopeHandle(track, i, point);
                }
            }
        }

        private void DrawSlopeHandle(TrackPath track, int index, TrackPoint point)
        {
            Vector3 handlePosition = point.Position + (Vector3.up * 3f);
            float handleSize = HandleUtility.GetHandleSize(handlePosition) * 0.6f;

            Handles.color = s_slopeColor;
            EditorGUI.BeginChangeCheck();
            float smoothing = Handles.ScaleValueHandle(Mathf.Max(0.5f, point.SlopeSmoothing), handlePosition,
                Quaternion.identity, handleSize, Handles.CubeHandleCap, 0.5f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(track, "Change Slope Smoothing");
                point.SlopeSmoothing = Mathf.Max(0f, smoothing);
                track.SetPoint(index, point);
                Apply(track);
            }

            TrackSlopeCurve slope = track.Slopes[index];
            string label = !slope.IsValid
                ? $"схил S {point.SlopeSmoothing:0.0} (ухил не змінюється)"
                : slope.IsClamped
                    ? $"схил S {slope.Length:0.0} (хочу {slope.RequestedLength:0.0})"
                    : $"схил S {slope.Length:0.0}";
            Handles.Label(handlePosition + (Vector3.up * 0.6f), label, EditorStyles.whiteBoldLabel);
        }

        private void DrawCorners(TrackPath track)
        {
            for (int i = 1; i < track.Corners.Count - 1; i++)
            {
                TrackCorner corner = track.Corners[i];
                TrackPoint point = track.Points[i];
                if (!corner.IsValid)
                {
                    continue;
                }

                Handles.color = corner.IsClamped ? s_clampedColor : s_arcColor;
                Vector3 from = corner.ArcStart - corner.Center;
                from.y = 0f;
                float signedAngle = corner.TurnsRight ? corner.AngleDegrees : -corner.AngleDegrees;
                Handles.DrawWireArc(corner.Center, Vector3.up, from, signedAngle, corner.Radius, 2f);
                Handles.DrawDottedLine(corner.Center, corner.ArcStart, 3f);
                Handles.DrawDottedLine(corner.Center, corner.ArcEnd, 3f);

                Vector3 handlePosition = point.Position + (Vector3.up * 1.5f);
                float handleSize = HandleUtility.GetHandleSize(handlePosition) * 0.6f;

                EditorGUI.BeginChangeCheck();
                float radius = Handles.ScaleValueHandle(point.CornerRadius, handlePosition, Quaternion.identity,
                    handleSize, Handles.CubeHandleCap, 0.25f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(track, "Change Corner Radius");
                    point.CornerRadius = Mathf.Max(track.MinCornerRadius, radius);
                    track.SetPoint(i, point);
                    Apply(track);
                }

                string label = corner.IsClamped
                    ? $"R {corner.Radius:0.0} (хочу {corner.RequestedRadius:0.0})"
                    : $"R {corner.Radius:0.0}";
                Handles.Label(handlePosition + (Vector3.up * 0.6f), label, EditorStyles.whiteBoldLabel);
            }
        }

        private void DrawZones(TrackPath track)
        {
            if (track.Samples.Count < 2)
            {
                return;
            }

            float total = track.TotalStation;
            float edge = track.Profile.HalfOuterWidth + 0.4f;
            for (int index = 0; index < track.Features.Count; index++)
            {
                TrackFeature feature = track.Features[index];
                Color color = feature.Type == TrackFeatureType.Gap ? s_gapZoneColor : s_wallZoneColor;
                DrawZoneBand(track, feature, edge, color);

                track.Evaluate(feature.StartStation, out Vector3 startPosition, out _, out Vector3 startUp, out _);
                string mode = feature.Mode == TrackFeatureMode.Auto ? "Auto" : "Manual";
                Handles.Label(startPosition + (startUp * 2.2f), $"{feature.Name} ({mode})", EditorStyles.whiteBoldLabel);

                float start = feature.StartStation;
                float end = feature.EndStation;
                if (DragStation(track, start, 0.8f, color, Handles.SphereHandleCap, out float newStart))
                {
                    Undo.RecordObject(track, "Move Zone Start");
                    feature.StartStation = Mathf.Clamp(newStart, 0f, end - 0.5f);
                    Apply(track);
                }

                if (DragStation(track, end, 0.8f, color, Handles.SphereHandleCap, out float newEnd))
                {
                    Undo.RecordObject(track, "Move Zone End");
                    feature.EndStation = Mathf.Clamp(newEnd, start + 0.5f, total);
                    Apply(track);
                }

                float middle = (start + end) * 0.5f;
                if (DragStation(track, middle, 0.8f, color, Handles.CubeHandleCap, out float newMiddle))
                {
                    float shift = Mathf.Clamp(newMiddle - middle, -start, total - end);
                    Undo.RecordObject(track, "Move Zone");
                    feature.StartStation += shift;
                    feature.EndStation += shift;
                    Apply(track);
                }

                if (feature.Type == TrackFeatureType.Walls && feature.Mode == TrackFeatureMode.Manual)
                {
                    DrawManualRows(track, feature, color);
                }
            }
        }

        private static void DrawZoneBand(TrackPath track, TrackFeature feature, float edge, Color color)
        {
            int steps = Mathf.Max(2, Mathf.CeilToInt(feature.Length));
            var left = new Vector3[steps + 1];
            var right = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float station = Mathf.Lerp(feature.StartStation, feature.EndStation, (float)i / steps);
                track.Evaluate(station, out Vector3 position, out _, out Vector3 up, out Vector3 side);
                left[i] = position - (side * edge) + (up * 0.15f);
                right[i] = position + (side * edge) + (up * 0.15f);
            }

            Handles.color = color;
            Handles.DrawAAPolyLine(5f, left);
            Handles.DrawAAPolyLine(5f, right);
            Handles.DrawAAPolyLine(5f, left[0], right[0]);
            Handles.DrawAAPolyLine(5f, left[steps], right[steps]);
        }

        private void DrawManualRows(TrackPath track, TrackFeature feature, Color color)
        {
            foreach (TrackWallRow row in feature.Rows)
            {
                float station = feature.StartStation + row.Offset;
                if (DragStation(track, station, 2.4f, color, Handles.CubeHandleCap, out float newStation))
                {
                    Undo.RecordObject(track, "Move Wall Row");
                    row.Offset = Mathf.Clamp(newStation - feature.StartStation, 0f, feature.Length);
                    Apply(track);
                }
            }
        }

        /// <summary>A handle that can only slide along the track. Returns true and the new station when dragged.</summary>
        private static bool DragStation(TrackPath track, float station, float lift, Color color,
            Handles.CapFunction cap, out float newStation)
        {
            track.Evaluate(station, out Vector3 position, out _, out Vector3 up, out _);
            Vector3 handlePosition = position + (up * lift);
            float size = HandleUtility.GetHandleSize(handlePosition) * 0.12f;

            Handles.color = color;
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(handlePosition, size, Vector3.zero, cap);
            if (EditorGUI.EndChangeCheck())
            {
                newStation = track.FindNearestStation(moved - (up * lift));
                return true;
            }

            newStation = station;
            return false;
        }

        // ---------- Metrics ----------

        private void DrawMetricsPanel(TrackPath track)
        {
            EditorGUILayout.LabelField("Метрики (левел-дизайн)", EditorStyles.boldLabel);
            bool show = EditorPrefs.GetBool(ShowMetricsPrefsKey, true);
            bool newShow = EditorGUILayout.Toggle("Показати в Scene", show);
            if (newShow != show)
            {
                EditorPrefs.SetBool(ShowMetricsPrefsKey, newShow);
                SceneView.RepaintAll();
            }

            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            MetricSlider("_profile._floorWidth", "Ширина полотна", 1f, 12f);
            MetricSlider("_profile._borderWidth", "Ширина борту", 0f, 2f);
            MetricSlider("_profile._borderHeight", "Висота борту", 0f, 4f);
            MetricSlider("_wallHeight", "Висота стін", 0.2f, 6f);
            MetricSlider("_parcelReferenceSize", "Коробка (еталон)", 0.2f, 3f);
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                track.Rebuild();
                SceneView.RepaintAll();
            }

            float parcel = track.ParcelReferenceSize;
            EditorGUILayout.LabelField(
                $"Смуга (ширина стіни): {track.LaneWidth:0.00} м = {track.LaneWidth / parcel:0.0} коробки");
            EditorGUILayout.LabelField(
                $"Полотно: {track.Profile.FloorWidth / parcel:0.0} коробки,  борт: {track.Profile.BorderHeight / parcel:0.0},  стіна: {track.WallHeight / parcel:0.0}");
            EditorGUILayout.LabelField($"Мінімальний радіус повороту: {track.MinCornerRadius:0.00} м");
        }

        private void MetricSlider(string path, string label, float min, float max)
        {
            SerializedProperty property = serializedObject.FindProperty(path);
            float value = EditorGUILayout.Slider(label, property.floatValue, min, max);
            property.floatValue = Snap(value);
        }

        /// <summary>
        /// Draggable metrics on one cross-section (selected point, or near the start): floor width, border width and
        /// height, wall height, plus ghost walls and a ghost parcel for scale.
        /// </summary>
        private void DrawMetrics(TrackPath track)
        {
            if (track.Samples.Count < 2)
            {
                return;
            }

            float total = track.TotalStation;
            float station = _selected >= 0 && _selected < track.Points.Count
                ? track.FindNearestStation(track.Points[_selected].Position)
                : Mathf.Min(6f, total * 0.5f);
            station = Mathf.Clamp(station, 0f, total);
            track.Evaluate(station, out Vector3 origin, out Vector3 forward, out Vector3 up, out Vector3 right);

            TrackProfile profile = track.Profile;
            float halfFloor = profile.HalfFloorWidth;
            float borderWidth = profile.BorderWidth;
            float borderHeight = profile.BorderHeight;
            float laneWidth = track.LaneWidth;
            float wallHeight = track.WallHeight;
            float parcel = track.ParcelReferenceSize;

            // Ghost walls: three lanes, always exactly filling the floor.
            Handles.color = s_metricWallColor;
            for (int lane = 0; lane < TrackFeatureResolver.LaneCount; lane++)
            {
                Vector3 center = origin + (right * ((lane - 1) * laneWidth)) + (up * (wallHeight * 0.5f));
                DrawWireBox(center, right * laneWidth, up * wallHeight, forward * 0.3f);
            }

            // Ghost parcel in the middle lane, a bit before the walls.
            Handles.color = s_metricParcelColor;
            Vector3 parcelCenter = origin - (forward * (parcel + 1.5f)) + (up * (parcel * 0.5f));
            DrawWireBox(parcelCenter, right * parcel, up * parcel, forward * parcel);
            Handles.Label(parcelCenter + (up * (parcel * 0.5f + 0.25f)), $"коробка {parcel:0.00}", EditorStyles.whiteMiniLabel);

            // Floor width: one arrow on each edge, symmetric.
            Handles.color = s_metricFloorColor;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 direction = right * side;
                Vector3 handle = origin + (direction * halfFloor) + (up * 0.05f);
                if (DragAlong(handle, direction, origin, out float distance))
                {
                    SetMetric(track, "_profile._floorWidth", Mathf.Clamp(distance * 2f, 1f, 12f));
                }
            }

            Handles.Label(origin + (up * 0.15f) - (forward * 0.6f), $"полотно {profile.FloorWidth:0.00} м   смуга {laneWidth:0.00} м",
                EditorStyles.whiteBoldLabel);

            // Border handles are always shown, so a border set to zero can be dragged back out.
            {
                // Border width: arrow on the outer top edge of the right border.
                Handles.color = s_metricBorderColor;
                Vector3 outerTop = origin + (right * (halfFloor + borderWidth)) + (up * borderHeight);
                if (DragAlong(outerTop, right, origin, out float outer))
                {
                    SetMetric(track, "_profile._borderWidth", Mathf.Clamp(outer - halfFloor, 0f, 2f));
                }

                // Border height: arrow on top of the right border.
                Vector3 borderTop = origin + (right * (halfFloor + (borderWidth * 0.5f))) + (up * borderHeight);
                if (DragAlong(borderTop, up, origin, out float height))
                {
                    SetMetric(track, "_profile._borderHeight", Mathf.Clamp(height, 0f, 4f));
                }

                Handles.Label(outerTop + (right * 0.3f) + (up * 0.2f), $"борт {borderWidth:0.00} × {borderHeight:0.00} м",
                    EditorStyles.whiteBoldLabel);
            }

            // Wall height: arrow on top of the middle ghost wall.
            Handles.color = s_metricWallColor;
            Vector3 wallTop = origin + (up * wallHeight);
            if (DragAlong(wallTop, up, origin, out float newWallHeight))
            {
                SetMetric(track, "_wallHeight", Mathf.Clamp(newWallHeight, 0.2f, 6f));
            }

            Handles.Label(wallTop + (up * 0.3f), $"стіни {wallHeight:0.00} м", EditorStyles.whiteBoldLabel);
        }

        /// <summary>Slider handle along one axis; returns the snapped distance of the dragged handle from the origin.</summary>
        private static bool DragAlong(Vector3 position, Vector3 direction, Vector3 origin, out float distance)
        {
            float size = HandleUtility.GetHandleSize(position) * 0.8f;
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.Slider(position, direction, size, Handles.ArrowHandleCap, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                distance = Snap(Vector3.Dot(moved - origin, direction.normalized));
                return true;
            }

            distance = 0f;
            return false;
        }

        private void SetMetric(TrackPath track, string path, float value)
        {
            serializedObject.Update();
            serializedObject.FindProperty(path).floatValue = Snap(value);
            serializedObject.ApplyModifiedProperties();
            track.Rebuild();
            Repaint();
        }

        private static float Snap(float value)
        {
            return Mathf.Round(value / MetricSnap) * MetricSnap;
        }

        private static void DrawWireBox(Vector3 center, Vector3 width, Vector3 height, Vector3 depth)
        {
            Vector3 x = width * 0.5f;
            Vector3 y = height * 0.5f;
            Vector3 z = depth * 0.5f;
            Vector3[] c =
            {
                center - x - y - z, center + x - y - z, center + x + y - z, center - x + y - z,
                center - x - y + z, center + x - y + z, center + x + y + z, center - x + y + z,
            };

            Handles.DrawAAPolyLine(2f, c[0], c[1], c[2], c[3], c[0]);
            Handles.DrawAAPolyLine(2f, c[4], c[5], c[6], c[7], c[4]);
            Handles.DrawAAPolyLine(2f, c[0], c[4]);
            Handles.DrawAAPolyLine(2f, c[1], c[5]);
            Handles.DrawAAPolyLine(2f, c[2], c[6]);
            Handles.DrawAAPolyLine(2f, c[3], c[7]);
        }

        private void HandleAddPoint(TrackPath track, Event current)
        {
            if (!current.control)
            {
                return;
            }

            // While Ctrl is held, keep clicks from changing the scene selection.
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            if (current.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(controlId);
            }

            if (current.type != EventType.MouseDown || current.button != 0)
            {
                return;
            }

            Transform transform = track.transform;
            float height = track.Points.Count > 0
                ? transform.TransformPoint(track.Points[track.Points.Count - 1].Position).y
                : transform.position.y;
            var plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
            Ray ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);
            if (!plane.Raycast(ray, out float enter))
            {
                return;
            }

            Undo.RecordObject(track, "Add Track Point");
            track.AddPoint(transform.InverseTransformPoint(ray.GetPoint(enter)));
            _selected = track.Points.Count - 1;
            Apply(track);
            current.Use();
        }

        private void HandleDelete(TrackPath track, Event current)
        {
            if (_selected < 0 || _selected >= track.Points.Count)
            {
                return;
            }

            bool isDeleteCommand = current.commandName == "Delete" || current.commandName == "SoftDelete";
            if (current.type == EventType.ValidateCommand && isDeleteCommand)
            {
                current.Use();
            }
            else if (current.type == EventType.ExecuteCommand && isDeleteCommand)
            {
                DeleteSelected(track);
                current.Use();
            }
        }

        private void DeleteSelected(TrackPath track)
        {
            if (_selected < 0 || _selected >= track.Points.Count)
            {
                return;
            }

            Undo.RecordObject(track, "Delete Track Point");
            track.RemovePoint(_selected);
            _selected = Mathf.Min(_selected, track.Points.Count - 1);
            Apply(track);
        }

        private void OnUndoRedo()
        {
            if (target)
            {
                Track.Rebuild();
                SceneView.RepaintAll();
            }
        }

        private void Apply(TrackPath track)
        {
            EditorUtility.SetDirty(track);
            track.Rebuild();
            Repaint();
            SceneView.RepaintAll();
        }
    }
}
