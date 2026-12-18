using System.IO;
using NUnit.Framework;
using UnityEngine;
using FurnitureOS.Geometry;
using FurnitureOS.Objects;
using FurnitureOS.Projects;
using FurnitureOS.Storage;

namespace FurnitureOS.Tests
{
    public class RoomBuilderAndManagerTests
    {
        private string tempDir;
        private ProjectRepository repository;
        private ObjectManager objects;
        private ProjectManager manager;

        [SetUp]
        public void SetUp()
        {
            tempDir = TestFixtures.NewTempDir();
            repository = new ProjectRepository(tempDir);
            objects = new ObjectManager(ObjectCatalog.CreateDefault());
            manager = new ProjectManager(repository, objects);
        }

        [TearDown]
        public void TearDown()
        {
            TestFixtures.SafeDelete(tempDir);
        }

        private bool AddManualPoint(float x, float z)
        {
            RoomPoint point;
            string error;
            bool ok = manager.TryAddPoint(x, z, MeasurementSource.ManualMeasurement, 1f, true, out point, out error);
            if (!ok) Debug.Log("AddManualPoint: " + error);
            return ok;
        }

        [Test]
        public void CreateProject_ValidatesInput_AndPersists()
        {
            string error;
            Assert.That(manager.CreateProject("   ", 2700f, "", out error), Is.False);
            Assert.That(error, Does.Contain("название"));

            Assert.That(manager.CreateProject("Кухня", 300f, "", out error), Is.False);
            Assert.That(error, Does.Contain("Высота"));

            Assert.That(manager.CreateProject("Кухня", 2700f, "Первый этаж", out error), Is.True, error);
            ProjectData project = manager.Current;
            Assert.That(project, Is.Not.Null);
            Assert.That(project.Status, Is.EqualTo(ProjectStatus.Draft));
            Assert.That(project.Room.HeightMm, Is.EqualTo(2700f));
            Assert.That(project.Room.HasHeight, Is.True);
            Assert.That(project.Room.HeightConfirmed, Is.True);
            Assert.That(project.Comment, Is.EqualTo("Первый этаж"));
            Assert.That(repository.Exists(project.Id), Is.True);
            Assert.That(File.Exists(repository.GetProjectFilePath(project.Id)), Is.True);

            // Повторное открытие другим экземпляром сервисов читает те же данные.
            var manager2 = new ProjectManager(repository, new ObjectManager(ObjectCatalog.CreateDefault()));
            Assert.That(manager2.OpenProject(project.Id, out error), Is.True, error);
            Assert.That(manager2.Current.Name, Is.EqualTo("Кухня"));
            Assert.That(manager2.Current.Room.HeightMm, Is.EqualTo(2700f));

            // Проект без высоты: высота не задана и не подтверждена.
            Assert.That(manager.CreateProject("Без высоты", 0f, "", out error), Is.True, error);
            Assert.That(manager.Current.Room.HasHeight, Is.False);
            Assert.That(manager.Current.Room.HeightConfirmed, Is.False);
        }

        [Test]
        public void ManualPoints_BuildRoom_AndAutoStatus()
        {
            string error;
            Assert.That(manager.CreateProject("Комната", 2700f, "", out error), Is.True, error);

            Assert.That(AddManualPoint(0, 0), Is.True);
            Assert.That(AddManualPoint(3000, 0), Is.True);
            Assert.That(manager.Current.Status, Is.EqualTo(ProjectStatus.Draft));
            Assert.That(AddManualPoint(3000, 4000), Is.True);
            Assert.That(AddManualPoint(0, 4000), Is.True);

            Assert.That(manager.Current.Status, Is.EqualTo(ProjectStatus.Measured));
            Assert.That(RoomGeometryMath.AreaM2(manager.Current.Room), Is.EqualTo(12f).Within(0.001f));
            Assert.That(manager.Current.Room.Points[0].Confirmed, Is.True);
            Assert.That(manager.Current.Room.Points[0].Source, Is.EqualTo(MeasurementSource.ManualMeasurement));

            // Дубликат точки отклоняется.
            Assert.That(AddManualPoint(0, 0), Is.False);
            Assert.That(manager.Current.Room.Points.Count, Is.EqualTo(4));

            // Точка, ломающая контур (пересечение стен), отклоняется без изменения данных.
            Assert.That(AddManualPoint(10000, 0), Is.False);
            Assert.That(manager.Current.Room.Points.Count, Is.EqualTo(4));
        }

        [Test]
        public void SelfIntersectingInsertion_IsRejected_AndRolledBack()
        {
            string error;
            Assert.That(manager.CreateProject("Самопересечение", 2700f, "", out error), Is.True, error);
            Assert.That(AddManualPoint(0, 0), Is.True);
            Assert.That(AddManualPoint(3000, 0), Is.True);
            Assert.That(AddManualPoint(3000, 4000), Is.True);

            // Четвёртая точка образует стену, пересекающую стену №2 (площадь ненулевая).
            RoomPoint added;
            bool ok = manager.TryAddPoint(6000, 3000, MeasurementSource.ManualMeasurement, 1f, true, out added, out error);
            Assert.That(ok, Is.False);
            Assert.That(added, Is.Null);
            Assert.That(error, Does.Contain("пересекаются"));
            Assert.That(manager.Current.Room.Points.Count, Is.EqualTo(3));
            Assert.That(manager.Current.Room.NextPointId, Is.EqualTo(4));
        }

        [Test]
        public void MovePoint_ValidatesAndMarksManual()
        {
            string error;
            manager.CreateProject("Правка", 2700f, "", out error);
            Assert.That(manager.TryCreateRectangle(3000, 4000, out error), Is.True, error);

            // Делаем точку 2 «AR-замером», затем исправляем вручную.
            RoomPoint added;
            manager.TryAddPoint(3000, 0, MeasurementSource.ARMeasurement, 0.8f, false, out added, out error);
            // Точка (3000,0) совпадает с существующей — должна быть отклонена.
            Assert.That(added, Is.Null);

            RoomPoint p1 = manager.Current.Room.Points[0];
            p1.Source = MeasurementSource.ARMeasurement;
            p1.Confidence = 0.7f;
            p1.Confirmed = false;

            Assert.That(manager.TryMovePoint(p1.Id, 100, 0, out error), Is.True, error);
            Assert.That(p1.X, Is.EqualTo(100f));
            Assert.That(p1.Source, Is.EqualTo(MeasurementSource.ManualMeasurement));
            Assert.That(p1.Confidence, Is.EqualTo(1f));
            Assert.That(p1.Confirmed, Is.True);
            Assert.That(manager.Current.Status, Is.EqualTo(ProjectStatus.Measured));

            // Недопустимое перемещение (пересечение) отклоняется, координаты не меняются.
            int thirdId = manager.Current.Room.Points[2].Id;
            float oldX = manager.Current.Room.Points[2].X;
            float oldZ = manager.Current.Room.Points[2].Z;
            Assert.That(manager.TryMovePoint(thirdId, -1000, 2000, out error), Is.False);
            Assert.That(manager.Current.Room.Points[2].X, Is.EqualTo(oldX));
            Assert.That(manager.Current.Room.Points[2].Z, Is.EqualTo(oldZ));
        }

        [Test]
        public void ArPoint_MustBeConfirmed_BeforeProjectCanBeVerified()
        {
            string error;
            manager.CreateProject("AR и подтверждение", 2700f, "", out error);
            Assert.That(manager.TryCreateRectangle(3000, 4000, out error), Is.True, error);

            RoomPoint arPoint;
            Assert.That(manager.TryAddPoint(1000, 2000, MeasurementSource.ARMeasurement, 0.8f, false, out arPoint, out error), Is.True, error);
            Assert.That(arPoint.Source, Is.EqualTo(MeasurementSource.ARMeasurement));
            Assert.That(arPoint.Confidence, Is.EqualTo(0.8f).Within(0.0001f));
            Assert.That(arPoint.Confirmed, Is.False);

            string reason;
            Assert.That(manager.CanMarkVerified(out reason), Is.False);
            Assert.That(reason, Does.Contain("замечани"));
            Assert.That(manager.TryMarkVerified(out error), Is.False);

            Assert.That(manager.ConfirmPoint(arPoint.Id), Is.True);
            Assert.That(manager.CanMarkVerified(out reason), Is.True, reason);
            Assert.That(manager.TryMarkVerified(out error), Is.True, error);
            Assert.That(manager.Current.Status, Is.EqualTo(ProjectStatus.Verified));

            // Любое изменение после проверки понижает статус до «Измерен».
            Assert.That(manager.TryMovePoint(arPoint.Id, 1100, 2000, out error), Is.True, error);
            Assert.That(manager.Current.Status, Is.EqualTo(ProjectStatus.Measured));
        }

        [Test]
        public void AttachedObject_FollowsWallEdits_AndReattachesWhenWallRemoved()
        {
            string error;
            manager.CreateProject("Привязка", 2700f, "", out error);
            Assert.That(manager.TryCreateRectangle(3000, 4000, out error), Is.True, error);

            RoomObjectData socket;
            Assert.That(manager.TryAddObject(ObjectType.Socket, out socket, out error), Is.True, error);
            Assert.That(socket.Attachment.Attached, Is.True);
            Assert.That(socket.Attachment.WallId, Is.EqualTo(1));
            Assert.That(socket.PositionMm.x, Is.EqualTo(1500f).Within(0.01f));
            Assert.That(socket.PositionMm.y, Is.EqualTo(300f).Within(0.01f)); // 260 + 80/2
            Assert.That(socket.PositionMm.z, Is.EqualTo(6f).Within(0.01f));   // глубина 12 / 2
            Assert.That(socket.DistanceToNearestWallMm, Is.EqualTo(0f).Within(0.01f));
            Assert.That(socket.NearestWallId, Is.EqualTo(1));

            // Двигаем начало стены 1: объект остаётся на стене с тем же отступом.
            Assert.That(manager.TryMovePoint(1, 100, 0, out error), Is.True, error);
            socket = manager.Current.FindObject(socket.Id);
            Assert.That(socket.PositionMm.x, Is.EqualTo(1600f).Within(0.01f));
            Assert.That(socket.PositionMm.z, Is.EqualTo(6f).Within(0.01f));

            // Удаляем точку 1 — стена 1 исчезает, объект перепривязывается к ближайшей стене.
            Assert.That(manager.TryRemovePoint(1, out error), Is.True, error);
            socket = manager.Current.FindObject(socket.Id);
            Assert.That(socket.Attachment.Attached, Is.True);
            Assert.That(socket.Attachment.WallId, Is.EqualTo(4));
            Assert.That(socket.NearestWallId, Is.EqualTo(4));
            Assert.That(socket.DistanceToNearestWallMm, Is.EqualTo(0f).Within(0.01f));
            Vector3 recomputed;
            RoomWall wall;
            Assert.That(ObjectAttachmentMath.TryGetAttachedPosition(manager.Current.Room, socket.Attachment, socket.DepthMm, out recomputed, out wall), Is.True);
            Assert.That(Vector3.Distance(recomputed, socket.PositionMm), Is.LessThan(0.01f));

            // Замена помещения прямоугольником: объект остаётся консистентным.
            Assert.That(manager.TryCreateRectangle(2000, 2000, out error), Is.True, error);
            socket = manager.Current.FindObject(socket.Id);
            Assert.That(socket.Attachment.Attached, Is.True);
            Assert.That(ObjectAttachmentMath.TryGetAttachedPosition(manager.Current.Room, socket.Attachment, socket.DepthMm, out recomputed, out wall), Is.True);
            Assert.That(Vector3.Distance(recomputed, socket.PositionMm), Is.LessThan(0.01f));
            Assert.That(socket.Attachment.OffsetAlongWallMm, Is.InRange(0f, wall.LengthMm));
        }

        [Test]
        public void Project_IsAutoSaved_AndReloaded()
        {
            string error;
            manager.CreateProject("Автосохранение", 2700f, "", out error);
            string id = manager.Current.Id;
            Assert.That(manager.TryCreateRectangle(3000, 4000, out error), Is.True, error);
            RoomObjectData boiler;
            Assert.That(manager.TryAddObject(ObjectType.GasBoiler, out boiler, out error), Is.True, error);
            boiler.WidthMm = 450f;
            boiler.DimensionsConfirmed = true;
            boiler.Comment = "Наружная стена";
            Assert.That(manager.TryUpdateObject(boiler, out error), Is.True, error);

            // Основной файл и резервная копия существуют после нескольких сохранений.
            Assert.That(File.Exists(repository.GetProjectFilePath(id)), Is.True);
            Assert.That(File.Exists(repository.GetBackupFilePath(id)), Is.True);

            var manager2 = new ProjectManager(repository, new ObjectManager(ObjectCatalog.CreateDefault()));
            Assert.That(manager2.OpenProject(id, out error), Is.True, error);
            ProjectData loaded = manager2.Current;
            Assert.That(loaded.Room.Points.Count, Is.EqualTo(4));
            Assert.That(loaded.Objects.Count, Is.EqualTo(1));
            Assert.That(loaded.Objects[0].WidthMm, Is.EqualTo(450f));
            Assert.That(loaded.Objects[0].DimensionsConfirmed, Is.True);
            Assert.That(loaded.Objects[0].Comment, Is.EqualTo("Наружная стена"));
            Assert.That(loaded.Objects[0].Attachment.Attached, Is.True);
            Assert.That(loaded.Status, Is.EqualTo(ProjectStatus.Measured));

            // Удаление проекта.
            Assert.That(manager2.DeleteProject(id, out error), Is.True, error);
            Assert.That(repository.Exists(id), Is.False);
            Assert.That(manager2.Current, Is.Null);
            Assert.That(manager2.OpenProject(id, out error), Is.False);
        }
    }
}
