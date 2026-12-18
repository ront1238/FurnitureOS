using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using FurnitureOS.Core;
using FurnitureOS.Geometry;
using FurnitureOS.Measurements;
using FurnitureOS.Objects;
using FurnitureOS.Projects;

namespace FurnitureOS.UI
{
    /// <summary>
    /// 3D-визуализация помещения: пол (триангуляция контура), стены, объекты-примитивы
    /// (параллелепипеды и цилиндры для труб), объёмные подписи размеров.
    /// Координаты помещения в миллиметрах переводятся в метры Unity (×0.001).
    /// </summary>
    public class RoomSceneView : MonoBehaviour
    {
        private const float MmToM = 0.001f;

        private AppServices ctx;
        private UiPalette palette;
        private ProjectData project;
        private Transform contentRoot;
        private readonly List<TextMesh> labels = new List<TextMesh>();

        public Camera TargetCamera;
        public Vector3 RoomCenterMeters { get; private set; }
        public float InitialFocusDistanceMeters { get; private set; }
        public float MinFocusDistanceMeters { get; private set; }
        public float MaxFocusDistanceMeters { get; private set; }

        public void Initialize(AppServices context)
        {
            ctx = context;
        }

        public void Build(ProjectData projectData, UiPalette uiPalette, bool showDimensions, Camera targetCamera)
        {
            project = projectData;
            palette = uiPalette;
            TargetCamera = targetCamera;

            contentRoot = new GameObject("RoomContent").transform;
            contentRoot.SetParent(transform, false);

            CreateSun();
            ComputeFocus();

            BuildFloor();
            BuildWalls();
            BuildObjects();
            if (showDimensions) BuildLabels();
        }

        private void CreateSun()
        {
            var sunGo = new GameObject("PreviewSun");
            sunGo.transform.SetParent(transform, false);
            sunGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            var light = sunGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.98f, 0.95f, 1f);
            light.intensity = palette.Theme == Core.AppTheme.Dark ? 1.25f : 1.12f;
            light.shadows = LightShadows.None;
        }

        private void ComputeFocus()
        {
            Rect bounds = RoomGeometryMath.ComputeBoundsXZ(project.Room.Points);
            float width = Mathf.Max(0.1f, bounds.width * MmToM);
            float depth = Mathf.Max(0.1f, bounds.height * MmToM);
            float height = Mathf.Max(0.1f, project.Room.HeightMm * MmToM);

            RoomCenterMeters = new Vector3(
                (bounds.x + bounds.width * 0.5f) * MmToM,
                height * 0.42f,
                (bounds.y + bounds.height * 0.5f) * MmToM);
            float diagonal = Mathf.Sqrt(width * width + depth * depth + height * height);
            InitialFocusDistanceMeters = Mathf.Clamp(diagonal * 1.12f, 2.8f, 26f);
            MinFocusDistanceMeters = Mathf.Max(0.7f, diagonal * 0.16f);
            MaxFocusDistanceMeters = diagonal * 3.4f + 2f;
        }

        private void BuildFloor()
        {
            List<RoomPoint> points = project.Room.Points;
            var polygonMeters = new List<Vector2>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                polygonMeters.Add(new Vector2(points[i].X * MmToM, points[i].Z * MmToM));
            }

            List<int> tris = PolygonTriangulator.Triangulate(polygonMeters);
            if (tris.Count == 0) return;

            var vertices = new Vector3[polygonMeters.Count];
            var uvs = new Vector2[polygonMeters.Count];
            var normals = new Vector3[polygonMeters.Count];
            for (int i = 0; i < polygonMeters.Count; i++)
            {
                vertices[i] = new Vector3(polygonMeters[i].x, 0f, polygonMeters[i].y);
                uvs[i] = polygonMeters[i];
                normals[i] = Vector3.up;
            }

            // Триангулятор выдаёт обход против часовой стрелки в координатах (X, Z).
            // Для нормали вверх (+Y) в Unity порядок вершин треугольника меняется на обратный.
            var triangles = new int[tris.Count];
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                triangles[i] = tris[i];
                triangles[i + 1] = tris[i + 2];
                triangles[i + 2] = tris[i + 1];
            }

            var mesh = new Mesh { name = "FloorMesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.normals = normals;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();

            var go = new GameObject("Floor");
            go.transform.SetParent(contentRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ctx.Materials.GetLit(palette.Floor3D, false);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void BuildWalls()
        {
            if (!project.Room.HasHeight) return;
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(project.Room);
            if (walls.Count == 0) return;

            float height = project.Room.HeightMm * MmToM;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            for (int i = 0; i < walls.Count; i++)
            {
                RoomWall wall = walls[i];
                Vector3 a = new Vector3(wall.Start.x * MmToM, 0f, wall.Start.y * MmToM);
                Vector3 b = new Vector3(wall.End.x * MmToM, 0f, wall.End.y * MmToM);
                Vector3 up = Vector3.up * height;
                Vector3 normal = new Vector3(wall.InwardNormal.x, 0f, wall.InwardNormal.y);
                float length = wall.LengthMm * MmToM;

                int start = vertices.Count;
                vertices.Add(a);          // 0: низ начало
                vertices.Add(b);          // 1: низ конец
                vertices.Add(b + up);     // 2: верх конец
                vertices.Add(a + up);     // 3: верх начало
                for (int k = 0; k < 4; k++) normals.Add(normal);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(length, 0f));
                uvs.Add(new Vector2(length, height));
                uvs.Add(new Vector2(0f, height));

                // Порядок (0,1,2) и (0,2,3) даёт лицевую грань, смотрящую внутрь помещения.
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            var mesh = new Mesh { name = "WallsMesh" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();

            var go = new GameObject("Walls");
            go.transform.SetParent(contentRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            // Двусторонний материал: стены видны и снаружи (режим «домика без крыши»), и изнутри.
            renderer.sharedMaterial = ctx.Materials.GetLit(palette.Wall3D, true);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void BuildObjects()
        {
            RoomGeometryData room = project.Room;
            for (int i = 0; i < project.Objects.Count; i++)
            {
                RoomObjectData obj = project.Objects[i];
                ObjectTypeDefinition def = ctx.Objects.GetDefinition(obj.Type);
                Material material = ctx.Materials.GetLit(def.GetColor(), false);

                Vector3 position = obj.PositionMm * MmToM;
                float yaw = ObjectAttachmentMath.GetYawDegrees(obj, room);
                GameObject go;

                if (MeasurementService.IsPipe(obj))
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    float diameter = Mathf.Max(obj.DiameterMm, 1f) * MmToM;
                    if (MeasurementService.IsPipeHorizontal(obj))
                    {
                        // Горизонтальная труба: ось цилиндра вдоль локальной оси X (вдоль стены).
                        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, 90f);
                        go.transform.localScale = new Vector3(diameter, obj.WidthMm * MmToM * 0.5f, diameter);
                    }
                    else
                    {
                        go.transform.rotation = Quaternion.identity;
                        go.transform.localScale = new Vector3(diameter, obj.HeightMm * MmToM * 0.5f, diameter);
                    }
                }
                else
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    go.transform.localScale = new Vector3(
                        Mathf.Max(obj.WidthMm, 1f) * MmToM,
                        Mathf.Max(obj.HeightMm, 1f) * MmToM,
                        Mathf.Max(obj.DepthMm, 1f) * MmToM);
                }

                go.name = "Object_" + obj.Name;
                go.transform.SetParent(contentRoot, false);
                go.transform.position = position;
                var collider = go.GetComponent<Collider>();
                if (collider != null) Destroy(collider);
                var renderer = go.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }
        }

        private void BuildLabels()
        {
            List<RoomWall> walls = RoomGeometryMath.BuildWalls(project.Room);
            float heightM = project.Room.HeightMm * MmToM;
            for (int i = 0; i < walls.Count; i++)
            {
                RoomWall wall = walls[i];
                if (wall.LengthMm < 300f) continue;
                Vector3 mid = new Vector3(wall.Midpoint.x * MmToM, heightM * 0.5f, wall.Midpoint.y * MmToM);
                Vector3 outward = new Vector3(-wall.InwardNormal.x, 0f, -wall.InwardNormal.y);
                AddLabel(MeasurementService.FormatMm(wall.LengthMm), mid + outward * 0.16f, 64, 0.03f);
            }

            for (int i = 0; i < project.Objects.Count; i++)
            {
                RoomObjectData obj = project.Objects[i];
                string size = MeasurementService.ObjectSizeText(obj);
                Vector3 position = new Vector3(
                    obj.PositionMm.x * MmToM,
                    (obj.PositionMm.y + obj.HeightMm * 0.5f + 130f) * MmToM,
                    obj.PositionMm.z * MmToM);
                AddLabel(obj.Name + "\n" + size, position, 52, 0.024f);
            }
        }

        private void AddLabel(string text, Vector3 worldPosition, int fontSize, float characterSize)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(contentRoot, false);
            go.transform.position = worldPosition;
            var textMesh = go.AddComponent<TextMesh>();
            textMesh.font = UiKit.GetFont();
            textMesh.fontSize = fontSize;
            textMesh.characterSize = characterSize;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.alignment = TextAlignment.Center;
            textMesh.color = palette.Label3D;
            textMesh.lineSpacing = 0.92f;
            textMesh.richText = false;
            textMesh.text = text;
            labels.Add(textMesh);
        }

        private void LateUpdate()
        {
            if (TargetCamera == null) return;
            Vector3 cameraPosition = TargetCamera.transform.position;
            for (int i = 0; i < labels.Count; i++)
            {
                TextMesh label = labels[i];
                if (label == null) continue;
                Vector3 toCamera = cameraPosition - label.transform.position;
                if (toCamera.sqrMagnitude < 0.0001f) continue;
                // Текст TextMesh читается со стороны локальной оси -Z, поэтому +Z направляем от камеры.
                label.transform.rotation = Quaternion.LookRotation(-toCamera.normalized, Vector3.up);
            }
        }
    }
}
