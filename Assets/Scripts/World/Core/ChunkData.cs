using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Результат фоновой генерации чанка; не содержит ссылок на UnityEngine.Object.</summary>
    public class ChunkData
    {
        /// <summary>Координата чанка, к которому относятся данные.</summary>
        public ChunkCoord Coord { get; private set; }
        /// <summary>Высоты сетки (size+1)^2, row-major, индекс z * (size+1) + x.</summary>
        public float[] Heights { get; }
        /// <summary>Веса биомов плоским массивом [biomeCount * (size+1)^2], биом-мажорный порядок.</summary>
        public float[] BiomeWeights { get; }
        /// <summary>Индекс доминирующего биома в центре чанка.</summary>
        public int DominantBiome { get; set; }
        /// <summary>Минимальная высота чанка в метрах.</summary>
        public float MinHeight { get; set; }
        /// <summary>Максимальная высота чанка в метрах.</summary>
        public float MaxHeight { get; set; }
        /// <summary>Границы чанка для отсечения и применения меша.</summary>
        public Bounds Bounds { get; set; }
        /// <summary>Номер версии данных, растёт при повторной генерации чанка.</summary>
        public int Version { get; set; }
        /// <summary>Нативные буферы меша, заполненные в фоне; применяются и освобождаются в main thread.</summary>
        public NativeMeshData MeshData { get; set; }
        /// <summary>Размер чанка в метрах, для которого выделены буферы.</summary>
        public int ChunkSize { get; }
        /// <summary>Число биомов, для которых выделены веса.</summary>
        public int BiomeCount { get; }
        /// <summary>Число вершин сетки по одной оси: chunkSize + 1.</summary>
        public int GridSize => ChunkSize + 1;
        /// <summary>Число элементов одной карты весов биома.</summary>
        public int WeightStride => GridSize * GridSize;

        /// <summary>Выделяет буферы под сетку чанка и заданное число биомов.</summary>
        public ChunkData(int chunkSize, int biomeCount)
        {
            if (chunkSize < 1) throw new ArgumentOutOfRangeException(nameof(chunkSize));
            if (biomeCount < 1) throw new ArgumentOutOfRangeException(nameof(biomeCount));

            ChunkSize = chunkSize;
            BiomeCount = biomeCount;
            Coord = new ChunkCoord(0, 0);
            Heights = new float[GridSize * GridSize];
            BiomeWeights = new float[biomeCount * GridSize * GridSize];
            MinHeight = 0f;
            MaxHeight = 0f;
            DominantBiome = 0;
            Version = 0;
        }

        /// <summary>Переиспользует буферы под новую координату без перевыделения памяти.</summary>
        public void Reset(ChunkCoord coord)
        {
            Coord = coord;
            Version++;
            MinHeight = float.MaxValue;
            MaxHeight = float.MinValue;
            DominantBiome = 0;
            // Содержимое массивов не чистится: генератор заполняет все элементы сетки и все веса.
        }

        /// <summary>Индекс элемента сетки по локальным x и z.</summary>
        public static int Index(int chunkSize, int x, int z) => z * (chunkSize + 1) + x;

        /// <summary>Индекс элемента сетки по локальным x и z для буферов этого чанка.</summary>
        public int Index(int x, int z) => z * GridSize + x;
    }
}
