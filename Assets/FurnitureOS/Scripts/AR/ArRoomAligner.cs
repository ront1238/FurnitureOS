using UnityEngine;

namespace FurnitureOS.AR
{
    /// <summary>
    /// Преобразование координат AR-сессии (метры, начало координат выбирает ARCore/ARKit)
    /// в систему координат помещения (миллиметры, пол на Y = 0).
    /// Начало координат помещения задаётся первым снятым AR-углом.
    /// </summary>
    public class ArRoomAligner
    {
        public bool HasOrigin { get; private set; }

        /// <summary>Позиция начала координат помещения в мировых координатах AR (метры).</summary>
        public Vector3 OriginWorldMeters { get; private set; }

        public void SetOrigin(Vector3 worldHitMeters)
        {
            OriginWorldMeters = worldHitMeters;
            HasOrigin = true;
        }

        public void Reset()
        {
            HasOrigin = false;
            OriginWorldMeters = Vector3.zero;
        }

        /// <summary>Мировая точка AR (метры) → координаты помещения (мм, Y = 0 — пол).</summary>
        public Vector3 ToRoomMm(Vector3 worldMeters)
        {
            return new Vector3(
                (worldMeters.x - OriginWorldMeters.x) * 1000f,
                0f,
                (worldMeters.z - OriginWorldMeters.z) * 1000f);
        }

        /// <summary>Координаты помещения (мм) → мировая точка AR на уровне пола (метры).</summary>
        public Vector3 ToWorldMeters(Vector3 roomMm)
        {
            return new Vector3(
                OriginWorldMeters.x + roomMm.x * 0.001f,
                OriginWorldMeters.y,
                OriginWorldMeters.z + roomMm.z * 0.001f);
        }
    }
}
