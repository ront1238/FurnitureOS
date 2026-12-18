using System;
using System.IO;
using UnityEngine;
using FurnitureOS.Objects;
using FurnitureOS.Projects;
using FurnitureOS.Storage;

namespace FurnitureOS.Tests
{
    /// <summary>Вспомогательные фабрики для тестов: временное хранилище и типовые проекты.</summary>
    internal static class TestFixtures
    {
        public static string NewTempDir()
        {
            string path = Path.Combine(Path.GetTempPath(), "FurnitureOS_Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        public static void SafeDelete(string directory)
        {
            if (string.IsNullOrEmpty(directory)) return;
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            catch (Exception)
            {
                // Временная папка тестов: ошибка очистки не должна валить тест.
            }
        }

        /// <summary>Проект с прямоугольной комнатой 3000×4000 мм и высотой 2700 мм (без сохранения).</summary>
        public static ProjectData ProjectWithRoom(float width = 3000f, float depth = 4000f, float height = 2700f)
        {
            var project = new ProjectData
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "Тестовый проект",
                Comment = "Комментарий",
                Status = ProjectStatus.Draft,
                CreatedAtUtc = new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc),
                UpdatedAtUtc = new DateTime(2026, 12, 18, 9, 30, 0, DateTimeKind.Utc),
                Room = new RoomGeometryData
                {
                    HeightMm = height,
                    HeightSource = MeasurementSource.ManualMeasurement,
                    HeightConfidence = 1f,
                    HeightConfirmed = true,
                    NextPointId = 1
                }
            };
            var builder = new Geometry.RoomBuilder();
            string error;
            if (!builder.CreateRectangle(project, width, depth, out error)) throw new InvalidOperationException(error);
            return project;
        }
    }
}
