using System;
using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.Core;
using FurnitureOS.Measurements;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Базовый класс экрана. Экран — это GameObject с RectTransform, который создаётся
    /// UIManager при переходе и уничтожается при уходе с экрана.
    /// </summary>
    public abstract class ScreenBase : MonoBehaviour
    {
        protected AppServices Ctx;
        protected UIManager Ui;
        protected object Parameter;
        protected RectTransform Root;

        protected UiPalette P
        {
            get { return UiKit.Palette; }
        }

        public virtual bool IsModalHost
        {
            get { return false; }
        }

        public void Initialize(AppServices context, UIManager ui, object parameter)
        {
            Ctx = context;
            Ui = ui;
            Parameter = parameter;
            Root = (RectTransform)transform;
            UiKit.Stretch(Root);
        }

        public abstract void Build();

        /// <summary>Вызывается перед уничтожением экрана (остановка AR, камеры, отписка от событий).</summary>
        public virtual void OnHide()
        {
        }

        /// <summary>Пересоздать экран (обновить данные).</summary>
        public virtual void Refresh()
        {
            Ui.ShowScreen(Ui.CurrentId, Ui.BackTarget, Parameter);
        }

        protected RectTransform BuildTopBar(string title, string subtitle = null, Action onBack = null,
            IconType rightIcon = IconType.None, Action onRight = null)
        {
            Image bar = UiKit.Panel(Root, "TopBar", P.Surface, 0);
            RectTransform rt = bar.rectTransform;
            UiKit.AnchorTop(rt, 128f);
            bar.raycastTarget = true;

            float left = 28f;
            if (onBack != null)
            {
                Button back = UiKit.IconBtn(rt, IconType.Back, onBack, ButtonStyle.Secondary, 82f, 38f, 22f);
                RectTransform brt = back.GetComponent<RectTransform>();
                brt.anchorMin = new Vector2(0f, 0.5f);
                brt.anchorMax = new Vector2(0f, 0.5f);
                brt.pivot = new Vector2(0f, 0.5f);
                brt.anchoredPosition = new Vector2(20f, 0f);
                brt.sizeDelta = new Vector2(82f, 82f);
                left = 120f;
            }

            float right = 28f;
            if (rightIcon != IconType.None && onRight != null)
            {
                Button rb = UiKit.IconBtn(rt, rightIcon, onRight, ButtonStyle.Secondary, 82f, 38f, 22f);
                RectTransform rrt = rb.GetComponent<RectTransform>();
                rrt.anchorMin = new Vector2(1f, 0.5f);
                rrt.anchorMax = new Vector2(1f, 0.5f);
                rrt.pivot = new Vector2(1f, 0.5f);
                rrt.anchoredPosition = new Vector2(-20f, 0f);
                rrt.sizeDelta = new Vector2(82f, 82f);
                right = 120f;
            }

            RectTransform titles = UiKit.Group(rt, "Titles", 0f);
            UiKit.Stretch(titles, left, 14f, right, 12f);
            var vlg = titles.GetComponent<VerticalLayoutGroup>();
            vlg.childAlignment = TextAnchor.MiddleLeft;
            vlg.childForceExpandHeight = false;

            UiKit.Label(titles, title, 36, P.Text, TextAnchor.MiddleLeft, true, false);
            if (!string.IsNullOrEmpty(subtitle))
            {
                UiKit.Label(titles, subtitle, 23, P.TextSecondary, TextAnchor.MiddleLeft, false, false);
            }
            return rt;
        }

        protected RectTransform BuildBottomBar(float height = 148f)
        {
            Image bar = UiKit.Panel(Root, "BottomBar", P.Surface, 0);
            UiKit.AnchorBottom(bar.rectTransform, height);
            bar.raycastTarget = true;
            return bar.rectTransform;
        }

        protected RectTransform StretchRow(Transform parent, float left, float top, float right, float bottom, float spacing = 12f)
        {
            RectTransform row = UiKit.Row(parent, "Row", spacing);
            UiKit.Stretch(row, left, top, right, bottom);
            return row;
        }

        protected RectTransform StretchGroup(Transform parent, float left, float top, float right, float bottom, float spacing = 12f)
        {
            RectTransform group = UiKit.Group(parent, "Group", spacing);
            UiKit.Stretch(group, left, top, right, bottom);
            return group;
        }

        protected static string Mm(float value)
        {
            return MeasurementService.FormatMm(value);
        }

        protected static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text ?? "";
            if (maxChars <= 1) return "…";
            return text.Substring(0, maxChars - 1).TrimEnd() + "…";
        }

        protected void Toast(string message, ToastKind kind = ToastKind.Info)
        {
            Ui.ShowToast(message, kind);
        }
    }
}
