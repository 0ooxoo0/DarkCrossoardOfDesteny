using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Фоновая генерация данных чанка; plain class, вызывается из фонового потока.</summary>
    public class TerrainGenerator
    {
        private static readonly ProfilerMarker GenerateMarker = new ProfilerMarker("TerrainGenerator.GenerateChunk");

        // Буфер окна POI потоковый: генераций в полёте несколько, и общий список
        // на два потока — это гонка и «плавающие» площадки.
        [ThreadStatic] private static List<POI> _poiWindow;

        // Буфер весов тоже потоковый. Генератор один на ChunkManager, а фоновых генераций
        // в полёте до processorCount-1: общий массив на два потока давал бы перемешанные веса
        // биомов, а с ними — плавающие цвета вершин и плотность растительности.
        [ThreadStatic] private static float[] _weights;

        private HeightField _heightField;

        /// <summary>Инициализирует генератор источником высот и весов.</summary>
        public void Initialize(HeightField heightField)
        {
            _heightField = heightField != null ? heightField : throw new ArgumentNullException(nameof(heightField));
        }

        /// <summary>
        /// Генерирует высоты, веса биомов и границы чанка, детерминированно по сиду.
        /// Буфер приходит снаружи (<see cref="ChunkDataPool"/>): генератор не владеет памятью и не аллоцирует,
        /// а время жизни буфера определяет вызывающий — там же, где чанк выгружается.
        /// </summary>
        public void GenerateChunk(ChunkData into, WorldConfig cfg, BiomeConfig[] biomes, POIConfig poiCfg, POIManager poi)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (biomes == null || biomes.Length == 0) throw new ArgumentException("Нужен хотя бы один биом", nameof(biomes));

            HeightField heightField = _heightField != null ? _heightField : throw new InvalidOperationException("TerrainGenerator.Initialize не вызывался");

            int size = cfg.ChunkSize;
            int gridSize = size + 1;
            int stride = gridSize * gridSize;
            int biomeCount = biomes.Length;

            if (into.ChunkSize != size)
                throw new ArgumentException("ChunkData и WorldConfig расходятся по chunkSize", nameof(into));
            if (into.BiomeCount != biomeCount)
                throw new ArgumentException("ChunkData и список биомов расходятся по числу биомов", nameof(into));

            ChunkData data = into;
            ChunkCoord coord = data.Coord;

            if (_weights == null || _weights.Length != biomeCount) _weights = new float[biomeCount];

            Vector3 origin = coord.ToWorldOrigin(size);
            float[] heights = data.Heights;
            float[] biomeWeights = data.BiomeWeights;

            // Окно POI 3x3 вокруг генерируемого чанка собирается ДО расчёта высот: SampleHeight
            // должен видеть площадки, иначе растительность и меш получат высоту без flattening.
            // Порядок обхода окна фиксирован внутри CollectPOIs (for z, затем for x).
            CollectPoiWindow(coord, poi);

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
        }

        /// <summary>
        /// Собирает POI окна 3x3 чанка вокруг генерируемого. Результат нужен не вызывающему,
        /// а внутреннему окну <see cref="POIManager"/>: по нему flattening находит площадку без перебора клеток.
        /// </summary>
        private static void CollectPoiWindow(ChunkCoord coord, POIManager poi)
        {
            if (poi == null) return;

            List<POI> window = _poiWindow;
            if (window == null)
            {
                window = new List<POI>(64);
                _poiWindow = window;
            }

            window.Clear();
            poi.CollectPOIs(coord, 1, window);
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
