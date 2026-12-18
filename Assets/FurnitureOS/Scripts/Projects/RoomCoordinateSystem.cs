using System;
using System.Collections.Generic;
using UnityEngine;

namespace FurnitureOS.Projects
{
    /// <summary>
    /// Постоянная система координат помещения. Создаётся один раз (уникальный Id),
    /// оси X (вправо), Y (вверх), Z (вглубь) и единицы (мм) не зависят от AR-сессии.
    /// AR-сессия — лишь временный источник измерений, координаты которого преобразуются
    /// в эту систему через Session Coordinates → Room Coordinates.
    /// </summary>
    [Serializable]
    public class RoomCoordinateFrame
    {
        public string Id = "";
        public string Units = "mm";
        public string Convention = "xRight_yUp_zForward";

        /// <summary>Задано ли начало координат (первый угол при сканировании или ручной ввод).</summary>
        public bool OriginEstablished;

        /// <summary>Как задано начало координат: "arMeasurement", "manualMeasurement", "legacy".</summary>
        public string OriginSource = "";

        public DateTime CreatedAtUtc;
        public DateTime EstablishedAtUtc;

        /// <summary>Версия описания системы координат (для будущих миграций).</summary>
        public int Revision = 1;

        public RoomCoordinateFrame Clone()
        {
            return (RoomCoordinateFrame)MemberwiseClone();
        }
    }

    /// <summary>
    /// Контрольная точка помещения в постоянных координатах (мм), используется для
    /// восстановления пространственной привязки новой AR-сессии.
    /// </summary>
    [Serializable]
    public class RoomControlPoint
    {
        public string Id = "";
        public string Label = "";
        public float X;
        public float Y;
        public float Z;

        /// <summary>Id связанной точки контура (0 — контрольная точка не привязана к контуру).</summary>
        public int RoomPointId;

        public MeasurementSource Source = MeasurementSource.ARMeasurement;
        public DateTime CreatedAtUtc;

        public RoomControlPoint Clone()
        {
            return (RoomControlPoint)MemberwiseClone();
        }
    }

    /// <summary>
    /// Запись истории преобразования Session Coordinates → Room Coordinates.
    /// Хранит как успешные привязки (включая первичное задание начала координат),
    /// так и отклонённые попытки с причиной и метриками — для аудита и защиты измерений.
    /// </summary>
    [Serializable]
    public class RoomRelocalizationRecord
    {
        public string Id = "";

        /// <summary>"firstScan" — первичное задание начала координат; "relocalization" — восстановление привязки.</summary>
        public string Kind = "relocalization";

        public DateTime PerformedAtUtc;
        public string SessionId = "";
        public string Platform = "";
        public bool Accepted;

        /// <summary>Код причины отказа (пусто для успешного преобразования).</summary>
        public string RejectionReason = "";

        public int ControlPointCount;
        public float RmsErrorMm;
        public float MaxErrorMm;

        /// <summary>Поворот вокруг вертикальной оси Y (градусы), масштаб всегда 1.</summary>
        public float RotationYDegrees;

        /// <summary>Перенос session_mm → room_mm: room_mm = R_yaw(session_mm) + TranslationMm.</summary>
        public Vector3 TranslationMm;

        public List<string> ControlPointIds = new List<string>();
        public List<float> ResidualsMm = new List<float>();

        /// <summary>Исходные измерения сессии (метры), использованные при вычислении преобразования.</summary>
        public List<Vector3> SessionPositionsMeters = new List<Vector3>();

        public RoomRelocalizationRecord Clone()
        {
            var copy = (RoomRelocalizationRecord)MemberwiseClone();
            copy.ControlPointIds = ControlPointIds != null ? new List<string>(ControlPointIds) : new List<string>();
            copy.ResidualsMm = ResidualsMm != null ? new List<float>(ResidualsMm) : new List<float>();
            copy.SessionPositionsMeters = SessionPositionsMeters != null
                ? new List<Vector3>(SessionPositionsMeters)
                : new List<Vector3>();
            return copy;
        }
    }

    /// <summary>
    /// Правила ведения постоянной системы координат и контрольных точек.
    /// Не изменяет координаты существующих точек контура и объектов — только добавляет
    /// метаданные и синхронизирует контрольные точки при явных правках геометрии пользователем.
    /// </summary>
    public static class RoomCoordinateRules
    {
        public const string UnitsMm = "mm";
        public const string DefaultConvention = "xRight_yUp_zForward";
        public const string OriginSourceLegacy = "legacy";
        public const string OriginSourceManual = "manualMeasurement";
        public const string OriginSourceAr = "arMeasurement";
        public const int MaxHistoryRecords = 50;

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        public static RoomCoordinateFrame CreateFrame(DateTime createdAtUtc)
        {
            return new RoomCoordinateFrame
            {
                Id = Guid.NewGuid().ToString("N"),
                Units = UnitsMm,
                Convention = DefaultConvention,
                OriginEstablished = false,
                OriginSource = "",
                CreatedAtUtc = createdAtUtc,
                EstablishedAtUtc = default(DateTime),
                Revision = 1
            };
        }

        public static bool HasExistingGeometry(ProjectData project)
        {
            if (project == null) return false;
            return HasExistingGeometry(project.Room, project.Objects);
        }

        public static bool HasExistingGeometry(RoomGeometryData room, IList<RoomObjectData> objects)
        {
            if (room != null)
            {
                if (room.Points != null && room.Points.Count > 0) return true;
                if (room.ControlPoints != null && room.ControlPoints.Count > 0) return true;
            }
            return objects != null && objects.Count > 0;
        }

        /// <summary>
        /// Возвращает существующую систему координат или создаёт её (миграция старых проектов).
        /// Для проектов с уже имеющейся геометрией начало координат считается заданным (legacy),
        /// сами координаты не меняются.
        /// </summary>
        public static RoomCoordinateFrame EnsureFrame(ProjectData project)
        {
            if (project == null) throw new ArgumentNullException("project");
            if (project.Room == null) project.Room = new RoomGeometryData();
            if (project.Objects == null) project.Objects = new List<RoomObjectData>();

            RoomGeometryData room = project.Room;
            if (room.ControlPoints == null) room.ControlPoints = new List<RoomControlPoint>();
            if (room.RelocalizationHistory == null) room.RelocalizationHistory = new List<RoomRelocalizationRecord>();

            if (room.CoordinateSystem == null)
            {
                DateTime now = DateTime.UtcNow;
                RoomCoordinateFrame created = CreateFrame(now);
                if (HasExistingGeometry(room, project.Objects))
                {
                    created.OriginEstablished = true;
                    created.OriginSource = OriginSourceLegacy;
                    created.EstablishedAtUtc = now;
                }
                room.CoordinateSystem = created;
                return created;
            }

            RoomCoordinateFrame frame = room.CoordinateSystem;
            if (string.IsNullOrEmpty(frame.Id)) frame.Id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(frame.Units)) frame.Units = UnitsMm;
            if (string.IsNullOrEmpty(frame.Convention)) frame.Convention = DefaultConvention;
            if (frame.Revision < 1) frame.Revision = 1;
            if (frame.CreatedAtUtc == default(DateTime)) frame.CreatedAtUtc = DateTime.UtcNow;
            if (frame.OriginSource == null) frame.OriginSource = "";
            // Начало координат существующей системы задаётся только явно (EstablishOrigin)
            // или при миграции старого проекта без системы координат (выше).
            return frame;
        }

        /// <summary>Задаёт начало координат один раз; повторные вызовы не меняют систему координат.</summary>
        public static bool EstablishOrigin(ProjectData project, string originSource, DateTime? utcNow = null)
        {
            RoomCoordinateFrame frame = EnsureFrame(project);
            if (frame.OriginEstablished) return false;
            DateTime now = utcNow ?? DateTime.UtcNow;
            frame.OriginEstablished = true;
            frame.OriginSource = originSource ?? "";
            frame.EstablishedAtUtc = now;
            if (frame.CreatedAtUtc == default(DateTime)) frame.CreatedAtUtc = now;
            return true;
        }

        public static RoomControlPoint FindControlPoint(RoomGeometryData room, string controlPointId)
        {
            if (room == null || room.ControlPoints == null || string.IsNullOrEmpty(controlPointId)) return null;
            for (int i = 0; i < room.ControlPoints.Count; i++)
            {
                RoomControlPoint cp = room.ControlPoints[i];
                if (cp != null && string.Equals(cp.Id, controlPointId, StringComparison.Ordinal)) return cp;
            }
            return null;
        }

        public static RoomControlPoint FindLinkedControlPoint(RoomGeometryData room, int roomPointId)
        {
            if (room == null || room.ControlPoints == null || roomPointId <= 0) return null;
            for (int i = 0; i < room.ControlPoints.Count; i++)
            {
                RoomControlPoint cp = room.ControlPoints[i];
                if (cp != null && cp.RoomPointId == roomPointId) return cp;
            }
            return null;
        }

        public static RoomControlPoint AddControlPoint(RoomGeometryData room, string label, float x, float y, float z,
            int roomPointId, MeasurementSource source, DateTime utcNow, string id = null)
        {
            if (room == null) throw new ArgumentNullException("room");
            if (room.ControlPoints == null) room.ControlPoints = new List<RoomControlPoint>();
            string cpId = !string.IsNullOrEmpty(id) ? id : Guid.NewGuid().ToString("N");
            var cp = new RoomControlPoint
            {
                Id = cpId,
                Label = label ?? "",
                X = x,
                Y = y,
                Z = z,
                RoomPointId = roomPointId,
                Source = source,
                CreatedAtUtc = utcNow
            };
            room.ControlPoints.Add(cp);
            return cp;
        }

        /// <summary>Добавляет контрольную точку для точки контура (если её ещё нет) и возвращает её.</summary>
        public static RoomControlPoint UpsertControlPointForRoomPoint(RoomGeometryData room, RoomPoint point, int pointIndex)
        {
            if (room == null || point == null) return null;
            RoomControlPoint existing = FindLinkedControlPoint(room, point.Id);
            if (existing != null)
            {
                existing.X = point.X;
                existing.Y = 0f;
                existing.Z = point.Z;
                return existing;
            }
            string label = "Угол " + (pointIndex >= 0 ? (pointIndex + 1).ToString() : point.Id.ToString());
            return AddControlPoint(room, label, point.X, 0f, point.Z, point.Id, point.Source, DateTime.UtcNow);
        }

        public static void UpdateControlPointForRoomPoint(RoomGeometryData room, RoomPoint point)
        {
            if (room == null || point == null) return;
            RoomControlPoint cp = FindLinkedControlPoint(room, point.Id);
            if (cp == null) return;
            cp.X = point.X;
            cp.Y = 0f;
            cp.Z = point.Z;
        }

        public static void RemoveControlPointForRoomPoint(RoomGeometryData room, int roomPointId)
        {
            if (room == null || room.ControlPoints == null) return;
            for (int i = room.ControlPoints.Count - 1; i >= 0; i--)
            {
                RoomControlPoint cp = room.ControlPoints[i];
                if (cp != null && cp.RoomPointId == roomPointId) room.ControlPoints.RemoveAt(i);
            }
        }

        public static void ClearLinkedControlPoints(RoomGeometryData room)
        {
            if (room == null || room.ControlPoints == null) return;
            for (int i = room.ControlPoints.Count - 1; i >= 0; i--)
            {
                RoomControlPoint cp = room.ControlPoints[i];
                if (cp == null || cp.RoomPointId > 0) room.ControlPoints.RemoveAt(i);
            }
        }

        /// <summary>Создаёт недостающие контрольные точки для всех углов контура (миграция/ручные комнаты).</summary>
        public static int EnsureControlPointsForContour(ProjectData project, DateTime? utcNow = null)
        {
            EnsureFrame(project);
            RoomGeometryData room = project.Room;
            int added = 0;
            DateTime now = utcNow ?? DateTime.UtcNow;
            for (int i = 0; i < room.Points.Count; i++)
            {
                RoomPoint point = room.Points[i];
                if (point == null) continue;
                if (FindLinkedControlPoint(room, point.Id) != null) continue;
                AddControlPoint(room, "Угол " + (i + 1), point.X, 0f, point.Z, point.Id, point.Source, now);
                added++;
            }
            return added;
        }

        public static void AddHistoryRecord(RoomGeometryData room, RoomRelocalizationRecord record, int maxRecords = MaxHistoryRecords)
        {
            if (room == null || record == null) return;
            if (room.RelocalizationHistory == null) room.RelocalizationHistory = new List<RoomRelocalizationRecord>();
            room.RelocalizationHistory.Add(record);
            while (room.RelocalizationHistory.Count > maxRecords) room.RelocalizationHistory.RemoveAt(0);
        }
    }
}
