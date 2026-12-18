using System.Globalization;
using System.Text;

namespace FurnitureOS.Core
{
    /// <summary>Разбор чисел из полей ввода: поддержка запятой и точки, пробелов-разделителей.</summary>
    public static class ParseUtil
    {
        /// <summary>Разбирает миллиметры. Допускает "1 250,5", "1250.5", "-200", "+300".</summary>
        public static bool TryParseMm(string text, out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(text)) return false;
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || c == '\u00A0' || c == '\u202F') continue;
                if (c == ',') sb.Append('.');
                else if (c == '−' || c == '–') sb.Append('-'); // типографский минус
                else sb.Append(c);
            }
            string cleaned = sb.ToString();
            if (cleaned.Length == 0) return false;
            float parsed;
            if (!float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return false;
            if (float.IsNaN(parsed) || float.IsInfinity(parsed)) return false;
            value = parsed;
            return true;
        }

        /// <summary>Строка для предзаполнения поля ввода (без разделителей групп, точка как разделитель).</summary>
        public static string FormatForInput(float mm)
        {
            if (float.IsNaN(mm) || float.IsInfinity(mm)) return "";
            return mm.ToString("0.###", CultureInfo.InvariantCulture);
        }

        public static string FormatForInput(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
