using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using FurnitureOS.Export;
using FurnitureOS.Objects;
using FurnitureOS.Projects;
using FurnitureOS.Storage;

namespace FurnitureOS.Tests
{
    public class SerializationAndStorageTests
    {
        private string tempDir;
        private ProjectRepository repository;
        private ProjectExportService exportService;
        private ObjectManager objectManager;

        [SetUp]
        public void SetUp()
        {
            tempDir = TestFixtures.NewTempDir();
            repository = new ProjectRepository(tempDir);
            exportService = new ProjectExportService(repository);
            objectManager = new ObjectManager(ObjectCatalog.CreateDefault());
        }

        [TearDown]
        public void TearDown()
        {
            TestFixtures.SafeDelete(tempDir);
        }

        private ProjectData BuildSampleProject()
        {
            ProjectData project = TestFixtures.ProjectWithRoom(3000f, 4000f, 2700f);
            // Вторая точка — неподтверждённый AR-замер.
            project.Room.Points[1].Source = MeasurementSource.ARMeasurement;
            project.Room.Points[1].Confidence = 0.75f;
            project.Room.Points[1].Confirmed = false;

            string error;
            RoomObjectData socket;
            objectManager.AddDefaultObject(project, ObjectType.Socket, out socket, out error);
            socket.PhotoFile = "photos/socket.jpg";
            socket.Comment = "Слева от мойки";
            socket.DimensionsConfirmed = true;
            Assert.That(objectManager.UpdateObject(project, socket, out error), Is.True, error);

            RoomObjectData pipe;
            objectManager.AddDefaultObject(project, ObjectType.WaterPipe, out pipe, out error);
            pipe.WidthMm = 1200f;
            pipe.HeightMm = 20f;
            pipe.DiameterMm = 25f;
            Assert.That(objectManager.UpdateObject(project, pipe, out error), Is.True, error);

            RoomObjectData column;
            objectManager.AddDefaultObject(project, ObjectType.Column, out column, out error);
            column.HeightMm = 300f;
            column.PositionMm = new Vector3(600f, 150f, 800f);
            Assert.That(objectManager.UpdateObject(project, column, out error), Is.True, error);

            RoomObjectData sill;
            objectManager.AddDefaultObject(project, ObjectType.WindowSill, out sill, out error);
            Assert.That(objectManager.UpdateObject(project, sill, out error), Is.True, error);

            project.Status = ProjectStatus.Measured;
            return project;
        }

        [Test]
        public void Serializer_RoundTrip_PreservesAllFieldsAndEmbedsPhotos()
        {
            ProjectData project = BuildSampleProject();
            byte[] photo = { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 0xFF, 0xD9 };
            var photos = new Dictionary<string, byte[]> { { "photos/socket.jpg", photo } };

            string json = ProjectSerializer.Serialize(project, photos);

            // Формат читаемый: camelCase, перечисления строками, единицы мм.
            Assert.That(json, Does.Contain("\"format\": \"furnitureos-project\""));
            Assert.That(json, Does.Contain("\"schemaVersion\": 1"));
            Assert.That(json, Does.Contain("\"units\": \"mm\""));
            Assert.That(json, Does.Contain("\"source\": \"arMeasurement\""));
            Assert.That(json, Does.Contain("\"type\": \"windowSill\""));
            Assert.That(json, Does.Contain("\"attached\": true"));
            Assert.That(json, Does.Contain("\"dataBase64\":"));
            Assert.That(json, Does.Contain("\"lengthMm\":"));

            ProjectImportResult result = ProjectSerializer.Deserialize(json);
            ProjectData p = result.Project;

            Assert.That(p.Id, Is.EqualTo(project.Id));
            Assert.That(p.Name, Is.EqualTo("Тестовый проект"));
            Assert.That(p.Comment, Is.EqualTo("Комментарий"));
            Assert.That(p.Status, Is.EqualTo(ProjectStatus.Measured));
            Assert.That(p.CreatedAtUtc, Is.EqualTo(project.CreatedAtUtc).Within(TimeSpan.FromMilliseconds(1)));
            Assert.That(p.Units, Is.EqualTo("mm"));
            Assert.That(result.EmbeddedPhotos.ContainsKey("photos/socket.jpg"), Is.True);
            Assert.That(result.EmbeddedPhotos["photos/socket.jpg"], Is.EqualTo(photo));

            // Помещение
            Assert.That(p.Room.HeightMm, Is.EqualTo(2700f));
            Assert.That(p.Room.HeightSource, Is.EqualTo(MeasurementSource.ManualMeasurement));
            Assert.That(p.Room.HeightConfirmed, Is.True);
            Assert.That(p.Room.Points.Count, Is.EqualTo(4));
            Assert.That(p.Room.NextPointId, Is.EqualTo(5));
            Assert.That(p.Room.Points[1].X, Is.EqualTo(3000f));
            Assert.That(p.Room.Points[1].Z, Is.EqualTo(0f));
            Assert.That(p.Room.Points[1].Source, Is.EqualTo(MeasurementSource.ARMeasurement));
            Assert.That(p.Room.Points[1].Confidence, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(p.Room.Points[1].Confirmed, Is.False);
            Assert.That(p.Room.Points[0].Confirmed, Is.True);

            // Объекты
            Assert.That(p.Objects.Count, Is.EqualTo(4));

            RoomObjectData socket = null, pipe = null, column = null, sill = null;
            foreach (RoomObjectData obj in p.Objects)
            {
                if (obj.Type == ObjectType.Socket) socket = obj;
                else if (obj.Type == ObjectType.WaterPipe) pipe = obj;
                else if (obj.Type == ObjectType.Column) column = obj;
                else if (obj.Type == ObjectType.WindowSill) sill = obj;
            }
            Assert.That(socket, Is.Not.Null);
            Assert.That(pipe, Is.Not.Null);
            Assert.That(column, Is.Not.Null);
            Assert.That(sill, Is.Not.Null);

            Assert.That(socket.Name, Is.EqualTo("Розетка"));
            Assert.That(socket.PositionMm.x, Is.EqualTo(1500f).Within(0.01f));
            Assert.That(socket.PositionMm.y, Is.EqualTo(300f).Within(0.01f));
            Assert.That(socket.PositionMm.z, Is.EqualTo(6f).Within(0.01f));
            Assert.That(socket.Attachment.Attached, Is.True);
            Assert.That(socket.Attachment.WallId, Is.EqualTo(1));
            Assert.That(socket.PhotoFile, Is.EqualTo("photos/socket.jpg"));
            Assert.That(socket.Comment, Is.EqualTo("Слева от мойки"));
            Assert.That(socket.DimensionsConfirmed, Is.True);
            Assert.That(socket.DistanceToNearestWallMm, Is.EqualTo(0f).Within(0.01f));
            Assert.That(socket.NearestWallId, Is.EqualTo(1));

            Assert.That(pipe.DiameterMm, Is.EqualTo(25f));
            Assert.That(pipe.WidthMm, Is.EqualTo(1200f));
            Assert.That(pipe.HeightMm, Is.EqualTo(25f));
            Assert.That(pipe.DepthMm, Is.EqualTo(25f));
            Assert.That(pipe.DimensionsConfirmed, Is.False);

            Assert.That(column.Attachment.Attached, Is.False);
            Assert.That(column.Attachment.WallId, Is.EqualTo(-1));
            Assert.That(column.PositionMm.x, Is.EqualTo(600f).Within(0.01f));
            Assert.That(column.PositionMm.y, Is.EqualTo(150f).Within(0.01f));
            Assert.That(column.PositionMm.z, Is.EqualTo(800f).Within(0.01f));
            Assert.That(column.DistanceToNearestWallMm, Is.EqualTo(450f).Within(0.01f));

            // Повторная сериализация разобранного проекта не теряет данные.
            string json2 = ProjectSerializer.Serialize(p, null);
            ProjectData p2 = ProjectSerializer.Deserialize(json2).Project;
            Assert.That(p2.Objects.Count, Is.EqualTo(4));
            Assert.That(p2.Status, Is.EqualTo(ProjectStatus.Measured));
            Assert.That(p2.Room.Points[1].Confirmed, Is.False);
        }

        [Test]
        public void Serializer_WithoutPhotos_HasNoEmbeddedData()
        {
            ProjectData project = BuildSampleProject();
            string json = ProjectSerializer.Serialize(project);
            Assert.That(json, Does.Not.Contain("dataBase64"));
            ProjectImportResult result = ProjectSerializer.Deserialize(json);
            Assert.That(result.EmbeddedPhotos.Count, Is.EqualTo(0));
            Assert.That(result.Project.Objects.Find(o => o.Type == ObjectType.Socket).PhotoFile, Is.EqualTo("photos/socket.jpg"));
        }

        [Test]
        public void Serializer_RejectsInvalidFiles_WithClearMessages()
        {
            ProjectData project = BuildSampleProject();
            string valid = ProjectSerializer.Serialize(project);

            AssertFormatError("", "пуст");
            AssertFormatError("   ", "пуст");
            AssertFormatError("{ not json", "JSON");
            AssertFormatError(valid.Replace("furnitureos-project", "other-app"), "не является проектом");
            AssertFormatError(valid.Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2"), "не поддерживается");
            AssertFormatError(valid.Replace("\"units\": \"mm\"", "\"units\": \"cm\""), "миллиметрах");
            AssertFormatError(valid.Replace("\"source\": \"arMeasurement\"", "\"source\": \"laser\""), "Недопустимое значение поля");
            AssertFormatError(valid.Replace("\"type\": \"windowSill\"", "\"type\": \"teleporter\""), "Недопустимое значение поля");

            ProjectData lowRoom = BuildSampleProject();
            lowRoom.Room.HeightMm = 200f;
            AssertFormatError(ProjectSerializer.Serialize(lowRoom), "вне допустимого диапазона");
        }

        private static void AssertFormatError(string json, string expectedMessagePart)
        {
            try
            {
                ProjectSerializer.Deserialize(json);
                Assert.Fail("Ожидалась ошибка формата для фрагмента: " + expectedMessagePart);
            }
            catch (ProjectFormatException e)
            {
                Assert.That(e.Message, Does.Contain(expectedMessagePart), "Сообщение: " + e.Message);
            }
        }

        [Test]
        public void Serializer_RejectsInvalidGeometryAndObjects()
        {
            ProjectData bowTie = TestFixtures.ProjectWithRoom();
            // Правильная «бабочка»: (0,0) (3000,3000) (3000,0) (0,3000)
            bowTie.Room.Points[0].X = 0f; bowTie.Room.Points[0].Z = 0f;
            bowTie.Room.Points[1].X = 3000f; bowTie.Room.Points[1].Z = 3000f;
            bowTie.Room.Points[2].X = 3000f; bowTie.Room.Points[2].Z = 0f;
            bowTie.Room.Points[3].X = 0f; bowTie.Room.Points[3].Z = 3000f;
            AssertFormatError(ProjectSerializer.Serialize(bowTie), "Геометрия помещения некорректна");

            ProjectData duplicate = TestFixtures.ProjectWithRoom();
            duplicate.Room.Points[1].Id = duplicate.Room.Points[0].Id;
            AssertFormatError(ProjectSerializer.Serialize(duplicate), "повторяющийся идентификатор точки");

            ProjectData badObject = BuildSampleProject();
            badObject.Objects[0].WidthMm = 0f;
            AssertFormatError(ProjectSerializer.Serialize(badObject), "размеры должны быть положительными");
        }

        [Test]
        public void Serializer_RepairsMissingWallAndInvalidPhotoLinks_WithWarnings()
        {
            ProjectData project = BuildSampleProject();
            RoomObjectData socket = project.Objects.Find(o => o.Type == ObjectType.Socket);
            Vector3 storedPosition = socket.PositionMm;
            socket.Attachment.WallId = 99; // стены с таким Id нет
            socket.PhotoFile = "../secret.jpg"; // недопустимый путь

            string json = ProjectSerializer.Serialize(project);
            // Добавим в файл повреждённую фотографию вручную.
            string photosBlock = "\"photos\": []";
            Assert.That(json, Does.Contain(photosBlock));
            json = json.Replace(photosBlock,
                "\"photos\": [ { \"file\": \"photos/broken.jpg\", \"mimeType\": \"image/jpeg\", \"dataBase64\": \"@@@\" }, " +
                "{ \"file\": \"../evil.jpg\", \"mimeType\": \"image/jpeg\", \"dataBase64\": \"AQID\" } ]");

            ProjectImportResult result = ProjectSerializer.Deserialize(json);
            RoomObjectData imported = result.Project.Objects.Find(o => o.Type == ObjectType.Socket);

            Assert.That(imported.Attachment.Attached, Is.False);
            Assert.That(imported.Attachment.WallId, Is.EqualTo(-1));
            Assert.That(Vector3.Distance(imported.PositionMm, storedPosition), Is.LessThan(0.01f));
            Assert.That(imported.PhotoFile, Is.Null);
            Assert.That(result.EmbeddedPhotos.Count, Is.EqualTo(0));
            Assert.That(result.Warnings.Exists(w => w.Contains("стена привязки не найдена")), Is.True);
            Assert.That(result.Warnings.Exists(w => w.Contains("ссылка на фотографию")), Is.True);
            Assert.That(result.Warnings.Exists(w => w.Contains("повреждённые данные")), Is.True);
            Assert.That(result.Warnings.Exists(w => w.Contains("недопустимое имя файла")), Is.True);
        }

        [Test]
        public void Repository_SaveLoadBackupRecoveryAndSecurity()
        {
            ProjectData project = TestFixtures.ProjectWithRoom();
            repository.Save(project);
            project.Name = "Обновлённое имя";
            repository.Save(project);
            Assert.That(repository.Load(project.Id).Name, Is.EqualTo("Обновлённое имя"));

            // Портим основной файл — загружается резервная копия с предыдущей версией.
            File.WriteAllText(repository.GetProjectFilePath(project.Id), "{ broken", Encoding.UTF8);
            ProjectData recovered = repository.Load(project.Id);
            Assert.That(recovered.Name, Is.EqualTo("Тестовый проект"));
            Assert.That(recovered.Room.Points.Count, Is.EqualTo(4));

            // Фотографии: допустимые пути и защита от выхода за папку проекта.
            byte[] photo = { 1, 2, 3, 4 };
            string rel = repository.SavePhoto(project.Id, "photos\\plan.jpg", photo);
            Assert.That(rel, Is.EqualTo("photos/plan.jpg"));
            Assert.That(repository.LoadPhoto(project.Id, rel), Is.EqualTo(photo));
            Assert.That(repository.LoadPhoto(project.Id, "../project.json"), Is.Null);
            Assert.That(repository.LoadPhoto(project.Id, "photos/../../project.json"), Is.Null);
            Assert.That(repository.LoadPhoto(project.Id, "photos/missing.jpg"), Is.Null);
            Assert.Throws<ArgumentException>(() => repository.SavePhoto(project.Id, "../evil.jpg", photo));
            Assert.Throws<ArgumentException>(() => repository.SavePhoto(project.Id, "photos/../evil.jpg", photo));
            Assert.Throws<ArgumentException>(() => repository.SavePhoto(project.Id, "other/x.jpg", photo));

            Assert.That(ProjectRepository.IsValidProjectId("abc123"), Is.True);
            Assert.That(ProjectRepository.IsValidProjectId("a-b_c"), Is.True);
            Assert.That(ProjectRepository.IsValidProjectId("../x"), Is.False);
            Assert.That(ProjectRepository.IsValidProjectId("a/b"), Is.False);
            Assert.That(ProjectRepository.IsValidProjectId(""), Is.False);
            Assert.That(ProjectRepository.IsValidProjectId(null), Is.False);

            // Удаление проекта.
            repository.Delete(project.Id);
            Assert.That(repository.Exists(project.Id), Is.False);
            repository.Delete(project.Id); // повторное удаление не бросает исключение
        }

        [Test]
        public void Repository_ListSummaries_SortsAndSkipsBroken()
        {
            ProjectData older = TestFixtures.ProjectWithRoom();
            older.Name = "Старый";
            older.CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            older.UpdatedAtUtc = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
            repository.Save(older);

            ProjectData newer = TestFixtures.ProjectWithRoom();
            newer.Name = "Новый";
            newer.CreatedAtUtc = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc);
            newer.UpdatedAtUtc = new DateTime(2026, 2, 2, 0, 0, 0, DateTimeKind.Utc);
            repository.Save(newer);
            string error;
            RoomObjectData socket;
            var manager = new ObjectManager(ObjectCatalog.CreateDefault());
            manager.AddDefaultObject(older, ObjectType.Socket, out socket, out error);
            older.Objects[0].PhotoFile = "photos/a.jpg";
            older.Status = ProjectStatus.Measured;
            older.UpdatedAtUtc = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
            repository.Save(older);

            // Повреждённый проект без резервной копии пропускается.
            string brokenId = Guid.NewGuid().ToString("N");
            string brokenDir = repository.GetProjectDir(brokenId);
            Directory.CreateDirectory(brokenDir);
            File.WriteAllText(Path.Combine(brokenDir, ProjectRepository.ProjectFileName), "not a project");

            List<ProjectSummary> list = repository.ListSummaries();
            Assert.That(list.Count, Is.EqualTo(2));
            Assert.That(list[0].Name, Is.EqualTo("Старый")); // обновлён позже всех
            Assert.That(list[0].ObjectCount, Is.EqualTo(1));
            Assert.That(list[0].PointCount, Is.EqualTo(4));
            Assert.That(list[0].PhotoCount, Is.EqualTo(1));
            Assert.That(list[0].Status, Is.EqualTo(ProjectStatus.Measured));
            Assert.That(list[1].Name, Is.EqualTo("Новый"));
        }

        [Test]
        public void ExportImport_RoundTrip_RemapsIdsAndPhotos()
        {
            ProjectData project = BuildSampleProject();
            byte[] photo = { 0xFF, 0xD8, 0x11, 0x22, 0x33, 0xFF, 0xD9 };
            string photoRel = repository.SavePhoto(project.Id, "photos/socket.jpg", photo);
            RoomObjectData socket = project.Objects.Find(o => o.Type == ObjectType.Socket);
            socket.PhotoFile = photoRel;
            string error;
            Assert.That(objectManager.UpdateObject(project, socket, out error), Is.True, error);
            repository.Save(project);

            ExportResult exported = exportService.ExportProject(project);
            Assert.That(exported.Success, Is.True, exported.Error);
            Assert.That(File.Exists(exported.FilePath), Is.True);
            Assert.That(exported.FileName, Does.EndWith(".furnitureos.json"));
            Assert.That(exported.EmbeddedPhotoCount, Is.EqualTo(1));
            Assert.That(exported.SizeBytes, Is.GreaterThan(1000));

            List<ExportFileInfo> exports = exportService.ListExports();
            Assert.That(exports.Count, Is.EqualTo(1));
            Assert.That(exports[0].FilePath, Is.EqualTo(exported.FilePath));

            ImportResult imported = exportService.ImportFile(exported.FilePath);
            Assert.That(imported.Success, Is.True, imported.Error);
            Assert.That(imported.ProjectId, Is.Not.EqualTo(project.Id));
            Assert.That(imported.ProjectName, Is.EqualTo("Тестовый проект (импорт)"));
            Assert.That(repository.Exists(imported.ProjectId), Is.True);
            Assert.That(repository.Exists(project.Id), Is.True);

            ProjectData copy = repository.Load(imported.ProjectId);
            Assert.That(copy.Name, Is.EqualTo("Тестовый проект (импорт)"));
            Assert.That(copy.CreatedAtUtc, Is.EqualTo(project.CreatedAtUtc).Within(TimeSpan.FromMilliseconds(1)));
            Assert.That(copy.UpdatedAtUtc, Is.GreaterThanOrEqualTo(project.CreatedAtUtc));
            Assert.That(copy.Room.Points.Count, Is.EqualTo(4));
            Assert.That(copy.Objects.Count, Is.EqualTo(4));

            RoomObjectData copiedSocket = copy.Objects.Find(o => o.Type == ObjectType.Socket);
            Assert.That(copiedSocket.PhotoFile, Is.Not.Null);
            Assert.That(copiedSocket.PhotoFile, Is.Not.EqualTo(photoRel));
            Assert.That(copiedSocket.PhotoFile, Does.StartWith("photos/"));
            Assert.That(repository.LoadPhoto(copy.Id, copiedSocket.PhotoFile), Is.EqualTo(photo));
            Assert.That(copiedSocket.DimensionsConfirmed, Is.True);
            Assert.That(copiedSocket.Attachment.Attached, Is.True);

            // Оригинал не изменился.
            ProjectData original = repository.Load(project.Id);
            Assert.That(original.Name, Is.EqualTo("Тестовый проект"));
            Assert.That(original.Objects.Find(o => o.Type == ObjectType.Socket).PhotoFile, Is.EqualTo(photoRel));
            Assert.That(repository.LoadPhoto(project.Id, photoRel), Is.EqualTo(photo));

            // Повторный импорт получает следующий суффикс имени.
            ImportResult second = exportService.ImportFile(exported.FilePath);
            Assert.That(second.Success, Is.True, second.Error);
            Assert.That(second.ProjectName, Is.EqualTo("Тестовый проект (импорт 2)"));
        }

        [Test]
        public void ExportImport_MissingPhoto_IsReportedAndCleared()
        {
            ProjectData project = BuildSampleProject();
            // Файл photos/socket.jpg вручную не создавали — при экспорте он отсутствует.
            repository.Save(project);

            ExportResult exported = exportService.ExportProject(project);
            Assert.That(exported.Success, Is.True, exported.Error);
            Assert.That(exported.EmbeddedPhotoCount, Is.EqualTo(0));

            ImportResult imported = exportService.ImportFile(exported.FilePath);
            Assert.That(imported.Success, Is.True, imported.Error);
            Assert.That(imported.Warnings.Count, Is.GreaterThan(0));

            ProjectData copy = repository.Load(imported.ProjectId);
            RoomObjectData socket = copy.Objects.Find(o => o.Type == ObjectType.Socket);
            Assert.That(socket.PhotoFile, Is.Null);
        }

        [Test]
        public void ExportImport_FailureCases_ReturnErrors()
        {
            ProjectData project = BuildSampleProject();
            repository.Save(project);

            string missing = Path.Combine(tempDir, "Exports", "nope.furnitureos.json");
            ImportResult notFound = exportService.ImportFile(missing);
            Assert.That(notFound.Success, Is.False);
            Assert.That(notFound.Error, Does.Contain("не найден"));

            string brokenPath = Path.Combine(repository.GetExportsDir(), "broken.furnitureos.json");
            File.WriteAllText(brokenPath, "это не JSON");
            ImportResult broken = exportService.ImportFile(brokenPath);
            Assert.That(broken.Success, Is.False);
            Assert.That(broken.Error, Is.Not.Null.And.Not.Empty);

            ExportResult noProject = exportService.ExportProject(null);
            Assert.That(noProject.Success, Is.False);

            Assert.That(ProjectExportService.SanitizeFileName("   "), Is.EqualTo("project"));
            string sanitized = ProjectExportService.SanitizeFileName("Кухня: ул. Ленина/15?");
            Assert.That(sanitized.Length, Is.LessThanOrEqualTo(40));
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                Assert.That(sanitized.Contains(c.ToString()), Is.False);
            }
        }
    }
}
