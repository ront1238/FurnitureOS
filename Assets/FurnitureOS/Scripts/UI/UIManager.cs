using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using FurnitureOS.AR;
using FurnitureOS.Core;

namespace FurnitureOS.UI
{
    public enum ScreenId
    {
        Home = 0,
        NewProject = 1,
        Projects = 2,
        Scan = 3,
        Objects = 4,
        Preview = 5,
        Export = 6,
        Settings = 7
    }

    public enum ExportScreenMode
    {
        Full = 0,
        ImportOnly = 1
    }

    public enum ToastKind
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Error = 3
    }

    /// <summary>
    /// Управляет интерфейсом: канвас, тема, навигация между экранами, модальные окна и тосты.
    /// Все экраны строятся в коде и пересоздаются при переходе.
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        private const float ReferenceWidth = 1080f;
        private const float ReferenceHeight = 1920f;

        private AppServices ctx;
        private Canvas canvas;
        private CanvasScaler scaler;
        private Image backgroundImage;
        private RectTransform screenLayer;
        private RectTransform overlayLayer;
        private ScreenBase current;
        private ScreenId currentId = ScreenId.Home;
        private ScreenId backTarget = ScreenId.Home;
        private object currentParameter;

        private readonly List<RectTransform> modals = new List<RectTransform>();
        private GameObject toastObject;
        private Coroutine toastRoutine;

        public UiPalette Palette { get; private set; }
        public ARScanner Scanner { get { return ctx.Ar; } }
        public RectTransform OverlayLayer { get { return overlayLayer; } }
        public ScreenId CurrentId { get { return currentId; } }
        public ScreenId BackTarget { get { return backTarget; } }
        public bool HasOpenModal { get { return modals.Count > 0; } }
        public AppServices Context { get { return ctx; } }

        /// <summary>Скрыть/показать непрозрачный фон приложения (скрывается на экране AR, чтобы видеть камеру).</summary>
        public void SetBackgroundVisible(bool visible)
        {
            if (backgroundImage != null) backgroundImage.enabled = visible;
        }

        public void Initialize(AppServices context)
        {
            ctx = context;
            Palette = UiPalette.For(ctx.Settings.Theme);
            UiKit.Palette = Palette;
            BuildCanvas();
            ShowScreen(ScreenId.Home);
        }

        private void BuildCanvas()
        {
            gameObject.layer = 5;

            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            gameObject.AddComponent<GraphicRaycaster>();

            RectTransform safeArea = UiKit.NewRect("SafeArea", transform);
            UiKit.Stretch(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            backgroundImage = UiKit.Panel(safeArea, "Background", Palette.Background, 0);
            UiKit.Stretch(backgroundImage.rectTransform);
            backgroundImage.raycastTarget = false;

            screenLayer = UiKit.NewRect("Screens", safeArea);
            UiKit.Stretch(screenLayer);

            overlayLayer = UiKit.NewRect("Overlays", safeArea);
            UiKit.Stretch(overlayLayer);

            EnsureEventSystem();
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var esGo = new GameObject("EventSystem");
            esGo.transform.SetParent(transform, false);
            esGo.AddComponent<EventSystem>();
            var module = esGo.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        // ---------- Навигация ----------

        public void ShowScreen(ScreenId id, ScreenId backTo = ScreenId.Home, object parameter = null)
        {
            if (current != null)
            {
                try
                {
                    current.OnHide();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
                Destroy(current.gameObject);
                current = null;
            }
            CloseAllModals();

            // Новый экран по умолчанию показывает фон приложения; AR-экран скрывает его сам.
            if (backgroundImage != null) backgroundImage.enabled = true;

            currentId = id;
            backTarget = backTo;
            currentParameter = parameter;

            RectTransform rt = UiKit.NewRect("Screen_" + id, screenLayer);
            UiKit.Stretch(rt);
            ScreenBase screen;
            switch (id)
            {
                case ScreenId.NewProject: screen = rt.gameObject.AddComponent<NewProjectScreen>(); break;
                case ScreenId.Projects: screen = rt.gameObject.AddComponent<ProjectListScreen>(); break;
                case ScreenId.Scan: screen = rt.gameObject.AddComponent<ScanScreen>(); break;
                case ScreenId.Objects: screen = rt.gameObject.AddComponent<ObjectsScreen>(); break;
                case ScreenId.Preview: screen = rt.gameObject.AddComponent<PreviewScreen>(); break;
                case ScreenId.Export: screen = rt.gameObject.AddComponent<ExportScreen>(); break;
                case ScreenId.Settings: screen = rt.gameObject.AddComponent<SettingsScreen>(); break;
                default: screen = rt.gameObject.AddComponent<HomeScreen>(); break;
            }
            current = screen;
            screen.Initialize(ctx, this, parameter);
            screen.Build();
        }

        public void RebuildCurrent()
        {
            if (current != null && current.IsModalHost) return; // не пересоздаём экран с открытым диалогом
            ShowScreen(currentId, backTarget, currentParameter);
        }

        public void SetTheme(AppTheme theme)
        {
            ctx.Settings.SetTheme(theme);
            Palette = UiPalette.For(theme);
            UiKit.Palette = Palette;
            if (backgroundImage != null) backgroundImage.color = Palette.Background;
            if (current != null) Destroy(current.gameObject);
            current = null;
            CloseAllModals();
            ShowScreen(currentId, backTarget, currentParameter);
        }

        public void ToggleTheme()
        {
            SetTheme(Palette.Theme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark);
        }

        /// <summary>Принудительно обновить текущий экран после внешних изменений (например, из модального окна).</summary>
        public void RefreshCurrentScreen()
        {
            if (current != null) current.Refresh();
        }

        // ---------- Модальные окна ----------

        public void RegisterModal(RectTransform modalRoot)
        {
            if (modalRoot != null && !modals.Contains(modalRoot)) modals.Add(modalRoot);
        }

        public void CloseModal(RectTransform modalRoot)
        {
            if (modalRoot == null) return;
            modals.Remove(modalRoot);
            Destroy(modalRoot.gameObject);
        }

        public void CloseAllModals()
        {
            for (int i = 0; i < modals.Count; i++)
            {
                if (modals[i] != null) Destroy(modals[i].gameObject);
            }
            modals.Clear();
        }

        /// <summary>Создаёт корень модального окна с затемнением (на весь overlay-слой).</summary>
        public RectTransform CreateModalRoot(string name)
        {
            RectTransform root = UiKit.NewRect(name, overlayLayer);
            UiKit.Stretch(root);
            Image dim = UiKit.Panel(root, "Dim", Palette.Overlay, 0);
            UiKit.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            RegisterModal(root);
            return root;
        }

        // ---------- Диалог подтверждения ----------

        public void ShowConfirm(string title, string message, string confirmText, Action onConfirm,
            bool danger = false, string cancelText = "Отмена")
        {
            RectTransform root = CreateModalRoot("ConfirmDialog");

            Image card = UiKit.Card(root, "Card", 28);
            RectTransform cardRt = card.rectTransform;
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.sizeDelta = new Vector2(940f, 10f);
            cardRt.anchoredPosition = Vector2.zero;

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 32, 32);
            vlg.spacing = 18f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fitter = card.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            Text titleText = UiKit.Label(card.transform, title, 36, Palette.Text, TextAnchor.MiddleLeft, true, true);
            Text messageText = UiKit.Label(card.transform, message, 29, Palette.TextSecondary, TextAnchor.UpperLeft, false, true);

            RectTransform row = UiKit.Row(card.transform, "Buttons", 14f);
            var rowLe = row.gameObject.AddComponent<LayoutElement>();
            rowLe.preferredHeight = 100f;
            rowLe.minHeight = 100f;
            if (!string.IsNullOrEmpty(cancelText))
            {
                UiKit.Btn(row, cancelText, IconType.None, ButtonStyle.Secondary, () => CloseModal(root), 96, 30, 22, true);
            }
            UiKit.Btn(row, confirmText, IconType.None, danger ? ButtonStyle.Danger : ButtonStyle.Primary, () =>
            {
                CloseModal(root);
                if (onConfirm != null) onConfirm();
            }, 96, 30, 22, true);
        }

        // ---------- Тост ----------

        public void ShowToast(string message, ToastKind kind = ToastKind.Info)
        {
            if (toastObject != null) Destroy(toastObject);
            if (toastRoutine != null) StopCoroutine(toastRoutine);

            Color bg;
            Color fg;
            switch (kind)
            {
                case ToastKind.Error:
                    bg = Palette.Danger; fg = Color.white; break;
                case ToastKind.Success:
                    bg = Palette.Success; fg = Color.white; break;
                case ToastKind.Warning:
                    bg = Palette.Warning; fg = Color.white; break;
                default:
                    bg = Palette.Text; fg = Palette.Background; break;
            }

            Image panel = UiKit.Panel(overlayLayer, "Toast", bg, 24);
            RectTransform rt = panel.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(940f, 10f);
            rt.anchoredPosition = new Vector2(0f, 188f);
            panel.raycastTarget = false;
            rt.SetAsLastSibling();

            var vlg = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 20, 20);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UiKit.Label(panel.transform, message, 28, fg, TextAnchor.MiddleCenter, false, true);
            toastObject = panel.gameObject;
            toastRoutine = StartCoroutine(HideToastAfter(3.6f));
        }

        private IEnumerator HideToastAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (toastObject != null) Destroy(toastObject);
            toastObject = null;
            toastRoutine = null;
        }

        public void HideToast()
        {
            if (toastRoutine != null)
            {
                StopCoroutine(toastRoutine);
                toastRoutine = null;
            }
            if (toastObject != null) Destroy(toastObject);
            toastObject = null;
        }
    }
}
