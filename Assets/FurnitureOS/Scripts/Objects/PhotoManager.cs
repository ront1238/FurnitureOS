using System;
using UnityEngine;
using FurnitureOS.Storage;

namespace FurnitureOS.Objects
{
    /// <summary>
    /// Сохранение и загрузка фотографий объектов. Файлы лежат в папке проекта
    /// (photos/&lt;guid&gt;.jpg), в JSON хранится только относительная ссылка.
    /// </summary>
    public class PhotoManager
    {
        public const int MaxPhotoDimension = 1280;
        public const int JpegQuality = 80;

        private readonly ProjectRepository repository;

        public PhotoManager(ProjectRepository repository)
        {
            this.repository = repository ?? throw new ArgumentNullException("repository");
        }

        /// <summary>Уменьшает изображение до MaxPhotoDimension по большей стороне и кодирует в JPEG.</summary>
        public byte[] EncodeJpeg(Texture2D source)
        {
            if (source == null) throw new ArgumentNullException("source");
            Texture2D prepared = null;
            try
            {
                Texture2D toEncode = source;
                if (source.width > MaxPhotoDimension || source.height > MaxPhotoDimension)
                {
                    prepared = Downscale(source, MaxPhotoDimension);
                    toEncode = prepared;
                }
                return toEncode.EncodeToJPG(JpegQuality);
            }
            finally
            {
                if (prepared != null) UnityEngine.Object.Destroy(prepared);
            }
        }

        /// <summary>Сохраняет JPEG в папку проекта и возвращает относительный путь для PhotoFile.</summary>
        public string SavePhoto(string projectId, byte[] jpegBytes)
        {
            if (jpegBytes == null || jpegBytes.Length == 0) throw new ArgumentException("Пустые данные фотографии.");
            string relative = ProjectRepository.PhotosFolderName + "/" + Guid.NewGuid().ToString("N") + ".jpg";
            return repository.SavePhoto(projectId, relative, jpegBytes);
        }

        public byte[] LoadPhoto(string projectId, string relativeFile)
        {
            return repository.LoadPhoto(projectId, relativeFile);
        }

        public void DeletePhoto(string projectId, string relativeFile)
        {
            repository.DeletePhoto(projectId, relativeFile);
        }

        public bool PhotoExists(string projectId, string relativeFile)
        {
            return repository.PhotoExists(projectId, relativeFile);
        }

        /// <summary>Декодирует JPEG/PNG из памяти в текстуру. При ошибке возвращает null.</summary>
        public static Texture2D Decode(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(bytes, false))
                {
                    UnityEngine.Object.Destroy(texture);
                    return null;
                }
                return texture;
            }
            catch (Exception e)
            {
                Debug.LogWarning("FurnitureOS: не удалось декодировать фотографию: " + e.Message);
                UnityEngine.Object.Destroy(texture);
                return null;
            }
        }

        /// <summary>Билинейное уменьшение текстуры (пропорционально, по большей стороне maxDimension).</summary>
        public static Texture2D Downscale(Texture2D source, int maxDimension)
        {
            int srcW = source.width;
            int srcH = source.height;
            float scale = Mathf.Min(1f, maxDimension / (float)Mathf.Max(srcW, srcH));
            int dstW = Mathf.Max(1, Mathf.RoundToInt(srcW * scale));
            int dstH = Mathf.Max(1, Mathf.RoundToInt(srcH * scale));

            var result = new Texture2D(dstW, dstH, TextureFormat.RGB24, false);
            Color32[] src = source.GetPixels32();
            var dst = new Color32[dstW * dstH];
            for (int y = 0; y < dstH; y++)
            {
                float fy = (y + 0.5f) * srcH / dstH - 0.5f;
                int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, srcH - 1);
                int y1 = Mathf.Clamp(y0 + 1, 0, srcH - 1);
                float ty = Mathf.Clamp01(fy - y0);
                for (int x = 0; x < dstW; x++)
                {
                    float fx = (x + 0.5f) * srcW / dstW - 0.5f;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, srcW - 1);
                    int x1 = Mathf.Clamp(x0 + 1, 0, srcW - 1);
                    float tx = Mathf.Clamp01(fx - x0);

                    Color32 c00 = src[y0 * srcW + x0];
                    Color32 c10 = src[y0 * srcW + x1];
                    Color32 c01 = src[y1 * srcW + x0];
                    Color32 c11 = src[y1 * srcW + x1];

                    float r = Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, tx), Mathf.Lerp(c01.r, c11.r, tx), ty);
                    float g = Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, tx), Mathf.Lerp(c01.g, c11.g, tx), ty);
                    float b = Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, tx), Mathf.Lerp(c01.b, c11.b, tx), ty);
                    dst[y * dstW + x] = new Color32((byte)Mathf.RoundToInt(r), (byte)Mathf.RoundToInt(g), (byte)Mathf.RoundToInt(b), 255);
                }
            }
            result.SetPixels32(dst);
            result.Apply(false, false);
            return result;
        }
    }
}
