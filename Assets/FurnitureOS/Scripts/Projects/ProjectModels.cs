using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using UnityEngine;

namespace FurnitureOS.Projects
{
    /// <summary>Источник измерения. Используется для всех размеров и координат.</summary>
    public enum MeasurementSource
    {
        [EnumMember(Value = "arMeasurement")] ARMeasurement = 0,
        [EnumMember(Value = "manualMeasurement")] ManualMeasurement = 1,
        [EnumMember(Value = "aiEstimation")] AIEstimation = 2
    }

    /// <summary>Статус проекта. Verified выставляется только пользователем.</summary>
    public enum ProjectStatus
    {
        Draft = 0,
        Measured = 1,
        Verified = 2
    }

    /// <summary>Типы коммуникаций и препятствий каталога.</summary>
    public enum ObjectType
    {
        WaterPipe = 0,
        SewerPipe = 1,
        GasPipe = 2,
        GasBoiler = 3,
        Socket = 4,
        Switch = 5,
        Ventilation = 6,
        Radiator = 7,
        Window = 8,
        Door = 9,
        WindowSill = 10,
        Ledge = 11,
        Column = 12,
        Other = 13
    }

    /// <summary>Ограничения и допуски. Все линейные величины — в миллиметрах.</summary>
    public static class RoomLimits
    {
        public const float MinHeightMm = 500f;
        public const float MaxHeightMm = 10000f;
        public const float MaxCoordinateMm = 100000f;
        public const float MinPointSpacingMm = 10f;
        public const float MinAreaMm2 = 10000f;
        public const float MinObjectDimensionMm = 1f;
        public const float MaxObjectDimensionMm = 20000f;
        public const float MaxDiameterMm = 2000f;
        public const float GeometryEpsilon = 0.001f;
    }

    /// <summary>
    /// Точка контура помещения в плане (X, Z). Y не хранится: пол находится на Y = 0,
    /// потолок — на Y = RoomGeometryData.HeightMm. Id точки уникален внутри помещения
    /// и используется как идентификатор стены, начинающейся в этой точке.
    /// </summary>
    [Serializable]
    public class RoomPoint
    {
        public int Id;
        public float X;
        public float Z;
        public MeasurementSource Source = MeasurementSource.ManualMeasurement;
        public float Confidence = 1f;
        public bool Confirmed = true;

        /// <summary>Исходное AR-измерение в координатах AR-сессии (метры), если точка снята через AR.</summary>
        public bool HasRawSessionMeasurement;
        public Vector3 RawSessionPositionMeters;

        /// <summary>Id преобразования сессии (RelocalizationRecord), по которому получены координаты помещения.</summary>
        public string RelocalizationId = "";

        public RoomPoint Clone()
        {
            return (RoomPoint)MemberwiseClone();
        }
    }

    /// <summary>Геометрия помещения: высота и упорядоченный контур пола (XZ, мм).</summary>
    [Serializable]
    public class RoomGeometryData
    {
        /// <summary>Высота помещения от пола до потолка. 0 — не задана.</summary>
        public float HeightMm;
        public MeasurementSource HeightSource = MeasurementSource.ManualMeasurement;
        public float HeightConfidence = 1f;
        public bool HeightConfirmed;

        /// <summary>Следующий свободный Id точки (монотонно растёт, не переиспользуется).</summary>
        public int NextPointId = 1;

        /// <summary>Углы помещения в порядке обхода. Замкнутость подразумевается.</summary>
        public List<RoomPoint> Points = new List<RoomPoint>();

        /// <summary>Постоянная система координат помещения (не зависит от AR-сессии).</summary>
        public RoomCoordinateFrame CoordinateSystem;

        /// <summary>Контрольные точки помещения в постоянных координатах (мм) для восстановления привязки AR.</summary>
        public List<RoomControlPoint> ControlPoints = new List<RoomControlPoint>();

        /// <summary>История преобразований Session Coordinates → Room Coordinates (включая отклонённые попытки).</summary>
        public List<RoomRelocalizationRecord> RelocalizationHistory = new List<RoomRelocalizationRecord>();

        public bool HasHeight
        {
            get { return HeightMm >= RoomLimits.MinHeightMm - 0.001f; }
        }

        public RoomPoint FindPoint(int id)
        {
            for (int i = 0; i < Points.Count; i++)
            {
                if (Points[i].Id == id) return Points[i];
            }
            return null;
        }

        public int IndexOfPoint(int id)
        {
            for (int i = 0; i < Points.Count; i++)
            {
                if (Points[i].Id == id) return i;
            }
            return -1;
        }

        public RoomGeometryData Clone()
        {
            var copy = new RoomGeometryData
            {
                HeightMm = HeightMm,
                HeightSource = HeightSource,
                HeightConfidence = HeightConfidence,
                HeightConfirmed = HeightConfirmed,
                NextPointId = NextPointId,
                Points = new List<RoomPoint>(Points.Count),
                CoordinateSystem = CoordinateSystem != null ? CoordinateSystem.Clone() : null,
                ControlPoints = new List<RoomControlPoint>(),
                RelocalizationHistory = new List<RoomRelocalizationRecord>()
            };
            for (int i = 0; i < Points.Count; i++) copy.Points.Add(Points[i].Clone());
            if (ControlPoints != null)
            {
                for (int i = 0; i < ControlPoints.Count; i++)
                {
                    if (ControlPoints[i] != null) copy.ControlPoints.Add(ControlPoints[i].Clone());
                }
            }
            if (RelocalizationHistory != null)
            {
                for (int i = 0; i < RelocalizationHistory.Count; i++)
                {
                    if (RelocalizationHistory[i] != null) copy.RelocalizationHistory.Add(RelocalizationHistory[i].Clone());
                }
            }
            return copy;
        }
    }

    /// <summary>
    /// Привязка объекта к стене. Для привязанного объекта координаты X/Z вычисляются
    /// из стены (WallId + OffsetAlongWallMm) и глубины объекта, а Y равен ElevationMm.
    /// </summary>
    [Serializable]
    public class WallAttachment
    {
        public bool Attached;

        /// <summary>Id стены = Id точки, с которой стена начинается. -1 — не привязан.</summary>
        public int WallId = -1;

        /// <summary>Расстояние вдоль стены от её начала до проекции центра объекта, мм.</summary>
        public float OffsetAlongWallMm;

        /// <summary>Высота центра объекта над уровнем пола, мм.</summary>
        public float ElevationMm;

        public WallAttachment Clone()
        {
            return (WallAttachment)MemberwiseClone();
        }
    }

    /// <summary>Коммуникация или препятствие. Все размеры и координаты — в миллиметрах.</summary>
    [Serializable]
    public class RoomObjectData
    {
        public string Id;
        public string Name = "";
        public ObjectType Type;

        /// <summary>Центр габаритного параллелепипеда в системе координат помещения (мм).</summary>
        public Vector3 PositionMm;

        public float WidthMm;
        public float HeightMm;
        public float DepthMm;

        /// <summary>Диаметр для труб; 0 — не применимо.</summary>
        public float DiameterMm;

        /// <summary>Вычисляемое поле: минимальный горизонтальный зазор до стены, мм.</summary>
        public float DistanceToNearestWallMm;

        /// <summary>Вычисляемое поле: Id ближайшей стены или -1.</summary>
        public int NearestWallId = -1;

        public WallAttachment Attachment = new WallAttachment();

        /// <summary>Относительный путь к фотографии внутри папки проекта ("photos/xxx.jpg").</summary>
        public string PhotoFile;

        public string Comment = "";

        /// <summary>Подтверждены ли размеры пользователем (рулеткой/контрольным замером).</summary>
        public bool DimensionsConfirmed;

        public MeasurementSource SizeSource = MeasurementSource.ManualMeasurement;
        public float SizeConfidence = 1f;

        public DateTime CreatedAtUtc;
        public DateTime UpdatedAtUtc;

        public RoomObjectData Clone()
        {
            var copy = (RoomObjectData)MemberwiseClone();
            copy.Attachment = Attachment != null ? Attachment.Clone() : new WallAttachment();
            return copy;
        }
    }

    /// <summary>Корневая модель проекта FurnitureOS.</summary>
    [Serializable]
    public class ProjectData
    {
        public string Id;
        public string Name = "";
        public string Comment = "";
        public ProjectStatus Status = ProjectStatus.Draft;
        public DateTime CreatedAtUtc;
        public DateTime UpdatedAtUtc;

        /// <summary>Единица измерения проекта. Всегда "mm".</summary>
        public string Units = "mm";

        public RoomGeometryData Room = new RoomGeometryData();
        public List<RoomObjectData> Objects = new List<RoomObjectData>();

        public RoomObjectData FindObject(string id)
        {
            for (int i = 0; i < Objects.Count; i++)
            {
                if (Objects[i].Id == id) return Objects[i];
            }
            return null;
        }
    }

    /// <summary>Краткие сведения о проекте для списка «Мои проекты».</summary>
    public class ProjectSummary
    {
        public string Id;
        public string Name;
        public ProjectStatus Status;
        public DateTime CreatedAtUtc;
        public DateTime UpdatedAtUtc;
        public int PointCount;
        public int ObjectCount;
        public int PhotoCount;
    }
}
