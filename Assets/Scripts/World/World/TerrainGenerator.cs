using System;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Фоновая генерация данных чанка; plain class, вызывается из фонового потока.</summary>
    public class TerrainGenerator
    {
        private static readonly ProfilerMarker GenerateMarker = new ProfilerMarker("TerrainGenerator.GenerateChunk");

        private float[] _weights;
        private HeightField _heightField;

        /// <summary>Инициализирует генератор источником высот и весов.</summary>
        public void Initialize(HeightField heightField)
        {
            _heightField = heightField != null ? heightField : throw new ArgumentNullException(nameof(heightField));
        }

        /// <summary>Генерирует высоты, веса биомов и границы чанка, детерминированно по сиду.</summary>
        public ChunkData GenerateChunk(ChunkCoord coord, WorldConfig cfg, BiomeConfig[] biomes, POIConfig poiCfg, POIManager poi)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (biomes == null || biomes.Length == 0) throw new ArgumentException("Нужен хотя бы один биом", nameof(biomes));

            HeightField heightField = _heightField != null ? _heightField : throw new InvalidOperationException("TerrainGenerator.Initialize не вызывался");

            int size = cfg.ChunkSize;
            int gridSize = size + 1;
            int stride = gridSize * gridSize;
            int biomeCount = biomes.Length;

            var data = new ChunkData(size, biomeCount);
            data.Reset(coord);

            if (_weights == null || _weights.Length != biomeCount) _weights = new float[biomeCount];

            Vector3 origin = coord.ToWorldOrigin(size);
            float[] heights = data.Heights;
            float[] biomeWeights = data.BiomeWeights;

            using (GenerateMarker.Auto())
            {
                float min = float.MaxValue;
                float max = float.MinValue;

                // ПОРЯДОК ОБХОДА ЗАФИКСИРОВАН: for z, затем for x. От него зависит порядок
                // вычислений и, значит, побитовый детерминизм результата.
                for (int z = 0; z <= size; z++)
                {
                    for (int x = 0; x <= size; x++)
                    {
                        // Кромка 65-й вершины сэмплируется по мировым координатам,
                        // поэтому высоты на стыке чанков совпадают без данных соседа.
                        float worldX = origin.x + x;
                        float worldZ = origin.z + z;

                        float height = heightField.SampleHeightAndWeights(worldX, worldZ, _weights);

                        int cell = z * gridSize + x;
                        for (int i = 0; i < biomeCount; i++) biomeWeights[i * stride + cell] = _weights[i];

                        heights[cell] = height;
                        if (height < min) min = height;
                        if (height > max) max = height;
                    }
                }

                data.MinHeight = min;
                data.MaxHeight = max;
                data.DominantBiome = DominantAt(biomeWeights, biomeCount, stride, (size / 2) * gridSize + size / 2);
                data.Bounds = BuildBounds(size, min, max);
            }

            return data;
        }

        /// <summary>Индекс биома с наибольшим весом в узле; при равенстве побеждает меньший индекс.</summary>
        private static int DominantAt(float[] weights, int biomeCount, int stride, int cell)
        {
            int best = 0;
            float bestWeight = -1f;
            for (int i = 0; i < biomeCount; i++)
            {
                float w = weights[i * stride + cell];
                if (w > bestWeight)
                {
                    bestWeight = w;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>
        /// Границы чанка в ЛОКАЛЬНОМ пространстве меша: mesh.bounds обязан быть локальным,
        /// иначе отсечение по Frustum посчитает чанк не там, где он нарисован.
        /// Мировые границы получаются добавлением transform.position чанка.
        /// </summary>
        private static Bounds BuildBounds(int size, float minHeight, float maxHeight)
        {
            float half = size * 0.5f;
            var center = new Vector3(half, (minHeight + maxHeight) * 0.5f, half);
            var extent = new Vector3(size, Mathf.Max(maxHeight - minHeight, 1f), size);
            return new Bounds(center, extent);
        }
    }
}
