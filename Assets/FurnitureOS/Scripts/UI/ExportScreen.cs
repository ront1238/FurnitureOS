using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.Export;
using FurnitureOS.Measurements;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Экран 6. Сохранение и экспорт: локальное сохранение, экспорт в FurnitureOS JSON,
    /// список файлов экспорта и импорт (создаёт новый проект).
    /// </summary>
    public class ExportScreen : ScreenBase
    {
        private ExportScreenMode mode;
        private RectTransform importList;
        private Text exportStatus;
        private Text importStatus;
        private Text saveStatus;

        public override void Build()
        {
            mode = Parameter is ExportScreenMode ? (ExportScreenMode)Parameter : ExportScreenMode.Full;
            ScreenId back = Ui.BackTarget == ScreenId.Home ? ScreenId.Home : Ui.BackTarget;

            BuildTopBar("Сохранение и экспорт", null, () => Ui.ShowScreen(back));

            RectTransform bottom = BuildBottomBar(148);
            RectTransform bottomRow = StretchRow(bottom, 24f, 18f, 24f, 18f);
            // «Готово» завершает работу с проектом и возвращает на главную; стрелка «Назад» — к предыдущему экрану.
            UiKit.Btn(bottomRow, "Готово", IconType.Check, ButtonStyle.Primary, () => Ui.ShowScreen(ScreenId.Home), 104, 32, 24, true);

            RectTransform content = UiKit.Scroll(Root, "Scroll", 16f, new RectOffset(28, 28, 22, 36), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 128f, 0f, 148f);

            if (mode == ExportScreenMode.Full)
            {
                BuildProjectCard(content);
                BuildExportCard(content);
            }
            BuildImportCard(content);
        }

        private void BuildProjectCard(Transform parent)
        {
            ProjectData project = Ctx.Projects.Current;
            Image card = UiKit.CardGroup(parent, 9f, 24f, 22f, out RectTransform body);
            if (project == null)
            {
                UiKit.Label(body, "Проект не открыт", 32, P.Text, TextAnchor.UpperLeft, true, true);
                UiKit.Label(body, "Откройте проект в разделе «Мои проекты», чтобы сохранить или экспортировать его.",
                    26, P.TextSecondary, TextAnchor.UpperLeft, false, true);
                UiKit.Btn(body, "Мои проекты", IconType.Folder, ButtonStyle.Primary,
                    () => Ui.ShowScreen(ScreenId.Projects, ScreenId.Home), 92, 30, 22, true);
                return;
            }

            UiKit.Label(body, "Текущий проект", 25, P.TextSecondary, TextAnchor.UpperLeft, false, false);
            UiKit.Label(body, project.Name, 34, P.Text, TextAnchor.UpperLeft, true, true);

            RectTransform chips = UiKit.Row(body, "Chips", 10f, false);
            UiKit.StatusChip(chips, project.Status);
            UiKit.Chip(chips, "Точек: " + project.Room.Points.Count, P.SurfaceAlt, P.TextSecondary, 24, 46);
            UiKit.Chip(chips, "Объектов: " + project.Objects.Count, P.SurfaceAlt, P.TextSecondary, 24, 46);

            int photoCount = 0;
            var seen = new HashSet<string>();
            for (int i = 0; i < project.Objects.Count; i++)
            {
                string photo = project.Objects[i].PhotoFile;
                if (!string.IsNullOrEmpty(photo) && seen.Add(photo)) photoCount++;
            }
            UiKit.Label(body,
                "Создан: " + MeasurementService.FormatDateTime(project.CreatedAtUtc) +
                " · Изменён: " + MeasurementService.FormatDateTime(project.UpdatedAtUtc) + " · Фото: " + photoCount,
                24, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            UiKit.Label(body, "Проект сохраняется на устройстве автоматически после каждого изменения.",
                24, P.TextMuted, TextAnchor.UpperLeft, false, true);

            UiKit.Btn(body, "Сохранить сейчас", IconType.Save, ButtonStyle.Secondary, OnSaveNow, 96, 30, 22, true);
            saveStatus = UiKit.Label(body, "", 24, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            UpdateSaveStatus();
        }

        private void UpdateSaveStatus()
        {
            if (saveStatus == null) return;
            if (!string.IsNullOrEmpty(Ctx.Projects.LastSaveError))
            {
                saveStatus.text = Ctx.Projects.LastSaveError;
                saveStatus.color = P.Danger;
            }
            else if (Ctx.Projects.LastSavedUtc.HasValue)
            {
                saveStatus.text = "Сохранено: " + MeasurementService.FormatDateTime(Ctx.Projects.LastSavedUtc.Value);
                saveStatus.color = P.TextSecondary;
            }
            else
            {
                saveStatus.text = "";
            }
        }

        private void OnSaveNow()
        {
            string error;
            if (Ctx.Projects.Save(out error))
            {
                Toast("Проект сохранён на устройстве.", ToastKind.Success);
            }
            else
            {
                Toast(error ?? "Не удалось сохранить проект.", ToastKind.Error);
            }
            UpdateSaveStatus();
        }

        private void BuildExportCard(Transform parent)
        {
            Image card = UiKit.CardGroup(parent, 12f, 24f, 22f, out RectTransform body);
            UiKit.Label(body, "Экспорт FurnitureOS JSON", 32, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(body,
                "Файл .furnitureos.json содержит геометрию помещения, размеры, координаты, коммуникации, статусы подтверждения и встроенные фотографии. " +
                "Его можно импортировать обратно в приложение.",
                26, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            UiKit.Btn(body, "Экспортировать проект", IconType.Export, ButtonStyle.Primary, OnExport, 100, 31, 24, true);
            exportStatus = UiKit.Label(body, "", 24, P.Success, TextAnchor.UpperLeft, false, true);
            exportStatus.gameObject.SetActive(false);
        }

        private void OnExport()
        {
            ProjectData project = Ctx.Projects.Current;
            if (project == null)
            {
                Toast("Проект не открыт.", ToastKind.Warning);
                return;
            }
            ExportResult result = Ctx.Export.ExportProject(project);
            if (!result.Success)
            {
                Toast(result.Error ?? "Не удалось экспортировать проект.", ToastKind.Error);
                return;
            }

            exportStatus.text = "Файл создан: " + result.FileName + " · " + MeasurementService.FormatFileSize(result.SizeBytes) +
                                " · встроенных фото: " + result.EmbeddedPhotoCount + "\n" + result.FilePath;
            exportStatus.color = P.Success;
            exportStatus.gameObject.SetActive(true);
            Toast("Файл экспорта создан.", ToastKind.Success);
            RebuildImportList();
        }

        private void BuildImportCard(Transform parent)
        {
            Image card = UiKit.CardGroup(parent, 12f, 24f, 22f, out RectTransform body);
            UiKit.Label(body, "Импорт проекта", 32, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(body,
                "Выберите файл экспорта из списка ниже. Импорт создаёт новый проект и не изменяет существующие данные.",
                26, P.TextSecondary, TextAnchor.UpperLeft, false, true);
            importStatus = UiKit.Label(body, "", 25, P.Success, TextAnchor.UpperLeft, false, true);
            importStatus.gameObject.SetActive(false);
            importList = UiKit.Group(body, "ImportList", 12f);
            RebuildImportList();
        }

        private void RebuildImportList()
        {
            if (importList == null) return;
            for (int i = importList.childCount - 1; i >= 0; i--)
            {
                Destroy(importList.GetChild(i).gameObject);
            }

            List<ExportFileInfo> files = Ctx.Export.ListExports();
            if (files.Count == 0)
            {
                UiKit.Label(importList, "Файлов экспорта пока нет. Экспортируйте проект — файл появится в этом списке.",
                    25, P.TextMuted, TextAnchor.UpperLeft, false, true);
                return;
            }

            for (int i = 0; i < files.Count; i++)
            {
                ExportFileInfo info = files[i];
                Image row = UiKit.Panel(importList, "ExportFile", P.SurfaceAlt, 20);
                var vlg = row.gameObject.AddComponent<VerticalLayoutGroup>();
                vlg.padding = new RectOffset(18, 18, 16, 16);
                vlg.spacing = 6f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = false;

                UiKit.Label(row.transform, info.FileName, 24, P.Text, TextAnchor.UpperLeft, false, true);
                UiKit.Label(row.transform,
                    MeasurementService.FormatFileSize(info.SizeBytes) + " · " + MeasurementService.FormatDateTime(info.ModifiedUtc),
                    23, P.TextSecondary, TextAnchor.UpperLeft, false, true);

                string path = info.FilePath;
                UiKit.Btn(row.transform, "Импортировать", IconType.Import, ButtonStyle.Primary, () => OnImport(path),
                    88, 29, 22, true);
            }
        }

        private void OnImport(string filePath)
        {
            ImportResult result = Ctx.Export.ImportFile(filePath);
            if (!result.Success)
            {
                Toast(result.Error ?? "Не удалось импортировать файл.", ToastKind.Error);
                return;
            }
            string message = "Импортирован проект «" + result.ProjectName + "».";
            if (result.Warnings.Count > 0) message += " Предупреждений: " + result.Warnings.Count + ".";
            message += " Он появился в разделе «Мои проекты».";
            importStatus.text = message;
            importStatus.color = P.Success;
            importStatus.gameObject.SetActive(true);
            Toast("Проект «" + result.ProjectName + "» импортирован.", ToastKind.Success);
        }
    }
}
