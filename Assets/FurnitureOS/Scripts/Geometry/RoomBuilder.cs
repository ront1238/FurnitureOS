using System.Collections.Generic;
using UnityEngine;
using FurnitureOS.Projects;

namespace FurnitureOS.Geometry
{
    /// <summary>
    /// Операции редактирования геометрии помещения. Гарантирует, что контур
    /// всегда остаётся простым многоугольником: некорректные изменения отклоняются
    /// с понятным сообщением об ошибке и не портят данные.
    /// </summary>
    public class RoomBuilder
    {
        /// <summary>Добавляет точку в конец контура. Для AR-точек Confirmed = false и Confidence &lt; 1.</summary>
        public bool AddPoint(ProjectData project, float x, float z, MeasurementSource source, float confidence,
            bool confirmed, out RoomPoint added, out string error)
        {
            added = null;
            if (!TryValidateCoordinates(project, x, z, -1, out error)) return false;

            RoomGeometryData room = project.Room;
            var point = new RoomPoint
            {
                Id = room.NextPointId,
                X = x,
                Z = z,
                Source = source,
                Confidence = Mathf.Clamp01(confidence),
                Confirmed = confirmed
            };

            room.Points.Add(point);
            if (room.Points.Count >= 3)
            {
                if (!RoomGeometryMath.IsSimplePolygon(room.Points, out error))
                {
                    room.Points.RemoveAt(room.Points.Count - 1);
                    error = "Точка не добавлена: " + error;
                    return false;
                }
            }

            room.NextPointId++;
            added = point;
            error = null;
            return true;
        }

        /// <summary>Перемещает точку. Успешное изменение помечает точку как ручной замер.</summary>
        public bool MovePoint(ProjectData project, int pointId, float x, float z, out string error)
        {
            RoomGeometryData room = project.Room;
            RoomPoint point = room.FindPoint(pointId);
            if (point == null)
            {
                error = "Точка не найдена.";
                return false;
            }
            if (!TryValidateCoordinates(project, x, z, pointId, out error)) return false;

            float oldX = point.X, oldZ = point.Z;
            MeasurementSource oldSource = point.Source;
            float oldConfidence = point.Confidence;
            bool oldConfirmed = point.Confirmed;

            point.X = x;
            point.Z = z;
            if (room.Points.Count >= 3)
            {
                if (!RoomGeometryMath.IsSimplePolygon(room.Points, out error))
                {
                    point.X = oldX;
                    point.Z = oldZ;
                    error = "Изменение отклонено: " + error;
                    return false;
                }
            }

            bool changed = Mathf.Abs(oldX - x) > 0.0001f || Mathf.Abs(oldZ - z) > 0.0001f;
            if (changed)
            {
                // Ручная правка координат — это уже подтверждённый ручной замер.
                point.Source = MeasurementSource.ManualMeasurement;
                point.Confidence = 1f;
                point.Confirmed = true;
            }
            error = null;
            return true;
        }

        /// <summary>Пользователь подтвердил точку (источник и confidence не меняются).</summary>
        public bool ConfirmPoint(ProjectData project, int pointId)
        {
            RoomPoint point = project.Room.FindPoint(pointId);
            if (point == null) return false;
            point.Confirmed = true;
            return true;
        }

        /// <summary>
        /// Удаляет точку. Стена, начинавшаяся в этой точке, исчезает; стена перед ней
        /// продолжает существовать с тем же Id (её конец переносится на следующую точку).
        /// </summary>
        public bool RemovePoint(ProjectData project, int pointId, out string error)
        {
            int index = project.Room.IndexOfPoint(pointId);
            if (index < 0)
            {
                error = "Точка не найдена.";
                return false;
            }
            project.Room.Points.RemoveAt(index);
            error = null;
            return true;
        }

        /// <summary>Устанавливает высоту помещения. 0 — сбросить высоту (не задана).</summary>
        public bool SetHeight(ProjectData project, float heightMm, MeasurementSource source, float confidence,
            bool confirmed, out string error)
        {
            error = null;
            if (!RoomGeometryMath.IsFinite(heightMm))
            {
                error = "Некорректная высота помещения.";
                return false;
            }
            if (Mathf.Abs(heightMm) < 0.0001f)
            {
                project.Room.HeightMm = 0f;
                project.Room.HeightSource = source;
                project.Room.HeightConfidence = 0f;
                project.Room.HeightConfirmed = false;
                return true;
            }
            if (heightMm < RoomLimits.MinHeightMm || heightMm > RoomLimits.MaxHeightMm)
            {
                error = "Высота помещения должна быть от " + RoomLimits.MinHeightMm.ToString("0") +
                        " до " + RoomLimits.MaxHeightMm.ToString("0") + " мм.";
                return false;
            }

            project.Room.HeightMm = heightMm;
            project.Room.HeightSource = source;
            project.Room.HeightConfidence = Mathf.Clamp01(confidence);
            project.Room.HeightConfirmed = confirmed;
            return true;
        }

        /// <summary>Создаёт прямоугольное помещение с углами (0,0), (W,0), (W,D), (0,D).</summary>
        public bool CreateRectangle(ProjectData project, float widthMm, float depthMm, out string error)
        {
            error = null;
            if (!RoomGeometryMath.IsFinite(widthMm) || !RoomGeometryMath.IsFinite(depthMm) ||
                widthMm < 100f || depthMm < 100f ||
                widthMm > RoomLimits.MaxCoordinateMm || depthMm > RoomLimits.MaxCoordinateMm)
            {
                error = "Ширина и глубина комнаты должны быть от 100 до " +
                        RoomLimits.MaxCoordinateMm.ToString("0") + " мм.";
                return false;
            }

            RoomGeometryData room = project.Room;
            room.Points.Clear();
            room.NextPointId = 1;

            float[] xs = { 0f, widthMm, widthMm, 0f };
            float[] zs = { 0f, 0f, depthMm, depthMm };
            for (int i = 0; i < 4; i++)
            {
                room.Points.Add(new RoomPoint
                {
                    Id = room.NextPointId++,
                    X = xs[i],
                    Z = zs[i],
                    Source = MeasurementSource.ManualMeasurement,
                    Confidence = 1f,
                    Confirmed = true
                });
            }

            string validationError;
            if (!RoomGeometryMath.IsSimplePolygon(room.Points, out validationError))
            {
                // Практически невозможно при корректных размерах, но оставляем защиту от порчи данных.
                room.Points.Clear();
                error = validationError;
                return false;
            }
            return true;
        }

        /// <summary>Удаляет все точки контура. Высота помещения сохраняется.</summary>
        public void ClearPoints(ProjectData project)
        {
            project.Room.Points.Clear();
            project.Room.NextPointId = 1;
        }

        /// <summary>Проверка координат новой/перемещаемой точки: конечность, диапазон, близость к другим точкам.</summary>
        private static bool TryValidateCoordinates(ProjectData project, float x, float z, int ignorePointId, out string error)
        {
            error = null;
            if (project == null || project.Room == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            if (!RoomGeometryMath.IsFinite(x) || !RoomGeometryMath.IsFinite(z))
            {
                error = "Координаты должны быть числами.";
                return false;
            }
            if (Mathf.Abs(x) > RoomLimits.MaxCoordinateMm || Mathf.Abs(z) > RoomLimits.MaxCoordinateMm)
            {
                error = "Координаты выходят за допустимый диапазон ±" + RoomLimits.MaxCoordinateMm.ToString("0") + " мм.";
                return false;
            }

            List<RoomPoint> points = project.Room.Points;
            for (int i = 0; i < points.Count; i++)
            {
                RoomPoint p = points[i];
                if (p.Id == ignorePointId) continue;
                float distance = Vector2.Distance(new Vector2(x, z), new Vector2(p.X, p.Z));
                if (distance < RoomLimits.MinPointSpacingMm - 0.001f)
                {
                    error = "Точка слишком близко к точке №" + (i + 1) + " (минимум " +
                            RoomLimits.MinPointSpacingMm.ToString("0") + " мм).";
                    return false;
                }
            }
            return true;
        }
    }
}
