using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.Core;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Модальный редактор объекта: название, привязка к стене или свободные координаты,
    /// размеры (для труб — диаметр/длина/ориентация), подтверждение размеров, фотография
    /// и комментарий. Изменения применяются только по кнопке «Сохранить».
    /// </summary>
    public class ObjectEditorPanel
    {
        private readonly AppServices ctx;
        private readonly UIManager ui;
        private readonly string projectId;
        private readonly string objectId;
        private readonly Action onFinished;
        private readonly RoomObjectData working;
        private readonly string originalPhotoFile;
        private readonly List<string> pendingNewPhotos = new List<string>();

        private RectTransform root;
        private Image card;
        private RectTransform photoOverlay;
        private Texture2D previewTexture;

        private UiInput nameInput;
        private UiInput commentInput;
        private UiInput offsetInput;
        private UiInput elevationInput;
        private UiInput freeXInput;
        private UiInput freeYInput;
        private UiInput freeZInput;
        private UiInput widthInput;
        private UiInput heightInput;
        private UiInput depthInput;
        private UiInput diameterInput;
        private UiInput pipeLengthInput;
        private WebcamCaptureController webcamController;

        private UiPalette P
        {
            get { return UiKit.Palette; }
        }

        private ObjectEditorPanel(AppServices ctx, UIManager ui, string projectId, RoomObjectData source, Action onFinished)
        {
            this.ctx = ctx;
            this.ui = ui;
            this.projectId = projectId;
            objectId = source.Id;
            this.onFinished = onFinished;
            working = source.Clone();
            originalPhotoFile = source.PhotoFile;
        }

        public static void Show(AppServices ctx, UIManager ui, string objectId, bool startPhoto, Action onFinished)
        {
            ProjectData project = ctx.Projects.Current;
            if (project == null) return;
            RoomObjectData source = project.FindObject(objectId);
            if (source == null) return;

            var panel = new ObjectEditorPanel(ctx, ui, project.Id, source, onFinished);
            panel.BuildRoot();
            if (startPhoto) panel.OpenPhotoCapture();
        }

        private void BuildRoot()
        {
            root = ui.CreateModalRoot("ObjectEditor");
            BuildCard();
        }

        private void BuildCard()
        {
            UiPalette p = P;
            card = UiKit.Panel(root, "EditorCard", p.Surface, 28);
            UiKit.Stretch(card.rectTransform, 0f, 56f, 0f, 0f);
            card.raycastTarget = true;
            RectTransform cardRt = card.rectTransform;

            // Заголовок
            RectTransform header = UiKit.DockTop(cardRt, 0f, 100f, 24f, 20f);
            Text title = UiKit.Label(header, "Объект", 34, p.Text, TextAnchor.MiddleLeft, true, false);
            UiKit.Stretch(title.rectTransform, 4f, 0f, 92f, 0f);
            Button close = UiKit.IconBtn(header, IconType.Close, Cancel, ButtonStyle.Secondary, 76f, 34f, 22f);
            RectTransform closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.anchoredPosition = Vector2.zero;
            closeRt.sizeDelta = new Vector2(76f, 76f);

            // Нижняя панель кнопок
            RectTransform bottom = UiKit.DockBottom(cardRt, 0f, 132f, 24f, 24f);
            RectTransform bottomRow = UiKit.Row(bottom, "Buttons", 12f);
            UiKit.Stretch(bottomRow, 0f, 16f, 0f, 16f);
            UiKit.Btn(bottomRow, "Отмена", IconType.None, ButtonStyle.Secondary, Cancel, 96, 30, 22, true);
            UiKit.Btn(bottomRow, "Сохранить", IconType.Check, ButtonStyle.Primary, Save, 96, 30, 22, true);

            // Прокручиваемое содержимое
            RectTransform content = UiKit.Scroll(cardRt, "EditorScroll", 14f, new RectOffset(24, 24, 14, 28), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 100f, 0f, 132f);

            nameInput = null; commentInput = null; offsetInput = null; elevationInput = null;
            freeXInput = null; freeYInput = null; freeZInput = null;
            widthInput = null; heightInput = null; depthInput = null; diameterInput = null; pipeLengthInput = null;

            ProjectData project = ctx.Projects.Current;
            RoomGeometryData room = project.Room;
            ObjectTypeDefinition def = ctx.Objects.GetDefinition(working.Type);
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);

            // 1. Основное
            Image mainCard = UiKit.CardGroup(content, 12f, 22f, 20f, out RectTransform mainBody);
            nameInput = UiKit.Input(mainBody, "Название", working.Name, "Название объекта", InputField.ContentType.Standard, 92);
            UiKit.Label(mainBody, "Тип: " + def.DisplayName, 25, p.TextSecondary, TextAnchor.UpperLeft, false, true);

            // 2. Расположение
            Image attachCard = UiKit.CardGroup(content, 12f, 22f, 20f, out RectTransform attachBody);
            UiKit.Label(attachBody, "Расположение", 30, p.Text, TextAnchor.UpperLeft, true, true);
            bool attached = working.Attachment != null && working.Attachment.Attached;
            if (working.Attachment == null) working.Attachment = new WallAttachment();

            if (walls.Count == 0)
            {
                UiKit.Label(attachBody,
                    "Стены ещё не заданы. Объект размещается по координатам X, Y, Z. Привязка к стене станет доступна после построения контура помещения.",
                    24, p.TextMuted, TextAnchor.UpperLeft, false, true);
            }
            else
            {
                RectTransform seg = UiKit.Row(attachBody, "AttachMode", 10f);
                UiKit.Btn(seg, "К стене", IconType.Ruler, attached ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary, () =>
                {
                    if (working.Attachment.Attached) return;
                    ReadBack(false, out _);
                    RoomWall nearest = ObjectManager.FindNearestWall(room, new Vector2(working.PositionMm.x, working.PositionMm.z));
                    string error;
                    ObjectAttachmentMath.TryAttachPreservingPosition(working, room, nearest != null ? nearest.Id : walls[0].Id, out error);
                    Rebuild();
                }, 84, 28, 22, true);
                UiKit.Btn(seg, "Свободно", IconType.Cube, !attached ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary, () =>
                {
                    if (!working.Attachment.Attached) return;
                    ReadBack(false, out _);
                    ObjectAttachmentMath.DetachKeepingPosition(working);
                    Rebuild();
                }, 84, 28, 22, true);
            }

            if (attached && walls.Count > 0)
            {
                int wallIndex = 0;
                for (int i = 0; i < walls.Count; i++)
                {
                    if (walls[i].Id == working.Attachment.WallId)
                    {
                        wallIndex = i;
                        break;
                    }
                }
                RoomWall wall = walls[wallIndex];
                if (wall.Id != working.Attachment.WallId)
                {
                    working.Attachment.WallId = wall.Id;
                    working.Attachment.OffsetAlongWallMm = Mathf.Clamp(working.Attachment.OffsetAlongWallMm, 0f, wall.LengthMm);
                    ObjectAttachmentMath.ApplyAttachment(working, room);
                }

                RectTransform wallRow = UiKit.Row(attachBody, "WallRow", 10f);
                UiKit.IconBtn(wallRow, IconType.Back, () => CycleWall(-1), ButtonStyle.Secondary, 84f, 36f, 22f);
                Image wallLabelBg = UiKit.Panel(wallRow, "WallLabel", p.SurfaceAlt, 20);
                UiKit.Layout(wallLabelBg, -1f, 84f, 1f, -1f, -1f, 84f);
                Text wallText = UiKit.Label(wallLabelBg.transform,
                    "Стена №" + (wallIndex + 1) + " из " + walls.Count + " · длина " + MeasurementService.FormatMm(wall.LengthMm),
                    26, p.Text, TextAnchor.MiddleCenter, false, false);
                UiKit.Stretch(wallText.rectTransform, 12f, 0f, 12f, 0f);
                UiKit.IconBtn(wallRow, IconType.ChevronRight, () => CycleWall(1), ButtonStyle.Secondary, 84f, 36f, 22f);

                int startPointNumber = room.IndexOfPoint(wall.StartPointId) + 1;
                offsetInput = UiKit.Input(attachBody, "Отступ от угла стены до центра, мм",
                    ParseUtil.FormatForInput(working.Attachment.OffsetAlongWallMm), "", InputField.ContentType.DecimalNumber, 92, false,
                    "От 0 до " + MeasurementService.FormatMm(wall.LengthMm) + ". Отсчёт от начала стены — точка №" + startPointNumber + ".");
                elevationInput = UiKit.Input(attachBody, "Высота центра над полом, мм",
                    ParseUtil.FormatForInput(working.Attachment.ElevationMm), "", InputField.ContentType.DecimalNumber, 92, false,
                    "Нижняя грань объекта: " + MeasurementService.FormatMm(working.Attachment.ElevationMm - working.HeightMm * 0.5f) + ".");
                UiKit.Label(attachBody,
                    "X и Z вычисляются автоматически: X " + MeasurementService.FormatMm(working.PositionMm.x) +
                    " · Z " + MeasurementService.FormatMm(working.PositionMm.z) + " (центр объекта). Задняя грань прилегает к плоскости стены.",
                    24, p.TextMuted, TextAnchor.UpperLeft, false, true);
            }
            else
            {
                RectTransform posRow = UiKit.Row(attachBody, "PosRow", 10f);
                freeXInput = UiKit.Input(posRow, "X, мм", ParseUtil.FormatForInput(working.PositionMm.x), "", InputField.ContentType.DecimalNumber, 92);
                UiKit.Layout(freeXInput.Root, -1f, -1f, 1f, 0f);
                freeYInput = UiKit.Input(posRow, "Y (центр), мм", ParseUtil.FormatForInput(working.PositionMm.y), "", InputField.ContentType.DecimalNumber, 92);
                UiKit.Layout(freeYInput.Root, -1f, -1f, 1f, 0f);
                freeZInput = UiKit.Input(posRow, "Z, мм", ParseUtil.FormatForInput(working.PositionMm.z), "", InputField.ContentType.DecimalNumber, 92);
                UiKit.Layout(freeZInput.Root, -1f, -1f, 1f, 0f);
                UiKit.Label(attachBody,
                    "Координаты центра объекта в системе помещения: X — вправо, Y — вверх (пол на 0), Z — вглубь. Свободный объект ориентирован по осям комнаты.",
                    24, p.TextMuted, TextAnchor.UpperLeft, false, true);
            }

            // 3. Размеры
            Image dimsCard = UiKit.CardGroup(content, 12f, 22f, 20f, out RectTransform dimsBody);
            UiKit.Label(dimsBody, "Размеры", 30, p.Text, TextAnchor.UpperLeft, true, true);
            if (def.IsPipe)
            {
                bool horizontal = MeasurementService.IsPipeHorizontal(working);
                diameterInput = UiKit.Input(dimsBody, "Диаметр, мм", ParseUtil.FormatForInput(working.DiameterMm), "",
                    InputField.ContentType.DecimalNumber, 92, false, "От 1 до 2 000 мм. Сечение трубы.");
                RectTransform orient = UiKit.Row(dimsBody, "Orientation", 10f);
                UiKit.Btn(orient, "Вертикальная", IconType.None, !horizontal ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary,
                    () => SetPipeOrientation(false), 84, 28, 22, true);
                UiKit.Btn(orient, "Горизонтальная", IconType.None, horizontal ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary,
                    () => SetPipeOrientation(true), 84, 28, 22, true);
                float length = horizontal ? working.WidthMm : working.HeightMm;
                pipeLengthInput = UiKit.Input(dimsBody, horizontal ? "Длина вдоль стены, мм" : "Длина по высоте, мм",
                    ParseUtil.FormatForInput(length), "", InputField.ContentType.DecimalNumber, 92, false,
                    horizontal
                        ? "Горизонтальный участок трубы вдоль стены. Задняя грань прилегает к стене."
                        : "Вертикальный участок трубы (стояк). Центр по высоте — в поле «Высота центра».");
                UiKit.Label(dimsBody,
                    "Габаритный контур: " + MeasurementService.FormatMm(working.WidthMm) + " × " +
                    MeasurementService.FormatMm(working.HeightMm) + " × " + MeasurementService.FormatMm(working.DepthMm),
                    23, p.TextMuted, TextAnchor.UpperLeft, false, true);
            }
            else
            {
                widthInput = UiKit.Input(dimsBody, "Ширина (вдоль стены), мм", ParseUtil.FormatForInput(working.WidthMm), "", InputField.ContentType.DecimalNumber, 92);
                heightInput = UiKit.Input(dimsBody, "Высота, мм", ParseUtil.FormatForInput(working.HeightMm), "", InputField.ContentType.DecimalNumber, 92);
                depthInput = UiKit.Input(dimsBody, "Глубина (выступ от стены), мм", ParseUtil.FormatForInput(working.DepthMm), "", InputField.ContentType.DecimalNumber, 92, false,
                    def.IsOpening ? "Для окон и дверей глубина — условная толщина блока, отображаемого на стене." : "Глубина — размер от стены внутрь помещения.");
            }

            string wallDistance = "До ближайшей стены: —";
            if (working.NearestWallId >= 0)
            {
                int number = MeasurementService.WallNumber(room, working.NearestWallId);
                wallDistance = "До ближайшей стены: " + MeasurementService.FormatMm(working.DistanceToNearestWallMm) +
                               (number > 0 ? " (стена №" + number + ")" : "");
            }
            UiKit.Label(dimsBody, wallDistance + ". Значение пересчитывается при сохранении. Источник размеров: ручной замер.",
                24, p.TextSecondary, TextAnchor.UpperLeft, false, true);

            // 4. Подтверждение размеров
            UiKit.CheckRow(content, "Размеры подтверждены",
                "Подтверждайте после проверки рулеткой или контрольным замером. Неподтверждённые размеры попадают в список замечаний.",
                working.DimensionsConfirmed, value =>
                {
                    ReadBack(false, out _);
                    working.DimensionsConfirmed = value;
                });

            // 5. Фотография
            Image photoCard = UiKit.CardGroup(content, 12f, 22f, 20f, out RectTransform photoBody);
            UiKit.Label(photoBody, "Фотография объекта", 30, p.Text, TextAnchor.UpperLeft, true, true);
            if (!string.IsNullOrEmpty(working.PhotoFile))
            {
                byte[] bytes = ctx.Photos.LoadPhoto(projectId, working.PhotoFile);
                Texture2D texture = PhotoManager.Decode(bytes);
                RectTransform frame = UiKit.NewRect("PhotoFrame", photoBody);
                UiKit.Layout(frame, -1f, 320f, -1f, -1f, -1f, 320f);
                Image frameBg = UiKit.Panel(frame, "Bg", p.SurfaceAlt, 20);
                UiKit.Stretch(frameBg.rectTransform);
                if (texture != null)
                {
                    previewTexture = texture;
                    RectTransform rawRt = UiKit.NewRect("Photo", frame);
                    UiKit.Stretch(rawRt, 8f, 8f, 8f, 8f);
                    var raw = rawRt.gameObject.AddComponent<RawImage>();
                    raw.texture = texture;
                    raw.raycastTarget = false;
                    var fitter = rawRt.gameObject.AddComponent<AspectRatioFitter>();
                    fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                    fitter.aspectRatio = (float)texture.width / Mathf.Max(1, texture.height);
                }
                else
                {
                    Text error = UiKit.Label(frame, "Не удалось загрузить фотографию", 25, p.TextSecondary, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch(error.rectTransform, 16f, 16f, 16f, 16f);
                }

                RectTransform photoRow = UiKit.Row(photoBody, "PhotoActions", 10f);
                UiKit.Btn(photoRow, "Переснять", IconType.Camera, ButtonStyle.Secondary, OpenPhotoCapture, 92, 28, 22, true);
                UiKit.IconBtn(photoRow, IconType.Trash, RemovePhoto, ButtonStyle.SoftDanger, 92f, 38f, 22f);
            }
            else
            {
                UiKit.Label(photoBody, "Фото не добавлено. Снимок сохраняется в папке проекта и встраивается в экспортируемый JSON.",
                    24, p.TextMuted, TextAnchor.UpperLeft, false, true);
                UiKit.Btn(photoBody, "Сделать фото", IconType.Camera, ButtonStyle.Primary, OpenPhotoCapture, 96, 30, 22, true);
            }

            // 6. Комментарий
            Image commentCard = UiKit.CardGroup(content, 12f, 22f, 20f, out RectTransform commentBody);
            commentInput = UiKit.Input(commentBody, "Комментарий", working.Comment, "Например: стояк перекрывается коробом, розетка переносится",
                InputField.ContentType.Standard, 140, true);
        }

        private void Rebuild()
        {
            ReadBack(false, out _);
            if (previewTexture != null)
            {
                UnityEngine.Object.Destroy(previewTexture);
                previewTexture = null;
            }
            if (card != null)
            {
                UnityEngine.Object.Destroy(card.gameObject);
                card = null;
            }
            BuildCard();
        }

        // ---------- Чтение полей ----------

        private bool ReadBack(bool strict, out string error)
        {
            error = null;
            ProjectData project = ctx.Projects.Current;
            if (project == null)
            {
                error = "Проект не открыт.";
                return false;
            }
            RoomGeometryData room = project.Room;
            ObjectTypeDefinition def = ctx.Objects.GetDefinition(working.Type);

            if (nameInput != null)
            {
                string n = nameInput.Value.Trim();
                if (n.Length == 0)
                {
                    if (strict)
                    {
                        error = "Укажите название объекта.";
                        return false;
                    }
                }
                else
                {
                    working.Name = n;
                }
            }
            if (commentInput != null) working.Comment = commentInput.Value;

            // Размеры
            if (def.IsPipe)
            {
                bool horizontal = working.WidthMm > working.HeightMm;
                float diameter, length;
                if (!TryParseStrict(diameterInput, strict, "Диаметр трубы", 1f, RoomLimits.MaxDiameterMm, out diameter, ref error)) return false;
                if (!TryParseStrict(pipeLengthInput, strict, "Длина трубы", 1f, RoomLimits.MaxObjectDimensionMm, out length, ref error)) return false;
                if (diameter > 0f && length > 0f && diameter <= RoomLimits.MaxDiameterMm && length <= RoomLimits.MaxObjectDimensionMm)
                {
                    working.DiameterMm = diameter;
                    if (horizontal)
                    {
                        working.WidthMm = length;
                        working.HeightMm = diameter;
                        working.DepthMm = diameter;
                    }
                    else
                    {
                        working.HeightMm = length;
                        working.WidthMm = diameter;
                        working.DepthMm = diameter;
                    }
                }
                else if (strict)
                {
                    if (string.IsNullOrEmpty(error)) error = "Проверьте диаметр и длину трубы.";
                    return false;
                }
            }
            else
            {
                float w, h, d;
                if (!TryParseStrict(widthInput, strict, "Ширина", 1f, RoomLimits.MaxObjectDimensionMm, out w, ref error)) return false;
                if (!TryParseStrict(heightInput, strict, "Высота", 1f, RoomLimits.MaxObjectDimensionMm, out h, ref error)) return false;
                if (!TryParseStrict(depthInput, strict, "Глубина", 1f, RoomLimits.MaxObjectDimensionMm, out d, ref error)) return false;
                if (w > 0f) working.WidthMm = w;
                if (h > 0f) working.HeightMm = h;
                if (d > 0f) working.DepthMm = d;
                working.DiameterMm = 0f;
            }

            // Положение
            if (working.Attachment.Attached)
            {
                RoomWall wall = RoomGeometryMath.FindWall(room, working.Attachment.WallId);
                float offset, elevation;
                bool offsetOk = TryParse(offsetInput, out offset);
                bool elevationOk = TryParse(elevationInput, out elevation);
                if (strict && (!offsetOk || !elevationOk))
                {
                    error = "Введите отступ от угла и высоту центра числами (мм).";
                    return false;
                }
                if (wall == null)
                {
                    if (strict)
                    {
                        error = "Стена для привязки не найдена. Выберите другую стену или свободное размещение.";
                        return false;
                    }
                }
                else
                {
                    if (strict && (offset < -0.001f || offset > wall.LengthMm + 0.001f))
                    {
                        error = "Отступ от угла стены должен быть от 0 до " + MeasurementService.FormatMm(wall.LengthMm) + ".";
                        return false;
                    }
                    if (offsetOk) working.Attachment.OffsetAlongWallMm = Mathf.Clamp(offset, 0f, wall.LengthMm);
                    if (elevationOk) working.Attachment.ElevationMm = elevation;
                    ObjectAttachmentMath.ApplyAttachment(working, room);
                    working.Attachment.ElevationMm = working.PositionMm.y;
                }
            }
            else
            {
                float x, y, z;
                bool xOk = TryParse(freeXInput, out x);
                bool yOk = TryParse(freeYInput, out y);
                bool zOk = TryParse(freeZInput, out z);
                if (strict && (!xOk || !yOk || !zOk))
                {
                    error = "Введите координаты X, Y, Z числами (мм).";
                    return false;
                }
                working.PositionMm = new Vector3(
                    xOk ? x : working.PositionMm.x,
                    yOk ? y : working.PositionMm.y,
                    zOk ? z : working.PositionMm.z);
                working.Attachment.ElevationMm = working.PositionMm.y;
            }
            return true;
        }

        private static bool TryParse(UiInput input, out float value)
        {
            value = 0f;
            if (input == null) return false;
            return ParseUtil.TryParseMm(input.Value, out value) && RoomGeometryMath.IsFinite(value);
        }

        private static bool TryParseStrict(UiInput input, bool strict, string label, float min, float max, out float value, ref string error)
        {
            value = 0f;
            if (input == null) return true;
            bool ok = TryParse(input, out value) && value >= min && value <= max;
            if (ok) return true;
            value = 0f;
            if (strict)
            {
                if (string.IsNullOrEmpty(error))
                {
                    error = "«" + label + "»: введите число от " + MeasurementService.FormatNumber(min, "#,0.#") +
                            " до " + MeasurementService.FormatMm(max) + ".";
                }
                return false;
            }
            return true; // нестрогий режим: некорректное поле просто игнорируется
        }

        // ---------- Действия ----------

        private void CycleWall(int delta)
        {
            ReadBack(false, out _);
            RoomGeometryData room = ctx.Projects.Current.Room;
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);
            if (walls.Count == 0) return;
            int index = 0;
            for (int i = 0; i < walls.Count; i++)
            {
                if (walls[i].Id == working.Attachment.WallId)
                {
                    index = i;
                    break;
                }
            }
            index = ((index + delta) % walls.Count + walls.Count) % walls.Count;
            RoomWall wall = walls[index];
            working.Attachment.WallId = wall.Id;
            working.Attachment.OffsetAlongWallMm = Mathf.Clamp(working.Attachment.OffsetAlongWallMm, 0f, wall.LengthMm);
            working.Attachment.ElevationMm = working.PositionMm.y;
            ObjectAttachmentMath.ApplyAttachment(working, room);
            Rebuild();
        }

        private void SetPipeOrientation(bool horizontal)
        {
            ReadBack(false, out _);
            bool current = working.WidthMm > working.HeightMm;
            if (current == horizontal) return;
            float length = current ? working.WidthMm : working.HeightMm;
            float diameter = Mathf.Max(working.DiameterMm, 1f);
            if (length <= 0f) length = 500f;
            if (horizontal)
            {
                working.WidthMm = length;
                working.HeightMm = diameter;
                working.DepthMm = diameter;
            }
            else
            {
                working.HeightMm = length;
                working.WidthMm = diameter;
                working.DepthMm = diameter;
            }
            Rebuild();
        }

        private void Save()
        {
            string error;
            if (!ReadBack(true, out error))
            {
                ui.ShowToast(error ?? "Проверьте введённые данные.", ToastKind.Error);
                return;
            }
            if (!ctx.Projects.TryUpdateObject(working, out error))
            {
                ui.ShowToast(error ?? "Не удалось сохранить объект.", ToastKind.Error);
                return;
            }

            // Чистим файлы фотографий, которые больше не используются.
            if (!string.IsNullOrEmpty(originalPhotoFile) && originalPhotoFile != working.PhotoFile)
            {
                ctx.Photos.DeletePhoto(projectId, originalPhotoFile);
            }
            for (int i = 0; i < pendingNewPhotos.Count; i++)
            {
                if (pendingNewPhotos[i] != working.PhotoFile) ctx.Photos.DeletePhoto(projectId, pendingNewPhotos[i]);
            }
            pendingNewPhotos.Clear();

            ui.ShowToast("Объект сохранён.", ToastKind.Success);
            Close();
            if (onFinished != null) onFinished();
        }

        private void Cancel()
        {
            for (int i = 0; i < pendingNewPhotos.Count; i++)
            {
                ctx.Photos.DeletePhoto(projectId, pendingNewPhotos[i]);
            }
            pendingNewPhotos.Clear();
            Close();
            if (onFinished != null) onFinished();
        }

        private void Close()
        {
            ClosePhotoCapture();
            if (previewTexture != null)
            {
                UnityEngine.Object.Destroy(previewTexture);
                previewTexture = null;
            }
            if (root != null)
            {
                ui.CloseModal(root);
                root = null;
            }
        }

        // ---------- Фотография ----------

        private void RemovePhoto()
        {
            ReadBack(false, out _);
            working.PhotoFile = null;
            Rebuild();
        }

        private void OpenPhotoCapture()
        {
            if (root == null || photoOverlay != null) return;

            photoOverlay = UiKit.NewRect("PhotoCapture", root);
            UiKit.Stretch(photoOverlay);
            Image bg = UiKit.Panel(photoOverlay, "Bg", new Color(0.03f, 0.05f, 0.08f, 0.97f), 0);
            UiKit.Stretch(bg.rectTransform);
            bg.raycastTarget = true;

            Text title = UiKit.Label(photoOverlay, "Фотография объекта", 32, Color.white, TextAnchor.MiddleLeft, true, false);
            UiKit.DockTop(title.rectTransform, 28f, 72f, 32f, 32f);

            RectTransform previewArea = UiKit.NewRect("PreviewArea", photoOverlay);
            UiKit.Stretch(previewArea, 24f, 116f, 24f, 250f);
            Image previewBg = UiKit.Panel(previewArea, "Bg", new Color(1f, 1f, 1f, 0.06f), 24);
            UiKit.Stretch(previewBg.rectTransform);

            RectTransform rawRt = UiKit.NewRect("Webcam", previewArea);
            UiKit.Stretch(rawRt, 8f, 8f, 8f, 8f);
            var raw = rawRt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.color = Color.white;
            var fitter = rawRt.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 4f / 3f;

            Text status = UiKit.Label(photoOverlay, "Запуск камеры…", 25, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.DockBottom(status.rectTransform, 180f, 92f, 24f, 24f);

            RectTransform bar = UiKit.Row(photoOverlay, "PhotoBar", 12f);
            UiKit.DockBottom(bar, 40f, 100f, 24f, 24f);

            WebcamCaptureController controller = null;
            UiKit.Btn(bar, "Отмена", IconType.None, ButtonStyle.Secondary, ClosePhotoCapture, 96, 30, 22, true);
            UiKit.Btn(bar, "Снять", IconType.Camera, ButtonStyle.Primary, () =>
            {
                if (controller != null) controller.Capture();
            }, 96, 30, 22, true);

            controller = photoOverlay.gameObject.AddComponent<WebcamCaptureController>();
            controller.preview = raw;
            controller.previewFitter = fitter;
            controller.statusLabel = status;
            controller.onError = message =>
            {
                if (status != null)
                {
                    status.text = message;
                    status.color = new Color(1f, 0.58f, 0.58f, 1f);
                }
            };
            controller.onCaptured = texture =>
            {
                ClosePhotoCapture();
                OnPhotoCaptured(texture);
            };
            webcamController = controller;
            controller.Begin();
        }

        private void ClosePhotoCapture()
        {
            webcamController = null;
            if (photoOverlay != null)
            {
                UnityEngine.Object.Destroy(photoOverlay.gameObject);
                photoOverlay = null;
            }
        }

        private void OnPhotoCaptured(Texture2D texture)
        {
            try
            {
                byte[] jpeg = ctx.Photos.EncodeJpeg(texture);
                if (jpeg == null || jpeg.Length == 0)
                {
                    ui.ShowToast("Не удалось закодировать фотографию.", ToastKind.Error);
                    return;
                }
                string relative = ctx.Photos.SavePhoto(projectId, jpeg);
                pendingNewPhotos.Add(relative);
                ReadBack(false, out _);
                working.PhotoFile = relative;
                Rebuild();
                ui.ShowToast("Фотография добавлена. Нажмите «Сохранить», чтобы применить изменения.", ToastKind.Info);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                ui.ShowToast("Не удалось сохранить фотографию: " + e.Message, ToastKind.Error);
            }
            finally
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
            }
        }
    }
}
