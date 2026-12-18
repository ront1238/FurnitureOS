using System;
using System.Collections.Generic;
using UnityEngine;
using FurnitureOS.Projects;

namespace FurnitureOS.Objects
{
    /// <summary>Описание типа объекта каталога (коммуникации и препятствия).</summary>
    [Serializable]
    public class ObjectTypeDefinition
    {
        public ObjectType Type;
        public string DisplayName;
        public float DefaultWidthMm;
        public float DefaultHeightMm;
        public float DefaultDepthMm;
        public float DefaultDiameterMm;

        /// <summary>Высота нижней грани над полом по умолчанию, мм.</summary>
        public float DefaultBottomMm;

        public bool DefaultWallAttached;
        public bool IsPipe;
        public bool IsOpening;

        /// <summary>Цвет объекта в 3D/2D в формате #RRGGBB.</summary>
        public string ColorHex = "#8D99AE";

        public Color GetColor()
        {
            Color color;
            if (!string.IsNullOrEmpty(ColorHex) && ColorUtility.TryParseHtmlString(ColorHex, out color)) return color;
            return new Color(0.55f, 0.6f, 0.68f, 1f);
        }

        public ObjectTypeDefinition Clone()
        {
            return (ObjectTypeDefinition)MemberwiseClone();
        }
    }

    /// <summary>
    /// Каталог типов объектов. Хранится как ScriptableObject-ассет и при отсутствии
    /// ассета заменяется встроенным набором по умолчанию (ObjectCatalog.CreateDefault).
    /// </summary>
    [CreateAssetMenu(fileName = "ObjectCatalog", menuName = "FurnitureOS/Object Catalog")]
    public class ObjectCatalog : ScriptableObject
    {
        public List<ObjectTypeDefinition> Entries = new List<ObjectTypeDefinition>();

        public static ObjectCatalog CreateDefault()
        {
            var catalog = CreateInstance<ObjectCatalog>();
            catalog.Entries = ObjectCatalogDefaults.CreateEntries();
            catalog.name = "ObjectCatalog";
            return catalog;
        }

        /// <summary>Возвращает описание типа. Для неизвестного типа возвращает безопасный вариант «Прочее».</summary>
        public ObjectTypeDefinition Find(ObjectType type)
        {
            if (Entries != null)
            {
                for (int i = 0; i < Entries.Count; i++)
                {
                    if (Entries[i] != null && Entries[i].Type == type) return Entries[i];
                }
            }
            return ObjectCatalogDefaults.CreateEntry(type);
        }

        public List<ObjectTypeDefinition> GetAllInDisplayOrder()
        {
            return ObjectCatalogDefaults.CreateEntries();
        }
    }

    /// <summary>Встроенный каталог по умолчанию (14 типов из технического задания).</summary>
    public static class ObjectCatalogDefaults
    {
        public static List<ObjectTypeDefinition> CreateEntries()
        {
            return new List<ObjectTypeDefinition>
            {
                Def(ObjectType.WaterPipe, "Водопроводная труба", 20, 600, 20, 20, 0, true, true, false, "#2F80ED"),
                Def(ObjectType.SewerPipe, "Канализационная труба", 110, 500, 110, 110, 0, true, true, false, "#8D6E63"),
                Def(ObjectType.GasPipe, "Газовая труба", 25, 600, 25, 25, 0, true, true, false, "#E8B923"),
                Def(ObjectType.GasBoiler, "Газовый котёл", 400, 650, 300, 0, 800, true, false, false, "#E07A2F"),
                Def(ObjectType.Socket, "Розетка", 80, 80, 12, 0, 260, true, false, false, "#7F8C9A"),
                Def(ObjectType.Switch, "Выключатель", 80, 80, 12, 0, 860, true, false, false, "#95A5B3"),
                Def(ObjectType.Ventilation, "Вентиляция", 200, 200, 160, 0, 2100, true, false, false, "#2A9D8F"),
                Def(ObjectType.Radiator, "Радиатор", 800, 500, 100, 0, 150, true, false, false, "#B8C2CC"),
                Def(ObjectType.Window, "Окно", 1200, 1400, 80, 0, 900, true, false, true, "#3D8BD9"),
                Def(ObjectType.Door, "Дверь", 900, 2000, 80, 0, 0, true, false, true, "#A1663A"),
                Def(ObjectType.WindowSill, "Подоконник", 1200, 30, 300, 0, 900, true, false, false, "#C8A06A"),
                Def(ObjectType.Ledge, "Выступ", 600, 1000, 200, 0, 0, true, false, false, "#7D8A99"),
                Def(ObjectType.Column, "Колонна", 300, 2700, 300, 0, 0, false, false, false, "#6F7B88"),
                Def(ObjectType.Other, "Прочее", 300, 300, 150, 0, 0, false, false, false, "#9B7EDE")
            };
        }

        public static ObjectTypeDefinition CreateEntry(ObjectType type)
        {
            List<ObjectTypeDefinition> entries = CreateEntries();
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Type == type) return entries[i].Clone();
            }
            return entries[entries.Count - 1].Clone(); // «Прочее»
        }

        private static ObjectTypeDefinition Def(ObjectType type, string name, float w, float h, float d, float dia,
            float bottom, bool attached, bool pipe, bool opening, string colorHex)
        {
            return new ObjectTypeDefinition
            {
                Type = type,
                DisplayName = name,
                DefaultWidthMm = w,
                DefaultHeightMm = h,
                DefaultDepthMm = d,
                DefaultDiameterMm = dia,
                DefaultBottomMm = bottom,
                DefaultWallAttached = attached,
                IsPipe = pipe,
                IsOpening = opening,
                ColorHex = colorHex
            };
        }
    }
}
