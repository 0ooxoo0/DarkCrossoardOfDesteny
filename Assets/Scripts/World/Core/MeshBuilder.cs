using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkCrossroad.World
{
    /// <summary>Заполняет MeshData террейна: faceted-вершины, ручные нормали, vertex colors.</summary>
    public static class MeshBuilder
    {
        private static readonly ProfilerMarker BuildMarker = new ProfilerMarker("MeshBuilder.BuildTerrainMeshData");

        /// <summary>Число вершин меша террейна: 6 вершин на квад, по 3 на каждую из двух граней.</summary>
        public static int VertexCountFor(int chunkSize) => chunkSize * chunkSize * 6;

        /// <summary>Число индексов меша террейна: последовательность 0..N-1, вершины не шарятся.</summary>
        public static int IndexCountFor(int chunkSize) => chunkSize * chunkSize * 6;

        /// <summary>
        /// Заполняет MeshData чанка террейна, 3 вершины на грань.
        /// ПОРЯДОК ОБХОДА ЗАФИКСИРОВАН: for (z = 0; z &lt; size; z++) for (x = 0; x &lt; size; x++).
        /// Он влияет на порядок вершин и потому на детерминизм — менять нельзя.
        /// Буферы уже выделены вызывающим через <see cref="NativeMeshData.Allocate"/>.
        /// </summary>
        public static void BuildTerrainMeshData(ChunkData data, WorldConfig cfg, NativeMeshData buffers)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (buffers == null) throw new ArgumentNullException(nameof(buffers));

            int size = cfg.ChunkSize;
            if (data.ChunkSize != size)
                throw new ArgumentException("ChunkData и WorldConfig расходятся по chunkSize", nameof(data));

            Mesh.MeshData meshData = buffers.Data;

            using (BuildMarker.Auto())
            {
                BiomeConfig[] biomes = cfg.BiomeConfigs;
                int biomeCount = data.BiomeCount;
                int stride = data.WeightStride;
                int gridSize = data.GridSize;
                float uvScale = cfg.TerrainUvScale;

                Vector3 origin = data.Coord.ToWorldOrigin(size);
                float[] heights = data.Heights;
                float[] weights = data.BiomeWeights;

                NativeArray<Vertex> vertices = meshData.GetVertexData<Vertex>(0);
                int vertexCount = vertices.Length;

                int v = 0;
                for (int z = 0; z < size; z++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        // Углы квада: a = (x, z), b = (x, z+1), c = (x+1, z), d = (x+1, z+1).
                        // Проверено на живом Unity: cross(b - a, c - a) смотрит в +Y,
                        // то есть треугольник (a, b, c) обходится против часовой стрелки при взгляде сверху.
                        int ia = z * gridSize + x;
                        int ib = (z + 1) * gridSize + x;
                        int ic = z * gridSize + x + 1;
                        int id = (z + 1) * gridSize + x + 1;

                        // Позиции ЛОКАЛЬНЫЕ (0..size): мировое смещение даёт transform.position чанка.
                        // Если писать сюда мировые координаты, чанк уедет на удвоенный origin,
                        // а bounds меша перестанут совпадать с локальным пространством объекта.
                        var pa = new float3(x, heights[ia], z);
                        var pb = new float3(x, heights[ib], z + 1);
                        var pc = new float3(x + 1, heights[ic], z);
                        var pd = new float3(x + 1, heights[id], z + 1);

                        // UV берутся от МИРОВЫХ координат, иначе текстура повторялась бы в каждом чанке.
                        float wx = origin.x;
                        float wz = origin.z;
                        WriteTriangle(vertices, ref v, pa, pb, pc, ColorAt(weights, biomes, biomeCount, stride, ia), uvScale, wx, wz);
                        // Цвет второй грани берётся в общем для неё узле d, иначе квад был бы окрашен неравномерно.
                        WriteTriangle(vertices, ref v, pb, pd, pc, ColorAt(weights, biomes, biomeCount, stride, id), uvScale, wx, wz);
                    }
                }

                var desc = new SubMeshDescriptor(0, vertexCount, MeshTopology.Triangles)
                {
                    baseVertex = 0,
                    firstVertex = 0,
                    vertexCount = vertexCount,
                };

                // ИНДЕКСЫ ЗАПОЛНЯЮТСЯ ДО SetSubMesh: SetSubMesh валидирует индексный буфер сразу
                // (проверено на живом Unity: заполнение после него даёт "Index buffer element #0
                // is out of bounds", потому что в буфере ещё лежит неинициализированная память).
                buffers.FillSequentialIndices();
                meshData.SetSubMesh(0, desc, MeshUpdateFlags.Default);
            }
        }

        // Заполнение MeshData дороги живёт в RoadMeshBuilder: у дороги свой вершинный формат обхода
        // (два ряда кромок вместо квадов сетки) и свои UV вдоль пути. Здесь заглушки нет намеренно:
        // BuildRoadMeshData дублировал бы M4c и вводил в заблуждение.

        /// <summary>Записывает три вершины одной грани с общей нормалью и UV от мировых координат.</summary>
        private static void WriteTriangle(NativeArray<Vertex> vertices, ref int v, float3 a, float3 b, float3 c, Color32 color, float uvScale, float originX, float originZ)
        {
            float3 edge1 = b - a;
            float3 edge2 = c - a;
            float3 cross = math.cross(edge1, edge2);
            // Вырожденная грань (совпавшие высоты по трём точкам) даёт нулевую нормаль — берётся вертикаль.
            float lengthSq = math.lengthsq(cross);
            float3 normal = lengthSq > 1e-12f ? cross * math.rsqrt(lengthSq) : new float3(0f, 1f, 0f);

            vertices[v] = MakeVertex(a, normal, color, uvScale, originX, originZ);
            vertices[v + 1] = MakeVertex(b, normal, color, uvScale, originX, originZ);
            vertices[v + 2] = MakeVertex(c, normal, color, uvScale, originX, originZ);
            v += 3;
        }

        /// <summary>Собирает вершину: позиция локальная, UV — мировые координаты, делённые на масштаб.</summary>
        private static Vertex MakeVertex(float3 position, float3 normal, Color32 color, float uvScale, float originX, float originZ)
        {
            float inv = uvScale > 0f ? 1f / uvScale : 1f;
            Vertex vertex;
            vertex.Position = position;
            vertex.Normal = normal;
            vertex.Uv = new float2((originX + position.x) * inv, (originZ + position.z) * inv);
            vertex.Color = color;
            return vertex;
        }

        /// <summary>Смешивает цвета земли всех биомов по их весам в узле сетки.</summary>
        private static Color32 ColorAt(float[] weights, BiomeConfig[] biomes, int biomeCount, int stride, int cell)
        {
            float r = 0f, g = 0f, b = 0f, total = 0f;
            for (int i = 0; i < biomeCount; i++)
            {
                float w = weights[i * stride + cell];
                if (w <= 0f) continue;
                BiomeConfig biome = biomes != null && i < biomes.Length ? biomes[i] : null;
                Color c = biome != null ? biome.VertexColorGround : Color.gray;
                r += c.r * w;
                g += c.g * w;
                b += c.b * w;
                total += w;
            }

            if (total > 1e-5f)
            {
                float inv = 1f / total;
                r *= inv;
                g *= inv;
                b *= inv;
            }
            else
            {
                r = g = b = 0.5f;
            }

            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(b * 255f), 0, 255),
                255);
        }
    }
}
