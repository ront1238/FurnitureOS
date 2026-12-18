using UnityEngine;
using UnityEngine.UI;
using FurnitureOS.Core;

namespace FurnitureOS.UI
{
    /// <summary>Экран 2. Создание проекта: название, высота (если известна), комментарий.</summary>
    public class NewProjectScreen : ScreenBase
    {
        private UiInput nameInput;
        private UiInput heightInput;
        private UiInput commentInput;

        public override void Build()
        {
            BuildTopBar("Новый проект", null, () => Ui.ShowScreen(ScreenId.Home));

            RectTransform bottom = BuildBottomBar(148);
            RectTransform bottomRow = StretchRow(bottom, 24f, 18f, 24f, 18f);
            UiKit.Btn(bottomRow, "Создать и сканировать", IconType.Scan, ButtonStyle.Primary, OnCreate, 104, 32, 24, true);

            RectTransform content = UiKit.Scroll(Root, "Scroll", 18f, new RectOffset(28, 28, 24, 32), out ScrollRect scroll);
            UiKit.Stretch(scroll.GetComponent<RectTransform>(), 0f, 128f, 0f, 148f);

            // Форма
            Image form = UiKit.Card(content, "FormCard", 28);
            var formLayout = form.gameObject.AddComponent<VerticalLayoutGroup>();
            formLayout.padding = new RectOffset(26, 26, 26, 26);
            formLayout.spacing = 18f;
            formLayout.childControlWidth = true;
            formLayout.childControlHeight = true;
            formLayout.childForceExpandWidth = true;
            formLayout.childForceExpandHeight = false;

            nameInput = UiKit.Input(form.transform, "Название проекта *", "", "Например: Кухня, ул. Ленина 15",
                InputField.ContentType.Standard, 96);
            nameInput.Field.onValueChanged.AddListener(_ => ClearError(nameInput));

            heightInput = UiKit.Input(form.transform, "Высота помещения, мм (если известна)", "", "Неизвестна — можно указать позже",
                InputField.ContentType.IntegerNumber, 96, false, "От 500 до 10 000 мм. Можно оставить пустым и задать при сканировании.");
            heightInput.Field.onValueChanged.AddListener(_ => ClearError(heightInput));

            commentInput = UiKit.Input(form.transform, "Комментарий", "", "Этаж, особенности помещения, пожелания клиента",
                InputField.ContentType.Standard, 150, true);

            // Пояснение
            Image info = UiKit.Panel(content, "InfoCard", P.PrimarySoft, 24);
            var infoLayout = info.gameObject.AddComponent<VerticalLayoutGroup>();
            infoLayout.padding = new RectOffset(24, 24, 22, 22);
            infoLayout.spacing = 8f;
            infoLayout.childControlWidth = true;
            infoLayout.childControlHeight = true;
            infoLayout.childForceExpandWidth = true;
            infoLayout.childForceExpandHeight = false;
            UiKit.Label(info.transform, "Как это работает", 29, P.Text, TextAnchor.UpperLeft, true, true);
            UiKit.Label(info.transform,
                "После создания откроется экран сканирования. Контур пола можно снять через AR (если устройство поддерживает) или построить вручную. " +
                "Все размеры хранятся в миллиметрах. AR-замеры считаются предварительными, пока вы их не подтвердите.",
                26, P.TextSecondary, TextAnchor.UpperLeft, false, true);
        }

        private void ClearError(UiInput input)
        {
            if (input != null) input.SetHelper("", P.Danger);
        }

        private void OnCreate()
        {
            ClearError(nameInput);
            ClearError(heightInput);

            string name = nameInput.Value.Trim();
            if (name.Length == 0)
            {
                nameInput.SetHelper("Введите название проекта.", P.Danger);
                Toast("Введите название проекта.", ToastKind.Warning);
                return;
            }

            float heightMm = 0f;
            string heightText = heightInput.Value.Trim();
            if (heightText.Length > 0)
            {
                if (!ParseUtil.TryParseMm(heightText, out heightMm) || heightMm <= 0f)
                {
                    heightInput.SetHelper("Введите высоту целым числом от 500 до 10 000 мм или оставьте поле пустым.", P.Danger);
                    return;
                }
            }

            string error;
            if (!Ctx.Projects.CreateProject(name, heightMm, commentInput.Value, out error))
            {
                if (error != null && error.Contains("Высота")) heightInput.SetHelper(error, P.Danger);
                else if (error != null && error.Contains("Название")) nameInput.SetHelper(error, P.Danger);
                Toast(error ?? "Не удалось создать проект.", ToastKind.Error);
                return;
            }

            Ui.ShowScreen(ScreenId.Scan, ScreenId.Home);
        }
    }
}
