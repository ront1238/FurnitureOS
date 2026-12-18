using System;
using System.Collections.Generic;

namespace FurnitureOS.Export
{
    /// <summary>Корневой объект файла FurnitureOS JSON (схема v1).</summary>
    public class ProjectFileDto
    {
        public string Format;
        public int SchemaVersion;
        public string Units;
        public DateTime ExportedAtUtc;
        public ProjectDto Project;
        public List<PhotoDto> Photos = new List<PhotoDto>();
    }

    public class ProjectDto
    {
        public string Id;
        public string Name;
        public string Comment;
        public string Status;
        public DateTime CreatedAtUtc;
        public DateTime UpdatedAtUtc;
        public RoomDto Room;
        public List<ObjectDto> Objects = new List<ObjectDto>();
    }

    /// <summary>Геометрия помещения. Поле Walls — производная информация для чтения файла.</summary>
    public class RoomDto
    {
        public string Units = "mm";
        public float HeightMm;
        public string HeightSource;
        public float HeightConfidence;
        public bool HeightConfirmed;
        public int NextPointId;
        public float PerimeterMm;
        public float AreaM2;
        public List<PointDto> Points = new List<PointDto>();
        public List<WallDto> Walls = new List<WallDto>();

        /// <summary>Постоянная система координат помещения (необязательное поле для совместимости со старыми файлами).</summary>
        public CoordinateSystemDto CoordinateSystem;
        public List<ControlPointDto> ControlPoints = new List<ControlPointDto>();
        public List<RelocalizationRecordDto> RelocalizationHistory = new List<RelocalizationRecordDto>();
    }

    public class CoordinateSystemDto
    {
        public string Id;
        public string Units = "mm";
        public string Convention = "xRight_yUp_zForward";
        public bool OriginEstablished;
        public string OriginSource = "";
        public DateTime CreatedAtUtc;
        public DateTime EstablishedAtUtc;
        public int Revision = 1;
    }

    public class ControlPointDto
    {
        public string Id;
        public string Label = "";
        public float X;
        public float Y;
        public float Z;
        public int RoomPointId;
        public string Source = "arMeasurement";
        public DateTime CreatedAtUtc;
    }

    public class Vec3Dto
    {
        public float X;
        public float Y;
        public float Z;
    }

    public class RelocalizationRecordDto
    {
        public string Id;
        public string Kind = "relocalization";
        public DateTime PerformedAtUtc;
        public string SessionId = "";
        public string Platform = "";
        public bool Accepted;
        public string RejectionReason = "";
        public int ControlPointCount;
        public float RmsErrorMm;
        public float MaxErrorMm;
        public float RotationYDegrees;
        public float TranslationXMm;
        public float TranslationYMm;
        public float TranslationZMm;
        public List<string> ControlPointIds = new List<string>();
        public List<float> ResidualsMm = new List<float>();
        public List<Vec3Dto> SessionPositionsMeters = new List<Vec3Dto>();
    }

    public class PointDto
    {
        public int Id;
        public float X;
        public float Z;
        public string Source = "manualMeasurement";
        public float Confidence = 1f;
        public bool Confirmed = true;

        /// <summary>Исходное AR-измерение в координатах сессии (метры) и Id преобразования.</summary>
        public bool HasRawSessionMeasurement;
        public float RawSessionX;
        public float RawSessionY;
        public float RawSessionZ;
        public string RelocalizationId;
    }

    public class WallDto
    {
        public int Id;
        public int Number;
        public int FromPointId;
        public int ToPointId;
        public float LengthMm;
    }

    public class ObjectDto
    {
        public string Id;
        public string Name;
        public string Type;
        public float XMm;
        public float YMm;
        public float ZMm;
        public float WidthMm;
        public float HeightMm;
        public float DepthMm;
        public float DiameterMm;
        public float DistanceToNearestWallMm;
        public int NearestWallId = -1;
        public AttachmentDto Attachment = new AttachmentDto();
        public string PhotoFile;
        public string Comment;
        public bool DimensionsConfirmed;
        public string SizeSource = "manualMeasurement";
        public float SizeConfidence = 1f;
        public DateTime CreatedAtUtc;
        public DateTime UpdatedAtUtc;
    }

    public class AttachmentDto
    {
        public bool Attached;
        public int WallId = -1;
        public float OffsetAlongWallMm;
        public float ElevationMm;
    }

    /// <summary>Фотография, встроенная в экспортируемый файл (base64).</summary>
    public class PhotoDto
    {
        public string File;
        public string MimeType;
        public string DataBase64;
    }

    /// <summary>Результат разбора файла: проект, встроенные фотографии и предупреждения.</summary>
    public class ProjectImportResult
    {
        public FurnitureOS.Projects.ProjectData Project;
        public readonly Dictionary<string, byte[]> EmbeddedPhotos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        public readonly List<string> Warnings = new List<string>();
    }
}
