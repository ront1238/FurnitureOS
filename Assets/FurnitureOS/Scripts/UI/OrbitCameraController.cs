using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Орбитальная камера для 3D-просмотра помещения (Input System).
    /// Мышь: ЛКМ — вращение, ПКМ/СКМ — сдвиг, колесо — масштаб.
    /// Касания: один палец — вращение, два пальца — масштаб (pinch) и сдвиг.
    /// </summary>
    public class OrbitCameraController : MonoBehaviour
    {
        public Camera targetCamera;
        public Func<Vector2, bool> IsPointerOverUi;
        public float MinPitch = 5f;
        public float MaxPitch = 85f;
        public float RotateSpeed = 0.22f;

        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public float Distance { get; private set; }
        public Vector3 Target { get; private set; }

        private float defaultYaw;
        private float defaultPitch;
        private float defaultDistance;
        private Vector3 defaultTarget;
        private float minDistance = 1f;
        private float maxDistance = 40f;

        private bool touchOrbit;
        private Vector2 lastTouchPos;
        private float lastPinchDistance = -1f;
        private Vector2 lastPinchMid;

        private bool mouseOrbit;
        private bool mousePan;
        private Vector2 lastMousePos;

        public void Configure(Vector3 target, float yaw, float pitch, float distance, float minDist, float maxDist)
        {
            defaultTarget = target;
            defaultYaw = yaw;
            defaultPitch = pitch;
            defaultDistance = Mathf.Max(0.5f, distance);
            minDistance = Mathf.Max(0.4f, minDist);
            maxDistance = Mathf.Max(minDistance + 0.5f, maxDist);
            ResetView();
        }

        public void ResetView()
        {
            Target = defaultTarget;
            Yaw = defaultYaw;
            Pitch = defaultPitch;
            Distance = Mathf.Clamp(defaultDistance, minDistance, maxDistance);
            Apply();
        }

        /// <summary>Умножает расстояние до цели: factor &lt; 1 — приблизить, &gt; 1 — отдалить.</summary>
        public void ZoomBy(float factor)
        {
            Distance = Mathf.Clamp(Distance * factor, minDistance, maxDistance);
            Apply();
        }

        private bool OverUi(Vector2 screenPosition)
        {
            return IsPointerOverUi != null && IsPointerOverUi(screenPosition);
        }

        private void Orbit(float dx, float dy)
        {
            Yaw -= dx * RotateSpeed;
            Pitch = Mathf.Clamp(Pitch + dy * RotateSpeed, MinPitch, MaxPitch);
            if (Yaw > 360f) Yaw -= 360f;
            if (Yaw < -360f) Yaw += 360f;
        }

        private void PanPixels(Vector2 delta)
        {
            if (targetCamera == null) return;
            float worldPerPixel = 2f * Distance * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) /
                                  Mathf.Max(1f, Screen.height);
            Vector3 right = transform.right;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            forward.Normalize();
            Target -= (right * delta.x + forward * delta.y) * worldPerPixel;
        }

        private void Apply()
        {
            if (targetCamera == null) return;
            float yawRad = Yaw * Mathf.Deg2Rad;
            float pitchRad = Pitch * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(yawRad) * Mathf.Cos(pitchRad), Mathf.Sin(pitchRad),
                Mathf.Cos(yawRad) * Mathf.Cos(pitchRad));
            Vector3 position = Target + dir * Distance;
            transform.position = position;
            transform.rotation = Quaternion.LookRotation(Target - position, Vector3.up);
        }

        private void Update()
        {
            int activeTouches = HandleTouches();
            HandleMouse(activeTouches);
            Apply();
        }

        private int HandleTouches()
        {
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen == null) return 0;

            int active = 0;
            TouchControl t0 = null;
            TouchControl t1 = null;
            var touches = touchscreen.touches;
            for (int i = 0; i < touches.Count; i++)
            {
                TouchControl t = touches[i];
                if (!t.press.isPressed) continue;
                if (active == 0) t0 = t;
                else if (active == 1) t1 = t;
                active++;
            }

            if (active == 0)
            {
                touchOrbit = false;
                lastPinchDistance = -1f;
                return 0;
            }

            if (active == 1 && t0 != null)
            {
                Vector2 pos = t0.position.ReadValue();
                if (t0.press.wasPressedThisFrame)
                {
                    touchOrbit = !OverUi(pos);
                    lastTouchPos = pos;
                }
                if (touchOrbit)
                {
                    Vector2 delta = pos - lastTouchPos;
                    lastTouchPos = pos;
                    if (delta.sqrMagnitude > 0.0001f) Orbit(delta.x, delta.y);
                }
                lastPinchDistance = -1f;
                return 1;
            }

            if (active >= 2 && t0 != null && t1 != null)
            {
                Vector2 p0 = t0.position.ReadValue();
                Vector2 p1 = t1.position.ReadValue();
                Vector2 mid = (p0 + p1) * 0.5f;
                if (!OverUi(mid))
                {
                    float distance = Vector2.Distance(p0, p1);
                    if (lastPinchDistance > 0f && distance > 0.01f)
                    {
                        ZoomBy(lastPinchDistance / distance);
                        PanPixels(mid - lastPinchMid);
                    }
                    lastPinchDistance = distance;
                    lastPinchMid = mid;
                }
                else
                {
                    lastPinchDistance = -1f;
                }
                touchOrbit = false;
                return 2;
            }

            touchOrbit = false;
            return active;
        }

        private void HandleMouse(int activeTouches)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 pos = mouse.position.ReadValue();

            if (activeTouches > 0)
            {
                mouseOrbit = false;
                mousePan = false;
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                mouseOrbit = !OverUi(pos);
                lastMousePos = pos;
            }
            if (mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame)
            {
                mousePan = !OverUi(pos);
                lastMousePos = pos;
            }

            if (mouseOrbit)
            {
                if (mouse.leftButton.isPressed)
                {
                    Vector2 delta = pos - lastMousePos;
                    lastMousePos = pos;
                    if (delta.sqrMagnitude > 0.0001f) Orbit(delta.x, delta.y);
                }
                else
                {
                    mouseOrbit = false;
                }
            }

            if (mousePan)
            {
                if (mouse.rightButton.isPressed || mouse.middleButton.isPressed)
                {
                    Vector2 delta = pos - lastMousePos;
                    lastMousePos = pos;
                    if (delta.sqrMagnitude > 0.0001f) PanPixels(delta);
                }
                else
                {
                    mousePan = false;
                }
            }

            if (!OverUi(pos))
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    ZoomBy(Mathf.Clamp(1f - scroll * 0.0025f, 0.5f, 2f));
                }
            }
        }
    }
}
