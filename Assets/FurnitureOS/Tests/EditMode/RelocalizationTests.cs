using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using FurnitureOS.AR;
using FurnitureOS.Core;
using FurnitureOS.Export;
using FurnitureOS.Objects;
using FurnitureOS.Projects;
using FurnitureOS.Scanning;
using FurnitureOS.Storage;

namespace FurnitureOS.Tests
{
    /// <summary>
    /// Тесты постоянной системы координат помещения и восстановления привязки новой AR-сессии
    /// (RoomRelocalizationService, RoomScanService, сериализация и миграция старых проектов).
    /// Не требуют физического AR-устройства: позиции сессии задаются в метрах напрямую.
    /// </summary>
    public class RelocalizationTests
    {
        private string tempDir;
        private ProjectRepository repository;
        private ObjectManager objects;
        private ProjectManager manager;
        private AppServices ctx;
        private RoomScanService scan;
        private RoomRelocalizationService rel;

        [SetUp]
        public void SetUp()
        {
            tempDir = TestFixtures.NewTempDir();
            repository = new ProjectRepository(tempDir);
            objects = new ObjectManager(ObjectCatalog.CreateDefault());
            manager = new ProjectManager(repository, objects);
            ctx = new AppServices
            {
                Settings = new AppSettings(),
                Repository = repository,
                Catalog = ObjectCatalog.CreateDefault(),
                Objects = objects,
                Export = new ProjectExportService(repository),
                Photos = new PhotoManager(repository),
                Materials = new MaterialFactory(null, null)
            };
            ctx.Projects = manager;
            ctx.RoomBuilder = manager.RoomBuilder;
            ctx.Scan = new RoomScanService(ctx);
            ctx.Relocalization = ctx.Scan.Relocalization;
            scan = ctx.Scan;
            rel = ctx.Scan.Relocalization;
        }

        [TearDown]
        public void TearDown()
        {
            TestFixtures.SafeDelete(tempDir);
        }

        private ProjectData NewProject()
        {
            string error;
            Assert.That(manager.CreateProject("Комната", 2700f, "", out error), Is.True, error);
            return manager.Current;
        }

        private RoomPoint AddSessionPoint(Vector3 sessionMeters, float confidence = 0.8f)
        {
            RoomPoint added;
            string error;
            Assert.That(scan.TryMapSessionPoint(sessionMeters, confidence, out added, out error), Is.True, error);
            return added;
        }

        /// <summary>Первое AR-сканирование прямоугольника 3000×4000 мм (пол сессии на Y = -1.4 м).</summary>
        private ProjectData FirstScanRectangle()
        {
            ProjectData project = NewProject();
            scan.OnArStarted();
            Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.FirstScan));
            const float floorY = -1.4f;
            AddSessionPoint(new Vector3(0f, floorY, 0f));
            AddSessionPoint(new Vector3(3f, floorY, 0f));
            AddSessionPoint(new Vector3(3f, floorY, 4f));
            AddSessionPoint(new Vector3(0f, floorY, 4f));
            Assert.That(project.Room.Points.Count, Is.EqualTo(4));
            return project;
        }

        private static Vector3 RoomMeters(RoomControlPoint cp)
        {
            return new Vector3(cp.X, cp.Y, cp.Z) * 0.001f;
        }

        private void AddAllControlPointSamples(ProjectData project, SessionToRoomTransform trueTransform, int count = -1)
        {
            int limit = count < 0 ? project.Room.ControlPoints.Count : Math.Min(count, project.Room.ControlPoints.Count);
            for (int i = 0; i < limit; i++)
            {
                RoomControlPoint cp = project.Room.ControlPoints[i];
                Vector3 session = trueTransform.RoomMetersToSessionMeters(RoomMeters(cp));
                RelocalizationSample sample;
                string error;
                Assert.That(rel.AddSample(project, cp.Id, session, out sample, out error), Is.True, error);
            }
        }

        private static int CountHistory(ProjectData project, string kind, bool accepted)
        {
            int count = 0;
            for (int i = 0; i < project.Room.RelocalizationHistory.Count; i++)
            {
                RoomRelocalizationRecord r = project.Room.RelocalizationHistory[i];
                if (r.Kind == kind && r.Accepted == accepted) count++;
            }
            return count;
        }

        [Test]
        public void FirstScan_EstablishesPersistentCoordinateSystem_AndControlPoints()
        {
            ProjectData project = FirstScanRectangle();

            RoomCoordinateFrame frame = project.Room.CoordinateSystem;
            Assert.That(frame, Is.Not.Null);
            Assert.That(frame.Id, Is.Not.Null.And.Not.Empty);
            Assert.That(frame.Units, Is.EqualTo("mm"));
            Assert.That(frame.OriginEstablished, Is.True);
            Assert.That(frame.OriginSource, Is.EqualTo("arMeasurement"));
            Assert.That(frame.EstablishedAtUtc, Is.Not.EqualTo(default(DateTime)));

            // Первая точка стала началом координат (0, 0), остальные — в миллиметрах.
            Assert.That(project.Room.Points[0].X, Is.EqualTo(0f).Within(0.001f));
            Assert.That(project.Room.Points[0].Z, Is.EqualTo(0f).Within(0.001f));
            Assert.That(project.Room.Points[1].X, Is.EqualTo(3000f).Within(0.01f));
            Assert.That(project.Room.Points[2].Z, Is.EqualTo(4000f).Within(0.01f));
            Assert.That(project.Room.Points[3].X, Is.EqualTo(0f).Within(0.01f));

            // Исходные AR-измерения (метры) сохранены.
            Assert.That(project.Room.Points[1].HasRawSessionMeasurement, Is.True);
            Assert.That(project.Room.Points[1].RawSessionPositionMeters.x, Is.EqualTo(3f).Within(0.0001f));
            Assert.That(project.Room.Points[1].RelocalizationId, Is.Not.Null.And.Not.Empty);

            // Контрольные точки сохранены с уникальными Id и координатами помещения.
            Assert.That(project.Room.ControlPoints.Count, Is.EqualTo(4));
            var ids = new HashSet<string>();
            foreach (RoomControlPoint cp in project.Room.ControlPoints)
            {
                Assert.That(ids.Add(cp.Id), Is.True, "Id контрольной точки должен быть уникальным.");
                Assert.That(cp.RoomPointId, Is.GreaterThan(0));
            }
            Assert.That(project.Room.ControlPoints[1].X, Is.EqualTo(3000f).Within(0.01f));
            Assert.That(project.Room.ControlPoints[2].Z, Is.EqualTo(4000f).Within(0.01f));

            // История: первичное задание начала координат.
            Assert.That(project.Room.RelocalizationHistory.Count, Is.EqualTo(1));
            Assert.That(project.Room.RelocalizationHistory[0].Kind, Is.EqualTo("firstScan"));
            Assert.That(project.Room.RelocalizationHistory[0].Accepted, Is.True);
            Assert.That(rel.IsFirstScan, Is.True);
            Assert.That(rel.HasActiveTransform, Is.True);
        }

        [Test]
        public void Relocalization_RestoresTransform_AfterOriginTranslation()
        {
            ProjectData project = FirstScanRectangle();
            string frameIdBefore = project.Room.CoordinateSystem.Id;

            rel.BeginSession(project, "session-2", "EditMode");
            Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.NeedsRelocalization));
            Assert.That(rel.HasActiveTransform, Is.False);

            // Новая сессия: начало координат смещено на (1.25, 1.4, -2.5) м, поворота нет.
            var trueTransform = SessionToRoomTransform.FromMeters(0f, new Vector3(1.25f, 1.4f, -2.5f));
            AddAllControlPointSamples(project, trueTransform);
            RelocalizationResult result = rel.Evaluate(project);

            Assert.That(result.Accepted, Is.True, result.Error);
            Assert.That(result.Rejection, Is.EqualTo(RelocalizationRejection.None));
            Assert.That(result.RmsErrorMm, Is.LessThan(0.01f));
            Assert.That(result.MaxErrorMm, Is.LessThan(0.01f));
            Assert.That(result.Transform.RotationYDegrees, Is.EqualTo(0f).Within(0.001f));
            Assert.That(result.Transform.TranslationMeters.x, Is.EqualTo(1.25f).Within(0.0005f));
            Assert.That(result.Transform.TranslationMeters.y, Is.EqualTo(1.4f).Within(0.0005f));
            Assert.That(result.Transform.TranslationMeters.z, Is.EqualTo(-2.5f).Within(0.0005f));
            Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.Relocalized));
            Assert.That(rel.HasActiveTransform, Is.True);
            Assert.That(rel.ActiveTransformId, Is.EqualTo(result.Record.Id));
            Assert.That(SessionToRoomTransform.Scale, Is.EqualTo(1f));
            Assert.That(project.Room.CoordinateSystem.Id, Is.EqualTo(frameIdBefore));

            // Преобразование переводит измерение сессии в координаты помещения (мм).
            Vector3 roomMm;
            string error;
            RoomControlPoint cp = project.Room.ControlPoints[1];
            Vector3 sessionSample = trueTransform.RoomMetersToSessionMeters(RoomMeters(cp));
            Assert.That(rel.TrySessionToRoomMm(sessionSample, out roomMm, out error), Is.True, error);
            Assert.That(roomMm.x, Is.EqualTo(cp.X).Within(0.01f));
            Assert.That(roomMm.z, Is.EqualTo(cp.Z).Within(0.01f));
            Assert.That(roomMm.y, Is.EqualTo(0f).Within(0.01f));

            // История содержит успешное преобразование.
            Assert.That(CountHistory(project, "relocalization", true), Is.EqualTo(1));
            RoomRelocalizationRecord rec = project.Room.RelocalizationHistory[project.Room.RelocalizationHistory.Count - 1];
            Assert.That(rec.ControlPointCount, Is.EqualTo(4));
            Assert.That(rec.ControlPointIds.Count, Is.EqualTo(4));
            Assert.That(rec.SessionPositionsMeters.Count, Is.EqualTo(4));
        }

        [Test]
        public void Relocalization_RestoresTransform_AfterRotation()
        {
            ProjectData project = FirstScanRectangle();
            rel.BeginSession(project, "session-3", "EditMode");

            var trueTransform = SessionToRoomTransform.FromMeters(37.5f, new Vector3(0f, 1.2f, 0f));
            AddAllControlPointSamples(project, trueTransform);
            RelocalizationResult result = rel.Evaluate(project);

            Assert.That(result.Accepted, Is.True, result.Error);
            Assert.That(result.Transform.RotationYDegrees, Is.EqualTo(37.5f).Within(0.001f));
            Assert.That(result.Transform.TranslationMeters.x, Is.EqualTo(0f).Within(0.0005f));
            Assert.That(result.Transform.TranslationMeters.z, Is.EqualTo(0f).Within(0.0005f));
            Assert.That(result.RmsErrorMm, Is.LessThan(0.01f));
        }

        [Test]
        public void Relocalization_RestoresRotationAndTranslation_Jointly_WithoutScaling()
        {
            ProjectData project = FirstScanRectangle();
            rel.BeginSession(project, "session-4", "EditMode");

            var trueTransform = SessionToRoomTransform.FromMeters(-125.25f, new Vector3(-2.3f, 1.5f, 4.1f));
            AddAllControlPointSamples(project, trueTransform);
            RelocalizationResult result = rel.Evaluate(project);

            Assert.That(result.Accepted, Is.True, result.Error);
            Assert.That(result.Transform.RotationYDegrees, Is.EqualTo(-125.25f).Within(0.01f));
            Assert.That(result.Transform.TranslationMeters.x, Is.EqualTo(-2.3f).Within(0.001f));
            Assert.That(result.Transform.TranslationMeters.y, Is.EqualTo(1.5f).Within(0.001f));
            Assert.That(result.Transform.TranslationMeters.z, Is.EqualTo(4.1f).Within(0.001f));

            // Масштаб не изменяется: расстояния между контрольными точками сохраняются.
            RoomControlPoint a = project.Room.ControlPoints[0];
            RoomControlPoint b = project.Room.ControlPoints[2];
            Vector3 sa = trueTransform.RoomMetersToSessionMeters(RoomMeters(a));
            Vector3 sb = trueTransform.RoomMetersToSessionMeters(RoomMeters(b));
            float sessionDistMm = Vector3.Distance(sa, sb) * 1000f;
            Vector3 ra = result.Transform.SessionMetersToRoomMm(sa);
            Vector3 rb = result.Transform.SessionMetersToRoomMm(sb);
            Assert.That(Vector3.Distance(ra, rb), Is.EqualTo(sessionDistMm).Within(0.05f));
            Assert.That(result.Transform.SessionMetersToRoomMm(sa).x, Is.EqualTo(a.X).Within(0.05f));
            Assert.That(result.Transform.SessionMetersToRoomMm(sb).z, Is.EqualTo(b.Z).Within(0.05f));

            // Обратимость преобразования.
            Vector3 back = result.Transform.RoomMmToSessionMeters(result.Transform.SessionMetersToRoomMm(new Vector3(1.234f, -1.4f, 5.678f)));
            Assert.That(back.x, Is.EqualTo(1.234f).Within(0.0001f));
            Assert.That(back.y, Is.EqualTo(-1.4f).Within(0.0001f));
            Assert.That(back.z, Is.EqualTo(5.678f).Within(0.0001f));
        }

        [Test]
        public void CoordinateTransform_ConvertsMetersToMillimeters_AndKeepsFractions()
        {
            var identity = SessionToRoomTransform.FromMeters(0f, Vector3.zero);
            Vector3 roomMm = identity.SessionMetersToRoomMm(new Vector3(1.2345f, -1.4f, 0.1111f));
            Assert.That(roomMm.x, Is.EqualTo(1234.5f).Within(0.001f));
            Assert.That(roomMm.y, Is.EqualTo(-1400f).Within(0.001f));
            Assert.That(roomMm.z, Is.EqualTo(111.1f).Within(0.001f));

            ProjectData project = FirstScanRectangle();
            rel.BeginSession(project, "session-fraction", "EditMode");
            var trueTransform = SessionToRoomTransform.FromMeters(15f, new Vector3(0.4f, 1.4f, -0.7f));
            AddAllControlPointSamples(project, trueTransform);
            RelocalizationResult result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.True, result.Error);

            // Дробные координаты (не целые мм) сохраняются в постоянной системе координат.
            Vector3 targetRoomM = new Vector3(1500.5f, 0f, 2000.5f) * 0.001f;
            Vector3 session = trueTransform.RoomMetersToSessionMeters(targetRoomM);
            RoomPoint added = AddSessionPoint(session, 0.75f);
            Assert.That(added.Source, Is.EqualTo(MeasurementSource.ARMeasurement));
            Assert.That(added.Confirmed, Is.False);
            Assert.That(added.X, Is.EqualTo(1500.5f).Within(0.05f));
            Assert.That(added.Z, Is.EqualTo(2000.5f).Within(0.05f));
            Assert.That(added.HasRawSessionMeasurement, Is.True);
            Assert.That(Vector3.Distance(added.RawSessionPositionMeters, session), Is.LessThan(0.0001f));
            Assert.That(added.RelocalizationId, Is.EqualTo(result.Record.Id));
        }

        [Test]
        public void Serialization_PreservesCoordinateSystemControlPointsHistoryAndRawMeasurements()
        {
            ProjectData project = FirstScanRectangle();
            rel.BeginSession(project, "session-5", "EditMode");
            var trueTransform = SessionToRoomTransform.FromMeters(22.5f, new Vector3(0.8f, 1.4f, -1.1f));
            AddAllControlPointSamples(project, trueTransform);
            RelocalizationResult result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.True, result.Error);
            Vector3 session = trueTransform.RoomMetersToSessionMeters(new Vector3(1500.25f, 0f, 2000.75f) * 0.001f);
            RoomPoint arPoint = AddSessionPoint(session, 0.7f);

            string frameId = project.Room.CoordinateSystem.Id;
            string json = ProjectSerializer.Serialize(project);
            Assert.That(json, Does.Contain("\"schemaVersion\": 1"));
            Assert.That(json, Does.Contain("\"coordinateSystem\""));
            Assert.That(json, Does.Contain("\"controlPoints\""));
            Assert.That(json, Does.Contain("\"relocalizationHistory\""));
            Assert.That(json, Does.Contain("\"rawSessionX\""));
            Assert.That(json, Does.Contain("\"rotationYDegrees\""));

            ProjectData loaded = ProjectSerializer.Deserialize(json).Project;
            Assert.That(loaded.Room.CoordinateSystem, Is.Not.Null);
            Assert.That(loaded.Room.CoordinateSystem.Id, Is.EqualTo(frameId));
            Assert.That(loaded.Room.CoordinateSystem.OriginEstablished, Is.True);
            Assert.That(loaded.Room.CoordinateSystem.OriginSource, Is.EqualTo("arMeasurement"));

            Assert.That(loaded.Room.ControlPoints.Count, Is.EqualTo(project.Room.ControlPoints.Count));
            for (int i = 0; i < project.Room.ControlPoints.Count; i++)
            {
                RoomControlPoint before = project.Room.ControlPoints[i];
                RoomControlPoint after = loaded.Room.ControlPoints[i];
                Assert.That(after.Id, Is.EqualTo(before.Id));
                Assert.That(after.Label, Is.EqualTo(before.Label));
                Assert.That(after.X, Is.EqualTo(before.X).Within(0.001f));
                Assert.That(after.Z, Is.EqualTo(before.Z).Within(0.001f));
                Assert.That(after.RoomPointId, Is.EqualTo(before.RoomPointId));
            }

            Assert.That(loaded.Room.RelocalizationHistory.Count, Is.EqualTo(project.Room.RelocalizationHistory.Count));
            RoomRelocalizationRecord recBefore = project.Room.RelocalizationHistory[project.Room.RelocalizationHistory.Count - 1];
            RoomRelocalizationRecord recAfter = loaded.Room.RelocalizationHistory[loaded.Room.RelocalizationHistory.Count - 1];
            Assert.That(recAfter.Id, Is.EqualTo(recBefore.Id));
            Assert.That(recAfter.Accepted, Is.True);
            Assert.That(recAfter.RotationYDegrees, Is.EqualTo(recBefore.RotationYDegrees).Within(0.001f));
            Assert.That(recAfter.TranslationMm.x, Is.EqualTo(recBefore.TranslationMm.x).Within(0.01f));
            Assert.That(recAfter.TranslationMm.z, Is.EqualTo(recBefore.TranslationMm.z).Within(0.01f));
            Assert.That(recAfter.ControlPointIds, Is.EqualTo(recBefore.ControlPointIds));
            Assert.That(recAfter.SessionPositionsMeters.Count, Is.EqualTo(4));

            RoomPoint loadedPoint = loaded.Room.FindPoint(arPoint.Id);
            Assert.That(loadedPoint, Is.Not.Null);
            Assert.That(loadedPoint.X, Is.EqualTo(arPoint.X).Within(0.001f));
            Assert.That(loadedPoint.Z, Is.EqualTo(arPoint.Z).Within(0.001f));
            Assert.That(loadedPoint.HasRawSessionMeasurement, Is.True);
            Assert.That(Vector3.Distance(loadedPoint.RawSessionPositionMeters, session), Is.LessThan(0.0001f));
            Assert.That(loadedPoint.RelocalizationId, Is.EqualTo(recAfter.Id));

            // Сохранение/загрузка через репозиторий сохраняют систему координат.
            repository.Save(project);
            ProjectData fromRepo = repository.Load(project.Id);
            Assert.That(fromRepo.Room.CoordinateSystem.Id, Is.EqualTo(frameId));
            Assert.That(fromRepo.Room.ControlPoints.Count, Is.EqualTo(5)); // 4 угла + новая AR-точка
            Assert.That(fromRepo.Room.RelocalizationHistory.Count, Is.EqualTo(2)); // firstScan + relocalization
        }

        [Test]
        public void LegacyProject_WithoutCoordinateSystem_LoadsWithoutDataLoss_AndIsMigrated()
        {
            const string legacyJson = @"{
  ""format"": ""furnitureos-project"",
  ""schemaVersion"": 1,
  ""units"": ""mm"",
  ""exportedAtUtc"": ""2026-12-18T12:00:00Z"",
  ""project"": {
    ""id"": ""legacyproject001"",
    ""name"": ""Старый проект"",
    ""comment"": """",
    ""status"": ""measured"",
    ""createdAtUtc"": ""2026-12-18T10:00:00Z"",
    ""updatedAtUtc"": ""2026-12-18T11:00:00Z"",
    ""room"": {
      ""units"": ""mm"",
      ""heightMm"": 2700.0,
      ""heightSource"": ""manualMeasurement"",
      ""heightConfidence"": 1.0,
      ""heightConfirmed"": true,
      ""nextPointId"": 5,
      ""perimeterMm"": 14000.0,
      ""areaM2"": 12.0,
      ""points"": [
        { ""id"": 1, ""x"": 0.0, ""z"": 0.0, ""source"": ""manualMeasurement"", ""confidence"": 1.0, ""confirmed"": true },
        { ""id"": 2, ""x"": 3000.0, ""z"": 0.0, ""source"": ""manualMeasurement"", ""confidence"": 1.0, ""confirmed"": true },
        { ""id"": 3, ""x"": 3000.0, ""z"": 4000.0, ""source"": ""manualMeasurement"", ""confidence"": 1.0, ""confirmed"": true },
        { ""id"": 4, ""x"": 0.0, ""z"": 4000.0, ""source"": ""manualMeasurement"", ""confidence"": 1.0, ""confirmed"": true }
      ],
      ""walls"": []
    },
    ""objects"": [
      {
        ""id"": ""obj-1"", ""name"": ""Розетка"", ""type"": ""socket"",
        ""xMm"": 1500.0, ""yMm"": 300.0, ""zMm"": 6.0,
        ""widthMm"": 80.0, ""heightMm"": 80.0, ""depthMm"": 12.0, ""diameterMm"": 0.0,
        ""distanceToNearestWallMm"": 0.0, ""nearestWallId"": 1,
        ""attachment"": { ""attached"": true, ""wallId"": 1, ""offsetAlongWallMm"": 1500.0, ""elevationMm"": 300.0 },
        ""photoFile"": null, ""comment"": """", ""dimensionsConfirmed"": false,
        ""sizeSource"": ""manualMeasurement"", ""sizeConfidence"": 1.0,
        ""createdAtUtc"": ""2026-12-18T10:30:00Z"", ""updatedAtUtc"": ""2026-12-18T10:30:00Z""
      }
    ]
  },
  ""photos"": []
}";

            ProjectImportResult parsed = ProjectSerializer.Deserialize(legacyJson);
            ProjectData project = parsed.Project;
            Assert.That(parsed.Warnings.Exists(w => w.Contains("миграции")), Is.True);

            // Координаты старого проекта не изменились.
            Assert.That(project.Room.Points.Count, Is.EqualTo(4));
            Assert.That(project.Room.Points[1].X, Is.EqualTo(3000f));
            Assert.That(project.Room.Points[2].Z, Is.EqualTo(4000f));
            Assert.That(project.Room.Points[0].Confirmed, Is.True);
            Assert.That(project.Objects.Count, Is.EqualTo(1));
            Assert.That(project.Objects[0].PositionMm.x, Is.EqualTo(1500f).Within(0.01f));
            Assert.That(project.Objects[0].PositionMm.y, Is.EqualTo(300f).Within(0.01f));
            Assert.That(project.Objects[0].PositionMm.z, Is.EqualTo(6f).Within(0.01f));
            Assert.That(project.Objects[0].Attachment.Attached, Is.True);

            // Создана постоянная система координат (legacy), Id стабилен между сериализациями.
            RoomCoordinateFrame frame = project.Room.CoordinateSystem;
            Assert.That(frame, Is.Not.Null);
            Assert.That(frame.Id, Is.Not.Null.And.Not.Empty);
            Assert.That(frame.OriginEstablished, Is.True);
            Assert.That(frame.OriginSource, Is.EqualTo("legacy"));

            string json2 = ProjectSerializer.Serialize(project);
            ProjectData project2 = ProjectSerializer.Deserialize(json2).Project;
            Assert.That(project2.Room.CoordinateSystem.Id, Is.EqualTo(frame.Id));
            Assert.That(project2.Room.Points[1].X, Is.EqualTo(3000f));
            Assert.That(project2.Objects[0].PositionMm.x, Is.EqualTo(1500f).Within(0.01f));

            // Открытие старого проекта через ProjectManager создаёт контрольные точки без изменения координат.
            string legacyId = "legacyopen001";
            Directory.CreateDirectory(repository.GetProjectDir(legacyId));
            File.WriteAllText(repository.GetProjectFilePath(legacyId), json2.Replace("\"id\": \"legacyproject001\"", "\"id\": \"" + legacyId + "\""));
            ProjectData opened;
            string error;
            Assert.That(manager.OpenProject(legacyId, out error), Is.True, error);
            opened = manager.Current;
            Assert.That(opened.Room.Points.Count, Is.EqualTo(4));
            Assert.That(opened.Room.Points[2].X, Is.EqualTo(3000f));
            Assert.That(opened.Room.ControlPoints.Count, Is.EqualTo(4));
            Assert.That(opened.Objects[0].PositionMm.x, Is.EqualTo(1500f).Within(0.01f));
        }

        [Test]
        public void Relocalization_RejectsInsufficientControlPoints()
        {
            ProjectData project = FirstScanRectangle();
            rel.BeginSession(project, "session-6", "EditMode");
            var trueTransform = SessionToRoomTransform.FromMeters(0f, new Vector3(1f, 1.4f, 1f));
            AddAllControlPointSamples(project, trueTransform, 2);

            RelocalizationResult result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.False);
            Assert.That(result.Rejection, Is.EqualTo(RelocalizationRejection.NotEnoughSamples));
            StringAssert.Contains("минимум 3", result.Error);
            Assert.That(rel.HasActiveTransform, Is.False);
            Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.NeedsRelocalization));

            // Без привязки AR-измерения не добавляются.
            RoomPoint added;
            string error;
            Assert.That(scan.TryMapSessionPoint(new Vector3(1f, -1.4f, 1f), 0.8f, out added, out error), Is.False);
            Assert.That(added, Is.Null);
            StringAssert.Contains("не восстановлена", error);
            Assert.That(project.Room.Points.Count, Is.EqualTo(4));
        }

        [Test]
        public void Relocalization_RejectsDegenerateControlPoints()
        {
            ProjectData project = FirstScanRectangle();
            DateTime now = DateTime.UtcNow;
            RoomGeometryData room = project.Room;
            // Добавляем три точки на одной прямой.
            RoomCoordinateRules.AddControlPoint(room, "Линия A", 0f, 0f, 0f, 0, MeasurementSource.ManualMeasurement, now, "cp-line-a");
            RoomCoordinateRules.AddControlPoint(room, "Линия B", 1000f, 0f, 0f, 0, MeasurementSource.ManualMeasurement, now, "cp-line-b");
            RoomCoordinateRules.AddControlPoint(room, "Линия C", 2000f, 0f, 0f, 0, MeasurementSource.ManualMeasurement, now, "cp-line-c");

            rel.BeginSession(project, "session-7", "EditMode");
            RelocalizationSample sample;
            string error;
            Assert.That(rel.AddSample(project, "cp-line-a", new Vector3(0f, -1.4f, 0f), out sample, out error), Is.True, error);
            Assert.That(rel.AddSample(project, "cp-line-b", new Vector3(1f, -1.4f, 0f), out sample, out error), Is.True, error);
            Assert.That(rel.AddSample(project, "cp-line-c", new Vector3(2f, -1.4f, 0f), out sample, out error), Is.True, error);

            RelocalizationResult result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.False);
            Assert.That(result.Rejection, Is.EqualTo(RelocalizationRejection.DegenerateGeometry));
            StringAssert.Contains("одной прямой", result.Error);
            Assert.That(rel.HasActiveTransform, Is.False);

            // Совпадающие измерения сессии (вырожденная геометрия) тоже отклоняются.
            rel.ClearSamples();
            RoomControlPoint a = room.ControlPoints[0];
            RoomControlPoint b = room.ControlPoints[1];
            RoomControlPoint c = room.ControlPoints[2];
            Assert.That(rel.AddSample(project, a.Id, new Vector3(1f, -1.4f, 1f), out sample, out error), Is.True, error);
            Assert.That(rel.AddSample(project, b.Id, new Vector3(1f, -1.4f, 1f), out sample, out error), Is.True, error);
            Assert.That(rel.AddSample(project, c.Id, new Vector3(1f, -1.4f, 1f), out sample, out error), Is.True, error);
            result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.False);
            Assert.That(result.Rejection, Is.EqualTo(RelocalizationRejection.DegenerateGeometry));
            Assert.That(rel.HasActiveTransform, Is.False);
        }

        [Test]
        public void Relocalization_RejectsWrongControlPoint_AndInvalidSamples()
        {
            ProjectData project = FirstScanRectangle();
            rel.BeginSession(project, "session-8", "EditMode");
            var trueTransform = SessionToRoomTransform.FromMeters(10f, new Vector3(0.5f, 1.4f, 0.25f));

            // Повторное указание одной точки запрещено.
            RoomControlPoint cp0 = project.Room.ControlPoints[0];
            RelocalizationSample sample;
            string error;
            Assert.That(rel.AddSample(project, cp0.Id, new Vector3(0f, -1.4f, 0f), out sample, out error), Is.True, error);
            Assert.That(rel.AddSample(project, cp0.Id, new Vector3(0f, -1.4f, 0f), out sample, out error), Is.False);
            StringAssert.Contains("уже указана", error);

            // Неизвестная контрольная точка отклоняется.
            Assert.That(rel.AddSample(project, "missing-cp", Vector3.zero, out sample, out error), Is.False);
            StringAssert.Contains("не найдена", error);

            rel.ClearSamples();
            // Первые три точки указаны верно, четвёртая — ошибочно (смещена на 0.6 м).
            for (int i = 0; i < 3; i++)
            {
                RoomControlPoint cp = project.Room.ControlPoints[i];
                Vector3 session = trueTransform.RoomMetersToSessionMeters(RoomMeters(cp));
                Assert.That(rel.AddSample(project, cp.Id, session, out sample, out error), Is.True, error);
            }
            RoomControlPoint wrong = project.Room.ControlPoints[3];
            Vector3 wrongSession = trueTransform.RoomMetersToSessionMeters(RoomMeters(wrong) + new Vector3(0.6f, 0f, 0f));
            Assert.That(rel.AddSample(project, wrong.Id, wrongSession, out sample, out error), Is.True, error);

            RelocalizationResult result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.False);
            Assert.That(result.Rejection, Is.EqualTo(RelocalizationRejection.InconsistentDistances));
            Assert.That(result.Error, Is.Not.Null.And.Not.Empty);
            Assert.That(rel.HasActiveTransform, Is.False);
            Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.NeedsRelocalization));
            Assert.That(CountHistory(project, "relocalization", false), Is.EqualTo(1));
            RoomRelocalizationRecord rejected = project.Room.RelocalizationHistory[project.Room.RelocalizationHistory.Count - 1];
            Assert.That(rejected.Accepted, Is.False);
            Assert.That(rejected.RejectionReason, Is.EqualTo("InconsistentDistances"));
        }

        [Test]
        public void Relocalization_RejectsLargeResidual_AndKeepsProjectUnchanged()
        {
            ProjectData project = FirstScanRectangle();
            rel.Options.MaxRmsErrorMm = 5f;
            rel.Options.MaxPointErrorMm = 10f;
            rel.Options.DistanceToleranceMm = 200f;
            rel.Options.RelativeDistanceTolerance = 0.1f;
            rel.BeginSession(project, "session-9", "EditMode");
            var trueTransform = SessionToRoomTransform.FromMeters(5f, new Vector3(0.3f, 1.4f, -0.2f));

            // Одна точка измерена с ошибкой 40 мм: расстояния в допуске, но остаточная ошибка велика.
            float[] noiseMm = { 0f, 40f, 0f, 0f };
            for (int i = 0; i < project.Room.ControlPoints.Count; i++)
            {
                RoomControlPoint cp = project.Room.ControlPoints[i];
                Vector3 room = RoomMeters(cp) + new Vector3(noiseMm[i] * 0.001f, 0f, 0f);
                Vector3 session = trueTransform.RoomMetersToSessionMeters(room);
                RelocalizationSample sample;
                string error;
                Assert.That(rel.AddSample(project, cp.Id, session, out sample, out error), Is.True, error);
            }

            RelocalizationResult result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.False);
            Assert.That(result.Rejection, Is.EqualTo(RelocalizationRejection.ResidualTooLarge));
            StringAssert.Contains("Недостаточная точность", result.Error);
            Assert.That(result.RmsErrorMm, Is.GreaterThan(rel.Options.MaxRmsErrorMm));
            Assert.That(rel.HasActiveTransform, Is.False);

            // Старые точки и контрольные точки не изменились.
            Assert.That(project.Room.Points.Count, Is.EqualTo(4));
            Assert.That(project.Room.Points[1].X, Is.EqualTo(3000f).Within(0.01f));
            Assert.That(project.Room.Points[2].Z, Is.EqualTo(4000f).Within(0.01f));
            Assert.That(project.Room.ControlPoints[1].X, Is.EqualTo(3000f).Within(0.01f));

            RoomPoint added;
            string mapError;
            Assert.That(scan.TryMapSessionPoint(new Vector3(0.5f, -1.4f, 0.5f), 0.8f, out added, out mapError), Is.False);
            Assert.That(added, Is.Null);
            StringAssert.Contains("не восстановлена", mapError);
        }

        [Test]
        public void NewSession_WithoutRelocalization_ForbidsArMeasurements_AndPreservesOldObjects()
        {
            ProjectData project = FirstScanRectangle();

            // Добавляем объект в первом сканировании.
            RoomObjectData obj;
            string error;
            Assert.That(manager.TryAddObject(ObjectType.Socket, out obj, out error), Is.True, error);
            Vector3 oldPoint2 = new Vector3(project.Room.Points[1].X, 0f, project.Room.Points[1].Z);
            Vector3 oldPoint3 = new Vector3(project.Room.Points[2].X, 0f, project.Room.Points[2].Z);
            Vector3 oldObjPos = obj.PositionMm;
            float oldOffset = obj.Attachment.OffsetAlongWallMm;
            float oldElevation = obj.Attachment.ElevationMm;
            int oldWallId = obj.Attachment.WallId;
            int objectCount = project.Objects.Count;

            // Новая AR-сессия: привязка потеряна.
            scan.OnArStarted();
            Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.NeedsRelocalization));
            RoomPoint added;
            Assert.That(scan.TryMapSessionPoint(new Vector3(1f, -1.4f, 2f), 0.8f, out added, out error), Is.False);
            Assert.That(added, Is.Null);
            StringAssert.Contains("не восстановлена", error);
            Assert.That(project.Room.Points.Count, Is.EqualTo(4));

            // Восстанавливаем привязку и добавляем новую AR-точку.
            var trueTransform = SessionToRoomTransform.FromMeters(30f, new Vector3(1.1f, 1.4f, -0.6f));
            AddAllControlPointSamples(project, trueTransform);
            RelocalizationResult result = rel.Evaluate(project);
            Assert.That(result.Accepted, Is.True, result.Error);

            Vector3 targetRoomM = new Vector3(1500f, 0f, 2000f) * 0.001f;
            Vector3 sessionPos = trueTransform.RoomMetersToSessionMeters(targetRoomM);
            Assert.That(scan.TryMapSessionPoint(sessionPos, 0.8f, out added, out error), Is.True, error);
            Assert.That(added, Is.Not.Null);
            Assert.That(added.X, Is.EqualTo(1500f).Within(0.05f));
            Assert.That(added.Z, Is.EqualTo(2000f).Within(0.05f));
            Assert.That(added.HasRawSessionMeasurement, Is.True);
            Assert.That(added.RelocalizationId, Is.EqualTo(result.Record.Id));
            Assert.That(project.Room.Points.Count, Is.EqualTo(5));

            // Старые точки, объект и его привязка не изменились.
            Assert.That(project.Room.Points[1].X, Is.EqualTo(oldPoint2.x).Within(0.0001f));
            Assert.That(project.Room.Points[1].Z, Is.EqualTo(oldPoint2.z).Within(0.0001f));
            Assert.That(project.Room.Points[2].X, Is.EqualTo(oldPoint3.x).Within(0.0001f));
            Assert.That(project.Room.Points[2].Z, Is.EqualTo(oldPoint3.z).Within(0.0001f));
            Assert.That(project.Objects.Count, Is.EqualTo(objectCount));
            RoomObjectData afterObj = project.FindObject(obj.Id);
            Assert.That(Vector3.Distance(afterObj.PositionMm, oldObjPos), Is.LessThan(0.001f));
            Assert.That(afterObj.Attachment.OffsetAlongWallMm, Is.EqualTo(oldOffset).Within(0.001f));
            Assert.That(afterObj.Attachment.ElevationMm, Is.EqualTo(oldElevation).Within(0.001f));
            Assert.That(afterObj.Attachment.WallId, Is.EqualTo(oldWallId));

            // История сохранена в JSON.
            ProjectData reloaded = repository.Load(project.Id);
            Assert.That(reloaded.Room.RelocalizationHistory.Count, Is.EqualTo(2));
            Assert.That(reloaded.Room.Points.Count, Is.EqualTo(5));
            Assert.That(reloaded.FindObject(obj.Id).PositionMm.x, Is.EqualTo(oldObjPos.x).Within(0.001f));
        }

        [Test]
        public void ManualMode_WorksWithoutRelocalization_AndSyncsControlPoints()
        {
            ProjectData project = FirstScanRectangle();
            scan.OnArStarted(); // новая сессия, привязка не восстановлена
            Assert.That(rel.RequiresRelocalization, Is.True);

            // Ручное добавление точки не зависит от AR-привязки.
            RoomPoint manual;
            string error;
            Assert.That(manager.TryAddPoint(1500f, 2000f, MeasurementSource.ManualMeasurement, 1f, true, out manual, out error),
                Is.True, error);
            Assert.That(manual.Confirmed, Is.True);
            Assert.That(project.Room.ControlPoints.Count, Is.EqualTo(5));

            // Ручное перемещение точки обновляет связанную контрольную точку.
            Assert.That(manager.TryMovePoint(project.Room.Points[0].Id, -100f, 0f, out error), Is.True, error);
            RoomControlPoint linked = RoomCoordinateRules.FindLinkedControlPoint(project.Room, project.Room.Points[0].Id);
            Assert.That(linked, Is.Not.Null);
            Assert.That(linked.X, Is.EqualTo(-100f).Within(0.001f));
            Assert.That(linked.Z, Is.EqualTo(0f).Within(0.001f));

            // Ручное удаление точки удаляет связанную контрольную точку.
            int removedId = manual.Id;
            Assert.That(manager.TryRemovePoint(removedId, out error), Is.True, error);
            Assert.That(RoomCoordinateRules.FindLinkedControlPoint(project.Room, removedId), Is.Null);
            Assert.That(project.Room.ControlPoints.Count, Is.EqualTo(4));
        }

        [Test]
        public void RelocalizationHistory_KeepsRejectedAttempts_AndIsTrimmed()
        {
            ProjectData project = FirstScanRectangle();
            rel.BeginSession(project, "session-10", "EditMode");
            // 55 отклонённых попыток (недостаточно точек) — история ограничена 50 записями + firstScan.
            for (int i = 0; i < 55; i++)
            {
                RelocalizationResult r = rel.Evaluate(project);
                Assert.That(r.Accepted, Is.False);
            }
            Assert.That(project.Room.RelocalizationHistory.Count, Is.EqualTo(RoomCoordinateRules.MaxHistoryRecords));
            Assert.That(project.Room.RelocalizationHistory[project.Room.RelocalizationHistory.Count - 1].Accepted, Is.False);
            Assert.That(project.Room.RelocalizationHistory[project.Room.RelocalizationHistory.Count - 1].RejectionReason,
                Is.EqualTo("NotEnoughSamples"));
        }
    }
}
