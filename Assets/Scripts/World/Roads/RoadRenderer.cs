using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Unity.Profiling;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Координатор полотна дорог: забирает ГОТОВЫЕ пути у <see cref="RoadPathPlanner"/>, строит геометрию
    /// в фоне, применяет меши в main thread и возвращает сегменты в пул, когда ребро исчезло из графа.
    /// Ключ сегмента — <see cref="RoadEdge"/>: одно ребро = один сегмент, даже если путь в 200 точек.
    ///
    /// ПОЧЕМУ ПУТИ ЗДЕСЬ НЕ СЧИТАЮТСЯ. До M4b-2 рендер звал A* сам, и полный пересчёт окна графа стоил
    /// 343 мс (23 ребра), а при радиусе 12 — 1243 мс. Считать их обязан планировщик: он делает это
    /// порциями по бюджету, по приоритету близости к игроку и в пуле воркеров. Рендер только
    /// ПОТРЕБЛЯЕТ: ребро попадает в работу, когда путь для него уже лежит в общем кэше.
    ///
    /// Потоковая схема как у террейна (§4.2): замер дал 1.28 мс на ребро, и на первом пересчёте графа
    /// это 46 мс в кадре. В фоне — сглаживание и вершины; в main thread — выделение буферов,
    /// копирование вершин в меш и возврат объектов в пулы (создание Mesh из фона запрещено).
    /// </summary>
    public class RoadRenderer : MonoBehaviour
    {
        private static readonly ProfilerMarker BuildMarker = new ProfilerMarker("RoadRenderer.BuildVisible");

        /// <summary>Ребро, отобранное к расчёту: путь уже готов и лежит в общем кэше планировщика.</summary>
        private struct Pending
        {
            /// <summary>Ребро графа целиком: концы, длина, признак MST.</summary>
            public RoadEdge Edge;
            /// <summary>Готовый путь из кэша планировщика; сглаживается в фоне, кэш не меняется.</summary>
            public RoadPath Path;
            /// <summary>Центр площадки первого POI: снят в main thread до ухода в фон.</summary>
            public Vector3 A;
            /// <summary>Центр площадки второго POI: снят в main thread до ухода в фон.</summary>
            public Vector3 B;
        }

        /// <summary>Результат фонового расчёта одного ребра: геометрия и занятый сегмент.</summary>
        private sealed class Work
        {
            /// <summary>Ребро графа, которому принадлежит запись.</summary>
            public RoadEdge Edge;
            /// <summary>Сегмент сцены, взятый из пула в main thread.</summary>
            public RoadSegment Segment;
            /// <summary>Посчитанная в фоне геометрия; невалидна, если путь вырожден.</summary>
            public RoadMeshBuilder.Geometry Geometry;
            /// <summary>Готова ли геометрия к переносу в меш; false — путь вырожден.</summary>
            public bool Ready;
        }

        /// <summary>Запись словаря: занятый сегмент либо признак «дороги между парой нет».</summary>
        private sealed class Entry
        {
            /// <summary>Ребро графа, которому принадлежит запись.</summary>
            public RoadEdge Edge;
            /// <summary>Сегмент сцены; null, если путь вырожден или ещё не применён.</summary>
            public RoadSegment Segment;
        }

        [Header("Ссылки")]
        [Tooltip("Точка входа мира: даёт граф дорог, высоты и конфиг")]
        [SerializeField] private WorldBootstrap _bootstrap;
        [Tooltip("Родитель объектов дороги; пусто — создаётся дочерний объект RoadRoot")]
        [SerializeField] private Transform _root;
        [Tooltip("Сколько сегментов создать заранее при старте")]
        [SerializeField] private int _prewarm = 32;
        [Header("Отладка")]
        [Tooltip("Рисовать полотно дорог")]
        [SerializeField] private bool _draw = true;

        private readonly Dictionary<RoadEdge, Entry> _entries = new Dictionary<RoadEdge, Entry>(64);
        private readonly List<Pending> _pending = new List<Pending>(32);
        private readonly List<Work> _worked = new List<Work>(32);
        private readonly List<RoadEdge> _stale = new List<RoadEdge>(16);
        private readonly HashSet<RoadEdge> _current = new HashSet<RoadEdge>();

        private RoadSegmentPool _pool;
        private RoadPathPlanner _planner;
        private RoadNetwork _network;
        private HeightField _height;
        private RoadConfig _cfg;
        private bool _dirty;
        private bool _building;
        private int _segmentCount;
        private int _noRoadCount;
        private int _awaitingPathCount;
        private float _lastBuildMs;

        /// <summary>Число сегментов дороги в сцене, для HUD.</summary>
        public int SegmentCount => _segmentCount;
        /// <summary>Число рёбер графа, чей путь ещё считается планировщиком.</summary>
        public int AwaitingPathCount => _awaitingPathCount;
        /// <summary>Число рёбер, для которых A* отказал: дороги между парой нет, это нормальный результат.</summary>
        public int NoRoadCount => _noRoadCount;
        /// <summary>Время последнего прохода (фон + применение), миллисекунды.</summary>
        public float LastBuildMs => _lastBuildMs;
        /// <summary>Сколько сегментов создано пулом с момента старта; в цикле стриминга не растёт.</summary>
        public int CreatedSegments => _pool != null ? _pool.CreatedSegments : 0;
        /// <summary>Сколько мешей создано пулом с момента старта; в цикле стриминга не растёт.</summary>
        public int CreatedMeshes => _pool != null ? _pool.CreatedMeshes : 0;
        /// <summary>Число свободных сегментов в пуле.</summary>
        public int PooledSegments => _pool != null ? _pool.CountInPool : 0;
        /// <summary>Число свободных мешей в пуле.</summary>
        public int PooledMeshes => _pool != null ? _pool.CountMeshesInPool : 0;
        /// <summary>Готовность выводится из наличия пула, а не из авто-свойства (PROJECT_CONTEXT §5).</summary>
        public bool IsInitialized => _pool != null;

        /// <summary>Настраивает рендер и создаёт пул; повторный вызов ничего не делает.</summary>
        public void Initialize(RoadConfig cfg, HeightField height, RoadNetwork network, RoadPathPlanner planner,
            Transform root = null)
        {
            if (IsInitialized) return;
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (height == null) throw new ArgumentNullException(nameof(height));

            _cfg = cfg;
            _height = height;
            _network = network;
            _planner = planner;
            _root = root != null ? root : CreateRoot();

            _pool = new RoadSegmentPool(_cfg);

            // Прогрев: GameObject, компоненты и меш создаются один раз при старте сцены, а не
            // всплеском на первом пересчёте графа — так же, как ChunkPool греет чанки.
            _pool.Prewarm(_prewarm, _root);

            if (_network != null)
            {
                _network.OnNetworkChanged += OnNetworkChanged;
                _dirty = true;
            }
        }

        /// <summary>Подключает планировщик путей; без него полотно не строится (путей нет).</summary>
        public void SetPathPlanner(RoadPathPlanner planner) => _planner = planner;

        /// <summary>Отписывается от графа при выключении компонента; полотно остаётся в сцене.</summary>
        private void OnDisable()
        {
            if (_network != null)
            {
                _network.OnNetworkChanged -= OnNetworkChanged;
                _network = null;
            }
        }

        /// <summary>Снимает полотно и отпускает пул при уничтожении объекта.</summary>
        private void OnDestroy()
        {
            if (IsInitialized) ReleaseAll();
        }

        /// <summary>
        /// Привязка к графу ленивая, а не в Awake: <see cref="WorldBootstrap"/> создаёт граф в своём Awake,
        /// а порядок Awake двух компонентов одного объекта не определён. Повторный вызов безопасен.
        /// Проверка идёт по <see cref="IsInitialized"/>, а не по ссылке на bootstrap: в сцене компонент
        /// подключается к графу самим <see cref="WorldBootstrap"/>, и ссылка на него может остаться пустой —
        /// с проверкой по bootstrap рендер молча не сделал бы ничего.
        /// </summary>
        private void Update()
        {
            if (!IsInitialized)
            {
                if (_bootstrap == null) return;
                Initialize(_bootstrap.RoadConfig, _bootstrap.HeightField, _bootstrap.RoadNetwork,
                    _bootstrap.PathPlanner);
            }

            // Планировщик мог появиться позже рендера: привязка повторяется, пока он не задан.
            if (_planner == null && _bootstrap != null) _planner = _bootstrap.PathPlanner;

            if (_network == null || _building) return;
            if (!_draw)
            {
                if (_entries.Count > 0) ReleaseAll();
                return;
            }

            // Пересборка идёт и без смены графа: планировщик наполняет кэш порциями по бюджету,
            // и путь, которого не было в прошлом кадре, появляется в этом. События на это нет —
            // поэтому рендер проверяет наличие новых путей сам, раз в кадр и почти бесплатно.
            if (_dirty || HasPendingPaths()) ProcessAsync();
        }

        /// <summary>
        /// Есть ли ребро графа, путь которого уже посчитан, но полотно ещё не построено.
        /// Проверка идёт только по словарю записей и кэшу планировщика: ни аллокаций, ни обхода графа.
        /// </summary>
        private bool HasPendingPaths()
        {
            if (_planner == null) return false;

            IReadOnlyList<RoadEdge> edges = _network.Edges;
            for (int i = 0; i < edges.Count; i++)
            {
                RoadEdge edge = edges[i];
                if (_entries.ContainsKey(edge)) continue;
                if (_planner.IsResolved(edge.MinId, edge.MaxId)) return true;
            }

            return false;
        }

        /// <summary>Освобождает все сегменты в пул; нужен тестам и выключению рендера.</summary>
        public void ReleaseAll()
        {
            foreach (KeyValuePair<RoadEdge, Entry> pair in _entries)
            {
                if (pair.Value.Segment != null) _pool.Return(pair.Value.Segment);
            }

            _entries.Clear();
            _segmentCount = 0;
            _awaitingPathCount = 0;
        }

        /// <summary>Событие графа: полотно пересобирается в ближайшем Update, а не внутри Rebuild.</summary>
        private void OnNetworkChanged() => _dirty = true;

        /// <summary>
        /// Один проход: main thread отбирает рёбра с ГОТОВЫМИ путями и берёт сегменты, фон сглаживает
        /// и строит вершины, main thread переносит их в меши. Исчезнувшие рёбра освобождаются сразу.
        /// Рёбра, путь которых ещё считается, остаются в ожидании: проход повторится следующим кадром.
        /// </summary>
        private async void ProcessAsync()
        {
            _dirty = false;
            long startTicks = Stopwatch.GetTimestamp();

            try
            {
                if (!CollectPending()) return;

                _building = true;
                RoadConfig cfg = _cfg;
                ITerrainSampler terrain = _height;
                List<Work> worked = _worked;
                List<Pending> pending = _pending;

                // Концы рёбер и сегменты сняты ДО ухода в фон: граф и пулы живут в main thread,
                // читать их из фонового потока нельзя — это гонка.
                await Awaitable.BackgroundThreadAsync();

                // В фоне: сглаживание и вершины. Ни одного UnityEngine.Object.
                for (int i = 0; i < pending.Count; i++)
                {
                    Pending item = pending[i];
                    RoadPath path = item.Path;

                    // Сглаживание Чайкина в свой список: Points кэша планировщика — общий объект,
                    // и портить его прижиманием концов нельзя, иначе следующий потребитель увидит сдвиг.
                    var raw = new List<Vector3>(path.Points.Count);
                    raw.AddRange(path.Points);

                    // Концы прижимаются к центрам площадок: A* стартует из КЛЕТКИ центра, то есть
                    // до 1 м в стороне. Без этого на площадке была бы «звезда» из обрезанных дорог.
                    // Концы сняты в main thread: граф читать из фона нельзя, это гонка.
                    SnapEndsToPlatform(raw, item.A, item.B);

                    var smoothed = new List<Vector3>(raw.Count * 2);
                    if (!RoadPathSmoother.Smooth(raw, cfg.SmoothingIterations, smoothed)) continue;

                    // Чётность пары id детерминирована, поэтому из двух пересекающихся дорог поднимается
                    // всегда одна и та же: z-fight разведён без анализа пересечений (это boolean-операции,
                    // они вне scope M4c). Концы пути подъём не получают — они на площадках POI.
                    float lift = (item.Edge.MinId & 1L) == 0L ? cfg.CrossingYOffset : 0f;
                    worked[i].Ready = RoadMeshBuilder.BuildGeometry(smoothed, cfg, terrain, lift, out worked[i].Geometry);
                }

                await Awaitable.MainThreadAsync();
                ApplyWork(worked);
            }
            catch (Exception exception)
            {
                // Фоновая часть не имеет права уронить кадр: ошибка логируется,
                // а полотно пересоберётся по следующему событию графа.
                Debug.LogException(exception);
            }
            finally
            {
                _building = false;
                ReleaseUnapplied();
                _pending.Clear();
                _worked.Clear();
                _lastBuildMs = (float)((Stopwatch.GetTimestamp() - startTicks) * 1000d / Stopwatch.Frequency);
            }
        }

        /// <summary>
        /// Приводит словарь в соответствие текущему графу: исчезнувшие рёбра возвращаются в пул,
        /// для новых с ГОТОВЫМ путём берутся сегменты. false — строить нечего.
        /// Ребро без пути не берётся и не запоминается: его посчитает планировщик, и следующий
        /// кадр увидит путь готовым. Порядок обработки задаёт сам планировщик — по близости к игроку.
        /// </summary>
        private bool CollectPending()
        {
            IReadOnlyList<RoadEdge> edges = _network.Edges;
            _pending.Clear();
            _current.Clear();
            _worked.Clear();

            // Рёбра графа упорядочены детерминированно, поэтому и порядок постройки детерминирован.
            for (int i = 0; i < edges.Count; i++)
            {
                RoadEdge edge = edges[i];
                _current.Add(edge);
                if (_entries.ContainsKey(edge)) continue;

                // Путь берётся у планировщика: A* здесь больше не вызывается. Порядок проверок выбран
                // так, чтобы готовый путь стоил одного обращения к словарю, а не двух.
                if (_planner == null) continue;

                if (!_planner.TryGetPath(edge.MinId, edge.MaxId, out RoadPath path))
                {
                    if (!_planner.IsResolved(edge.MinId, edge.MaxId)) continue;

                    // Пара решена, но пути нет: A* отказал, а это нормальный результат (§4.14, решение 14).
                    // Ребро помечается пустой записью — иначе оно перепроверялось бы каждый кадр.
                    _entries[edge] = new Entry { Edge = edge };
                    continue;
                }

                // Позиции концов снимаются здесь: в фоне граф читать нельзя, он живёт в main thread.
                if (!_network.TryGetPoint(edge.MinId, out Vector3 a)) continue;
                if (!_network.TryGetPoint(edge.MaxId, out Vector3 b)) continue;

                _pending.Add(new Pending { Edge = edge, Path = path, A = a, B = b });
                _worked.Add(new Work { Edge = edge, Segment = _pool.Get(_root) });
            }

            _stale.Clear();
            foreach (KeyValuePair<RoadEdge, Entry> pair in _entries)
            {
                if (!_current.Contains(pair.Key)) _stale.Add(pair.Key);
            }

            for (int i = 0; i < _stale.Count; i++)
            {
                Entry entry = _entries[_stale[i]];
                if (entry.Segment != null) _pool.Return(entry.Segment);
                _entries.Remove(_stale[i]);
            }

            RecountSegments();
            return _worked.Count > 0;
        }

        /// <summary>Переносит готовую геометрию в меши сегментов; только main thread.</summary>
        private void ApplyWork(List<Work> worked)
        {
            using (BuildMarker.Auto())
            {
                for (int i = 0; i < worked.Count; i++)
                {
                    Work work = worked[i];
                    var entry = new Entry { Edge = work.Edge };

                    if (work.Ready && work.Segment != null)
                    {
                        int vertices = work.Geometry.Positions.Length;
                        NativeMeshData buffers = NativeMeshData.Allocate(vertices, vertices);
                        try
                        {
                            RoadMeshBuilder.Blit(work.Geometry, buffers);
                            buffers.ApplyTo(work.Segment.Mesh);
                            work.Segment.Mesh.bounds = work.Geometry.Bounds;
                        }
                        catch
                        {
                            // Буферы освобождаются и при сбое: иначе нативная память утечёт молча.
                            buffers.Dispose();
                            throw;
                        }

                        entry.Segment = work.Segment;
                        work.Segment = null;
                    }

                    _entries[work.Edge] = entry;
                }
            }

            RecountSegments();
        }

        /// <summary>Возвращает в пул сегменты, которым геометрия не досталась: вырожденные пути и отмена.</summary>
        private void ReleaseUnapplied()
        {
            for (int i = 0; i < _worked.Count; i++)
            {
                Work work = _worked[i];
                if (work.Segment == null) continue;
                _pool.Return(work.Segment);
                work.Segment = null;
            }
        }

        /// <summary>
        /// Строит полотно одного ребра синхронно в main thread. Точка входа для тестов: в сцене тот же
        /// билдер вызывается из фоновой секции <see cref="ProcessAsync"/>. false — путь вырожден.
        /// </summary>
        public bool SubmitPath(in RoadEdge edge, List<Vector3> points)
        {
            if (!IsInitialized) throw new InvalidOperationException("RoadRenderer.Initialize не вызывался");

            if (_entries.TryGetValue(edge, out Entry existing))
            {
                if (existing.Segment != null) _pool.Return(existing.Segment);
                _entries.Remove(edge);
            }

            float lift = (edge.MinId & 1L) == 0L ? _cfg.CrossingYOffset : 0f;
            RoadSegment segment = _pool.Get(_root);
            var entry = new Entry { Edge = edge };

            if (RoadMeshBuilder.BuildGeometry(points, _cfg, _height, lift, out RoadMeshBuilder.Geometry geometry))
            {
                int vertices = geometry.Positions.Length;
                NativeMeshData buffers = NativeMeshData.Allocate(vertices, vertices);
                try
                {
                    RoadMeshBuilder.Blit(geometry, buffers);
                    buffers.ApplyTo(segment.Mesh);
                    segment.Mesh.bounds = geometry.Bounds;
                }
                catch
                {
                    buffers.Dispose();
                    _pool.Return(segment);
                    throw;
                }

                entry.Segment = segment;
            }
            else
            {
                // Путь вырожден: сегмент возвращается, но ребро попадает в словарь помеченным,
                // чтобы не считаться заново на каждом событии графа.
                _pool.Return(segment);
            }

            _entries[edge] = entry;
            RecountSegments();
            return entry.Segment != null;
        }

        /// <summary>Пересчитывает счётчики: сегментов, рёбер без дороги и рёбер, ждущих путь.</summary>
        private void RecountSegments()
        {
            int built = 0;
            int noRoad = 0;
            foreach (KeyValuePair<RoadEdge, Entry> pair in _entries)
            {
                if (pair.Value.Segment != null) built++;
                else noRoad++;
            }

            _segmentCount = built;
            _noRoadCount = noRoad;
            _awaitingPathCount = _network != null ? _network.Edges.Count - _entries.Count : 0;
            if (_awaitingPathCount < 0) _awaitingPathCount = 0;
        }

        /// <summary>
        /// Прижимает первую и последнюю точку пути к центрам площадок POI.
        /// Высота здесь не задаётся: её сэмплит билдер, а flattening даёт в центре ровно <c>poi.Height</c>.
        /// </summary>
        public static void SnapEndsToPlatform(List<Vector3> points, Vector3 a, Vector3 b)
        {
            if (points == null || points.Count < 2) return;

            Vector3 first = points[0];
            Vector3 last = points[points.Count - 1];
            points[0] = new Vector3(a.x, first.y, a.z);
            points[points.Count - 1] = new Vector3(b.x, last.y, b.z);
        }

        /// <summary>Создаёт родительский объект полотна; все сегменты висят на нём одним узлом иерархии.</summary>
        private Transform CreateRoot()
        {
            var go = new GameObject("RoadRoot");
            go.transform.SetParent(transform, false);
            return go.transform;
        }
    }
}
