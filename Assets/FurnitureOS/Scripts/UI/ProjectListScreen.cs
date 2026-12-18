using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.Measurements;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    /// <summary>Список локальных проектов: открытие, экспорт, удаление, переход к импорту.</summary>
    public class ProjectListScreen : ScreenBase
    {
        public override void Build()
        {
            BuildTopBar("Мои проекты", null, () => Ui.ShowScreen(ScreenId.Home), IconType.Import,
                () => Ui.ShowScreen(ScreenId.Export, ScreenId.Projects, ExportScreenMode.ImportOnly));

            RectTransform content = UiKit.Scroll(Root, "Scroll", 16f, new RectOffset(28, 28, 22, 36), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 128f, 0f, 0f);

            List<ProjectSummary> summaries = Ctx.Repository.ListSummaries();
            if (summaries.Count == 0)
            {
                BuildEmptyState(content);
                return;
            }

            for (int i = 0; i < summaries.Count; i++)
            {
                BuildCard(content, summaries[i]);
            }
        }

        private void BuildEmptyState(Transform parent)
        {
            Image card = UiKit.CardGroup(parent, 14f, 28f, 28f, out RectTransform body);
            UiKit.Label(body, "Проектов пока нет", 34, P.Text, TextAnchor.MiddleCenter, true, true);
            UiKit.Label(body,
                "Создайте первый проект, чтобы начать обмер помещения. Проекты сохраняются на устройстве автоматически.",
                27, P.TextSecondary, TextAnchor.MiddleCenter, false, true);
            UiKit.Btn(body, "Новый проект", IconType.Plus, ButtonStyle.Primary, () => Ui.ShowScreen(ScreenId.NewProject, ScreenId.Home),
                100, 32, 24, true);
        }

        private void BuildCard(Transform parent, ProjectSummary summary)
        {
            Image card = UiKit.CardGroup(parent, 10f, 24f, 22f, out RectTransform body);

            RectTransform top = UiKit.Row(body, "Top", 12f);
            RectTransform info = UiKit.Group(top, "Info", 2f);
            UiKit.Layout(info, -1f, -1f, 1f, 0f);
            UiKit.Label(info, summary.Name, 32, P.Text, TextAnchor.MiddleLeft, true, true);
            UiKit.Label(info,
                "Изменён: " + MeasurementService.FormatDateTime(summary.UpdatedAtUtc) +
                " · Создан: " + MeasurementService.FormatDate(summary.CreatedAtUtc),
                23, P.TextSecondary, TextAnchor.MiddleLeft, false, true);
            UiKit.StatusChip(top, summary.Status);

            string stats = "Точек: " + summary.PointCount + " · Объектов: " + summary.ObjectCount + " · Фото: " + summary.PhotoCount;
            UiKit.Label(body, stats, 25, P.TextSecondary, TextAnchor.MiddleLeft, false, true);

            RectTransform actions = UiKit.Row(body, "Actions", 10f);
            string id = summary.Id;
            string name = summary.Name;
            UiKit.Btn(actions, "Открыть", IconType.None, ButtonStyle.Primary, () => OpenProject(id), 92, 29, 22, true);
            UiKit.Btn(actions, "Экспорт", IconType.Export, ButtonStyle.Secondary, () => ExportProject(id), 92, 27, 22, false);
            UiKit.IconBtn(actions, IconType.Trash, () => ConfirmDelete(id, name), ButtonStyle.SoftDanger, 92f, 38f, 22f);
        }

        private void OpenProject(string id)
        {
            string error;
            if (!Ctx.Projects.OpenProject(id, out error))
            {
                Toast(error ?? "Не удалось открыть проект.", ToastKind.Error);
                Refresh();
                return;
            }
            Ui.ShowScreen(ScreenId.Scan, ScreenId.Home);
        }

        private void ExportProject(string id)
        {
            string error;
            if (!Ctx.Projects.OpenProject(id, out error))
            {
                Toast(error ?? "Не удалось открыть проект.", ToastKind.Error);
                Refresh();
                return;
            }
            Ui.ShowScreen(ScreenId.Export, ScreenId.Projects, ExportScreenMode.Full);
        }

        private void ConfirmDelete(string id, string name)
        {
            Ui.ShowConfirm("Удалить проект?",
                "Проект «" + name + "» и все его фотографии будут удалены с устройства. Это действие нельзя отменить.",
                "Удалить", () =>
                {
                    string error;
                    if (Ctx.Projects.DeleteProject(id, out error))
                    {
                        Toast("Проект удалён.", ToastKind.Success);
                    }
                    else
                    {
                        Toast(error ?? "Не удалось удалить проект.", ToastKind.Error);
                    }
                    Refresh();
                }, true);
        }
    }
}
