using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using FurnitureOS.AR;
using FurnitureOS.Core;
using FurnitureOS.Export;
using FurnitureOS.Objects;
using FurnitureOS.Projects;
using FurnitureOS.Scanning;
using FurnitureOS.Storage;

namespace FurnitureOS.Tests.PlayMode
{
    /// <summary>
    /// PlayMode-проверка постоянной системы координат и восстановления привязки между
    /// AR-сессиями без физического AR-устройства (позиции сессии задаются в метрах).
    /// </summary>
    public class RelocalizationPlayModeTests
    {
        [UnityTest]
        public IEnumerator RelocalizationFlow_PersistsAcrossSessions_AndBlocksUnboundMeasurements()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "FurnitureOS_PlayTests", System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var repo = new ProjectRepository(tempDir);
                var catalog = ObjectCatalog.CreateDefault();
                var objects = new ObjectManager(catalog);
                var manager = new ProjectManager(repo, objects);
                var ctx = new AppServices
                {
                    Settings = new AppSettings(),
                    Repository = repo,
                    Catalog = catalog,
                    Objects = objects,
                    Export = new ProjectExportService(repo),
                    Photos = new PhotoManager(repo),
                    Materials = new MaterialFactory(null, null)
                };
                ctx.Projects = manager;
                ctx.RoomBuilder = manager.RoomBuilder;
                ctx.Scan = new RoomScanService(ctx);
                ctx.Relocalization = ctx.Scan.Relocalization;
                RoomRelocalizationService rel = ctx.Relocalization;

                string error;
                Assert.That(manager.CreateProject("PlayMode AR", 2700f, "", out error), Is.True, error);
                ProjectData project = manager.Current;

                // Первая AR-сессия: прямоугольник 3000×4000 мм.
                ctx.Scan.OnArStarted();
                Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.FirstScan));
                AddMapped(ctx, new Vector3(0f, -1.4f, 0f));
                AddMapped(ctx, new Vector3(3f, -1.4f, 0f));
                AddMapped(ctx, new Vector3(3f, -1.4f, 4f));
                AddMapped(ctx, new Vector3(0f, -1.4f, 4f));
                yield return null;
                Assert.That(project.Room.Points.Count, Is.EqualTo(4));
                Assert.That(project.Room.ControlPoints.Count, Is.EqualTo(4));
                Assert.That(project.Room.CoordinateSystem.OriginEstablished, Is.True);

                RoomObjectData socket;
                Assert.That(manager.TryAddObject(ObjectType.Socket, out socket, out error), Is.True, error);
                Vector3 oldSocketPos = socket.PositionMm;

                // Вторая AR-сессия: без привязки добавлять измерения нельзя.
                ctx.Scan.OnArStarted();
                yield return null;
                Assert.That(rel.Mode, Is.EqualTo(RelocalizationSessionMode.NeedsRelocalization));
                RoomPoint blocked;
                Assert.That(ctx.Scan.TryMapSessionPoint(new Vector3(1f, -1.4f, 1f), 0.8f, out blocked, out error), Is.False);
                Assert.That(blocked, Is.Null);
                StringAssert.Contains("не восстановлена", error);
                Assert.That(project.Room.Points.Count, Is.EqualTo(4));

                // Восстановление привязки по 4 контрольным точкам (поворот + перенос).
                var trueTransform = SessionToRoomTransform.FromMeters(41.5f, new Vector3(1.3f, 1.4f, -0.8f));
                foreach (RoomControlPoint cp in project.Room.ControlPoints)
                {
                    Vector3 roomM = new Vector3(cp.X, cp.Y, cp.Z) * 0.001f;
                    Vector3 session = trueTransform.RoomMetersToSessionMeters(roomM);
                    RelocalizationSample sample;
                    Assert.That(rel.AddSample(project, cp.Id, session, out sample, out error), Is.True, error);
                }
                RelocalizationResult result = rel.Evaluate(project);
                Assert.That(result.Accepted, Is.True, result.Error);
                Assert.That(manager.TryCommitRelocalization(out error), Is.True, error);
                yield return null;
                Assert.That(project.Room.RelocalizationHistory.Count, Is.EqualTo(2));

                // Новая AR-точка попадает в постоянные координаты помещения.
                Vector3 targetRoomM = new Vector3(1500f, 0f, 2000f) * 0.001f;
                RoomPoint added;
                Assert.That(ctx.Scan.TryMapSessionPoint(trueTransform.RoomMetersToSessionMeters(targetRoomM), 0.75f, out added, out error), Is.True, error);
                Assert.That(added.X, Is.EqualTo(1500f).Within(0.05f));
                Assert.That(added.Z, Is.EqualTo(2000f).Within(0.05f));
                Assert.That(added.HasRawSessionMeasurement, Is.True);
                Assert.That(added.RelocalizationId, Is.EqualTo(result.Record.Id));
                yield return null;

                // Старый объект не изменился.
                Assert.That(Vector3.Distance(project.FindObject(socket.Id).PositionMm, oldSocketPos), Is.LessThan(0.001f));

                // Перезагрузка проекта другим экземпляром сервисов сохраняет систему координат и историю.
                var manager2 = new ProjectManager(repo, new ObjectManager(ObjectCatalog.CreateDefault()));
                Assert.That(manager2.OpenProject(project.Id, out error), Is.True, error);
                ProjectData reloaded = manager2.Current;
                Assert.That(reloaded.Room.CoordinateSystem.Id, Is.EqualTo(project.Room.CoordinateSystem.Id));
                Assert.That(reloaded.Room.ControlPoints.Count, Is.EqualTo(5)); // 4 угла + новая AR-точка
                Assert.That(reloaded.Room.RelocalizationHistory.Count, Is.EqualTo(2));
                Assert.That(reloaded.Room.Points.Count, Is.EqualTo(5));
                Assert.That(reloaded.FindObject(socket.Id).PositionMm.x, Is.EqualTo(oldSocketPos.x).Within(0.001f));
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
                }
                catch (IOException)
                {
                    // временная папка теста
                }
            }
        }

        private static void AddMapped(AppServices ctx, Vector3 sessionMeters)
        {
            RoomPoint added;
            string error;
            Assert.That(ctx.Scan.TryMapSessionPoint(sessionMeters, 0.8f, out added, out error), Is.True, error);
        }
    }
}
