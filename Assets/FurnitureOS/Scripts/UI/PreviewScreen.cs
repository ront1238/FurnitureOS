using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using FurnitureOS.Core;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Экран 5. Проверка помещения: 3D-модель (вращение, масштаб, сдвиг) и 2D-вид сверху,
    /// размеры и объекты, лист проверки с замечаниями и подтверждением проекта.
    /// </summary>
    public class PreviewScreen : ScreenBase
    {
        private enum ViewMode
        {
            ThreeD = 0,
            TwoD = 1
        }

        private const float TopBarHeight = 128f;
        private const float InfoCardTop = 138f;
        private const float InfoCardHeight = 140f;
        private const float BottomBarHeight = 148f;

        private ViewMode viewMode = ViewMode.ThreeD;
        private bool showDimensions = true;
        private bool modalOpen;

        private readonly List<RectTransform> blockedRects = new List<RectTransform>();
        private Text infoLine1;
        private Text infoLine2;
        private Button toggleButton;
        private Image toggleIcon;

        private GameObject cameraGo;
        private GameObject sceneGo;
        private OrbitCameraController orbit;
        private RoomSceneView sceneView;
        private RectTransform planPanel;
        private PlanView planView;
        private RectTransform hintRt;
        private RectTransform controlsRt;
        private RectTransform infoCardRt;

        private ProjectData Project
        {
            get { return Ctx.Projects.Current; }
        }

        public override void Build()
        {
            ProjectData project = Project;
            if (project == null)
            {
                Ui.ShowScreen(ScreenId.Home);
                return;
            }

            RectTransform topBar = BuildTopBar("Проверка помещения", Truncate(project.Name, 26),
                () => Ui.ShowScreen(ScreenId.Objects, ScreenId.Scan));
            blockedRects.Add(topBar);

            RectTransform bottom = BuildBottomBar(BottomBarHeight);
            blockedRects.Add(bottom);
            RectTransform bottomRow = StretchRow(bottom, 24f, 18f, 24f, 18f, 12f);
            UiKit.Btn(bottomRow, "Коммуникации", IconType.Edit, ButtonStyle.Secondary,
                () => Ui.ShowScreen(ScreenId.Objects, ScreenId.Scan), 104, 30, 24, true);
            UiKit.Btn(bottomRow, "Экспорт", IconType.Export, ButtonStyle.Primary,
                () => Ui.ShowScreen(ScreenId.Export, ScreenId.Preview, ExportScreenMode.Full), 104, 30, 24, true);

            BuildInfoCard();
            FillInfo(project);

            RoomValidationResult validation = RoomGeometryMath.Validate(project.Room);
            if (!validation.IsReady)
            {
                Ui.SetBackgroundVisible(true);
                BuildNotReadyState(project, validation);
                return;
            }

            BuildControls();
            BuildView(project);
        }

        private void BuildInfoCard()
        {
            Image card = UiKit.Panel(Root, "InfoCard", P.Surface, 24);
            infoCardRt = card.rectTransform;
            UiKit.DockTop(infoCardRt, InfoCardTop, InfoCardHeight, 20f, 20f);
            card.raycastTarget = true;
            blockedRects.Add(infoCardRt);

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(18, 18, 12, 12);
            vlg.spacing = 4f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.MiddleLeft;

            infoLine1 = UiKit.Label(card.transform, "", 26, P.Text, TextAnchor.MiddleLeft, true, true);
            infoLine2 = UiKit.Label(card.transform, "", 24, P.TextSecondary, TextAnchor.MiddleLeft, false, true);
        }

        private void FillInfo(ProjectData project)
        {
            RoomValidationResult validation = RoomGeometryMath.Validate(project.Room);
            if (!validation.IsReady)
            {
                infoLine1.text = "Геометрия помещения не завершена";
                infoLine2.text = validation.Errors.Count > 0 ? validation.Errors[0]
                    : (validation.Warnings.Count > 0 ? validation.Warnings[0] : "Укажите высоту помещения.");
                infoLine2.color = P.Warning;
                return;
            }

            RoomGeometryData room = project.Room;
            infoLine1.text = "Площадь " + MeasurementService.FormatAreaM2(RoomGeometryMath.AreaM2(room)) +
                             " · Периметр " + Mm(RoomGeometryMath.PerimeterMm(room)) +
                             " · Высота " + Mm(room.HeightMm) +
                             " · Точек: " + room.Points.Count + " · Объектов: " + project.Objects.Count;

            int warnings = 0;
            List<CheckItem> checks = MeasurementService.EvaluateChecks(project);
            for (int i = 0; i < checks.Count; i++)
            {
                if (checks[i].Severity == CheckSeverity.Warning) warnings++;
            }
            infoLine2.text = (warnings == 0 ? "Замечаний нет" : "Замечаний: " + warnings) +
                             " · Статус: " + MeasurementService.StatusLabel(project.Status) +
                             (warnings > 0 ? " · Откройте «Проверка»" : "");
            infoLine2.color = warnings == 0 ? P.Success : P.Warning;
        }

        private void BuildNotReadyState(ProjectData project, RoomValidationResult validation)
        {
            RectTransform content = UiKit.Scroll(Root, "NotReadyScroll", 14f, new RectOffset(28, 28, 22, 28), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, TopBarHeight + InfoCardHeight + 22f, 0f, BottomBarHeight);

            Image card = UiKit.CardGroup(content, 12f, 24f, 22f, out RectTransform body);
            UiKit.Label(body, "Модель помещения пока недоступна", 32, P.Text, TextAnchor.UpperLeft, true, true);
            for (int i = 0; i < validation.Errors.Count; i++)
            {
                UiKit.Label(body, "• " + validation.Errors[i], 26, P.Warning, TextAnchor.UpperLeft, false, true);
            }
            for (int i = 0; i < validation.Warnings.Count; i++)
            {
                UiKit.Label(body, "• " + validation.Warnings[i], 26, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            }
            UiKit.Label(body, "Завершите построение контура и укажите высоту помещения в режиме сканирования.",
                25, P.TextMuted, TextAnchor.UpperLeft, false, true);
            UiKit.Btn(body, "К сканированию", IconType.Edit, ButtonStyle.Primary,
                () => Ui.ShowScreen(ScreenId.Scan, ScreenId.Home, ScanScreenMode.Manual), 100, 31, 24, true);
        }

        private void BuildControls()
        {
            RectTransform col = UiKit.NewRect("Controls", Root);
            col.anchorMin = new Vector2(1f, 1f);
            col.anchorMax = new Vector2(1f, 1f);
            col.pivot = new Vector2(1f, 1f);
            col.sizeDelta = new Vector2(92f, 5f * 92f + 4f * 10f);
            col.anchoredPosition = new Vector2(-20f, -(InfoCardTop + InfoCardHeight + 16f));
            var vlg = col.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.UpperCenter;
            controlsRt = col;
            blockedRects.Add(col);

            IconType toggleIconType = viewMode == ViewMode.ThreeD ? IconType.Plan : IconType.Cube;
            toggleButton = UiKit.IconBtn(col, toggleIconType, OnToggleView, ButtonStyle.SoftPrimary, 92f, 42f, 24f);
            toggleIcon = toggleButton.transform.childCount > 0 ? toggleButton.transform.GetChild(0).GetComponent<Image>() : null;
            UiKit.IconBtn(col, IconType.Plus, OnZoomIn, ButtonStyle.Surface, 92f, 40f, 24f);
            UiKit.IconBtn(col, IconType.Minus, OnZoomOut, ButtonStyle.Surface, 92f, 40f, 24f);
            UiKit.IconBtn(col, IconType.Fit, OnFit, ButtonStyle.Surface, 92f, 40f, 24f);
            UiKit.IconBtn(col, IconType.Info, OpenCheckSheet, ButtonStyle.Surface, 92f, 40f, 24f);
        }

        // ---------- Построение 3D / 2D ----------

        private void BuildView(ProjectData project)
        {
            CleanupViewObjects();

            if (viewMode == ViewMode.ThreeD) Build3D(project);
            else Build2D(project);

            BuildHint();
        }

        private void Build3D(ProjectData project)
        {
            Ui.SetBackgroundVisible(false);

            cameraGo = new GameObject("PreviewCamera");
            Camera cam = cameraGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = P.Background;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
            cam.fieldOfView = 45f;
            cam.depth = 0;
            cam.allowHDR = false;

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = P.Theme == AppTheme.Dark
                ? new Color(0.40f, 0.43f, 0.48f, 1f)
                : new Color(0.60f, 0.62f, 0.66f, 1f);
            RenderSettings.fog = false;

            orbit = cameraGo.AddComponent<OrbitCameraController>();
            orbit.targetCamera = cam;
            orbit.IsPointerOverUi = IsOverUi;

            sceneGo = new GameObject("RoomScene");
            sceneGo.transform.SetParent(transform, false);
            sceneView = sceneGo.AddComponent<RoomSceneView>();
            sceneView.Initialize(Ctx);
            sceneView.Build(project, P, showDimensions, cam);

            orbit.Configure(sceneView.RoomCenterMeters, 215f, 32f, sceneView.InitialFocusDistanceMeters,
                sceneView.MinFocusDistanceMeters, sceneView.MaxFocusDistanceMeters);
        }

        private void Build2D(ProjectData project)
        {
            Ui.SetBackgroundVisible(true);

            Image panel = UiKit.Panel(Root, "PlanPanel", P.Surface, 0);
            panel.raycastTarget = true;
            planPanel = panel.rectTransform;
            UiKit.Stretch(planPanel, 0f, TopBarHeight + InfoCardHeight, 0f, BottomBarHeight);

            RectTransform planRt = UiKit.NewRect("PlanView", planPanel);
            UiKit.Stretch(planRt, 16f, 14f, 16f, 14f);
            planRt.gameObject.AddComponent<CanvasRenderer>();
            planView = planRt.gameObject.AddComponent<PlanView>();
            planView.Configure(project.Room, project.Objects, null, true);
        }

        private void BuildHint()
        {
            bool dark3D = viewMode == ViewMode.ThreeD;
            Image pill = UiKit.Panel(Root, "HintPill", dark3D ? new Color(0.04f, 0.07f, 0.10f, 0.66f) : P.SurfaceAlt, 22);
            hintRt = pill.rectTransform;
            UiKit.DockBottom(hintRt, BottomBarHeight + 10f, 48f, 20f, 20f);
            pill.raycastTarget = true;
            blockedRects.Add(hintRt);

            Text text = UiKit.Label(pill.transform,
                dark3D
                    ? "3D: один палец — вращение · два пальца — масштаб и сдвиг"
                    : "2D-план: перетаскивание — сдвиг · два пальца или +/− — масштаб",
                23, dark3D ? Color.white : P.TextSecondary, TextAnchor.MiddleCenter, false, false);
            UiKit.Stretch(text.rectTransform, 16f, 0f, 16f, 0f);
        }

        private void CleanupViewObjects()
        {
            if (cameraGo != null)
            {
                Destroy(cameraGo);
                cameraGo = null;
            }
            orbit = null;
            if (sceneGo != null)
            {
                Destroy(sceneGo);
                sceneGo = null;
            }
            sceneView = null;
            if (planPanel != null)
            {
                Destroy(planPanel.gameObject);
                planPanel = null;
            }
            planView = null;
            if (hintRt != null)
            {
                Destroy(hintRt.gameObject);
                hintRt = null;
            }
        }

        private bool IsOverUi(Vector2 screenPosition)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return true;
            for (int i = 0; i < blockedRects.Count; i++)
            {
                RectTransform rect = blockedRects[i];
                if (rect == null || !rect.gameObject.activeInHierarchy) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, null)) return true;
            }
            return false;
        }

        // ---------- Кнопки управления видом ----------

        private void OnToggleView()
        {
            if (modalOpen) return;
            viewMode = viewMode == ViewMode.ThreeD ? ViewMode.TwoD : ViewMode.ThreeD;
            if (toggleIcon != null)
            {
                toggleIcon.sprite = UiIcons.Get(viewMode == ViewMode.ThreeD ? IconType.Plan : IconType.Cube);
            }
            ProjectData project = Project;
            if (project != null) BuildView(project);
        }

        private void OnZoomIn()
        {
            if (viewMode == ViewMode.ThreeD)
            {
                if (orbit != null) orbit.ZoomBy(1f / 1.3f);
            }
            else if (planView != null)
            {
                planView.ZoomBy(1.3f);
            }
        }

        private void OnZoomOut()
        {
            if (viewMode == ViewMode.ThreeD)
            {
                if (orbit != null) orbit.ZoomBy(1.3f);
            }
            else if (planView != null)
            {
                planView.ZoomBy(1f / 1.3f);
            }
        }

        private void OnFit()
        {
            if (viewMode == ViewMode.ThreeD)
            {
                if (orbit != null) orbit.ResetView();
            }
            else if (planView != null)
            {
                planView.FitToView();
            }
        }

        // ---------- Лист проверки ----------

        private void OpenCheckSheet()
        {
            if (modalOpen) return;
            ProjectData project = Project;
            if (project == null) return;
            modalOpen = true;

            RectTransform root = Ui.CreateModalRoot("CheckSheet");
            Image sheet = UiKit.Panel(root, "Sheet", P.Surface, 28);
            UiKit.Stretch(sheet.rectTransform, 0f, 56f, 0f, 0f);
            sheet.raycastTarget = true;

            RectTransform header = UiKit.DockTop(sheet.rectTransform, 0f, 100f, 24f, 20f);
            Text title = UiKit.Label(header, "Проверка помещения", 34, P.Text, TextAnchor.MiddleLeft, true, false);
            UiKit.Stretch(title.rectTransform, 4f, 0f, 92f, 0f);
            Button close = UiKit.IconBtn(header, IconType.Close, () => CloseCheckSheet(root), ButtonStyle.Secondary, 76f, 34f, 22f);
            RectTransform closeRt = close.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 0.5f);
            closeRt.anchorMax = new Vector2(1f, 0.5f);
            closeRt.pivot = new Vector2(1f, 0.5f);
            closeRt.anchoredPosition = Vector2.zero;
            closeRt.sizeDelta = new Vector2(76f, 76f);

            RectTransform bottom = UiKit.DockBottom(sheet.rectTransform, 0f, 132f, 24f, 24f);
            RectTransform bottomRow = UiKit.Row(bottom, "Buttons", 12f);
            UiKit.Stretch(bottomRow, 0f, 16f, 0f, 16f);

            if (project.Status == ProjectStatus.Verified)
            {
                UiKit.Btn(bottomRow, "Снять статус «Проверен»", IconType.Close, ButtonStyle.Secondary, () =>
                {
                    Ctx.Projects.ClearVerified();
                    Toast("Статус «Проверен» снят.", ToastKind.Info);
                    Refresh();
                }, 96, 28, 22, true);
            }
            else
            {
                string reason;
                bool canVerify = Ctx.Projects.CanMarkVerified(out reason);
                Button verify = UiKit.Btn(bottomRow, "Отметить проверенным", IconType.Check, ButtonStyle.Primary, () =>
                {
                    string error;
                    if (!Ctx.Projects.TryMarkVerified(out error))
                    {
                        Toast(error ?? "Нельзя отметить проект проверенным.", ToastKind.Warning);
                        return;
                    }
                    Toast("Проект отмечен как проверенный.", ToastKind.Success);
                    Refresh();
                }, 96, 30, 22, true);
                verify.interactable = canVerify;
            }

            RectTransform content = UiKit.Scroll(sheet.rectTransform, "CheckScroll", 14f, new RectOffset(24, 24, 10, 28), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 100f, 0f, 132f);

            BuildChecksCard(content, project);
            BuildRoomCard(content, project);
            BuildObjectsCard(content, project);

            if (project.Status != ProjectStatus.Verified)
            {
                string reason;
                bool canVerify = Ctx.Projects.CanMarkVerified(out reason);
                if (canVerify)
                {
                    UiKit.Label(content, "Все измерения подтверждены — проект можно отметить проверенным.",
                        24, P.Success, TextAnchor.UpperLeft, false, true);
                }
                else
                {
                    UiKit.Label(content, "Отметить проверенным пока нельзя: " + (reason ?? "есть замечания."),
                        24, P.Warning, TextAnchor.UpperLeft, false, true);
                }
            }
        }

        private void CloseCheckSheet(RectTransform root)
        {
            modalOpen = false;
            Ui.CloseModal(root);
        }

        private void BuildChecksCard(Transform parent, ProjectData project)
        {
            Image card = UiKit.CardGroup(parent, 10f, 22f, 20f, out RectTransform body);
            UiKit.Label(body, "Замечания и статус", 30, P.Text, TextAnchor.UpperLeft, true, true);

            List<CheckItem> checks = MeasurementService.EvaluateChecks(project);
            for (int i = 0; i < checks.Count; i++)
            {
                CheckItem item = checks[i];
                Color iconColor;
                IconType icon;
                if (item.Severity == CheckSeverity.Warning) { icon = IconType.Warning; iconColor = P.Warning; }
                else if (item.Severity == CheckSeverity.Ok) { icon = IconType.Check; iconColor = P.Success; }
                else { icon = IconType.Info; iconColor = P.TextSecondary; }

                RectTransform row = UiKit.Row(body, "CheckRow", 10f);
                Image iconImage = UiKit.Icon(row, icon, 30f, iconColor);
                UiKit.Layout(iconImage, 30f, 30f, 0f, 0f, 30f, 30f);
                Text label = UiKit.Label(row, item.Text, 25, P.Text, TextAnchor.UpperLeft, false, true);
                UiKit.Layout(label, -1f, -1f, 1f, 0f);
            }
        }

        private void BuildRoomCard(Transform parent, ProjectData project)
        {
            Image card = UiKit.CardGroup(parent, 8f, 22f, 20f, out RectTransform body);
            UiKit.Label(body, "Помещение", 30, P.Text, TextAnchor.UpperLeft, true, true);

            RoomGeometryData room = project.Room;
            UiKit.Label(body, "Статус проекта: " + MeasurementService.StatusLabel(project.Status), 25, P.TextSecondary,
                TextAnchor.UpperLeft, false, true);

            string heightText;
            if (!room.HasHeight)
            {
                heightText = "Высота: не задана";
            }
            else
            {
                heightText = "Высота: " + Mm(room.HeightMm) + " · " + MeasurementService.SourceLabel(room.HeightSource) +
                             (room.HeightSource != MeasurementSource.ManualMeasurement
                                 ? " · " + MeasurementService.FormatConfidence(room.HeightConfidence)
                                 : "") +
                             (room.HeightConfirmed ? " · подтверждена" : " · не подтверждена");
            }
            UiKit.Label(body, heightText, 25, room.HasHeight && room.HeightConfirmed ? P.TextSecondary : P.Warning,
                TextAnchor.UpperLeft, false, true);

            RoomValidationResult validation = RoomGeometryMath.Validate(room);
            if (validation.GeometryValid)
            {
                UiKit.Label(body,
                    "Площадь: " + MeasurementService.FormatAreaM2(RoomGeometryMath.AreaM2(room)) +
                    " · Периметр: " + Mm(RoomGeometryMath.PerimeterMm(room)),
                    25, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            }

            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);
            for (int i = 0; i < walls.Count; i++)
            {
                RoomWall wall = walls[i];
                Image wallRow = UiKit.Panel(body, "Wall", P.SurfaceAlt, 18);
                var vlg = wallRow.gameObject.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(16, 16, 12, 12);
                vlg.spacing = 3f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;

                UiKit.Label(wallRow.transform, "Стена №" + (wall.Index + 1) + ": " + Mm(wall.LengthMm), 26, P.Text,
                    TextAnchor.UpperLeft, false, true);

                RoomPoint from = room.FindPoint(wall.StartPointId);
                RoomPoint to = room.FindPoint(wall.EndPointId);
                int fromIndex = room.IndexOfPoint(wall.StartPointId) + 1;
                int toIndex = room.IndexOfPoint(wall.EndPointId) + 1;
                string fromText = from != null ? "Точка №" + fromIndex + ": " + MeasurementService.PointSourceLabel(from) : "—";
                string toText = to != null ? "Точка №" + toIndex + ": " + MeasurementService.PointSourceLabel(to) : "—";
                bool allConfirmed = from != null && to != null && from.Confirmed && to.Confirmed;
                UiKit.Label(wallRow.transform, fromText + " → " + toText, 23,
                    allConfirmed ? P.TextSecondary : P.Warning, TextAnchor.UpperLeft, false, true);
            }
        }

        private void BuildObjectsCard(Transform parent, ProjectData project)
        {
            Image card = UiKit.CardGroup(parent, 8f, 22f, 20f, out RectTransform body);
            UiKit.Label(body, "Объекты · " + project.Objects.Count, 30, P.Text, TextAnchor.UpperLeft, true, true);

            if (project.Objects.Count == 0)
            {
                UiKit.Label(body, "Объекты не добавлены.", 25, P.TextSecondary, TextAnchor.UpperLeft, false, true);
                return;
            }

            for (int i = 0; i < project.Objects.Count; i++)
            {
                RoomObjectData obj = project.Objects[i];
                ObjectTypeDefinition def = Ctx.Objects.GetDefinition(obj.Type);

                Image row = UiKit.Panel(body, "ObjectCheck", P.SurfaceAlt, 18);
                var vlg = row.gameObject.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(16, 16, 12, 12);
                vlg.spacing = 2f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;

                UiKit.Label(row.transform, obj.Name, 27, P.Text, TextAnchor.UpperLeft, true, true);
                UiKit.Label(row.transform,
                    "Тип: " + def.DisplayName + " · " + MeasurementService.ObjectSizeText(obj),
                    24, P.TextSecondary, TextAnchor.UpperLeft, false, true);
                UiKit.Label(row.transform, "Положение: " + MeasurementService.ObjectPositionText(obj, project.Room),
                    24, P.TextSecondary, TextAnchor.UpperLeft, false, true);

                string wallText = "—";
                if (obj.NearestWallId >= 0)
                {
                    int wallNumber = MeasurementService.WallNumber(project.Room, obj.NearestWallId);
                    wallText = Mm(obj.DistanceToNearestWallMm) + (wallNumber > 0 ? " · стена №" + wallNumber : "");
                    if (obj.Attachment != null && obj.Attachment.Attached) wallText += " (привязан)";
                }
                UiKit.Label(row.transform, "До ближайшей стены: " + wallText, 24, P.TextSecondary,
                    TextAnchor.UpperLeft, false, true);

                UiKit.Label(row.transform, "Размеры: " + MeasurementService.ObjectSizeStatusLabel(obj), 24,
                    obj.DimensionsConfirmed ? P.Success : P.Warning, TextAnchor.UpperLeft, false, true);

                if (!string.IsNullOrEmpty(obj.PhotoFile))
                {
                    bool exists = Ctx.Photos.PhotoExists(project.Id, obj.PhotoFile);
                    UiKit.Label(row.transform, exists ? "Фото: добавлено" : "Фото: файл не найден", 24,
                        exists ? P.TextSecondary : P.Warning, TextAnchor.UpperLeft, false, true);
                }

                var warnings = new List<string>();
                MeasurementService.CollectObjectWarnings(project, obj, warnings);
                for (int w = 0; w < warnings.Count; w++)
                {
                    // Не дублируем строку о неподтверждённых размерах — она уже показана выше.
                    if (warnings[w].Contains("размеры не подтверждены")) continue;
                    UiKit.Label(row.transform, warnings[w], 23, P.Warning, TextAnchor.UpperLeft, false, true);
                }
            }
        }

        // ---------- Жизненный цикл ----------

        public override bool IsModalHost
        {
            get { return modalOpen; }
        }

        public override void OnHide()
        {
            modalOpen = false;
            CleanupViewObjects();
            if (Ui != null) Ui.SetBackgroundVisible(true);
        }
    }
}
