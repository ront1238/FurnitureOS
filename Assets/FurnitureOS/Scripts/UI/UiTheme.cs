using UnityEngine;
using FurnitureOS.Core;

namespace FurnitureOS.UI
{
    /// <summary>Цветовая палитра интерфейса для светлой и тёмной темы.</summary>
    public class UiPalette
    {
        public AppTheme Theme;
        public Color Background;
        public Color Surface;
        public Color SurfaceAlt;
        public Color Text;
        public Color TextSecondary;
        public Color TextMuted;
        public Color Primary;
        public Color OnPrimary;
        public Color PrimarySoft;
        public Color Danger;
        public Color DangerSoft;
        public Color Success;
        public Color SuccessSoft;
        public Color Warning;
        public Color WarningSoft;
        public Color Border;
        public Color Overlay;

        // Цвета 3D-сцены
        public Color Floor3D;
        public Color Wall3D;
        public Color Label3D;

        public static UiPalette For(AppTheme theme)
        {
            return theme == AppTheme.Dark ? CreateDark() : CreateLight();
        }

        public static Color Hex(string hex)
        {
            Color color;
            return ColorUtility.TryParseHtmlString(hex, out color) ? color : Color.magenta;
        }

        private static UiPalette CreateLight()
        {
            return new UiPalette
            {
                Theme = AppTheme.Light,
                Background = Hex("#F2F5F8"),
                Surface = Hex("#FFFFFF"),
                SurfaceAlt = Hex("#E7EEF5"),
                Text = Hex("#14202B"),
                TextSecondary = Hex("#54677A"),
                TextMuted = Hex("#7F90A2"),
                Primary = Hex("#1565D8"),
                OnPrimary = Hex("#FFFFFF"),
                PrimarySoft = Hex("#DBE9FB"),
                Danger = Hex("#C63B3B"),
                DangerSoft = Hex("#FAE3E3"),
                Success = Hex("#1B8752"),
                SuccessSoft = Hex("#D9F1E4"),
                Warning = Hex("#A96300"),
                WarningSoft = Hex("#FCEFD5"),
                Border = Hex("#D3DDE7"),
                Overlay = new Color(0.04f, 0.07f, 0.10f, 0.55f),
                Floor3D = Hex("#D8CBB8"),
                Wall3D = Hex("#ECEFF2"),
                Label3D = Hex("#1A2836")
            };
        }

        private static UiPalette CreateDark()
        {
            return new UiPalette
            {
                Theme = AppTheme.Dark,
                Background = Hex("#0E141A"),
                Surface = Hex("#18212A"),
                SurfaceAlt = Hex("#24303C"),
                Text = Hex("#EDF2F7"),
                TextSecondary = Hex("#A5B4C4"),
                TextMuted = Hex("#77899B"),
                Primary = Hex("#4E9BFF"),
                OnPrimary = Hex("#06121F"),
                PrimarySoft = Hex("#17304F"),
                Danger = Hex("#FF6B6B"),
                DangerSoft = Hex("#3E2225"),
                Success = Hex("#48C58B"),
                SuccessSoft = Hex("#17352B"),
                Warning = Hex("#F0B24A"),
                WarningSoft = Hex("#3A2D16"),
                Border = Hex("#2C3A48"),
                Overlay = new Color(0f, 0f, 0f, 0.66f),
                Floor3D = Hex("#4A4239"),
                Wall3D = Hex("#5B6775"),
                Label3D = Hex("#F2F6FA")
            };
        }
    }
}
