using System;
using System.Collections.Generic;
using UnityEngine;
using FurnitureOS.Projects;

namespace FurnitureOS.AR
{
    /// <summary>Режим текущей AR-сессии по отношению к постоянной системе координат помещения.</summary>
    public enum RelocalizationSessionMode
    {
        None = 0,
        /// <summary>Новое помещение без геометрии: первая точка задаёт начало координат.</summary>
        FirstScan = 1,
        /// <summary>В помещении уже есть геометрия: сначала нужно восстановить привязку новой AR-сессии.</summary>
        NeedsRelocalization = 2,
        /// <summary>Привязка восстановлена, AR-измерения преобразуются в координаты помещения.</summary>
        Relocalized = 3
    }

    public enum RelocalizationRejection
    {
        None = 0,
        SessionNotStarted,
        NotEnoughControlPoints,
        NotEnoughSamples,
        UnknownControlPoint,
        DuplicateControlPoint,
        InvalidCoordinates,
        DegenerateGeometry,
        InconsistentHeight,
        InconsistentDistances,
        ResidualTooLarge,
        TransformInconsistent
    }

    /// <summary>Одно соответствие: контрольная точка помещения и измеренная в новой AR-сессии позиция (метры).</summary>
    public class RelocalizationSample
    {
        public string ControlPointId;
        public Vector3 SessionPositionMeters;

        public RelocalizationSample()
        {
        }

        public RelocalizationSample(string controlPointId, Vector3 sessionPositionMeters)
        {
            ControlPointId = controlPointId;
            SessionPositionMeters = sessionPositionMeters;
        }
    }

    /// <summary>Допуски проверки совмещения. Все линейные величины — в миллиметрах.</summary>
    public class RelocalizationOptions
    {
        public int MinControlPoints = 3;
        public float MinPairDistanceMm = 50f;
        public float DegenerateEigenvalueRatio = 0.002f;
        public float MaxHeightDeviationMm = 150f;
        public float DistanceToleranceMm = 40f;
        public float RelativeDistanceTolerance = 0.03f;
        public float MaxRmsErrorMm = 60f;
        public float MaxPointErrorMm = 120f;
    }

    /// <summary>
    /// Жёсткое преобразование Session Coordinates (метры) → Room Coordinates (мм):
    /// поворот вокруг вертикальной оси Y (AR-сессии ARKit/ARCore выровнены по гравитации,
    /// поэтому крен и тангаж не требуются) и перенос. Масштаб строго равен 1 и не подбирается.
    /// room_m = R_yaw(session_m) + translation_m; room_mm = room_m * 1000.
    /// </summary>
    public struct SessionToRoomTransform
    {
        public const float Scale = 1f;

        public bool IsValid;
        public float RotationYDegrees;
        public Vector3 TranslationMeters;

        public static SessionToRoomTransform FromMeters(float rotationYDegrees, Vector3 translationMeters)
        {
            return new SessionToRoomTransform
            {
                IsValid = true,
                RotationYDegrees = rotationYDegrees,
                TranslationMeters = translationMeters
            };
        }

        public static SessionToRoomTransform FromRecord(RoomRelocalizationRecord record)
        {
            if (record == null) return default(SessionToRoomTransform);
            return FromMeters(record.RotationYDegrees, record.TranslationMm * 0.001f);
        }

        public Vector3 SessionMetersToRoomMeters(Vector3 sessionMeters)
        {
            if (!IsValid) return sessionMeters;
            float rad = RotationYDegrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            // Yaw вокруг Y: (x, z) → (c*x + s*z, -s*x + c*z).
            return new Vector3(
                c * sessionMeters.x + s * sessionMeters.z + TranslationMeters.x,
                sessionMeters.y + TranslationMeters.y,
                -s * sessionMeters.x + c * sessionMeters.z + TranslationMeters.z);
        }

        public Vector3 SessionMetersToRoomMm(Vector3 sessionMeters)
        {
            return SessionMetersToRoomMeters(sessionMeters) * 1000f;
        }

        public Vector3 RoomMetersToSessionMeters(Vector3 roomMeters)
        {
            if (!IsValid) return roomMeters;
            Vector3 shifted = roomMeters - TranslationMeters;
            float rad = RotationYDegrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            // Обратный поворот: (x, z) → (c*x - s*z, s*x + c*z).
            return new Vector3(
                c * shifted.x - s * shifted.z,
                shifted.y,
                s * shifted.x + c * shifted.z);
        }

        public Vector3 RoomMmToSessionMeters(Vector3 roomMm)
        {
            return RoomMetersToSessionMeters(roomMm * 0.001f);
        }
    }

    public class RelocalizationResult
    {
        public bool Accepted;
        public RelocalizationRejection Rejection = RelocalizationRejection.None;
        public string Error;

        public int ControlPointCount;
        public float RmsErrorMm;
        public float MaxErrorMm;
        public string WorstControlPointId;

        public SessionToRoomTransform Transform;
        public RoomRelocalizationRecord Record;

        public List<string> ControlPointIds = new List<string>();
        public List<float> ResidualsMm = new List<float>();
        public List<Vector3> SessionPositionsMeters = new List<Vector3>();

        public bool IsSuccess { get { return Accepted; } }
    }

    /// <summary>
    /// Восстановление пространственной привязки новой AR-сессии к постоянной системе координат
    /// помещения (Session Coordinates → Room Coordinates). Не использует ARKit World Map и
    /// не зависит от платформы: подходит и для ARKit (iOS), и для ARCore (Android).
    /// </summary>
    public class RoomRelocalizationService
    {
        public const int MinControlPoints = 3;

        private readonly List<RelocalizationSample> samples = new List<RelocalizationSample>();

        public RelocalizationOptions Options = new RelocalizationOptions();

        public RelocalizationSessionMode Mode { get; private set; }
        public string SessionId { get; private set; }
        public string Platform { get; private set; }

        public SessionToRoomTransform ActiveTransform { get; private set; }
        public string ActiveTransformId { get; private set; }

        public bool HasActiveTransform { get { return ActiveTransform.IsValid; } }
        public bool IsSessionStarted { get { return Mode != RelocalizationSessionMode.None; } }
        public bool RequiresRelocalization { get { return Mode == RelocalizationSessionMode.NeedsRelocalization; } }
        public bool IsFirstScan { get { return Mode == RelocalizationSessionMode.FirstScan; } }
        public bool IsRelocalized { get { return Mode == RelocalizationSessionMode.Relocalized; } }

        public IReadOnlyList<RelocalizationSample> Samples { get { return samples; } }

        public void ResetSession()
        {
            samples.Clear();
            Mode = RelocalizationSessionMode.None;
            SessionId = null;
            Platform = null;
            ActiveTransform = default(SessionToRoomTransform);
            ActiveTransformId = null;
        }

        /// <summary>
        /// Начинает новую AR-сессию. Если в помещении уже есть геометрия (точки контура,
        /// контрольные точки или объекты), включается режим восстановления привязки.
        /// </summary>
        public void BeginSession(ProjectData project, string sessionId = null, string platform = null)
        {
            if (project == null) throw new ArgumentNullException("project");
            samples.Clear();
            ActiveTransform = default(SessionToRoomTransform);
            ActiveTransformId = null;
            SessionId = string.IsNullOrEmpty(sessionId) ? Guid.NewGuid().ToString("N") : sessionId;
            Platform = platform ?? "";

            RoomCoordinateRules.EnsureFrame(project);
            if (!RoomCoordinateRules.HasExistingGeometry(project))
            {
                Mode = RelocalizationSessionMode.FirstScan;
                return;
            }

            Mode = RelocalizationSessionMode.NeedsRelocalization;
            // Для старых/ручных помещений без контрольных точек создаём их из углов контура.
            RoomCoordinateRules.EnsureControlPointsForContour(project);
        }

        // ---------- Первичное сканирование (новое помещение) ----------

        /// <summary>
        /// Создаёт преобразование для первой AR-точки: её координаты в сессии становятся
        /// началом координат помещения (0, 0). Не изменяет проект до успешного добавления точки.
        /// </summary>
        public bool TryCreateFirstScanProjection(ProjectData project, Vector3 firstSessionPoint,
            out SessionToRoomTransform transform, out string relocalizationId, out string error)
        {
            transform = default(SessionToRoomTransform);
            relocalizationId = null;
            error = null;

            if (project == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            if (Mode != RelocalizationSessionMode.FirstScan)
            {
                error = "Сессия не в режиме нового сканирования.";
                return false;
            }
            if (HasActiveTransform)
            {
                error = "Начало координат уже задано в этой AR-сессии.";
                return false;
            }
            if (RoomCoordinateRules.HasExistingGeometry(project))
            {
                error = "В помещении уже есть геометрия — требуется восстановление привязки.";
                return false;
            }
            if (!RoomCoordinateRules.IsFinite(firstSessionPoint))
            {
                error = "Некорректные координаты AR-сессии.";
                return false;
            }

            // room_m = session_m - firstSessionPoint: первая точка → (0, 0, 0), оси не поворачиваются.
            transform = SessionToRoomTransform.FromMeters(0f, -firstSessionPoint);
            relocalizationId = Guid.NewGuid().ToString("N");
            return true;
        }

        /// <summary>Фиксирует преобразование первичного сканирования и пишет его в историю.</summary>
        public void CommitFirstScan(ProjectData project, SessionToRoomTransform transform, string relocalizationId)
        {
            if (project == null || !transform.IsValid || string.IsNullOrEmpty(relocalizationId)) return;
            ActiveTransform = transform;
            ActiveTransformId = relocalizationId;
            Mode = RelocalizationSessionMode.FirstScan;

            var record = new RoomRelocalizationRecord
            {
                Id = relocalizationId,
                Kind = "firstScan",
                PerformedAtUtc = DateTime.UtcNow,
                SessionId = SessionId ?? "",
                Platform = Platform ?? "",
                Accepted = true,
                RejectionReason = "",
                ControlPointCount = 0,
                RmsErrorMm = 0f,
                MaxErrorMm = 0f,
                RotationYDegrees = transform.RotationYDegrees,
                TranslationMm = transform.TranslationMeters * 1000f
            };
            RoomCoordinateRules.AddHistoryRecord(project.Room, record);
        }

        // ---------- Выбор контрольных точек ----------

        public List<RoomControlPoint> GetControlPoints(ProjectData project)
        {
            if (project == null || project.Room == null) return new List<RoomControlPoint>();
            RoomCoordinateRules.EnsureFrame(project);
            if (project.Room.ControlPoints == null) project.Room.ControlPoints = new List<RoomControlPoint>();
            return project.Room.ControlPoints;
        }

        public bool HasSampleFor(string controlPointId)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                if (string.Equals(samples[i].ControlPointId, controlPointId, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public RelocalizationSample FindSampleFor(string controlPointId)
        {
            for (int i = 0; i < samples.Count; i++)
            {
                if (string.Equals(samples[i].ControlPointId, controlPointId, StringComparison.Ordinal)) return samples[i];
            }
            return null;
        }

        /// <summary>Добавляет измерение выбранной контрольной точки в координатах текущей AR-сессии.</summary>
        public bool AddSample(ProjectData project, string controlPointId, Vector3 sessionPositionMeters,
            out RelocalizationSample sample, out string error)
        {
            sample = null;
            error = null;
            if (project == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            if (Mode != RelocalizationSessionMode.NeedsRelocalization)
            {
                error = "Восстановление привязки сейчас не требуется.";
                return false;
            }
            RoomCoordinateRules.EnsureFrame(project);
            RoomControlPoint cp = RoomCoordinateRules.FindControlPoint(project.Room, controlPointId);
            if (cp == null)
            {
                error = "Контрольная точка не найдена в системе координат помещения.";
                return false;
            }
            if (HasSampleFor(controlPointId))
            {
                error = "Контрольная точка «" + cp.Label + "» уже указана. Выберите другую точку.";
                return false;
            }
            if (!RoomCoordinateRules.IsFinite(sessionPositionMeters))
            {
                error = "Некорректные координаты AR-сессии.";
                return false;
            }
            sample = new RelocalizationSample(controlPointId, sessionPositionMeters);
            samples.Add(sample);
            return true;
        }

        public bool RemoveLastSample()
        {
            if (samples.Count == 0) return false;
            samples.RemoveAt(samples.Count - 1);
            return true;
        }

        public void ClearSamples()
        {
            samples.Clear();
        }

        // ---------- Проверка и вычисление преобразования ----------

        /// <summary>
        /// Проверяет выбранные точки, вычисляет преобразование, при успехе активирует его
        /// и сохраняет запись в истории (включая отклонённые попытки). Старые координаты
        /// помещения и объектов не изменяются.
        /// </summary>
        public RelocalizationResult Evaluate(ProjectData project, bool recordAttempt = true)
        {
            var result = new RelocalizationResult();
            if (project == null)
            {
                result.Error = "Проект не открыт.";
                result.Rejection = RelocalizationRejection.SessionNotStarted;
                return result;
            }
            if (Mode != RelocalizationSessionMode.NeedsRelocalization)
            {
                result.Error = Mode == RelocalizationSessionMode.Relocalized
                    ? "Привязка уже восстановлена."
                    : "Восстановление привязки не запущено.";
                result.Rejection = RelocalizationRejection.SessionNotStarted;
                return result;
            }

            RoomCoordinateRules.EnsureFrame(project);
            RoomCoordinateRules.EnsureControlPointsForContour(project);
            FillResultFields(project, samples, result);
            ComputeTransform(project, samples, Options, result);

            DateTime now = DateTime.UtcNow;
            string recordId = Guid.NewGuid().ToString("N");
            var record = new RoomRelocalizationRecord
            {
                Id = recordId,
                Kind = "relocalization",
                PerformedAtUtc = now,
                SessionId = SessionId ?? "",
                Platform = Platform ?? "",
                Accepted = result.Accepted,
                RejectionReason = result.Accepted ? "" : result.Rejection.ToString(),
                ControlPointCount = samples.Count,
                RmsErrorMm = result.RmsErrorMm,
                MaxErrorMm = result.MaxErrorMm,
                RotationYDegrees = result.Transform.IsValid ? result.Transform.RotationYDegrees : 0f,
                TranslationMm = result.Transform.IsValid ? result.Transform.TranslationMeters * 1000f : Vector3.zero,
                ControlPointIds = new List<string>(result.ControlPointIds),
                ResidualsMm = new List<float>(result.ResidualsMm),
                SessionPositionsMeters = new List<Vector3>(result.SessionPositionsMeters)
            };
            result.Record = record;

            if (result.Accepted)
            {
                ActiveTransform = result.Transform;
                ActiveTransformId = recordId;
                Mode = RelocalizationSessionMode.Relocalized;
            }
            else
            {
                ActiveTransform = default(SessionToRoomTransform);
                ActiveTransformId = null;
            }

            if (recordAttempt) RoomCoordinateRules.AddHistoryRecord(project.Room, record);
            return result;
        }

        /// <summary>Чистая проверка без изменения проекта и состояния сессии (удобно для тестов).</summary>
        public static RelocalizationResult ComputeTransform(ProjectData project,
            IReadOnlyList<RelocalizationSample> inputSamples, RelocalizationOptions options)
        {
            var result = new RelocalizationResult();
            var effectiveOptions = options ?? new RelocalizationOptions();
            FillResultFields(project, inputSamples, result);
            ComputeTransform(project, inputSamples, effectiveOptions, result);
            return result;
        }

        private static void FillResultFields(ProjectData project, IReadOnlyList<RelocalizationSample> inputSamples,
            RelocalizationResult result)
        {
            if (result == null) return;
            result.ControlPointIds.Clear();
            result.ResidualsMm.Clear();
            result.SessionPositionsMeters.Clear();
            if (inputSamples == null) return;
            for (int i = 0; i < inputSamples.Count; i++)
            {
                RelocalizationSample s = inputSamples[i];
                if (s == null)
                {
                    result.ControlPointIds.Add("");
                    result.SessionPositionsMeters.Add(Vector3.zero);
                    continue;
                }
                result.ControlPointIds.Add(s.ControlPointId ?? "");
                result.SessionPositionsMeters.Add(s.SessionPositionMeters);
            }
        }

        private static void ComputeTransform(ProjectData project, IReadOnlyList<RelocalizationSample> inputSamples,
            RelocalizationOptions options, RelocalizationResult result)
        {
            if (result == null) return;
            result.Accepted = false;
            result.Rejection = RelocalizationRejection.None;
            result.Error = null;
            result.RmsErrorMm = 0f;
            result.MaxErrorMm = 0f;
            result.WorstControlPointId = null;
            result.ControlPointCount = inputSamples != null ? inputSamples.Count : 0;

            if (project == null || project.Room == null)
            {
                Reject(result, RelocalizationRejection.SessionNotStarted, "Проект не открыт.");
                return;
            }
            RoomCoordinateRules.EnsureFrame(project);
            if (inputSamples == null || inputSamples.Count < options.MinControlPoints)
            {
                Reject(result, RelocalizationRejection.NotEnoughSamples,
                    "Недостаточно контрольных точек: укажите минимум " + options.MinControlPoints + " точки, сейчас " +
                    (inputSamples != null ? inputSamples.Count : 0) + ".");
                return;
            }
            if (project.Room.ControlPoints.Count < options.MinControlPoints)
            {
                Reject(result, RelocalizationRejection.NotEnoughControlPoints,
                    "В помещении недостаточно контрольных точек для восстановления привязки (нужно минимум " +
                    options.MinControlPoints + "). Используйте ручной режим.");
                return;
            }

            int n = inputSamples.Count;
            var controlPoints = new RoomControlPoint[n];
            var sessionPoints = new Vector3[n];
            var roomPointsMm = new Vector3[n];
            var seenIds = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < n; i++)
            {
                RelocalizationSample s = inputSamples[i];
                if (s == null || string.IsNullOrEmpty(s.ControlPointId))
                {
                    Reject(result, RelocalizationRejection.UnknownControlPoint, "Не указана контрольная точка для измерения №" + (i + 1) + ".");
                    return;
                }
                if (!seenIds.Add(s.ControlPointId))
                {
                    Reject(result, RelocalizationRejection.DuplicateControlPoint,
                        "Контрольная точка указана повторно. Каждая контрольная точка должна быть измерена один раз.");
                    return;
                }
                RoomControlPoint cp = RoomCoordinateRules.FindControlPoint(project.Room, s.ControlPointId);
                if (cp == null)
                {
                    Reject(result, RelocalizationRejection.UnknownControlPoint,
                        "Контрольная точка не найдена в системе координат помещения.");
                    return;
                }
                if (!RoomCoordinateRules.IsFinite(s.SessionPositionMeters) ||
                    !RoomCoordinateRules.IsFinite(new Vector3(cp.X, cp.Y, cp.Z)))
                {
                    Reject(result, RelocalizationRejection.InvalidCoordinates,
                        "Некорректные координаты контрольной точки или AR-измерения.");
                    return;
                }
                controlPoints[i] = cp;
                sessionPoints[i] = s.SessionPositionMeters;
                roomPointsMm[i] = new Vector3(cp.X, cp.Y, cp.Z);
            }

            // 1. Вырожденная геометрия: слишком близкие точки, точки на одной прямой, нулевой разброс.
            if (!CheckDistinctAndNonDegenerate(sessionPoints, options, true, result)) return;
            if (!CheckDistinctAndNonDegenerate(roomPointsMm, options, false, result)) return;

            // 2. Высотная согласованность: все точки должны лежать в одной горизонтальной плоскости
            //    (пол помещения / плоскость пола AR-сессии), иначе поворот вокруг Y некорректен.
            float sessionMinY, sessionMaxY, sessionMeanY;
            float roomMinY, roomMaxY, roomMeanY;
            HeightStats(sessionPoints, true, out sessionMinY, out sessionMaxY, out sessionMeanY);
            HeightStats(roomPointsMm, false, out roomMinY, out roomMaxY, out roomMeanY);
            if (sessionMaxY - sessionMinY > options.MaxHeightDeviationMm ||
                roomMaxY - roomMinY > options.MaxHeightDeviationMm)
            {
                Reject(result, RelocalizationRejection.InconsistentHeight,
                    "Указанные точки не лежат в одной горизонтальной плоскости (разброс по высоте " +
                    Mathf.Max(sessionMaxY - sessionMinY, roomMaxY - roomMinY).ToString("0") +
                    " мм при допуске " + options.MaxHeightDeviationMm.ToString("0") + " мм).");
                return;
            }

            // 3. Согласованность расстояний между соответствующими точками (ловит ошибочную точку и масштаб).
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    float roomDistMm = Vector3.Distance(roomPointsMm[i], roomPointsMm[j]);
                    float sessionDistMm = Vector3.Distance(sessionPoints[i], sessionPoints[j]) * 1000f;
                    float diff = Mathf.Abs(sessionDistMm - roomDistMm);
                    float allowed = options.DistanceToleranceMm + options.RelativeDistanceTolerance * roomDistMm;
                    if (diff > allowed)
                    {
                        result.MaxErrorMm = Mathf.Max(result.MaxErrorMm, diff);
                        Reject(result, RelocalizationRejection.InconsistentDistances,
                            "Расстояния между точками не совпадают: для «" + controlPoints[i].Label + "» и «" +
                            controlPoints[j].Label + "» расхождение " + diff.ToString("0") + " мм (допуск " +
                            allowed.ToString("0") + " мм). Проверьте соответствие контрольных точек.");
                        return;
                    }
                }
            }

            // 4. Жёсткое преобразование: yaw вокруг Y + перенос, масштаб = 1 (не подбирается).
            double csx = 0, csz = 0, crx = 0, crz = 0;
            for (int i = 0; i < n; i++)
            {
                csx += sessionPoints[i].x;
                csz += sessionPoints[i].z;
                crx += roomPointsMm[i].x * 0.001;
                crz += roomPointsMm[i].z * 0.001;
            }
            csx /= n; csz /= n; crx /= n; crz /= n;

            double a = 0, b = 0;
            for (int i = 0; i < n; i++)
            {
                double sx = sessionPoints[i].x - csx;
                double sz = sessionPoints[i].z - csz;
                double rx = roomPointsMm[i].x * 0.001 - crx;
                double rz = roomPointsMm[i].z * 0.001 - crz;
                a += sx * rx + sz * rz;
                b += sz * rx - sx * rz;
            }
            double yawRad = Math.Atan2(b, a);
            double cos = Math.Cos(yawRad);
            double sin = Math.Sin(yawRad);

            // R_yaw(cs)
            double rotCsx = cos * csx + sin * csz;
            double rotCsz = -sin * csx + cos * csz;
            double tx = crx - rotCsx;
            double tz = crz - rotCsz;
            // roomMeanY и sessionMeanY — в миллиметрах; перевод в метры для переноса.
            double ty = (roomMeanY - sessionMeanY) * 0.001;

            float yawDegrees = NormalizeDegrees((float)(yawRad * 180.0 / Math.PI));
            var transform = SessionToRoomTransform.FromMeters(yawDegrees, new Vector3((float)tx, (float)ty, (float)tz));
            result.Transform = transform;

            // 5. Остаточная ошибка по каждой точке.
            double sumSq = 0;
            float maxErr = 0f;
            int worst = -1;
            result.ResidualsMm.Clear();
            for (int i = 0; i < n; i++)
            {
                Vector3 predicted = transform.SessionMetersToRoomMm(sessionPoints[i]);
                float err = Vector3.Distance(predicted, roomPointsMm[i]);
                if (!RoomCoordinateRules.IsFinite(err))
                {
                    Reject(result, RelocalizationRejection.TransformInconsistent,
                        "Не удалось вычислить согласованное преобразование координат.");
                    return;
                }
                result.ResidualsMm.Add(err);
                sumSq += err * err;
                if (err > maxErr)
                {
                    maxErr = err;
                    worst = i;
                }
            }
            float rms = (float)Math.Sqrt(sumSq / n);
            result.RmsErrorMm = rms;
            result.MaxErrorMm = maxErr;
            result.WorstControlPointId = worst >= 0 ? controlPoints[worst].Id : null;

            // 6. Согласованность преобразования: обратимость и сохранение единичного масштаба.
            for (int i = 0; i < n; i++)
            {
                Vector3 back = transform.RoomMmToSessionMeters(transform.SessionMetersToRoomMm(sessionPoints[i]));
                if (Vector3.Distance(back, sessionPoints[i]) > 0.001f)
                {
                    Reject(result, RelocalizationRejection.TransformInconsistent,
                        "Полученное преобразование координат необратимо.");
                    return;
                }
            }

            if (rms > options.MaxRmsErrorMm || maxErr > options.MaxPointErrorMm)
            {
                string worstLabel = worst >= 0 ? " Худшая точка: «" + controlPoints[worst].Label + "» (" + maxErr.ToString("0") + " мм)." : "";
                Reject(result, RelocalizationRejection.ResidualTooLarge,
                    "Недостаточная точность совмещения: средняя ошибка " + rms.ToString("0") + " мм (допуск " +
                    options.MaxRmsErrorMm.ToString("0") + " мм), максимальная " + maxErr.ToString("0") + " мм (допуск " +
                    options.MaxPointErrorMm.ToString("0") + " мм)." + worstLabel);
                return;
            }

            result.Accepted = true;
            result.Rejection = RelocalizationRejection.None;
            result.Error = null;
        }

        private static void Reject(RelocalizationResult result, RelocalizationRejection rejection, string message)
        {
            result.Accepted = false;
            result.Rejection = rejection;
            result.Error = message;
        }

        private static bool CheckDistinctAndNonDegenerate(Vector3[] points, RelocalizationOptions options,
            bool sessionMeters, RelocalizationResult result)
        {
            float scale = sessionMeters ? 1000f : 1f;
            int n = points.Length;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    float distMm = Vector3.Distance(points[i], points[j]) * scale;
                    if (distMm < options.MinPairDistanceMm)
                    {
                        Reject(result, RelocalizationRejection.DegenerateGeometry,
                            "Точки расположены слишком близко друг к другу (" + distMm.ToString("0") +
                            " мм, минимум " + options.MinPairDistanceMm.ToString("0") + " мм). Выберите разные углы помещения.");
                        return false;
                    }
                }
            }

            // Ковариация в плане (XZ): если точки почти на одной прямой, восстановление поворота неустойчиво.
            double meanX = 0, meanZ = 0;
            for (int i = 0; i < n; i++)
            {
                meanX += points[i].x * scale;
                meanZ += points[i].z * scale;
            }
            meanX /= n; meanZ /= n;
            double vx = 0, vz = 0, vxz = 0;
            for (int i = 0; i < n; i++)
            {
                double dx = points[i].x * scale - meanX;
                double dz = points[i].z * scale - meanZ;
                vx += dx * dx;
                vz += dz * dz;
                vxz += dx * dz;
            }
            vx /= n; vz /= n; vxz /= n;
            double trace = vx + vz;
            double det = vx * vz - vxz * vxz;
            double disc = Math.Sqrt(Math.Max(0.0, trace * trace - 4.0 * det));
            double lambda1 = (trace + disc) * 0.5;
            double lambda2 = (trace - disc) * 0.5;
            if (lambda1 <= 1e-6 || lambda2 <= 0 || lambda2 / lambda1 < options.DegenerateEigenvalueRatio)
            {
                Reject(result, RelocalizationRejection.DegenerateGeometry,
                    "Контрольные точки расположены на одной прямой или почти совпадают — совмещение геометрически неопределимо. Выберите точки, образующие треугольник или прямоугольник.");
                return false;
            }
            return true;
        }

        private static void HeightStats(Vector3[] points, bool sessionMeters, out float minY, out float maxY, out float meanY)
        {
            float scale = sessionMeters ? 1000f : 1f;
            minY = float.MaxValue;
            maxY = float.MinValue;
            double sum = 0;
            for (int i = 0; i < points.Length; i++)
            {
                float y = points[i].y * scale;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
                sum += y;
            }
            meanY = (float)(sum / points.Length);
        }

        private static float NormalizeDegrees(float degrees)
        {
            while (degrees > 180f) degrees -= 360f;
            while (degrees <= -180f) degrees += 360f;
            return degrees;
        }

        // ---------- Преобразование координат текущей сессии ----------

        /// <summary>Session coordinates (метры) → Room coordinates (мм). Только при действующей привязке.</summary>
        public bool TrySessionToRoomMm(Vector3 sessionMeters, out Vector3 roomMm, out string error)
        {
            roomMm = default(Vector3);
            error = null;
            if (!HasActiveTransform)
            {
                error = "Привязка AR-сессии к помещению не восстановлена. Укажите контрольные точки или используйте ручной режим.";
                return false;
            }
            if (!RoomCoordinateRules.IsFinite(sessionMeters))
            {
                error = "Некорректные координаты AR-сессии.";
                return false;
            }
            roomMm = ActiveTransform.SessionMetersToRoomMm(sessionMeters);
            return true;
        }

        /// <summary>Room coordinates (мм) → Session coordinates (метры) — для маркеров и визуализации.</summary>
        public bool TryRoomMmToSessionMeters(Vector3 roomMm, out Vector3 sessionMeters, out string error)
        {
            sessionMeters = default(Vector3);
            error = null;
            if (!HasActiveTransform)
            {
                error = "Привязка AR-сессии не установлена.";
                return false;
            }
            sessionMeters = ActiveTransform.RoomMmToSessionMeters(roomMm);
            return true;
        }
    }
}
