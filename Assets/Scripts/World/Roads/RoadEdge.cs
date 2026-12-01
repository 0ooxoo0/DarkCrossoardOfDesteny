using System;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Ребро графа дорог между двумя POI. Ребро неориентированное: пара идентификаторов
    /// сравнивается и хешируется без учёта порядка, иначе (A, B) и (B, A) дали бы два разных ребра.
    /// </summary>
    public struct RoadEdge : IEquatable<RoadEdge>
    {
        /// <summary>Идентификатор первого POI.</summary>
        public long AId;
        /// <summary>Идентификатор второго POI.</summary>
        public long BId;
        /// <summary>Длина ребра в метрах по мировым XZ.</summary>
        public float Length;
        /// <summary>Входит ли ребро в минимальное остовное дерево.</summary>
        public bool InMST;

        /// <summary>Меньший из двух идентификаторов ребра.</summary>
        public long MinId => AId < BId ? AId : BId;
        /// <summary>Больший из двух идентификаторов ребра.</summary>
        public long MaxId => AId < BId ? BId : AId;

        /// <summary>Сравнивает рёбра без учёта порядка концов: (A, B) и (B, A) — одно ребро.</summary>
        public bool Equals(RoadEdge other) => MinId == other.MinId && MaxId == other.MaxId;

        /// <summary>Сравнивает ребро с произвольным объектом.</summary>
        public override bool Equals(object obj) => obj is RoadEdge other && Equals(other);

        /// <summary>
        /// Хеш упорядоченной пары концов. Идентификаторы могут быть отрицательными (отрицательные
        /// клетки мира), поэтому пара не упаковывается в одно число, а перемешивается 64-битным миксом.
        /// System.HashCode не используется: он рандомизирован между запусками.
        /// </summary>
        public override int GetHashCode()
        {
            ulong h = ((ulong)MinId * 0x9E3779B97F4A7C15UL) ^ ((ulong)MaxId * 0xC2B2AE3D27D4EB4FUL);
            h ^= h >> 29;
            h *= 0xBF58476D1CE4E5B9UL;
            h ^= h >> 32;
            return (int)h;
        }

        /// <summary>Возвращает строку вида "(a, b) len, MST".</summary>
        public override string ToString() =>
            "(" + AId + ", " + BId + ") " + Length.ToString("F2") + (InMST ? " MST" : " extra");
    }
}
