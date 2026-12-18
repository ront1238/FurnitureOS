using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace FurnitureOS.Tests
{
    /// <summary>
    /// Проверки iOS/ARKit-конфигурации проекта (без запуска на устройстве):
    /// настройки ARKit, Player Settings iOS и наличие ARBackgroundRendererFeature в URP-рендерерах.
    /// </summary>
    public class IOSConfigurationTests
    {
        private const string ARKitSettingsPath = "Assets/XR/Settings/ARKitSettings.asset";
        private const string MobileRendererPath = "Assets/FurnitureOS/Settings/URP/Mobile_Renderer.asset";
        private const string PcRendererPath = "Assets/FurnitureOS/Settings/URP/PC_Renderer.asset";
        private const string MobileRpAssetPath = "Assets/FurnitureOS/Settings/URP/Mobile_RPAsset.asset";
        private const string RuntimeAsmdefPath = "Assets/FurnitureOS/Scripts/FurnitureOS.Runtime.asmdef";

        [Test]
        public void ARKitSettings_AreOptional_WithFaceTrackingDisabled()
        {
            var settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ARKitSettingsPath);
            Assert.That(settings, Is.Not.Null, "Не найден ARKitSettings.asset");

            var so = new SerializedObject(settings);
            // Requirement: Required = 0, Optional = 1. Приложение работает и без AR (ручной режим).
            Assert.That(so.FindProperty("m_Requirement").intValue, Is.EqualTo(1));
            // Face Tracking выключен: приложению не нужен, Apple отклоняет лишние face-tracking символы.
            Assert.That(so.FindProperty("m_FaceTracking").boolValue, Is.False);
        }

        [Test]
        public void IOSPlayerSettings_ConfiguredForARKit()
        {
            Assert.That(string.IsNullOrWhiteSpace(PlayerSettings.iOS.cameraUsageDescription), Is.False,
                "Не задан NSCameraUsageDescription (Camera Usage Description)");
            StringAssert.Contains("AR", PlayerSettings.iOS.cameraUsageDescription);
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS),
                Is.EqualTo("com.furnitureos.scanner"));
            Assert.That(PlayerSettings.GetScriptingBackend(NamedBuildTarget.iOS),
                Is.EqualTo(ScriptingImplementation.IL2CPP));
            Assert.That(PlayerSettings.GetArchitecture(NamedBuildTarget.iOS), Is.EqualTo(1), "Ожидается ARM64");

            var minVersion = System.Version.Parse(PlayerSettings.iOS.targetOSVersionString);
            Assert.That(minVersion, Is.GreaterThanOrEqualTo(new System.Version(11, 0)),
                "ARKit требует минимальную версию iOS 11.0 или выше");
        }

        [Test]
        public void MobileRenderer_HasARBackgroundRendererFeature()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableObject>(MobileRendererPath);
            Assert.That(renderer, Is.Not.Null, "Не найден Mobile_Renderer.asset");
            Assert.That(HasArBackgroundFeature(renderer), Is.True,
                "В Mobile_Renderer отсутствует ARBackgroundRendererFeature: изображение камеры AR не будет рисоваться на iPhone/Android (URP)");
        }

        [Test]
        public void PcRenderer_HasARBackgroundRendererFeature()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableObject>(PcRendererPath);
            Assert.That(renderer, Is.Not.Null, "Не найден PC_Renderer.asset");
            Assert.That(HasArBackgroundFeature(renderer), Is.True,
                "В PC_Renderer отсутствует ARBackgroundRendererFeature (редактор/Windows, URP)");
        }

        [Test]
        public void MobileRpAsset_UsesMobileRendererWithARBackgroundFeature()
        {
            var rpAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(MobileRpAssetPath);
            Assert.That(rpAsset, Is.Not.Null, "Не найден Mobile_RPAsset.asset");

            var so = new SerializedObject(rpAsset);
            var rendererList = so.FindProperty("m_RendererDataList");
            Assert.That(rendererList, Is.Not.Null);
            Assert.That(rendererList.arraySize, Is.GreaterThan(0));
            var renderer = rendererList.GetArrayElementAtIndex(0).objectReferenceValue;
            Assert.That(renderer, Is.Not.Null, "У Mobile_RPAsset не назначен рендерер");
            Assert.That(HasArBackgroundFeature(renderer), Is.True,
                "Рендерер из Mobile_RPAsset (уровень качества Mobile для iOS) не содержит ARBackgroundRendererFeature");
        }

        [Test]
        public void RuntimeAssembly_DoesNotReferenceArCore()
        {
            string path = Path.Combine(Application.dataPath, "FurnitureOS", "Scripts", "FurnitureOS.Runtime.asmdef");
            Assert.That(File.Exists(path), Is.True);
            string json = File.ReadAllText(path);
            StringAssert.DoesNotContain("Unity.XR.ARCore", json,
                "Runtime-сборка не должна зависеть от ARCore (Android-only); ARCore остаётся только в Editor-настройке XR");
        }

        private static bool HasArBackgroundFeature(Object rendererData)
        {
            return AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(rendererData))
                .OfType<ARBackgroundRendererFeature>()
                .Any();
        }
    }
}
