using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Строит геометрию дороги по готовому пути: два ряда вершин (левая и правая кромка), UV вдоль пути,
    /// нормаль вверх, Y из <see cref="ITerrainSampler"/>.
    /// РЕШЕНИЕ ПО ПОТОКАМ: тяжёлая математика идёт в фоне, а выделение буферов и запись в меш — в main
    /// thread. Замер дал 1.28 мс на ребро, и на первом пересчёте графа это 46 мс в кадре — рывок.
    /// Разделение обязательно: <c>Mesh.AllocateWritableMeshData</c> из фона бросает
    /// "can only be called from the main thread" (проверено на стриминге чанков), а размер пути заранее
    /// неизвестен, поэтому буферы выделяются по факту и заполняются копированием готовых массивов
    /// (memcpy ~60 КБ — микросекунды против 1.28 мс расчёта).
    /// </summary>
    public static class RoadMeshBuilder
    {
        private static readonly ProfilerMarker GeometryMarker = new ProfilerMarker("RoadMeshBuilder.Geometry");
        private static readonly ProfilerMarker BlitMarker = new ProfilerMarker("RoadMeshBuilder.Blit");
        private static readonly ProfilerMarker MeshMarker = new ProfilerMarker("RoadMeshBuilder.BuildRoadMesh");

        /// <summary>Шаг короче этого считается вырожденным: направление по нему не определено.</summary>
        public const float MinSegmentLength = 0.01f;

        /// <summary>Число вершин меша дороги: 6 вершин на сегмент, свои у каждой грани (faceted).</summary>
        public static int VertexCountFor(int pointCount) => pointCount < 2 ? 0 : (pointCount - 1) * 6;

        /// <summary>Число индексов меша дороги: последовательность 0..N-1, вершины не шарятся.</summary>
        public static int IndexCountFor(int pointCount) => VertexCountFor(pointCount);

        /// <summary>Готовая геометрия дороги: позиции вершин, их UV и границы меша.</summary>
        public struct Geometry
        {
            /// <summary>Позиции вершин в мировых координатах; 6 на каждый сегмент пути.</summary>
            public Vector3[] Positions;
            /// <summary>UV вершин: U накапливается вдоль пути, V = 0 у левой кромки и 1 у правой.</summary>
            public Vector2[] Uvs;
            /// <summary>Объём меша, посчитанный вместе с вершинами.</summary>
            public Bounds Bounds;
            /// <summary>Число треугольников: два на каждый сегмент пути.</summary>
            public int TriangleCount;
            /// <summary>Время расчёта геометрии в миллисекундах.</summary>
            public float BuildMs;
        }

        /// <summary>
        /// Считает геометрию дороги. Вызывается из ФОНОВОГО потока: только математика и managed-массивы,
        /// ни одного UnityEngine.Object. false — путь вырожден, геометрия не построена.
        /// </summary>
        public static bool BuildGeometry(List<Vector3> path, RoadConfig cfg, ITerrainSampler terrain, float lift,
            out Geometry geometry)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (terrain == null) throw new ArgumentNullException(nameof(terrain));
            geometry = default;

            if (path == null || path.Count < 2) return false;
            if (path.Count > RoadPathSmoother.MaxPoints) return false;

            long startTicks = Stopwatch.GetTimestamp();

            using (GeometryMarker.Auto())
            {
                int pointCount = path.Count;
                int vertexCount = VertexCountFor(pointCount);

                var positions = new Vector3[vertexCount];
                var uvs = new Vector2[vertexCount];

                float halfWidth = cfg.Width * 0.5f;
                float uvScale = cfg.UvScale > 0f ? cfg.UvScale : 1f;
                float uTile = cfg.UvTiling.x;
                float vTile = cfg.UvTiling.y;
                float yOffset = cfg.YOffset;

                Vector3 min = Vector3.positiveInfinity;
                Vector3 max = Vector3.negativeInfinity;

                int v = 0;
                float u = 0f;

                // Высоты кромок переносятся из сегмента в сегмент: точка i сэмплится один раз,
                // а не дважды (как конец предыдущего и как начало следующего).
                float leftY = 0f;
                float rightY = 0f;

                // ПОРЯДОК ОБХОДА ЗАФИКСИРОВАН: for (int i = 0; i < n; i++). Он задаёт порядок вершин
                // и потому детерминизм меша — менять нельзя.
                for (int i = 0; i < pointCount - 1; i++)
                {
                    Vector3 p0 = path[i];
                    Vector3 p1 = path[i + 1];

                    // Направление — ЦЕНТРАЛЬНАЯ разность (next - prev), а не next - current: на повороте
                    // кромка ломается симметрично, и дорога не закручивается в одну сторону.
                    Vector3 side0 = Perp(Direction(path, i));
                    Vector3 side1 = Perp(Direction(path, i + 1));

                    // Подъём пересечений не применяется к первой и последней точке: они указывают
                    // в центр площадки POI, и приподнятый конец оторвался бы от площадки.
                    float lift0 = i == 0 ? 0f : lift;
                    float lift1 = i + 1 == pointCount - 1 ? 0f : lift;

                    if (i == 0) SampleEdgeHeights(p0, side0, halfWidth, terrain, yOffset + lift0, out leftY, out rightY);
                    SampleEdgeHeights(p1, side1, halfWidth, terrain, yOffset + lift1,
                        out float nextLeftY, out float nextRightY);

                    // Кромки: p ± side * width * 0.5. Свой боковой вектор у каждого конца: с общим
                    // на повороте полотно «сложилось» бы внутрь и сузилось. Высота берётся ПО КРОМКЕ:
                    // на склоне кромки разнесены на ширину дороги, и общая высота утопила бы одну из них.
                    var a = new Vector3(p0.x - side0.x * halfWidth, leftY, p0.z - side0.z * halfWidth);
                    var b = new Vector3(p1.x - side1.x * halfWidth, nextLeftY, p1.z - side1.z * halfWidth);
                    var c = new Vector3(p0.x + side0.x * halfWidth, rightY, p0.z + side0.z * halfWidth);
                    var d = new Vector3(p1.x + side1.x * halfWidth, nextRightY, p1.z + side1.z * halfWidth);

                    float step = XzDistance(p0, p1) / uvScale;
                    float u0 = u * uTile;
                    float u1 = (u + step) * uTile;

                    // Обход (a, c, b) и (b, c, d) даёт положительный Y векторного произведения —
                    // проверено тестом RoadMeshTests. Обратный порядок сделал бы дорогу невидимой:
                    // материал непрозрачный, Cull Back.
                    WriteVertex(positions, uvs, ref v, a, u0, 0f, vTile);
                    WriteVertex(positions, uvs, ref v, c, u0, 1f, vTile);
                    WriteVertex(positions, uvs, ref v, b, u1, 0f, vTile);
                    WriteVertex(positions, uvs, ref v, b, u1, 0f, vTile);
                    WriteVertex(positions, uvs, ref v, c, u0, 1f, vTile);
                    WriteVertex(positions, uvs, ref v, d, u1, 1f, vTile);

                    Encapsulate(ref min, ref max, a);
                    Encapsulate(ref min, ref max, b);
                    Encapsulate(ref min, ref max, c);
                    Encapsulate(ref min, ref max, d);

                    // U копится вдоль пути: текстура тайлится, а не растягивается на всю дорогу.
                    // Перепад высот в длину не входит — иначе UV «плыл» бы на склонах.
                    u += step;
                    leftY = nextLeftY;
                    rightY = nextRightY;
                }

                geometry.Positions = positions;
                geometry.Uvs = uvs;
                geometry.Bounds = new Bounds((min + max) * 0.5f, max - min);
                geometry.TriangleCount = (pointCount - 1) * 2;
            }

            geometry.BuildMs = (float)((Stopwatch.GetTimestamp() - startTicks) * 1000d / Stopwatch.Frequency);
            LastBuildMs = geometry.BuildMs;
            LastTriangleCount = geometry.TriangleCount;
            return true;
        }

        /// <summary>
        /// Переносит готовую геометрию в нативные буферы меша: позиции, UV, нормали вверх и индексы 0..N-1.
        /// Только main thread — буферы выделяются <c>Mesh.AllocateWritableMeshData</c>.
        /// </summary>
        public static void Blit(in Geometry geometry, NativeMeshData buffers)
        {
            if (buffers == null) throw new ArgumentNullException(nameof(buffers));

            Vector3[] positions = geometry.Positions;
            if (positions == null) throw new ArgumentException("Геометрия не построена", nameof(geometry));
            if (buffers.VertexCount != positions.Length)
                throw new ArgumentException("Буфер не совпал размером с геометрией", nameof(buffers));

            using (BlitMarker.Auto())
            {
                NativeArray<Vertex> vertices = buffers.Vertices;
                Vector2[] uvs = geometry.Uvs;

                for (int i = 0; i < positions.Length; i++)
                {
                    Vertex vertex;
                    vertex.Position = new float3(positions[i].x, positions[i].y, positions[i].z);
                    vertex.Normal = new float3(0f, 1f, 0f);
                    // Цвет белый: текстура дороги не тонируется биомом, в отличие от террейна.
                    vertex.Color = new Color32(255, 255, 255, 255);
                    vertex.Uv = new float2(uvs[i].x, uvs[i].y);
                    vertices[i] = vertex;
                }

                // ИНДЕКСЫ ЗАПОЛНЯЮТСЯ ДО SetSubMesh: SetSubMesh валидирует индексный буфер сразу
                // и на неинициализированной памяти падает с "Index buffer element #0 is out of bounds".
                buffers.FillSequentialIndices();
                buffers.SetSingleSubMesh();
            }
        }

        /// <summary>
        /// Создаёт меш дороги целиком в main thread: обёртка над <see cref="BuildGeometry"/> и
        /// <see cref="Blit"/> для тестов и отладки. В сцене меши берутся из <see cref="RoadSegmentPool"/>.
        /// </summary>
        public static Mesh BuildRoadMesh(List<Vector3> path, RoadConfig cfg, ITerrainSampler terrain) =>
            BuildRoadMesh(path, cfg, terrain, 0f);

        /// <summary>То же, но дорога приподнята на <paramref name="lift"/>: так разводятся пересечения.</summary>
        public static Mesh BuildRoadMesh(List<Vector3> path, RoadConfig cfg, ITerrainSampler terrain, float lift)
        {
            using (MeshMarker.Auto())
            {
                if (!BuildGeometry(path, cfg, terrain, lift, out Geometry geometry)) return null;

                NativeMeshData buffers = NativeMeshData.Allocate(geometry.Positions.Length, geometry.Positions.Length);
                var mesh = new Mesh { name = "RoadMesh" };
                try
                {
                    Blit(geometry, buffers);
                    buffers.ApplyTo(mesh);
                    mesh.bounds = geometry.Bounds;
                    return mesh;
                }
                catch
                {
                    buffers.Dispose();
                    UnityEngine.Object.DestroyImmediate(mesh);
                    throw;
                }
            }
        }

        /// <summary>Время последнего расчёта геометрии в миллисекундах, для отчёта и теста.</summary>
        public static float LastBuildMs { get; private set; }

        /// <summary>Число треугольников последней построенной дороги.</summary>
        public static int LastTriangleCount { get; private set; }

        /// <summary>Направление пути в точке i центральной разностью; на концах — по крайнему сегменту.</summary>
        public static Vector3 Direction(List<Vector3> path, int i)
        {
            Vector3 previous = path[i > 0 ? i - 1 : i];
            Vector3 next = path[i < path.Count - 1 ? i + 1 : i];
            var dir = new Vector3(next.x - previous.x, 0f, next.z - previous.z);

            // Совпавшие точки дают нулевое направление: берётся ближайший ненулевой сегмент,
            // иначе боковой вектор выродился бы и полотно схлопнулось в линию.
            if (dir.sqrMagnitude >= MinSegmentLength * MinSegmentLength) return dir.normalized;

            if (i > 0)
            {
                var back = new Vector3(path[i].x - path[i - 1].x, 0f, path[i].z - path[i - 1].z);
                if (back.sqrMagnitude >= MinSegmentLength * MinSegmentLength) return back.normalized;
            }

            if (i < path.Count - 1)
            {
                var forward = new Vector3(path[i + 1].x - path[i].x, 0f, path[i + 1].z - path[i].z);
                if (forward.sqrMagnitude >= MinSegmentLength * MinSegmentLength) return forward.normalized;
            }

            return Vector3.forward;
        }

        /// <summary>Боковой вектор cross(dir, up); вырожденный случай даёт ось X.</summary>
        public static Vector3 Perp(Vector3 dir)
        {
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            return side.sqrMagnitude > 1e-8f ? side.normalized : Vector3.right;
        }

        /// <summary>Длина шага по XZ: высота в длину дороги не входит, иначе UV зависел бы от рельефа.</summary>
        private static float XzDistance(Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Высоты левой и правой кромки точки пути. Сэмплится КАЖДАЯ КРОМКА, а не осевая линия:
        /// на склоне кромки разнесены на ширину дороги, и общая высота утопила бы одну из них в рельеф.
        /// </summary>
        private static void SampleEdgeHeights(Vector3 point, Vector3 side, float halfWidth, ITerrainSampler terrain,
            float yOffset, out float leftY, out float rightY)
        {
            leftY = terrain.SampleHeight(point.x - side.x * halfWidth, point.z - side.z * halfWidth) + yOffset;
            rightY = terrain.SampleHeight(point.x + side.x * halfWidth, point.z + side.z * halfWidth) + yOffset;
        }

        /// <summary>Пишет вершину дороги: V = 0 у левой кромки, 1 у правой, U — вдоль пути.</summary>
        private static void WriteVertex(Vector3[] positions, Vector2[] uvs, ref int index, Vector3 position,
            float u, float v, float vTile)
        {
            positions[index] = position;
            uvs[index] = new Vector2(u, v * vTile);
            index++;
        }

        /// <summary>Расширяет накопленный объём меша точкой; bounds считаются вручную, без RecalculateBounds.</summary>
        private static void Encapsulate(ref Vector3 min, ref Vector3 max, Vector3 point)
        {
            if (point.x < min.x) min.x = point.x;
            if (point.y < min.y) min.y = point.y;
            if (point.z < min.z) min.z = point.z;
            if (point.x > max.x) max.x = point.x;
            if (point.y > max.y) max.y = point.y;
            if (point.z > max.z) max.z = point.z;
        }
    }
}
