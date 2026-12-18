using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using FurnitureOS.Export;
using FurnitureOS.Projects;

namespace FurnitureOS.Storage
{
    /// <summary>
    /// Локальное хранилище проектов: папка на устройстве, атомарная запись JSON,
    /// резервная копия предыдущей версии, фотографии в подпапке photos.
    /// Структура: &lt;root&gt;/Projects/&lt;projectId&gt;/project.json (+ project.json.bak, photos/*)
    ///            &lt;root&gt;/Exports/*.furnitureos.json
    /// </summary>
    public class ProjectRepository
    {
        public const string FolderName = "FurnitureOS";
        public const string ProjectFileName = "project.json";
        public const string BackupFileName = "project.json.bak";
        public const string PhotosFolderName = "photos";
        private const string TempSuffix = ".tmp";

        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        public string RootDir { get; private set; }
        public string ProjectsDir { get { return Path.Combine(RootDir, "Projects"); } }
        public string ExportsDir { get { return Path.Combine(RootDir, "Exports"); } }

        public ProjectRepository(string rootDir = null)
        {
            if (string.IsNullOrEmpty(rootDir))
            {
                rootDir = Path.Combine(Application.persistentDataPath, FolderName);
            }
            RootDir = Path.GetFullPath(rootDir);
            EnsureDirectories();
        }

        public void EnsureDirectories()
        {
            Directory.CreateDirectory(ProjectsDir);
            Directory.CreateDirectory(ExportsDir);
        }

        /// <summary>Допустимый Id проекта: буквы, цифры, дефис, подчёркивание; без путей и точек.</summary>
        public static bool IsValidProjectId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            for (int i = 0; i < id.Length; i++)
            {
                char c = id[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                if (!ok) return false;
            }
            return true;
        }

        public string GetProjectDir(string projectId)
        {
            if (!IsValidProjectId(projectId)) throw new ArgumentException("Недопустимый идентификатор проекта.");
            return Path.Combine(ProjectsDir, projectId);
        }

        public string GetProjectFilePath(string projectId)
        {
            return Path.Combine(GetProjectDir(projectId), ProjectFileName);
        }

        public string GetBackupFilePath(string projectId)
        {
            return Path.Combine(GetProjectDir(projectId), BackupFileName);
        }

        public string GetPhotoDir(string projectId)
        {
            return Path.Combine(GetProjectDir(projectId), PhotosFolderName);
        }

        public string GetExportsDir()
        {
            Directory.CreateDirectory(ExportsDir);
            return ExportsDir;
        }

        public bool Exists(string projectId)
        {
            if (!IsValidProjectId(projectId)) return false;
            return File.Exists(GetProjectFilePath(projectId)) || File.Exists(GetBackupFilePath(projectId));
        }

        /// <summary>Сохраняет проект (JSON без встроенных фотографий; фото лежат в папке проекта).</summary>
        public void Save(ProjectData project)
        {
            if (project == null) throw new ArgumentNullException("project");
            if (!IsValidProjectId(project.Id)) throw new ArgumentException("Недопустимый идентификатор проекта.");

            string projectDir = GetProjectDir(project.Id);
            Directory.CreateDirectory(projectDir);
            Directory.CreateDirectory(GetPhotoDir(project.Id));

            string json = ProjectSerializer.Serialize(project, null);
            string path = GetProjectFilePath(project.Id);
            WriteAllTextAtomic(path, json, GetBackupFilePath(project.Id));
        }

        /// <summary>Загружает проект. При повреждении основного файла пробует резервную копию.</summary>
        public ProjectData Load(string projectId)
        {
            string path = GetProjectFilePath(projectId);
            string backup = GetBackupFilePath(projectId);
            Exception firstError = null;

            if (File.Exists(path))
            {
                try
                {
                    return ProjectSerializer.Deserialize(File.ReadAllText(path, Encoding.UTF8)).Project;
                }
                catch (Exception e)
                {
                    firstError = e;
                }
            }
            else
            {
                firstError = new FileNotFoundException("Файл проекта не найден.", path);
            }

            if (File.Exists(backup))
            {
                try
                {
                    ProjectData restored = ProjectSerializer.Deserialize(File.ReadAllText(backup, Encoding.UTF8)).Project;
                    Debug.LogWarning("FurnitureOS: основной файл проекта повреждён, загружена резервная копия (" + projectId + ").");
                    return restored;
                }
                catch (Exception backupError)
                {
                    throw new ProjectFormatException("Не удалось загрузить проект: повреждены основной файл и резервная копия.", backupError);
                }
            }

            if (firstError is ProjectFormatException) throw firstError;
            throw new ProjectFormatException("Не удалось загрузить проект: " + firstError.Message, firstError);
        }

        /// <summary>Список всех корректно читаемых проектов, сначала недавно изменённые.</summary>
        public List<ProjectSummary> ListSummaries()
        {
            var result = new List<ProjectSummary>();
            if (!Directory.Exists(ProjectsDir)) return result;

            string[] dirs;
            try
            {
                dirs = Directory.GetDirectories(ProjectsDir);
            }
            catch (Exception e)
            {
                Debug.LogWarning("FurnitureOS: не удалось прочитать список проектов: " + e.Message);
                return result;
            }

            for (int i = 0; i < dirs.Length; i++)
            {
                string id = Path.GetFileName(dirs[i]);
                if (!IsValidProjectId(id)) continue;
                try
                {
                    ProjectData project = Load(id);
                    result.Add(CreateSummary(project));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("FurnitureOS: проект '" + id + "' пропущен: " + e.Message);
                }
            }

            result.Sort((a, b) =>
            {
                int cmp = b.UpdatedAtUtc.CompareTo(a.UpdatedAtUtc);
                return cmp != 0 ? cmp : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static ProjectSummary CreateSummary(ProjectData project)
        {
            var photos = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < project.Objects.Count; i++)
            {
                string photo = project.Objects[i].PhotoFile;
                if (!string.IsNullOrEmpty(photo)) photos.Add(photo);
            }
            return new ProjectSummary
            {
                Id = project.Id,
                Name = project.Name,
                Status = project.Status,
                CreatedAtUtc = project.CreatedAtUtc,
                UpdatedAtUtc = project.UpdatedAtUtc,
                PointCount = project.Room.Points.Count,
                ObjectCount = project.Objects.Count,
                PhotoCount = photos.Count
            };
        }

        public void Delete(string projectId)
        {
            string dir = GetProjectDir(projectId);
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }

        /// <summary>
        /// Сохраняет фотографию в папку проекта. relativeFile должен иметь вид "photos/имя.jpg".
        /// Возвращает нормализованный относительный путь.
        /// </summary>
        public string SavePhoto(string projectId, string relativeFile, byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            string normalized = NormalizePhotoRelativePath(relativeFile);
            string fullPath;
            if (!TryResolveInsideProject(projectId, normalized, out fullPath))
            {
                throw new ArgumentException("Недопустимый путь фотографии.");
            }

            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = fullPath + TempSuffix;
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(fullPath)) File.Delete(fullPath);
            File.Move(tmp, fullPath);
            return normalized;
        }

        /// <summary>Читает фотографию проекта. Возвращает null, если файла нет или путь недопустим.</summary>
        public byte[] LoadPhoto(string projectId, string relativeFile)
        {
            string fullPath;
            if (string.IsNullOrEmpty(relativeFile) || !TryResolveInsideProject(projectId, relativeFile, out fullPath))
            {
                return null;
            }
            if (!File.Exists(fullPath)) return null;
            try
            {
                return File.ReadAllBytes(fullPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("FurnitureOS: не удалось прочитать фото " + relativeFile + ": " + e.Message);
                return null;
            }
        }

        public bool PhotoExists(string projectId, string relativeFile)
        {
            string fullPath;
            if (string.IsNullOrEmpty(relativeFile) || !TryResolveInsideProject(projectId, relativeFile, out fullPath)) return false;
            return File.Exists(fullPath);
        }

        public void DeletePhoto(string projectId, string relativeFile)
        {
            string fullPath;
            if (string.IsNullOrEmpty(relativeFile) || !IsValidProjectId(projectId)) return;
            if (!TryResolveInsideProject(projectId, relativeFile, out fullPath)) return;
            try
            {
                if (File.Exists(fullPath)) File.Delete(fullPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("FurnitureOS: не удалось удалить фото " + relativeFile + ": " + e.Message);
            }
        }

        /// <summary>Нормализует относительный путь фотографии: прямые слэши, обязательный префикс photos/.</summary>
        public static string NormalizePhotoRelativePath(string relativeFile)
        {
            if (string.IsNullOrEmpty(relativeFile)) throw new ArgumentException("Пустое имя файла фотографии.");
            string normalized = relativeFile.Replace('\\', '/').Trim();
            while (normalized.StartsWith("./", StringComparison.Ordinal)) normalized = normalized.Substring(2);
            if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Contains(":"))
            {
                throw new ArgumentException("Путь фотографии должен быть относительным.");
            }
            string[] parts = normalized.Split('/');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..")
                {
                    throw new ArgumentException("Недопустимый путь фотографии.");
                }
            }
            if (parts.Length != 2 || parts[0] != PhotosFolderName)
            {
                throw new ArgumentException("Фотография должна находиться в папке photos/ проекта.");
            }
            return normalized;
        }

        /// <summary>Преобразует относительный путь в абсолютный и проверяет, что он внутри папки проекта.</summary>
        public bool TryResolveInsideProject(string projectId, string relativeFile, out string fullPath)
        {
            fullPath = null;
            if (!IsValidProjectId(projectId) || string.IsNullOrEmpty(relativeFile)) return false;
            string projectDir = Path.GetFullPath(GetProjectDir(projectId));
            string candidate;
            try
            {
                candidate = Path.GetFullPath(Path.Combine(projectDir, relativeFile.Replace('/', Path.DirectorySeparatorChar)));
            }
            catch
            {
                return false;
            }
            string prefix = projectDir.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? projectDir
                : projectDir + Path.DirectorySeparatorChar;
            if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            fullPath = candidate;
            return true;
        }

        /// <summary>Атомарная запись текста: временный файл, затем замена с резервной копией.</summary>
        public static void WriteAllTextAtomic(string path, string content, string backupPath = null)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string tmp = path + TempSuffix;
            File.WriteAllText(tmp, content, Utf8NoBom);

            if (!File.Exists(path))
            {
                File.Move(tmp, path);
                return;
            }

            try
            {
                if (!string.IsNullOrEmpty(backupPath))
                {
                    File.Replace(tmp, path, backupPath, true);
                }
                else
                {
                    File.Replace(tmp, path, null, true);
                }
            }
            catch (Exception)
            {
                // На некоторых файловых системах File.Replace недоступен — используем безопасный откат.
                try
                {
                    if (!string.IsNullOrEmpty(backupPath)) File.Copy(path, backupPath, true);
                }
                catch (Exception)
                {
                    // Резервная копия не критична для завершения операции.
                }
                File.Delete(path);
                File.Move(tmp, path);
            }
        }
    }
}
