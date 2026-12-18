using System.Collections.Generic;
using UnityEngine;

namespace FurnitureOS.UI
{
    public enum IconType
    {
        None = 0,
        Plus,
        Minus,
        Folder,
        Settings,
        Back,
        ChevronRight,
        Camera,
        Cube,
        Plan,
        Export,
        Import,
        Save,
        Trash,
        Edit,
        Photo,
        Check,
        Warning,
        Close,
        Undo,
        Sun,
        Moon,
        Scan,
        Target,
        Fit,
        Info,
        Ruler,
        Home
    }

    /// <summary>
    /// Процедурные плоские иконки (белые с альфой), тонируются цветом Image.
    /// Рисуются через SDF-примитивы в текстуру 64×64 и кэшируются.
    /// </summary>
    public static class UiIcons
    {
        private static readonly Dictionary<IconType, Sprite> Cache = new Dictionary<IconType, Sprite>();

        public static Sprite Get(IconType type)
        {
            if (type == IconType.None) return null;
            Sprite cached;
            if (Cache.TryGetValue(type, out cached) && cached != null) return cached;

            Sprite sprite = Draw(type).ToSprite("FOS_Icon_" + type);
            Cache[type] = sprite;
            return sprite;
        }

        private static Canvas Draw(IconType type)
        {
            var c = new Canvas();
            switch (type)
            {
                case IconType.Plus:
                    c.Line(32, 12, 32, 52, 7);
                    c.Line(12, 32, 52, 32, 7);
                    break;
                case IconType.Minus:
                    c.Line(12, 32, 52, 32, 7);
                    break;
                case IconType.Folder:
                    c.RoundRectOutline(8, 14, 56, 44, 6, 5);
                    c.Line(8, 44, 8, 53, 5);
                    c.Line(8, 53, 26, 53, 5);
                    c.Line(26, 53, 31, 44, 5);
                    break;
                case IconType.Settings:
                    c.Ring(32, 32, 15, 6);
                    c.Circle(32, 32, 5.5f);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f + Mathf.PI / 8f;
                        c.Line(32 + Mathf.Cos(a) * 17, 32 + Mathf.Sin(a) * 17,
                            32 + Mathf.Cos(a) * 25, 32 + Mathf.Sin(a) * 25, 7);
                    }
                    break;
                case IconType.Back:
                    c.Polyline(6, 40, 12, 18, 32, 40, 52);
                    c.Line(18, 32, 54, 32, 6);
                    break;
                case IconType.ChevronRight:
                    c.Polyline(7, 24, 12, 42, 32, 24, 52);
                    break;
                case IconType.Camera:
                    c.RoundRectOutline(7, 15, 57, 44, 7, 5);
                    c.Polyline(5, 23, 44, 27, 52, 37, 52, 41, 44);
                    c.Ring(32, 29, 8, 5);
                    c.Circle(32, 29, 2.5f);
                    break;
                case IconType.Cube:
                    c.Polyline(5, 32, 57, 55, 44, 55, 20, 32, 7, 9, 20, 9, 44, 32, 57);
                    c.Line(9, 44, 32, 31, 5);
                    c.Line(55, 44, 32, 31, 5);
                    c.Line(32, 31, 32, 7, 5);
                    break;
                case IconType.Plan:
                    c.RoundRectOutline(8, 8, 56, 56, 6, 5);
                    c.Line(32, 8, 32, 56, 5);
                    c.Line(32, 32, 56, 32, 5);
                    break;
                case IconType.Export:
                    c.Polyline(6, 12, 26, 12, 12, 52, 12, 52, 26);
                    c.Line(32, 50, 32, 20, 6);
                    c.Polyline(6, 19, 34, 32, 20, 45, 34);
                    break;
                case IconType.Import:
                    c.Polyline(6, 12, 26, 12, 12, 52, 12, 52, 26);
                    c.Line(32, 18, 32, 48, 6);
                    c.Polyline(6, 19, 34, 32, 48, 45, 34);
                    break;
                case IconType.Save:
                    c.Polyline(6, 14, 52, 14, 12, 42, 12, 52, 22, 52, 52, 14, 52);
                    c.Polyline(5, 22, 12, 22, 28, 42, 28, 42, 12);
                    c.Polyline(5, 24, 52, 24, 40, 40, 40, 40, 52);
                    break;
                case IconType.Trash:
                    c.Line(11, 48, 53, 48, 6);
                    c.Polyline(6, 24, 48, 24, 56, 40, 56, 40, 48);
                    c.Polyline(6, 18, 48, 22, 10, 42, 10, 46, 48);
                    c.Line(27, 20, 27, 38, 5);
                    c.Line(37, 20, 37, 38, 5);
                    break;
                case IconType.Edit:
                    c.Line(20, 20, 46, 46, 10);
                    c.Line(39, 54, 54, 39, 10);
                    c.Line(11, 11, 19, 19, 10);
                    break;
                case IconType.Photo:
                    c.RoundRectOutline(7, 12, 57, 52, 7, 5);
                    c.Polyline(5, 11, 24, 24, 37, 35, 26, 44, 35, 53, 26);
                    c.Circle(43, 43, 4.5f);
                    break;
                case IconType.Check:
                    c.Polyline(8, 12, 35, 26, 49, 53, 17);
                    break;
                case IconType.Warning:
                    c.Polyline(6, 32, 9, 58, 53, 6, 53, 32, 9);
                    c.Line(32, 23, 32, 39, 6);
                    c.Circle(32, 46, 3.5f);
                    break;
                case IconType.Close:
                    c.Line(15, 15, 49, 49, 8);
                    c.Line(49, 15, 15, 49, 8);
                    break;
                case IconType.Undo:
                    c.Arc(34, 33, 16, 140, 400, 6);
                    c.Polyline(6, 11, 40, 22, 45, 25, 33);
                    break;
                case IconType.Sun:
                    c.Ring(32, 32, 10, 5);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4f;
                        c.Line(32 + Mathf.Cos(a) * 16, 32 + Mathf.Sin(a) * 16,
                            32 + Mathf.Cos(a) * 24, 32 + Mathf.Sin(a) * 24, 5);
                    }
                    break;
                case IconType.Moon:
                    c.Circle(29, 32, 19);
                    c.EraseCircle(41, 39, 17);
                    break;
                case IconType.Scan:
                    c.Polyline(6, 10, 26, 10, 10, 26, 10);
                    c.Polyline(6, 38, 10, 54, 10, 54, 26);
                    c.Polyline(6, 54, 38, 54, 54, 38, 54);
                    c.Polyline(6, 26, 54, 10, 54, 10, 38);
                    c.Circle(32, 32, 4);
                    break;
                case IconType.Target:
                    c.Ring(32, 32, 15, 5);
                    c.Line(32, 7, 32, 20, 5);
                    c.Line(32, 44, 32, 57, 5);
                    c.Line(7, 32, 20, 32, 5);
                    c.Line(44, 32, 57, 32, 5);
                    c.Circle(32, 32, 3.5f);
                    break;
                case IconType.Fit:
                    c.Polyline(5, 8, 22, 8, 8, 22, 8);
                    c.Polyline(5, 42, 8, 56, 8, 56, 22);
                    c.Polyline(5, 56, 42, 56, 56, 42, 56);
                    c.Polyline(5, 22, 56, 8, 56, 8, 42);
                    c.RoundRectOutline(21, 21, 43, 43, 3, 4);
                    break;
                case IconType.Info:
                    c.Ring(32, 32, 23, 5);
                    c.Line(32, 28, 32, 46, 7);
                    c.Circle(32, 19, 4);
                    break;
                case IconType.Ruler:
                    c.RoundRectOutline(6, 21, 58, 43, 4, 5);
                    c.Line(16, 34, 16, 42, 4);
                    c.Line(25, 30, 25, 42, 4);
                    c.Line(34, 34, 34, 42, 4);
                    c.Line(43, 30, 43, 42, 4);
                    c.Line(52, 34, 52, 42, 4);
                    break;
                case IconType.Home:
                    c.Polyline(6, 8, 32, 32, 9, 56, 32);
                    c.Polyline(6, 14, 30, 14, 54, 50, 54, 50, 30);
                    c.Polyline(5, 27, 54, 27, 40, 37, 40, 37, 54);
                    break;
            }
            return c;
        }

        /// <summary>Мини-канвас 64×64 с антиалиасинговыми SDF-примитивами (координаты снизу вверх).</summary>
        private sealed class Canvas
        {
            private const int Size = 64;
            private readonly float[] alpha = new float[Size * Size];

            private void Plot(float coverage, int index)
            {
                if (coverage > alpha[index]) alpha[index] = coverage;
            }

            public void Line(float x1, float y1, float x2, float y2, float thickness)
            {
                float half = thickness * 0.5f;
                float dx = x2 - x1, dy = y2 - y1;
                float len2 = dx * dx + dy * dy;
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float px = x + 0.5f - x1;
                        float py = y + 0.5f - y1;
                        float t = len2 > 0.0001f ? Mathf.Clamp01((px * dx + py * dy) / len2) : 0f;
                        float ex = px - dx * t, ey = py - dy * t;
                        float d = Mathf.Sqrt(ex * ex + ey * ey);
                        float cov = Mathf.Clamp01(half + 0.5f - d);
                        if (cov > 0f) Plot(cov, y * Size + x);
                    }
                }
            }

            public void Polyline(float thickness, params float[] xy)
            {
                for (int i = 0; i + 3 < xy.Length; i += 2)
                {
                    Line(xy[i], xy[i + 1], xy[i + 2], xy[i + 3], thickness);
                }
            }

            public void Arc(float cx, float cy, float radius, float startDeg, float endDeg, float thickness)
            {
                int steps = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(endDeg - startDeg) / 8f));
                float prevX = 0f, prevY = 0f;
                for (int i = 0; i <= steps; i++)
                {
                    float a = (startDeg + (endDeg - startDeg) * i / steps) * Mathf.Deg2Rad;
                    float x = cx + Mathf.Cos(a) * radius;
                    float y = cy + Mathf.Sin(a) * radius;
                    if (i > 0) Line(prevX, prevY, x, y, thickness);
                    prevX = x;
                    prevY = y;
                }
            }

            public void Circle(float cx, float cy, float radius)
            {
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float cov = Mathf.Clamp01(radius + 0.5f - d);
                        if (cov > 0f) Plot(cov, y * Size + x);
                    }
                }
            }

            public void Ring(float cx, float cy, float radius, float thickness)
            {
                float half = thickness * 0.5f;
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                        float d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - radius);
                        float cov = Mathf.Clamp01(half + 0.5f - d);
                        if (cov > 0f) Plot(cov, y * Size + x);
                    }
                }
            }

            private static float RoundRectSdf(float px, float py, float cx, float cy, float hx, float hy, float radius)
            {
                float qx = Mathf.Abs(px - cx) - (hx - radius);
                float qy = Mathf.Abs(py - cy) - (hy - radius);
                float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
            }

            public void RoundRectOutline(float x1, float y1, float x2, float y2, float radius, float thickness)
            {
                float cx = (x1 + x2) * 0.5f, cy = (y1 + y2) * 0.5f;
                float hx = (x2 - x1) * 0.5f, hy = (y2 - y1) * 0.5f;
                float half = thickness * 0.5f;
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float d = Mathf.Abs(RoundRectSdf(x + 0.5f, y + 0.5f, cx, cy, hx, hy, radius));
                        float cov = Mathf.Clamp01(half + 0.5f - d);
                        if (cov > 0f) Plot(cov, y * Size + x);
                    }
                }
            }

            public void RoundRect(float x1, float y1, float x2, float y2, float radius)
            {
                float cx = (x1 + x2) * 0.5f, cy = (y1 + y2) * 0.5f;
                float hx = (x2 - x1) * 0.5f, hy = (y2 - y1) * 0.5f;
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float d = RoundRectSdf(x + 0.5f, y + 0.5f, cx, cy, hx, hy, radius);
                        float cov = Mathf.Clamp01(0.5f - d);
                        if (cov > 0f) Plot(cov, y * Size + x);
                    }
                }
            }

            public void EraseCircle(float cx, float cy, float radius)
            {
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float cov = Mathf.Clamp01(radius + 0.5f - d);
                        if (cov > 0f)
                        {
                            int idx = y * Size + x;
                            alpha[idx] = Mathf.Min(alpha[idx], 1f - cov);
                        }
                    }
                }
            }

            public Sprite ToSprite(string name)
            {
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                texture.name = name;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                texture.hideFlags = HideFlags.HideAndDontSave;
                var pixels = new Color32[Size * Size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha[i]) * 255f));
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
                sprite.name = name;
                sprite.hideFlags = HideFlags.HideAndDontSave;
                return sprite;
            }
        }
    }
}
