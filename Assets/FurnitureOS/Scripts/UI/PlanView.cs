using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    /// <summary>
    /// 2D-вид помещения сверху (план). Рисует сетку, контур пола, стены, подписи длин стен,
    /// объекты (прямоугольники/окружности) и поддерживает панорамирование, масштаб
    /// кнопками/колесом и pinch-жестом двумя пальцами.
    /// </summary>
    public class PlanView : MaskableGraphic, IDragHandler, IScrollHandler
    {
        private RoomGeometryData room;
        private List<RoomObjectData> objects = new List<RoomObjectData>();
        private string selectedObjectId;
        private bool interactive;
        private bool autoFit = true;
        private bool labelsVisible = true;

        private Vector2 viewCenterMm;
        private float pxPerMm = 0.1f;
        private float fitScale = 0.1f;
        private bool viewInitialized;
        private bool labelsDirty = true;

        private float lastPinchDistance = -1f;
        private readonly List<Text> labelPool = new List<Text>();
        private int usedLabels;

        public bool Interactive
        {
            get { return interactive; }
            set { interactive = value; raycastTarget = value; }
        }

        public bool LabelsVisible
        {
            get { return labelsVisible; }
            set
            {
                if (labelsVisible == value) return;
                labelsVisible = value;
                labelsDirty = true;
            }
        }

        public bool AutoFit
        {
            get { return autoFit; }
            set { autoFit = value; }
        }

        public void Configure(RoomGeometryData geometry, List<RoomObjectData> roomObjects, string selectedId, bool isInteractive)
        {
            room = geometry;
            objects = roomObjects ?? new List<RoomObjectData>();
            selectedObjectId = selectedId;
            interactive = isInteractive;
            raycastTarget = isInteractive;
            labelsDirty = true;
            if (!viewInitialized || autoFit) FitToView();
            else SetVerticesDirty();
        }

        public void SetSelected(string objectId)
        {
            selectedObjectId = objectId;
            labelsDirty = true;
            SetVerticesDirty();
        }

        public void FitToView()
        {
            Rect rect = GetPixelAdjustedRect();
            float width = Mathf.Max(rect.width, 1f);
            float height = Mathf.Max(rect.height, 1f);

            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            bool any = false;

            if (room != null && room.Points.Count > 0)
            {
                for (int i = 0; i < room.Points.Count; i++)
                {
                    RoomPoint p = room.Points[i];
                    any = true;
                    minX = Mathf.Min(minX, p.X); maxX = Mathf.Max(maxX, p.X);
                    minZ = Mathf.Min(minZ, p.Z); maxZ = Mathf.Max(maxZ, p.Z);
                }
            }
            if (objects != null)
            {
                for (int i = 0; i < objects.Count; i++)
                {
                    Vector2[] corners = ObjectAttachmentMath.ComputeFootprintXZ(objects[i], room);
                    for (int c = 0; c < corners.Length; c++)
                    {
                        any = true;
                        minX = Mathf.Min(minX, corners[c].x); maxX = Mathf.Max(maxX, corners[c].x);
                        minZ = Mathf.Min(minZ, corners[c].y); maxZ = Mathf.Max(maxZ, corners[c].y);
                    }
                }
            }

            if (!any)
            {
                minX = -1500f; maxX = 1500f; minZ = -1500f; maxZ = 1500f;
            }

            float spanX = Mathf.Max(maxX - minX, 1000f);
            float spanZ = Mathf.Max(maxZ - minZ, 1000f);
            float pad = 78f;
            float usableW = Mathf.Max(width - pad * 2f, 50f);
            float usableH = Mathf.Max(height - pad * 2f, 50f);
            fitScale = Mathf.Min(usableW / spanX, usableH / spanZ);
            fitScale = Mathf.Clamp(fitScale, 0.005f, 0.8f);
            pxPerMm = fitScale;
            viewCenterMm = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
            viewInitialized = true;
            labelsDirty = true;
            SetVerticesDirty();
        }

        public void ZoomBy(float factor)
        {
            if (!viewInitialized) FitToView();
            autoFit = false;
            float minScale = fitScale * 0.4f;
            float maxScale = Mathf.Max(fitScale * 24f, 1.2f);
            pxPerMm = Mathf.Clamp(pxPerMm * factor, minScale, maxScale);
            labelsDirty = true;
            SetVerticesDirty();
        }

        private void ZoomAt(Vector2 localPoint, float factor)
        {
            if (!viewInitialized) FitToView();
            autoFit = false;
            Vector2 worldBefore = viewCenterMm + localPoint / pxPerMm;
            float minScale = fitScale * 0.4f;
            float maxScale = Mathf.Max(fitScale * 24f, 1.2f);
            pxPerMm = Mathf.Clamp(pxPerMm * factor, minScale, maxScale);
            viewCenterMm = worldBefore - localPoint / pxPerMm;
            labelsDirty = true;
            SetVerticesDirty();
        }

        private Vector2 MmToLocal(Vector2 mm)
        {
            return (mm - viewCenterMm) * pxPerMm;
        }

        private Vector2 LocalToMm(Vector2 local)
        {
            return viewCenterMm + local / pxPerMm;
        }

        // ---------- Взаимодействие ----------

        public void OnDrag(PointerEventData eventData)
        {
            if (!interactive) return;
            autoFit = false;
            Vector2 delta = eventData.delta;
            viewCenterMm -= delta / pxPerMm;
            labelsDirty = true;
            SetVerticesDirty();
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (!interactive) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, eventData.position,
                    eventData.pressEventCamera, out local)) return;
            float factor = Mathf.Pow(1.12f, eventData.scrollDelta.y);
            ZoomAt(local, factor);
        }

        private void Update()
        {
            if (!interactive) return;
            Touchscreen touchscreen = Touchscreen.current;
            if (touchscreen == null || touchscreen.touches.Count < 2)
            {
                lastPinchDistance = -1f;
                return;
            }
            var t0 = touchscreen.touches[0];
            var t1 = touchscreen.touches[1];
            if (!t0.press.isPressed || !t1.press.isPressed)
            {
                lastPinchDistance = -1f;
                return;
            }

            Vector2 p0 = t0.position.ReadValue();
            Vector2 p1 = t1.position.ReadValue();
            Vector2 mid = (p0 + p1) * 0.5f;
            Vector2 localMid;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, mid, null, out localMid))
            {
                lastPinchDistance = -1f;
                return;
            }
            Rect rect = GetPixelAdjustedRect();
            if (!rect.Contains(localMid))
            {
                lastPinchDistance = -1f;
                return;
            }

            float distance = Vector2.Distance(p0, p1);
            if (lastPinchDistance > 0f && distance > 1f)
            {
                ZoomAt(localMid, distance / lastPinchDistance);
            }
            lastPinchDistance = distance;
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            if (room == null) return;
            if (!viewInitialized || autoFit) FitToView();
            else SetVerticesDirty();
        }

        // ---------- Отрисовка ----------

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (room == null) return;
            Rect rect = GetPixelAdjustedRect();
            Color paletteText = UiKit.Palette.Text;
            Color paletteBorder = UiKit.Palette.Border;

            DrawGrid(vh, rect, paletteBorder);

            List<RoomPoint> points = room.Points;
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);

            // Заливка пола (триангуляция невыпуклого контура).
            if (points.Count >= 3)
            {
                var polygon = new List<Vector2>(points.Count);
                for (int i = 0; i < points.Count; i++) polygon.Add(new Vector2(points[i].X, points[i].Z));
                List<int> tris = PolygonTriangulator.Triangulate(polygon);
                Color fill = UiKit.WithAlpha(UiKit.Palette.PrimarySoft, 0.75f);
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    Vector2 a = MmToLocal(polygon[tris[i]]);
                    Vector2 b = MmToLocal(polygon[tris[i + 1]]);
                    Vector2 c = MmToLocal(polygon[tris[i + 2]]);
                    AddTriangle(vh, a, b, c, fill);
                }
            }

            // Стены.
            Color wallColor = UiKit.WithAlpha(paletteText, 0.88f);
            if (points.Count == 2)
            {
                AddLine(vh, MmToLocal(RoomGeometryMath.ToXZ(points[0])), MmToLocal(RoomGeometryMath.ToXZ(points[1])), 7f, wallColor);
            }
            for (int i = 0; i < walls.Count; i++)
            {
                RoomWall wall = walls[i];
                AddLine(vh, MmToLocal(wall.Start), MmToLocal(wall.End), 9f, wallColor);
            }

            // Объекты.
            for (int i = 0; i < objects.Count; i++)
            {
                DrawObject(vh, objects[i]);
            }

            // Угловые точки.
            for (int i = 0; i < points.Count; i++)
            {
                RoomPoint p = points[i];
                Color markerColor = p.Confirmed ? UiKit.Palette.Primary : new Color(0.95f, 0.63f, 0.12f, 1f);
                Vector2 local = MmToLocal(new Vector2(p.X, p.Z));
                AddCircle(vh, local, 11f, markerColor);
                AddCircle(vh, local, 5f, UiKit.Palette.Surface);
            }

            labelsDirty = true;
        }

        private void DrawGrid(VertexHelper vh, Rect rect, Color border)
        {
            if (pxPerMm <= 0.0001f) return;
            Vector2 mmMin = LocalToMm(new Vector2(rect.xMin, rect.yMin));
            Vector2 mmMax = LocalToMm(new Vector2(rect.xMax, rect.yMax));

            const float step = 500f;     // 0,5 м
            const float majorStep = 1000f; // 1 м
            float startX = Mathf.Floor(mmMin.x / step) * step;
            float startZ = Mathf.Floor(mmMin.y / step) * step;

            Color minor = UiKit.WithAlpha(border, 0.35f);
            Color major = UiKit.WithAlpha(border, 0.8f);

            int guard = 0;
            for (float x = startX; x <= mmMax.x && guard < 200; x += step, guard++)
            {
                float lx = (x - viewCenterMm.x) * pxPerMm;
                bool isMajor = Mathf.Abs(Mathf.Repeat(x, majorStep)) < 0.01f;
                AddRect(vh, new Rect(lx - 1f, rect.yMin, 2f, rect.height), isMajor ? major : minor);
            }
            guard = 0;
            for (float z = startZ; z <= mmMax.y && guard < 200; z += step, guard++)
            {
                float ly = (z - viewCenterMm.y) * pxPerMm;
                bool isMajor = Mathf.Abs(Mathf.Repeat(z, majorStep)) < 0.01f;
                AddRect(vh, new Rect(rect.xMin, ly - 1f, rect.width, 2f), isMajor ? major : minor);
            }
        }

        private void DrawObject(VertexHelper vh, RoomObjectData obj)
        {
            ObjectTypeDefinition def = ObjectCatalogDefaults.CreateEntry(obj.Type);
            Color baseColor = def.GetColor();
            Color fill = UiKit.WithAlpha(baseColor, 0.88f);
            bool selected = obj.Id == selectedObjectId;
            Color outline = selected ? UiKit.Palette.Warning : UiKit.WithAlpha(UiKit.Palette.Text, 0.45f);
            float outlineWidth = selected ? 5f : 2.5f;

            Vector2 center = new Vector2(obj.PositionMm.x, obj.PositionMm.z);
            bool horizontalPipe = MeasurementService.IsPipeHorizontal(obj);
            if (MeasurementService.IsPipe(obj) && !horizontalPipe)
            {
                // Вертикальная труба — окружность диаметром DiameterMm.
                Vector2 local = MmToLocal(center);
                float radius = Mathf.Max(obj.DiameterMm * 0.5f * pxPerMm, 7f);
                AddCircle(vh, local, radius + outlineWidth, outline);
                AddCircle(vh, local, radius, fill);
                return;
            }

            Vector2[] corners = ObjectAttachmentMath.ComputeFootprintXZ(obj, room);
            Vector2 a = MmToLocal(corners[0]);
            Vector2 b = MmToLocal(corners[1]);
            Vector2 c = MmToLocal(corners[2]);
            Vector2 d = MmToLocal(corners[3]);
            // Если объект очень мал в текущем масштабе — рисуем заметный маркер.
            float minSize = Mathf.Min(Vector2.Distance(a, b), Vector2.Distance(b, c));
            if (minSize < 6f)
            {
                float expand = (8f - minSize) * 0.5f;
                Vector2 dirX = (b - a).sqrMagnitude > 0.0001f ? (b - a).normalized : Vector2.right;
                Vector2 dirZ = (d - a).sqrMagnitude > 0.0001f ? (d - a).normalized : Vector2.up;
                a -= dirX * expand + dirZ * expand;
                b += dirX * expand - dirZ * expand;
                c += dirX * expand + dirZ * expand;
                d -= dirX * expand - dirZ * expand;
            }
            if (selected)
            {
                AddLine(vh, a, b, outlineWidth + 3f, outline);
                AddLine(vh, b, c, outlineWidth + 3f, outline);
                AddLine(vh, c, d, outlineWidth + 3f, outline);
                AddLine(vh, d, a, outlineWidth + 3f, outline);
            }
            AddQuad(vh, a, b, c, d, fill);
            AddLine(vh, a, b, outlineWidth, outline);
            AddLine(vh, b, c, outlineWidth, outline);
            AddLine(vh, c, d, outlineWidth, outline);
            AddLine(vh, d, a, outlineWidth, outline);
        }

        private void LateUpdate()
        {
            if (labelsDirty)
            {
                labelsDirty = false;
                RefreshLabels();
            }
        }

        private void RefreshLabels()
        {
            usedLabels = 0;
            if (!labelsVisible || room == null)
            {
                for (int i = 0; i < labelPool.Count; i++) labelPool[i].gameObject.SetActive(false);
                return;
            }

            Color labelColor = UiKit.Palette.Text;
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(room);

            for (int i = 0; i < walls.Count; i++)
            {
                RoomWall wall = walls[i];
                if (wall.LengthMm * pxPerMm < 95f) continue;
                Vector2 mid = wall.Midpoint;
                Vector2 local = MmToLocal(mid) + new Vector2(-wall.InwardNormal.x, -wall.InwardNormal.y) * 30f;
                Text label = GetLabel(usedLabels++);
                label.fontSize = 22;
                label.fontStyle = FontStyle.Normal;
                label.color = labelColor;
                label.text = MeasurementService.FormatMm(wall.LengthMm);
                label.rectTransform.anchoredPosition = local;
            }

            for (int i = 0; i < objects.Count; i++)
            {
                RoomObjectData obj = objects[i];
                Vector2 center = MmToLocal(new Vector2(obj.PositionMm.x, obj.PositionMm.z));
                Text label = GetLabel(usedLabels++);
                label.fontSize = 21;
                label.fontStyle = obj.Id == selectedObjectId ? FontStyle.Bold : FontStyle.Normal;
                label.color = labelColor;
                label.text = Truncate(obj.Name, 18);
                label.rectTransform.anchoredPosition = center + new Vector2(0f, -(Mathf.Max(obj.DepthMm, obj.HeightMm, 100f) * pxPerMm * 0.5f + 22f));
            }

            for (int i = usedLabels; i < labelPool.Count; i++)
            {
                if (labelPool[i].gameObject.activeSelf) labelPool[i].gameObject.SetActive(false);
            }
        }

        private Text GetLabel(int index)
        {
            Text label;
            if (index < labelPool.Count)
            {
                label = labelPool[index];
            }
            else
            {
                label = UiKit.Label(transform, "", 22, UiKit.Palette.Text, TextAnchor.MiddleCenter, false, false);
                RectTransform rt = label.rectTransform;
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(400f, 34f);
                labelPool.Add(label);
            }
            if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
            label.transform.SetAsLastSibling();
            return label;
        }

        private static string Truncate(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text ?? "";
            return text.Substring(0, maxChars - 1).TrimEnd() + "…";
        }

        // ---------- Примитивы VertexHelper ----------

        private static void AddTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(a.x, a.y, 0f), color, new Vector2(0f, 0f));
            vh.AddVert(new Vector3(b.x, b.y, 0f), color, new Vector2(0f, 0f));
            vh.AddVert(new Vector3(c.x, c.y, 0f), color, new Vector2(0f, 0f));
            vh.AddTriangle(start, start + 1, start + 2);
        }

        private static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            int start = vh.currentVertCount;
            vh.AddVert(new Vector3(a.x, a.y, 0f), color, Vector2.zero);
            vh.AddVert(new Vector3(b.x, b.y, 0f), color, Vector2.zero);
            vh.AddVert(new Vector3(c.x, c.y, 0f), color, Vector2.zero);
            vh.AddVert(new Vector3(d.x, d.y, 0f), color, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }

        private static void AddRect(VertexHelper vh, Rect rect, Color color)
        {
            AddQuad(vh, new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMin, rect.yMax),
                new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMax, rect.yMin), color);
        }

        private static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color color)
        {
            Vector2 dir = b - a;
            float len = dir.magnitude;
            if (len < 0.001f) return;
            Vector2 n = new Vector2(-dir.y, dir.x) / len * (thickness * 0.5f);
            AddQuad(vh, a + n, b + n, b - n, a - n, color);
        }

        private static void AddCircle(VertexHelper vh, Vector2 center, float radius, Color color, int segments = 18)
        {
            if (radius <= 0.01f) return;
            int centerIndex = vh.currentVertCount;
            vh.AddVert(new Vector3(center.x, center.y, 0f), color, Vector2.zero);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector2 p = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                vh.AddVert(new Vector3(p.x, p.y, 0f), color, Vector2.zero);
            }
            for (int i = 0; i < segments; i++)
            {
                vh.AddTriangle(centerIndex, centerIndex + 1 + i, centerIndex + 2 + i);
            }
        }
    }
}
