using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.AR;
using FurnitureOS.Core;

namespace FurnitureOS.UI
{
    /// <summary>Экран настроек: тема, параметры AR, сведения о данных и приложении.</summary>
    public class SettingsScreen : ScreenBase
    {
        public override void Build()
        {
            BuildTopBar("Настройки", null, () => Ui.ShowScreen(ScreenId.Home));

            RectTransform content = UiKit.Scroll(Root, "Scroll", 14f, new RectOffset(28, 28, 22, 40), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 128f, 0f, 0f);

            // Оформление
            SectionLabel(content, "Оформление");
            Image themeCard = UiKit.CardGroup(content, 0f, 16f, 16f, out RectTransform themeBody);
            RectTransform themeRow = UiKit.Row(themeBody, "ThemeRow", 12f);
            bool light = P.Theme == AppTheme.Light;
            UiKit.Btn(themeRow, "Светлая", IconType.Sun, light ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary,
                () => { if (P.Theme != AppTheme.Light) Ui.SetTheme(AppTheme.Light); }, 96, 28, 22, true);
            UiKit.Btn(themeRow, "Тёмная", IconType.Moon, !light ? ButtonStyle.SoftPrimary : ButtonStyle.Secondary,
                () => { if (P.Theme != AppTheme.Dark) Ui.SetTheme(AppTheme.Dark); }, 96, 28, 22, true);

            // AR
            SectionLabel(content, "AR-сканирование");

            UiKit.CheckRow(content, "Горизонтальные плоскости (пол)",
                "Нужны для снятия углов помещения через AR Raycast", Ctx.Settings.DetectHorizontalPlanes,
                value => Ctx.Settings.SetPlanes(value, Ctx.Settings.DetectVerticalPlanes, Ctx.Settings.ShowPlanes));

            UiKit.CheckRow(content, "Вертикальные плоскости (стены)",
                "Помогают AR-системе ориентироваться в помещении", Ctx.Settings.DetectVerticalPlanes,
                value => Ctx.Settings.SetPlanes(Ctx.Settings.DetectHorizontalPlanes, value, Ctx.Settings.ShowPlanes));

            UiKit.CheckRow(content, "Показывать найденные плоскости",
                "Сетка плоскостей поверх изображения камеры", Ctx.Settings.ShowPlanes,
                value => Ctx.Settings.SetPlanes(Ctx.Settings.DetectHorizontalPlanes, Ctx.Settings.DetectVerticalPlanes, value));

            string arStatus;
            Color arColor;
            switch (Ctx.Ar.SupportState)
            {
                case ARSupportState.Checking:
                case ARSupportState.Unknown:
                    arStatus = "Проверка поддержки AR…";
                    arColor = P.TextSecondary;
                    break;
                case ARSupportState.Supported:
                    arStatus = Ctx.Ar.SupportMessage;
                    arColor = P.Success;
                    break;
                default:
                    arStatus = Ctx.Ar.SupportMessage;
                    arColor = P.Warning;
                    break;
            }

            Image arCard = UiKit.CardGroup(content, 8f, 24f, 20f, out RectTransform arBody);
            UiKit.Label(arBody, arStatus, 26, arColor, TextAnchor.UpperLeft, true, true);
            UiKit.Label(arBody,
                "Изменения применяются при следующем запуске AR-сканирования. На устройствах без поддержки AR приложение автоматически работает в ручном режиме.",
                24, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            // Данные
            SectionLabel(content, "Данные");
            Image dataCard = UiKit.CardGroup(content, 8f, 24f, 22f, out RectTransform dataBody);
            UiKit.Label(dataBody, "Папка данных приложения", 26, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(dataBody, Ctx.Repository.RootDir, 23, P.TextSecondary, TextAnchor.UpperLeft, false, true);

            List<FurnitureOS.Projects.ProjectSummary> summaries = Ctx.Repository.ListSummaries();
            int exportCount = Ctx.Export.ListExports().Count;
            UiKit.Label(dataBody,
                "Проектов: " + summaries.Count + " · Файлов экспорта: " + exportCount + " · Фото хранятся в папках проектов",
                24, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            UiKit.Label(dataBody,
                "Проекты, фотографии и экспортированные файлы хранятся только на этом устройстве. Приложение не использует интернет и облачные сервисы.",
                24, P.TextMuted, TextAnchor.UpperLeft, false, true);

            // О приложении
            SectionLabel(content, "О приложении");
            Image aboutCard = UiKit.CardGroup(content, 8f, 24f, 22f, out RectTransform aboutBody);
            UiKit.Label(aboutBody, "FurnitureOS Scanner", 32, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(aboutBody, "Версия 0.1.0 (MVP)", 26, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            UiKit.Label(aboutBody,
                "Все внутренние размеры хранятся в миллиметрах. AR-измерения приблизительны: их точность зависит от устройства, освещения и покрытия пола. " +
                "Неподтверждённые измерения помечаются в интерфейсе. Приложение помогает сократить время обмера, но не заменяет контрольный замер.",
                25, P.TextSecondary, TextAnchor.UpperLeft, false, true);
        }

        private void SectionLabel(Transform parent, string text)
        {
            Text label = UiKit.Label(parent, text, 26, P.TextSecondary, TextAnchor.LowerLeft, true, false);
            var le = label.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 46f;
            le.minHeight = 46f;
        }
    }
}
