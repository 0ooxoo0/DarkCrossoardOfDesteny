using System;
using System.Collections.Generic;
using System.Diagnostics;
using DelaunatorSharp;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Граф дорог между POI: Delaunay-триангуляция, фильтр длин рёбер, MST Краскала и дополнительные
    /// рёбра для развилок. Пересчитывается только по событию смены набора POI и с троттлингом.
    /// </summary>
    public class RoadNetwork
    {
        private static readonly ProfilerMarker RebuildMarker = new ProfilerMarker("RoadNetwork.Rebuild");

        /// <summary>Обёртка точки для Delaunator: double X и Y, без Vector2/Vector3.</summary>
        private struct WorldPoint : IPoint
        {
            /// <summary>Координата X, мировая X.</summary>
            public double X { get; set; }
            /// <summary>Координата Y, мировая Z.</summary>
            public double Y { get; set; }
        }

        // Буферы переиспользуются между пересчётами: граф перестраивается на каждой смене набора POI,
        // и аллокация списка на каждый пересчёт дала бы мусор в main thread.
        private readonly List<RoadEdge> _edges = new List<RoadEdge>(128);
        private readonly List<RoadEdge> _candidates = new List<RoadEdge>(512);
        private readonly HashSet<RoadEdge> _unique = new HashSet<RoadEdge>();
        private readonly Dictionary<long, int> _indexById = new Dictionary<long, int>(128);
        private readonly List<long> _ids = new List<long>(128);
        private readonly List<Vector3> _positions = new List<Vector3>(128);
        private readonly List<int> _degrees = new List<int>(128);
        private readonly Comparison<RoadEdge> _byLength;
        private readonly UnionFind _unionFind = new UnionFind(0);

        private IPoint[] _delaunayPoints = new IPoint[128];
        private RoadConfig _cfg;
        private bool _degenerateLogged;
        private double _lastRebuildTime = double.NegativeInfinity;
        private int _mstEdgeCount;
        private int _extraEdgeCount;
        private int _isolatedCount;
        private int _degree1Count;
        private int _degree2Count;
        private int _degree3PlusCount;

        /// <summary>Создаёт сеть с постоянным компаратором, чтобы не аллоцировать делегат на пересчёт.</summary>
        public RoadNetwork() => _byLength = CompareByLength;

        /// <summary>Событие изменения набора рёбер графа.</summary>
        public event Action OnNetworkChanged;

        /// <summary>Текущий набор рёбер графа дорог; порядок рёбер детерминирован.</summary>
        public IReadOnlyList<RoadEdge> Edges => _edges;
        /// <summary>Число POI, попавших в последний пересчёт.</summary>
        public int PointCount => _ids.Count;
        /// <summary>Число рёбер минимального остовного дерева.</summary>
        public int MstEdgeCount => _mstEdgeCount;
        /// <summary>Число добавленных не-MST рёбер.</summary>
        public int ExtraEdgeCount => _extraEdgeCount;
        /// <summary>Число POI без единого ребра.</summary>
        public int IsolatedCount => _isolatedCount;
        /// <summary>Число POI со степенью 1.</summary>
        public int Degree1Count => _degree1Count;
        /// <summary>Число POI со степенью 2.</summary>
        public int Degree2Count => _degree2Count;
        /// <summary>Число POI со степенью 3 и выше, то есть перекрёстков.</summary>
        public int Degree3PlusCount => _degree3PlusCount;
        /// <summary>Длительность последнего пересчёта в миллисекундах.</summary>
        public float LastRebuildMs { get; private set; }

        /// <summary>Запоминает конфиг графа; без него <see cref="Rebuild"/> бросает исключение.</summary>
        public void Initialize(RoadConfig cfg) =>
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));

        /// <summary>
        /// Пересчитывает граф по набору POI. Возвращает false, если пересчёт отложен троттлингом
        /// (<paramref name="ignoreThrottle"/> его отключает — так работают тесты детерминизма).
        /// </summary>
        public bool Rebuild(List<POI> pois, bool ignoreThrottle = false)
        {
            if (_cfg == null) throw new InvalidOperationException("RoadNetwork.Rebuild вызван до Initialize");

            // Троттлинг: при быстром полёте камеры чанки сыпятся пачками, и пересчёт на каждое
            // событие превратился бы в пересчёт каждый кадр.
            double throttleSeconds = _cfg.RebuildInterval;
            double now = Seconds();
            if (!ignoreThrottle && now - _lastRebuildTime < throttleSeconds) return false;
            _lastRebuildTime = now;

            long startTicks = Stopwatch.GetTimestamp();
            using (RebuildMarker.Auto())
            {
                CollectPoints(pois);
                _edges.Clear();
                _mstEdgeCount = 0;
                _extraEdgeCount = 0;

                if (_ids.Count >= 3)
                {
                    BuildCandidateEdges();
                    BuildMinimumSpanningTree();
                    AddExtraEdges();
                }

                ComputeDegrees();
            }

            LastRebuildMs = (float)((Stopwatch.GetTimestamp() - startTicks) * 1000d / Stopwatch.Frequency);

            // Событие поднимается последним: подписчик обязан увидеть уже согласованный граф.
            OnNetworkChanged?.Invoke();
            return true;
        }

        /// <summary>Позиция POI в графе по его идентификатору; false, если POI в графе нет.</summary>
        public bool TryGetPoint(long id, out Vector3 position)
        {
            if (_indexById.TryGetValue(id, out int index))
            {
                position = _positions[index];
                return true;
            }

            position = default;
            return false;
        }

        /// <summary>Собирает уникальные точки в порядке исходного списка: XY обёртки берутся из мировых XZ.</summary>
        private void CollectPoints(List<POI> pois)
        {
            _ids.Clear();
            _positions.Clear();
            _indexById.Clear();

            int count = pois?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                POI poi = pois[i];

                // Повторный id в списке сломал бы триангуляцию вырожденным случаем: две точки
                // в одной позиции. Набор POI приходит от вызывающего, поэтому проверка здесь.
                if (_indexById.ContainsKey(poi.Id)) continue;

                _indexById.Add(poi.Id, _ids.Count);
                _ids.Add(poi.Id);
                _positions.Add(poi.Position);
            }

            int n = _ids.Count;

            // Массив ровно по числу точек: Delaunator обходит ВЕСЬ переданный массив,
            // и лишние ячейки буфера он прочитал бы как null-точки (проверено на тестах).
            if (_delaunayPoints.Length != n) _delaunayPoints = new IPoint[n];

            for (int i = 0; i < n; i++)
            {
                Vector3 p = _positions[i];
                _delaunayPoints[i] = new WorldPoint { X = p.x, Y = p.z };
            }
        }

        /// <summary>
        /// Строит рёбра триангуляции и фильтрует их по длине. Вызывается только при трёх и более
        /// точках: Delaunator бросает ArgumentOutOfRangeException на меньшем числе.
        /// </summary>
        private void BuildCandidateEdges()
        {
            _candidates.Clear();
            _unique.Clear();

            Delaunator delaunator;
            try
            {
                delaunator = new Delaunator(_delaunayPoints);
            }
            catch (Exception exception)
            {
                // Вырожденный вход: все POI на одной прямой, триангуляции не существует.
                // Это не ошибка вызывающего, поэтому пересчёт завершается пустым графом.
                if (!_degenerateLogged)
                {
                    _degenerateLogged = true;
                    UnityEngine.Debug.LogWarning("[RoadNetwork] Delaunay не построена, граф пуст: " + exception.Message);
                }

                return;
            }

            int[] triangles = delaunator.Triangles;
            int[] halfedges = delaunator.Halfedges;

            // Обход по полурёбрам вместо GetEdges(): индексы точек уже под рукой, и не нужна
            // распаковка IPoint. Условие e > Halfedges[e] оставляет по одному ребру из пары,
            // а рёбра выпуклой оболочки (Halfedges[e] == -1) проходят все.
            for (int e = 0; e < triangles.Length; e++)
            {
                if (e <= halfedges[e]) continue;
                AddCandidate(triangles[e], triangles[Delaunator.NextHalfedge(e)]);
            }

            // Сортировка здесь, а не после фильтра: порядок нужен Краскалу и выбору доп. рёбер.
            _candidates.Sort(_byLength);
        }

        /// <summary>Добавляет ребро между точками по индексам, если оно проходит фильтр длин и не дублируется.</summary>
        private void AddCandidate(int indexA, int indexB)
        {
            if (indexA == indexB) return;

            Vector3 a = _positions[indexA];
            Vector3 b = _positions[indexB];
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            float length = Mathf.Sqrt(dx * dx + dz * dz);

            if (length < _cfg.MinEdgeLength) return;
            if (length > _cfg.MaxEdgeLength) return;

            var edge = new RoadEdge { AId = _ids[indexA], BId = _ids[indexB], Length = length, InMST = false };
            if (!_unique.Add(edge)) return;

            _candidates.Add(edge);
        }

        /// <summary>Краскал: рёбра по возрастанию длины, Union-Find с объединением по рангу и сжатием путей.</summary>
        private void BuildMinimumSpanningTree()
        {
            _unionFind.Reset(_ids.Count);

            for (int i = 0; i < _candidates.Count; i++)
            {
                RoadEdge edge = _candidates[i];
                int a = _indexById[edge.AId];
                int b = _indexById[edge.BId];
                if (!_unionFind.Union(a, b)) continue;

                edge.InMST = true;
                _edges.Add(edge);

                // Пометка остаётся в списке кандидатов: по ней выбор доп. рёбер пропускает взятые.
                _candidates[i] = edge;
                _mstEdgeCount++;
            }
        }

        /// <summary>
        /// Развилки и циклы: к MST добавляются первые по длине не-MST рёбра, их доля задана
        /// в <see cref="RoadConfig.ExtraEdgePercent"/>. Порог детерминированный, по количеству.
        /// </summary>
        private void AddExtraEdges()
        {
            int extra = (int)(_mstEdgeCount * _cfg.ExtraEdgePercent);
            if (extra <= 0) return;

            int taken = 0;
            for (int i = 0; i < _candidates.Count && taken < extra; i++)
            {
                RoadEdge edge = _candidates[i];
                if (edge.InMST) continue;

                _edges.Add(edge);
                taken++;
            }

            _extraEdgeCount = taken;
        }

        /// <summary>Считает распределение степеней POI: изолированные, 1, 2 и 3+ (перекрёстки).</summary>
        private void ComputeDegrees()
        {
            _degrees.Clear();
            int n = _ids.Count;
            for (int i = 0; i < n; i++) _degrees.Add(0);

            for (int i = 0; i < _edges.Count; i++)
            {
                RoadEdge edge = _edges[i];
                _degrees[_indexById[edge.AId]]++;
                _degrees[_indexById[edge.BId]]++;
            }

            _isolatedCount = 0;
            _degree1Count = 0;
            _degree2Count = 0;
            _degree3PlusCount = 0;

            for (int i = 0; i < n; i++)
            {
                int degree = _degrees[i];
                if (degree == 0) _isolatedCount++;
                else if (degree == 1) _degree1Count++;
                else if (degree == 2) _degree2Count++;
                else _degree3PlusCount++;
            }
        }

        /// <summary>Порядок рёбер для Краскала: по длине, при равенстве — по паре идентификаторов.</summary>
        private static int CompareByLength(RoadEdge a, RoadEdge b)
        {
            if (a.Length != b.Length) return a.Length < b.Length ? -1 : 1;
            if (a.MinId != b.MinId) return a.MinId < b.MinId ? -1 : 1;
            if (a.MaxId != b.MaxId) return a.MaxId < b.MaxId ? -1 : 1;
            return 0;
        }

        /// <summary>Монотонное время в секундах, не зависящее от времени кадра.</summary>
        private static double Seconds() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    }
}
