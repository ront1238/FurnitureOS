using System;
using System.Collections.Generic;
using UnityEngine;
using FurnitureOS.Projects;

namespace FurnitureOS.Geometry
{
    /// <summary>Стена помещения — ребро контура пола от точки Start к точке End.</summary>
    public class RoomWall
    {
        /// <summary>Идентификатор стены = Id начальной точки контура.</summary>
        public int Id;
        public int Index;
        public int StartPointId;
        public int EndPointId;
        public Vector2 Start;
        public Vector2 End;
        public float LengthMm;
        public Vector2 Direction;
        /// <summary>Единичная нормаль, направленная внутрь помещения (в плоскости XZ).</summary>
        public Vector2 InwardNormal;
        public Vector2 Midpoint;
    }

    public class RoomValidationResult
    {
        public bool GeometryValid;
        public bool HeightValid;
        public bool IsReady;
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Чистая математика помещения в миллиметрах.
    /// Система координат помещения: X — вправо, Z — вглубь, Y — вверх (пол Y = 0).
    /// Векторы Vector2 здесь всегда означают (X, Z).
    /// </summary>
    public static class RoomGeometryMath
    {
        private const float Eps = RoomLimits.GeometryEpsilon;

        public static Vector2 ToXZ(RoomPoint p)
        {
            return new Vector2(p.X, p.Z);
        }

        public static float Cross(Vector2 a, Vector2 b)
        {
            return a.x * b.y - a.y * b.x;
        }

        public static float SignedArea(IReadOnlyList<RoomPoint> points)
        {
            int n = points.Count;
            if (n < 3) return 0f;
            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                RoomPoint a = points[i];
                RoomPoint b = points[(i + 1) % n];
                sum += a.X * b.Z - b.X * a.Z;
            }
            return sum * 0.5f;
        }

        public static float AreaMm2(RoomGeometryData room)
        {
            if (room == null || room.Points.Count < 3) return 0f;
            return Mathf.Abs(SignedArea(room.Points));
        }

        public static float AreaM2(RoomGeometryData room)
        {
            return AreaMm2(room) / 1000000f;
        }

        public static float PerimeterMm(RoomGeometryData room)
        {
            return PerimeterMm(room.Points);
        }

        public static float PerimeterMm(IReadOnlyList<RoomPoint> points)
        {
            int n = points.Count;
            if (n < 2) return 0f;
            float perimeter = 0f;
            for (int i = 0; i < n; i++)
            {
                RoomPoint a = points[i];
                RoomPoint b = points[(i + 1) % n];
                perimeter += Vector2.Distance(ToXZ(a), ToXZ(b));
            }
            return perimeter;
        }

        /// <summary>
        /// Строит список стен. Для контура менее чем из 3 точек стен нет.
        /// Нормаль внутрь зависит от направления обхода контура, поэтому контур
        /// не нужно принудительно разворачивать (Id стен остаются стабильными).
        /// </summary>
        public static List<RoomWall> BuildWalls(RoomGeometryData room)
        {
            return BuildWalls(room != null ? room.Points : null);
        }

        public static List<RoomWall> BuildWalls(IReadOnlyList<RoomPoint> points)
        {
            var walls = new List<RoomWall>();
            if (points == null || points.Count < 3) return walls;

            float orientationSign = SignedArea(points) >= 0f ? 1f : -1f;
            int n = points.Count;
            for (int i = 0; i < n; i++)
            {
                RoomPoint a = points[i];
                RoomPoint b = points[(i + 1) % n];
                Vector2 start = new Vector2(a.X, a.Z);
                Vector2 end = new Vector2(b.X, b.Z);
                Vector2 delta = end - start;
                float length = delta.magnitude;
                if (length < Eps) continue;

                Vector2 dir = delta / length;
                // Левая нормаль к направлению ребра: (-dz, dx). Для обхода против часовой
                // стрелки она смотрит внутрь, для обхода по часовой — наружу (меняем знак).
                Vector2 leftNormal = new Vector2(-dir.y, dir.x);
                walls.Add(new RoomWall
                {
                    Id = a.Id,
                    Index = walls.Count,
                    StartPointId = a.Id,
                    EndPointId = b.Id,
                    Start = start,
                    End = end,
                    LengthMm = length,
                    Direction = dir,
                    InwardNormal = leftNormal * orientationSign,
                    Midpoint = (start + end) * 0.5f
                });
            }
            return walls;
        }

        public static RoomWall FindWall(IReadOnlyList<RoomWall> walls, int wallId)
        {
            if (walls == null) return null;
            for (int i = 0; i < walls.Count; i++)
            {
                if (walls[i].Id == wallId) return walls[i];
            }
            return null;
        }

        public static RoomWall FindWall(RoomGeometryData room, int wallId)
        {
            return FindWall(BuildWalls(room), wallId);
        }

        public static Rect ComputeBoundsXZ(IReadOnlyList<RoomPoint> points)
        {
            if (points == null || points.Count == 0) return new Rect(0, 0, 0, 0);
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int i = 0; i < points.Count; i++)
            {
                RoomPoint p = points[i];
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Z < minZ) minZ = p.Z;
                if (p.Z > maxZ) maxZ = p.Z;
            }
            return new Rect(minX, minZ, maxX - minX, maxZ - minZ);
        }

        /// <summary>Центр тяжести площади контура; для вырожденного контура — среднее точек.</summary>
        public static Vector2 Centroid(IReadOnlyList<RoomPoint> points)
        {
            int n = points != null ? points.Count : 0;
            if (n == 0) return Vector2.zero;

            float area = SignedArea(points);
            if (Mathf.Abs(area) < Eps)
            {
                Vector2 sum = Vector2.zero;
                for (int i = 0; i < n; i++) sum += ToXZ(points[i]);
                return sum / n;
            }

            float cx = 0f, cz = 0f;
            for (int i = 0; i < n; i++)
            {
                RoomPoint a = points[i];
                RoomPoint b = points[(i + 1) % n];
                float f = a.X * b.Z - b.X * a.Z;
                cx += (a.X + b.X) * f;
                cz += (a.Z + b.Z) * f;
            }
            float k = 1f / (6f * area);
            return new Vector2(cx * k, cz * k);
        }

        public static Vector2 ClosestPointOnSegment(Vector2 p, Vector2 a, Vector2 b, out float t)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < Eps * Eps)
            {
                t = 0f;
                return a;
            }
            t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return a + ab * t;
        }

        public static float PointToSegmentDistance(Vector2 p, Vector2 a, Vector2 b, out Vector2 closest)
        {
            float t;
            closest = ClosestPointOnSegment(p, a, b, out t);
            return Vector2.Distance(p, closest);
        }

        public static float SegmentToSegmentDistance(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            Vector2 closest;
            float best = PointToSegmentDistance(a, c, d, out closest);
            best = Mathf.Min(best, PointToSegmentDistance(b, c, d, out closest));
            best = Mathf.Min(best, PointToSegmentDistance(c, a, b, out closest));
            best = Mathf.Min(best, PointToSegmentDistance(d, a, b, out closest));
            return best;
        }

        private static float Orient(Vector2 a, Vector2 b, Vector2 c)
        {
            return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        }

        private static bool OnSegment(Vector2 a, Vector2 b, Vector2 p)
        {
            return p.x >= Mathf.Min(a.x, b.x) - Eps && p.x <= Mathf.Max(a.x, b.x) + Eps &&
                   p.y >= Mathf.Min(a.y, b.y) - Eps && p.y <= Mathf.Max(a.y, b.y) + Eps;
        }

        /// <summary>Пересечение отрезков, включая касание и коллинеарное наложение.</summary>
        public static bool SegmentsIntersect(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2)
        {
            float d1 = Orient(q1, q2, p1);
            float d2 = Orient(q1, q2, p2);
            float d3 = Orient(p1, p2, q1);
            float d4 = Orient(p1, p2, q2);

            bool proper1 = (d1 > Eps && d2 < -Eps) || (d1 < -Eps && d2 > Eps);
            bool proper2 = (d3 > Eps && d4 < -Eps) || (d3 < -Eps && d4 > Eps);
            if (proper1 && proper2) return true;

            if (Mathf.Abs(d1) <= Eps && OnSegment(q1, q2, p1)) return true;
            if (Mathf.Abs(d2) <= Eps && OnSegment(q1, q2, p2)) return true;
            if (Mathf.Abs(d3) <= Eps && OnSegment(p1, p2, q1)) return true;
            if (Mathf.Abs(d4) <= Eps && OnSegment(p1, p2, q2)) return true;
            return false;
        }

        /// <summary>Точка внутри многоугольника (ray casting). Для точек на границе результат не гарантирован.</summary>
        public static bool IsPointInsidePolygon(Vector2 p, IReadOnlyList<RoomPoint> points)
        {
            int n = points != null ? points.Count : 0;
            if (n < 3) return false;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float xi = points[i].X, zi = points[i].Z;
                float xj = points[j].X, zj = points[j].Z;
                bool intersects = ((zi > p.y) != (zj > p.y)) &&
                                  (p.x < (xj - xi) * (p.y - zi) / (zj - zi) + xi);
                if (intersects) inside = !inside;
            }
            return inside;
        }

        /// <summary>Точка на линии стены на расстоянии offset мм от её начала.</summary>
        public static Vector2 WallPoint(RoomWall wall, float offsetMm)
        {
            return wall.Start + wall.Direction * offsetMm;
        }

        /// <summary>
        /// Проверка, что контур — простой многоугольник без самопересечений,
        /// с достаточной площадью и без слипшихся точек.
        /// </summary>
        public static bool IsSimplePolygon(IReadOnlyList<RoomPoint> points, out string error)
        {
            error = null;
            int n = points != null ? points.Count : 0;
            if (n < 3)
            {
                error = "Нужно минимум 3 точки контура.";
                return false;
            }

            for (int i = 0; i < n; i++)
            {
                RoomPoint p = points[i];
                if (!IsFinite(p.X) || !IsFinite(p.Z))
                {
                    error = "Точка №" + (i + 1) + " содержит некорректные координаты.";
                    return false;
                }
            }

            for (int i = 0; i < n; i++)
            {
                RoomPoint a = points[i];
                RoomPoint b = points[(i + 1) % n];
                float d = Vector2.Distance(ToXZ(a), ToXZ(b));
                if (d < RoomLimits.MinPointSpacingMm)
                {
                    error = "Точки №" + (i + 1) + " и №" + (((i + 1) % n) + 1) +
                            " расположены слишком близко (менее " + RoomLimits.MinPointSpacingMm.ToString("0") + " мм).";
                    return false;
                }
            }

            if (Mathf.Abs(SignedArea(points)) < RoomLimits.MinAreaMm2)
            {
                error = "Площадь помещения нулевая: точки лежат на одной линии или совпадают.";
                return false;
            }

            if (n >= 4)
            {
                // Несоседние рёбра не должны пересекаться или касаться.
                for (int i = 0; i < n; i++)
                {
                    Vector2 a1 = ToXZ(points[i]);
                    Vector2 a2 = ToXZ(points[(i + 1) % n]);
                    for (int j = i + 1; j < n; j++)
                    {
                        if (j == i || j == (i + 1) % n || (j + 1) % n == i) continue; // соседние рёбра
                        Vector2 b1 = ToXZ(points[j]);
                        Vector2 b2 = ToXZ(points[(j + 1) % n]);
                        if (SegmentsIntersect(a1, a2, b1, b2))
                        {
                            error = "Стены №" + (i + 1) + " и №" + (j + 1) + " пересекаются. Исправьте точки контура.";
                            return false;
                        }
                    }
                }

                // Соседние рёбра не должны накладываться друг на друга (загиб на 180°).
                for (int i = 0; i < n; i++)
                {
                    Vector2 prev = ToXZ(points[(i - 1 + n) % n]);
                    Vector2 curr = ToXZ(points[i]);
                    Vector2 next = ToXZ(points[(i + 1) % n]);
                    Vector2 d1 = curr - prev;
                    Vector2 d2 = next - curr;
                    float cross = Cross(d1, d2);
                    if (Mathf.Abs(cross) < Eps * Mathf.Max(1f, d1.magnitude) && Vector2.Dot(d1, d2) < 0f)
                    {
                        error = "Контур загибается сам на себя в точке №" + (i + 1) + ".";
                        return false;
                    }
                }
            }

            return true;
        }

        public static RoomValidationResult Validate(RoomGeometryData room)
        {
            var result = new RoomValidationResult();
            int count = room != null ? room.Points.Count : 0;

            if (count == 0)
            {
                result.Errors.Add("Контур помещения не задан. Добавьте минимум 3 точки.");
            }
            else if (count < 3)
            {
                result.Errors.Add("Нужно минимум 3 точки контура (сейчас " + count + ").");
            }
            else
            {
                string error;
                if (!IsSimplePolygon(room.Points, out error)) result.Errors.Add(error);
                else result.GeometryValid = true;
            }

            float h = room != null ? room.HeightMm : 0f;
            if (room == null || h == 0f)
            {
                result.HeightValid = false;
                result.Warnings.Add("Высота помещения не задана — 3D-модель недоступна.");
            }
            else if (!IsFinite(h) || h < RoomLimits.MinHeightMm || h > RoomLimits.MaxHeightMm)
            {
                result.HeightValid = false;
                result.Errors.Add("Высота помещения должна быть от " + RoomLimits.MinHeightMm.ToString("0") +
                                  " до " + RoomLimits.MaxHeightMm.ToString("0") + " мм.");
            }
            else
            {
                result.HeightValid = true;
            }

            result.IsReady = result.GeometryValid && result.HeightValid;
            return result;
        }

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
