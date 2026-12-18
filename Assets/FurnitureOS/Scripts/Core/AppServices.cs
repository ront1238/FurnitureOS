using UnityEngine;
using FurnitureOS.AR;
using FurnitureOS.Export;
using FurnitureOS.Geometry;
using FurnitureOS.Objects;
using FurnitureOS.Projects;
using FurnitureOS.Scanning;
using FurnitureOS.Storage;
using FurnitureOS.UI;

namespace FurnitureOS.Core
{
    /// <summary>Контейнер сервисов приложения. Создаётся один раз в AppBootstrap.</summary>
    public class AppServices
    {
        public AppSettings Settings;
        public ProjectRepository Repository;
        public ObjectCatalog Catalog;
        public ObjectManager Objects;
        public ProjectManager Projects;
        public ProjectExportService Export;
        public PhotoManager Photos;
        public RoomBuilder RoomBuilder;
        public RoomScanService Scan;
        public RoomRelocalizationService Relocalization;
        public ARScanner Ar;
        public UIManager Ui;
        public MaterialFactory Materials;
    }
}
