using System;
using UnityEngine;
using UnityEngine.UI;

namespace FurnitureOS.UI
{
    public enum ButtonStyle
    {
        Primary = 0,
        Secondary = 1,
        Ghost = 2,
        Surface = 3,
        Danger = 4,
        SoftPrimary = 5,
        SoftDanger = 6
    }

    /// <summary>Ссылка на созданное поле ввода с подписью и вспомогательным текстом.</summary>
    public class UiInput
    {
        public RectTransform Root;
        public InputField Field;
        public Image Frame;
        public Text Label;
        public Text Helper;

        public string Value
        {
            get { return Field != null ? Field.text : ""; }
            set { if (Field != null) Field.text = value ?? ""; }
        }

        public void SetHelper(string text, Color color)
        {
            if (Helper == null) return;
            bool show = !string.IsNullOrEmpty(text);
            if (Helper.gameObject.activeSelf != show) Helper.gameObject.SetActive(show);
            if (show)
            {
                Helper.text = text;
                Helper.color = color;
            }
        }
    }

    /// <summary>
    /// Фабрика элементов интерфейса в едином стиле приложения.
    /// Все элементы строятся в коде, используют палитру активной темы и крупные размеры
    /// для управления одной рукой.
    /// </summary>
    public static class UiKit
    {
        public static UiPalette Palette = UiPalette.For(Core.AppTheme.Light);

        private static Font font;

        public static Font GetFont()
        {
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null)
                {
                    font = Font.CreateDynamicFontFromOSFont(new[] { "Roboto", "Arial", "Segoe UI", "Liberation Sans" }, 32);
                }
            }
            return font;
        }

        public static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        // ---------- Геометрия RectTransform ----------

        public static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            return rt;
        }

        /// <summary>Растянуть на родителя с отступами (left/top/right/bottom в единицах канваса).</summary>
        public static RectTransform Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Прикрепить к верхнему краю родителя (высота фиксированная).</summary>
        public static RectTransform AnchorTop(RectTransform rt, float height, float left = 0f, float right = 0f)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -height);
            rt.offsetMax = new Vector2(-right, 0f);
            return rt;
        }

        /// <summary>Прикрепить к нижнему краю родителя (высота фиксированная).</summary>
        public static RectTransform AnchorBottom(RectTransform rt, float height, float left = 0f, float right = 0f)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(left, 0f);
            rt.offsetMax = new Vector2(-right, height);
            return rt;
        }

        /// <summary>Прикрепить к верху с отступом topOffset от верхнего края родителя.</summary>
        public static RectTransform DockTop(RectTransform rt, float topOffset, float height, float left = 0f, float right = 0f)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -(topOffset + height));
            rt.offsetMax = new Vector2(-right, -topOffset);
            return rt;
        }

        /// <summary>Прикрепить к низу с отступом bottomOffset от нижнего края родителя.</summary>
        public static RectTransform DockBottom(RectTransform rt, float bottomOffset, float height, float left = 0f, float right = 0f)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(left, bottomOffset);
            rt.offsetMax = new Vector2(-right, bottomOffset + height);
            return rt;
        }

        /// <summary>Центрировать в родителе с фиксированным размером.</summary>
        public static RectTransform Center(RectTransform rt, float width, float height)
        {
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        public static LayoutElement Layout(Component component, float prefW = -1f, float prefH = -1f, float flexW = -1f,
            float flexH = -1f, float minW = -1f, float minH = -1f)
        {
            var le = component.GetComponent<LayoutElement>();
            if (le == null) le = component.gameObject.AddComponent<LayoutElement>();
            if (prefW >= 0f) le.preferredWidth = prefW;
            if (prefH >= 0f) le.preferredHeight = prefH;
            if (flexW >= 0f) le.flexibleWidth = flexW;
            if (flexH >= 0f) le.flexibleHeight = flexH;
            if (minW >= 0f) le.minWidth = minW;
            if (minH >= 0f) le.minHeight = minH;
            return le;
        }

        // ---------- Базовые элементы ----------

        public static Image Panel(Transform parent, string name, Color color, int radius = 24)
        {
            RectTransform rt = NewRect(name, parent);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            if (radius > 0)
            {
                image.sprite = UiSprites.Rounded(radius);
                image.type = Image.Type.Sliced;
            }
            return image;
        }

        /// <summary>Карточка (Surface, скруглённая) с VerticalLayoutGroup для содержимого.</summary>
        public static Image CardGroup(Transform parent, float spacing, float padX, float padY, out RectTransform body,
            string name = "Card", int radius = 28)
        {
            Image card = Panel(parent, name, Palette.Surface, radius);
            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            int px = Mathf.RoundToInt(padX), py = Mathf.RoundToInt(padY);
            vlg.padding = new RectOffset(px, px, py, py);
            vlg.spacing = spacing;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.UpperLeft;
            body = card.rectTransform;
            return card;
        }

        public static Image Card(Transform parent, string name = "Card", int radius = 28)
        {
            return Panel(parent, name, Palette.Surface, radius);
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft,
            bool bold = false, bool wrap = true)
        {
            RectTransform rt = NewRect("Text", parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = GetFont();
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.05f;
            t.text = text ?? "";
            return t;
        }

        public static Image Icon(Transform parent, IconType type, float size, Color color)
        {
            RectTransform rt = NewRect("Icon_" + type, parent);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = UiIcons.Get(type);
            image.color = color;
            image.raycastTarget = false;
            image.preserveAspect = true;
            if (size > 0f) rt.sizeDelta = new Vector2(size, size);
            return image;
        }

        /// <summary>Иконка, центрированная в родителе (для кнопок без текста).</summary>
        public static Image CenteredIcon(Transform parent, IconType type, float size, Color color)
        {
            Image image = Icon(parent, type, size, color);
            RectTransform rt = image.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(size, size);
            return image;
        }

        public static void ResolveButtonColors(ButtonStyle style, out Color bg, out Color fg)
        {
            switch (style)
            {
                case ButtonStyle.Primary:
                    bg = Palette.Primary; fg = Palette.OnPrimary; break;
                case ButtonStyle.Secondary:
                    bg = Palette.SurfaceAlt; fg = Palette.Text; break;
                case ButtonStyle.Ghost:
                    bg = new Color(0f, 0f, 0f, 0f); fg = Palette.Primary; break;
                case ButtonStyle.Surface:
                    bg = Palette.Surface; fg = Palette.Text; break;
                case ButtonStyle.Danger:
                    bg = Palette.Danger; fg = Color.white; break;
                case ButtonStyle.SoftPrimary:
                    bg = Palette.PrimarySoft; fg = Palette.Primary; break;
                case ButtonStyle.SoftDanger:
                    bg = Palette.DangerSoft; fg = Palette.Danger; break;
                default:
                    bg = Palette.SurfaceAlt; fg = Palette.Text; break;
            }
        }

        public static Button Btn(Transform parent, string label, IconType icon, ButtonStyle style, Action onClick,
            int height = 104, int fontSize = 32, int radius = 24, bool expand = false, float preferredWidth = -1f)
        {
            Color bg, fg;
            ResolveButtonColors(style, out bg, out fg);

            Image image = Panel(parent, "Button_" + (string.IsNullOrEmpty(label) ? icon.ToString() : label), bg, radius);
            image.raycastTarget = true;

            // В горизонтальных строках кнопка без flexibleWidth должна иметь собственную ширину,
            // иначе HorizontalLayoutGroup сожмёт её до нуля. Оцениваем ширину по тексту.
            float estWidth = preferredWidth;
            if (estWidth < 0f && !expand)
            {
                if (!string.IsNullOrEmpty(label))
                {
                    estWidth = Mathf.CeilToInt(label.Length * fontSize * 0.60f) + 48f;
                    if (icon != IconType.None) estWidth += 44f;
                }
                else
                {
                    estWidth = height;
                }
            }
            Layout(image, expand ? -1f : estWidth, height, expand ? 1f : 0f, -1f, -1f, height);

            var button = image.gameObject.AddComponent<Button>();
            ConfigureButton(button, image);
            if (onClick != null)
            {
                button.onClick.AddListener(() =>
                {
                    try
                    {
                        onClick();
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                    }
                });
            }

            bool hasIcon = icon != IconType.None;
            bool hasText = !string.IsNullOrEmpty(label);

            if (hasIcon && hasText)
            {
                RectTransform content = NewRect("Content", image.transform);
                Stretch(content, 12f, 0f, 12f, 0f);
                var hlg = content.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.childAlignment = TextAnchor.MiddleCenter;
                hlg.spacing = 12f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = false;

                Image iconImage = Icon(content, icon, 40f, fg);
                Layout(iconImage, 40f, 40f, 0f, 0f, 40f, 40f);

                Text text = Label(content, label, fontSize, fg, TextAnchor.MiddleCenter, false, false);
                Layout(text, -1f, -1f, 0f, 0f);
            }
            else if (hasIcon)
            {
                CenteredIcon(image.transform, icon, Mathf.Min(height * 0.46f, 48f), fg);
            }
            else if (hasText)
            {
                Text text = Label(image.transform, label, fontSize, fg, TextAnchor.MiddleCenter, false, false);
                Stretch(text.rectTransform, 14f, 4f, 14f, 4f);
            }

            return button;
        }

        public static Button IconBtn(Transform parent, IconType icon, Action onClick, ButtonStyle style = ButtonStyle.Secondary,
            float size = 96f, float iconSize = 44f, float radius = 24f, float flexW = 0f)
        {
            Button button = Btn(parent, "", icon, style, onClick, Mathf.RoundToInt(size), 32, Mathf.RoundToInt(radius), false);
            Layout(button, size, size, flexW, -1f, size, size);
            // Меняем размер иконки под кнопку.
            for (int i = 0; i < button.transform.childCount; i++)
            {
                var iconImage = button.transform.GetChild(i).GetComponent<Image>();
                if (iconImage != null)
                {
                    iconImage.rectTransform.sizeDelta = new Vector2(iconSize, iconSize);
                }
            }
            return button;
        }

        public static void ConfigureButton(Button button, Graphic target)
        {
            button.targetGraphic = target;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.93f, 0.93f, 0.93f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.62f, 0.62f, 0.62f, 0.45f);
            colors.fadeDuration = 0.05f;
            colors.colorMultiplier = 1f;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
        }

        /// <summary>Небольшая цветная плашка-статус. Возвращает Image с LayoutElement.</summary>
        public static Image Chip(Transform parent, string text, Color bg, Color fg, int fontSize = 24, int height = 46)
        {
            Image chip = Panel(parent, "Chip", bg, height / 2);
            float width = Mathf.CeilToInt((text != null ? text.Length : 0) * fontSize * 0.62f) + 38f;
            Layout(chip, width, height, 0f, -1f, width, height);
            Text label = Label(chip.transform, text, fontSize, fg, TextAnchor.MiddleCenter, false, false);
            Stretch(label.rectTransform, 8f, 0f, 8f, 0f);
            return chip;
        }

        /// <summary>Цветная плашка статуса проекта («Черновик», «Измерен», «Проверен»).</summary>
        public static Image StatusChip(Transform parent, FurnitureOS.Projects.ProjectStatus status, int fontSize = 24, int height = 46)
        {
            Color bg, fg;
            switch (status)
            {
                case FurnitureOS.Projects.ProjectStatus.Verified:
                    bg = Palette.SuccessSoft; fg = Palette.Success; break;
                case FurnitureOS.Projects.ProjectStatus.Measured:
                    bg = Palette.PrimarySoft; fg = Palette.Primary; break;
                default:
                    bg = Palette.SurfaceAlt; fg = Palette.TextSecondary; break;
            }
            return Chip(parent, FurnitureOS.Measurements.MeasurementService.StatusLabel(status), bg, fg, fontSize, height);
        }

        /// <summary>Цветной кружок-индикатор типа объекта с символом внутри.</summary>
        public static Image TypeBadge(Transform parent, Color color, string symbol, float size = 72f)
        {
            Image badge = Panel(parent, "TypeBadge", WithAlpha(color, 0.22f), 20);
            Layout(badge, size, size, 0f, 0f, size, size);
            Text label = Label(badge.transform, symbol, Mathf.RoundToInt(size * 0.46f), color, TextAnchor.MiddleCenter, true, false);
            Stretch(label.rectTransform);
            return badge;
        }

        // ---------- Layout-группы ----------

        public static RectTransform Group(Transform parent, string name, float spacing = 12f, bool expandWidth = true)
        {
            RectTransform rt = NewRect(name, parent);
            var vlg = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = new RectOffset(0, 0, 0, 0);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = expandWidth;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.UpperLeft;
            return rt;
        }

        public static RectTransform Row(Transform parent, string name, float spacing = 12f, bool expandWidth = true)
        {
            RectTransform rt = NewRect(name, parent);
            var hlg = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.padding = new RectOffset(0, 0, 0, 0);
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = expandWidth;
            hlg.childForceExpandHeight = false;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            return rt;
        }

        public static void Spacer(Transform parent, float height)
        {
            RectTransform rt = NewRect("Spacer", parent);
            Layout(rt, -1f, 0f, -1f, -1f, -1f, 0f);
            var le = rt.GetComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
        }

        /// <summary>Прокручиваемая область (вертикальная). Возвращает Content для наполнения.</summary>
        public static RectTransform Scroll(Transform parent, string name, float spacing, RectOffset padding, out ScrollRect scrollRect)
        {
            RectTransform root = NewRect(name, parent);
            var bg = root.gameObject.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0f);
            bg.raycastTarget = true;

            var scroll = root.gameObject.AddComponent<ScrollRect>();
            RectTransform viewport = NewRect("Viewport", root);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            RectTransform content = NewRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = new Vector2(0f, 0f);
            content.offsetMax = new Vector2(0f, 0f);

            var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = padding;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childAlignment = TextAnchor.UpperLeft;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.135f;
            scroll.scrollSensitivity = 45f;
            scrollRect = scroll;
            return content;
        }

        /// <summary>Поле ввода с подписью (сверху) и вспомогательным текстом (снизу).</summary>
        public static UiInput Input(Transform parent, string label, string value, string placeholder,
            InputField.ContentType contentType = InputField.ContentType.Standard, int height = 96, bool multiline = false,
            string helper = null)
        {
            var ui = new UiInput();
            RectTransform root = Group(parent, "Input_" + (label ?? "field"), 8f);
            ui.Root = root;

            if (!string.IsNullOrEmpty(label))
            {
                Text labelText = Label(root, label, 26, Palette.TextSecondary, TextAnchor.MiddleLeft, false, false);
                ui.Label = labelText;
            }

            Image frame = Panel(root, "Frame", Palette.SurfaceAlt, 20);
            frame.raycastTarget = true;
            Layout(frame, -1f, height, -1f, -1f, -1f, height);
            ui.Frame = frame;

            var field = frame.gameObject.AddComponent<InputField>();

            RectTransform textArea = NewRect("TextArea", frame.transform);
            Stretch(textArea, 24f, 10f, 24f, 10f);
            textArea.gameObject.AddComponent<RectMask2D>();

            Text textComp = Label(textArea, "", multiline ? 30 : 32, Palette.Text,
                multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft, false, true);
            Stretch(textComp.rectTransform);

            Text placeholderComp = Label(textArea, placeholder ?? "", multiline ? 30 : 32, WithAlpha(Palette.TextMuted, 0.9f),
                multiline ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft, false, true);
            placeholderComp.fontStyle = FontStyle.Italic;
            Stretch(placeholderComp.rectTransform);

            field.textComponent = textComp;
            field.placeholder = placeholderComp;
            field.targetGraphic = frame;
            field.contentType = contentType;
            field.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            field.customCaretColor = true;
            field.caretColor = Palette.Text;
            field.selectionColor = WithAlpha(Palette.Primary, 0.35f);
            field.caretBlinkRate = 1.2f;
            field.caretWidth = 3;
            field.characterLimit = 0;
            field.text = value ?? "";

            ColorBlock colors = field.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.pressedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.6f);
            colors.fadeDuration = 0.05f;
            colors.colorMultiplier = 1f;
            field.colors = colors;
            field.transition = Selectable.Transition.ColorTint;
            ui.Field = field;

            Text helperText = Label(root, helper ?? "", 24, Palette.TextMuted, TextAnchor.UpperLeft, false, true);
            ui.Helper = helperText;
            helperText.gameObject.SetActive(!string.IsNullOrEmpty(helper));

            return ui;
        }

        /// <summary>Строка настроек с переключателем-флажком (квадрат с галочкой).</summary>
        public static Button CheckRow(Transform parent, string text, string hint, bool value, Action<bool> onToggle)
        {
            Color bg = Palette.Surface;
            Image row = Panel(parent, "CheckRow", bg, 24);
            row.raycastTarget = true;
            Layout(row, -1f, 108f, -1f, -1f, -1f, 108f);
            var button = row.gameObject.AddComponent<Button>();
            ConfigureButton(button, row);

            RectTransform inner = NewRect("Inner", row.transform);
            Stretch(inner, 24f, 16f, 24f, 16f);
            var hlg = inner.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 18f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            hlg.childAlignment = TextAnchor.MiddleLeft;

            Image box = Panel(inner, "Box", value ? Palette.Primary : Palette.SurfaceAlt, 12);
            Layout(box, 52f, 52f, 0f, 0f, 52f, 52f);
            Image check = CenteredIcon(box.transform, IconType.Check, 34f, Palette.OnPrimary);
            check.name = "Check";
            check.gameObject.SetActive(value);

            RectTransform textGroup = Group(inner, "Texts", 2f);
            Layout(textGroup, -1f, -1f, 1f, 0f);
            Label(textGroup, text, 30, Palette.Text, TextAnchor.MiddleLeft, false, true);
            if (!string.IsNullOrEmpty(hint)) Label(textGroup, hint, 23, Palette.TextMuted, TextAnchor.UpperLeft, false, true);

            bool state = value;
            button.onClick.AddListener(() =>
            {
                state = !state;
                // Мгновенно обновляем флажок, затем сообщаем вызывающему коду.
                box.color = state ? Palette.Primary : Palette.SurfaceAlt;
                check.gameObject.SetActive(state);
                try
                {
                    onToggle(state);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            });
            return button;
        }
    }
}
