using System;
using UnityEngine;
using FurnitureOS.AR;
using FurnitureOS.Core;
using FurnitureOS.Projects;

namespace FurnitureOS.Scanning
{
    /// <summary>
    /// Логика снятия точек контура в AR: raycast → преобразование Session Coordinates → Room Coordinates
    /// (через RoomRelocalizationService) → проверка геометрии → сохранение. Без установленной
    /// привязки новой AR-сессии к помещению добавление AR-измерений запрещено.
    /// </summary>
    public class RoomScanService
    {
        private readonly AppServices ctx;

        /// <summary>Устаревший помощник (оставлен для совместимости); преобразование теперь в Relocalization.</summary>
        public ArRoomAligner Aligner { get; private set; }

        public RoomRelocalizationService Relocalization { get; private set; }

        public RoomScanService(AppServices context)
        {
            ctx = context ?? throw new ArgumentNullException("context");
            Aligner = new ArRoomAligner();
            Relocalization = context.Relocalization ?? new RoomRelocalizationService();
            context.Relocalization = Relocalization;
        }

        /// <summary>
        /// Начинает новую AR-сессию: сбрасывает привязку и определяет режим —
        /// первое сканирование (помещение пустое) или восстановление привязки (геометрия уже есть).
        /// </summary>
        public void OnArStarted()
        {
            Aligner.Reset();
            ProjectData project = ctx.Projects != null ? ctx.Projects.Current : null;
            if (project == null)
            {
                Relocalization.ResetSession();
                return;
            }
            Relocalization.BeginSession(project, null, Application.platform.ToString());
        }

        /// <summary>
        /// Снимает AR-точку по позиции на экране: raycast по полу → координаты помещения → сохранение.
        /// </summary>
        public bool TryCaptureArPoint(Vector2 screenPoint, out RoomPoint added, out string error)
        {
            added = null;
            error = null;
            if (ctx.Ar == null || !ctx.Ar.IsRunning)
            {
                error = "AR-сканирование не запущено.";
                return false;
            }

            ARRaycastResult hit;
            if (!ctx.Ar.TryRaycast(screenPoint, out hit))
            {
                error = string.IsNullOrEmpty(hit.Error) ? "Плоскость не найдена." : hit.Error;
                return false;
            }
            return TryMapSessionPoint(hit.WorldPositionMeters, hit.Confidence, out added, out error);
        }

        /// <summary>
        /// Преобразует измерение AR-сессии (метры) в постоянные координаты помещения (мм)
        /// и добавляет точку контура. В новом помещении первая точка задаёт начало координат;
        /// в помещении с существующей геометрией требуется восстановленная привязка.
        /// </summary>
        public bool TryMapSessionPoint(Vector3 sessionMeters, float confidence, out RoomPoint added, out string error)
        {
            added = null;
            error = null;
            if (ctx == null || ctx.Projects == null || ctx.Projects.Current == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            ProjectData project = ctx.Projects.Current;
            if (!Relocalization.IsSessionStarted)
            {
                Relocalization.BeginSession(project, null, Application.platform.ToString());
            }
            if (!RoomCoordinateRules.IsFinite(sessionMeters))
            {
                error = "Некорректные координаты AR-сессии.";
                return false;
            }

            if (Relocalization.Mode == RelocalizationSessionMode.FirstScan)
            {
                if (!Relocalization.HasActiveTransform)
                {
                    SessionToRoomTransform transform;
                    string relocalizationId;
                    if (!Relocalization.TryCreateFirstScanProjection(project, sessionMeters, out transform, out relocalizationId, out error))
                    {
                        return false;
                    }
                    Vector3 roomMm = transform.SessionMetersToRoomMm(sessionMeters);
                    if (!ctx.Projects.TryAddArPoint(roomMm.x, roomMm.z, confidence, sessionMeters, relocalizationId, out added, out error))
                    {
                        return false;
                    }
                    Relocalization.CommitFirstScan(project, transform, relocalizationId);
                    string commitError;
                    ctx.Projects.TryCommitRelocalization(out commitError);
                    RefreshArMarkers();
                    return true;
                }
                return TryAddMappedPoint(sessionMeters, confidence, out added, out error);
            }

            if (Relocalization.Mode != RelocalizationSessionMode.Relocalized || !Relocalization.HasActiveTransform)
            {
                error = Relocalization.RequiresRelocalization
                    ? "Привязка AR-сессии к помещению не восстановлена. Укажите не менее " +
                      RoomRelocalizationService.MinControlPoints + " контрольных точек или используйте ручной режим."
                    : "AR-сессия не активна. Начните AR-сканирование заново.";
                return false;
            }
            return TryAddMappedPoint(sessionMeters, confidence, out added, out error);
        }

        private bool TryAddMappedPoint(Vector3 sessionMeters, float confidence, out RoomPoint added, out string error)
        {
            added = null;
            error = null;
            Vector3 roomMm;
            if (!Relocalization.TrySessionToRoomMm(sessionMeters, out roomMm, out error)) return false;
            if (!ctx.Projects.TryAddArPoint(roomMm.x, roomMm.z, confidence, sessionMeters,
                    Relocalization.ActiveTransformId, out added, out error))
            {
                return false;
            }
            RefreshArMarkers();
            return true;
        }

        // ---------- Восстановление привязки: контрольные точки ----------

        /// <summary>Raycast в точке экрана и сохранение измерения для выбранной контрольной точки.</summary>
        public bool TryCaptureRelocalizationSample(Vector2 screenPoint, string controlPointId,
            out RelocalizationSample sample, out string error)
        {
            sample = null;
            error = null;
            if (ctx.Ar == null || !ctx.Ar.IsRunning)
            {
                error = "AR-сканирование не запущено.";
                return false;
            }
            ARRaycastResult hit;
            if (!ctx.Ar.TryRaycast(screenPoint, out hit))
            {
                error = string.IsNullOrEmpty(hit.Error) ? "Плоскость не найдена." : hit.Error;
                return false;
            }
            return TryAddRelocalizationSample(controlPointId, hit.WorldPositionMeters, out sample, out error);
        }

        public bool TryAddRelocalizationSample(string controlPointId, Vector3 sessionMeters,
            out RelocalizationSample sample, out string error)
        {
            sample = null;
            error = null;
            if (ctx == null || ctx.Projects == null || ctx.Projects.Current == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            return Relocalization.AddSample(ctx.Projects.Current, controlPointId, sessionMeters, out sample, out error);
        }

        /// <summary>Проверяет совмещение по выбранным контрольным точкам, сохраняет историю попытки.</summary>
        public bool TryEvaluateRelocalization(out RelocalizationResult result)
        {
            result = null;
            if (ctx == null || ctx.Projects == null || ctx.Projects.Current == null) return false;
            result = Relocalization.Evaluate(ctx.Projects.Current, true);
            string commitError;
            ctx.Projects.TryCommitRelocalization(out commitError);
            if (result.Accepted) RefreshArMarkers();
            return result.Accepted;
        }

        /// <summary>Перестраивает маркеры точек контура в координатах текущей AR-сессии (обратное преобразование).</summary>
        public void RefreshArMarkers()
        {
            if (ctx == null || ctx.Projects == null || ctx.Projects.Current == null || ctx.Ar == null) return;
            ctx.Ar.RefreshMarkers(ctx.Projects.Current.Room.Points, Relocalization.ActiveTransform);
        }
    }
}
