using System;
using System.Collections.Generic;
using UnityEngine;
using FurnitureOS.Geometry;
using FurnitureOS.Projects;

namespace FurnitureOS.Objects
{
    /// <summary>
    /// Управление коммуникациями и препятствиями проекта: создание по каталогу,
    /// редактирование, привязка к стенам, пересчёт зависимых полей.
    /// </summary>
    public class ObjectManager
    {
        private readonly ObjectCatalog catalog;

        public ObjectManager(ObjectCatalog catalog)
        {
            this.catalog = catalog != null ? catalog : ObjectCatalog.CreateDefault();
        }

        public ObjectCatalog Catalog
        {
            get { return catalog; }
        }

        public ObjectTypeDefinition GetDefinition(ObjectType type)
        {
            return catalog.Find(type);
        }

        /// <summary>
        /// Создаёт объект с параметрами по умолчанию. Объект ещё не добавлен в проект —
        /// для добавления используйте AddDefaultObject или AddObject.
        /// При наличии стен объект по умолчанию привязывается к середине первой стены.
        /// </summary>
        public RoomObjectData CreateDefaultObject(ProjectData project, ObjectType type)
        {
            ObjectTypeDefinition def = GetDefinition(type);
            DateTime now = DateTime.UtcNow;
            var obj = new RoomObjectData
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = def.DisplayName,
                Type = type,
                WidthMm = def.DefaultWidthMm,
                HeightMm = def.DefaultHeightMm,
                DepthMm = def.DefaultDepthMm,
                DiameterMm = def.IsPipe ? Mathf.Max(def.DefaultDiameterMm, 1f) : 0f,
                PhotoFile = null,
                Comment = "",
                DimensionsConfirmed = false,
                SizeSource = MeasurementSource.ManualMeasurement,
                SizeConfidence = 1f,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Attachment = new WallAttachment()
            };
            if (def.IsPipe)
            {
                NormalizePipe(obj);
            }

            List<RoomWall> walls = RoomGeometryMath.BuildWalls(project.Room);
            // Объект по умолчанию не должен быть выше помещения (например, колонна в комнате 2500 мм).
            if (project.Room.HasHeight && obj.HeightMm > project.Room.HeightMm)
            {
                obj.HeightMm = project.Room.HeightMm;
            }
            float elevation = Mathf.Max(0f, def.DefaultBottomMm + obj.HeightMm * 0.5f);

            if (def.DefaultWallAttached && walls.Count > 0)
            {
                RoomWall wall = walls[0];
                obj.Attachment.Attached = true;
                obj.Attachment.WallId = wall.Id;
                obj.Attachment.OffsetAlongWallMm = wall.LengthMm * 0.5f;
                obj.Attachment.ElevationMm = ClampElevation(project.Room, obj, elevation);
                ObjectAttachmentMath.ApplyAttachment(obj, project.Room);
            }
            else
            {
                Vector2 centerXZ = walls.Count > 0 || project.Room.Points.Count > 0
                    ? RoomGeometryMath.Centroid(project.Room.Points)
                    : new Vector2(0f, 0f);
                obj.Attachment.Attached = false;
                obj.Attachment.WallId = -1;
                obj.Attachment.ElevationMm = ClampElevation(project.Room, obj, elevation);
                obj.PositionMm = new Vector3(centerXZ.x, obj.Attachment.ElevationMm, centerXZ.y);
            }

            UpdateNearestWall(project, obj);
            return obj;
        }

        /// <summary>Создаёт объект по умолчанию, добавляет его в проект и возвращает результат.</summary>
        public bool AddDefaultObject(ProjectData project, ObjectType type, out RoomObjectData added, out string error)
        {
            added = null;
            RoomObjectData obj = CreateDefaultObject(project, type);
            if (!AddObject(project, obj, out error)) return false;
            added = obj;
            return true;
        }

        /// <summary>Добавляет объект в проект. Id и даты назначаются автоматически при необходимости.</summary>
        public bool AddObject(ProjectData project, RoomObjectData obj, out string error)
        {
            error = null;
            if (project == null || obj == null)
            {
                error = "Нет данных объекта.";
                return false;
            }
            if (string.IsNullOrEmpty(obj.Id)) obj.Id = Guid.NewGuid().ToString("N");
            if (project.FindObject(obj.Id) != null)
            {
                error = "Объект с таким идентификатором уже существует.";
                return false;
            }

            DateTime now = DateTime.UtcNow;
            if (obj.CreatedAtUtc == default(DateTime)) obj.CreatedAtUtc = now;
            obj.UpdatedAtUtc = now;

            var candidate = obj.Clone();
            if (!PrepareForSave(project, candidate, out error)) return false;

            project.Objects.Add(candidate);
            // Синхронизируем переданный объект с сохранённым кандидатом (Id, PositionMm и т.д.).
            CopyObject(candidate, obj);
            return true;
        }

        /// <summary>Обновляет существующий объект (по Id). Изменения применяются только после успешной проверки.</summary>
        public bool UpdateObject(ProjectData project, RoomObjectData updated, out string error)
        {
            error = null;
            if (project == null || updated == null)
            {
                error = "Нет данных объекта.";
                return false;
            }
            int index = -1;
            for (int i = 0; i < project.Objects.Count; i++)
            {
                if (project.Objects[i].Id == updated.Id)
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
            {
                error = "Объект не найден.";
                return false;
            }

            var candidate = updated.Clone();
            candidate.CreatedAtUtc = project.Objects[index].CreatedAtUtc;
            candidate.UpdatedAtUtc = DateTime.UtcNow;
            if (!PrepareForSave(project, candidate, out error)) return false;

            CopyObject(candidate, project.Objects[index]);
            CopyObject(candidate, updated);
            return true;
        }

        public bool RemoveObject(ProjectData project, string objectId)
        {
            if (project == null) return false;
            for (int i = 0; i < project.Objects.Count; i++)
            {
                if (project.Objects[i].Id == objectId)
                {
                    project.Objects.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        public RoomObjectData GetObject(ProjectData project, string objectId)
        {
            return project != null ? project.FindObject(objectId) : null;
        }

        /// <summary>Привязывает объект к стене, сохраняя текущее положение (проекция на стену).</summary>
        public bool TryAttach(RoomObjectData obj, RoomGeometryData room, int wallId, out string error)
        {
            return ObjectAttachmentMath.TryAttachPreservingPosition(obj, room, wallId, out error);
        }

        /// <summary>Отвязывает объект от стены, сохраняя его координаты.</summary>
        public void Detach(RoomObjectData obj)
        {
            ObjectAttachmentMath.DetachKeepingPosition(obj);
        }

        /// <summary>Ближайшая к точке стена (для переключения привязки).</summary>
        public static RoomWall FindNearestWall(RoomGeometryData room, Vector2 xz)
        {
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);
            RoomWall best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < walls.Count; i++)
            {
                Vector2 closest;
                float d = RoomGeometryMath.PointToSegmentDistance(xz, walls[i].Start, walls[i].End, out closest);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = walls[i];
                }
            }
            return best;
        }

        /// <summary>
        /// Пересчитывает позиции привязанных объектов и расстояния до стен после любого
        /// изменения геометрии помещения (перемещение/удаление точек, новая комната).
        /// </summary>
        public void RefreshDerived(ProjectData project)
        {
            if (project == null) return;
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(project.Room);
            for (int i = 0; i < project.Objects.Count; i++)
            {
                RoomObjectData obj = project.Objects[i];
                if (obj.Attachment == null) obj.Attachment = new WallAttachment();

                if (obj.Attachment.Attached)
                {
                    RoomWall wall = RoomGeometryMath.FindWall(walls, obj.Attachment.WallId);
                    if (wall != null)
                    {
                        // Стена могла укоротиться — не даём объекту «уехать» за её пределы.
                        obj.Attachment.OffsetAlongWallMm = Mathf.Clamp(obj.Attachment.OffsetAlongWallMm, 0f, wall.LengthMm);
                        ObjectAttachmentMath.ApplyAttachment(obj, project.Room);
                    }
                    else
                    {
                        ReattachToNearestWall(project.Room, obj, walls);
                    }
                }

                UpdateNearestWall(project.Room, obj, walls);
            }
        }

        /// <summary>Пересчитывает только расстояние до ближайшей стены и NearestWallId.</summary>
        public void RefreshDistances(ProjectData project)
        {
            if (project == null) return;
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(project.Room);
            for (int i = 0; i < project.Objects.Count; i++)
            {
                UpdateNearestWall(project.Room, project.Objects[i], walls);
            }
        }

        /// <summary>Мягкие предупреждения по размещению конкретного объекта.</summary>
        public void CollectWarnings(ProjectData project, RoomObjectData obj, List<string> warnings)
        {
            FurnitureOS.Measurements.MeasurementService.CollectObjectWarnings(project, obj, warnings);
        }

        private static void UpdateNearestWall(ProjectData project, RoomObjectData obj)
        {
            UpdateNearestWall(project.Room, obj, RoomGeometryMath.BuildWalls(project.Room));
        }

        private static void UpdateNearestWall(RoomGeometryData room, RoomObjectData obj, List<RoomWall> walls)
        {
            float distance;
            int wallId;
            ObjectAttachmentMath.ComputeNearestWall(room, obj, walls, out distance, out wallId);
            obj.DistanceToNearestWallMm = distance;
            obj.NearestWallId = wallId;
        }

        /// <summary>
        /// Стена, к которой был привязан объект, исчезла (например, удалена её начальная точка).
        /// Привязываем объект к ближайшей существующей стене, сохраняя высоту и смещение вдоль неё;
        /// если стен нет — объект становится свободным.
        /// </summary>
        private static void ReattachToNearestWall(RoomGeometryData room, RoomObjectData obj, List<RoomWall> walls)
        {
            if (walls == null || walls.Count == 0)
            {
                ObjectAttachmentMath.DetachKeepingPosition(obj);
                return;
            }

            Vector2 center = new Vector2(obj.PositionMm.x, obj.PositionMm.z);
            RoomWall nearest = null;
            float nearestCenterDistance = float.MaxValue;
            float nearestOffset = 0f;
            for (int i = 0; i < walls.Count; i++)
            {
                float offset = ObjectAttachmentMath.ProjectOffsetOnWall(walls[i], center);
                float clamped = Mathf.Clamp(offset, 0f, walls[i].LengthMm);
                float d = Vector2.Distance(center, RoomGeometryMath.WallPoint(walls[i], clamped));
                if (d < nearestCenterDistance)
                {
                    nearestCenterDistance = d;
                    nearest = walls[i];
                    nearestOffset = clamped;
                }
            }

            if (nearest == null)
            {
                ObjectAttachmentMath.DetachKeepingPosition(obj);
                return;
            }

            obj.Attachment.Attached = true;
            obj.Attachment.WallId = nearest.Id;
            obj.Attachment.OffsetAlongWallMm = nearestOffset;
            obj.Attachment.ElevationMm = obj.PositionMm.y;
            ObjectAttachmentMath.ApplyAttachment(obj, room);
        }

        /// <summary>Нормализация и проверка объекта перед сохранением в проект.</summary>
        private bool PrepareForSave(ProjectData project, RoomObjectData obj, out string error)
        {
            error = null;
            if (obj.Attachment == null) obj.Attachment = new WallAttachment();
            if (obj.PhotoFile != null && obj.PhotoFile.Trim().Length == 0) obj.PhotoFile = null;
            obj.Name = (obj.Name ?? "").Trim();
            obj.Comment = obj.Comment ?? "";

            ObjectTypeDefinition def = GetDefinition(obj.Type);
            if (obj.Name.Length == 0)
            {
                error = "Укажите название объекта.";
                return false;
            }
            if (obj.Name.Length > 80)
            {
                error = "Название объекта слишком длинное (максимум 80 символов).";
                return false;
            }

            obj.SizeSource = MeasurementSource.ManualMeasurement;
            obj.SizeConfidence = 1f;

            if (def.IsPipe)
            {
                if (!IsFinitePositive(obj.DiameterMm) || obj.DiameterMm > RoomLimits.MaxDiameterMm)
                {
                    error = "Диаметр трубы должен быть от 1 до " + RoomLimits.MaxDiameterMm.ToString("0") + " мм.";
                    return false;
                }
                if (!IsFinitePositive(obj.WidthMm) || !IsFinitePositive(obj.HeightMm) ||
                    obj.WidthMm > RoomLimits.MaxObjectDimensionMm || obj.HeightMm > RoomLimits.MaxObjectDimensionMm)
                {
                    error = "Длина трубы должна быть от 1 до " + RoomLimits.MaxObjectDimensionMm.ToString("0") + " мм.";
                    return false;
                }
                NormalizePipe(obj);
            }
            else
            {
                if (!ValidateDimension(obj.WidthMm, "Ширина", out error)) return false;
                if (!ValidateDimension(obj.HeightMm, "Высота", out error)) return false;
                if (!ValidateDimension(obj.DepthMm, "Глубина", out error)) return false;
                obj.DiameterMm = 0f;
            }

            if (!RoomGeometryMath.IsFinite(obj.PositionMm.x) || !RoomGeometryMath.IsFinite(obj.PositionMm.y) ||
                !RoomGeometryMath.IsFinite(obj.PositionMm.z) ||
                Mathf.Abs(obj.PositionMm.x) > RoomLimits.MaxCoordinateMm ||
                Mathf.Abs(obj.PositionMm.z) > RoomLimits.MaxCoordinateMm)
            {
                error = "Координаты объекта вне допустимого диапазона.";
                return false;
            }

            if (obj.Attachment.Attached)
            {
                if (!RoomGeometryMath.IsFinite(obj.Attachment.OffsetAlongWallMm) ||
                    !RoomGeometryMath.IsFinite(obj.Attachment.ElevationMm))
                {
                    error = "Некорректные параметры привязки к стене.";
                    return false;
                }
                RoomWall wall = RoomGeometryMath.FindWall(project.Room, obj.Attachment.WallId);
                if (wall == null)
                {
                    error = "Стена для привязки не найдена. Выберите другую стену или свободное размещение.";
                    return false;
                }
                if (obj.Attachment.OffsetAlongWallMm < -0.001f || obj.Attachment.OffsetAlongWallMm > wall.LengthMm + 0.001f)
                {
                    error = "Отступ от угла стены должен быть от 0 до " + FurnitureOS.Measurements.MeasurementService.FormatMm(wall.LengthMm) + ".";
                    return false;
                }
                obj.Attachment.OffsetAlongWallMm = Mathf.Clamp(obj.Attachment.OffsetAlongWallMm, 0f, wall.LengthMm);
                ObjectAttachmentMath.ApplyAttachment(obj, project.Room);
            }
            else
            {
                obj.Attachment.Attached = false;
                obj.Attachment.WallId = -1;
                obj.Attachment.OffsetAlongWallMm = 0f;
                obj.Attachment.ElevationMm = obj.PositionMm.y;
            }

            float bottom = obj.PositionMm.y - obj.HeightMm * 0.5f;
            float top = obj.PositionMm.y + obj.HeightMm * 0.5f;
            if (bottom < -0.5f)
            {
                error = "Объект опущен ниже уровня пола (низ на " +
                        FurnitureOS.Measurements.MeasurementService.FormatMm(bottom) + ").";
                return false;
            }
            if (project.Room.HasHeight && top > project.Room.HeightMm + 0.5f)
            {
                error = "Объект выходит за пределы высоты помещения (" +
                        FurnitureOS.Measurements.MeasurementService.FormatMm(project.Room.HeightMm) + ").";
                return false;
            }

            UpdateNearestWall(project, obj);
            return true;
        }

        /// <summary>
        /// Приводит размеры трубы к каноническому виду:
        /// вертикальная (Height >= Width): Width = Depth = Diameter, длина = Height;
        /// горизонтальная (Width > Height): Height = Depth = Diameter, длина = Width.
        /// </summary>
        public static void NormalizePipe(RoomObjectData obj)
        {
            bool horizontal = obj.WidthMm > obj.HeightMm;
            if (horizontal)
            {
                obj.HeightMm = obj.DiameterMm;
                obj.DepthMm = obj.DiameterMm;
            }
            else
            {
                obj.WidthMm = obj.DiameterMm;
                obj.DepthMm = obj.DiameterMm;
            }
        }

        private static float ClampElevation(RoomGeometryData room, RoomObjectData obj, float elevation)
        {
            float half = obj.HeightMm * 0.5f;
            if (elevation < half) elevation = half;
            if (room != null && room.HasHeight && elevation + half > room.HeightMm)
            {
                elevation = Mathf.Max(half, room.HeightMm - half);
            }
            return elevation;
        }

        private static bool ValidateDimension(float value, string label, out string error)
        {
            error = null;
            if (!IsFinitePositive(value) || value > RoomLimits.MaxObjectDimensionMm)
            {
                error = label + " должна быть от 1 до " + RoomLimits.MaxObjectDimensionMm.ToString("0") + " мм.";
                return false;
            }
            return true;
        }

        private static bool IsFinitePositive(float value)
        {
            return RoomGeometryMath.IsFinite(value) && value > 0f;
        }

        /// <summary>Копирует все поля объекта (кроме идентификатора) из source в target.</summary>
        public static void CopyObject(RoomObjectData source, RoomObjectData target)
        {
            target.Id = source.Id;
            target.Name = source.Name;
            target.Type = source.Type;
            target.PositionMm = source.PositionMm;
            target.WidthMm = source.WidthMm;
            target.HeightMm = source.HeightMm;
            target.DepthMm = source.DepthMm;
            target.DiameterMm = source.DiameterMm;
            target.DistanceToNearestWallMm = source.DistanceToNearestWallMm;
            target.NearestWallId = source.NearestWallId;
            target.Attachment = source.Attachment != null ? source.Attachment.Clone() : new WallAttachment();
            target.PhotoFile = source.PhotoFile;
            target.Comment = source.Comment;
            target.DimensionsConfirmed = source.DimensionsConfirmed;
            target.SizeSource = source.SizeSource;
            target.SizeConfidence = source.SizeConfidence;
            target.CreatedAtUtc = source.CreatedAtUtc;
            target.UpdatedAtUtc = source.UpdatedAtUtc;
        }
    }
}
