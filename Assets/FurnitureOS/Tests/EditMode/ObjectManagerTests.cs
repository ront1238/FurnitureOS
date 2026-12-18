using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.Tests
{
    public class ObjectManagerTests
    {
        private ObjectCatalog catalog;
        private ObjectManager manager;
        private ProjectData project;

        [SetUp]
        public void SetUp()
        {
            catalog = ObjectCatalog.CreateDefault();
            manager = new ObjectManager(catalog);
            project = TestFixtures.ProjectWithRoom(3000f, 4000f, 2700f);
        }

        [Test]
        public void Catalog_HasAllFourteenTypes_WithUniqueNamesAndValidColors()
        {
            List<ObjectTypeDefinition> entries = catalog.GetAllInDisplayOrder();
            Assert.That(entries.Count, Is.EqualTo(14));

            var seen = new HashSet<ObjectType>();
            foreach (ObjectType type in System.Enum.GetValues(typeof(ObjectType)))
            {
                ObjectTypeDefinition def = catalog.Find(type);
                Assert.That(def, Is.Not.Null, "Нет описания для " + type);
                Assert.That(def.Type, Is.EqualTo(type));
                Assert.That(def.DisplayName, Is.Not.Null.And.Not.Empty);
                Assert.That(seen.Add(type), Is.True);
                Color color = def.GetColor();
                Assert.That(color.a, Is.EqualTo(1f));
                Assert.That(def.DefaultWidthMm, Is.GreaterThan(0f));
                Assert.That(def.DefaultHeightMm, Is.GreaterThan(0f));
                Assert.That(def.DefaultDepthMm, Is.GreaterThan(0f));
            }
            Assert.That(catalog.Find(ObjectType.WaterPipe).IsPipe, Is.True);
            Assert.That(catalog.Find(ObjectType.Window).IsOpening, Is.True);
            Assert.That(catalog.Find(ObjectType.Door).IsOpening, Is.True);
        }

        [Test]
        public void DefaultSockets_AreAttachedToFirstWall()
        {
            string error;
            RoomObjectData socket;
            Assert.That(manager.AddDefaultObject(project, ObjectType.Socket, out socket, out error), Is.True, error);

            Assert.That(socket.Attachment.Attached, Is.True);
            Assert.That(socket.Attachment.WallId, Is.EqualTo(1));
            Assert.That(socket.Attachment.OffsetAlongWallMm, Is.EqualTo(1500f).Within(0.01f));
            Assert.That(socket.Attachment.ElevationMm, Is.EqualTo(300f).Within(0.01f));
            Assert.That(socket.PositionMm.x, Is.EqualTo(1500f).Within(0.01f));
            Assert.That(socket.PositionMm.y, Is.EqualTo(300f).Within(0.01f));
            Assert.That(socket.PositionMm.z, Is.EqualTo(6f).Within(0.01f));
            Assert.That(socket.DimensionsConfirmed, Is.False);
            Assert.That(socket.DistanceToNearestWallMm, Is.EqualTo(0f).Within(0.01f));
            Assert.That(socket.NearestWallId, Is.EqualTo(1));
            Assert.That(socket.SizeSource, Is.EqualTo(MeasurementSource.ManualMeasurement));
            Assert.That(socket.SizeConfidence, Is.EqualTo(1f));
            Assert.That(project.Objects.Count, Is.EqualTo(1));
        }

        [Test]
        public void Door_DefaultBottomIsFloor_Window_DefaultBottomIs900()
        {
            string error;
            RoomObjectData door, window;
            Assert.That(manager.AddDefaultObject(project, ObjectType.Door, out door, out error), Is.True, error);
            Assert.That(door.PositionMm.y - door.HeightMm * 0.5f, Is.EqualTo(0f).Within(0.01f));
            Assert.That(manager.AddDefaultObject(project, ObjectType.Window, out window, out error), Is.True, error);
            Assert.That(window.PositionMm.y - window.HeightMm * 0.5f, Is.EqualTo(900f).Within(0.01f));
            Assert.That(window.PositionMm.z, Is.EqualTo(40f).Within(0.01f)); // глубина 80 / 2
        }

        [Test]
        public void Validation_RejectsInvalidSizesAndPlacement()
        {
            string error;
            RoomObjectData boiler;
            Assert.That(manager.AddDefaultObject(project, ObjectType.GasBoiler, out boiler, out error), Is.True, error);

            RoomObjectData copy = boiler.Clone();
            copy.WidthMm = 0f;
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);
            Assert.That(error, Does.Contain("Ширина"));

            copy = boiler.Clone();
            copy.HeightMm = 50000f;
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);

            copy = boiler.Clone();
            copy.Attachment.ElevationMm = 3000f; // выходит за высоту помещения 2700
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);
            Assert.That(error, Does.Contain("высоты помещения"));

            copy = boiler.Clone();
            copy.Attachment.ElevationMm = 100f; // низ ниже пола (100 - 325 < 0)
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);
            Assert.That(error, Does.Contain("ниже уровня пола"));

            copy = boiler.Clone();
            copy.Attachment.OffsetAlongWallMm = 5000f; // длина стены 3000
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);
            Assert.That(error, Does.Contain("Отступ"));

            copy = boiler.Clone();
            copy.Attachment.WallId = 99;
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);
            Assert.That(error, Does.Contain("Стена"));

            copy = boiler.Clone();
            copy.Name = "  ";
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);
            Assert.That(error, Does.Contain("название"));

            // После всех неудачных попыток исходный объект не изменился.
            RoomObjectData stored = project.FindObject(boiler.Id);
            Assert.That(stored.WidthMm, Is.EqualTo(400f));
            Assert.That(stored.Attachment.ElevationMm, Is.EqualTo(1125f).Within(0.01f));
        }

        [Test]
        public void Pipes_AreNormalizedForVerticalAndHorizontalOrientation()
        {
            string error;
            RoomObjectData pipe;
            Assert.That(manager.AddDefaultObject(project, ObjectType.WaterPipe, out pipe, out error), Is.True, error);
            // По умолчанию вертикальная: Ш = Г = диаметр, В = длина.
            Assert.That(pipe.DiameterMm, Is.EqualTo(20f));
            Assert.That(pipe.WidthMm, Is.EqualTo(20f));
            Assert.That(pipe.DepthMm, Is.EqualTo(20f));
            Assert.That(pipe.HeightMm, Is.EqualTo(600f));
            Assert.That(MeasurementService.IsPipeHorizontal(pipe), Is.False);

            // Горизонтальная: ширина больше высоты → длина = ширина, высота = глубина = диаметр.
            RoomObjectData copy = pipe.Clone();
            copy.WidthMm = 1200f;
            copy.HeightMm = 20f;
            copy.DiameterMm = 25f;
            Assert.That(manager.UpdateObject(project, copy, out error), Is.True, error);
            RoomObjectData stored = project.FindObject(pipe.Id);
            Assert.That(stored.WidthMm, Is.EqualTo(1200f));
            Assert.That(stored.HeightMm, Is.EqualTo(25f));
            Assert.That(stored.DepthMm, Is.EqualTo(25f));
            Assert.That(MeasurementService.IsPipeHorizontal(stored), Is.True);
            Assert.That(stored.PositionMm.y - stored.HeightMm * 0.5f, Is.GreaterThanOrEqualTo(-0.5f));

            // Некорректный диаметр отклоняется.
            copy = stored.Clone();
            copy.DiameterMm = 0f;
            copy.WidthMm = 1000f;
            copy.HeightMm = 25f;
            Assert.That(manager.UpdateObject(project, copy, out error), Is.False);
            Assert.That(error, Does.Contain("Диаметр"));
        }

        [Test]
        public void FreeObject_DistanceToWall_IsComputedFromFootprint()
        {
            string error;
            RoomObjectData column;
            Assert.That(manager.AddDefaultObject(project, ObjectType.Column, out column, out error), Is.True, error);
            Assert.That(column.Attachment.Attached, Is.False);
            // Колонна по умолчанию ставится в центроид (1500, 2000), высота 2700 → центр по Y = 1350.
            Assert.That(column.PositionMm.x, Is.EqualTo(1500f).Within(0.01f));
            Assert.That(column.PositionMm.z, Is.EqualTo(2000f).Within(0.01f));
            Assert.That(column.PositionMm.y, Is.EqualTo(1350f).Within(0.01f));

            RoomObjectData copy = column.Clone();
            copy.HeightMm = 300f;
            copy.PositionMm = new Vector3(600f, 150f, 800f); // 300×300×300
            Assert.That(manager.UpdateObject(project, copy, out error), Is.True, error);
            RoomObjectData stored = project.FindObject(column.Id);
            // Ближайшая стена — x = 0 (Id 4): 600 - 150 = 450.
            Assert.That(stored.DistanceToNearestWallMm, Is.EqualTo(450f).Within(0.01f));
            Assert.That(stored.NearestWallId, Is.EqualTo(4));
        }

        [Test]
        public void AttachPreservingPosition_AndDetach_KeepCoordinatesConsistent()
        {
            string error;
            RoomObjectData other;
            Assert.That(manager.AddDefaultObject(project, ObjectType.Other, out other, out error), Is.True, error);

            RoomObjectData copy = other.Clone();
            copy.PositionMm = new Vector3(1800f, 500f, 700f);
            Assert.That(manager.UpdateObject(project, copy, out error), Is.True, error);

            RoomObjectData stored = project.FindObject(other.Id);
            Assert.That(manager.TryAttach(stored, project.Room, 1, out error), Is.True, error);
            Assert.That(stored.Attachment.Attached, Is.True);
            Assert.That(stored.Attachment.WallId, Is.EqualTo(1));
            Assert.That(stored.Attachment.OffsetAlongWallMm, Is.EqualTo(1800f).Within(0.01f));
            Assert.That(stored.Attachment.ElevationMm, Is.EqualTo(500f).Within(0.01f));
            Assert.That(stored.PositionMm.x, Is.EqualTo(1800f).Within(0.01f));
            Assert.That(stored.PositionMm.z, Is.EqualTo(stored.DepthMm * 0.5f).Within(0.01f));

            manager.Detach(stored);
            Assert.That(stored.Attachment.Attached, Is.False);
            Assert.That(stored.PositionMm.x, Is.EqualTo(1800f).Within(0.01f));
            Assert.That(stored.PositionMm.z, Is.EqualTo(stored.DepthMm * 0.5f).Within(0.01f));
        }

        [Test]
        public void ObjectsWithoutWalls_FallBackToFreePlacement()
        {
            var emptyProject = new ProjectData { Id = "empty", Name = "Пусто", Room = new RoomGeometryData { HeightMm = 2700f, NextPointId = 1 } };
            string error;
            RoomObjectData socket;
            Assert.That(manager.AddDefaultObject(emptyProject, ObjectType.Socket, out socket, out error), Is.True, error);
            Assert.That(socket.Attachment.Attached, Is.False);
            Assert.That(socket.NearestWallId, Is.EqualTo(-1));
            Assert.That(socket.DistanceToNearestWallMm, Is.EqualTo(0f));
        }

        [Test]
        public void RemoveObject_Works()
        {
            string error;
            RoomObjectData obj;
            manager.AddDefaultObject(project, ObjectType.Switch, out obj, out error);
            Assert.That(manager.RemoveObject(project, obj.Id), Is.True);
            Assert.That(manager.RemoveObject(project, obj.Id), Is.False);
            Assert.That(project.Objects.Count, Is.EqualTo(0));
        }
    }
}
