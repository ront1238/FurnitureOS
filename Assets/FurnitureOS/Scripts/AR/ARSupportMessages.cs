using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace FurnitureOS.AR
{
    /// <summary>
    /// Тексты состояния поддержки AR с учётом платформы: на Android используется ARCore
    /// («Google Play Services for AR»), на iOS — ARKit. Вынесено отдельно, чтобы сообщения
    /// не содержали упоминаний чужой платформы и проверялись EditMode-тестами.
    /// </summary>
    public static class ARSupportMessages
    {
        public const string Checking = "Проверка поддержки AR…";
        public const string Supported = "AR-сканирование доступно на этом устройстве.";
        public const string Unsupported = "AR-сканирование недоступно на этом устройстве. Используйте ручной режим построения.";
        public const string NeedsInstallAndroid = "Для AR требуется установить «Google Play Services for AR» (ARCore). Используйте ручной режим.";
        public const string NeedsInstallIos = "Для AR требуется системный компонент ARKit (обновите iOS). Используйте ручной режим.";
        public const string NeedsInstallOther = "Для AR требуется установить системный компонент AR. Используйте ручной режим.";
        public const string UnsupportedIos = "AR-сканирование недоступно: требуется iPhone или iPad с поддержкой ARKit и разрешение на камеру в настройках iOS. Используйте ручной режим.";
        public const string RuntimeUnavailable = "AR-сессия недоступна на этом устройстве. Открыт ручной режим.";
        public const string RuntimeUnavailableIos = "AR-сессия недоступна. Проверьте разрешение на камеру в настройках iOS. Открыт ручной режим.";
        public const string RequestingCameraPermission = "Запрос доступа к камере…";
        public const string CameraDeniedIos = "Нет доступа к камере. Разрешите использование камеры в настройках iOS (Конфиденциальность и безопасность → Камера) или используйте ручной режим.";

        /// <summary>Сообщение для результата ARSession.CheckAvailability / ARSession.state.</summary>
        public static string ForAvailability(ARSessionState state, RuntimePlatform platform)
        {
            switch (state)
            {
                case ARSessionState.Ready:
                    return Supported;
                case ARSessionState.NeedsInstall:
                    if (platform == RuntimePlatform.Android) return NeedsInstallAndroid;
                    if (platform == RuntimePlatform.IPhonePlayer) return NeedsInstallIos;
                    return NeedsInstallOther;
                default:
                    if (platform == RuntimePlatform.IPhonePlayer) return UnsupportedIos;
                    return Unsupported;
            }
        }

        /// <summary>Сообщение при runtime-отказе AR-сессии (Update: Unsupported/None).</summary>
        public static string ForRuntimeFailure(RuntimePlatform platform)
        {
            return platform == RuntimePlatform.IPhonePlayer ? RuntimeUnavailableIos : RuntimeUnavailable;
        }
    }
}
