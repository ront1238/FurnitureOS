using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using FurnitureOS.Core;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.Tests
{
    public class MeasurementAndParsingTests
    {
        [Test]
        public void Formatting_UsesMillimetersAndRussianLocale()
        {
            Assert.That(MeasurementService.FormatMm(3000f), Is.EqualTo("3 000 мм"));
            Assert.That(MeasurementService.FormatMm(1250.5f), Is.EqualTo("1 250,5 мм"));
            Assert.That(MeasurementService.FormatMm(3000f, false), Is.EqualTo("3 000"));
            Assert.That(MeasurementService.FormatMm(-200f), Is.EqualTo("-200 мм"));
            Assert.That(MeasurementService.FormatMeters(3250f), Is.EqualTo("3,25 м"));
            Assert.That(MeasurementService.FormatAreaM2(9.6f), Is.EqualTo("9,60 м²"));
            Assert.That(MeasurementService.FormatConfidence(0.8f), Is.EqualTo("80%"));
            Assert.That(MeasurementService.FormatConfidence(2f), Is.EqualTo("100%"));
            Assert.That(MeasurementService.FormatConfidence(-1f), Is.EqualTo("0%"));
        }

        [Test]
        public void ParseUtil_ParsesUserInput()
        {
            float value;
            Assert.That(ParseUtil.TryParseMm("1 250,5", out value), Is.True);
            Assert.That(value, Is.EqualTo(1250.5f).Within(0.0001f));
            Assert.That(ParseUtil.TryParseMm("2700", out value), Is.True);
            Assert.That(value, Is.EqualTo(2700f));
            Assert.That(ParseUtil.TryParseMm("  -200 ", out value), Is.True);
            Assert.That(value, Is.EqualTo(-200f));
            Assert.That(ParseUtil.TryParseMm("1.5", out value), Is.True);
            Assert.That(value, Is.EqualTo(1.5f).Within(0.0001f));
            Assert.That(ParseUtil.TryParseMm("12\u00A0345", out value), Is.True);
            Assert.That(value, Is.EqualTo(12345f));
            Assert.That(ParseUtil.TryParseMm("abc", out value), Is.False);
            Assert.That(ParseUtil.TryParseMm("", out value), Is.False);
            Assert.That(ParseUtil.TryParseMm("1,2,3", out value), Is.False);
            Assert.That(ParseUtil.FormatForInput(1250.5f), Is.EqualTo("1250.5"));
            Assert.That(ParseUtil.FormatForInput(2700f), Is.EqualTo("2700"));
        }

        [Test]
        public void SourceAndStatusLabels_AreHumanReadable()
        {
            Assert.That(MeasurementService.SourceLabel(MeasurementSource.ARMeasurement), Is.EqualTo("AR-замер"));
            Assert.That(MeasurementService.SourceLabel(MeasurementSource.ManualMeasurement), Is.EqualTo("Ручной замер"));
            Assert.That(MeasurementService.SourceLabel(MeasurementSource.AIEstimation), Is.EqualTo("Оценка ИИ"));
            Assert.That(MeasurementService.StatusLabel(ProjectStatus.Draft), Is.EqualTo("Черновик"));
            Assert.That(MeasurementService.StatusLabel(ProjectStatus.Measured), Is.EqualTo("Измерен"));
            Assert.That(MeasurementService.StatusLabel(ProjectStatus.Verified), Is.EqualTo("Проверен"));

            var point = new RoomPoint { Source = MeasurementSource.ARMeasurement, Confidence = 0.8f, Confirmed = false };
            Assert.That(MeasurementService.PointSourceLabel(point), Is.EqualTo("AR-замер · 80% · не подтверждено"));
            point.Confirmed = true;
            Assert.That(MeasurementService.PointSourceLabel(point), Is.EqualTo("AR-замер · 80% · подтверждено"));

            var manual = new RoomPoint { Source = MeasurementSource.ManualMeasurement, Confidence = 1f, Confirmed = true };
            Assert.That(MeasurementService.PointSourceLabel(manual), Is.EqualTo("Ручной замер · подтверждено"));
        }

        [Test]
        public void ObjectSizeText_ForBoxesAndPipes()
        {
            var box = new RoomObjectData { Type = ObjectType.Radiator, WidthMm = 800f, HeightMm = 500f, DepthMm = 100f };
            Assert.That(MeasurementService.ObjectSizeText(box), Is.EqualTo("800 мм × 500 мм × 100 мм"));

            var verticalPipe = new RoomObjectData { Type = ObjectType.SewerPipe, DiameterMm = 110f, WidthMm = 110f, DepthMm = 110f, HeightMm = 500f };
            Assert.That(MeasurementService.ObjectSizeText(verticalPipe), Is.EqualTo("Ø 110 мм · длина 500 мм (верт.)"));

            var horizontalPipe = new RoomObjectData { Type = ObjectType.GasPipe, DiameterMm = 25f, WidthMm = 1200f, HeightMm = 25f, DepthMm = 25f };
            Assert.That(MeasurementService.ObjectSizeText(horizontalPipe), Is.EqualTo("Ø 25 мм · длина 1 200 мм (гориз.)"));
        }

        [Test]
        public void Checks_ReadyProjectWithoutObjects_HasNoWarnings()
        {
            ProjectData project = TestFixtures.ProjectWithRoom();
            List<CheckItem> checks = MeasurementService.EvaluateChecks(project);

            int warnings = 0;
            foreach (CheckItem item in checks)
            {
                if (item.Severity == CheckSeverity.Warning) warnings++;
            }
            Assert.That(warnings, Is.EqualTo(0));
            Assert.That(checks.Exists(c => c.Text.Contains("Статус проекта")), Is.True);
        }

        [Test]
        public void Checks_ReportUnconfirmedPointsAndObjects()
        {
            ProjectData project = TestFixtures.ProjectWithRoom();
            project.Room.Points.Add(new RoomPoint
            {
                Id = project.Room.NextPointId++, X = 1000f, Z = 2000f,
                Source = MeasurementSource.ARMeasurement, Confidence = 0.8f, Confirmed = false
            });

            var manager = new ObjectManager(ObjectCatalog.CreateDefault());
            string error;
            RoomObjectData socket;
            manager.AddDefaultObject(project, ObjectType.Socket, out socket, out error);

            List<CheckItem> checks = MeasurementService.EvaluateChecks(project);
            Assert.That(checks.Exists(c => c.Severity == CheckSeverity.Warning && c.Text.Contains("Неподтверждённых точек контура: 1")), Is.True);
            Assert.That(checks.Exists(c => c.Severity == CheckSeverity.Warning && c.Text.Contains("размеры не подтверждены")), Is.True);
        }

        [Test]
        public void ObjectWarnings_DetectOverhangOutsideContourAndHeight()
        {
            ProjectData project = TestFixtures.ProjectWithRoom();
            var manager = new ObjectManager(ObjectCatalog.CreateDefault());
            string error;

            RoomObjectData socket;
            manager.AddDefaultObject(project, ObjectType.Socket, out socket, out error);
            socket.DimensionsConfirmed = true;
            socket.Attachment.OffsetAlongWallMm = 10f; // ширина 80 → выходит за начало стены
            var warnings = new List<string>();
            MeasurementService.CollectObjectWarnings(project, socket, warnings);
            Assert.That(warnings.Exists(w => w.Contains("выходит за пределы стены")), Is.True);

            RoomObjectData other;
            manager.AddDefaultObject(project, ObjectType.Other, out other, out error);
            other.DimensionsConfirmed = true;
            other.PositionMm = new Vector3(6000f, 150f, 6000f);
            warnings.Clear();
            MeasurementService.CollectObjectWarnings(project, other, warnings);
            Assert.That(warnings.Exists(w => w.Contains("вне контура помещения")), Is.True);

            // Размеры «Прочее» по умолчанию: 300×300×150, центр по высоте 150 мм.
            other.PositionMm = new Vector3(1500f, 2650f, 2000f); // верх 2800 > 2700
            warnings.Clear();
            MeasurementService.CollectObjectWarnings(project, other, warnings);
            Assert.That(warnings.Exists(w => w.Contains("за пределы высоты помещения")), Is.True);

            // Подтверждённый объект внутри комнаты не даёт предупреждений.
            other.PositionMm = new Vector3(1500f, 150f, 2000f);
            warnings.Clear();
            MeasurementService.CollectObjectWarnings(project, other, warnings);
            Assert.That(warnings.Count, Is.EqualTo(0), string.Join(" | ", warnings.ToArray()));
        }

        [Test]
        public void PositionText_UsesWallBindingOrCoordinates()
        {
            ProjectData project = TestFixtures.ProjectWithRoom();
            var manager = new ObjectManager(ObjectCatalog.CreateDefault());
            string error;
            RoomObjectData socket;
            manager.AddDefaultObject(project, ObjectType.Socket, out socket, out error);
            Assert.That(MeasurementService.ObjectPositionText(socket, project.Room),
                Is.EqualTo("Стена №1 · отступ 1 500 мм · высота центра 300 мм"));
            Assert.That(MeasurementService.WallNumber(project.Room, socket.Attachment.WallId), Is.EqualTo(1));

            RoomObjectData column;
            manager.AddDefaultObject(project, ObjectType.Column, out column, out error);
            column.Attachment.Attached = false;
            column.Attachment.WallId = -1;
            column.HeightMm = 300f;
            column.PositionMm = new Vector3(600f, 150f, 800f);
            Assert.That(MeasurementService.ObjectPositionText(column, project.Room),
                Is.EqualTo("X 600 мм · Y 150 мм · Z 800 мм"));
        }
    }
}
