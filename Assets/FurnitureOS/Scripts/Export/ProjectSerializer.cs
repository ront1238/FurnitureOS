using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;
using UnityEngine;
using FurnitureOS.Geometry;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.Export
{
    /// <summary>
    /// Сериализация и разбор собственного формата FurnitureOS JSON (схема v1).
    /// Формат: camelCase, перечисления строками, даты ISO 8601 UTC, все размеры в мм.
    /// При разборе выполняется полная проверка данных; ошибки сообщаются через ProjectFormatException.
    /// </summary>
    public static class ProjectSerializer
    {
        public const string FormatName = "furnitureos-project";
        public const int CurrentSchemaVersion = 1;
        public const string UnitsMm = "mm";

        private static readonly JsonSerializerSettings Settings = CreateSettings();

        private static JsonSerializerSettings CreateSettings()
        {
            var settings = new JsonSerializerSettings
            {
                Formatting = Formatting.Indented,
                Culture = CultureInfo.InvariantCulture,
                DateFormatHandling = DateFormatHandling.IsoDateFormat,
                DateTimeZoneHandling = DateTimeZoneHandling.Utc,
                DateParseHandling = DateParseHandling.DateTime,
                NullValueHandling = NullValueHandling.Include,
                MissingMemberHandling = MissingMemberHandling.Ignore,
                ContractResolver = new CamelCasePropertyNamesContractResolver()
            };
            var enumConverter = new StringEnumConverter(new EnumCamelNamingStrategy(), false);
            settings.Converters.Add(enumConverter);
            return settings;
        }

        /// <summary>
        /// camelCase для имён перечислений с аббревиатурами: ARMeasurement → arMeasurement,
        /// AIEstimation → aiEstimation, ManualMeasurement → manualMeasurement.
        /// </summary>
        private sealed class EnumCamelNamingStrategy : CamelCaseNamingStrategy
        {
            protected override string ResolvePropertyName(string name)
            {
                if (string.IsNullOrEmpty(name)) return name;
                int i = 0;
                while (i < name.Length && char.IsUpper(name[i])) i++;
                if (i >= 2)
                {
                    int lowerCount = i == name.Length ? i : i - 1;
                    return name.Substring(0, lowerCount).ToLowerInvariant() + name.Substring(lowerCount);
                }
                return base.ResolvePropertyName(name);
            }
        }

        /// <summary>
        /// Сериализует проект. Если передан словарь photos (ключ — относительный путь PhotoFile),
        /// фотографии встраиваются в файл в base64. Для локального хранения передаётся null.
        /// </summary>
        public static string Serialize(ProjectData project, IReadOnlyDictionary<string, byte[]> photos = null)
        {
            if (project == null) throw new ArgumentNullException("project");

            var dto = new ProjectFileDto
            {
                Format = FormatName,
                SchemaVersion = CurrentSchemaVersion,
                Units = UnitsMm,
                ExportedAtUtc = DateTime.UtcNow,
                Project = ToDto(project),
                Photos = new List<PhotoDto>()
            };

            if (photos != null)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < project.Objects.Count; i++)
                {
                    string file = NormalizePhotoReference(project.Objects[i].PhotoFile);
                    if (string.IsNullOrEmpty(file) || !seen.Add(file)) continue;
                    byte[] bytes;
                    if (photos.TryGetValue(file, out bytes) && bytes != null && bytes.Length > 0)
                    {
                        dto.Photos.Add(new PhotoDto
                        {
                            File = file,
                            MimeType = GuessMimeType(file),
                            DataBase64 = Convert.ToBase64String(bytes)
                        });
                    }
                }
            }

            return JsonConvert.SerializeObject(dto, Settings);
        }

        /// <summary>Разбирает и проверяет JSON проекта. Встроенные фотографии декодируются в память.</summary>
        public static ProjectImportResult Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0)
            {
                throw new ProjectFormatException("Файл пуст.");
            }

            ProjectFileDto dto;
            try
            {
                dto = JsonConvert.DeserializeObject<ProjectFileDto>(json, Settings);
            }
            catch (JsonSerializationException e)
            {
                throw new ProjectFormatException("Файл содержит некорректные значения: " + e.Message, e);
            }
            catch (JsonException e)
            {
                throw new ProjectFormatException("Файл не является корректным JSON проекта FurnitureOS: " + e.Message, e);
            }
            catch (FormatException e)
            {
                throw new ProjectFormatException("Файл содержит данные в неверном формате: " + e.Message, e);
            }

            if (dto == null) throw new ProjectFormatException("Файл не содержит данных проекта.");

            if (!string.Equals(dto.Format, FormatName, StringComparison.Ordinal))
            {
                throw new ProjectFormatException("Файл не является проектом FurnitureOS (неизвестный формат).");
            }
            if (dto.SchemaVersion < 1 || dto.SchemaVersion > CurrentSchemaVersion)
            {
                throw new ProjectFormatException("Версия формата " + dto.SchemaVersion +
                                                  " не поддерживается этой версией приложения (поддерживается до " +
                                                  CurrentSchemaVersion + ").");
            }
            if (!string.Equals(dto.Units, UnitsMm, StringComparison.OrdinalIgnoreCase))
            {
                throw new ProjectFormatException("Поддерживаются только проекты в миллиметрах (units = \"mm\").");
            }
            if (dto.Project == null) throw new ProjectFormatException("Файл не содержит данных проекта.");

            var result = new ProjectImportResult();
            DateTime now = DateTime.UtcNow;
            result.Project = MapProject(dto.Project, result.Warnings, now);
            MapPhotos(dto.Photos, result);
            return result;
        }

        private static DateTime NormalizeUtc(DateTime value, DateTime fallback, string fieldName, List<string> warnings)
        {
            if (value == default(DateTime))
            {
                if (warnings != null) warnings.Add("Поле " + fieldName + " отсутствует — установлена текущая дата.");
                return fallback;
            }
            if (value.Kind == DateTimeKind.Local) return value.ToUniversalTime();
            if (value.Kind == DateTimeKind.Unspecified) return DateTime.SpecifyKind(value, DateTimeKind.Utc);
            return value;
        }

        private static T ParseEnum<T>(string value, string fieldName) where T : struct
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ProjectFormatException("Не указано значение поля " + fieldName + ".");
            }
            T parsed;
            if (!Enum.TryParse(value, true, out parsed) || !Enum.IsDefined(typeof(T), parsed))
            {
                throw new ProjectFormatException("Недопустимое значение поля " + fieldName + ": \"" + value + "\".");
            }
            return parsed;
        }

        private static ProjectData MapProject(ProjectDto dto, List<string> warnings, DateTime now)
        {
            var project = new ProjectData();

            if (string.IsNullOrEmpty(dto.Id) || dto.Id.Length > 64)
            {
                throw new ProjectFormatException("Не указан или слишком длинный идентификатор проекта.");
            }
            project.Id = dto.Id;

            string name = (dto.Name ?? "").Trim();
            if (name.Length == 0) throw new ProjectFormatException("Не указано название проекта.");
            if (name.Length > 200) throw new ProjectFormatException("Название проекта слишком длинное (максимум 200 символов).");
            project.Name = name;
            project.Comment = dto.Comment ?? "";

            ProjectStatus status;
            if (string.IsNullOrEmpty(dto.Status))
            {
                status = ProjectStatus.Draft;
            }
            else
            {
                status = ParseEnum<ProjectStatus>(dto.Status, "status");
            }

            project.CreatedAtUtc = NormalizeUtc(dto.CreatedAtUtc, now, "createdAtUtc", warnings);
            project.UpdatedAtUtc = NormalizeUtc(dto.UpdatedAtUtc, project.CreatedAtUtc, "updatedAtUtc", warnings);
            if (project.UpdatedAtUtc < project.CreatedAtUtc) project.UpdatedAtUtc = project.CreatedAtUtc;
            project.Units = UnitsMm;
            // Статус Verified без корректной геометрии невозможен — понижаем до Measured/Draft.
            bool hadCoordinateSystem = dto.Room != null && dto.Room.CoordinateSystem != null;
            project.Room = MapRoom(dto.Room, warnings, now, project.CreatedAtUtc);
            project.Status = status;

            if (dto.Objects != null)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < dto.Objects.Count; i++)
                {
                    RoomObjectData obj = MapObject(dto.Objects[i], i, project.Room, warnings, now);
                    if (!ids.Add(obj.Id))
                    {
                        throw new ProjectFormatException("Объект №" + (i + 1) + ": повторяющийся идентификатор объекта.");
                    }
                    project.Objects.Add(obj);
                }
            }

            // Обратная совместимость: в старых файлах нет системы координат и контрольных точек.
            // Создаём их при миграции, не изменяя ни одной координаты существующих данных.
            RoomCoordinateFrame frame = RoomCoordinateRules.EnsureFrame(project);
            if (!frame.OriginEstablished && RoomCoordinateRules.HasExistingGeometry(project))
            {
                RoomCoordinateRules.EstablishOrigin(project, RoomCoordinateRules.OriginSourceLegacy);
            }
            if (!hadCoordinateSystem && warnings != null)
            {
                warnings.Add("Координатная система помещения отсутствовала в файле — создана при миграции, координаты не изменены.");
            }

            RoomValidationResult validation = RoomGeometryMath.Validate(project.Room);
            if (project.Status == ProjectStatus.Verified && !validation.IsReady) project.Status = ProjectStatus.Measured;
            if (project.Status == ProjectStatus.Measured && !validation.IsReady) project.Status = ProjectStatus.Draft;
            if (project.Status == ProjectStatus.Draft && validation.IsReady) project.Status = ProjectStatus.Measured;

            // Приводим производные поля к актуальному состоянию геометрии.
            RefreshObjects(project);
            return project;
        }

        private static RoomGeometryData MapRoom(RoomDto dto, List<string> warnings, DateTime now, DateTime projectCreatedAt)
        {
            if (dto == null) throw new ProjectFormatException("В файле отсутствует геометрия помещения.");
            var room = new RoomGeometryData();

            if (!IsFinite(dto.HeightMm)) throw new ProjectFormatException("Некорректная высота помещения.");
            if (Mathf.Abs(dto.HeightMm) > 0.0001f &&
                (dto.HeightMm < RoomLimits.MinHeightMm || dto.HeightMm > RoomLimits.MaxHeightMm))
            {
                throw new ProjectFormatException("Высота помещения " + dto.HeightMm.ToString("0.##", CultureInfo.InvariantCulture) +
                                                  " мм вне допустимого диапазона " + RoomLimits.MinHeightMm.ToString("0") +
                                                  "–" + RoomLimits.MaxHeightMm.ToString("0") + " мм.");
            }
            room.HeightMm = Mathf.Abs(dto.HeightMm) <= 0.0001f ? 0f : dto.HeightMm;
            room.HeightSource = ParseEnum<MeasurementSource>(dto.HeightSource, "room.heightSource");
            if (!IsFinite(dto.HeightConfidence) || dto.HeightConfidence < 0f || dto.HeightConfidence > 1f)
            {
                throw new ProjectFormatException("Некорректная достоверность высоты помещения.");
            }
            room.HeightConfidence = dto.HeightConfidence;
            room.HeightConfirmed = dto.HeightConfirmed && room.HasHeight;

            int maxId = 0;
            var ids = new HashSet<int>();
            if (dto.Points != null)
            {
                for (int i = 0; i < dto.Points.Count; i++)
                {
                    PointDto pd = dto.Points[i];
                    if (pd == null) throw new ProjectFormatException("Точка №" + (i + 1) + ": пустая запись.");
                    if (pd.Id <= 0) throw new ProjectFormatException("Точка №" + (i + 1) + ": некорректный идентификатор.");
                    if (!ids.Add(pd.Id)) throw new ProjectFormatException("Точка №" + (i + 1) + ": повторяющийся идентификатор точки.");
                    if (!IsFinite(pd.X) || !IsFinite(pd.Z) ||
                        Mathf.Abs(pd.X) > RoomLimits.MaxCoordinateMm || Mathf.Abs(pd.Z) > RoomLimits.MaxCoordinateMm)
                    {
                        throw new ProjectFormatException("Точка №" + (i + 1) + ": координаты вне допустимого диапазона.");
                    }
                    MeasurementSource source = ParseEnum<MeasurementSource>(pd.Source, "points[" + i + "].source");
                    if (!IsFinite(pd.Confidence) || pd.Confidence < 0f || pd.Confidence > 1f)
                    {
                        throw new ProjectFormatException("Точка №" + (i + 1) + ": некорректная достоверность.");
                    }
                    string relocalizationId = pd.RelocalizationId ?? "";
                    if (relocalizationId.Length > 64)
                    {
                        throw new ProjectFormatException("Точка №" + (i + 1) + ": слишком длинный идентификатор преобразования.");
                    }
                    if (pd.HasRawSessionMeasurement &&
                        (!IsFinite(pd.RawSessionX) || !IsFinite(pd.RawSessionY) || !IsFinite(pd.RawSessionZ)))
                    {
                        throw new ProjectFormatException("Точка №" + (i + 1) + ": некорректные исходные координаты AR-сессии.");
                    }
                    room.Points.Add(new RoomPoint
                    {
                        Id = pd.Id,
                        X = pd.X,
                        Z = pd.Z,
                        Source = source,
                        Confidence = pd.Confidence,
                        Confirmed = pd.Confirmed,
                        HasRawSessionMeasurement = pd.HasRawSessionMeasurement,
                        RawSessionPositionMeters = pd.HasRawSessionMeasurement
                            ? new Vector3(pd.RawSessionX, pd.RawSessionY, pd.RawSessionZ)
                            : Vector3.zero,
                        RelocalizationId = relocalizationId
                    });
                    if (pd.Id > maxId) maxId = pd.Id;
                }
            }

            if (room.Points.Count >= 3)
            {
                string error;
                if (!RoomGeometryMath.IsSimplePolygon(room.Points, out error))
                {
                    throw new ProjectFormatException("Геометрия помещения некорректна: " + error);
                }
            }

            room.NextPointId = Mathf.Max(dto.NextPointId, maxId + 1);
            if (room.NextPointId < 1) room.NextPointId = 1;

            MapControlPoints(dto.ControlPoints, room, warnings, now);
            MapRelocalizationHistory(dto.RelocalizationHistory, room, warnings, now);
            if (dto.CoordinateSystem != null)
            {
                room.CoordinateSystem = MapCoordinateSystem(dto.CoordinateSystem, warnings, projectCreatedAt);
            }
            return room;
        }

        private static RoomCoordinateFrame MapCoordinateSystem(CoordinateSystemDto dto, List<string> warnings, DateTime fallbackCreated)
        {
            if (string.IsNullOrEmpty(dto.Id) || dto.Id.Length > 64)
            {
                throw new ProjectFormatException("Координатная система помещения: некорректный идентификатор.");
            }
            if (!string.IsNullOrEmpty(dto.Units) && !string.Equals(dto.Units, UnitsMm, StringComparison.OrdinalIgnoreCase))
            {
                throw new ProjectFormatException("Координатная система помещения должна быть в миллиметрах (units = \"mm\").");
            }
            string convention = string.IsNullOrEmpty(dto.Convention) ? RoomCoordinateRules.DefaultConvention : dto.Convention;
            if (convention.Length > 64) throw new ProjectFormatException("Координатная система помещения: слишком длинное описание осей.");
            var frame = new RoomCoordinateFrame
            {
                Id = dto.Id,
                Units = UnitsMm,
                Convention = convention,
                OriginEstablished = dto.OriginEstablished,
                OriginSource = dto.OriginSource ?? "",
                CreatedAtUtc = NormalizeUtc(dto.CreatedAtUtc, fallbackCreated, "room.coordinateSystem.createdAtUtc", warnings),
                EstablishedAtUtc = dto.OriginEstablished
                    ? NormalizeUtc(dto.EstablishedAtUtc, fallbackCreated, "room.coordinateSystem.establishedAtUtc", warnings)
                    : default(DateTime),
                Revision = dto.Revision < 1 ? 1 : dto.Revision
            };
            if (frame.OriginSource.Length > 64) throw new ProjectFormatException("Координатная система помещения: некорректный источник начала координат.");
            return frame;
        }

        private static void MapControlPoints(List<ControlPointDto> dtos, RoomGeometryData room, List<string> warnings, DateTime now)
        {
            if (dtos == null) return;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < dtos.Count; i++)
            {
                ControlPointDto cd = dtos[i];
                if (cd == null) throw new ProjectFormatException("Контрольная точка №" + (i + 1) + ": пустая запись.");
                if (string.IsNullOrEmpty(cd.Id) || cd.Id.Length > 64)
                {
                    throw new ProjectFormatException("Контрольная точка №" + (i + 1) + ": некорректный идентификатор.");
                }
                if (!ids.Add(cd.Id))
                {
                    throw new ProjectFormatException("Контрольная точка №" + (i + 1) + ": повторяющийся идентификатор.");
                }
                if (!IsFinite(cd.X) || !IsFinite(cd.Y) || !IsFinite(cd.Z) ||
                    Mathf.Abs(cd.X) > RoomLimits.MaxCoordinateMm || Mathf.Abs(cd.Y) > RoomLimits.MaxCoordinateMm ||
                    Mathf.Abs(cd.Z) > RoomLimits.MaxCoordinateMm)
                {
                    throw new ProjectFormatException("Контрольная точка №" + (i + 1) + ": координаты вне допустимого диапазона.");
                }
                if (cd.RoomPointId < 0) throw new ProjectFormatException("Контрольная точка №" + (i + 1) + ": некорректная ссылка на точку контура.");
                string label = cd.Label ?? "";
                if (label.Length > 120) label = label.Substring(0, 120);
                MeasurementSource source = string.IsNullOrEmpty(cd.Source)
                    ? MeasurementSource.ARMeasurement
                    : ParseEnum<MeasurementSource>(cd.Source, "controlPoints[" + i + "].source");
                room.ControlPoints.Add(new RoomControlPoint
                {
                    Id = cd.Id,
                    Label = label,
                    X = cd.X,
                    Y = cd.Y,
                    Z = cd.Z,
                    RoomPointId = cd.RoomPointId,
                    Source = source,
                    CreatedAtUtc = NormalizeUtc(cd.CreatedAtUtc, now, "controlPoints[" + i + "].createdAtUtc", warnings)
                });
            }
        }

        private static void MapRelocalizationHistory(List<RelocalizationRecordDto> dtos, RoomGeometryData room, List<string> warnings, DateTime now)
        {
            if (dtos == null) return;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < dtos.Count; i++)
            {
                RelocalizationRecordDto rd = dtos[i];
                if (rd == null) throw new ProjectFormatException("История привязки №" + (i + 1) + ": пустая запись.");
                if (string.IsNullOrEmpty(rd.Id) || rd.Id.Length > 64)
                {
                    throw new ProjectFormatException("История привязки №" + (i + 1) + ": некорректный идентификатор.");
                }
                if (!ids.Add(rd.Id))
                {
                    throw new ProjectFormatException("История привязки №" + (i + 1) + ": повторяющийся идентификатор.");
                }
                if (!IsFinite(rd.RmsErrorMm) || rd.RmsErrorMm < 0f || !IsFinite(rd.MaxErrorMm) || rd.MaxErrorMm < 0f ||
                    !IsFinite(rd.RotationYDegrees) ||
                    !IsFinite(rd.TranslationXMm) || !IsFinite(rd.TranslationYMm) || !IsFinite(rd.TranslationZMm) ||
                    Mathf.Abs(rd.TranslationXMm) > 10000000f || Mathf.Abs(rd.TranslationYMm) > 10000000f ||
                    Mathf.Abs(rd.TranslationZMm) > 10000000f || rd.ControlPointCount < 0 || rd.ControlPointCount > 10000)
                {
                    throw new ProjectFormatException("История привязки №" + (i + 1) + ": некорректные значения преобразования.");
                }
                var record = new RoomRelocalizationRecord
                {
                    Id = rd.Id,
                    Kind = string.IsNullOrEmpty(rd.Kind) ? "relocalization" : rd.Kind,
                    PerformedAtUtc = NormalizeUtc(rd.PerformedAtUtc, now, "relocalizationHistory[" + i + "].performedAtUtc", warnings),
                    SessionId = rd.SessionId ?? "",
                    Platform = rd.Platform ?? "",
                    Accepted = rd.Accepted,
                    RejectionReason = rd.RejectionReason ?? "",
                    ControlPointCount = rd.ControlPointCount,
                    RmsErrorMm = rd.RmsErrorMm,
                    MaxErrorMm = rd.MaxErrorMm,
                    RotationYDegrees = rd.RotationYDegrees,
                    TranslationMm = new Vector3(rd.TranslationXMm, rd.TranslationYMm, rd.TranslationZMm)
                };
                if (record.Kind.Length > 32 || record.SessionId.Length > 64 || record.Platform.Length > 64 || record.RejectionReason.Length > 64)
                {
                    throw new ProjectFormatException("История привязки №" + (i + 1) + ": слишком длинные служебные поля.");
                }
                if (rd.ControlPointIds != null)
                {
                    for (int j = 0; j < rd.ControlPointIds.Count; j++)
                    {
                        string cid = rd.ControlPointIds[j] ?? "";
                        if (cid.Length > 64) throw new ProjectFormatException("История привязки №" + (i + 1) + ": некорректный идентификатор контрольной точки.");
                        record.ControlPointIds.Add(cid);
                    }
                }
                if (rd.ResidualsMm != null)
                {
                    for (int j = 0; j < rd.ResidualsMm.Count; j++)
                    {
                        if (!IsFinite(rd.ResidualsMm[j]) || rd.ResidualsMm[j] < 0f)
                        {
                            throw new ProjectFormatException("История привязки №" + (i + 1) + ": некорректная остаточная ошибка.");
                        }
                        record.ResidualsMm.Add(rd.ResidualsMm[j]);
                    }
                }
                if (rd.SessionPositionsMeters != null)
                {
                    for (int j = 0; j < rd.SessionPositionsMeters.Count; j++)
                    {
                        Vec3Dto v = rd.SessionPositionsMeters[j];
                        if (v == null || !IsFinite(v.X) || !IsFinite(v.Y) || !IsFinite(v.Z))
                        {
                            throw new ProjectFormatException("История привязки №" + (i + 1) + ": некорректные исходные измерения сессии.");
                        }
                        record.SessionPositionsMeters.Add(new Vector3(v.X, v.Y, v.Z));
                    }
                }
                room.RelocalizationHistory.Add(record);
                while (room.RelocalizationHistory.Count > RoomCoordinateRules.MaxHistoryRecords) room.RelocalizationHistory.RemoveAt(0);
            }
        }

        private static RoomObjectData MapObject(ObjectDto dto, int index, RoomGeometryData room, List<string> warnings, DateTime now)
        {
            if (dto == null) throw new ProjectFormatException("Объект №" + (index + 1) + ": пустая запись.");
            string prefix = "Объект №" + (index + 1) + ": ";

            if (string.IsNullOrEmpty(dto.Id) || dto.Id.Length > 64)
            {
                throw new ProjectFormatException(prefix + "некорректный идентификатор.");
            }
            string name = (dto.Name ?? "").Trim();
            if (name.Length == 0) throw new ProjectFormatException(prefix + "не указано название.");
            if (name.Length > 80) throw new ProjectFormatException(prefix + "название слишком длинное (максимум 80 символов).");

            ObjectType type = ParseEnum<ObjectType>(dto.Type, "objects[" + index + "].type");
            ObjectTypeDefinition def = ObjectCatalogDefaults.CreateEntry(type);

            var obj = new RoomObjectData
            {
                Id = dto.Id,
                Name = name,
                Type = type,
                Comment = dto.Comment ?? "",
                DimensionsConfirmed = dto.DimensionsConfirmed,
                SizeSource = ParseEnum<MeasurementSource>(dto.SizeSource, "objects[" + index + "].sizeSource"),
                CreatedAtUtc = NormalizeUtc(dto.CreatedAtUtc, now, "objects[" + index + "].createdAtUtc", warnings),
                UpdatedAtUtc = NormalizeUtc(dto.UpdatedAtUtc, now, "objects[" + index + "].updatedAtUtc", warnings)
            };
            if (obj.UpdatedAtUtc < obj.CreatedAtUtc) obj.UpdatedAtUtc = obj.CreatedAtUtc;
            if (!IsFinite(dto.SizeConfidence) || dto.SizeConfidence < 0f || dto.SizeConfidence > 1f)
            {
                throw new ProjectFormatException(prefix + "некорректная достоверность размеров.");
            }
            obj.SizeConfidence = dto.SizeConfidence;

            if (!IsFinite(dto.XMm) || !IsFinite(dto.YMm) || !IsFinite(dto.ZMm) ||
                Mathf.Abs(dto.XMm) > RoomLimits.MaxCoordinateMm || Mathf.Abs(dto.ZMm) > RoomLimits.MaxCoordinateMm ||
                Mathf.Abs(dto.YMm) > RoomLimits.MaxCoordinateMm)
            {
                throw new ProjectFormatException(prefix + "координаты вне допустимого диапазона.");
            }
            obj.PositionMm = new Vector3(dto.XMm, dto.YMm, dto.ZMm);

            if (def.IsPipe)
            {
                if (!IsFinite(dto.DiameterMm) || dto.DiameterMm <= 0f || dto.DiameterMm > RoomLimits.MaxDiameterMm)
                {
                    throw new ProjectFormatException(prefix + "некорректный диаметр трубы.");
                }
                if (!IsFinite(dto.WidthMm) || !IsFinite(dto.HeightMm) || dto.WidthMm <= 0f || dto.HeightMm <= 0f ||
                    dto.WidthMm > RoomLimits.MaxObjectDimensionMm || dto.HeightMm > RoomLimits.MaxObjectDimensionMm)
                {
                    throw new ProjectFormatException(prefix + "некорректная длина трубы.");
                }
                obj.DiameterMm = dto.DiameterMm;
                obj.WidthMm = dto.WidthMm;
                obj.HeightMm = dto.HeightMm;
                obj.DepthMm = dto.DepthMm > 0f && IsFinite(dto.DepthMm) ? dto.DepthMm : dto.DiameterMm;
                ObjectManager.NormalizePipe(obj);
            }
            else
            {
                if (!IsValidDimension(dto.WidthMm) || !IsValidDimension(dto.HeightMm) || !IsValidDimension(dto.DepthMm))
                {
                    throw new ProjectFormatException(prefix + "размеры должны быть положительными числами до " +
                                                      RoomLimits.MaxObjectDimensionMm.ToString("0") + " мм.");
                }
                obj.WidthMm = dto.WidthMm;
                obj.HeightMm = dto.HeightMm;
                obj.DepthMm = dto.DepthMm;
                obj.DiameterMm = 0f;
            }

            // Фотография: нормализуем ссылку, недопустимые пути отбрасываем.
            string photo = NormalizePhotoReference(dto.PhotoFile);
            if (!string.IsNullOrEmpty(dto.PhotoFile) && string.IsNullOrEmpty(photo))
            {
                warnings.Add(prefix + "некорректная ссылка на фотографию отброшена.");
            }
            obj.PhotoFile = photo;

            AttachmentDto ad = dto.Attachment ?? new AttachmentDto();
            obj.Attachment = new WallAttachment
            {
                Attached = ad.Attached,
                WallId = ad.WallId,
                OffsetAlongWallMm = ad.OffsetAlongWallMm,
                ElevationMm = ad.ElevationMm
            };

            if (obj.Attachment.Attached)
            {
                RoomWall wall = RoomGeometryMath.FindWall(room, obj.Attachment.WallId);
                if (wall == null)
                {
                    // Стена отсутствует — объект становится свободным, координаты сохраняются.
                    obj.Attachment.Attached = false;
                    obj.Attachment.WallId = -1;
                    warnings.Add(prefix + "стена привязки не найдена, объект сделан свободным.");
                }
                else
                {
                    if (!IsFinite(obj.Attachment.OffsetAlongWallMm) || !IsFinite(obj.Attachment.ElevationMm))
                    {
                        throw new ProjectFormatException(prefix + "некорректные параметры привязки к стене.");
                    }
                    if (obj.Attachment.OffsetAlongWallMm < -0.001f || obj.Attachment.OffsetAlongWallMm > wall.LengthMm + 0.001f)
                    {
                        throw new ProjectFormatException(prefix + "отступ вдоль стены вне её длины.");
                    }
                    obj.Attachment.OffsetAlongWallMm = Mathf.Clamp(obj.Attachment.OffsetAlongWallMm, 0f, wall.LengthMm);
                    ObjectAttachmentMath.ApplyAttachment(obj, room);
                    obj.Attachment.ElevationMm = obj.PositionMm.y;
                }
            }

            return obj;
        }

        private static void MapPhotos(List<PhotoDto> photos, ProjectImportResult result)
        {
            if (photos == null) return;
            for (int i = 0; i < photos.Count; i++)
            {
                PhotoDto pd = photos[i];
                if (pd == null) continue;
                string file = NormalizePhotoReference(pd.File);
                if (string.IsNullOrEmpty(file))
                {
                    result.Warnings.Add("Фотография №" + (i + 1) + ": недопустимое имя файла, пропущена.");
                    continue;
                }
                if (string.IsNullOrEmpty(pd.DataBase64))
                {
                    result.Warnings.Add("Фотография " + file + ": нет данных, пропущена.");
                    continue;
                }
                try
                {
                    byte[] bytes = Convert.FromBase64String(pd.DataBase64);
                    if (bytes.Length > 0) result.EmbeddedPhotos[file] = bytes;
                }
                catch (FormatException)
                {
                    result.Warnings.Add("Фотография " + file + ": повреждённые данные, пропущена.");
                }
            }
        }

        /// <summary>Нормализует относительную ссылку на фото. Возвращает null для недопустимых путей.</summary>
        public static string NormalizePhotoReference(string file)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string s = file.Replace('\\', '/').Trim();
            while (s.StartsWith("./", StringComparison.Ordinal)) s = s.Substring(2);
            if (s.Length == 0 || s.StartsWith("/", StringComparison.Ordinal) || s.Contains(":")) return null;
            string[] parts = s.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..") return null;
            }
            if (s.Length > 200) return null;
            return s;
        }

        private static void RefreshObjects(ProjectData project)
        {
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(project.Room);
            for (int i = 0; i < project.Objects.Count; i++)
            {
                RoomObjectData obj = project.Objects[i];
                if (obj.Attachment != null && obj.Attachment.Attached)
                {
                    RoomWall wall = RoomGeometryMath.FindWall(walls, obj.Attachment.WallId);
                    if (wall != null)
                    {
                        obj.Attachment.OffsetAlongWallMm = Mathf.Clamp(obj.Attachment.OffsetAlongWallMm, 0f, wall.LengthMm);
                        ObjectAttachmentMath.ApplyAttachment(obj, project.Room);
                    }
                    else
                    {
                        ObjectAttachmentMath.DetachKeepingPosition(obj);
                    }
                }
                float distance;
                int wallId;
                ObjectAttachmentMath.ComputeNearestWall(project.Room, obj, walls, out distance, out wallId);
                obj.DistanceToNearestWallMm = distance;
                obj.NearestWallId = wallId;
                obj.Attachment.ElevationMm = obj.PositionMm.y;
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsValidDimension(float value)
        {
            return IsFinite(value) && value >= RoomLimits.MinObjectDimensionMm && value <= RoomLimits.MaxObjectDimensionMm;
        }

        private static string GuessMimeType(string file)
        {
            string lower = file.ToLowerInvariant();
            if (lower.EndsWith(".png")) return "image/png";
            return "image/jpeg";
        }

        // ---------- Domain -> DTO ----------

        private static ProjectDto ToDto(ProjectData project)
        {
            // Гарантируем наличие постоянной системы координат в JSON (миграция старых проектов при сохранении).
            RoomCoordinateRules.EnsureFrame(project);
            var dto = new ProjectDto
            {
                Id = project.Id,
                Name = project.Name,
                Comment = project.Comment,
                Status = ToCamel(project.Status.ToString()),
                CreatedAtUtc = AsUtc(project.CreatedAtUtc),
                UpdatedAtUtc = AsUtc(project.UpdatedAtUtc),
                Room = ToDto(project.Room),
                Objects = new List<ObjectDto>()
            };
            for (int i = 0; i < project.Objects.Count; i++)
            {
                dto.Objects.Add(ToDto(project.Objects[i]));
            }
            return dto;
        }

        private static RoomDto ToDto(RoomGeometryData room)
        {
            var dto = new RoomDto
            {
                Units = UnitsMm,
                HeightMm = room.HeightMm,
                HeightSource = ToCamel(room.HeightSource.ToString()),
                HeightConfidence = room.HeightConfidence,
                HeightConfirmed = room.HeightConfirmed,
                NextPointId = room.NextPointId,
                Points = new List<PointDto>(),
                Walls = new List<WallDto>(),
                CoordinateSystem = ToDto(room.CoordinateSystem),
                ControlPoints = new List<ControlPointDto>(),
                RelocalizationHistory = new List<RelocalizationRecordDto>()
            };

            for (int i = 0; i < room.Points.Count; i++)
            {
                RoomPoint p = room.Points[i];
                dto.Points.Add(new PointDto
                {
                    Id = p.Id,
                    X = p.X,
                    Z = p.Z,
                    Source = ToCamel(p.Source.ToString()),
                    Confidence = p.Confidence,
                    Confirmed = p.Confirmed,
                    HasRawSessionMeasurement = p.HasRawSessionMeasurement,
                    RawSessionX = p.HasRawSessionMeasurement ? p.RawSessionPositionMeters.x : 0f,
                    RawSessionY = p.HasRawSessionMeasurement ? p.RawSessionPositionMeters.y : 0f,
                    RawSessionZ = p.HasRawSessionMeasurement ? p.RawSessionPositionMeters.z : 0f,
                    RelocalizationId = string.IsNullOrEmpty(p.RelocalizationId) ? null : p.RelocalizationId
                });
            }

            if (room.ControlPoints != null)
            {
                for (int i = 0; i < room.ControlPoints.Count; i++)
                {
                    RoomControlPoint cp = room.ControlPoints[i];
                    if (cp == null) continue;
                    dto.ControlPoints.Add(new ControlPointDto
                    {
                        Id = cp.Id,
                        Label = cp.Label ?? "",
                        X = cp.X,
                        Y = cp.Y,
                        Z = cp.Z,
                        RoomPointId = cp.RoomPointId,
                        Source = ToCamel(cp.Source.ToString()),
                        CreatedAtUtc = AsUtc(cp.CreatedAtUtc)
                    });
                }
            }

            if (room.RelocalizationHistory != null)
            {
                for (int i = 0; i < room.RelocalizationHistory.Count; i++)
                {
                    RoomRelocalizationRecord rec = room.RelocalizationHistory[i];
                    if (rec == null) continue;
                    var rd = new RelocalizationRecordDto
                    {
                        Id = rec.Id,
                        Kind = string.IsNullOrEmpty(rec.Kind) ? "relocalization" : rec.Kind,
                        PerformedAtUtc = AsUtc(rec.PerformedAtUtc),
                        SessionId = rec.SessionId ?? "",
                        Platform = rec.Platform ?? "",
                        Accepted = rec.Accepted,
                        RejectionReason = rec.RejectionReason ?? "",
                        ControlPointCount = rec.ControlPointCount,
                        RmsErrorMm = rec.RmsErrorMm,
                        MaxErrorMm = rec.MaxErrorMm,
                        RotationYDegrees = rec.RotationYDegrees,
                        TranslationXMm = rec.TranslationMm.x,
                        TranslationYMm = rec.TranslationMm.y,
                        TranslationZMm = rec.TranslationMm.z
                    };
                    if (rec.ControlPointIds != null) rd.ControlPointIds.AddRange(rec.ControlPointIds);
                    if (rec.ResidualsMm != null) rd.ResidualsMm.AddRange(rec.ResidualsMm);
                    if (rec.SessionPositionsMeters != null)
                    {
                        for (int j = 0; j < rec.SessionPositionsMeters.Count; j++)
                        {
                            Vector3 v = rec.SessionPositionsMeters[j];
                            rd.SessionPositionsMeters.Add(new Vec3Dto { X = v.x, Y = v.y, Z = v.z });
                        }
                    }
                    dto.RelocalizationHistory.Add(rd);
                }
            }

            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);
            for (int i = 0; i < walls.Count; i++)
            {
                dto.Walls.Add(new WallDto
                {
                    Id = walls[i].Id,
                    Number = walls[i].Index + 1,
                    FromPointId = walls[i].StartPointId,
                    ToPointId = walls[i].EndPointId,
                    LengthMm = walls[i].LengthMm
                });
            }
            dto.PerimeterMm = walls.Count > 0 ? RoomGeometryMath.PerimeterMm(room) : 0f;
            dto.AreaM2 = walls.Count > 0 ? RoomGeometryMath.AreaM2(room) : 0f;
            return dto;
        }

        private static CoordinateSystemDto ToDto(RoomCoordinateFrame frame)
        {
            if (frame == null) return null;
            return new CoordinateSystemDto
            {
                Id = frame.Id,
                Units = string.IsNullOrEmpty(frame.Units) ? UnitsMm : frame.Units,
                Convention = string.IsNullOrEmpty(frame.Convention) ? RoomCoordinateRules.DefaultConvention : frame.Convention,
                OriginEstablished = frame.OriginEstablished,
                OriginSource = frame.OriginSource ?? "",
                CreatedAtUtc = AsUtc(frame.CreatedAtUtc),
                EstablishedAtUtc = frame.OriginEstablished ? AsUtc(frame.EstablishedAtUtc) : default(DateTime),
                Revision = frame.Revision < 1 ? 1 : frame.Revision
            };
        }

        private static ObjectDto ToDto(RoomObjectData obj)
        {
            bool attached = obj.Attachment != null && obj.Attachment.Attached;
            return new ObjectDto
            {
                Id = obj.Id,
                Name = obj.Name,
                Type = ToCamel(obj.Type.ToString()),
                XMm = obj.PositionMm.x,
                YMm = obj.PositionMm.y,
                ZMm = obj.PositionMm.z,
                WidthMm = obj.WidthMm,
                HeightMm = obj.HeightMm,
                DepthMm = obj.DepthMm,
                DiameterMm = obj.DiameterMm,
                DistanceToNearestWallMm = obj.DistanceToNearestWallMm,
                NearestWallId = obj.NearestWallId,
                Attachment = new AttachmentDto
                {
                    Attached = attached,
                    WallId = attached ? obj.Attachment.WallId : -1,
                    OffsetAlongWallMm = attached ? obj.Attachment.OffsetAlongWallMm : 0f,
                    ElevationMm = attached ? obj.Attachment.ElevationMm : obj.PositionMm.y
                },
                PhotoFile = string.IsNullOrEmpty(obj.PhotoFile) ? null : obj.PhotoFile,
                Comment = obj.Comment ?? "",
                DimensionsConfirmed = obj.DimensionsConfirmed,
                SizeSource = ToCamel(obj.SizeSource.ToString()),
                SizeConfidence = obj.SizeConfidence,
                CreatedAtUtc = AsUtc(obj.CreatedAtUtc),
                UpdatedAtUtc = AsUtc(obj.UpdatedAtUtc)
            };
        }

        private static string ToCamel(string enumName)
        {
            if (string.IsNullOrEmpty(enumName)) return enumName;
            // Аббревиатуры: ARMeasurement → arMeasurement, AIEstimation → aiEstimation.
            int upper = 0;
            while (upper < enumName.Length && char.IsUpper(enumName[upper])) upper++;
            if (upper >= 2)
            {
                int lowerCount = upper == enumName.Length ? upper : upper - 1;
                return enumName.Substring(0, lowerCount).ToLowerInvariant() + enumName.Substring(lowerCount);
            }
            return char.ToLowerInvariant(enumName[0]) + enumName.Substring(1);
        }

        private static DateTime AsUtc(DateTime value)
        {
            if (value == default(DateTime)) return DateTime.UtcNow;
            if (value.Kind == DateTimeKind.Utc) return value;
            if (value.Kind == DateTimeKind.Local) return value.ToUniversalTime();
            return DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }
    }
}
