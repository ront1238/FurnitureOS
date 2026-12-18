using System;
using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.Core;

namespace FurnitureOS.UI
{
    /// <summary>Экран 1. Главная: новый проект, мои проекты, настройки.</summary>
    public class HomeScreen : ScreenBase
    {
        public override void Build()
        {
            RectTransform col = StretchGroup(Root, 36f, 52f, 36f, 32f, 20f);

            // Шапка с логотипом и переключателем темы
            RectTransform header = UiKit.Row(col, "Header", 18f);
            UiKit.Layout(header, -1f, 104f, -1f, -1f, -1f, 104f);

            Image logo = UiKit.Panel(header, "Logo", P.Primary, 26);
            UiKit.Layout(logo, 96f, 96f, 0f, 0f, 96f, 96f);
            UiKit.CenteredIcon(logo.transform, IconType.Cube, 56f, P.OnPrimary);

            RectTransform brand = UiKit.Group(header, "Brand", 0f);
            UiKit.Layout(brand, -1f, -1f, 1f, 0f);
            brand.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            UiKit.Label(brand, "FurnitureOS", 46, P.Text, TextAnchor.MiddleLeft, true, false);
            UiKit.Label(brand, "Сканер помещения", 27, P.TextSecondary, TextAnchor.MiddleLeft, false, false);

            Button themeButton = UiKit.IconBtn(header, P.Theme == AppTheme.Light ? IconType.Moon : IconType.Sun,
                () => Ui.ToggleTheme(), ButtonStyle.Secondary, 84f, 40f, 22f);
            UiKit.Layout(themeButton, 84f, 84f, 0f, 0f, 84f, 84f);

            // Вводная карточка
            Image hero = UiKit.Panel(col, "Hero", P.PrimarySoft, 28);
            var heroLayout = hero.gameObject.AddComponent<VerticalLayoutGroup>();
            heroLayout.padding = new RectOffset(28, 28, 26, 26);
            heroLayout.spacing = 10f;
            heroLayout.childControlWidth = true;
            heroLayout.childControlHeight = true;
            heroLayout.childForceExpandWidth = true;
            heroLayout.childForceExpandHeight = false;
            UiKit.Label(hero.transform, "Обмер помещения для проектирования мебели", 34, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(hero.transform,
                "Снимите контур пола через AR или постройте его вручную, добавьте коммуникации и препятствия, проверьте размеры и сохраните проект в FurnitureOS JSON.",
                27, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            MenuCard(col, IconType.Plus, "Новый проект", "Создать обмер помещения",
                () => Ui.ShowScreen(ScreenId.NewProject, ScreenId.Home), true);
            MenuCard(col, IconType.Folder, "Мои проекты", "Сохранённые проекты, экспорт и импорт",
                () => Ui.ShowScreen(ScreenId.Projects, ScreenId.Home), false);
            MenuCard(col, IconType.Settings, "Настройки", "Тема оформления и параметры AR",
                () => Ui.ShowScreen(ScreenId.Settings, ScreenId.Home), false);

            RectTransform flex = UiKit.NewRect("FlexSpacer", col);
            UiKit.Layout(flex, -1f, 0f, -1f, 1f, -1f, 0f);

            UiKit.Label(col, "Версия 0.1.0 · Все размеры в миллиметрах · Локальная работа без интернета",
                23, P.TextMuted, TextAnchor.MiddleCenter, false, true);
        }

        private void MenuCard(Transform parent, IconType icon, string title, string subtitle, Action onClick, bool primary)
        {
            Color bg = primary ? P.Primary : P.Surface;
            Color fg = primary ? P.OnPrimary : P.Text;
            Color subColor = primary ? UiKit.WithAlpha(P.OnPrimary, 0.86f) : P.TextSecondary;
            Color badgeBg = primary ? UiKit.WithAlpha(P.OnPrimary, 0.18f) : P.PrimarySoft;
            Color iconColor = primary ? P.OnPrimary : P.Primary;

            Image card = UiKit.Panel(parent, "Menu_" + title, bg, 28);
            card.raycastTarget = true;
            UiKit.Layout(card, -1f, 130f, -1f, -1f, -1f, 130f);

            var button = card.gameObject.AddComponent<Button>();
            UiKit.ConfigureButton(button, card);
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

            RectTransform row = StretchRow(card.transform, 24f, 16f, 22f, 16f, 18f);

            Image badge = UiKit.Panel(row, "Badge", badgeBg, 22);
            UiKit.Layout(badge, 78f, 78f, 0f, 0f, 78f, 78f);
            UiKit.CenteredIcon(badge.transform, icon, 42f, iconColor);

            RectTransform texts = UiKit.Group(row, "Texts", 2f);
            UiKit.Layout(texts, -1f, -1f, 1f, 0f);
            texts.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            UiKit.Label(texts, title, 34, fg, TextAnchor.MiddleLeft, true, false);
            UiKit.Label(texts, subtitle, 25, subColor, TextAnchor.MiddleLeft, false, false);

            Image chevron = UiKit.Icon(row, IconType.ChevronRight, 34f, UiKit.WithAlpha(fg, 0.7f));
            UiKit.Layout(chevron, 34f, 34f, 0f, 0f, 34f, 34f);
        }
    }
}
