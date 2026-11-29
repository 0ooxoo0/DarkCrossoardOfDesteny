using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Поиск пути A* по сетке 1 x 1 м с октильной эвристикой, кэшем путей и отменой.</summary>
    public class RoadPathfinder
    {
        /// <summary>Двоичная куча с приоритетом, переиспользует буфер между вызовами.</summary>
        public class BinaryHeap<T>
        {
            /// <summary>Число элементов в куче.</summary>
            public int Count => throw new NotImplementedException("M4b");
            /// <summary>Добавляет элемент с приоритетом.</summary>
            public void Push(T item, float priority) => throw new NotImplementedException("M4b");
            /// <summary>Извлекает элемент с минимальным приоритетом.</summary>
            public T Pop() => throw new NotImplementedException("M4b");
            /// <summary>Очищает кучу, сохраняя выделенную память.</summary>
            public void Clear() => throw new NotImplementedException("M4b");
        }

        /// <summary>Ключ кэша пути, не зависит от порядка POI в паре.</summary>
        public struct PathCacheKey : IEquatable<PathCacheKey>
        {
            /// <summary>Меньший идентификатор пары POI.</summary>
            public long LowId;
            /// <summary>Больший идентификатор пары POI.</summary>
            public long HighId;
            /// <summary>Сравнивает ключи по значению.</summary>
            public bool Equals(PathCacheKey other) => LowId == other.LowId && HighId == other.HighId;
            /// <summary>Свой детерминированный хеш, без System.HashCode.</summary>
            public override int GetHashCode() => (int)(LowId * 31 + HighId);
        }

        /// <summary>Строит путь между двумя POI в фоне, поддерживает отмену.</summary>
        public Awaitable<List<Vector3>> FindPathAsync(POI a, POI b, CancellationToken ct) => throw new NotImplementedException("M4b");
        /// <summary>Сбрасывает кэш путей, связанных с указанным POI.</summary>
        public void InvalidateCache(long poiId) => throw new NotImplementedException("M4b");
    }
}
