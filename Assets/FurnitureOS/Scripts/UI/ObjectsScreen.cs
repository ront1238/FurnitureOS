using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Экран 4. Коммуникации и препятствия: список объектов проекта, каталог из 14 типов,
    /// добавление, редактирование, удаление, фото и статус подтверждения размеров.
    /// </summary>
    public class ObjectsScreen : ScreenBase
    {
        public override void Build()
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null)
            {
                Ui.ShowScreen(ScreenId.Home);
                return;
            }

            BuildTopBar("Коммуникации и препятствия", Truncate(project.Name, 26), () => Ui.ShowScreen(ScreenId.Scan, ScreenId.Home));

            RectTransform bottom = BuildBottomBar(148);
            RectTransform bottomRow = StretchRow(bottom, 24f, 18f, 24f, 18f, 12f);
            UiKit.Btn(bottomRow, "Добавить объект", IconType.Plus, ButtonStyle.Secondary, OpenCatalog, 104, 30, 24, true);
            UiKit.Btn(bottomRow, "Проверка", IconType.Cube, ButtonStyle.Primary,
                () => Ui.ShowScreen(ScreenId.Preview, ScreenId.Objects), 104, 31, 24, true);

            RectTransform content = UiKit.Scroll(Root, "Scroll", 14f, new RectOffset(24, 24, 18, 34), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 128f, 0f, 148f);

            List<RoomObjectData> objects = project.Objects;
            int confirmed = 0;
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i].DimensionsConfirmed) confirmed++;
            }
            UiKit.Label(content, "Объектов: " + objects.Count + " · Подтверждено размеров: " + confirmed + " из " + objects.Count,
                25, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            if (objects.Count == 0)
            {
                BuildEmptyState(content);
                return;
            }

            for (int i = 0; i < objects.Count; i++)
            {
                BuildObjectCard(content, project, objects[i]);
            }
        }

        private void BuildEmptyState(Transform parent)
        {
            Image card = UiKit.CardGroup(parent, 14f, 26f, 26f, out RectTransform body);
            UiKit.Label(body, "Пока нет объектов", 34, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(body,
                "Добавьте коммуникации и препятствия: трубы, газовый котёл, розетки, выключатели, вентиляцию, радиатор, окно, дверь, подоконник, выступ, колонну и прочее. " +
                "Для каждого объекта указываются размеры, положение, привязка к стене, фотография и комментарий.",
                26, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            UiKit.Btn(body, "Открыть каталог объектов", IconType.Plus, ButtonStyle.Primary, OpenCatalog, 100, 31, 24, true);
        }

        private void BuildObjectCard(Transform parent, ProjectData project, RoomObjectData obj)
        {
            ObjectTypeDefinition def = Ctx.Objects.GetDefinition(obj.Type);
            Image card = UiKit.CardGroup(parent, 8f, 22f, 20f, out RectTransform body);

            // Заголовок: бейдж типа, название, тип
            RectTransform top = UiKit.Row(body, "Top", 16f);
            UiKit.TypeBadge(top, def.GetColor(), TypeSymbol(obj.Type), 70f);
            RectTransform titles = UiKit.Group(top, "Titles", 2f);
            UiKit.Layout(titles, -1f, -1f, 1f, 0f);
            titles.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            UiKit.Label(titles, obj.Name, 31, P.Text, TextAnchor.MiddleLeft, true, true);
            UiKit.Label(titles, "Тип: " + def.DisplayName, 23, P.TextSecondary, TextAnchor.MiddleLeft, false, true);

            UiKit.Label(body, "Размеры: " + MeasurementService.ObjectSizeText(obj), 26, P.Text, TextAnchor.UpperLeft, false, true);
            UiKit.Label(body, "Положение: " + MeasurementService.ObjectPositionText(obj, project.Room), 24, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            string wallText = "—";
            if (obj.NearestWallId >= 0)
            {
                int wallNumber = MeasurementService.WallNumber(project.Room, obj.NearestWallId);
                wallText = MeasurementService.FormatMm(obj.DistanceToNearestWallMm) + " · стена №" + wallNumber;
                if (obj.Attachment != null && obj.Attachment.Attached) wallText += " (привязан)";
            }
            UiKit.Label(body, "До ближайшей стены: " + wallText, 24, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            // Статусы
            RectTransform chips = UiKit.Row(body, "Chips", 8f, false);
            if (obj.DimensionsConfirmed)
            {
                UiKit.Chip(chips, "Размеры подтверждены", P.SuccessSoft, P.Success, 23, 44);
            }
            else
            {
                UiKit.Chip(chips, "Размеры не подтверждены", P.WarningSoft, P.Warning, 23, 44);
            }
            if (!string.IsNullOrEmpty(obj.PhotoFile))
            {
                UiKit.Chip(chips, "Есть фото", P.PrimarySoft, P.Primary, 23, 44);
            }
            else
            {
                UiKit.Chip(chips, "Без фото", P.SurfaceAlt, P.TextSecondary, 23, 44);
            }

            var warnings = new List<string>();
            MeasurementService.CollectObjectWarnings(project, obj, warnings);
            int shown = Mathf.Min(warnings.Count, 2);
            for (int i = 0; i < shown; i++)
            {
                UiKit.Label(body, warnings[i], 23, P.Warning, TextAnchor.UpperLeft, false, true);
            }

            if (!string.IsNullOrEmpty(obj.Comment))
            {
                UiKit.Label(body, "Комментарий: " + obj.Comment, 24, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            }

            RectTransform actions = UiKit.Row(body, "Actions", 10f);
            string objectId = obj.Id;
            string objectName = obj.Name;
            UiKit.Btn(actions, "Редактировать", IconType.Edit, ButtonStyle.Secondary, () => OpenEditor(objectId, false), 92, 28, 22, true);
            UiKit.IconBtn(actions, IconType.Trash, () => ConfirmDelete(objectId, objectName), ButtonStyle.SoftDanger, 92f, 38f, 22f);
        }

        private void OpenEditor(string objectId, bool startPhoto)
        {
            ObjectEditorPanel.Show(Ctx, Ui, objectId, startPhoto, Refresh);
        }

        private void ConfirmDelete(string objectId, string name)
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null) return;
            RoomObjectData obj = project.FindObject(objectId);
            if (obj == null)
            {
                Refresh();
                return;
            }
            string photo = obj.PhotoFile;
            string message = "Объект «" + name + "» будет удалён из проекта" + (!string.IsNullOrEmpty(photo) ? " вместе с фотографией" : "") + ".";
            Ui.ShowConfirm("Удалить объект?", message, "Удалить", () =>
            {
                string error;
                if (!Ctx.Projects.TryRemoveObject(objectId, out error))
                {
                    Toast(error ?? "Не удалось удалить объект.", ToastKind.Error);
                    return;
                }
                if (!string.IsNullOrEmpty(photo)) Ctx.Photos.DeletePhoto(Ctx.Projects.Current.Id, photo);
                Toast("Объект удалён.", ToastKind.Success);
                Refresh();
            }, true);
        }

        // ---------- Каталог объектов ----------

        private void OpenCatalog()
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null) return;

            RectTransform root = Ui.CreateModalRoot("CatalogSheet");
            Image sheet = UiKit.Panel(root, "Sheet", P.Surface, 28);
            RectTransform sheetRt = sheet.rectTransform;
            sheetRt.anchorMin = new Vector2(0f, 0f);
            sheetRt.anchorMax = new Vector2(1f, 1f);
            sheetRt.offsetMin = new Vector2(0f, 0f);
            sheetRt.offsetMax = new Vector2(0f, -56f);
            sheet.raycastTarget = true;

            RectTransform header = UiKit.DockTop(sheetRt, 0f, 100f, 24f, 20f);
            Text title = UiKit.Label(header, "Каталог объектов", 34, P.Text, TextAnchor.MiddleLeft, true, false);
            UiKit.Stretch(title.rectTransform, 4f, 0f, 92f, 0f);
            Button close = UiKit.IconBtn(header, IconType.Close, () => Ui.CloseModal(root), ButtonStyle.Secondary, 76f, 34f, 22f);
            RectTransform closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.anchoredPosition = Vector2.zero;
            closeRt.sizeDelta = new Vector2(76f, 76f);

            RectTransform content = UiKit.Scroll(sheetRt, "CatalogScroll", 10f, new RectOffset(24, 24, 8, 28), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 100f, 0f, 0f);

            List<ObjectTypeDefinition> defs = Ctx.Objects.Catalog.GetAllInDisplayOrder();
            for (int i = 0; i < defs.Count; i++)
            {
                ObjectTypeDefinition def = defs[i];
                Image row = UiKit.Panel(content, "Type_" + def.Type, P.SurfaceAlt, 20);
                row.raycastTarget = true;
                var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(16, 16, 14, 14);
                hlg.spacing = 16f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = false;
                hlg.childAlignment = TextAnchor.MiddleLeft;

                var button = row.gameObject.AddComponent<Button>();
                UiKit.ConfigureButton(button, row);

                UiKit.TypeBadge(row.transform, def.GetColor(), TypeSymbol(def.Type), 68f);
                RectTransform texts = UiKit.Group(row.transform, "Texts", 2f);
                UiKit.Layout(texts, -1f, -1f, 1f, 0f);
                texts.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
                UiKit.Label(texts, def.DisplayName, 30, P.Text, TextAnchor.MiddleLeft, false, true);
                UiKit.Label(texts, "По умолчанию: " + CatalogDefaultSizeText(def), 23, P.TextSecondary, TextAnchor.MiddleLeft, false, true);
                Image chevron = UiKit.Icon(row.transform, IconType.ChevronRight, 32f, P.TextMuted);
                UiKit.Layout(chevron, 32f, 32f, 0f, 0f, 32f, 32f);

                ObjectType type = def.Type;
                button.onClick.AddListener(() =>
                {
                    Ui.CloseModal(root);
                    OnPickType(type);
                });
            }
        }

        private void OnPickType(ObjectType type)
        {
            RoomObjectData added;
            string error;
            if (!Ctx.Projects.TryAddObject(type, out added, out error))
            {
                Toast(error ?? "Не удалось добавить объект.", ToastKind.Error);
                return;
            }
            // Сразу открываем редактор, чтобы пользователь указал размеры и положение.
            OpenEditor(added.Id, false);
        }

        public static string TypeSymbol(ObjectType type)
        {
            switch (type)
            {
                case ObjectType.WaterPipe: return "В";
                case ObjectType.SewerPipe: return "К";
                case ObjectType.GasPipe: return "Г";
                case ObjectType.GasBoiler: return "К";
                case ObjectType.Socket: return "Р";
                case ObjectType.Switch: return "В";
                case ObjectType.Ventilation: return "В";
                case ObjectType.Radiator: return "Р";
                case ObjectType.Window: return "О";
                case ObjectType.Door: return "Д";
                case ObjectType.WindowSill: return "П";
                case ObjectType.Ledge: return "В";
                case ObjectType.Column: return "К";
                default: return "П";
            }
        }

        public static string CatalogDefaultSizeText(ObjectTypeDefinition def)
        {
            if (def.IsPipe)
            {
                return "Ø " + Mm(def.DefaultDiameterMm) + " · длина " + Mm(def.DefaultHeightMm);
            }
            return Mm(def.DefaultWidthMm) + " × " + Mm(def.DefaultHeightMm) + " × " + Mm(def.DefaultDepthMm);
        }
    }
}
