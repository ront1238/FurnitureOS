using System.Collections.Generic;
using UnityEngine;

namespace FurnitureOS.Core
{
    /// <summary>
    /// Кэширующая фабрика материалов для 3D-визуализации. Базовые материалы (URP Lit/Unlit)
    /// назначаются в сцене, чтобы нужные шейдеры гарантированно попали в сборку.
    /// </summary>
    public class MaterialFactory
    {
        private readonly Material roomBase;
        private readonly Material unlitBase;
        private readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        public MaterialFactory(Material roomLitBase, Material unlitBase)
        {
            roomBase = roomLitBase;
            this.unlitBase = unlitBase;
        }

        /// <summary>Непрозрачный материал с освещением (стены, пол, объекты).</summary>
        public Material GetLit(Color color, bool doubleSided)
        {
            string key = (doubleSided ? "L2|" : "L1|") + ColorUtility.ToHtmlStringRGBA(color);
            Material material;
            if (cache.TryGetValue(key, out material)) return material;

            material = CreateBase(roomBase, "Universal Render Pipeline/Lit", "Standard");
            material.name = "RuntimeLit_" + ColorUtility.ToHtmlStringRGB(color);
            material.color = color;
            if (doubleSided && material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
            cache[key] = material;
            return material;
        }

        /// <summary>Материал без освещения (маркеры, вспомогательные элементы).</summary>
        public Material GetUnlit(Color color)
        {
            string key = "U|" + ColorUtility.ToHtmlStringRGBA(color);
            Material material;
            if (cache.TryGetValue(key, out material)) return material;

            material = CreateBase(unlitBase, "Universal Render Pipeline/Unlit", "Sprites/Default");
            material.name = "RuntimeUnlit_" + ColorUtility.ToHtmlStringRGB(color);
            material.color = color;
            cache[key] = material;
            return material;
        }

        private static Material CreateBase(Material baseMaterial, params string[] fallbackShaders)
        {
            if (baseMaterial != null) return new Material(baseMaterial);
            for (int i = 0; i < fallbackShaders.Length; i++)
            {
                Shader shader = Shader.Find(fallbackShaders[i]);
                if (shader != null) return new Material(shader);
            }
            Shader fallback = Shader.Find("Sprites/Default");
            return new Material(fallback != null ? fallback : Shader.Find("UI/Default"));
        }

        public void Dispose()
        {
            foreach (KeyValuePair<string, Material> pair in cache)
            {
                if (pair.Value != null) Object.Destroy(pair.Value);
            }
            cache.Clear();
        }
    }
}
