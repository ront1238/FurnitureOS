using NUnit.Framework;
using UnityEngine;
using FurnitureOS.AR;

namespace FurnitureOS.Tests
{
    public class ArRoomAlignerTests
    {
        [Test]
        public void WithoutOrigin_HasNoOrigin()
        {
            var aligner = new ArRoomAligner();
            Assert.That(aligner.HasOrigin, Is.False);
        }

        [Test]
        public void ToRoomMm_TranslatesAndScalesToMillimeters_WithFloorAtZero()
        {
            var aligner = new ArRoomAligner();
            aligner.SetOrigin(new Vector3(1f, 0.5f, 2f));
            Assert.That(aligner.HasOrigin, Is.True);

            // Первая снятая точка всегда попадает в начало координат помещения (0, 0).
            Vector3 originRoom = aligner.ToRoomMm(new Vector3(1f, 0.5f, 2f));
            Assert.That(originRoom.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(originRoom.y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(originRoom.z, Is.EqualTo(0f).Within(0.001f));

            // Точка правее на 2.5 м и ближе на 1 м по Z (ось Z направлена от камеры в AR-пространстве).
            Vector3 room = aligner.ToRoomMm(new Vector3(3.5f, 0.1f, 1f));
            Assert.That(room.x, Is.EqualTo(2500f).Within(0.01f));
            Assert.That(room.y, Is.EqualTo(0f).Within(0.001f));
            Assert.That(room.z, Is.EqualTo(-1000f).Within(0.01f));
        }

        [Test]
        public void ToWorldMeters_IsInverseOfToRoomMm()
        {
            var aligner = new ArRoomAligner();
            aligner.SetOrigin(new Vector3(-0.7f, 0.25f, 1.3f));
            var roomPoint = new Vector3(1234f, 0f, -567f);

            Vector3 world = aligner.ToWorldMeters(roomPoint);
            Vector3 back = aligner.ToRoomMm(world);

            Assert.That(Vector3.Distance(back, roomPoint), Is.LessThan(0.01f));
            Assert.That(world.y, Is.EqualTo(0.25f).Within(0.0001f));
        }

        [Test]
        public void Reset_ClearsOrigin()
        {
            var aligner = new ArRoomAligner();
            aligner.SetOrigin(new Vector3(1f, 0f, 1f));
            aligner.Reset();
            Assert.That(aligner.HasOrigin, Is.False);
            Assert.That(aligner.OriginWorldMeters, Is.EqualTo(Vector3.zero));
        }
    }
}
