using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace FurnitureOS.UI
{
    /// <summary>
    /// Захват фотографии объекта через WebCamTexture: запрос разрешения, выбор задней камеры,
    /// предпросмотр и получение кадра. Работает локально, без сторонних SDK.
    /// </summary>
    public class WebcamCaptureController : MonoBehaviour
    {
        public RawImage preview;
        public AspectRatioFitter previewFitter;
        public Text statusLabel;
        public Action<Texture2D> onCaptured;
        public Action<string> onError;

        private WebCamTexture webcam;
        private bool ready;
        private bool busy;

        public void Begin()
        {
            StartCoroutine(StartRoutine());
        }

        private IEnumerator StartRoutine()
        {
            SetStatus("Запуск камеры…");

            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            }
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                Fail("Нет разрешения на использование камеры. Разрешите доступ к камере в настройках устройства или введите размеры вручную.");
                yield break;
            }

            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices == null || devices.Length == 0)
            {
                Fail("Камера не найдена на этом устройстве. Фотографию можно добавить позже.");
                yield break;
            }

            int index = 0;
            for (int i = 0; i < devices.Length; i++)
            {
                if (!devices[i].isFrontFacing)
                {
                    index = i;
                    break;
                }
            }

            try
            {
                webcam = new WebCamTexture(devices[index].name, 1280, 960, 30);
                webcam.Play();
            }
            catch (Exception e)
            {
                Fail("Не удалось запустить камеру: " + e.Message);
                yield break;
            }

            float timeout = 8f;
            while (webcam != null && webcam.width <= 16 && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            if (webcam == null || webcam.width <= 16)
            {
                Fail("Камера не запустилась. Попробуйте ещё раз.");
                yield break;
            }

            int rotation = ((webcam.videoRotationAngle % 360) + 360) % 360;
            if (preview != null)
            {
                preview.texture = webcam;
                preview.rectTransform.localEulerAngles = new Vector3(0f, 0f, -rotation);
            }
            if (previewFitter != null)
            {
                previewFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                previewFitter.aspectRatio = (rotation == 90 || rotation == 270)
                    ? (float)webcam.height / webcam.width
                    : (float)webcam.width / webcam.height;
            }

            ready = true;
            SetStatus("Наведите камеру на объект и нажмите «Снять».");
        }

        public void Capture()
        {
            if (!ready || webcam == null)
            {
                if (onError != null) onError("Камера ещё не готова. Подождите немного или отмените съёмку.");
                return;
            }
            if (busy) return;
            StartCoroutine(CaptureRoutine());
        }

        private IEnumerator CaptureRoutine()
        {
            busy = true;
            yield return new WaitForEndOfFrame();

            Texture2D snapshot = null;
            int rotation = 0;
            try
            {
                if (webcam == null) throw new InvalidOperationException("Камера остановлена.");
                rotation = ((webcam.videoRotationAngle % 360) + 360) % 360;
                snapshot = new Texture2D(webcam.width, webcam.height, TextureFormat.RGB24, false);
                snapshot.SetPixels32(webcam.GetPixels32());
                snapshot.Apply(false, false);
            }
            catch (Exception e)
            {
                if (snapshot != null) Destroy(snapshot);
                busy = false;
                if (onError != null) onError("Не удалось получить кадр: " + e.Message);
                yield break;
            }

            StopWebcam();
            ready = false;

            Texture2D upright = RotateClockwise(snapshot, rotation);
            if (upright != snapshot) Destroy(snapshot);
            busy = false;

            if (onCaptured != null) onCaptured(upright);
            else Destroy(upright);
        }

        /// <summary>Поворачивает пиксели изображения по часовой стрелке на угол 0/90/180/270.</summary>
        public static Texture2D RotateClockwise(Texture2D source, int angleDegrees)
        {
            int angle = ((angleDegrees % 360) + 360) % 360;
            if (angle == 0) return source;

            int srcW = source.width;
            int srcH = source.height;
            Color32[] src = source.GetPixels32();
            int dstW = (angle == 180) ? srcW : srcH;
            int dstH = (angle == 180) ? srcH : srcW;
            var dst = new Color32[dstW * dstH];

            for (int dy = 0; dy < dstH; dy++)
            {
                for (int dx = 0; dx < dstW; dx++)
                {
                    int sx, sy;
                    if (angle == 90)
                    {
                        sx = (srcW - 1) - dy;
                        sy = dx;
                    }
                    else if (angle == 180)
                    {
                        sx = (srcW - 1) - dx;
                        sy = (srcH - 1) - dy;
                    }
                    else // 270
                    {
                        sx = dy;
                        sy = (srcH - 1) - dx;
                    }
                    dst[dy * dstW + dx] = src[sy * srcW + sx];
                }
            }

            var result = new Texture2D(dstW, dstH, TextureFormat.RGB24, false);
            result.SetPixels32(dst);
            result.Apply(false, false);
            return result;
        }

        private void SetStatus(string text)
        {
            if (statusLabel != null) statusLabel.text = text;
        }

        private void Fail(string message)
        {
            if (onError != null) onError(message);
        }

        private void StopWebcam()
        {
            if (webcam == null) return;
            try
            {
                webcam.Stop();
            }
            catch (Exception)
            {
                // Камера могла быть уже остановлена системой.
            }
            Destroy(webcam);
            webcam = null;
        }

        private void OnDestroy()
        {
            StopWebcam();
        }
    }
}
