using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using FurnitureOS.Geometry;
using FurnitureOS.Projects;

namespace FurnitureOS.Measurements
{
    public enum CheckSeverity
    {
        Ok = 0,
        Info = 1,
        Warning = 2
    }

    public class CheckItem
    {
        public CheckSeverity Severity;
        public string Text;

        public CheckItem(CheckSeverity severity, string text)
        {
            Severity = severity;
            Text = text;
        }
    }

    /// <summary>
    /// Единая точка форматирования и интерпретации измерений.
    /// Внутри приложения все линейные размеры хранятся в миллиметрах (float).
    /// </summary>
    public static class MeasurementService
    {
        private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        public static float DistanceMm(Vector3 a, Vector3 b)
        {
            return Vector3.Distance(a, b);
        }

        public static float DistanceXZ(Vector3 a, Vector3 b)
        {
            return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        }

        public static float WallLengthMm(RoomGeometryData room, int wallId)
        {
            RoomWall wall = RoomGeometryMath.FindWall(room, wallId);
            return wall != null ? wall.LengthMm : 0f;
        }

        private static string NormalizeSpaces(string s)
        {
            return s.Replace('\u00A0', ' ').Replace('\u202F', ' ');
        }

        /// <summary>Число в русской локали без лишних нулей: 3000 -> "3 000", 1250.5 -> "1 250,5".</summary>
        public static string FormatNumber(float value, string format = "#,0.#")
        {
            return NormalizeSpaces(value.ToString(format, Ru));
        }

        public static string FormatMm(float mm, bool withUnit = true)
        {
            string s = FormatNumber(mm);
            return withUnit ? s + " мм" : s;
        }

        public static string FormatMeters(float mm)
        {
            return NormalizeSpaces((mm / 1000f).ToString("0.###", Ru)) + " м";
        }

        public static string FormatAreaM2(float areaM2)
        {
            return NormalizeSpaces(areaM2.ToString("0.00", Ru)) + " м²";
        }

        public static string FormatConfidence(float confidence)
        {
            int percent = Mathf.RoundToInt(Mathf.Clamp01(confidence) * 100f);
            return percent + "%";
        }

        public static string FormatDateTime(DateTime utc)
        {
            DateTime local = utc.Kind == DateTimeKind.Utc ? utc.ToLocalTime() : utc;
            return local.ToString("dd.MM.yyyy HH:mm", Ru);
        }

        public static string FormatDate(DateTime utc)
        {
            DateTime local = utc.Kind == DateTimeKind.Utc ? utc.ToLocalTime() : utc;
            return local.ToString("dd.MM.yyyy", Ru);
        }

        public static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return bytes + " Б";
            if (bytes < 1024 * 1024) return NormalizeSpaces((bytes / 1024.0).ToString("0.#", Ru)) + " КБ";
            return NormalizeSpaces((bytes / (1024.0 * 1024.0)).ToString("0.##", Ru)) + " МБ";
        }

        public static string SourceLabel(MeasurementSource source)
        {
            switch (source)
            {
                case MeasurementSource.ARMeasurement: return "AR-замер";
                case MeasurementSource.ManualMeasurement: return "Ручной замер";
                case MeasurementSource.AIEstimation: return "Оценка ИИ";
                default: return "Неизвестно";
            }
        }

        public static string StatusLabel(ProjectStatus status)
        {
            switch (status)
            {
                case ProjectStatus.Draft: return "Черновик";
                case ProjectStatus.Measured: return "Измерен";
                case ProjectStatus.Verified: return "Проверен";
                default: return status.ToString();
            }
        }

        /// <summary>Строка об источнике и статусе подтверждения точки контура.</summary>
        public static string PointSourceLabel(RoomPoint point)
        {
            var sb = new StringBuilder();
            sb.Append(SourceLabel(point.Source));
            if (point.Source != MeasurementSource.ManualMeasurement)
            {
                sb.Append(" · ").Append(FormatConfidence(point.Confidence));
            }
            sb.Append(point.Confirmed ? " · подтверждено" : " · не подтверждено");
            return sb.ToString();
        }

        public static bool IsPipe(RoomObjectData obj)
        {
            return obj != null && obj.DiameterMm > 0f &&
                   (obj.Type == ObjectType.WaterPipe || obj.Type == ObjectType.SewerPipe || obj.Type == ObjectType.GasPipe);
        }

        /// <summary>Труба горизонтальная, если её длина (ширина) больше высоты.</summary>
        public static bool IsPipeHorizontal(RoomObjectData obj)
        {
            return IsPipe(obj) && obj.WidthMm > obj.HeightMm;
        }

        /// <summary>Краткая запись размеров объекта для карточек и подписей.</summary>
        public static string ObjectSizeText(RoomObjectData obj)
        {
            if (obj == null) return "";
            if (IsPipe(obj))
            {
                float length = IsPipeHorizontal(obj) ? obj.WidthMm : obj.HeightMm;
                return "Ø " + FormatMm(obj.DiameterMm) + " · длина " + FormatMm(length) +
                       (IsPipeHorizontal(obj) ? " (гориз.)" : " (верт.)");
            }
            return FormatMm(obj.WidthMm) + " × " + FormatMm(obj.HeightMm) + " × " + FormatMm(obj.DepthMm);
        }

        public static int WallNumber(RoomGeometryData room, int wallId)
        {
            RoomWall wall = RoomGeometryMath.FindWall(room, wallId);
            return wall != null ? wall.Index + 1 : -1;
        }

        /// <summary>Описание положения объекта: привязка к стене или абсолютные координаты.</summary>
        public static string ObjectPositionText(RoomObjectData obj, RoomGeometryData room)
        {
            if (obj == null) return "";
            if (obj.Attachment != null && obj.Attachment.Attached)
            {
                RoomWall wall = RoomGeometryMath.FindWall(room, obj.Attachment.WallId);
                if (wall != null)
                {
                    return "Стена №" + (wall.Index + 1) + " · отступ " + FormatMm(obj.Attachment.OffsetAlongWallMm) +
                           " · высота центра " + FormatMm(obj.Attachment.ElevationMm);
                }
            }
            return "X " + FormatMm(obj.PositionMm.x) + " · Y " + FormatMm(obj.PositionMm.y) +
                   " · Z " + FormatMm(obj.PositionMm.z);
        }

        /// <summary>Строка состояния размеров объекта (источник + подтверждение).</summary>
        public static string ObjectSizeStatusLabel(RoomObjectData obj)
        {
            string text = SourceLabel(obj.SizeSource);
            if (obj.SizeSource != MeasurementSource.ManualMeasurement)
            {
                text += " · " + FormatConfidence(obj.SizeConfidence);
            }
            text += obj.DimensionsConfirmed ? " · подтверждено" : " · не подтверждено";
            return text;
        }

        /// <summary>
        /// Мягкие проверки размещения объекта (не блокируют сохранение, показываются в проверке).
        /// </summary>
        public static void CollectObjectWarnings(ProjectData project, RoomObjectData obj, List<string> warnings)
        {
            if (project == null || obj == null || warnings == null) return;
            RoomGeometryData room = project.Room;

            if (!obj.DimensionsConfirmed)
            {
                warnings.Add("«" + obj.Name + "»: размеры не подтверждены.");
            }

            RoomValidationResult roomCheck = RoomGeometryMath.Validate(room);

            if (obj.Attachment != null && obj.Attachment.Attached)
            {
                RoomWall wall = RoomGeometryMath.FindWall(room, obj.Attachment.WallId);
                if (wall != null && obj.WidthMm > 0f)
                {
                    float half = obj.WidthMm * 0.5f;
                    float eps = 1f;
                    if (obj.Attachment.OffsetAlongWallMm - half < -eps ||
                        obj.Attachment.OffsetAlongWallMm + half > wall.LengthMm + eps)
                    {
                        warnings.Add("«" + obj.Name + "»: выходит за пределы стены №" + (wall.Index + 1) + ".");
                    }
                }
            }
            else if (roomCheck.GeometryValid)
            {
                Vector2 center = new Vector2(obj.PositionMm.x, obj.PositionMm.z);
                Vector2[] footprint = ObjectAttachmentMath.ComputeFootprintXZ(obj, room);
                bool anyInside = false;
                for (int i = 0; i < footprint.Length; i++)
                {
                    if (RoomGeometryMath.IsPointInsidePolygon(footprint[i], room.Points)) anyInside = true;
                }
                if (!RoomGeometryMath.IsPointInsidePolygon(center, room.Points) && !anyInside)
                {
                    warnings.Add("«" + obj.Name + "»: находится вне контура помещения.");
                }
            }

            if (roomCheck.HeightValid && obj.HeightMm > 0f)
            {
                float bottom = obj.PositionMm.y - obj.HeightMm * 0.5f;
                float top = obj.PositionMm.y + obj.HeightMm * 0.5f;
                if (bottom < -1f || top > room.HeightMm + 1f)
                {
                    warnings.Add("«" + obj.Name + "»: выходит за пределы высоты помещения.");
                }
            }

            if (obj.SizeSource != MeasurementSource.ManualMeasurement && !obj.DimensionsConfirmed)
            {
                warnings.Add("«" + obj.Name + "»: размеры получены автоматически (" +
                             FormatConfidence(obj.SizeConfidence) + ") и требуют проверки.");
            }
        }

        /// <summary>Полный список проверок помещения и объектов для экрана «Проверка».</summary>
        public static List<CheckItem> EvaluateChecks(ProjectData project)
        {
            var items = new List<CheckItem>();
            if (project == null) return items;
            RoomValidationResult roomCheck = RoomGeometryMath.Validate(project.Room);

            for (int i = 0; i < roomCheck.Errors.Count; i++)
            {
                items.Add(new CheckItem(CheckSeverity.Warning, roomCheck.Errors[i]));
            }
            for (int i = 0; i < roomCheck.Warnings.Count; i++)
            {
                items.Add(new CheckItem(CheckSeverity.Warning, roomCheck.Warnings[i]));
            }

            int unconfirmedPoints = 0;
            for (int i = 0; i < project.Room.Points.Count; i++)
            {
                if (!project.Room.Points[i].Confirmed) unconfirmedPoints++;
            }
            if (unconfirmedPoints > 0)
            {
                items.Add(new CheckItem(CheckSeverity.Warning,
                    "Неподтверждённых точек контура: " + unconfirmedPoints + ". Проверьте их в ручном режиме сканирования."));
            }

            if (project.Room.HasHeight && project.Room.HeightSource != MeasurementSource.ManualMeasurement &&
                !project.Room.HeightConfirmed)
            {
                items.Add(new CheckItem(CheckSeverity.Warning, "Высота помещения не подтверждена."));
            }

            var objectWarnings = new List<string>();
            for (int i = 0; i < project.Objects.Count; i++)
            {
                CollectObjectWarnings(project, project.Objects[i], objectWarnings);
            }
            for (int i = 0; i < objectWarnings.Count; i++)
            {
                items.Add(new CheckItem(CheckSeverity.Warning, objectWarnings[i]));
            }

            if (items.Count == 0 && roomCheck.IsReady)
            {
                items.Add(new CheckItem(CheckSeverity.Ok, "Замечаний нет: геометрия корректна, все измерения подтверждены."));
            }
            items.Add(new CheckItem(CheckSeverity.Info, "Статус проекта: " + StatusLabel(project.Status) + "."));
            return items;
        }
    }
}
