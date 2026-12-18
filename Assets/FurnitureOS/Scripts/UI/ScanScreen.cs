using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using FurnitureOS.AR;
using FurnitureOS.Core;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    public enum ScanScreenMode
    {
        Auto = 0,
        AR = 1,
        Manual = 2
    }

    /// <summary>
    /// Экран 3. Сканирование помещения: AR-режим (AR Foundation: плоскости, raycast,
    /// снятие углов) и ручной режим (прямоугольник, добавление/правка/удаление точек,
    /// подтверждение замеров, 2D-план).
    /// </summary>
    public class ScanScreen : ScreenBase
    {
        private const float TopBarHeight = 128f;
        private const float TopCardHeight = 244f;
        private const float BottomBarHeight = 148f;
        private const float ArCaptureBarHeight = 124f;

        private ScanScreenMode requestedMode;
        private bool arMode;
        private bool autoModeChosen;

        private UiInput heightInput;
        private Button arTab;
        private Button manualTab;
        private PlanView planView;

        private RectTransform crosshairRect;
        private Text arStatusLabel;
        private Text arPointsLabel;
        private readonly List<RectTransform> blockedRects = new List<RectTransform>();

        // Состояния AR-экрана: новое сканирование / восстановление привязки по контрольным точкам.
        private enum ArStage
        {
            NewScan = 0,
            RelocalizationIntro = 1,
            SelectControlPoints = 2,
            Checking = 3,
            Relocalized = 4,
            InsufficientAccuracy = 5,
            Capture = 6
        }

        private ArStage arStage = ArStage.NewScan;
        private RectTransform arStageRoot;
        private Text arHintLabel;
        private string activeControlPointId;
        private RelocalizationResult lastRelocalizationResult;
        private bool arSessionPrepared;
        private bool relocalizationEvaluationRunning;

        public override void Build()
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null)
            {
                Ui.ShowScreen(ScreenId.Home);
                return;
            }

            requestedMode = Parameter is ScanScreenMode ? (ScanScreenMode)Parameter : ScanScreenMode.Auto;
            if (requestedMode == ScanScreenMode.Auto)
            {
                arMode = project.Room.Points.Count == 0 && Ctx.Ar.SupportState == ARSupportState.Supported;
                autoModeChosen = true;
            }
            else
            {
                arMode = requestedMode == ScanScreenMode.AR;
                autoModeChosen = false;
            }
            if (arMode && Ctx.Ar.SupportState != ARSupportState.Supported)
            {
                arMode = false;
                if (requestedMode == ScanScreenMode.AR) Toast(Ctx.Ar.SupportMessage, ToastKind.Warning);
            }

            RectTransform topBar = BuildTopBar(Truncate(project.Name, 24), "Сканирование помещения", OnBack);
            blockedRects.Add(topBar);

            RectTransform bottom = BuildBottomBar(BottomBarHeight);
            blockedRects.Add(bottom);
            RectTransform bottomRow = StretchRow(bottom, 24f, 18f, 24f, 18f);
            UiKit.Btn(bottomRow, "Далее: коммуникации", IconType.ChevronRight, ButtonStyle.Primary, OnNext, 104, 31, 24, true);

            BuildTopCard(project);

            Ui.SetBackgroundVisible(!arMode);
            if (arMode) BuildArUI(project);
            else BuildManualUI(project);
        }

        // ---------- Верхняя карточка: режим и высота ----------

        private void BuildTopCard(ProjectData project)
        {
            Image topCard = UiKit.Panel(Root, "ScanTopCard", P.Surface, 0);
            UiKit.DockTop(topCard.rectTransform, TopBarHeight, TopCardHeight);
            topCard.raycastTarget = true;
            blockedRects.Add(topCard.rectTransform);

            var vlg = topCard.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 12, 10);
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.UpperLeft;

            RectTransform tabs = UiKit.Row(topCard.transform, "Tabs", 10f);
            var tabsLe = tabs.gameObject.AddComponent<LayoutElement>();
            tabsLe.preferredHeight = 82f;
            tabsLe.minHeight = 82f;

            arTab = UiKit.Btn(tabs, "AR-сканирование", IconType.Scan,
                arMode ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary,
                () => RequestMode(ScanScreenMode.AR), 82, 28, 22, true);
            manualTab = UiKit.Btn(tabs, "Ручной режим", IconType.Edit,
                !arMode ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary,
                () => RequestMode(ScanScreenMode.Manual), 82, 28, 22, true);

            RectTransform heightRow = UiKit.Row(topCard.transform, "HeightRow", 10f);
            var hLe = heightRow.gameObject.AddComponent<LayoutElement>();
            hLe.preferredHeight = 92f;
            hLe.minHeight = 92f;

            heightInput = UiKit.Input(heightRow, null,
                project.Room.HasHeight ? ParseUtil.FormatForInput(project.Room.HeightMm) : "",
                "Высота помещения, мм", InputField.ContentType.IntegerNumber, 92);
            UiKit.Layout(heightInput.Root, -1f, -1f, 1f, 0f);
            UiKit.Btn(heightRow, "Применить", IconType.None, ButtonStyle.Secondary, OnApplyHeight, 92, 28, 22, false);

            heightStatus = UiKit.Label(topCard.transform, BuildHeightStatus(project), 24, HeightStatusColor(project),
                TextAnchor.MiddleLeft, false, false);
        }

        private Text heightStatus;

        private static string BuildHeightStatus(ProjectData project)
        {
            RoomGeometryData room = project.Room;
            if (!room.HasHeight) return "Высота не задана — 3D-модель будет недоступна, пока вы её не укажете.";
            string text = "Высота: " + Mm(room.HeightMm) + " · " + MeasurementService.SourceLabel(room.HeightSource);
            text += room.HeightConfirmed ? " · подтверждена" : " · не подтверждена";
            return text;
        }

        private Color HeightStatusColor(ProjectData project)
        {
            return project.Room.HasHeight && project.Room.HeightConfirmed ? P.TextSecondary : P.Warning;
        }

        private void OnApplyHeight()
        {
            string text = heightInput.Value.Trim();
            float value = 0f;
            if (text.Length > 0 && !ParseUtil.TryParseMm(text, out value))
            {
                Toast("Введите высоту числом, например 2700.", ToastKind.Warning);
                return;
            }
            string error;
            if (!Ctx.Projects.TrySetHeight(value, MeasurementSource.ManualMeasurement, value > 0f ? 1f : 0f, value > 0f, out error))
            {
                Toast(error ?? "Не удалось сохранить высоту.", ToastKind.Warning);
                return;
            }
            Toast(value > 0f ? "Высота сохранена: " + Mm(value) : "Высота помещения сброшена.", ToastKind.Success);
            Refresh();
        }

        private void RequestMode(ScanScreenMode target)
        {
            if (target == ScanScreenMode.AR)
            {
                if (Ctx.Ar.SupportState != ARSupportState.Supported)
                {
                    Toast(Ctx.Ar.SupportMessage, ToastKind.Warning);
                    return;
                }
                if (arMode) return;
                Ui.ShowScreen(ScreenId.Scan, Ui.BackTarget, ScanScreenMode.AR);
            }
            else
            {
                if (!arMode) return;
                Ui.ShowScreen(ScreenId.Scan, Ui.BackTarget, ScanScreenMode.Manual);
            }
        }

        // ---------- Ручной режим ----------

        private void BuildManualUI(ProjectData project)
        {
            float top = TopBarHeight + TopCardHeight;
            RectTransform content = UiKit.Scroll(Root, "ManualScroll", 14f, new RectOffset(24, 24, 18, 28), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, top, 0f, BottomBarHeight);

            // 2D-план
            Image planCard = UiKit.Panel(content, "PlanCard", P.Surface, 28);
            UiKit.Layout(planCard, -1f, 400f, -1f, -1f, -1f, 400f);
            RectTransform planRt = UiKit.NewRect("PlanView", planCard.transform);
            UiKit.Stretch(planRt, 10f, 10f, 10f, 10f);
            planRt.gameObject.AddComponent<CanvasRenderer>();
            planView = planRt.gameObject.AddComponent<PlanView>();
            planView.Configure(project.Room, project.Objects, null, false);

            RoomValidationResult validation = RoomGeometryMath.Validate(project.Room);
            if (!validation.GeometryValid && validation.Errors.Count > 0)
            {
                UiKit.Label(content, validation.Errors[0], 26, P.Warning, TextAnchor.UpperLeft, true, true);
            }
            UiKit.Label(content, BuildRoomSummary(project), 25, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            BuildQuickRectangleCard(content, project);
            BuildAddPointCard(content, project);
            BuildPointsCard(content, project);
        }

        private static string BuildRoomSummary(ProjectData project)
        {
            RoomGeometryData room = project.Room;
            RoomValidationResult validation = RoomGeometryMath.Validate(room);
            if (!validation.GeometryValid)
            {
                return "Точек: " + room.Points.Count + " · Контур ещё не готов";
            }
            string text = "Периметр: " + Mm(RoomGeometryMath.PerimeterMm(room)) +
                          " · Площадь: " + MeasurementService.FormatAreaM2(RoomGeometryMath.AreaM2(room)) +
                          " · Точек: " + room.Points.Count;
            if (room.HasHeight) text += " · Высота: " + Mm(room.HeightMm);
            return text;
        }

        private void BuildQuickRectangleCard(Transform parent, ProjectData project)
        {
            Image card = UiKit.CardGroup(parent, 10f, 22f, 20f, out RectTransform body);
            UiKit.Label(body, "Быстрый старт: прямоугольная комната", 28, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(body, "Ширина и глубина в миллиметрах. Углы можно будет изменить в списке точек, а также добавить выступы и ниши.",
                23, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            RectTransform row = UiKit.Row(body, "RectRow", 10f);
            UiInput widthInput = UiKit.Input(row, null, "", "Ширина A, мм", InputField.ContentType.IntegerNumber, 92);
            UiKit.Layout(widthInput.Root, -1f, -1f, 1f, 0f);
            UiInput depthInput = UiKit.Input(row, null, "", "Глубина B, мм", InputField.ContentType.IntegerNumber, 92);
            UiKit.Layout(depthInput.Root, -1f, -1f, 1f, 0f);

            UiKit.Btn(row, "Создать", IconType.Plus, ButtonStyle.Secondary, () =>
            {
                float width, depth;
                if (!ParseUtil.TryParseMm(widthInput.Value, out width) || !ParseUtil.TryParseMm(depthInput.Value, out depth))
                {
                    Toast("Введите ширину и глубину комнаты числами (мм).", ToastKind.Warning);
                    return;
                }
                int existing = Ctx.Projects.Current.Room.Points.Count;
                if (existing > 0)
                {
                    Ui.ShowConfirm("Заменить контур помещения?",
                        "Текущие точки (" + existing + ") будут заменены прямоугольником " + Mm(width) + " × " + Mm(depth) +
                        ". Объекты останутся в проекте и будут привязаны к ближайшим стенам.",
                        "Заменить", () => DoCreateRectangle(width, depth), true);
                }
                else
                {
                    DoCreateRectangle(width, depth);
                }
            }, 92, 28, 22, false);
        }

        private void DoCreateRectangle(float width, float depth)
        {
            string error;
            if (!Ctx.Projects.TryCreateRectangle(width, depth, out error))
            {
                Toast(error ?? "Не удалось создать комнату.", ToastKind.Warning);
                return;
            }
            Refresh();
        }

        private void BuildAddPointCard(Transform parent, ProjectData project)
        {
            Image card = UiKit.CardGroup(parent, 10f, 22f, 20f, out RectTransform body);
            UiKit.Label(body, "Добавить точку контура", 28, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(body, "Координаты угла в системе помещения: X — вправо, Z — вглубь от первого угла. Точки соединяются в порядке добавления.",
                23, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            RectTransform row = UiKit.Row(body, "PointRow", 10f);
            UiInput xInput = UiKit.Input(row, null, "", "X, мм", InputField.ContentType.DecimalNumber, 92);
            UiKit.Layout(xInput.Root, -1f, -1f, 1f, 0f);
            UiInput zInput = UiKit.Input(row, null, "", "Z, мм", InputField.ContentType.DecimalNumber, 92);
            UiKit.Layout(zInput.Root, -1f, -1f, 1f, 0f);

            UiKit.Btn(row, "Добавить", IconType.Plus, ButtonStyle.Primary, () =>
            {
                float x, z;
                if (!ParseUtil.TryParseMm(xInput.Value, out x) || !ParseUtil.TryParseMm(zInput.Value, out z))
                {
                    Toast("Введите координаты X и Z числами (мм).", ToastKind.Warning);
                    return;
                }
                RoomPoint added;
                string error;
                if (!Ctx.Projects.TryAddPoint(x, z, MeasurementSource.ManualMeasurement, 1f, true, out added, out error))
                {
                    Toast(error ?? "Не удалось добавить точку.", ToastKind.Warning);
                    return;
                }
                Refresh();
            }, 92, 28, 22, false, 226f);
        }

        private void BuildPointsCard(Transform parent, ProjectData project)
        {
            List<RoomPoint> points = project.Room.Points;
            Image card = UiKit.CardGroup(parent, 10f, 22f, 20f, out RectTransform body);
            UiKit.Label(body, "Точки контура · " + points.Count, 28, P.Text, TextAnchor.UpperLeft, true, true);

            if (points.Count == 0)
            {
                UiKit.Label(body, "Точек пока нет. Создайте прямоугольную комнату или добавьте точки вручную.",
                    25, P.TextSecondary, TextAnchor.UpperLeft, false, true);
                return;
            }

            for (int i = 0; i < points.Count; i++)
            {
                BuildPointRow(body, points[i], i, project);
            }
        }

        private void BuildPointRow(Transform parent, RoomPoint point, int index, ProjectData project)
        {
            int pointId = point.Id;

            Image row = UiKit.Panel(parent, "PointRow", P.SurfaceAlt, 18);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(16, 12, 10, 10);
            hlg.spacing = 8f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            hlg.childAlignment = TextAnchor.MiddleLeft;

            RectTransform texts = UiKit.Group(row.transform, "Texts", 2f);
            UiKit.Layout(texts, -1f, -1f, 1f, 0f);
            texts.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            UiKit.Label(texts, "Точка №" + (index + 1) + " · X " + Mm(point.X) + " · Z " + Mm(point.Z),
                27, P.Text, TextAnchor.MiddleLeft, false, true);
            UiKit.Label(texts, MeasurementService.PointSourceLabel(point), 23,
                point.Confirmed ? P.TextSecondary : P.Warning, TextAnchor.MiddleLeft, false, true);

            if (!point.Confirmed)
            {
                UiKit.IconBtn(row.transform, IconType.Check, () =>
                {
                    if (Ctx.Projects.ConfirmPoint(pointId)) Refresh();
                }, ButtonStyle.SoftPrimary, 76f, 34f, 20f);
            }
            UiKit.IconBtn(row.transform, IconType.Edit, () => OpenPointEditor(pointId, index), ButtonStyle.Secondary, 76f, 34f, 20f);
            UiKit.IconBtn(row.transform, IconType.Trash, () => ConfirmDeletePoint(pointId, index), ButtonStyle.SoftDanger, 76f, 34f, 20f);
        }

        private void OpenPointEditor(int pointId, int index)
        {
            ProjectData project = Ctx.Projects.Current;
            RoomPoint point = project != null ? project.Room.FindPoint(pointId) : null;
            if (point == null)
            {
                Refresh();
                return;
            }

            RectTransform root = Ui.CreateModalRoot("PointEditor");
            Image card = UiKit.CardGroup(root, 14f, 28f, 26f, out RectTransform body);

            RectTransform cardRt = card.rectTransform;
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(940f, 10f);
            cardRt.anchoredPosition = Vector2.zero;
            var fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UiKit.Label(body, "Точка №" + (index + 1), 34, P.Text, TextAnchor.MiddleLeft, true, true);
            UiInput xInput = UiKit.Input(body, "X, мм", ParseUtil.FormatForInput(point.X), "", InputField.ContentType.DecimalNumber, 92);
            UiInput zInput = UiKit.Input(body, "Z, мм", ParseUtil.FormatForInput(point.Z), "", InputField.ContentType.DecimalNumber, 92);
            UiKit.Label(body, "Ручное изменение координат делает точку подтверждённым ручным замером.",
                24, P.TextMuted, TextAnchor.UpperLeft, false, true);

            RectTransform buttons = UiKit.Row(body, "Buttons", 12f);
            var bl = buttons.gameObject.AddComponent<LayoutElement>();
            bl.preferredHeight = 100f;
            bl.minHeight = 100f;

            UiKit.Btn(buttons, "Отмена", IconType.None, ButtonStyle.Secondary, () => Ui.CloseModal(root), 96, 30, 22, true);
            UiKit.Btn(buttons, "Сохранить", IconType.Check, ButtonStyle.Primary, () =>
            {
                float x, z;
                if (!ParseUtil.TryParseMm(xInput.Value, out x) || !ParseUtil.TryParseMm(zInput.Value, out z))
                {
                    Toast("Введите координаты X и Z числами (мм).", ToastKind.Warning);
                    return;
                }
                string error;
                if (!Ctx.Projects.TryMovePoint(pointId, x, z, out error))
                {
                    Toast(error ?? "Не удалось изменить точку.", ToastKind.Error);
                    return;
                }
                Ui.CloseModal(root);
                Refresh();
            }, 96, 30, 22, true);
        }

        private void ConfirmDeletePoint(int pointId, int index)
        {
            ProjectData project = Ctx.Projects.Current;
            int objectCount = project != null ? project.Objects.Count : 0;
            if (objectCount == 0)
            {
                DoDeletePoint(pointId);
                return;
            }
            Ui.ShowConfirm("Удалить точку?",
                "Точка №" + (index + 1) + " будет удалена. Объекты, привязанные к удаляемой стене, будут перепривязаны к ближайшим стенам.",
                "Удалить", () => DoDeletePoint(pointId), true);
        }

        private void DoDeletePoint(int pointId)
        {
            string error;
            if (!Ctx.Projects.TryRemovePoint(pointId, out error))
            {
                Toast(error ?? "Не удалось удалить точку.", ToastKind.Error);
                return;
            }
            Refresh();
        }

        // ---------- AR-режим ----------

        private void BuildArUI(ProjectData project)
        {
            RectTransform arRoot = UiKit.NewRect("ArUI", Root);
            UiKit.Stretch(arRoot);

            // Перекрестие в центре области камеры (между верхней карточкой и нижней панелью)
            RectTransform cross = UiKit.NewRect("Crosshair", arRoot);
            cross.anchorMin = new Vector2(0.5f, 0.5f);
            cross.anchorMax = new Vector2(0.5f, 0.5f);
            cross.pivot = new Vector2(0.5f, 0.5f);
            cross.sizeDelta = new Vector2(132f, 132f);
            cross.anchoredPosition = new Vector2(0f, -105f);
            Image crossBg = UiKit.Panel(cross, "Bg", new Color(0f, 0f, 0f, 0.38f), 48);
            UiKit.Stretch(crossBg.rectTransform);
            UiKit.CenteredIcon(cross, IconType.Target, 84f, Color.white);
            crosshairRect = cross;

            Color darkPill = new Color(0.04f, 0.07f, 0.10f, 0.74f);

            Image statusPill = UiKit.Panel(arRoot, "ArStatus", darkPill, 26);
            RectTransform srt = statusPill.rectTransform;
            srt.anchorMin = new Vector2(0.5f, 1f);
            srt.anchorMax = new Vector2(0.5f, 1f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.sizeDelta = new Vector2(1010f, 62f);
            srt.anchoredPosition = new Vector2(0f, -(TopBarHeight + TopCardHeight + 14f));
            statusPill.raycastTarget = true;
            blockedRects.Add(srt);
            arStatusLabel = UiKit.Label(statusPill.transform, "Запуск AR…", 25, Color.white, TextAnchor.MiddleCenter, false, false);
            UiKit.Stretch(arStatusLabel.rectTransform, 16f, 2f, 16f, 2f);

            Image hintPill = UiKit.Panel(arRoot, "ArHint", new Color(0.04f, 0.07f, 0.10f, 0.62f), 22);
            RectTransform hrt = hintPill.rectTransform;
            hrt.anchorMin = new Vector2(0.5f, 1f);
            hrt.anchorMax = new Vector2(0.5f, 1f);
            hrt.pivot = new Vector2(0.5f, 1f);
            hrt.sizeDelta = new Vector2(1010f, 92f);
            hrt.anchoredPosition = new Vector2(0f, -(TopBarHeight + TopCardHeight + 84f));
            hintPill.raycastTarget = true;
            blockedRects.Add(hrt);
            arHintLabel = UiKit.Label(hintPill.transform,
                "Новое сканирование: наведите перекрестие на пол и нажмите «Добавить точку».",
                24, new Color(1f, 1f, 1f, 0.92f), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch(arHintLabel.rectTransform, 20f, 8f, 20f, 8f);

            // Панель действий/состояний AR-режима (перестраивается без остановки AR-сессии).
            Image stagePanel = UiKit.Panel(arRoot, "ArStagePanel", new Color(0.06f, 0.09f, 0.13f, 0.86f), 28);
            arStageRoot = stagePanel.rectTransform;
            stagePanel.raycastTarget = true;
            blockedRects.Add(arStageRoot);
            var stageLayout = stagePanel.gameObject.AddComponent<VerticalLayoutGroup>();
            stageLayout.padding = new RectOffset(18, 18, 12, 12);
            stageLayout.spacing = 8f;
            stageLayout.childControlWidth = true;
            stageLayout.childControlHeight = true;
            stageLayout.childForceExpandWidth = true;
            stageLayout.childForceExpandHeight = false;
            stageLayout.childAlignment = TextAnchor.MiddleCenter;

            if (!arSessionPrepared)
            {
                Ctx.Scan.OnArStarted();
                string error;
                if (!Ctx.Ar.TryStartScanning(out error))
                {
                    Toast(error ?? "Не удалось запустить AR-сканирование.", ToastKind.Warning);
                    Ui.ShowScreen(ScreenId.Scan, Ui.BackTarget, ScanScreenMode.Manual);
                    return;
                }
                arSessionPrepared = true;
                InitializeArStage(project);
            }
            RebuildArStage(project);
            UpdateArLabels();
        }

        // ---------- Состояния AR: новое сканирование и восстановление привязки ----------

        private void InitializeArStage(ProjectData project)
        {
            lastRelocalizationResult = null;
            activeControlPointId = null;
            RoomRelocalizationService rel = Ctx.Scan.Relocalization;
            if (rel.Mode == RelocalizationSessionMode.NeedsRelocalization)
            {
                arStage = ArStage.RelocalizationIntro;
            }
            else if (rel.Mode == RelocalizationSessionMode.Relocalized)
            {
                arStage = ArStage.Capture;
            }
            else
            {
                arStage = ArStage.NewScan;
            }
        }

        private RoomControlPoint FindControlPoint(ProjectData project, string controlPointId)
        {
            return RoomCoordinateRules.FindControlPoint(project.Room, controlPointId);
        }

        private void SelectNextControlPoint(ProjectData project)
        {
            activeControlPointId = null;
            if (project == null) return;
            RoomRelocalizationService rel = Ctx.Scan.Relocalization;
            List<RoomControlPoint> points = rel.GetControlPoints(project);
            for (int i = 0; i < points.Count; i++)
            {
                RoomControlPoint cp = points[i];
                if (cp == null || string.IsNullOrEmpty(cp.Id)) continue;
                if (rel.HasSampleFor(cp.Id)) continue;
                activeControlPointId = cp.Id;
                return;
            }
        }

        private void CycleControlPoint(ProjectData project)
        {
            if (project == null) return;
            RoomRelocalizationService rel = Ctx.Scan.Relocalization;
            List<RoomControlPoint> points = rel.GetControlPoints(project);
            if (points.Count == 0)
            {
                activeControlPointId = null;
                return;
            }
            int currentIndex = -1;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i] != null && points[i].Id == activeControlPointId) { currentIndex = i; break; }
            }
            for (int step = 1; step <= points.Count; step++)
            {
                int idx = (currentIndex + step + points.Count) % points.Count;
                RoomControlPoint cp = points[idx];
                if (cp == null) continue;
                if (rel.HasSampleFor(cp.Id)) continue;
                if (cp.Id == activeControlPointId && step < points.Count) continue;
                activeControlPointId = cp.Id;
                return;
            }
        }

        private void RebuildArStage(ProjectData project)
        {
            if (arStageRoot == null) return;
            for (int i = arStageRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = arStageRoot.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
            arPointsLabel = null;
            if (project == null) return;

            switch (arStage)
            {
                case ArStage.NewScan:
                case ArStage.Capture:
                    BuildCaptureStage(project);
                    break;
                case ArStage.RelocalizationIntro:
                    BuildRelocalizationIntroStage(project);
                    break;
                case ArStage.SelectControlPoints:
                    BuildSelectControlPointsStage(project);
                    break;
                case ArStage.Checking:
                    BuildCheckingStage();
                    break;
                case ArStage.Relocalized:
                    BuildRelocalizedStage(project);
                    break;
                case ArStage.InsufficientAccuracy:
                    BuildInsufficientAccuracyStage(project);
                    break;
            }
        }

        private void SetArStageLayout(float height, bool showCrosshair)
        {
            UiKit.DockBottom(arStageRoot, BottomBarHeight + 14f, height, 24f, 24f);
            if (crosshairRect != null) crosshairRect.gameObject.SetActive(showCrosshair);
        }

        private static void SetRowHeight(RectTransform row, float height)
        {
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
        }

        private void BuildCaptureStage(ProjectData project)
        {
            bool firstScan = arStage == ArStage.NewScan;
            SetArStageLayout(ArCaptureBarHeight, true);
            arHintLabel.text = firstScan
                ? "Новое сканирование: наведите перекрестие на пол и нажмите «Добавить точку». Касание экрана в области камеры тоже добавляет точку."
                : "Привязка восстановлена: наведите перекрестие на пол и добавляйте точки — они попадут в систему координат помещения.";

            RectTransform barRow = UiKit.Row(arStageRoot, "CaptureRow", 10f);
            SetRowHeight(barRow, 96f);
            UiKit.IconBtn(barRow, IconType.Undo, OnUndoAr, ButtonStyle.Secondary, 96f, 40f, 24f);
            UiKit.Btn(barRow, "Добавить точку", IconType.Target, ButtonStyle.Primary, OnCaptureButton, 96, 28, 24, true);
            arPointsLabel = UiKit.Label(barRow, "Точек: " + project.Room.Points.Count, 24, Color.white,
                TextAnchor.MiddleCenter, true, false);
            UiKit.Layout(arPointsLabel, 132f, 60f, 0f, 0f, 132f, 60f);
        }

        private void BuildRelocalizationIntroStage(ProjectData project)
        {
            SetArStageLayout(430f, false);
            arHintLabel.text = "Восстановление привязки: новая AR-сессия имеет своё начало координат. Укажите не менее трёх известных контрольных точек помещения.";

            Text title = UiKit.Label(arStageRoot, "Восстановление привязки", 30, Color.white, TextAnchor.MiddleLeft, true, true);
            Text body = UiKit.Label(arStageRoot,
                "В помещении уже есть геометрия. Чтобы новые AR-измерения добавлялись в постоянную систему координат, " +
                "последовательно укажите не менее " + RoomRelocalizationService.MinControlPoints +
                " контрольных точек (углов) помещения через AR-луч. Старые измерения и объекты не изменятся.",
                23, new Color(1f, 1f, 1f, 0.9f), TextAnchor.UpperLeft, false, true);
            int controlCount = Ctx.Scan.Relocalization.GetControlPoints(project).Count;
            bool enough = controlCount >= RoomRelocalizationService.MinControlPoints;
            Text info = UiKit.Label(arStageRoot,
                enough
                    ? "Доступно контрольных точек: " + controlCount + ". Минимум для совмещения: " + RoomRelocalizationService.MinControlPoints + "."
                    : "Недостаточно контрольных точек: доступно " + controlCount + " (нужно минимум " + RoomRelocalizationService.MinControlPoints +
                      "). Восстановление привязки невозможно — используйте ручной режим.",
                23, enough ? new Color(1f, 1f, 1f, 0.85f) : new Color(1f, 0.78f, 0.35f, 0.95f), TextAnchor.UpperLeft, true, true);

            RectTransform row = UiKit.Row(arStageRoot, "IntroButtons", 10f);
            SetRowHeight(row, 92f);
            if (enough)
            {
                UiKit.Btn(row, "Восстановить привязку", IconType.Target, ButtonStyle.Primary, () =>
                {
                    Ctx.Scan.Relocalization.ClearSamples();
                    SelectNextControlPoint(Ctx.Projects.Current);
                    arStage = ArStage.SelectControlPoints;
                    RebuildArStage(Ctx.Projects.Current);
                    UpdateArLabels();
                }, 92, 27, 24, true);
            }
            UiKit.Btn(row, "Ручной режим", IconType.Edit, ButtonStyle.Secondary, SwitchToManual, 92, 27, 24, true);
        }

        private void BuildSelectControlPointsStage(ProjectData project)
        {
            SetArStageLayout(500f, true);
            RoomRelocalizationService rel = Ctx.Scan.Relocalization;
            List<RoomControlPoint> points = rel.GetControlPoints(project);
            int sampleCount = rel.Samples.Count;
            if (sampleCount == 0) SelectNextControlPoint(project);
            RoomControlPoint active = FindControlPoint(project, activeControlPointId);
            if (active == null)
            {
                SelectNextControlPoint(project);
                active = FindControlPoint(project, activeControlPointId);
            }

            arHintLabel.text = "Выбор контрольных точек: наведите перекрестие на выбранный угол помещения и нажмите «Указать точку» (или коснитесь области камеры).";
            Text title = UiKit.Label(arStageRoot,
                "Выбор контрольных точек · указано " + sampleCount + " из " + points.Count +
                " (минимум " + RoomRelocalizationService.MinControlPoints + ")",
                27, Color.white, TextAnchor.MiddleLeft, true, true);
            string activeText;
            if (active != null)
            {
                activeText = "Текущая точка: «" + active.Label + "» · X " + Mm(active.X) + ", Z " + Mm(active.Z) +
                             ". Наведите перекрестие на этот физический угол.";
            }
            else
            {
                activeText = "Все доступные контрольные точки указаны. Можно проверить совмещение или отменить последнюю точку.";
            }
            Text target = UiKit.Label(arStageRoot, activeText, 24, new Color(1f, 0.9f, 0.55f, 0.98f), TextAnchor.MiddleLeft, true, true);

            RectTransform row1 = UiKit.Row(arStageRoot, "SelectButtons1", 10f);
            SetRowHeight(row1, 86f);
            Button captureBtn = UiKit.Btn(row1, "Указать точку", IconType.Target, ButtonStyle.Primary, OnRelocalizationCaptureButton, 86, 26, 24, true);
            captureBtn.interactable = active != null;
            Button otherBtn = UiKit.Btn(row1, "Другая точка", IconType.ChevronRight, ButtonStyle.Secondary, () =>
            {
                CycleControlPoint(Ctx.Projects.Current);
                RebuildArStage(Ctx.Projects.Current);
            }, 86, 26, 24, true);
            otherBtn.interactable = points.Count > 1;

            RectTransform row2 = UiKit.Row(arStageRoot, "SelectButtons2", 10f);
            SetRowHeight(row2, 86f);
            Button undoBtn = UiKit.IconBtn(row2, IconType.Undo, OnRelocalizationUndo, ButtonStyle.Secondary, 86f, 38f, 24f);
            undoBtn.interactable = sampleCount > 0;
            Button checkBtn = UiKit.Btn(row2, "Проверить совмещение", IconType.Check, ButtonStyle.Primary, OnCheckRelocalization, 86, 26, 24, true);
            checkBtn.interactable = sampleCount >= RoomRelocalizationService.MinControlPoints && !relocalizationEvaluationRunning;

            RectTransform row3 = UiKit.Row(arStageRoot, "SelectButtons3", 10f);
            SetRowHeight(row3, 86f);
            UiKit.Btn(row3, "Ручной режим", IconType.Edit, ButtonStyle.Secondary, SwitchToManual, 86, 26, 24, true);
        }

        private void BuildCheckingStage()
        {
            SetArStageLayout(220f, false);
            arHintLabel.text = "Проверка совмещения: вычисляем поворот и перенос без изменения масштаба…";
            UiKit.Label(arStageRoot, "Проверка совмещения…", 29, Color.white, TextAnchor.MiddleCenter, true, true);
            UiKit.Label(arStageRoot, "Проверяем расстояния, остаточную ошибку и согласованность преобразования.",
                23, new Color(1f, 1f, 1f, 0.85f), TextAnchor.MiddleCenter, false, true);
        }

        private void BuildRelocalizedStage(ProjectData project)
        {
            SetArStageLayout(380f, false);
            arHintLabel.text = "Привязка восстановлена: новые AR-измерения будут добавляться в постоянную систему координат помещения.";
            RelocalizationResult result = lastRelocalizationResult;
            Text title = UiKit.Label(arStageRoot, "Привязка восстановлена", 30, new Color(0.55f, 0.92f, 0.62f, 1f), TextAnchor.MiddleLeft, true, true);
            string metrics = result != null
                ? "Точек: " + result.ControlPointCount + " · Средняя ошибка: " + result.RmsErrorMm.ToString("0.0") +
                  " мм · Максимальная: " + result.MaxErrorMm.ToString("0.0") + " мм · Поворот: " +
                  result.Transform.RotationYDegrees.ToString("0.0") + "°"
                : "Совмещение проверено.";
            Text metricsLabel = UiKit.Label(arStageRoot, metrics, 25, Color.white, TextAnchor.MiddleLeft, true, true);
            Text note = UiKit.Label(arStageRoot,
                "Координаты существующих точек, объектов и подтверждённых измерений не изменены. Масштаб помещения не изменялся (1:1).",
                22, new Color(1f, 1f, 1f, 0.82f), TextAnchor.UpperLeft, false, true);

            RectTransform row = UiKit.Row(arStageRoot, "RelocalizedButtons", 10f);
            SetRowHeight(row, 88f);
            UiKit.Btn(row, "Продолжить AR-сканирование", IconType.ChevronRight, ButtonStyle.Primary, () =>
            {
                arStage = ArStage.Capture;
                RebuildArStage(Ctx.Projects.Current);
                UpdateArLabels();
            }, 88, 26, 24, true);
            UiKit.Btn(row, "Ручной режим", IconType.Edit, ButtonStyle.Secondary, SwitchToManual, 88, 26, 24, true);
        }

        private void BuildInsufficientAccuracyStage(ProjectData project)
        {
            SetArStageLayout(440f, false);
            arHintLabel.text = "Недостаточная точность: привязка не восстановлена, новые AR-измерения запрещены. Можно выбрать точки заново или перейти в ручной режим.";
            RelocalizationResult result = lastRelocalizationResult;
            Text title = UiKit.Label(arStageRoot, "Недостаточная точность", 30, new Color(1f, 0.78f, 0.35f, 1f), TextAnchor.MiddleLeft, true, true);
            Text reason = UiKit.Label(arStageRoot,
                result != null && !string.IsNullOrEmpty(result.Error) ? result.Error : "Совмещение не прошло проверку.",
                23, new Color(1f, 1f, 1f, 0.92f), TextAnchor.UpperLeft, true, true);
            string metrics = result != null
                ? "Средняя ошибка: " + result.RmsErrorMm.ToString("0.0") + " мм · Максимальная: " + result.MaxErrorMm.ToString("0.0") +
                  " мм · Указано точек: " + result.ControlPointCount
                : "";
            Text metricsLabel = UiKit.Label(arStageRoot, metrics, 23, new Color(1f, 1f, 1f, 0.82f), TextAnchor.MiddleLeft, false, true);
            Text note = UiKit.Label(arStageRoot,
                "Новые AR-измерения не будут добавлены в помещение до успешного совмещения. Старые измерения не изменены.",
                22, new Color(1f, 1f, 1f, 0.78f), TextAnchor.UpperLeft, false, true);

            RectTransform row = UiKit.Row(arStageRoot, "FailedButtons", 10f);
            SetRowHeight(row, 88f);
            UiKit.Btn(row, "Выбрать точки заново", IconType.Undo, ButtonStyle.Primary, () =>
            {
                Ctx.Scan.Relocalization.ClearSamples();
                SelectNextControlPoint(Ctx.Projects.Current);
                arStage = ArStage.SelectControlPoints;
                RebuildArStage(Ctx.Projects.Current);
                UpdateArLabels();
            }, 88, 26, 24, true);
            UiKit.Btn(row, "Ручной режим", IconType.Edit, ButtonStyle.Secondary, SwitchToManual, 88, 26, 24, true);
        }

        private void SwitchToManual()
        {
            if (Ctx.Ar != null && Ctx.Ar.IsRunning) Ctx.Ar.StopScanning();
            Ui.ShowScreen(ScreenId.Scan, Ui.BackTarget, ScanScreenMode.Manual);
        }

        private void OnRelocalizationCaptureButton()
        {
            if (crosshairRect == null) return;
            Vector3 screen = RectTransformUtility.WorldToScreenPoint(null, crosshairRect.position);
            TryRelocalizationCaptureAt(new Vector2(screen.x, screen.y));
        }

        private void TryRelocalizationCaptureAt(Vector2 screenPosition)
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null) return;
            RoomControlPoint active = FindControlPoint(project, activeControlPointId);
            if (active == null)
            {
                SelectNextControlPoint(project);
                active = FindControlPoint(project, activeControlPointId);
                if (active == null)
                {
                    Toast("Все доступные контрольные точки уже указаны. Нажмите «Проверить совмещение».", ToastKind.Info);
                    return;
                }
            }
            RelocalizationSample sample;
            string error;
            if (!Ctx.Scan.TryCaptureRelocalizationSample(screenPosition, active.Id, out sample, out error))
            {
                Toast(error ?? "Не удалось указать контрольную точку.", ToastKind.Warning);
                return;
            }
            Toast("Точка «" + active.Label + "» указана. Осталось выбрать ещё минимум " +
                  System.Math.Max(0, RoomRelocalizationService.MinControlPoints - Ctx.Scan.Relocalization.Samples.Count) + ".",
                ToastKind.Success);
            SelectNextControlPoint(project);
            RebuildArStage(project);
            UpdateArLabels();
        }

        private void OnRelocalizationUndo()
        {
            RelocalizationSample removed = null;
            if (Ctx.Scan.Relocalization.Samples.Count > 0)
            {
                removed = Ctx.Scan.Relocalization.Samples[Ctx.Scan.Relocalization.Samples.Count - 1];
            }
            if (!Ctx.Scan.Relocalization.RemoveLastSample())
            {
                Toast("Указанных контрольных точек пока нет.", ToastKind.Info);
                return;
            }
            // Возвращаем отменённую контрольную точку как текущую цель.
            activeControlPointId = removed != null ? removed.ControlPointId : null;
            if (FindControlPoint(Ctx.Projects.Current, activeControlPointId) == null) SelectNextControlPoint(Ctx.Projects.Current);
            RebuildArStage(Ctx.Projects.Current);
            UpdateArLabels();
        }

        private void OnCheckRelocalization()
        {
            if (relocalizationEvaluationRunning) return;
            if (Ctx.Scan.Relocalization.Samples.Count < RoomRelocalizationService.MinControlPoints)
            {
                Toast("Укажите минимум " + RoomRelocalizationService.MinControlPoints + " контрольные точки.", ToastKind.Warning);
                return;
            }
            StartCoroutine(EvaluateRelocalizationRoutine());
        }

        private IEnumerator EvaluateRelocalizationRoutine()
        {
            relocalizationEvaluationRunning = true;
            arStage = ArStage.Checking;
            RebuildArStage(Ctx.Projects.Current);
            yield return null;

            RelocalizationResult result;
            Ctx.Scan.TryEvaluateRelocalization(out result);
            lastRelocalizationResult = result;
            relocalizationEvaluationRunning = false;
            if (Ctx.Projects.Current == null) yield break;
            arStage = result != null && result.Accepted ? ArStage.Relocalized : ArStage.InsufficientAccuracy;
            RebuildArStage(Ctx.Projects.Current);
            UpdateArLabels();
        }

        private void OnCaptureButton()
        {
            if (crosshairRect == null) return;
            Vector3 screen = RectTransformUtility.WorldToScreenPoint(null, crosshairRect.position);
            TryCapture(new Vector2(screen.x, screen.y));
        }

        private void TryCapture(Vector2 screenPosition)
        {
            RoomPoint added;
            string error;
            if (!Ctx.Scan.TryCaptureArPoint(screenPosition, out added, out error))
            {
                Toast(error ?? "Не удалось добавить точку.", ToastKind.Warning);
                return;
            }
            UpdateArLabels();
        }

        private void OnUndoAr()
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null || project.Room.Points.Count == 0)
            {
                Toast("Точек пока нет.", ToastKind.Info);
                return;
            }
            List<RoomPoint> points = project.Room.Points;
            int lastId = points[points.Count - 1].Id;
            string error;
            if (!Ctx.Projects.TryRemovePoint(lastId, out error))
            {
                Toast(error ?? "Не удалось удалить точку.", ToastKind.Error);
                return;
            }
            Ctx.Scan.RefreshArMarkers();
            UpdateArLabels();
        }

        private void UpdateArLabels()
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null) return;
            int pointCount = project.Room.Points.Count;
            string status = string.IsNullOrEmpty(Ctx.Ar.TrackingStatusText) ? "Запуск AR…" : Ctx.Ar.TrackingStatusText;
            if (arStatusLabel != null)
            {
                arStatusLabel.text = status + " · плоскостей: " + Ctx.Ar.TrackedPlaneCount + " · точек: " + pointCount;
            }
            if (arPointsLabel != null) arPointsLabel.text = "Точек: " + pointCount;
        }

        private void Update()
        {
            if (Ctx == null || !Ctx.Projects.HasOpenProject) return;
            ProjectData project = Ctx.Projects.Current;

            if (!arMode)
            {
                // Если AR-подсистема ещё проверялась при открытии экрана и стала доступна —
                // для пустого помещения автоматически переходим в AR.
                if (autoModeChosen && project.Room.Points.Count == 0 && Ctx.Ar.SupportState == ARSupportState.Supported)
                {
                    Ui.ShowScreen(ScreenId.Scan, Ui.BackTarget, ScanScreenMode.AR);
                }
                return;
            }

            if (Ctx.Ar.RuntimeFailure)
            {
                Toast(Ctx.Ar.RuntimeError ?? "AR-сессия прервана. Открыт ручной режим.", ToastKind.Warning);
                Ui.ShowScreen(ScreenId.Scan, Ui.BackTarget, ScanScreenMode.Manual);
                return;
            }
            if (!Ctx.Ar.IsRunning) return;

            UpdateArLabels();

            Vector2 screenPos;
            int pointerId;
            if (ReadTap(out screenPos, out pointerId) && !IsOverUi(screenPos, pointerId))
            {
                if (arStage == ArStage.SelectControlPoints) TryRelocalizationCaptureAt(screenPos);
                else if (arStage == ArStage.NewScan || arStage == ArStage.Capture) TryCapture(screenPos);
            }
        }

        private static bool ReadTap(out Vector2 screenPos, out int pointerId)
        {
            screenPos = Vector2.zero;
            pointerId = -1;
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen != null)
            {
                var touch = touchscreen.primaryTouch;
                if (touch.press.wasPressedThisFrame)
                {
                    screenPos = touch.position.ReadValue();
                    pointerId = touch.touchId.ReadValue();
                    return true;
                }
            }
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                screenPos = mouse.position.ReadValue();
                pointerId = -1;
                return true;
            }
            return false;
        }

        private bool IsOverUi(Vector2 screenPosition, int pointerId)
        {
            if (EventSystem.current != null)
            {
                if (pointerId >= 0)
                {
                    if (EventSystem.current.IsPointerOverGameObject(pointerId)) return true;
                }
                else if (EventSystem.current.IsPointerOverGameObject())
                {
                    return true;
                }
            }
            for (int i = 0; i < blockedRects.Count; i++)
            {
                RectTransform rect = blockedRects[i];
                if (rect == null || !rect.gameObject.activeInHierarchy) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, null)) return true;
            }
            return false;
        }

        // ---------- Навигация и жизненный цикл ----------

        private void OnBack()
        {
            Ui.ShowScreen(ScreenId.Home);
        }

        private void OnNext()
        {
            Ui.ShowScreen(ScreenId.Objects, ScreenId.Scan);
        }

        public override void OnHide()
        {
            arSessionPrepared = false;
            relocalizationEvaluationRunning = false;
            if (Ctx != null && Ctx.Ar != null && (Ctx.Ar.IsRunning || Ctx.Ar.SupportState == ARSupportState.Supported))
            {
                // StopScanning также отменяет ожидающий запрос разрешения камеры.
                Ctx.Ar.StopScanning();
            }
            if (Ui != null) Ui.SetBackgroundVisible(true);
        }
    }
}
