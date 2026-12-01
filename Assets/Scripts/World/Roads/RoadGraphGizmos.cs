using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Отладка графа дорог линиями в окне Scene: рёбра MST и дополнительные рёбра разными цветами.
    /// Визуализации мешами здесь нет — она относится к M4c; этот компонент только рисует Gizmos.
    /// </summary>
    [ExecuteAlways]
    public class RoadGraphGizmos : MonoBehaviour
    {
        [Tooltip("Точка входа мира: даёт граф дорог и конфиг")]
        [SerializeField] private WorldBootstrap _bootstrap;
        [Tooltip("Рисовать граф в окне Scene")]
        [SerializeField] private bool _draw = true;
        [Tooltip("Цвет рёбер минимального остовного дерева")]
        [SerializeField] private Color _mstColor = new Color(0.2f, 0.85f, 0.3f, 1f);
        [Tooltip("Цвет дополнительных рёбер, дающих развилки и циклы")]
        [SerializeField] private Color _extraColor = new Color(0.95f, 0.55f, 0.1f, 1f);

        /// <summary>Рисует рёбра графа: концы берутся из графа по идентификаторам POI.</summary>
        private void OnDrawGizmos()
        {
#if UNITY_EDITOR
            if (!_draw || _bootstrap == null) return;

            RoadNetwork network = _bootstrap.RoadNetwork;
            if (network == null) return;

            System.Collections.Generic.IReadOnlyList<RoadEdge> edges = network.Edges;
            for (int i = 0; i < edges.Count; i++)
            {
                RoadEdge edge = edges[i];
                if (!network.TryGetPoint(edge.AId, out Vector3 a)) continue;
                if (!network.TryGetPoint(edge.BId, out Vector3 b)) continue;

                Gizmos.color = edge.InMST ? _mstColor : _extraColor;
                Gizmos.DrawLine(a, b);
            }
#endif
        }
    }
}
