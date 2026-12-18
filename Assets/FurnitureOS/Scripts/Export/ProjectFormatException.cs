using System;

namespace FurnitureOS.Export
{
    /// <summary>Ошибка формата файла проекта FurnitureOS (понятное пользователю сообщение).</summary>
    public class ProjectFormatException : Exception
    {
        public ProjectFormatException(string message) : base(message)
        {
        }

        public ProjectFormatException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}
