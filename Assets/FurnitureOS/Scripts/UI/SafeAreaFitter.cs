using UnityEngine;

namespace FurnitureOS.UI
{
    /// <summary>Подгоняет RectTransform под безопасную область экрана (вырезы, закругления).</summary>
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform rectTransform;
        private Rect lastSafeArea;
        private int lastWidth;
        private int lastHeight;

        private void Awake()
        {
            rectTransform = (RectTransform)transform;
            Apply();
        }

        private void Update()
        {
            if (Screen.safeArea != lastSafeArea || Screen.width != lastWidth || Screen.height != lastHeight)
            {
                Apply();
            }
        }

        private void Apply()
        {
            if (rectTransform == null) rectTransform = (RectTransform)transform;
            int w = Screen.width;
            int h = Screen.height;
            lastSafeArea = Screen.safeArea;
            lastWidth = w;
            lastHeight = h;
            if (w <= 0 || h <= 0) return;

            Vector2 min = lastSafeArea.position;
            Vector2 max = lastSafeArea.position + lastSafeArea.size;
            min.x = Mathf.Clamp01(min.x / w);
            min.y = Mathf.Clamp01(min.y / h);
            max.x = Mathf.Clamp01(max.x / w);
            max.y = Mathf.Clamp01(max.y / h);

            rectTransform.anchorMin = min;
            rectTransform.anchorMax = max;
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
        }
    }
}
