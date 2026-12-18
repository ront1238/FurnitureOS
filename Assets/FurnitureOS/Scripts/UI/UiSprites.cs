using System.Collections.Generic;
using UnityEngine;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Процедурные спрайты интерфейса: скруглённые прямоугольники (9-slice) для карточек
    /// и кнопок. Не требуют внешних ассетов и работают в любой теме.
    /// </summary>
    public static class UiSprites
    {
        private static readonly Dictionary<int, Sprite> RoundedCache = new Dictionary<int, Sprite>();

        /// <summary>Скруглённый квадрат с радиусом radius (в пикселях текстуры). Использовать как Sliced.</summary>
        public static Sprite Rounded(int radius)
        {
            if (radius < 1) radius = 1;
            Sprite cached;
            if (RoundedCache.TryGetValue(radius, out cached) && cached != null) return cached;

            int size = radius * 2 + 4;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = "FOS_Rounded_" + radius;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.HideAndDontSave;

            var pixels = new Color32[size * size];
            float half = size * 0.5f - 1f;
            float center = (size - 1) * 0.5f;
            float inner = half - radius;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x - center) - inner;
                    float py = Mathf.Abs(y - center) - inner;
                    float outside = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f));
                    float d = outside + Mathf.Min(Mathf.Max(px, py), 0f) - radius;
                    float alpha = Mathf.Clamp01(0.5f - d);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            float border = radius + 1f;
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            sprite.name = "FOS_Rounded_" + radius;
            sprite.hideFlags = HideFlags.HideAndDontSave;
            RoundedCache[radius] = sprite;
            return sprite;
        }

        /// <summary>Вертикальный градиент (для декоративной подложки не используется — оставлено для совместимости).</summary>
        public static Sprite Solid()
        {
            return Rounded(2);
        }
    }
}
