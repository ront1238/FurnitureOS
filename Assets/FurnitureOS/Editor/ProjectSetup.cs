using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.ARKit;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;
using FurnitureOS.Core;
using FurnitureOS.Objects;

namespace FurnitureOS.EditorTools
{
    /// <summary>
    /// Автоматическая настройка проекта FurnitureOS: PlayerSettings, XR Plug-in Management
    /// (ARCore для Android, ARKit для iOS), каталог объектов, материалы, префаб плоскости AR,
    /// сцена Main и сборка APK / Windows-версии. Вызывается из меню или в batchmode через -executeMethod.
    /// </summary>
    public static class ProjectSetup
    {
        private const string Root = "Assets/FurnitureOS";
        private const string ScenePath = Root + "/Scenes/Main.unity";
        private const string CatalogPath = Root + "/ScriptableObjects/ObjectCatalog.asset";
        private const string MaterialsDir = Root + "/Materials";
        private const string PrefabsDir = Root + "/Prefabs";
        private const string ArPlanePrefabPath = PrefabsDir + "/ARPlaneVisualizer.prefab";
        private const string RoomLitMatPath = MaterialsDir + "/RoomLit.mat";
        private const string UnlitMatPath = MaterialsDir + "/UnlitColor.mat";
        private const string ArPlaneMatPath = MaterialsDir + "/ARPlane.mat";
        private const string MobileRendererPath = Root + "/Settings/URP/Mobile_Renderer.asset";
        private const string PcRendererPath = Root + "/Settings/URP/PC_Renderer.asset";

        private const string AndroidPackage = "com.furnitureos.scanner";
        private const string IosBundleId = "com.furnitureos.scanner";
        private const string WindowsBundleId = "com.furnitureos.scanner";

        [MenuItem("FurnitureOS/Настроить проект (сцена, ассеты, XR)")]
        public static void SetupAll()
        {
            try
            {
                EnsureFolders();
                // Сначала XR и ассеты (эти шаги могут перечитывать ProjectSettings с диска),
                // и только потом — настройки игрока, чтобы они не были сброшены.
                ConfigureXr();
                ObjectCatalog catalog = EnsureCatalog();
                Material roomLit = EnsureRoomLitMaterial();
                Material unlit = EnsureUnlitMaterial();
                Material arPlane = EnsureArPlaneMaterial();
                GameObject planePrefab = EnsureArPlanePrefab(arPlane);
                EnsureArBackgroundRendererFeatures();
                EnsureScene(catalog, roomLit, unlit, planePrefab);
                ConfigurePlayerSettings();
                AssetDatabase.SaveAssets();

                var rp = GraphicsSettings.defaultRenderPipeline;
                Debug.Log("FurnitureOS setup complete. Render pipeline: " + (rp != null ? rp.GetType().Name + " / " + rp.name : "NULL"));
            }
            catch (Exception e)
            {
                Debug.LogError("FurnitureOS setup FAILED: " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        // ---------- Папки и настройки игрока ----------

        private static void EnsureFolders()
        {
            Directory.CreateDirectory(Root + "/Scenes");
            Directory.CreateDirectory(Root + "/Prefabs");
            Directory.CreateDirectory(Root + "/Materials");
            Directory.CreateDirectory(Root + "/ScriptableObjects");
            AssetDatabase.Refresh();
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "FurnitureOS";
            PlayerSettings.productName = "FurnitureOS Scanner";
            PlayerSettings.bundleVersion = "0.1.0";

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidPackage);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, IosBundleId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, WindowsBundleId);

            // Портретная ориентация: управление одной рукой.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;

            // Android: минимальная версия API 25 (требование Unity 6.3 и ARCore).
            // 64-битная архитектура ARM64 требует бэкенда IL2CPP (Mono в Unity 6.3 не собирает ARM64).
            // Порядок важен: сначала backend, затем архитектуры и SDK.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(NamedBuildTarget.iOS, 1); // ARM64 (единственная архитектура для iPhone)
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            // ARKit требует минимум iOS 11.0; 15.0 — актуальный минимум для iPhone 11 и новее.
            PlayerSettings.iOS.targetOSVersionString = "15.0";

            // iOS: доступ к камере для ARKit и фото объектов (NSCameraUsageDescription).
            PlayerSettings.iOS.cameraUsageDescription =
                "Камера используется для AR-сканирования помещения и фотографирования объектов коммуникаций.";
        }

        // ---------- XR Plug-in Management ----------

        private static void ConfigureXr()
        {
            // XRGeneralSettingsPerBuildTarget.GetOrCreate() — внутренний API, который использует сам редактор.
            XRGeneralSettingsPerBuildTarget perTarget = null;
            MethodInfo getOrCreate = typeof(XRGeneralSettingsPerBuildTarget).GetMethod("GetOrCreate",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (getOrCreate != null)
            {
                perTarget = getOrCreate.Invoke(null, null) as XRGeneralSettingsPerBuildTarget;
            }
            if (perTarget == null)
            {
                EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out perTarget);
            }
            if (perTarget == null)
            {
                Debug.LogError("XR setup: не удалось создать XRGeneralSettingsPerBuildTarget.");
                return;
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);

            ConfigureLoader(perTarget, BuildTargetGroup.Android, "UnityEngine.XR.ARCore.ARCoreLoader");
            ConfigureLoader(perTarget, BuildTargetGroup.iOS, "UnityEngine.XR.ARKit.ARKitLoader");

            EditorUtility.SetDirty(perTarget);
            AssetDatabase.SaveAssets();

            // ARCore делаем необязательным: приложение устанавливается и на устройства без ARCore,
            // где автоматически используется ручной режим построения помещения.
            try
            {
                ARCoreSettings arcore = ARCoreSettings.GetOrCreateSettings();
                if (arcore != null)
                {
                    arcore.requirement = ARCoreSettings.Requirement.Optional;
                    arcore.depth = ARCoreSettings.Requirement.Optional;
                    EditorUtility.SetDirty(arcore);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("ARCore settings: " + e.Message);
            }

            // iOS/ARKit: приложение работает и без AR (ручной режим), поэтому ARKit — необязателен
            // (как и ARCore Optional). Face Tracking выключен: приложению он не нужен, а Apple
            // отклоняет сборки с символами face tracking без соответствующего назначения.
            try
            {
                ARKitSettings arkit = ARKitSettings.GetOrCreateSettings();
                if (arkit != null)
                {
                    arkit.requirement = ARKitSettings.Requirement.Optional;
                    arkit.faceTracking = false;
                    ARKitSettings.currentSettings = arkit;
                    EditorUtility.SetDirty(arkit);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("ARKit settings: " + e.Message);
            }
        }

        private static void ConfigureLoader(XRGeneralSettingsPerBuildTarget perTarget, BuildTargetGroup group, string loaderType)
        {
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

            XRGeneralSettings settings = perTarget.SettingsForBuildTarget(group);
            XRManagerSettings manager = perTarget.ManagerSettingsForBuildTarget(group);
            if (settings == null || manager == null)
            {
                Debug.LogError("XR setup: не удалось создать настройки для " + group);
                return;
            }
            settings.InitManagerOnStart = true;
            if (!XRPackageMetadataStore.IsLoaderAssigned(loaderType, group))
            {
                if (!XRPackageMetadataStore.AssignLoader(manager, loaderType, group))
                {
                    Debug.LogError("XR setup: не удалось назначить loader " + loaderType + " для " + group);
                }
            }
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(manager);
        }

        // ---------- Ассеты ----------

        private static ObjectCatalog EnsureCatalog()
        {
            ObjectCatalog catalog = AssetDatabase.LoadAssetAtPath<ObjectCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ObjectCatalog.CreateDefault();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            else
            {
                catalog.Entries = ObjectCatalogDefaults.CreateEntries();
                EditorUtility.SetDirty(catalog);
            }
            return catalog;
        }

        private static Material LoadOrCreateMaterial(string path, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null) throw new Exception("Шейдер не найден: " + shaderName);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }
            return material;
        }

        private static Material EnsureRoomLitMaterial()
        {
            Material m = LoadOrCreateMaterial(RoomLitMatPath, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.08f);
            m.SetFloat("_Cull", 0f); // двусторонний: стены видны снаружи и изнутри
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material EnsureUnlitMaterial()
        {
            Material m = LoadOrCreateMaterial(UnlitMatPath, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material EnsureArPlaneMaterial()
        {
            Material m = LoadOrCreateMaterial(ArPlaneMatPath, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", new Color(0.16f, 0.80f, 0.72f, 0.32f));
            m.SetFloat("_Surface", 1f); // Transparent
            m.SetFloat("_Blend", 0f);   // Alpha
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static GameObject EnsureArPlanePrefab(Material arPlaneMaterial)
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(ArPlanePrefabPath);
            if (existing != null) return existing;

            var go = new GameObject("ARPlaneVisualizer");
            go.AddComponent<ARPlane>();
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = arPlaneMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.AddComponent<ARPlaneMeshVisualizer>();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, ArPlanePrefabPath, out bool success);
            UnityEngine.Object.DestroyImmediate(go);
            if (!success || prefab == null) throw new Exception("Не удалось сохранить префаб плоскости AR.");
            return prefab;
        }

        /// <summary>
        /// ARCameraBackground в URP (7.0+) рисует камеру только при наличии ARBackgroundRendererFeature
        /// в ScriptableRendererData. Без него на устройстве вместо изображения камеры остаётся
        /// чёрный/пустой фон (в том числе на iPhone 11). Добавляем feature во все рендереры URP проекта:
        /// Mobile_Renderer (уровень качества Mobile — Android и iPhone) и PC_Renderer (редактор/Windows).
        /// </summary>
        private static void EnsureArBackgroundRendererFeatures()
        {
            EnsureArBackgroundRendererFeature(MobileRendererPath);
            EnsureArBackgroundRendererFeature(PcRendererPath);
        }

        private static void EnsureArBackgroundRendererFeature(string rendererAssetPath)
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<ScriptableObject>(rendererAssetPath);
            if (rendererData == null)
            {
                Debug.LogWarning("URP setup: рендерер не найден: " + rendererAssetPath +
                                 ". Добавьте ARBackgroundRendererFeature вручную (Project Settings → XR Plug-in Management → Project Validation).");
                return;
            }

            var serialized = new SerializedObject(rendererData);
            SerializedProperty features = serialized.FindProperty("m_RendererFeatures");
            if (features == null || !features.isArray)
            {
                Debug.LogWarning("URP setup: не найдено свойство m_RendererFeatures в " + rendererAssetPath);
                return;
            }
            for (int i = 0; i < features.arraySize; i++)
            {
                if (features.GetArrayElementAtIndex(i).objectReferenceValue is ARBackgroundRendererFeature) return; // уже добавлено
            }

            var feature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
            feature.name = "ARBackgroundRendererFeature";
            AssetDatabase.AddObjectToAsset(feature, rendererData);

            serialized.Update();
            features = serialized.FindProperty("m_RendererFeatures");
            int index = features.arraySize;
            features.arraySize = index + 1;
            features.GetArrayElementAtIndex(index).objectReferenceValue = feature;

            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
            SerializedProperty map = serialized.FindProperty("m_RendererFeatureMap");
            if (map != null && map.isArray)
            {
                if (map.arraySize != features.arraySize) map.arraySize = features.arraySize;
                if (index < map.arraySize) map.GetArrayElementAtIndex(index).longValue = localId;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rendererData);
            AssetDatabase.SaveAssets();
            Debug.Log("URP setup: ARBackgroundRendererFeature добавлен в " + rendererAssetPath);
        }

        private static void EnsureScene(ObjectCatalog catalog, Material roomLit, Material unlit, GameObject planePrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("AppBootstrap");
            var bootstrap = go.AddComponent<AppBootstrap>();
            var so = new SerializedObject(bootstrap);
            SetObjectReference(so, "catalog", catalog);
            SetObjectReference(so, "roomBaseMaterial", roomLit);
            SetObjectReference(so, "unlitBaseMaterial", unlit);
            SetObjectReference(so, "arPlanePrefab", planePrefab);
            so.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void SetObjectReference(SerializedObject so, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null) throw new Exception("Поле не найдено в AppBootstrap: " + propertyName);
            property.objectReferenceValue = value;
        }

        // ---------- Сборка ----------

        [MenuItem("FurnitureOS/Собрать Android APK")]
        public static void BuildAndroid()
        {
            Build(BuildTarget.Android, "Builds/Android/FurnitureOS-Scanner.apk");
        }

        [MenuItem("FurnitureOS/Собрать iOS (Xcode-проект)")]
        public static void BuildIos()
        {
            // На Windows/macOS с установленным модулем iOS Build Support Unity экспортирует
            // Xcode-проект в папку Builds/iOS; финальная сборка .ipa и подпись — в Xcode на macOS.
            Build(BuildTarget.iOS, "Builds/iOS");
        }

        [MenuItem("FurnitureOS/Собрать Windows-версию (для проверки)")]
        public static void BuildWindows()
        {
            Build(BuildTarget.StandaloneWindows64, "Builds/Windows/FurnitureOS-Scanner.exe");
        }

        private static BuildTargetGroup GroupFor(BuildTarget target)
        {
            if (target == BuildTarget.Android) return BuildTargetGroup.Android;
            if (target == BuildTarget.iOS) return BuildTargetGroup.iOS;
            return BuildTargetGroup.Standalone;
        }

        private static NamedBuildTarget NamedTargetFor(BuildTarget target)
        {
            if (target == BuildTarget.Android) return NamedBuildTarget.Android;
            if (target == BuildTarget.iOS) return NamedBuildTarget.iOS;
            return NamedBuildTarget.Standalone;
        }

        private static string ModuleNameFor(BuildTarget target)
        {
            if (target == BuildTarget.Android) return "Android Build Support";
            if (target == BuildTarget.iOS) return "iOS Build Support";
            return "Windows Build Support (Mono/IL2CPP)";
        }

        private static void Build(BuildTarget target, string outputPath)
        {
            try
            {
                BuildTargetGroup group = GroupFor(target);
                // Проверяем наличие модуля сборки заранее, чтобы выдать понятную ошибку
                // (например, iOS Build Support не установлен на этой машине).
                if (!BuildPipeline.IsBuildTargetSupported(group, target))
                {
                    throw new Exception("Модуль сборки «" + ModuleNameFor(target) + "» не установлен в Unity Editor. " +
                                        "Установите его через Unity Hub (Installs → Add modules) и повторите сборку.");
                }

                // Сначала переключаем платформу: в Unity 6 часть PlayerSettings хранится
                // отдельно для каждой платформы, поэтому настройки применяем уже после переключения.
                if (EditorUserBuildSettings.activeBuildTarget != target)
                {
                    if (!EditorUserBuildSettings.SwitchActiveBuildTarget(group, target))
                    {
                        throw new Exception("Не удалось переключиться на платформу " + target +
                                            ". Проверьте, установлен ли модуль сборки (" + ModuleNameFor(target) + ").");
                    }
                }

                SetupAll();

                string targetConfig = target == BuildTarget.Android
                    ? "arch=" + PlayerSettings.Android.targetArchitectures
                    : target == BuildTarget.iOS
                        ? "minIos=" + PlayerSettings.iOS.targetOSVersionString
                        : "n/a";
                Debug.Log("FurnitureOS build config: target=" + target + " " + targetConfig +
                          " backend=" + PlayerSettings.GetScriptingBackend(NamedTargetFor(target)) +
                          " xr=" + (target == BuildTarget.Android ? "ARCore" : target == BuildTarget.iOS ? "ARKit" : "n/a"));

                // Для Android/Windows outputPath — файл, для iOS — папка экспортируемого Xcode-проекта.
                string directory = target == BuildTarget.iOS ? outputPath : Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = outputPath,
                    target = target,
                    options = BuildOptions.None
                };
                BuildReport report = BuildPipeline.BuildPlayer(options);
                BuildSummary summary = report.summary;
                Debug.Log("FurnitureOS BUILD " + target + ": " + summary.result +
                          " | errors=" + summary.totalErrors + " | size=" + summary.totalSize +
                          " | time=" + summary.totalTime + " | output=" + Path.GetFullPath(outputPath));

                if (summary.result != BuildResult.Succeeded)
                {
                    if (Application.isBatchMode) EditorApplication.Exit(1);
                    return;
                }
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("FurnitureOS BUILD FAILED (" + target + "): " + e);
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }
    }
}
