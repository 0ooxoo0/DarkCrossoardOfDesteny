using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Целочисленная координата чанка в бесконечной сетке мира.</summary>
    [Serializable]
    public struct ChunkCoord : IEquatable<ChunkCoord>
    {
        /// <summary>Координата чанка по оси X.</summary>
        public int X;
        /// <summary>Координата чанка по оси Z.</summary>
        public int Z;

        /// <summary>Создаёт координату чанка из пары чисел.</summary>
        public ChunkCoord(int x, int z) { X = x; Z = z; }

        /// <summary>Сравнивает координаты по значению.</summary>
        public bool Equals(ChunkCoord other) => X == other.X && Z == other.Z;

        /// <summary>Сравнивает координату с произвольным объектом.</summary>
        public override bool Equals(object obj) => obj is ChunkCoord other && Equals(other);

        /// <summary>Свой детерминированный хеш, без System.HashCode.</summary>
        public override int GetHashCode() => (int)Rng.Hash(0, X, Z, 1);

        /// <summary>Проверяет равенство координат.</summary>
        public static bool operator ==(ChunkCoord a, ChunkCoord b) => a.X == b.X && a.Z == b.Z;

        /// <summary>Проверяет неравенство координат.</summary>
        public static bool operator !=(ChunkCoord a, ChunkCoord b) => a.X != b.X || a.Z != b.Z;

        /// <summary>Возвращает строку вида "(x, z)".</summary>
        public override string ToString() => "(" + X + ", " + Z + ")";

        /// <summary>Мировая позиция угла чанка с минимальными координатами.</summary>
        public Vector3 ToWorldOrigin(int chunkSize) => new Vector3(X * (float)chunkSize, 0f, Z * (float)chunkSize);

        /// <summary>Координата чанка по мировой позиции, корректна для отрицательных значений.</summary>
        public static ChunkCoord FromWorld(float x, float z, int chunkSize) =>
            new ChunkCoord(Rng.FloorDiv(Mathf.FloorToInt(x), chunkSize), Rng.FloorDiv(Mathf.FloorToInt(z), chunkSize));

        /// <summary>Добавляет 4 соседа по сторонам в переданный список без аллокаций.</summary>
        public void Neighbors4(List<ChunkCoord> into)
        {
            if (into == null) return;
            into.Add(new ChunkCoord(X + 1, Z));
            into.Add(new ChunkCoord(X - 1, Z));
            into.Add(new ChunkCoord(X, Z + 1));
            into.Add(new ChunkCoord(X, Z - 1));
        }

        /// <summary>Добавляет 8 соседей вместе с диагональными в переданный список без аллокаций.</summary>
        public void Neighbors8(List<ChunkCoord> into)
        {
            if (into == null) return;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    into.Add(new ChunkCoord(X + dx, Z + dz));
                }
            }
        }
    }
}
