using System.Collections.Generic;
using UnityEngine;

namespace FurnitureOS.Geometry
{
    /// <summary>
    /// Триангуляция простого многоугольника методом «срезания ушей» (ear clipping).
    /// Работает с выпуклыми и невыпуклыми контурами (например, Г-образная кухня).
    /// </summary>
    public static class PolygonTriangulator
    {
        private const float Eps = 0.001f;

        public static float SignedArea(IReadOnlyList<Vector2> polygon)
        {
            int n = polygon.Count;
            if (n < 3) return 0f;
            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = polygon[i];
                Vector2 b = polygon[(i + 1) % n];
                sum += a.x * b.y - b.x * a.y;
            }
            return sum * 0.5f;
        }

        /// <summary>
        /// Возвращает список индексов треугольников (по 3 индекса на треугольник)
        /// относительно исходного массива вершин. Для вырожденных контуров возвращает пустой список.
        /// </summary>
        public static List<int> Triangulate(IReadOnlyList<Vector2> polygon)
        {
            var triangles = new List<int>();
            int n = polygon != null ? polygon.Count : 0;
            if (n < 3) return triangles;

            // Приводим обход к против часовой стрелки, чтобы «выпуклость» проверялась единообразно.
            var indices = new List<int>(n);
            for (int i = 0; i < n; i++) indices.Add(i);
            if (SignedArea(polygon) < 0f) indices.Reverse();

            int guard = n * n + 16;
            while (indices.Count > 3 && guard-- > 0)
            {
                bool earFound = false;
                int count = indices.Count;
                for (int i = 0; i < count; i++)
                {
                    int iPrev = indices[(i - 1 + count) % count];
                    int iCurr = indices[i];
                    int iNext = indices[(i + 1) % count];

                    Vector2 a = polygon[iPrev];
                    Vector2 b = polygon[iCurr];
                    Vector2 c = polygon[iNext];

                    float cross = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                    if (cross <= Eps) continue; // не выпуклая вершина

                    bool containsOther = false;
                    for (int k = 0; k < count; k++)
                    {
                        int idx = indices[k];
                        if (idx == iPrev || idx == iCurr || idx == iNext) continue;
                        if (PointInTriangle(polygon[idx], a, b, c))
                        {
                            containsOther = true;
                            break;
                        }
                    }

                    if (containsOther) continue;

                    triangles.Add(iPrev);
                    triangles.Add(iCurr);
                    triangles.Add(iNext);
                    indices.RemoveAt(i);
                    earFound = true;
                    break;
                }

                if (earFound) continue;

                // Ухо не найдено: вырожденный случай — убираем коллинеарную вершину без треугольника.
                bool removedCollinear = false;
                count = indices.Count;
                for (int i = 0; i < count; i++)
                {
                    Vector2 a = polygon[indices[(i - 1 + count) % count]];
                    Vector2 b = polygon[indices[i]];
                    Vector2 c = polygon[indices[(i + 1) % count]];
                    float cross = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                    if (Mathf.Abs(cross) <= Eps)
                    {
                        indices.RemoveAt(i);
                        removedCollinear = true;
                        break;
                    }
                }

                if (!removedCollinear) break;
            }

            if (indices.Count == 3)
            {
                triangles.Add(indices[0]);
                triangles.Add(indices[1]);
                triangles.Add(indices[2]);
            }

            return triangles;
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            float d2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
            float d3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);

            bool hasNeg = d1 < -Eps || d2 < -Eps || d3 < -Eps;
            bool hasPos = d1 > Eps || d2 > Eps || d3 > Eps;
            return !(hasNeg && hasPos);
        }
    }
}
