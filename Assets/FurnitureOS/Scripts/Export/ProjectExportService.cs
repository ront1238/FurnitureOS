using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using FurnitureOS.Projects;
using FurnitureOS.Storage;

namespace FurnitureOS.Export
{
    public class ExportResult
    {
        public bool Success;
        public string Error;
        public string FilePath;
        public string FileName;
        public long SizeBytes;
        public int EmbeddedPhotoCount;
    }

    public class ImportResult
    {
        public bool Success;
        public string Error;
        public string ProjectId;
        public string ProjectName;
        public readonly List<string> Warnings = new List<string>();
    }

    public class ExportFileInfo
    {
        public string FilePath;
        public string FileName;
        public long SizeBytes;
        public DateTime ModifiedUtc;
    }

    /// <summary>
    /// Экспорт проекта в один самодостаточный файл .furnitureos.json (со встроенными
    /// фотографиями) и импорт таких файлов как новых проектов.
    /// </summary>
    public class ProjectExportService
    {
        public const string ExportExtension = ".furnitureos.json";

        private readonly ProjectRepository repository;

        public ProjectExportService(ProjectRepository repository)
        {
            this.repository = repository ?? throw new ArgumentNullException("repository");
        }

        public ExportResult ExportProject(ProjectData project)
        {
            var result = new ExportResult();
            if (project == null)
            {
                result.Error = "Проект не открыт.";
                return result;
            }
            if (!ProjectRepository.IsValidProjectId(project.Id))
            {
                result.Error = "Проект ещё не сохранён локально.";
                return result;
            }

            try
            {
                // Собираем фотографии, на которые ссылаются объекты.
                var photos = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                for (int i = 0; i < project.Objects.Count; i++)
                {
                    string file = ProjectSerializer.NormalizePhotoReference(project.Objects[i].PhotoFile);
                    if (string.IsNullOrEmpty(file) || photos.ContainsKey(file)) continue;
                    byte[] bytes = repository.LoadPhoto(project.Id, file);
                    if (bytes != null) photos[file] = bytes;
                }

                string json = ProjectSerializer.Serialize(project, photos);
                string exportsDir = repository.GetExportsDir();
                string baseName = SanitizeFileName(project.Name) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string fileName = baseName + ExportExtension;
                int counter = 2;
                while (File.Exists(Path.Combine(exportsDir, fileName)))
                {
                    fileName = baseName + "_" + counter + ExportExtension;
                    counter++;
                }

                string path = Path.Combine(exportsDir, fileName);
                ProjectRepository.WriteAllTextAtomic(path, json);

                result.Success = true;
                result.FilePath = path;
                result.FileName = fileName;
                result.SizeBytes = new UTF8Encoding(false).GetByteCount(json);
                result.EmbeddedPhotoCount = photos.Count;
                return result;
            }
            catch (Exception e)
            {
                Debug.LogError("FurnitureOS: ошибка экспорта: " + e);
                result.Error = "Не удалось экспортировать проект: " + e.Message;
                return result;
            }
        }

        public List<ExportFileInfo> ListExports()
        {
            var list = new List<ExportFileInfo>();
            try
            {
                string dir = repository.GetExportsDir();
                string[] files = Directory.GetFiles(dir, "*" + ExportExtension);
                for (int i = 0; i < files.Length; i++)
                {
                    var info = new FileInfo(files[i]);
                    list.Add(new ExportFileInfo
                    {
                        FilePath = info.FullName,
                        FileName = info.Name,
                        SizeBytes = info.Length,
                        ModifiedUtc = info.LastWriteTimeUtc
                    });
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("FurnitureOS: не удалось получить список экспортов: " + e.Message);
            }

            list.Sort((a, b) =>
            {
                int cmp = b.ModifiedUtc.CompareTo(a.ModifiedUtc);
                return cmp != 0 ? cmp : string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        /// <summary>Импортирует файл экспорта как новый проект (новый Id, фото извлекаются в папку проекта).</summary>
        public ImportResult ImportFile(string filePath)
        {
            var result = new ImportResult();
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                result.Error = "Файл экспорта не найден.";
                return result;
            }

            string text;
            try
            {
                text = File.ReadAllText(filePath, Encoding.UTF8);
            }
            catch (Exception e)
            {
                result.Error = "Не удалось прочитать файл: " + e.Message;
                return result;
            }

            ProjectImportResult parsed;
            try
            {
                parsed = ProjectSerializer.Deserialize(text);
            }
            catch (ProjectFormatException e)
            {
                result.Error = e.Message;
                return result;
            }
            catch (Exception e)
            {
                result.Error = "Не удалось разобрать файл проекта: " + e.Message;
                return result;
            }

            result.Warnings.AddRange(parsed.Warnings);

            string newId = Guid.NewGuid().ToString("N");
            ProjectData project = parsed.Project;
            project.Id = newId;
            project.Name = MakeUniqueName(project.Name);
            DateTime now = DateTime.UtcNow;
            project.UpdatedAtUtc = now;
            if (project.CreatedAtUtc == default(DateTime)) project.CreatedAtUtc = now;

            try
            {
                // Фотографии: сохраняем под новыми именами и перепривязываем ссылки объектов.
                var photoMap = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, byte[]> pair in parsed.EmbeddedPhotos)
                {
                    string extension = Path.GetExtension(pair.Key);
                    if (string.IsNullOrEmpty(extension)) extension = ".jpg";
                    string newRelative = ProjectRepository.PhotosFolderName + "/" + Guid.NewGuid().ToString("N") + extension;
                    repository.SavePhoto(newId, newRelative, pair.Value);
                    photoMap[pair.Key] = newRelative;
                }

                int missingPhotos = 0;
                for (int i = 0; i < project.Objects.Count; i++)
                {
                    RoomObjectData obj = project.Objects[i];
                    string oldRef = ProjectSerializer.NormalizePhotoReference(obj.PhotoFile);
                    if (string.IsNullOrEmpty(oldRef))
                    {
                        obj.PhotoFile = null;
                        continue;
                    }
                    string mapped;
                    if (photoMap.TryGetValue(oldRef, out mapped))
                    {
                        obj.PhotoFile = mapped;
                    }
                    else
                    {
                        obj.PhotoFile = null;
                        missingPhotos++;
                    }
                }
                if (missingPhotos > 0)
                {
                    result.Warnings.Add("Фотографии отсутствуют в файле для объектов: " + missingPhotos +
                                        ". Ссылки на них очищены.");
                }

                repository.Save(project);
            }
            catch (Exception e)
            {
                Debug.LogError("FurnitureOS: ошибка импорта: " + e);
                try
                {
                    repository.Delete(newId);
                }
                catch (Exception)
                {
                    // Уборка частично созданного проекта не должна скрывать исходную ошибку.
                }
                result.Error = "Не удалось сохранить импортированный проект: " + e.Message;
                return result;
            }

            result.Success = true;
            result.ProjectId = newId;
            result.ProjectName = project.Name;
            return result;
        }

        /// <summary>Имя проекта, не совпадающее с уже существующими («Имя (импорт)», «Имя (импорт 2)», ...).</summary>
        private string MakeUniqueName(string name)
        {
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<ProjectSummary> summaries = repository.ListSummaries();
            for (int i = 0; i < summaries.Count; i++) existing.Add(summaries[i].Name);
            if (!existing.Contains(name)) return name;

            string candidate = AppendSuffix(name, " (импорт)");
            int n = 2;
            while (existing.Contains(candidate))
            {
                candidate = AppendSuffix(name, " (импорт " + n + ")");
                n++;
            }
            return candidate;
        }

        private static string AppendSuffix(string name, string suffix)
        {
            int maxBase = 200 - suffix.Length;
            string baseName = name.Length > maxBase ? name.Substring(0, maxBase).TrimEnd() : name;
            return baseName + suffix;
        }

        /// <summary>Безопасное имя файла: убирает запрещённые символы, ограничивает длину.</summary>
        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "project";
            var sb = new StringBuilder();
            char[] invalid = Path.GetInvalidFileNameChars();
            string trimmed = name.Trim();
            for (int i = 0; i < trimmed.Length && sb.Length < 40; i++)
            {
                char c = trimmed[i];
                bool bad = Array.IndexOf(invalid, c) >= 0 || c < ' ';
                if (bad) continue;
                if (char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
                }
                else
                {
                    sb.Append(c);
                }
            }
            string result = sb.ToString().Trim('_', '.');
            return result.Length == 0 ? "project" : result;
        }
    }
}
