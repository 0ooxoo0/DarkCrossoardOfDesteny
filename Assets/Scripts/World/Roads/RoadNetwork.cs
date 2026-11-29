using System;
using System.Collections.Generic;

#pragma warning disable CS0067 // событие поднимается реализацией M4a, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Граф дорог между POI: триангуляция, минимальное остовное дерево и дополнительные рёбра.</summary>
    public class RoadNetwork
    {
        /// <summary>Ребро графа дорог между двумя POI.</summary>
        public struct RoadEdge
        {
            /// <summary>Идентификатор первого POI.</summary>
            public long AId;
            /// <summary>Идентификатор второго POI.</summary>
            public long BId;
            /// <summary>Длина ребра в метрах.</summary>
            public float Length;
            /// <summary>Входит ли ребро в минимальное остовное дерево.</summary>
            public bool InMST;
        }

        /// <summary>Событие изменения набора рёбер графа.</summary>
        public event Action OnNetworkChanged;
        /// <summary>Текущий набор рёбер графа дорог.</summary>
        public IReadOnlyList<RoadEdge> Edges => throw new NotImplementedException("M4a");
        /// <summary>Пересчитывает граф дорог по текущему набору POI.</summary>
        public void Rebuild(List<POI> pois) => throw new NotImplementedException("M4a");
    }
}
