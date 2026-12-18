using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using FurnitureOS.Geometry;
using FurnitureOS.Projects;

namespace FurnitureOS.Tests
{
    public class RoomGeometryTests
    {
        private static RoomGeometryData Room(params float[] xz)
        {
            var room = new RoomGeometryData { NextPointId = 1 };
            for (int i = 0; i + 1 < xz.Length; i += 2)
            {
                room.Points.Add(new RoomPoint { Id = room.NextPointId++, X = xz[i], Z = xz[i + 1] });
            }
            return room;
        }

        [Test]
        public void Rectangle_AreaPerimeterWalls_AreCorrect()
        {
            RoomGeometryData room = Room(0, 0, 3000, 0, 3000, 4000, 0, 4000);

            Assert.That(RoomGeometryMath.SignedArea(room.Points), Is.EqualTo(12000000f).Within(1f));
            Assert.That(RoomGeometryMath.AreaM2(room), Is.EqualTo(12f).Within(0.0001f));
            Assert.That(RoomGeometryMath.PerimeterMm(room), Is.EqualTo(14000f).Within(0.01f));

            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);
            Assert.That(walls.Count, Is.EqualTo(4));
            Assert.That(walls[0].Id, Is.EqualTo(1));
            Assert.That(walls[0].LengthMm, Is.EqualTo(3000f).Within(0.01f));
            Assert.That(walls[1].LengthMm, Is.EqualTo(4000f).Within(0.01f));
            Assert.That(walls[2].LengthMm, Is.EqualTo(3000f).Within(0.01f));
            Assert.That(walls[3].LengthMm, Is.EqualTo(4000f).Within(0.01f));
        }

        [Test]
        public void InwardNormals_PointInside_ForBothOrientations()
        {
            RoomGeometryData ccw = Room(0, 0, 3000, 0, 3000, 4000, 0, 4000);
            RoomGeometryData cw = Room(0, 0, 0, 4000, 3000, 4000, 3000, 0);

            foreach (RoomGeometryData room in new[] { ccw, cw })
            {
                Vector2 centroid = RoomGeometryMath.Centroid(room.Points);
                Assert.That(centroid.x, Is.EqualTo(1500f).Within(0.01f));
                Assert.That(centroid.y, Is.EqualTo(2000f).Within(0.01f));

                List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);
                Assert.That(walls.Count, Is.EqualTo(4));
                for (int i = 0; i < walls.Count; i++)
                {
                    RoomWall wall = walls[i];
                    Vector2 insidePoint = wall.Midpoint + wall.InwardNormal * 10f;
                    Assert.That(RoomGeometryMath.IsPointInsidePolygon(insidePoint, room.Points), Is.True,
                        "Нормаль стены " + i + " должна смотреть внутрь помещения.");
                    Assert.That(wall.InwardNormal.magnitude, Is.EqualTo(1f).Within(0.0001f));
                }
            }
        }

        [Test]
        public void ConcaveLShape_AreaAndCentroid_AreCorrect()
        {
            // Г-образная комната: 4000×4000 без выреза 2000×2000 в правом верхнем углу.
            RoomGeometryData room = Room(0, 0, 4000, 0, 4000, 2000, 2000, 2000, 2000, 4000, 0, 4000);

            Assert.That(RoomGeometryMath.AreaM2(room), Is.EqualTo(12f).Within(0.001f));
            Assert.That(RoomGeometryMath.PerimeterMm(room), Is.EqualTo(16000f).Within(0.01f));

            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);
            Assert.That(walls.Count, Is.EqualTo(6));
            for (int i = 0; i < walls.Count; i++)
            {
                Vector2 insidePoint = walls[i].Midpoint + walls[i].InwardNormal * 10f;
                Assert.That(RoomGeometryMath.IsPointInsidePolygon(insidePoint, room.Points), Is.True,
                    "Нормаль стены " + i + " вогнутого контура должна смотреть внутрь.");
            }

            // Точка в вырезе — снаружи, точка в основном объёме — внутри.
            Assert.That(RoomGeometryMath.IsPointInsidePolygon(new Vector2(3000, 3000), room.Points), Is.False);
            Assert.That(RoomGeometryMath.IsPointInsidePolygon(new Vector2(1000, 1000), room.Points), Is.True);
            string error;
            Assert.That(RoomGeometryMath.IsSimplePolygon(room.Points, out error), Is.True, error);
        }

        [Test]
        public void PolygonTriangulator_ConcavePolygon_AreaMatchesPolygon()
        {
            var polygon = new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(4000, 0), new Vector2(4000, 2000),
                new Vector2(2000, 2000), new Vector2(2000, 4000), new Vector2(0, 4000)
            };
            List<int> tris = PolygonTriangulator.Triangulate(polygon);

            Assert.That(tris.Count, Is.EqualTo(12)); // 6 вершин → 4 треугольника
            float sum = 0f;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                Vector2 a = polygon[tris[i]];
                Vector2 b = polygon[tris[i + 1]];
                Vector2 c = polygon[tris[i + 2]];
                sum += Mathf.Abs(RoomGeometryMath.Cross(b - a, c - a)) * 0.5f;
            }
            Assert.That(sum, Is.EqualTo(12000000f).Within(1f));
        }

        [Test]
        public void PolygonTriangulator_WithCollinearVertex_StillCoversArea()
        {
            var polygon = new List<Vector2>
            {
                new Vector2(0, 0), new Vector2(1000, 0), new Vector2(2000, 0), new Vector2(2000, 2000), new Vector2(0, 2000)
            };
            List<int> tris = PolygonTriangulator.Triangulate(polygon);
            float sum = 0f;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                Vector2 a = polygon[tris[i]];
                Vector2 b = polygon[tris[i + 1]];
                Vector2 c = polygon[tris[i + 2]];
                sum += Mathf.Abs(RoomGeometryMath.Cross(b - a, c - a)) * 0.5f;
            }
            Assert.That(sum, Is.EqualTo(4000000f).Within(1f));
        }

        [Test]
        public void SelfIntersectingPolygon_IsRejected()
        {
            RoomGeometryData room = Room(0, 0, 3000, 3000, 3000, 0, 0, 3000); // «бабочка»
            string error;
            Assert.That(RoomGeometryMath.IsSimplePolygon(room.Points, out error), Is.False);
            Assert.That(error, Is.Not.Null.And.Not.Empty);

            RoomValidationResult result = RoomGeometryMath.Validate(room);
            Assert.That(result.GeometryValid, Is.False);
            Assert.That(result.Errors.Count, Is.GreaterThan(0));
        }

        [Test]
        public void CollinearTriangle_HasZeroArea_AndIsRejected()
        {
            RoomGeometryData room = Room(0, 0, 1000, 0, 2000, 0);
            string error;
            Assert.That(RoomGeometryMath.IsSimplePolygon(room.Points, out error), Is.False);
            Assert.That(RoomGeometryMath.AreaMm2(room), Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void PointsTooClose_AreRejected()
        {
            RoomGeometryData room = Room(0, 0, 5, 0, 1000, 0, 1000, 1000);
            string error;
            Assert.That(RoomGeometryMath.IsSimplePolygon(room.Points, out error), Is.False);
            Assert.That(error, Does.Contain("близко"));
        }

        [Test]
        public void Validate_HeightRules()
        {
            RoomGeometryData room = Room(0, 0, 3000, 0, 3000, 4000, 0, 4000);
            room.HeightMm = 0f;
            RoomValidationResult noHeight = RoomGeometryMath.Validate(room);
            Assert.That(noHeight.GeometryValid, Is.True);
            Assert.That(noHeight.HeightValid, Is.False);
            Assert.That(noHeight.IsReady, Is.False);

            room.HeightMm = 250f; // ниже допустимого минимума
            RoomValidationResult tooLow = RoomGeometryMath.Validate(room);
            Assert.That(tooLow.HeightValid, Is.False);
            Assert.That(tooLow.Errors.Count, Is.GreaterThan(0));

            room.HeightMm = 2700f;
            RoomValidationResult ready = RoomGeometryMath.Validate(room);
            Assert.That(ready.IsReady, Is.True);
            Assert.That(ready.Errors.Count, Is.EqualTo(0));
        }

        [Test]
        public void Validate_LessThanThreePoints_NotReady()
        {
            RoomGeometryData room = Room(0, 0, 3000, 0);
            room.HeightMm = 2700f;
            RoomValidationResult result = RoomGeometryMath.Validate(room);
            Assert.That(result.GeometryValid, Is.False);
            Assert.That(result.IsReady, Is.False);
        }

        [Test]
        public void SegmentDistances_AreCorrect()
        {
            Vector2 closest;
            Assert.That(RoomGeometryMath.PointToSegmentDistance(new Vector2(50, 30), new Vector2(0, 0), new Vector2(100, 0), out closest),
                Is.EqualTo(30f).Within(0.001f));
            Assert.That(closest.x, Is.EqualTo(50f).Within(0.001f));

            Assert.That(RoomGeometryMath.SegmentToSegmentDistance(new Vector2(0, 0), new Vector2(100, 0), new Vector2(0, 50), new Vector2(100, 50)),
                Is.EqualTo(50f).Within(0.001f));
            Assert.That(RoomGeometryMath.SegmentsIntersect(new Vector2(0, 0), new Vector2(10, 10), new Vector2(0, 10), new Vector2(10, 0)), Is.True);
            Assert.That(RoomGeometryMath.SegmentsIntersect(new Vector2(0, 0), new Vector2(10, 0), new Vector2(0, 1), new Vector2(10, 1)), Is.False);
        }
    }
}
