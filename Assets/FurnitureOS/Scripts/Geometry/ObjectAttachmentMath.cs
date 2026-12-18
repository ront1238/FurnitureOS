using System.Collections.Generic;
using UnityEngine;
using FurnitureOS.Projects;

namespace FurnitureOS.Geometry
{
    /// <summary>
    /// Привязка объектов к стенам и расчёт расстояний до стен.
    /// Все вычисления — в миллиметрах, в системе координат помещения (X, Y вверх, Z).
    /// </summary>
    public static class ObjectAttachmentMath
    {
        /// <summary>
        /// Вычисляет центр объекта, привязанного к стене:
        /// XZ = точка на стене (offset от начала) + внутренняя нормаль * (глубина / 2),
        /// Y = высота центра над полом. Задняя грань объекта касается плоскости стены.
        /// </summary>
        public static bool TryGetAttachedPosition(RoomWall wall, WallAttachment attachment, float depthMm,
            out Vector3 centerMm)
        {
            centerMm = Vector3.zero;
            if (wall == null || attachment == null) return false;
            Vector2 onWall = wall.Start + wall.Direction * attachment.OffsetAlongWallMm;
            Vector2 centerXZ = onWall + wall.InwardNormal * (depthMm * 0.5f);
            centerMm = new Vector3(centerXZ.x, attachment.ElevationMm, centerXZ.y);
            return true;
        }

        public static bool TryGetAttachedPosition(RoomGeometryData room, WallAttachment attachment, float depthMm,
            out Vector3 centerMm, out RoomWall wall)
        {
            wall = null;
            centerMm = Vector3.zero;
            if (room == null || attachment == null || !attachment.Attached) return false;
            wall = RoomGeometryMath.FindWall(room, attachment.WallId);
            if (wall == null) return false;
            return TryGetAttachedPosition(wall, attachment, depthMm, out centerMm);
        }

        /// <summary>Пересчитывает PositionMm привязанного объекта по стене. Возвращает false, если стена не найдена.</summary>
        public static bool ApplyAttachment(RoomObjectData obj, RoomGeometryData room)
        {
            if (obj == null || obj.Attachment == null || !obj.Attachment.Attached) return true;
            Vector3 center;
            RoomWall wall;
            if (!TryGetAttachedPosition(room, obj.Attachment, obj.DepthMm, out center, out wall)) return false;
            obj.PositionMm = center;
            return true;
        }

        /// <summary>Угол поворота объекта вокруг оси Y (градусы). Локальная ось +Z смотрит внутрь комнаты.</summary>
        public static float GetYawDegrees(RoomObjectData obj, RoomGeometryData room)
        {
            if (obj == null || obj.Attachment == null || !obj.Attachment.Attached) return 0f;
            RoomWall wall = RoomGeometryMath.FindWall(room, obj.Attachment.WallId);
            if (wall == null) return 0f;
            // Поворот вокруг Y на yaw переводит +Z в (sin yaw, 0, cos yaw) = (normal.x, 0, normal.y).
            return Mathf.Atan2(wall.InwardNormal.x, wall.InwardNormal.y) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Проекция точки на стене в виде расстояния от начала стены (offsetAlongWallMm, мм).
        /// </summary>
        public static float ProjectOffsetOnWall(RoomWall wall, Vector2 xz)
        {
            return Vector2.Dot(xz - wall.Start, wall.Direction);
        }

        /// <summary>
        /// Четыре угла горизонтальной проекции (footprint) объекта в плане.
        /// Для привязанного объекта прямоугольник повёрнут вместе со стеной;
        /// свободный объект ориентирован осями комнаты (yaw = 0).
        /// </summary>
        public static Vector2[] ComputeFootprintXZ(RoomObjectData obj, RoomGeometryData room)
        {
            var corners = new Vector2[4];
            Vector2 center = new Vector2(obj.PositionMm.x, obj.PositionMm.z);
            float halfW = obj.WidthMm * 0.5f;
            float halfD = obj.DepthMm * 0.5f;
            Vector2 dirX = Vector2.right;
            Vector2 dirZ = Vector2.up; // +Z

            if (obj.Attachment != null && obj.Attachment.Attached)
            {
                RoomWall wall = RoomGeometryMath.FindWall(room, obj.Attachment.WallId);
                if (wall != null)
                {
                    dirX = wall.Direction;
                    dirZ = wall.InwardNormal;
                }
            }

            corners[0] = center - dirX * halfW - dirZ * halfD;
            corners[1] = center + dirX * halfW - dirZ * halfD;
            corners[2] = center + dirX * halfW + dirZ * halfD;
            corners[3] = center - dirX * halfW + dirZ * halfD;
            return corners;
        }

        /// <summary>
        /// Минимальное расстояние по горизонтали от объекта до стен помещения.
        /// Для привязанного к существующей стене объекта расстояние равно 0.
        /// </summary>
        public static void ComputeNearestWall(RoomGeometryData room, RoomObjectData obj, List<RoomWall> walls,
            out float distanceMm, out int wallId)
        {
            distanceMm = 0f;
            wallId = -1;
            if (room == null || obj == null || walls == null || walls.Count == 0) return;

            if (obj.Attachment != null && obj.Attachment.Attached)
            {
                if (RoomGeometryMath.FindWall(walls, obj.Attachment.WallId) != null)
                {
                    distanceMm = 0f;
                    wallId = obj.Attachment.WallId;
                    return;
                }
            }

            Vector2[] footprint = ComputeFootprintXZ(obj, room);
            float best = float.MaxValue;
            int bestId = -1;
            for (int i = 0; i < walls.Count; i++)
            {
                RoomWall wall = walls[i];
                float d = SegmentToPolygonDistance(wall.Start, wall.End, footprint);
                if (d < best)
                {
                    best = d;
                    bestId = wall.Id;
                }
            }

            if (bestId >= 0)
            {
                distanceMm = Mathf.Max(0f, best);
                wallId = bestId;
            }
        }

        /// <summary>Расстояние от отрезка [a, b] до выпуклого/простого многоугольника (0, если пересекаются).</summary>
        public static float SegmentToPolygonDistance(Vector2 a, Vector2 b, Vector2[] polygon)
        {
            int n = polygon.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 c = polygon[i];
                Vector2 d = polygon[(i + 1) % n];
                if (RoomGeometryMath.SegmentsIntersect(a, b, c, d)) return 0f;
            }
            if (PointInPolygonArray(a, polygon) || PointInPolygonArray(b, polygon)) return 0f;

            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Vector2 c = polygon[i];
                Vector2 d = polygon[(i + 1) % n];
                float dist = RoomGeometryMath.SegmentToSegmentDistance(a, b, c, d);
                if (dist < best) best = dist;
            }
            return best;
        }

        public static bool PointInPolygonArray(Vector2 p, Vector2[] polygon)
        {
            bool inside = false;
            int n = polygon.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 pi = polygon[i];
                Vector2 pj = polygon[j];
                bool intersects = ((pi.y > p.y) != (pj.y > p.y)) &&
                                  (p.x < (pj.x - pi.x) * (p.y - pi.y) / (pj.y - pi.y) + pi.x);
                if (intersects) inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// Преобразует свободный объект в привязанный к стене, сохраняя его текущее положение:
        /// смещение вдоль стены берётся как проекция центра, высота центра сохраняется.
        /// </summary>
        public static bool TryAttachPreservingPosition(RoomObjectData obj, RoomGeometryData room, int wallId,
            out string error)
        {
            error = null;
            RoomWall wall = RoomGeometryMath.FindWall(room, wallId);
            if (wall == null)
            {
                error = "Стена не найдена.";
                return false;
            }
            Vector2 center = new Vector2(obj.PositionMm.x, obj.PositionMm.z);
            float offset = Mathf.Clamp(ProjectOffsetOnWall(wall, center), 0f, wall.LengthMm);
            obj.Attachment.Attached = true;
            obj.Attachment.WallId = wallId;
            obj.Attachment.OffsetAlongWallMm = offset;
            obj.Attachment.ElevationMm = obj.PositionMm.y;
            ApplyAttachment(obj, room);
            return true;
        }

        /// <summary>Превращает привязанный объект в свободный, сохраняя его текущие координаты.</summary>
        public static void DetachKeepingPosition(RoomObjectData obj)
        {
            if (obj.Attachment == null) obj.Attachment = new WallAttachment();
            obj.Attachment.Attached = false;
            obj.Attachment.WallId = -1;
        }
    }
}
