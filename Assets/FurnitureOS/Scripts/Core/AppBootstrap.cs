using UnityEngine;
using FurnitureOS.AR;
using FurnitureOS.Export;
using FurnitureOS.Objects;
using FurnitureOS.Scanning;
using FurnitureOS.Storage;
using FurnitureOS.UI;

namespace FurnitureOS.Core
{
    /// <summary>
    /// Точка входа приложения. Находится в сцене Main и содержит ссылки на ассеты
    /// (каталог объектов, базовые материалы, префаб плоскости AR). Создаёт сервисы и UI.
    /// </summary>
    public class AppBootstrap : MonoBehaviour
    {
        [Header("Ассеты FurnitureOS (назначаются скриптом настройки проекта)")]
        [SerializeField] private ObjectCatalog catalog;
        [SerializeField] private Material roomBaseMaterial;
        [SerializeField] private Material unlitBaseMaterial;
        [SerializeField] private GameObject arPlanePrefab;

        public static AppBootstrap Instance { get; private set; }
        public AppServices Context { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            Application.targetFrameRate = 60;

            var settings = new AppSettings();
            settings.Load();

            var repository = new ProjectRepository();
            ObjectCatalog effectiveCatalog = catalog != null ? catalog : ObjectCatalog.CreateDefault();

            var context = new AppServices
            {
                Settings = settings,
                Repository = repository,
                Catalog = effectiveCatalog,
                Objects = new ObjectManager(effectiveCatalog),
                Export = new ProjectExportService(repository),
                Photos = new PhotoManager(repository),
                Materials = new MaterialFactory(roomBaseMaterial, unlitBaseMaterial)
            };
            context.Projects = new FurnitureOS.Projects.ProjectManager(repository, context.Objects);
            context.RoomBuilder = context.Projects.RoomBuilder;
            context.Ar = new GameObject("ARScanner").AddComponent<ARScanner>();
            context.Ar.transform.SetParent(transform, false);
            context.Scan = new RoomScanService(context);
            context.Ui = new GameObject("UIManager").AddComponent<UIManager>();
            context.Ui.transform.SetParent(transform, false);

            // ARScanner начинает проверку доступности AR, UIManager строит интерфейс.
            context.Ar.Initialize(context, arPlanePrefab, unlitBaseMaterial);
            context.Ui.Initialize(context);

            Context = context;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && Context != null && Context.Projects != null && Context.Projects.HasOpenProject)
            {
                Context.Projects.SaveQuietly();
            }
        }

        private void OnApplicationQuit()
        {
            if (Context != null && Context.Projects != null && Context.Projects.HasOpenProject)
            {
                Context.Projects.SaveQuietly();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                if (Context != null)
                {
                    if (Context.Projects != null && Context.Projects.HasOpenProject) Context.Projects.SaveQuietly();
                    if (Context.Materials != null) Context.Materials.Dispose();
                }
                Instance = null;
            }
        }
    }
}
