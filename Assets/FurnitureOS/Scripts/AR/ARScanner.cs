using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Unity.XR.CoreUtils;
using FurnitureOS.Core;
using FurnitureOS.Projects;

namespace FurnitureOS.AR
{
    public enum ARSupportState
    {
        Unknown = 0,
        Checking = 1,
        Supported = 2,
        Unsupported = 3
    }

    public struct ARRaycastResult
    {
        public Vector3 WorldPositionMeters;
        public float Confidence;
        public float DistanceMeters;
        public bool FromPolygon;
        public string Error;
    }

    /// <summary>
    /// Обёртка над AR Foundation: проверка доступности AR, создание AR-рига (ARSession,
    /// XROrigin, ARPlaneManager, ARRaycastManager, ARCameraManager), обнаружение плоскостей,
    /// raycast по плоскостям и маркеры снятых точек.
    /// </summary>
    public class ARScanner : MonoBehaviour
    {
        private const float MaxUsefulDistanceMeters = 4.5f;

        private AppServices ctx;
        private GameObject planePrefab;
        private Material unlitBaseMaterial;

        private GameObject rigRoot;
        private XROrigin xrOrigin;
        private Camera arCamera;
        private ARPlaneManager planeManager;
        private ARRaycastManager raycastManager;
        private Transform markersRoot;
        private Material markerMaterial;
        private Coroutine availabilityRoutine;
        private Coroutine startRoutine;
        private bool cameraPermissionDenied;

        private readonly List<ARRaycastHit> hitBuffer = new List<ARRaycastHit>();
        private ARSupportState supportState = ARSupportState.Unknown;
        private string supportMessage = ARSupportMessages.Checking;
        private string trackingStatusText = "";
        private int trackedPlaneCount;
        private bool isRunning;
        private bool runtimeFailure;
        private string runtimeError;

        public ARSupportState SupportState { get { return supportState; } }
        public string SupportMessage { get { return supportMessage; } }
        public string TrackingStatusText { get { return trackingStatusText; } }
        public int TrackedPlaneCount { get { return trackedPlaneCount; } }
        public bool IsRunning { get { return isRunning; } }
        public bool RuntimeFailure { get { return runtimeFailure; } }
        public string RuntimeError { get { return runtimeError; } }

        /// <summary>Изменение состояния поддержки AR или запуск/остановка сканирования.</summary>
        public event Action StateChanged;

        public void Initialize(AppServices context, GameObject arPlanePrefab, Material unlitMaterial)
        {
            ctx = context;
            planePrefab = arPlanePrefab;
            unlitBaseMaterial = unlitMaterial;
            if (availabilityRoutine != null) StopCoroutine(availabilityRoutine);
            availabilityRoutine = StartCoroutine(CheckAvailabilityRoutine());
        }

        private IEnumerator CheckAvailabilityRoutine()
        {
            supportState = ARSupportState.Checking;
            supportMessage = ARSupportMessages.Checking;
            NotifyStateChanged();

            yield return ARSession.CheckAvailability();

            // Сообщения зависят от платформы: ARCore — только для Android, ARKit — для iOS.
            ARSessionState state = ARSession.state;
            supportState = state == ARSessionState.Ready ? ARSupportState.Supported : ARSupportState.Unsupported;
            supportMessage = ARSupportMessages.ForAvailability(state, Application.platform);
            availabilityRoutine = null;
            NotifyStateChanged();
        }

        /// <summary>
        /// На iOS ARKit не переводит ARSession в Unsupported при отказе в доступе к камере
        /// (сессия остаётся в инициализации), поэтому на iPhone разрешение на камеру запрашивается
        /// заранее через Unity. На Android разрешение обрабатывает ARCore — поведение не меняется.
        /// </summary>
        public static bool RequiresCameraPermissionRequest(RuntimePlatform platform, bool hasCameraAuthorization)
        {
            return platform == RuntimePlatform.IPhonePlayer && !hasCameraAuthorization;
        }

        /// <summary>Запускает AR-сессию и сканирование. При недоступности AR возвращает false с пояснением.</summary>
        public bool TryStartScanning(out string error)
        {
            error = null;
            runtimeFailure = false;
            runtimeError = null;

            if (supportState == ARSupportState.Checking || supportState == ARSupportState.Unknown)
            {
                error = "Подождите, идёт проверка поддержки AR…";
                return false;
            }
            if (supportState != ARSupportState.Supported)
            {
                error = supportMessage;
                return false;
            }

            if (RequiresCameraPermissionRequest(Application.platform, Application.HasUserAuthorization(UserAuthorization.WebCam)))
            {
                if (startRoutine == null)
                {
                    trackingStatusText = ARSupportMessages.RequestingCameraPermission;
                    startRoutine = StartCoroutine(StartAfterCameraPermissionRoutine());
                    NotifyStateChanged();
                }
                return true;
            }

            return StartRig(out error);
        }

        private IEnumerator StartAfterCameraPermissionRoutine()
        {
            yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            startRoutine = null;
            if (!isActiveAndEnabled) yield break;

            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                cameraPermissionDenied = true;
                supportState = ARSupportState.Unsupported;
                supportMessage = ARSupportMessages.CameraDeniedIos;
                runtimeFailure = true;
                runtimeError = supportMessage;
                isRunning = false;
                trackingStatusText = "";
                NotifyStateChanged();
                yield break;
            }

            cameraPermissionDenied = false;
            string startError;
            if (!StartRig(out startError))
            {
                runtimeFailure = true;
                runtimeError = startError;
                trackingStatusText = "";
                NotifyStateChanged();
            }
        }

        private bool StartRig(out string error)
        {
            error = null;
            try
            {
                if (rigRoot == null) BuildRig();
                ApplySettings();
                ClearMarkers();
                rigRoot.SetActive(true);
                isRunning = true;
                trackingStatusText = "Запуск AR…";
                trackedPlaneCount = 0;
                NotifyStateChanged();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("FurnitureOS: не удалось запустить AR: " + e);
                error = "Не удалось запустить AR-сессию: " + e.Message;
                if (rigRoot != null) rigRoot.SetActive(false);
                isRunning = false;
                return false;
            }
        }

        /// <summary>Останавливает AR-сессию (камера и плоскости выключаются).</summary>
        public void StopScanning()
        {
            if (startRoutine != null)
            {
                StopCoroutine(startRoutine);
                startRoutine = null;
            }
            if (rigRoot != null && rigRoot.activeSelf) rigRoot.SetActive(false);
            isRunning = false;
            ClearMarkers();
            trackedPlaneCount = 0;
            trackingStatusText = "";
            NotifyStateChanged();
        }

        private void ApplySettings()
        {
            PlaneDetectionMode mode = PlaneDetectionMode.None;
            if (ctx.Settings.DetectHorizontalPlanes) mode |= PlaneDetectionMode.Horizontal;
            if (ctx.Settings.DetectVerticalPlanes) mode |= PlaneDetectionMode.Vertical;
            planeManager.requestedDetectionMode = mode;
            planeManager.planePrefab = planePrefab;
        }

        private void BuildRig()
        {
            rigRoot = new GameObject("AR Rig");
            rigRoot.transform.SetParent(transform, false);
            rigRoot.SetActive(false);

            rigRoot.AddComponent<ARSession>();
            rigRoot.AddComponent<ARInputManager>();
            xrOrigin = rigRoot.AddComponent<XROrigin>();

            var cameraOffset = new GameObject("Camera Offset");
            cameraOffset.transform.SetParent(rigRoot.transform, false);
            xrOrigin.CameraFloorOffsetObject = cameraOffset;

            var camGo = new GameObject("AR Camera");
            camGo.transform.SetParent(cameraOffset.transform, false);
            arCamera = camGo.AddComponent<Camera>();
            arCamera.clearFlags = CameraClearFlags.SolidColor;
            arCamera.backgroundColor = Color.black;
            arCamera.nearClipPlane = 0.05f;
            arCamera.farClipPlane = 100f;
            arCamera.depth = 0;

            var cameraManager = camGo.AddComponent<ARCameraManager>();
            cameraManager.autoFocusRequested = true;
            camGo.AddComponent<ARCameraBackground>();

            // Поза камеры приходит из XR Input Subsystem (устройство XRHMD) через Input System.
            var poseDriver = camGo.AddComponent<TrackedPoseDriver>();
            poseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            poseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            poseDriver.positionInput = new InputActionProperty(new InputAction(
                "AR Camera Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            poseDriver.rotationInput = new InputActionProperty(new InputAction(
                "AR Camera Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            poseDriver.trackingStateInput = new InputActionProperty(new InputAction(
                "AR Camera Tracking State", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType: "Integer"));

            xrOrigin.Camera = arCamera;
            xrOrigin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;

            planeManager = rigRoot.AddComponent<ARPlaneManager>();
            planeManager.planePrefab = planePrefab;
            planeManager.trackablesChanged.AddListener(OnPlanesChanged);

            raycastManager = rigRoot.AddComponent<ARRaycastManager>();

            var markers = new GameObject("AR Markers");
            markersRoot = markers.transform;
            markersRoot.SetParent(rigRoot.transform, false);
        }

        private void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args)
        {
            for (int i = 0; i < args.added.Count; i++) ApplyPlaneVisual(args.added[i]);
            for (int i = 0; i < args.updated.Count; i++) ApplyPlaneVisual(args.updated[i]);

            if (planeManager != null)
            {
                trackedPlaneCount = planeManager.trackables.count;
            }
        }

        private void ApplyPlaneVisual(ARPlane plane)
        {
            if (plane == null || ctx == null) return;
            var renderer = plane.GetComponent<MeshRenderer>();
            if (renderer == null) return;
            renderer.enabled = ctx.Settings.ShowPlanes;

            // Цвет зависит от ориентации плоскости: пол — бирюзовый, стены — синие.
            Color color = plane.alignment.IsHorizontal()
                ? new Color(0.16f, 0.80f, 0.72f, 0.30f)
                : new Color(0.32f, 0.60f, 1.00f, 0.32f);
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
        }

        private void Update()
        {
            if (!isRunning) return;

            ARSessionState state = ARSession.state;
            switch (state)
            {
                case ARSessionState.SessionTracking:
                    trackingStatusText = "Отслеживание активно";
                    break;
                case ARSessionState.SessionInitializing:
                    {
                        // В AR Foundation 6 ограниченное отслеживание приходит как SessionInitializing
                        // с причиной в ARSession.notTrackingReason.
                        NotTrackingReason reason = ARSession.notTrackingReason;
                        trackingStatusText = reason != NotTrackingReason.None && reason != NotTrackingReason.Initializing
                            ? "Ограниченное отслеживание: " + NotTrackingReasonText(reason)
                            : "Инициализация AR… Наведите камеру на пол";
                        break;
                    }
                case ARSessionState.Ready:
                    trackingStatusText = "Подготовка AR-сессии…";
                    break;
                case ARSessionState.Unsupported:
                case ARSessionState.None:
                    runtimeFailure = true;
                    runtimeError = ARSupportMessages.ForRuntimeFailure(Application.platform);
                    StopScanning();
                    break;
            }

            if (planeManager != null) trackedPlaneCount = planeManager.trackables.count;
        }

        private static string NotTrackingReasonText(NotTrackingReason reason)
        {
            switch (reason)
            {
                case NotTrackingReason.Initializing: return "идёт инициализация";
                case NotTrackingReason.Relocalizing: return "восстановление положения";
                case NotTrackingReason.InsufficientLight: return "недостаточно света";
                case NotTrackingReason.InsufficientFeatures: return "мало деталей в кадре";
                case NotTrackingReason.ExcessiveMotion: return "слишком быстрое движение";
                default: return "недостаточно данных";
            }
        }

        /// <summary>
        /// Raycast по обнаруженным горизонтальным плоскостям (полу) из точки экрана.
        /// Возвращает ближайшее попадание внутри полигона плоскости, иначе в её границах.
        /// </summary>
        public bool TryRaycast(Vector2 screenPoint, out ARRaycastResult result)
        {
            result = new ARRaycastResult();
            if (!isRunning || raycastManager == null)
            {
                result.Error = "AR-сканирование не запущено.";
                return false;
            }
            if (planeManager != null && planeManager.trackables.count == 0)
            {
                result.Error = "Плоскости ещё не найдены. Медленно проведите камерой по полу.";
                return false;
            }

            hitBuffer.Clear();
            bool any;
            try
            {
                any = raycastManager.Raycast(screenPoint, hitBuffer,
                    TrackableType.PlaneWithinPolygon | TrackableType.PlaneWithinBounds);
            }
            catch (Exception e)
            {
                result.Error = "Ошибка AR Raycast: " + e.Message;
                return false;
            }

            if (!any || hitBuffer.Count == 0)
            {
                result.Error = "Плоскость не найдена. Наведите камеру на пол и медленно подвигайте телефоном.";
                return false;
            }

            ARRaycastHit? bestPolygon = null;
            ARRaycastHit? bestBounds = null;
            bool hitNonHorizontal = false;

            for (int i = 0; i < hitBuffer.Count; i++)
            {
                ARRaycastHit hit = hitBuffer[i];
                var plane = hit.trackable as ARPlane;
                if (plane == null) continue;
                // Углы помещения снимаем только по горизонтальным плоскостям, смотрящим вверх (пол).
                if (plane.alignment != PlaneAlignment.HorizontalUp)
                {
                    hitNonHorizontal = true;
                    continue;
                }

                bool withinPolygon = (hit.hitType & TrackableType.PlaneWithinPolygon) != 0;
                if (withinPolygon)
                {
                    if (!bestPolygon.HasValue) bestPolygon = hit;
                }
                else if ((hit.hitType & TrackableType.PlaneWithinBounds) != 0)
                {
                    if (!bestBounds.HasValue) bestBounds = hit;
                }
            }

            ARRaycastHit chosen;
            bool fromPolygon;
            if (bestPolygon.HasValue)
            {
                chosen = bestPolygon.Value;
                fromPolygon = true;
            }
            else if (bestBounds.HasValue)
            {
                chosen = bestBounds.Value;
                fromPolygon = false;
            }
            else
            {
                result.Error = hitNonHorizontal
                    ? "Наведите камеру на пол (горизонтальную плоскость), а не на стену."
                    : "Горизонтальная плоскость не найдена. Наведите камеру на пол.";
                return false;
            }

            // AR-оценка приблизительна: достоверность ниже 1 и зависит от типа попадания и дальности.
            float confidence = fromPolygon ? 0.80f : 0.60f;
            if (chosen.distance > MaxUsefulDistanceMeters)
            {
                confidence -= Mathf.Min(0.25f, (chosen.distance - MaxUsefulDistanceMeters) * 0.05f);
            }
            confidence = Mathf.Clamp(confidence, 0.35f, 0.9f);

            result.WorldPositionMeters = chosen.pose.position;
            result.Confidence = confidence;
            result.DistanceMeters = chosen.distance;
            result.FromPolygon = fromPolygon;
            result.Error = null;
            return true;
        }

        /// <summary>Перестраивает маркеры по преобразованию Session → Room (координаты помещения, мм).</summary>
        public void RefreshMarkers(IReadOnlyList<RoomPoint> points, SessionToRoomTransform transform)
        {
            ClearMarkers();
            if (!isRunning || markersRoot == null || points == null || !transform.IsValid) return;
            EnsureMarkerMaterial();
            if (markerMaterial == null) return;

            int limit = Mathf.Min(points.Count, 100);
            for (int i = 0; i < limit; i++)
            {
                Vector3 world = transform.RoomMmToSessionMeters(new Vector3(points[i].X, 0f, points[i].Z));
                CreateMarker(points[i].Id, world);
            }
        }

        private void EnsureMarkerMaterial()
        {
            if (markerMaterial == null && unlitBaseMaterial != null)
            {
                markerMaterial = new Material(unlitBaseMaterial);
                markerMaterial.color = new Color(1f, 0.76f, 0.12f, 1f);
            }
        }

        private void CreateMarker(int pointId, Vector3 worldMeters)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "AR Point " + pointId;
            var collider = marker.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            marker.transform.SetParent(markersRoot, false);
            marker.transform.position = worldMeters + Vector3.up * 0.02f;
            marker.transform.localScale = Vector3.one * 0.06f;
            var renderer = marker.GetComponent<Renderer>();
            if (renderer != null && markerMaterial != null) renderer.sharedMaterial = markerMaterial;
            if (renderer != null) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Перестраивает маркеры снятых точек в AR-пространстве (сферы на уровне пола).</summary>
        public void RefreshMarkers(IReadOnlyList<RoomPoint> points, ArRoomAligner aligner)
        {
            ClearMarkers();
            if (!isRunning || markersRoot == null || aligner == null || !aligner.HasOrigin || points == null) return;
            EnsureMarkerMaterial();
            if (markerMaterial == null) return;

            int limit = Mathf.Min(points.Count, 100);
            for (int i = 0; i < limit; i++)
            {
                Vector3 world = aligner.ToWorldMeters(new Vector3(points[i].X, 0f, points[i].Z));
                CreateMarker(points[i].Id, world);
            }
        }

        private void ClearMarkers()
        {
            if (markersRoot == null) return;
            for (int i = markersRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(markersRoot.GetChild(i).gameObject);
            }
        }

        private void NotifyStateChanged()
        {
            if (StateChanged != null) StateChanged();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused || Application.platform != RuntimePlatform.IPhonePlayer) return;

            bool hasPermission = Application.HasUserAuthorization(UserAuthorization.WebCam);
            if (isRunning && !hasPermission)
            {
                // Пользователь отозвал доступ к камере в настройках iOS во время работы приложения.
                cameraPermissionDenied = true;
                supportState = ARSupportState.Unsupported;
                supportMessage = ARSupportMessages.CameraDeniedIos;
                runtimeFailure = true;
                runtimeError = ARSupportMessages.CameraDeniedIos;
                StopScanning();
                return;
            }
            if (cameraPermissionDenied && hasPermission && ARSession.state == ARSessionState.Ready)
            {
                // Доступ выдан в настройках iOS — снова разрешаем AR-режим без перезапуска приложения.
                cameraPermissionDenied = false;
                supportState = ARSupportState.Supported;
                supportMessage = ARSupportMessages.Supported;
                NotifyStateChanged();
            }
        }

        private void OnDestroy()
        {
            if (rigRoot != null) Destroy(rigRoot);
            if (markerMaterial != null) Destroy(markerMaterial);
        }
    }
}
