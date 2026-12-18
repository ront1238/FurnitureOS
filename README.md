# FurnitureOS Scanner — мобильный сканер помещения (MVP)

Первая рабочая версия приложения для обмера помещений перед проектированием кухонь и корпусной мебели.
Unity **6.3 LTS (6000.3.29f1)**, URP, AR Foundation 6.3.5 (ARCore для Android, ARKit для iOS), Unity Input System, Newtonsoft JSON.

Приложение работает **полностью локально**, без интернета, платных SDK и облачных сервисов. Все линейные размеры внутри хранятся в **миллиметрах**.

---

## 1. Быстрый старт

1. Откройте папку проекта `D:\Scanner` в Unity Hub (редактор 6000.3.29f1).
2. Откройте сцену `Assets/FurnitureOS/Scenes/Main.unity`.
3. Нажмите **Play** (в редакторе AR недоступен — приложение автоматически работает в ручном режиме).

Пункты меню **FurnitureOS** в редакторе:

- `FurnitureOS → Настроить проект (сцена, ассеты, XR)` — пересоздаёт каталог объектов, материалы, префаб плоскости AR, сцену `Main` и настройки XR/PlayerSettings.
- `FurnitureOS → Собрать Android APK` — сборка `Builds/Android/FurnitureOS-Scanner.apk`.
- `FurnitureOS → Собрать iOS (Xcode-проект)` — экспорт Xcode-проекта в `Builds/iOS` (нужен модуль **iOS Build Support** в Unity Editor; на Windows без модуля команда выдаёт понятную ошибку).
- `FurnitureOS → Собрать Windows-версию (для проверки)` — сборка `Builds/Windows/FurnitureOS-Scanner.exe` для быстрой проверки интерфейса на ПК.

Сборка из командной строки:

```powershell
$u = "D:\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe"

# Настройка ассетов и сцены
& $u -batchmode -nographics -quit -projectPath "D:\Scanner" `
     -executeMethod FurnitureOS.EditorTools.ProjectSetup.SetupAll -logFile setup.log

# EditMode-тесты (геометрия, привязка, сериализация, хранилище)
& $u -batchmode -nographics -projectPath "D:\Scanner" `
     -runTests -testPlatform EditMode -testResults editmode.xml -logFile tests-editmode.log

# PlayMode-тесты (полный сценарий интерфейса)
& $u -batchmode -nographics -projectPath "D:\Scanner" `
     -runTests -testPlatform PlayMode -testResults playmode.xml -logFile tests-playmode.log

# Android APK (IL2CPP, ARM64)
& $u -batchmode -nographics -quit -projectPath "D:\Scanner" `
     -executeMethod FurnitureOS.EditorTools.ProjectSetup.BuildAndroid -logFile build-android.log

# iOS: экспорт Xcode-проекта в Builds/iOS (только при установленном модуле iOS Build Support)
& $u -batchmode -nographics -quit -projectPath "D:\Scanner" `
     -executeMethod FurnitureOS.EditorTools.ProjectSetup.BuildIos -logFile build-ios.log
```

---

## 2. Требования к окружению для сборки APK

| Компонент | Версия / примечание |
|---|---|
| Unity Editor | 6000.3.29f1, модуль **Android Build Support** |
| JDK | OpenJDK 17 (встроенный в `AndroidPlayer/OpenJDK`) |
| Android SDK | Platform Android 36, Build-Tools 36.0.0, Platform-Tools 37.0.1, Command-line Tools 21.0 (`cmdline-tools/latest/bin/sdkmanager.bat`) |
| Android NDK | r27c (`AndroidPlayer/NDK`) — нужен для IL2CPP |
| Gradle | встроенный в Unity (`AndroidPlayer/Tools/gradle`, 9.3.1) |
| Минимальная версия Android | API 25 (Android 7.1), target — автоматически (36) |
| Архитектура | ARM64, scripting backend **IL2CPP** |

Почему IL2CPP: в Unity 6.3 Mono-бэкенд на Android не собирает ARM64, а 64-битная архитектура обязательна для современных устройств и Google Play.

**XR Plug-in Management** настраивается скриптом `ProjectSetup.ConfigureXr()` отдельно для каждой платформы:

- Android → `ARCoreLoader`, ARCore Requirement = **Optional** (приложение устанавливается и на устройства без ARCore, автоматически включается ручной режим);
- iOS → `ARKitLoader`, ARKit Requirement = **Optional** (приложение работает и без ARKit — в ручном режиме), Face Tracking = **выключен**;
- «Initialize XR on Startup» включено для обеих платформ; `ARCoreLoader` и `ARKitLoader` назначаются только своей платформе.

APK подписан отладочным ключом (debug keystore) — этого достаточно для установки и тестирования. Для публикации в Google Play создайте release-keystore в `Project Settings → Player → Publishing Settings`.

Проверенный артефакт: `Builds/Android/FurnitureOS-Scanner.apk` — 38,7 МБ, `com.furnitureos.scanner`, versionName `0.1.0`, minSdk 25, targetSdk 36, `native-code: arm64-v8a` (IL2CPP), подпись APK Signature Scheme v2 (Android Debug), в манифесте присутствуют ARCore-метаданные (обязательность ARCore не требуется). Разрешение `INTERNET` добавляется Unity/ARCore по умолчанию; приложение не использует сеть.

### Подготовка iOS-сборки (iPhone 11, ARKit)

Проект настроен на ARKit через AR Foundation 6.3.5: установлены `com.unity.xr.arfoundation`, `com.unity.xr.arcore`, `com.unity.xr.arkit` (6.3.5) и `com.unity.xr.management` (4.6.1). В Player Settings для iOS задаются:

| Параметр | Значение |
|---|---|
| Bundle Identifier | `com.furnitureos.scanner` |
| Target minimum iOS Version | 15.0 (ARKit требует ≥ 11.0) |
| Scripting Backend | IL2CPP, ARM64, Device SDK |
| Camera Usage Description | «Камера используется для AR-сканирования помещения и фотографирования объектов коммуникаций.» (`NSCameraUsageDescription`) |
| Ориентация | Портрет |
| XR Plug-in (iOS) | Apple ARKit (`ARKitLoader`), Requirement = Optional, Face Tracking = выкл. |
| XR Plug-in (Android) | Google ARCore (`ARCoreLoader`), Requirement = Optional |
| URP | `ARBackgroundRendererFeature` добавлен в `Mobile_Renderer` и `PC_Renderer` (без него `ARCameraBackground` не рисует изображение камеры в URP) |
| Capabilities | `iOSAutomaticallyDetectAndAddCapabilities` включено; подпись (Team ID) задаётся разработчиком |

Что нужно для сборки и запуска на iPhone 11:

1. Установить в Unity Hub модуль **iOS Build Support** для редактора 6000.3.29f1 (в текущей установке на Windows его нет — присутствуют только Android и Windows модули).
2. Выполнить `FurnitureOS → Собрать iOS (Xcode-проект)` (или `BuildIos` из командной строки) — будет создана папка `Builds/iOS` с `Unity-iPhone.xcodeproj`.
3. Перенести проект на Mac с **Xcode 26.0 или новее** (требование Apple ARKit XR Plugin 6.3.5), открыть `Unity-iPhone.xcodeproj`, выбрать свою команду разработчика (Signing & Capabilities → Team) и подключённый iPhone 11, собрать и установить приложение.
4. На iPhone 11 (iOS 15.0+) при первом запуске AR-сканирования приложение запрашивает доступ к камере (через Unity `Application.RequestUserAuthorization` ещё до старта ARKit, т. к. ARKit при отказе остаётся в инициализации). При отказе показывается сообщение и открывается ручной режим; после выдачи разрешения в настройках iOS AR-режим снова доступен при возврате в приложение. ARKit поддерживается всеми iPhone 11 (LiDAR не требуется: используются world tracking, плоскости и raycast).

На Windows iOS-плеер собрать нельзя, поэтому Xcode-проект и `.ipa` в этой среде не создавались; проверка ARKit выполняется на физическом iPhone 11.

---

## 3. Структура проекта

```
Assets/FurnitureOS/
  Scripts/
    Core/          AppBootstrap, AppServices, AppSettings, MaterialFactory, ParseUtil
    Projects/      ProjectModels, RoomCoordinateSystem (постоянная система координат, контрольные точки,
                   история преобразований), ProjectManager (автосохранение, статусы, операции)
    AR/            ARScanner (AR Foundation: риг, плоскости, raycast, маркеры), ArRoomAligner,
                   ARSupportMessages (тексты поддержки AR для ARCore/ARKit),
                   RoomRelocalizationService (Session → Room: поворот + перенос, контрольные точки, история)
    Scanning/      RoomScanService (AR-точка → проверка привязки → координаты помещения, маркеры)
    Geometry/      RoomGeometryMath, RoomBuilder, ObjectAttachmentMath, PolygonTriangulator
    Measurements/  MeasurementService (форматирование, проверки, предупреждения)
    Objects/       ObjectCatalog (ScriptableObject), ObjectManager, PhotoManager
    Storage/       ProjectRepository (атомарная запись, резервная копия, фото)
    Export/        ProjectSerializer, ProjectDto, ProjectExportService, ProjectFormatException
    UI/            UIManager, экраны, UiKit/UiTheme/UiSprites/UiIcons, PlanView (2D),
                   RoomSceneView (3D), OrbitCameraController, ObjectEditorPanel, ...
  Editor/          ProjectSetup (настройка проекта, сцена, XR, сборка)
  Prefabs/         ARPlaneVisualizer.prefab
  Materials/       RoomLit.mat, UnlitColor.mat, ARPlane.mat
  Scenes/          Main.unity (единственная сцена, навигация экранов в рантайме)
  ScriptableObjects/ObjectCatalog.asset (14 типов коммуникаций и препятствий)
  Settings/URP/    URP-ассеты из официального шаблона Unity 6 (PC/Mobile)
  Tests/
    EditMode/      55 тестов: геометрия, привязка, сериализация, хранилище, экспорт,
                    тексты поддержки AR для Android (ARCore) и iOS (ARKit)
    PlayMode/      Интеграционный сценарий интерфейса (2 теста)
  Scripts/FurnitureOS.Runtime.asmdef, Editor/FurnitureOS.Editor.asmdef
Assets/XR/         Сгенерированные настройки XR Plug-in Management (ARCore/ARKit)
Builds/Android/    FurnitureOS-Scanner.apk
Builds/Windows/    FurnitureOS-Scanner.exe (для проверки на ПК)
```

Сцена `Main` содержит один объект `AppBootstrap` со ссылками на каталог, материалы и префаб плоскости AR.
`AppBootstrap` создаёт сервисы (`AppServices`), `ARScanner` и `UIManager`; интерфейс строится в коде (uGUI, темы, крупные элементы).

---

## 4. Пользовательский сценарий и экраны

1. **Главная** — «Новый проект», «Мои проекты», «Настройки», переключатель светлой/тёмной темы.
2. **Новый проект** — название (обязательно), высота помещения (необязательно, 500–10 000 мм), комментарий. После создания проект сразу сохраняется и открывается сканирование.
3. **Сканирование помещения**:
   - **AR-режим** (только на устройствах с AR): обнаружение горизонтальных и вертикальных плоскостей (настраивается), AR Raycast по полу, перекрестие, кнопка «Добавить точку» или касание экрана, отмена последней точки, счётчик плоскостей/точек. Каждая AR-точка сохраняется как `ARMeasurement` с `confidence` (0.35–0.9) и `confirmed = false`.
   - **Ручной режим** (всегда доступен и включается автоматически без AR): быстрый прямоугольник (ширина × глубина), добавление точек по координатам X/Z, список точек с источником/достоверностью/статусом подтверждения, подтверждение, редактирование, удаление, 2D-план, периметр/площадь. Некорректные точки (слишком близкие, самопересечение, нулевая площадь) отклоняются с сообщением.
   - **Высота помещения** задаётся/сбрасывается в верхней карточке.
4. **Коммуникации и препятствия** — каталог из 14 типов, список объектов, карточка объекта (тип, размеры, положение, расстояние до ближайшей стены, статусы, комментарий, предупреждения), редактор объекта: название, привязка «К стене»/«Свободно», выбор стены, отступ от угла, высота центра, размеры (для труб — диаметр, длина, вертикальная/горизонтальная), подтверждение размеров, фото с камеры (WebCamTexture), комментарий. Удаление с подтверждением.
5. **Проверка помещения** — 3D-модель (пол, стены, объекты-примитивы, подписи размеров; вращение одним пальцем, двумя — масштаб и сдвиг; мышь в редакторе), 2D-вид сверху (перетаскивание, pinch/колесо/кнопки масштаба), сводка, лист «Проверка» с замечаниями, списком стен/точек/объектов, кнопка «Отметить проверенным» (активна только когда все измерения подтверждены и замечаний нет).
6. **Сохранение и экспорт** — «Сохранить сейчас», экспорт в `.furnitureos.json` (со встроенными фотографиями), список экспортов и импорт (создаёт новый проект, не изменяя существующие; имя получает суффикс «(импорт)»).
7. **Настройки** — тема, параметры обнаружения плоскостей AR (горизонтальные/вертикальные/показывать), статус AR, папка данных, сведения о версии.

Автосохранение выполняется после каждого изменения (атомарная запись + резервная копия `project.json.bak`), а также при сворачивании/закрытии приложения.

---

## 5. Система координат, точность и измерения

- Внутренние единицы — **миллиметры** (`float`), углы и повороты — градусы.
- Система координат помещения: **X** — вправо, **Y** — вверх (пол на Y = 0), **Z** — вглубь.
- Контур пола — упорядоченный список точек (X, Z); обход может быть по или против часовой стрелки (нормали стен вычисляются с учётом ориентации). Поддерживаются невыпуклые помещения (Г-образные кухни).
- **Привязка к стенам**: стена идентифицируется `Id` начальной точки контура, поэтому при перемещении углов привязанные объекты автоматически пересчитываются. Объект у стены хранит: `wallId`, `offsetAlongWallMm` (от начала стены до проекции центра), `elevationMm` (высота центра над полом). Координаты X/Z вычисляются: точка на стене + внутренняя нормаль × глубина/2. Задняя грань объекта касается стены.
- При удалении точки, с которой начиналась стена, объекты с этой стены перепривязываются к ближайшей существующей стене (высота и смещение сохраняются); если стен нет — объект становится свободным.
- «Расстояние от ближайшей стены» и `nearestWallId` вычисляются автоматически (для привязанных — 0).
- **Источник измерения** (`source`): `manualMeasurement`, `arMeasurement`, `aiEstimation` (зарезервировано, ИИ в MVP не используется). Для каждого измерения хранятся `confidence` и `confirmed`.
- Ручной ввод/правка помечают измерение как ручное (`confidence = 1`, `confirmed = true`).
- Статусы проекта: `Draft` (черновик) → `Measured` (геометрия и высота готовы) → `Verified` (пользователь подтвердил все измерения). Любое изменение после `Verified` понижает статус до `Measured`.
- Трубы: вертикальная — если `height >= width` (сечение = диаметр, длина = высота), горизонтальная — если `width > height` (длина = ширина, высота = глубина = диаметр).

### Ограничения AR и честность измерений

- Точность AR-замера зависит от устройства, освещения и покрытия пола; AR-точки всегда предварительные (`confirmed = false`, `confidence < 1`) и не считаются подтверждённым замером, пока пользователь их не подтвердит или не исправит вручную.
- В MVP через AR снимаются **углы пола** (raycast по горизонтальным плоскостям, смотрящим вверх). Вертикальные плоскости обнаруживаются и отображаются, но высота помещения вводится вручную — автоматическая оценка высоты не выдаётся за замер.
- Первая AR-точка нового помещения задаёт начало координат (0, 0) и создаёт постоянную систему координат помещения (`room.coordinateSystem`, единицы — мм, оси X/Y/Z фиксированы). Все стены, пол, потолок и коммуникации хранят координаты в этой системе; координаты могут быть дробными. Каждая точка контура получает контрольную точку (`room.controlPoints`) с уникальным Id и координатами помещения.
- При последующем AR-сканировании помещения с уже существующей геометрией новая AR-сессия не может добавлять измерения, пока не восстановлена привязка: пользователь указывает не менее трёх контрольных точек через AR-луч, сервис `RoomRelocalizationService` проверяет количество точек, вырожденность геометрии, высоту, расстояния между точками и остаточную ошибку и вычисляет жёсткое преобразование Session Coordinates → Room Coordinates (поворот вокруг вертикальной оси Y + перенос, масштаб строго 1:1, без автоматического масштабирования). При неудаче показывается причина и открывается возможность выбрать точки заново или перейти в ручной режим; новые AR-измерения не добавляются. Старые точки, объекты и подтверждённые ручные измерения не изменяются.
- Исходные AR-измерения (координаты сессии в метрах) и история преобразований (включая отклонённые попытки с причиной и метриками) сохраняются в JSON (`relocalizationHistory`, поля `hasRawSessionMeasurement`/`rawSessionX/Y/Z`/`relocalizationId` у точек). Формат остаётся `schemaVersion = 1`; старые проекты без новых полей открываются и мигрируют автоматически без изменения координат.
- AR-сессия не запущена в редакторе Unity и на устройствах без ARCore/ARKit: приложение автоматически открывает ручной режим. Установка «Google Play Services for AR» не требуется (ARCore Requirement = Optional), но без него AR-режим недоступен. На iOS разрешение на камеру запрашивается при запуске AR-сканирования; при отказе AR-режим отключается с сообщением, ручной режим остаётся доступен.
- Окна и двери отображаются как объёмные блоки на стене (без булева вырезания проёмов).
- Фотографии делаются через WebCamTexture (задняя камера), сжимаются до 1280 px по большей стороне (JPEG, качество 80) и хранятся в папке проекта.
- Полноценное построение комнаты по одной обычной фотографии не выполняется.

---

## 6. Формат данных

Локальное хранение:

```
<Application.persistentDataPath>/FurnitureOS/
  Projects/<projectId>/project.json     (резервная копия project.json.bak)
  Projects/<projectId>/photos/<guid>.jpg
  Exports/<имя>_<yyyyMMdd_HHmmss>.furnitureos.json
```

На Android `Application.persistentDataPath` = `/storage/emulated/0/Android/data/com.furnitureos.scanner/files`, на Windows — `%USERPROFILE%\AppData\LocalLow\FurnitureOS\FurnitureOS Scanner`.

Экспортируемый файл — один самодостаточный JSON (схема v1), фотографии встроены в base64:

```json
{
  "format": "furnitureos-project",
  "schemaVersion": 1,
  "units": "mm",
  "exportedAtUtc": "2026-12-18T12:00:00Z",
  "project": {
    "id": "…", "name": "Кухня", "comment": "", "status": "measured",
    "createdAtUtc": "…", "updatedAtUtc": "…",
    "room": {
      "units": "mm", "heightMm": 2700.0, "heightSource": "manualMeasurement",
      "heightConfidence": 1.0, "heightConfirmed": true, "nextPointId": 5,
      "perimeterMm": 14000.0, "areaM2": 12.0,
      "points": [ { "id": 1, "x": 0.0, "z": 0.0, "source": "manualMeasurement", "confidence": 1.0, "confirmed": true } ],
      "walls":  [ { "id": 1, "number": 1, "fromPointId": 1, "toPointId": 2, "lengthMm": 3000.0 } ]
    },
    "objects": [ {
      "id": "…", "name": "Розетка", "type": "socket",
      "xMm": 1500.0, "yMm": 300.0, "zMm": 6.0,
      "widthMm": 80.0, "heightMm": 80.0, "depthMm": 12.0, "diameterMm": 0.0,
      "distanceToNearestWallMm": 0.0, "nearestWallId": 1,
      "attachment": { "attached": true, "wallId": 1, "offsetAlongWallMm": 1500.0, "elevationMm": 300.0 },
      "photoFile": "photos/….jpg", "comment": "", "dimensionsConfirmed": false,
      "sizeSource": "manualMeasurement", "sizeConfidence": 1.0,
      "createdAtUtc": "…", "updatedAtUtc": "…"
    } ]
  },
  "photos": [ { "file": "photos/….jpg", "mimeType": "image/jpeg", "dataBase64": "/9j/4AAQ…" } ]
}
```

- `walls`, `perimeterMm`, `areaM2`, `distanceToNearestWallMm`, `nearestWallId`, `xMm/yMm/zMm` для привязанных объектов — производные поля (пересчитываются при импорте).
- При импорте выполняется строгая проверка: формат, версия схемы, единицы, конечность чисел, диапазоны, уникальность Id точек/объектов, простота контура, положительные размеры, корректность перечислений. Ошибки — понятным текстом (`ProjectFormatException`).
- Недостающая стена привязки или недопустимая ссылка на фото не блокируют импорт: объект становится свободным (координаты сохраняются), ссылка очищается, пользователь получает список предупреждений.
- Импорт создаёт **новый** проект (новый Id, фото извлекаются в его папку, ссылки перепривязываются, имя при совпадении получает суффикс «(импорт)»).

---

## 7. Тестирование

```
EditMode: 77/77 (FurnitureOS.Tests.EditMode)
  RoomGeometryTests              — площадь, периметр, нормали, невыпуклый контур, триангуляция,
                                   самопересечения, высота, расстояния
  RoomBuilderAndManagerTests     — валидация проекта, добавление/правка/удаление точек и откат ошибок,
                                   автостатусы, подтверждение AR-точек, привязка объектов при правке
                                   стен, перепривязка, автосохранение/перезагрузка, удаление
  ObjectManagerTests             — каталог 14 типов, привязка по умолчанию, валидация размеров и
                                   размещения, трубы (вертикальная/горизонтальная), свободные объекты,
                                   расстояние до стены, attach/detach
  MeasurementAndParsingTests     — форматирование мм/м², разбор ввода, подписи источников/статусов,
                                   EvaluateChecks, предупреждения о выходе за стену/контур/высоту
  SerializationAndStorageTests   — round-trip всех полей и фото, читаемость JSON, ошибки формата,
                                   восстановление из .bak, защита путей, список проектов,
                                   экспорт/импорт с фото и без, суффиксы имён, ошибки импорта
  ArRoomAlignerTests             — координаты AR (метры) → помещение (мм), обратимость, сброс
  ARSupportMessagesTests         — сообщения о поддержке AR: ARCore только на Android, ARKit и
                                   разрешение камеры — на iOS, отсутствие чужих платформенных текстов,
                                   запрос разрешения камеры только на iOS и только без авторизации
  IOSConfigurationTests          — ARKitSettings (Optional, Face Tracking выкл.), Player Settings iOS
                                   (IL2CPP, ARM64, iOS 15.0+, cameraUsageDescription, bundle id),
                                   ARBackgroundRendererFeature в Mobile_Renderer/PC_Renderer и
                                   Mobile_RPAsset, отсутствие ARCore в FurnitureOS.Runtime.asmdef
  RelocalizationTests            — первое сканирование (система координат, контрольные точки, история),
                                   восстановление привязки при переносе/повороте/совместно без масштабирования,
                                   метры → мм и дробные координаты, сериализация системы координат,
                                   контрольных точек, истории и исходных AR-измерений, миграция старых
                                   проектов без потери данных, отказ при недостатке/вырожденности/ошибке
                                   контрольной точки/большой остаточной ошибке, запрет AR-измерений без
                                   привязки, сохранность старых объектов, ручной режим, история попыток

PlayMode: 3/3 (FurnitureOS.Tests.PlayMode)
  RelocalizationPlayModeTests    — сценарий между AR-сессиями без AR-устройства: первое сканирование,
                                   блокировка измерений без привязки, восстановление по 4 точкам,
                                   добавление точки в координаты помещения, сохранение после перезагрузки
  FullUserScenario_WorksAcrossAllScreens — реальные сервисы + UIManager: главная → новый проект →
      ручное сканирование (прямоугольник + точка) → каталог → редактор объекта → 3D/2D-проверка →
      лист проверки → «Проверен» → экспорт → импорт → удаление проекта → смена темы
  NewProject_InvalidInput_ShowsInlineErrorAndStays — валидация формы и кнопка «Назад»
```

---

## 8. Известные ограничения MVP

- AR-сканирование не проверено на физическом устройстве в этой среде (нет подключённого Android-смартфона с ARCore). Код использует AR Foundation 6.3.5 (ARCore loader назначен, ARCore Optional); на устройстве требуется первичная проверка.
- iOS-сборка не выполнялась (Windows-редактор, модуль iOS Build Support не установлен): ARKit loader, ARKitSettings (Requirement = Optional, Face Tracking = выключен), `cameraUsageDescription`, IL2CPP/ARM64 и минимальная iOS 15.0 настроены; `ARBackgroundRendererFeature` добавлен в URP-рендереры; запрос разрешения камеры на iOS и предупреждение о новой AR-сессии проверены только статически и EditMode-тестами. Экспорт Xcode-проекта — командой `BuildIos` на машине с iOS Build Support, финальная сборка и подпись — в Xcode 26.0+ на macOS.
- Восстановление AR-привязки между сессиями (`RoomRelocalizationService`) и новые состояния AR-экрана проверены EditMode/PlayMode-тестами без физического AR-устройства. На реальных iPhone (ARKit) и Android (ARCore) необходимо проверить точность raycast при выборе контрольных точек, пороги допусков (60 мм RMS / 120 мм макс. по умолчанию), поведение при нескольких плоскостях пола и удобство интерфейса выбора точек.
- Экспортированные файлы лежат в папке приложения (`Exports`); системный файловый менеджер/«Поделиться» в MVP не подключены — импорт выполняется из списка файлов экспорта внутри приложения.
- Фото объекта на Android и iOS требует разрешения камеры; при отказе приложение сообщает об ошибке и позволяет продолжить без фото.
- Ориентация фото, полученных с WebCamTexture на разных устройствах, может требовать проверки (поворот компенсируется по `videoRotationAngle`).
- Потолок в 3D не отображается (режим «домика без крыши» удобен для обзора); проёмы окон/дверей не вырезаются из стен.
- В приложении нет экранных подсказок-тултипов у иконочных кнопок управления видом (3D/2D, +, −, Fit, Проверка) — назначение поясняется нижней подсказкой и документацией.

---

## 9. Проверка результата в Unity

1. Откройте `Assets/FurnitureOS/Scenes/Main.unity`, нажмите Play.
2. Пройдите сценарий: «Новый проект» → ручной режим → «Создать» прямоугольник → добавить точку → «Далее: коммуникации» → «Добавить объект» → выбрать тип → заполнить поля → «Сохранить» → «Проверка» → переключить 3D/2D → кнопка «i» (лист проверки) → отметить проверенным → «Экспорт» → экспортировать и импортировать → «Готово».
3. Запустите тесты через `Window → General → Test Runner` (EditMode и PlayMode) или командами из раздела 1.
4. Для проверки на ПК соберите Windows-версию (`FurnitureOS → Собрать Windows-версию`) или установите `Builds/Android/FurnitureOS-Scanner.apk` на Android-устройство (разрешив установку из неизвестных источников).
