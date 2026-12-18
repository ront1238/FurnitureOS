using UnityEngine;

namespace FurnitureOS.Core
{
    public enum AppTheme
    {
        Light = 0,
        Dark = 1
    }

    /// <summary>Пользовательские настройки (PlayerPrefs): тема и параметры AR-сканирования.</summary>
    public class AppSettings
    {
        private const string KeyTheme = "fos.theme";
        private const string KeyDetectHorizontal = "fos.ar.horizontal";
        private const string KeyDetectVertical = "fos.ar.vertical";
        private const string KeyShowPlanes = "fos.ar.showPlanes";

        public AppTheme Theme { get; private set; }
        public bool DetectHorizontalPlanes { get; private set; }
        public bool DetectVerticalPlanes { get; private set; }
        public bool ShowPlanes { get; private set; }

        public AppSettings()
        {
            Theme = AppTheme.Light;
            DetectHorizontalPlanes = true;
            DetectVerticalPlanes = true;
            ShowPlanes = true;
        }

        public void Load()
        {
            Theme = PlayerPrefs.GetInt(KeyTheme, (int)AppTheme.Light) == (int)AppTheme.Dark ? AppTheme.Dark : AppTheme.Light;
            DetectHorizontalPlanes = PlayerPrefs.GetInt(KeyDetectHorizontal, 1) != 0;
            DetectVerticalPlanes = PlayerPrefs.GetInt(KeyDetectVertical, 1) != 0;
            ShowPlanes = PlayerPrefs.GetInt(KeyShowPlanes, 1) != 0;
        }

        public void Save()
        {
            PlayerPrefs.SetInt(KeyTheme, (int)Theme);
            PlayerPrefs.SetInt(KeyDetectHorizontal, DetectHorizontalPlanes ? 1 : 0);
            PlayerPrefs.SetInt(KeyDetectVertical, DetectVerticalPlanes ? 1 : 0);
            PlayerPrefs.SetInt(KeyShowPlanes, ShowPlanes ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void SetTheme(AppTheme theme)
        {
            Theme = theme;
            Save();
        }

        public void SetPlanes(bool detectHorizontal, bool detectVertical, bool showPlanes)
        {
            DetectHorizontalPlanes = detectHorizontal;
            DetectVerticalPlanes = detectVertical;
            ShowPlanes = showPlanes;
            Save();
        }
    }
}
