using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using FurnitureOS.AR;
using FurnitureOS.Core;
using FurnitureOS.Export;
using FurnitureOS.Objects;
using FurnitureOS.Projects;
using FurnitureOS.Scanning;
using FurnitureOS.Storage;
using FurnitureOS.UI;

namespace FurnitureOS.Tests.PlayMode
{
    /// <summary>
    /// Интеграционный PlayMode-тест: собирает реальные сервисы и UIManager (как AppBootstrap),
    /// программно нажимает кнопки и проходит весь пользовательский сценарий от главного экрана
    /// до экспорта/импорта, проверки и смены темы.
    /// </summary>
    public class AppFlowPlayModeTests
    {
        private string tempDir;
        private GameObject root;
        private AppServices ctx;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "FurnitureOS_PlayTests", System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            root = new GameObject("TestApp");
            var settings = new AppSettings(); // значения по умолчанию, без PlayerPrefs
            var repo = new ProjectRepository(tempDir);
            var catalog = ObjectCatalog.CreateDefault();
            ctx = new AppServices
            {
                Settings = settings,
                Repository = repo,
                Catalog = catalog,
                Objects = new ObjectManager(catalog),
                Export = new ProjectExportService(repo),
                Photos = new PhotoManager(repo),
                Materials = new MaterialFactory(null, null)
            };
            ctx.Projects = new ProjectManager(repo, ctx.Objects);
            ctx.RoomBuilder = ctx.Projects.RoomBuilder;

            ctx.Ar = new GameObject("ARScanner").AddComponent<ARScanner>();
            ctx.Ar.transform.SetParent(root.transform, false);
            ctx.Scan = new RoomScanService(ctx);
            ctx.Ar.Initialize(ctx, null, null);
            ctx.Ui = new GameObject("UIManager").AddComponent<UIManager>();
            ctx.Ui.transform.SetParent(root.transform, false);
            ctx.Ui.Initialize(ctx);

            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (root != null) Object.Destroy(root);
            foreach (string name in new[] { "PreviewCamera", "RoomScene" })
            {
                GameObject leftover = GameObject.Find(name);
                if (leftover != null) Object.Destroy(leftover);
            }
            yield return null;
            yield return null;
            try
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
            catch (IOException)
            {
                // временная папка теста
            }
        }

        private static GameObject Screen(ScreenId id)
        {
            return GameObject.Find("Screen_" + id);
        }

        private static Button FindButton(GameObject scope, string buttonName)
        {
            Assert.That(scope, Is.Not.Null, "Не найден объект для поиска кнопки " + buttonName);
            foreach (Button button in scope.GetComponentsInChildren<Button>(true))
            {
                if (button.gameObject.name == buttonName) return button;
            }
            return null;
        }

        private static Button RequireButton(GameObject scope, string buttonName)
        {
            Button button = FindButton(scope, buttonName);
            Assert.That(button, Is.Not.Null, "Кнопка не найдена: " + buttonName);
            return button;
        }

        private static InputField FindInputByName(GameObject scope, string inputRootName)
        {
            foreach (Transform t in scope.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == inputRootName) return t.GetComponentInChildren<InputField>(true);
            }
            return null;
        }

        private static InputField RequireInputByName(GameObject scope, string inputRootName)
        {
            InputField field = FindInputByName(scope, inputRootName);
            Assert.That(field, Is.Not.Null, "Поле ввода не найдено: " + inputRootName);
            return field;
        }

        private static InputField FindInputByPlaceholder(GameObject scope, string placeholder)
        {
            foreach (InputField field in scope.GetComponentsInChildren<InputField>(true))
            {
                var text = field.placeholder as Text;
                if (text != null && text.text == placeholder) return field;
            }
            return null;
        }

        private static InputField RequireInputByPlaceholder(GameObject scope, string placeholder)
        {
            InputField field = FindInputByPlaceholder(scope, placeholder);
            Assert.That(field, Is.Not.Null, "Поле ввода с подсказкой не найдено: " + placeholder);
            return field;
        }

        private static Button FindCheckRow(GameObject scope, string label)
        {
            foreach (Button button in scope.GetComponentsInChildren<Button>(true))
            {
                foreach (Text text in button.GetComponentsInChildren<Text>(true))
                {
                    if (text.text == label) return button;
                }
            }
            return null;
        }

        private static IEnumerator Frames(int count = 2)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator FullUserScenario_WorksAcrossAllScreens()
        {
            // ---------- 1. Главный экран ----------
            GameObject home = Screen(ScreenId.Home);
            Assert.That(home, Is.Not.Null, "Главный экран не открылся.");
            RequireButton(home, "Menu_Новый проект").onClick.Invoke();
            yield return Frames();

            // ---------- 2. Создание проекта ----------
            GameObject newProject = Screen(ScreenId.NewProject);
            Assert.That(newProject, Is.Not.Null);
            RequireInputByName(newProject, "Input_Название проекта *").text = "PlayMode Kitchen";
            RequireInputByName(newProject, "Input_Высота помещения, мм (если известна)").text = "2700";
            RequireInputByName(newProject, "Input_Комментарий").text = "Сценарий PlayMode";
            RequireButton(newProject, "Button_Создать и сканировать").onClick.Invoke();
            yield return Frames();

            Assert.That(ctx.Projects.HasOpenProject, Is.True, "Проект не создан.");
            Assert.That(ctx.Projects.Current.Name, Is.EqualTo("PlayMode Kitchen"));
            Assert.That(ctx.Projects.Current.Room.HeightMm, Is.EqualTo(2700f));
            Assert.That(Screen(ScreenId.Scan), Is.Not.Null, "Экран сканирования не открылся.");

            // В редакторе AR недоступен — ждём завершения проверки и убеждаемся, что открыт ручной режим.
            float timeout = 5f;
            while (ctx.Ar.SupportState == ARSupportState.Checking && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            yield return Frames();
            Assert.That(ctx.Ar.SupportState, Is.EqualTo(ARSupportState.Unsupported));
            Assert.That(Screen(ScreenId.Scan), Is.Not.Null);

            // ---------- 3. Ручное построение помещения ----------
            GameObject scan = Screen(ScreenId.Scan);
            RequireInputByPlaceholder(scan, "Ширина A, мм").text = "3000";
            RequireInputByPlaceholder(scan, "Глубина B, мм").text = "4000";
            RequireButton(scan, "Button_Создать").onClick.Invoke();
            yield return Frames();

            Assert.That(ctx.Projects.Current.Room.Points.Count, Is.EqualTo(4), "Прямоугольник не создан.");
            Assert.That(ctx.Projects.Current.Status, Is.EqualTo(ProjectStatus.Measured));

            // Добавляем точку вручную (выступ-«зуб» внутрь контура).
            scan = Screen(ScreenId.Scan);
            RequireInputByPlaceholder(scan, "X, мм").text = "1000";
            RequireInputByPlaceholder(scan, "Z, мм").text = "2000";
            RequireButton(scan, "Button_Добавить").onClick.Invoke();
            yield return Frames();
            Assert.That(ctx.Projects.Current.Room.Points.Count, Is.EqualTo(5), "Точка не добавлена.");
            Assert.That(ctx.Projects.Current.Room.Points[4].Confirmed, Is.True);

            RequireButton(Screen(ScreenId.Scan), "Button_Далее: коммуникации").onClick.Invoke();
            yield return Frames();

            // ---------- 4. Коммуникации и препятствия ----------
            GameObject objects = Screen(ScreenId.Objects);
            Assert.That(objects, Is.Not.Null, "Экран коммуникаций не открылся.");
            RequireButton(objects, "Button_Добавить объект").onClick.Invoke();
            yield return Frames();

            GameObject catalog = GameObject.Find("CatalogSheet");
            Assert.That(catalog, Is.Not.Null, "Каталог объектов не открылся.");
            int typeRows = 0;
            foreach (Button b in catalog.GetComponentsInChildren<Button>(true))
            {
                if (b.gameObject.name.StartsWith("Type_")) typeRows++;
            }
            Assert.That(typeRows, Is.EqualTo(14), "В каталоге должно быть 14 типов объектов.");
            RequireButton(catalog, "Type_Socket").onClick.Invoke();
            yield return Frames();

            Assert.That(ctx.Projects.Current.Objects.Count, Is.EqualTo(1));
            GameObject editor = GameObject.Find("ObjectEditor");
            Assert.That(editor, Is.Not.Null, "Редактор объекта не открылся.");

            RequireInputByName(editor, "Input_Название").text = "Розетка у мойки";
            RequireInputByName(editor, "Input_Ширина (вдоль стены), мм").text = "100";
            RequireInputByName(editor, "Input_Отступ от угла стены до центра, мм").text = "1200";
            Button confirmRow = FindCheckRow(editor, "Размеры подтверждены");
            Assert.That(confirmRow, Is.Not.Null, "Не найден переключатель подтверждения размеров.");
            confirmRow.onClick.Invoke();
            yield return null;
            RequireButton(GameObject.Find("ObjectEditor"), "Button_Сохранить").onClick.Invoke();
            yield return Frames();

            Assert.That(GameObject.Find("ObjectEditor"), Is.Null, "Редактор объекта не закрылся после сохранения.");
            RoomObjectData socket = ctx.Projects.Current.Objects[0];
            Assert.That(socket.Name, Is.EqualTo("Розетка у мойки"));
            Assert.That(socket.WidthMm, Is.EqualTo(100f));
            Assert.That(socket.Attachment.OffsetAlongWallMm, Is.EqualTo(1200f).Within(0.01f));
            Assert.That(socket.DimensionsConfirmed, Is.True);
            Assert.That(socket.Attachment.Attached, Is.True);
            Assert.That(socket.PositionMm.x, Is.EqualTo(1200f).Within(0.01f));
            Assert.That(socket.PositionMm.z, Is.EqualTo(6f).Within(0.01f));

            // ---------- 5. Проверка помещения: 3D и 2D ----------
            objects = Screen(ScreenId.Objects);
            Assert.That(objects, Is.Not.Null);
            RequireButton(objects, "Button_Проверка").onClick.Invoke();
            yield return Frames();

            GameObject preview = Screen(ScreenId.Preview);
            Assert.That(preview, Is.Not.Null, "Экран проверки не открылся.");
            Assert.That(GameObject.Find("PreviewCamera"), Is.Not.Null, "3D-камера не создана.");
            Assert.That(GameObject.Find("RoomScene"), Is.Not.Null, "3D-сцена помещения не создана.");

            // Переключаемся на 2D-вид сверху.
            Transform controls = preview.transform.Find("Controls");
            Assert.That(controls, Is.Not.Null, "Панель управления видом не найдена.");
            Assert.That(controls.childCount, Is.GreaterThanOrEqualTo(5));
            controls.GetChild(0).GetComponent<Button>().onClick.Invoke();
            yield return Frames();
            preview = Screen(ScreenId.Preview);
            Assert.That(GameObject.Find("PreviewCamera"), Is.Null, "3D-камера должна быть удалена в 2D-режиме.");
            PlanView planView = preview.GetComponentInChildren<PlanView>(true);
            Assert.That(planView, Is.Not.Null, "2D-план не создан.");
            planView.ZoomBy(1.3f);
            planView.FitToView();

            // Возвращаемся в 3D (кнопка Fit не должна падать).
            controls = preview.transform.Find("Controls");
            controls.GetChild(0).GetComponent<Button>().onClick.Invoke();
            yield return Frames();
            preview = Screen(ScreenId.Preview);
            Assert.That(GameObject.Find("PreviewCamera"), Is.Not.Null, "3D-камера не восстановлена.");
            controls = preview.transform.Find("Controls");
            controls.GetChild(1).GetComponent<Button>().onClick.Invoke();
            controls.GetChild(2).GetComponent<Button>().onClick.Invoke();
            controls.GetChild(3).GetComponent<Button>().onClick.Invoke();
            yield return null;

            // Лист проверки: подтверждаем проект как проверенный.
            controls.GetChild(4).GetComponent<Button>().onClick.Invoke();
            yield return Frames();
            GameObject sheet = GameObject.Find("CheckSheet");
            Assert.That(sheet, Is.Not.Null, "Лист проверки не открылся.");
            Button verify = RequireButton(sheet, "Button_Отметить проверенным");
            Assert.That(verify.interactable, Is.True, "Проект должен быть готов к подтверждению.");
            verify.onClick.Invoke();
            yield return Frames();

            Assert.That(ctx.Projects.Current.Status, Is.EqualTo(ProjectStatus.Verified));
            Assert.That(GameObject.Find("CheckSheet"), Is.Null, "Лист проверки не закрылся.");

            // ---------- 6. Сохранение, экспорт, импорт ----------
            preview = Screen(ScreenId.Preview);
            Assert.That(preview, Is.Not.Null);
            RequireButton(preview, "Button_Экспорт").onClick.Invoke();
            yield return Frames();

            GameObject export = Screen(ScreenId.Export);
            Assert.That(export, Is.Not.Null, "Экран экспорта не открылся.");
            RequireButton(export, "Button_Сохранить сейчас").onClick.Invoke();
            yield return null;
            Assert.That(ctx.Projects.LastSaveError, Is.Null);

            Assert.That(ctx.Export.ListExports().Count, Is.EqualTo(0));
            RequireButton(Screen(ScreenId.Export), "Button_Экспортировать проект").onClick.Invoke();
            yield return Frames();
            Assert.That(ctx.Export.ListExports().Count, Is.EqualTo(1), "Файл экспорта не создан.");

            export = Screen(ScreenId.Export);
            RequireButton(export, "Button_Импортировать").onClick.Invoke();
            yield return Frames();
            var summaries = ctx.Repository.ListSummaries();
            Assert.That(summaries.Count, Is.EqualTo(2), "Импортированный проект не появился в хранилище.");
            Assert.That(summaries.Exists(s => s.Name == "PlayMode Kitchen (импорт)"), Is.True);

            RequireButton(Screen(ScreenId.Export), "Button_Готово").onClick.Invoke();
            yield return Frames();
            Assert.That(Screen(ScreenId.Home), Is.Not.Null);

            // ---------- 7. Мои проекты и удаление ----------
            RequireButton(Screen(ScreenId.Home), "Menu_Мои проекты").onClick.Invoke();
            yield return Frames();
            GameObject projects = Screen(ScreenId.Projects);
            Assert.That(projects, Is.Not.Null);
            RequireButton(projects, "Button_Trash").onClick.Invoke();
            yield return Frames();
            GameObject confirm = GameObject.Find("ConfirmDialog");
            Assert.That(confirm, Is.Not.Null, "Диалог подтверждения удаления не открылся.");
            RequireButton(confirm, "Button_Удалить").onClick.Invoke();
            yield return Frames();
            Assert.That(ctx.Repository.ListSummaries().Count, Is.EqualTo(1), "Проект не удалён.");

            projects = Screen(ScreenId.Projects);
            RequireButton(projects, "Button_Back").onClick.Invoke();
            yield return Frames();
            Assert.That(Screen(ScreenId.Home), Is.Not.Null);

            // ---------- 8. Настройки и темы ----------
            RequireButton(Screen(ScreenId.Home), "Menu_Настройки").onClick.Invoke();
            yield return Frames();
            GameObject settings = Screen(ScreenId.Settings);
            Assert.That(settings, Is.Not.Null);
            Assert.That(UiKit.Palette.Theme, Is.EqualTo(AppTheme.Light));
            RequireButton(settings, "Button_Тёмная").onClick.Invoke();
            yield return Frames();
            Assert.That(UiKit.Palette.Theme, Is.EqualTo(AppTheme.Dark), "Тёмная тема не применилась.");
            settings = Screen(ScreenId.Settings);
            Assert.That(settings, Is.Not.Null);
            RequireButton(settings, "Button_Светлая").onClick.Invoke();
            yield return Frames();
            Assert.That(UiKit.Palette.Theme, Is.EqualTo(AppTheme.Light), "Светлая тема не применилась.");
        }

        [UnityTest]
        public IEnumerator NewProject_InvalidInput_ShowsInlineErrorAndStays()
        {
            RequireButton(Screen(ScreenId.Home), "Menu_Новый проект").onClick.Invoke();
            yield return Frames();
            GameObject newProject = Screen(ScreenId.NewProject);

            // Пустое название — проект не создаётся, экран остаётся открытым.
            RequireButton(newProject, "Button_Создать и сканировать").onClick.Invoke();
            yield return null;
            Assert.That(ctx.Projects.HasOpenProject, Is.False);
            Assert.That(Screen(ScreenId.NewProject), Is.Not.Null);

            // Некорректная высота.
            RequireInputByName(newProject, "Input_Название проекта *").text = "Проверка ввода";
            RequireInputByName(newProject, "Input_Высота помещения, мм (если известна)").text = "100";
            RequireButton(newProject, "Button_Создать и сканировать").onClick.Invoke();
            yield return null;
            Assert.That(ctx.Projects.HasOpenProject, Is.False);
            Assert.That(Screen(ScreenId.NewProject), Is.Not.Null);

            // Кнопка «Назад» возвращает на главную.
            RequireButton(newProject, "Button_Back").onClick.Invoke();
            yield return Frames();
            Assert.That(Screen(ScreenId.Home), Is.Not.Null);
        }
    }
}
