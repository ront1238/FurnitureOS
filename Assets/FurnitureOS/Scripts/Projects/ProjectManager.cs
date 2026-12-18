using System;
using System.Collections.Generic;
using UnityEngine;
using FurnitureOS.Export;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Storage;

namespace FurnitureOS.Projects
{
    /// <summary>
    /// Центральный сервис работы с проектом: создание, открытие, автосохранение после
    /// каждого изменения, контроль статуса и делегирование операций геометрии/объектам.
    /// </summary>
    public class ProjectManager
    {
        private readonly ProjectRepository repository;
        private readonly ObjectManager objects;
        private readonly RoomBuilder roomBuilder = new RoomBuilder();

        public ProjectManager(ProjectRepository repository, ObjectManager objects)
        {
            this.repository = repository ?? throw new ArgumentNullException("repository");
            this.objects = objects ?? throw new ArgumentNullException("objects");
        }

        public ProjectRepository Repository { get { return repository; } }
        public ObjectManager Objects { get { return objects; } }
        public RoomBuilder RoomBuilder { get { return roomBuilder; } }
        public ProjectData Current { get; private set; }
        public bool HasOpenProject { get { return Current != null; } }
        public string LastSaveError { get; private set; }
        public DateTime? LastSavedUtc { get; private set; }

        /// <summary>Проект изменён и попытка сохранения выполнена (успешно или нет).</summary>
        public event Action<ProjectData> ProjectChanged;
        public event Action<ProjectData> ProjectOpened;
        public event Action ProjectClosed;
        public event Action<string> SaveFailed;

        // ---------- Создание / открытие / сохранение ----------

        public bool CreateProject(string name, float heightMm, string comment, out string error)
        {
            error = null;
            name = (name ?? "").Trim();
            if (name.Length == 0)
            {
                error = "Введите название проекта.";
                return false;
            }
            if (name.Length > 200)
            {
                error = "Название проекта слишком длинное (максимум 200 символов).";
                return false;
            }
            if (!RoomGeometryMath.IsFinite(heightMm) || heightMm < 0f)
            {
                error = "Некорректная высота помещения.";
                return false;
            }
            if (heightMm > 0.0001f && (heightMm < RoomLimits.MinHeightMm || heightMm > RoomLimits.MaxHeightMm))
            {
                error = "Высота помещения должна быть от " + RoomLimits.MinHeightMm.ToString("0") +
                        " до " + RoomLimits.MaxHeightMm.ToString("0") + " мм (или оставьте поле пустым).";
                return false;
            }

            DateTime now = DateTime.UtcNow;
            bool hasHeight = heightMm > 0.0001f;
            var project = new ProjectData
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Comment = (comment ?? "").Trim(),
                Status = ProjectStatus.Draft,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                Units = "mm",
                Room = new RoomGeometryData
                {
                    HeightMm = hasHeight ? heightMm : 0f,
                    HeightSource = MeasurementSource.ManualMeasurement,
                    HeightConfidence = hasHeight ? 1f : 0f,
                    HeightConfirmed = hasHeight,
                    NextPointId = 1,
                    CoordinateSystem = RoomCoordinateRules.CreateFrame(now),
                    ControlPoints = new List<RoomControlPoint>(),
                    RelocalizationHistory = new List<RoomRelocalizationRecord>()
                },
                Objects = new List<RoomObjectData>()
            };

            try
            {
                repository.Save(project);
            }
            catch (Exception e)
            {
                error = "Не удалось сохранить проект: " + e.Message;
                return false;
            }

            Current = project;
            LastSaveError = null;
            LastSavedUtc = now;
            if (ProjectOpened != null) ProjectOpened(Current);
            return true;
        }

        public bool OpenProject(string id, out string error)
        {
            error = null;
            if (!repository.Exists(id))
            {
                error = "Проект не найден.";
                return false;
            }
            ProjectData project;
            try
            {
                project = repository.Load(id);
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }

            // Id каталога — главный: файл мог быть восстановлен из резервной копии.
            project.Id = id;
            // Миграция старых проектов без явной системы координат: координаты не меняются,
            // создаётся постоянная система координат и контрольные точки по углам контура.
            RoomCoordinateFrame frame = RoomCoordinateRules.EnsureFrame(project);
            if (!frame.OriginEstablished && RoomCoordinateRules.HasExistingGeometry(project))
            {
                RoomCoordinateRules.EstablishOrigin(project, RoomCoordinateRules.OriginSourceLegacy);
            }
            if (frame.OriginEstablished) RoomCoordinateRules.EnsureControlPointsForContour(project);
            objects.RefreshDerived(project);
            RefreshStatus(false);
            Current = project;
            LastSaveError = null;
            LastSavedUtc = project.UpdatedAtUtc;
            if (ProjectOpened != null) ProjectOpened(Current);
            return true;
        }

        public void CloseProject()
        {
            if (Current == null) return;
            SaveQuietly();
            Current = null;
            if (ProjectClosed != null) ProjectClosed();
        }

        /// <summary>Сохраняет текущий проект. Возвращает false и текст ошибки при сбое записи.</summary>
        public bool Save(out string error)
        {
            error = null;
            if (Current == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            Current.UpdatedAtUtc = DateTime.UtcNow;
            try
            {
                repository.Save(Current);
                LastSaveError = null;
                LastSavedUtc = Current.UpdatedAtUtc;
                return true;
            }
            catch (Exception e)
            {
                LastSaveError = "Не удалось сохранить проект: " + e.Message;
                error = LastSaveError;
                Debug.LogError("FurnitureOS: " + LastSaveError);
                if (SaveFailed != null) SaveFailed(LastSaveError);
                return false;
            }
        }

        /// <summary>Сохранение без выбрасывания ошибки наружу (для паузы/закрытия приложения).</summary>
        public void SaveQuietly()
        {
            string error;
            Save(out error);
        }

        public bool DeleteProject(string id, out string error)
        {
            error = null;
            if (!ProjectRepository.IsValidProjectId(id))
            {
                error = "Некорректный идентификатор проекта.";
                return false;
            }
            try
            {
                if (Current != null && Current.Id == id)
                {
                    Current = null;
                    if (ProjectClosed != null) ProjectClosed();
                }
                repository.Delete(id);
                return true;
            }
            catch (Exception e)
            {
                error = "Не удалось удалить проект: " + e.Message;
                return false;
            }
        }

        // ---------- Операции с геометрией ----------

        public bool TryAddPoint(float x, float z, MeasurementSource source, float confidence, bool confirmed,
            out RoomPoint added, out string error)
        {
            added = null;
            if (!RequireProject(out error)) return false;
            if (!roomBuilder.AddPoint(Current, x, z, source, confidence, confirmed, out added, out error)) return false;
            EnsureFrameForNewGeometry(source);
            RoomCoordinateRules.UpsertControlPointForRoomPoint(Current.Room, added, Current.Room.Points.Count - 1);
            AfterMutation(true);
            return true;
        }

        /// <summary>
        /// Добавляет AR-точку, уже преобразованную в постоянные координаты помещения (мм),
        /// сохраняя исходное измерение сессии (метры) и Id преобразования.
        /// </summary>
        public bool TryAddArPoint(float x, float z, float confidence, Vector3 rawSessionMeters,
            string relocalizationId, out RoomPoint added, out string error)
        {
            added = null;
            if (!RequireProject(out error)) return false;
            if (!roomBuilder.AddPoint(Current, x, z, MeasurementSource.ARMeasurement, confidence, false, out added, out error))
            {
                return false;
            }
            added.HasRawSessionMeasurement = true;
            added.RawSessionPositionMeters = rawSessionMeters;
            added.RelocalizationId = relocalizationId ?? "";
            EnsureFrameForNewGeometry(MeasurementSource.ARMeasurement);
            RoomCoordinateRules.UpsertControlPointForRoomPoint(Current.Room, added, Current.Room.Points.Count - 1);
            AfterMutation(true);
            return true;
        }

        public bool TryMovePoint(int pointId, float x, float z, out string error)
        {
            if (!RequireProject(out error)) return false;
            if (!roomBuilder.MovePoint(Current, pointId, x, z, out error)) return false;
            // Явная правка пользователя: синхронизируем связанную контрольную точку с новыми координатами.
            RoomCoordinateRules.UpdateControlPointForRoomPoint(Current.Room, Current.Room.FindPoint(pointId));
            AfterMutation(true);
            return true;
        }

        public bool ConfirmPoint(int pointId)
        {
            string error;
            if (!RequireProject(out error)) return false;
            if (!roomBuilder.ConfirmPoint(Current, pointId)) return false;
            AfterMutation(false);
            return true;
        }

        public bool TryRemovePoint(int pointId, out string error)
        {
            if (!RequireProject(out error)) return false;
            if (!roomBuilder.RemovePoint(Current, pointId, out error)) return false;
            RoomCoordinateRules.RemoveControlPointForRoomPoint(Current.Room, pointId);
            AfterMutation(true);
            return true;
        }

        public bool TrySetHeight(float heightMm, MeasurementSource source, float confidence, bool confirmed,
            out string error)
        {
            if (!RequireProject(out error)) return false;
            if (!roomBuilder.SetHeight(Current, heightMm, source, confidence, confirmed, out error)) return false;
            AfterMutation(true);
            return true;
        }

        public bool TryCreateRectangle(float widthMm, float depthMm, out string error)
        {
            if (!RequireProject(out error)) return false;
            if (!roomBuilder.CreateRectangle(Current, widthMm, depthMm, out error)) return false;
            EnsureFrameForNewGeometry(MeasurementSource.ManualMeasurement);
            // Контур заменён пользователем — контрольные точки старого контура заменяем новыми.
            RoomCoordinateRules.ClearLinkedControlPoints(Current.Room);
            RoomCoordinateRules.EnsureControlPointsForContour(Current);
            AfterMutation(true);
            return true;
        }

        public bool TryClearRoom(out string error)
        {
            if (!RequireProject(out error)) return false;
            roomBuilder.ClearPoints(Current);
            RoomCoordinateRules.ClearLinkedControlPoints(Current.Room);
            AfterMutation(true);
            return true;
        }

        /// <summary>
        /// Сохраняет историю восстановления привязки AR-сессии, не изменяя геометрию,
        /// объекты и статус подтверждения измерений.
        /// </summary>
        public bool TryCommitRelocalization(out string error)
        {
            if (!RequireProject(out error)) return false;
            AfterMutation(false);
            error = null;
            return true;
        }

        // ---------- Операции с объектами ----------

        public bool TryAddObject(ObjectType type, out RoomObjectData added, out string error)
        {
            added = null;
            if (!RequireProject(out error)) return false;
            RoomObjectData created;
            if (!objects.AddDefaultObject(Current, type, out created, out error)) return false;
            AfterMutation(true);
            added = Current.FindObject(created.Id);
            return true;
        }

        public bool TryUpdateObject(RoomObjectData updated, out string error)
        {
            if (!RequireProject(out error)) return false;
            if (!objects.UpdateObject(Current, updated, out error)) return false;
            AfterMutation(true);
            return true;
        }

        public bool TryRemoveObject(string objectId, out string error)
        {
            if (!RequireProject(out error)) return false;
            if (!objects.RemoveObject(Current, objectId))
            {
                error = "Объект не найден.";
                return false;
            }
            AfterMutation(true);
            return true;
        }

        // ---------- Статус и проверка ----------

        public RoomValidationResult ValidateRoom()
        {
            return Current != null ? RoomGeometryMath.Validate(Current.Room) : new RoomValidationResult();
        }

        /// <summary>Проверяет, можно ли отметить проект проверенным (нет предупреждений).</summary>
        public bool CanMarkVerified(out string reason)
        {
            reason = null;
            if (Current == null)
            {
                reason = "Проект не открыт.";
                return false;
            }
            RoomValidationResult roomCheck = RoomGeometryMath.Validate(Current.Room);
            if (!roomCheck.IsReady)
            {
                reason = roomCheck.Errors.Count > 0 ? roomCheck.Errors[0] : "Геометрия помещения не завершена.";
                return false;
            }
            List<CheckItem> checks = MeasurementService.EvaluateChecks(Current);
            int warnings = 0;
            for (int i = 0; i < checks.Count; i++)
            {
                if (checks[i].Severity == CheckSeverity.Warning) warnings++;
            }
            if (warnings > 0)
            {
                reason = "Осталось замечаний: " + warnings + ". Подтвердите все измерения и устраните замечания.";
                return false;
            }
            return true;
        }

        /// <summary>Пользователь подтвердил, что проверил помещение. Статус «Проверен».</summary>
        public bool TryMarkVerified(out string error)
        {
            if (!RequireProject(out error)) return false;
            if (!CanMarkVerified(out error)) return false;
            Current.Status = ProjectStatus.Verified;
            Current.UpdatedAtUtc = DateTime.UtcNow;
            SaveQuietly();
            if (ProjectChanged != null) ProjectChanged(Current);
            return true;
        }

        /// <summary>Снять статус «Проверен» (вернуть «Измерен»/«Черновик»).</summary>
        public void ClearVerified()
        {
            if (Current == null || Current.Status != ProjectStatus.Verified) return;
            RefreshStatus(true);
            SaveQuietly();
            if (ProjectChanged != null) ProjectChanged(Current);
        }

        // ---------- Внутреннее ----------

        private void EnsureFrameForNewGeometry(MeasurementSource source)
        {
            RoomCoordinateFrame frame = RoomCoordinateRules.EnsureFrame(Current);
            if (frame.OriginEstablished) return;
            RoomCoordinateRules.EstablishOrigin(Current,
                source == MeasurementSource.ARMeasurement
                    ? RoomCoordinateRules.OriginSourceAr
                    : RoomCoordinateRules.OriginSourceManual);
        }

        private bool RequireProject(out string error)
        {
            if (Current == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            error = null;
            return true;
        }

        /// <summary>
        /// Вызывается после любого успешного изменения. Пересчитывает привязки объектов,
        /// при необходимости понижает статус «Проверен», сохраняет проект и уведомляет UI.
        /// </summary>
        private void AfterMutation(bool downgradeVerified)
        {
            if (Current == null) return;
            objects.RefreshDerived(Current);
            RefreshStatus(downgradeVerified);
            Current.UpdatedAtUtc = DateTime.UtcNow;
            SaveQuietly();
            if (ProjectChanged != null) ProjectChanged(Current);
        }

        private void RefreshStatus(bool downgradeVerified)
        {
            if (Current == null) return;
            RoomValidationResult validation = RoomGeometryMath.Validate(Current.Room);
            if (Current.Status == ProjectStatus.Verified)
            {
                if (downgradeVerified) Current.Status = validation.IsReady ? ProjectStatus.Measured : ProjectStatus.Draft;
                else if (!validation.IsReady) Current.Status = ProjectStatus.Draft;
            }
            else if (Current.Status == ProjectStatus.Draft && validation.IsReady)
            {
                Current.Status = ProjectStatus.Measured;
            }
            else if (Current.Status == ProjectStatus.Measured && !validation.IsReady)
            {
                Current.Status = ProjectStatus.Draft;
            }
        }
    }
}
