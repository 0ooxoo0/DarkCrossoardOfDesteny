using System;
using System.Collections.Generic;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Пул ChunkData: 99 КБ managed на чанк (Heights 16 КБ + BiomeWeights 82 КБ) переиспользуются,
    /// а не выделяются заново на каждый чанк, иначе GC-паузы на каждом круге полёта.
    /// </summary>
    public class ChunkDataPool
    {
        private readonly Stack<ChunkData> _free = new Stack<ChunkData>();
        private int _createdCount;

        /// <summary>Число буферов, лежащих в пуле свободными.</summary>
        public int CountInPool => _free.Count;

        /// <summary>Сколько ChunkData было создано за время работы пула; в цикле стриминга расти не должен.</summary>
        public int CreatedCount => _createdCount;

        /// <summary>
        /// Выдаёт буфер под координату: из пула, если размеры совпали, иначе новый.
        /// Смена chunkSize или числа биомов делает старые буферы непригодными — они не выдаются.
        /// </summary>
        public ChunkData Rent(int chunkSize, int biomeCount, ChunkCoord coord)
        {
            if (chunkSize < 1) throw new ArgumentOutOfRangeException(nameof(chunkSize));
            if (biomeCount < 1) throw new ArgumentOutOfRangeException(nameof(biomeCount));

            while (_free.Count > 0)
            {
                ChunkData candidate = _free.Pop();
                if (candidate.ChunkSize != chunkSize || candidate.BiomeCount != biomeCount) continue;

                candidate.Reset(coord);
                return candidate;
            }

            var created = new ChunkData(chunkSize, biomeCount);
            created.Reset(coord);
            _createdCount++;
            return created;
        }

        /// <summary>
        /// Возвращает буфер в пул. MeshData — нативная память, пул её не касается:
        /// вызывающий обязан освободить или передать её отдельно ДО возврата.
        /// </summary>
        public void Return(ChunkData data)
        {
            if (data == null) return;
            if (data.MeshData != null) throw new InvalidOperationException("ChunkData с живым MeshData возвращается в пул: нативные буферы освобождаются вызывающим");

            _free.Push(data);
        }
    }
}
