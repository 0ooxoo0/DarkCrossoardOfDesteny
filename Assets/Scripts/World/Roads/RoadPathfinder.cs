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
    /// Поиск пути A* по локальной сетке 1 x 1 м между двумя POI: октильная эвристика, стоимость по
    /// рельефу (вода, лес, запрет крутых склонов), отмена, кэш путей и переиспользуемые буферы.
    /// Экземпляр не потокобезопасен: у каждого фонового воркера свой планировщик со своими буферами.
    /// Обоснования решений — PROJECT_CONTEXT §4.14.
    /// </summary>
    public class RoadPathfinder
    {
        private static readonly ProfilerMarker FindPathMarker = new ProfilerMarker("RoadPathfinder.FindPath");

        private const float StraightStepCost = 1f;
        private const float DiagonalStepCost = 1.41421356f;

        // Проверка отмены раз в N итераций: на каждой она съедала бы выигрыш от отмены (промт M4b).
        private const int CancellationCheckInterval = 1024;

        private static readonly int[] StepX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] StepZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        // При равном f первым извлекается клетка с БОЛЬШЕЙ пройденной стоимостью, то есть более
        // близкая к цели. Без этого A* раскрывал всё плато равных f вместо узкой полосы у цели,
        // а при полном равенстве решает индекс — детерминизм сохраняется.
        private sealed class DeeperFirstComparer : IComparer<int>
        {
            private readonly RoadPathfinder _owner;

            /// <summary>Запоминает планировщик: стоимости клеток лежат в его буфере.</summary>
            public DeeperFirstComparer(RoadPathfinder owner) => _owner = owner;

            /// <summary>Сначала большая пройденная стоимость, при равенстве — меньший индекс.</summary>
            public int Compare(int a, int b)
            {
                float ga = _owner._gScore[a];
                float gb = _owner._gScore[b];
                if (ga > gb) return -1;
                if (ga < gb) return 1;
                return a.CompareTo(b);
            }
        }

        private readonly BinaryHeap<int> _open;
        private readonly Dictionary<long, RoadPath> _cache = new Dictionary<long, RoadPath>(256);
        private readonly List<int> _reversed = new List<int>(256);

        // Буферы переиспользуются между поисками и только растут. Метка поиска (_visitStamp) избавляет
        // от очистки массивов: gScore, cameFrom и closed действительны лишь для отмеченных клеток.
        private float[] _gScore = Array.Empty<float>();
        private int[] _cameFrom = Array.Empty<int>();
        private byte[] _closed = Array.Empty<byte>();
        private float[] _cellCost = Array.Empty<float>();
        private int[] _visitStamp = Array.Empty<int>();
        private int _stamp;

        // Ленивый кэш высот и биомов узлов: считать весь bounding box нельзя, поиск обходит лишь
        // узкий коридор вокруг маршрута. NaN означает «узел ещё не считан».
        private float[] _nodeHeight = Array.Empty<float>();
        private int[] _nodeBiome = Array.Empty<int>();
        private int _nodeStride;
        private int _nodeOriginX;
        private int _nodeOriginZ;

        private ITerrainSampler _terrain;
        private RoadConfig _cfg;
        private long _builds;
        private long _cacheHits;
        private long _cancellations;
        private long _failures;
        private bool _iterationLimitLogged;
        private bool _tooLargeLogged;
        private bool _unreachableLogged;

        /// <summary>Создаёт планировщик; рельеф и конфиг задаёт <see cref="Initialize"/>.</summary>
        public RoadPathfinder() => _open = new BinaryHeap<int>(1024, new DeeperFirstComparer(this));

        /// <summary>Число фактических расчётов A* с момента создания.</summary>
        public long BuildCount => _builds;
        /// <summary>Число попаданий в кэш путей с момента создания.</summary>
        public long CacheHitCount => _cacheHits;
        /// <summary>Число поисков, прерванных отменой.</summary>
        public long CancellationCount => _cancellations;
        /// <summary>Число поисков, не нашедших путь.</summary>
        public long FailureCount => _failures;
        /// <summary>Число путей в кэше.</summary>
        public int CacheCount => _cache.Count;
        /// <summary>Сколько клеток раскрыл последний поиск; цифра объясняет его время.</summary>
        public int LastExpandedCells { get; private set; }
        /// <summary>Время последнего расчёта A* в миллисекундах; попадание в кэш его не меняет.</summary>
        public float LastFindMs { get; private set; }

        /// <summary>Настраивает рельеф и конфиг дорог; без этого вызова <see cref="FindPath"/> бросает исключение.</summary>
        public void Initialize(ITerrainSampler terrain, RoadConfig cfg)
        {
            _terrain = terrain != null ? terrain : throw new ArgumentNullException(nameof(terrain));
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            _cache.Clear();
        }

        /// <summary>
        /// Ищет путь от площадки POI A до площадки POI B. Синхронный и не трогает Unity-объекты,
        /// поэтому вызывается из фонового потока; кэш и счётчики принадлежат вызывающему потоку.
        /// </summary>
        public RoadPath FindPath(in POI a, in POI b, CancellationToken ct)
        {
            long low = a.Id < b.Id ? a.Id : b.Id;
            long high = a.Id < b.Id ? b.Id : a.Id;
            long key = PackKey(low, high);

            // Ключ — хеш пары: попаданием считается только совпадение обоих концов, иначе при
            // коллизии хешей вернулся бы чужой маршрут.
            if (_cache.TryGetValue(key, out RoadPath cached) && cached.EndLow == low && cached.EndHigh == high)
            {
                _cacheHits++;
                return cached;
            }

            long startTicks = Stopwatch.GetTimestamp();
            RoadPath path;
            using (FindPathMarker.Auto()) path = BuildPath(a, b, Config, ct);

            LastFindMs = (float)((Stopwatch.GetTimestamp() - startTicks) * 1000d / Stopwatch.Frequency);
            _builds++;

            // Отменённый путь в кэш не попадает: иначе следующий запрос той же пары получил бы
            // невалидный путь вместо расчёта.
            if (ct.IsCancellationRequested) return path;

            path.EndLow = low;
            path.EndHigh = high;
            _cache[key] = path;
            return path;
        }

        /// <summary>Сбрасывает из кэша пути с указанным POI на конце; список соседей берётся у вызывающего.</summary>
        public void InvalidateCache(long poiId, IReadOnlyList<POI> knownPois)
        {
            if (knownPois == null) return;

            for (int i = 0; i < knownPois.Count; i++)
            {
                long other = knownPois[i].Id;
                if (other == poiId) continue;
                _cache.Remove(PackKey(poiId < other ? poiId : other, poiId < other ? other : poiId));
            }
        }

        /// <summary>Сбрасывает кэш путей целиком: нужен тестам и смене сида мира.</summary>
        public void ClearCache() => _cache.Clear();

        /// <summary>Стоимость прохода через клетку по рельефу; бесконечность означает «непроходимо».</summary>
        public float CellCost(float worldX, float worldZ) =>
            CellCostFor(Terrain.SampleSlopeDegrees(worldX, worldZ),
                        Terrain.SampleHeight(worldX, worldZ),
                        Terrain.SampleDominantBiome(worldX, worldZ));

        /// <summary>
        /// Множитель стоимости леса по доминирующему биому. Данных о конкретных деревьях нет
        /// (они instanced), поэтому лес определяется биомом, а не объектами.
        /// </summary>
        public float ForestMultiplier(int biomeId) =>
            biomeId == BiomeConfig.IdElven || biomeId == BiomeConfig.IdDarkFantasy
                ? Config.ForestCostMultiplier
                : 1f;

        // Правила стоимости в одном месте: и одиночный сэмпл, и поиск применяют только их.
        // Склон запрещает клетку, а не удорожает её: «дорого» A* обошёл бы выгодным крюком.
        private float CellCostFor(float slopeDegrees, float height, int biomeId)
        {
            RoadConfig cfg = Config;
            if (slopeDegrees > cfg.MaxSlopeDegrees) return float.PositiveInfinity;

            float cost = height < Terrain.WaterLevel ? cfg.WaterCost : 1f;
            return cost * ForestMultiplier(biomeId);
        }

        // A* по локальной сетке. Закрытая клетка повторно не открывается: это правило держит результат
        // независимым от порядка обработки очереди и от разрешения равных приоритетов в куче.
        private RoadPath BuildPath(in POI a, in POI b, RoadConfig cfg, CancellationToken ct)
        {
            var path = new RoadPath();

            // Отмена проверяется и до цикла: короткий поиск иначе доводился бы до конца и возвращал
            // валидный путь, хотя вызывающий уже отказался от работы.
            if (ct.IsCancellationRequested)
            {
                _cancellations++;
                return path;
            }

            int startX = Mathf.FloorToInt(a.Position.x);
            int startZ = Mathf.FloorToInt(a.Position.z);
            int goalX = Mathf.FloorToInt(b.Position.x);
            int goalZ = Mathf.FloorToInt(b.Position.z);
            int padding = cfg.GridPadding < 0 ? 0 : cfg.GridPadding;

            int x0 = Mathf.Min(startX, goalX) - padding;
            int z0 = Mathf.Min(startZ, goalZ) - padding;
            int width = Mathf.Abs(startX - goalX) + padding * 2 + 1;
            int height = Mathf.Abs(startZ - goalZ) + padding * 2 + 1;
            int cells = width * height;

            // Сетка больше предела итераций не будет пройдена ни при каком раскладе: иначе поиск упрётся
            // в предел и вернёт невалидный путь без внятной причины.
            if (cells > cfg.MaxIterations)
            {
                LogOnce(ref _tooLargeLogged, "[RoadPathfinder] сетка пути " + cells +
                    " клеток больше предела " + cfg.MaxIterations + ": путь не строится, поднимите RoadConfig.maxIterations");
                _failures++;
                return path;
            }

            EnsureBuffers(cells);
            BeginSearch();
            BeginHeightCache(x0, z0, width, height);

            // Куча общая на все поиски: без очистки в неё попадают записи прошлого поиска,
            // и «пришёл из» для чужой клетки образует цикл при восстановлении пути.
            _open.Clear();

            int start = (startX - x0) + (startZ - z0) * width;
            int goal = (goalX - x0) + (goalZ - z0) * width;
            Touch(start, width);
            _gScore[start] = 0f;
            _open.Push(start, Heuristic(start, goal, width));

            int iterations = 0;
            int expanded = 0;
            bool reached = false;

            while (_open.Count > 0 && iterations < cfg.MaxIterations)
            {
                iterations++;
                if ((iterations & (CancellationCheckInterval - 1)) == 0 && ct.IsCancellationRequested)
                {
                    _cancellations++;
                    return path;
                }

                int current = _open.Pop();
                if (_closed[current] != 0) continue;
                _closed[current] = 1;
                expanded++;

                if (current == goal)
                {
                    reached = true;
                    break;
                }

                float currentCost = _gScore[current];
                int currentX = current % width;
                int currentZ = current / width;

                for (int d = 0; d < StepX.Length; d++)
                {
                    int nextX = currentX + StepX[d];
                    int nextZ = currentZ + StepZ[d];
                    if (nextX < 0 || nextZ < 0 || nextX >= width || nextZ >= height) continue;

                    int next = nextX + nextZ * width;
                    Touch(next, width);
                    if (_closed[next] != 0) continue;

                    // Клетка цели проходима принудительно: площадка POI — конец маршрута, и без этого
                    // путь не дошёл бы до неё на рельефе, где площадка ещё не выровнена.
                    float cell = next == goal ? 1f : _cellCost[next];
                    if (float.IsPositiveInfinity(cell)) continue;

                    float tentative = currentCost + (d < 4 ? StraightStepCost : DiagonalStepCost) * cell;
                    if (tentative >= _gScore[next]) continue;

                    _gScore[next] = tentative;
                    _cameFrom[next] = current;
                    _open.Push(next, tentative + Heuristic(next, goal, width));
                }
            }

            LastExpandedCells = expanded;

            if (reached)
            {
                FillPoints(path, start, goal, x0, z0, width);
                path.IsValid = path.Points.Count > 0;
            }
            else if (iterations >= cfg.MaxIterations)
            {
                LogOnce(ref _iterationLimitLogged, "[RoadPathfinder] путь не найден за " + cfg.MaxIterations +
                    " итераций: поднимите RoadConfig.maxIterations или уменьшите heuristicWeight");
                _failures++;
            }
            else
            {
                // Открытый список исчерпан: проходимого маршрута нет — площадки разделены хребтом круче
                // предела, и обход не влезает в локальную сетку. Это не ошибка: пара просто не соединяется
                // дорогой, а RoadNetwork не обязан быть связным. Логируется один раз с подсказкой.
                LogOnce(ref _unreachableLogged, "[RoadPathfinder] путь между POI " + a.Id + " и " + b.Id +
                    " не найден: обход не влезает в сетку с padding " + cfg.GridPadding +
                    " — увеличьте RoadConfig.gridPadding или maxSlopeDegrees");
                _failures++;
            }

            return path;
        }

        // Сдвигает метку поиска, чтобы данные буферов от прошлых поисков не читались.
        private void BeginSearch()
        {
            _stamp++;
            if (_stamp != int.MaxValue) return;

            Array.Clear(_visitStamp, 0, _visitStamp.Length);
            _stamp = 1;
        }

        // Задаёт размеры ленивого кэша узлов; сами узлы считаются при первом обращении к ним.
        private void BeginHeightCache(int x0, int z0, int width, int height)
        {
            int stride = width + 2;
            int nodes = stride * (height + 2);
            if (_nodeHeight.Length < nodes)
            {
                _nodeHeight = new float[nodes];
                _nodeBiome = new int[nodes];
            }

            _nodeStride = stride;
            _nodeOriginX = x0;
            _nodeOriginZ = z0;
            Array.Fill(_nodeHeight, float.NaN, 0, nodes);
        }

        private float NodeHeight(int nodeX, int nodeZ)
        {
            int index = nodeZ * _nodeStride + nodeX;
            float height = _nodeHeight[index];
            if (!float.IsNaN(height)) return height;

            float worldX = _nodeOriginX + nodeX - 1;
            float worldZ = _nodeOriginZ + nodeZ - 1;

            height = Terrain.SampleHeight(worldX, worldZ);
            _nodeHeight[index] = height;
            _nodeBiome[index] = Terrain.SampleDominantBiome(worldX, worldZ);
            return height;
        }

        // Готовит клетку к обработке и считает её стоимость. Стоимость считается один раз на поиск:
        // пересчёт на каждого из восьми соседей сделал бы поиск заметно дороже самого обхода.
        private void Touch(int index, int width)
        {
            if (_visitStamp[index] == _stamp) return;

            _visitStamp[index] = _stamp;
            _gScore[index] = float.PositiveInfinity;
            _cameFrom[index] = -1;
            _closed[index] = 0;

            int nodeX = index % width + 1;
            int nodeZ = index / width + 1;
            int node = nodeZ * _nodeStride + nodeX;

            _cellCost[index] = CellCostFor(CachedSlopeDegrees(nodeX, nodeZ), _nodeHeight[node], _nodeBiome[node]);
        }

        // Крутизна склона по кэшу высот: центральная разность на 1 м — та же формула, что в
        // ITerrainSampler.SampleSlopeDegrees. Поэтому диагональ пути не даёт «другого» склона, чем прямая.
        private float CachedSlopeDegrees(int nodeX, int nodeZ)
        {
            float dx = (NodeHeight(nodeX + 1, nodeZ) - NodeHeight(nodeX - 1, nodeZ)) * 0.5f;
            float dz = (NodeHeight(nodeX, nodeZ + 1) - NodeHeight(nodeX, nodeZ - 1)) * 0.5f;
            return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;
        }

        // Оценка оставшейся стоимости: октильное расстояние до цели в клетках.
        private float Heuristic(int index, int goal, int width)
        {
            int dx = index % width - goal % width;
            int dz = index / width - goal / width;
            if (dx < 0) dx = -dx;
            if (dz < 0) dz = -dz;

            int min = dx < dz ? dx : dz;
            return (dx + dz + (DiagonalStepCost - 2f) * min) * Config.HeuristicWeight;
        }

        // Восстанавливает список точек от старта к цели и считает длину пути по XZ.
        private void FillPoints(RoadPath path, int start, int goal, int x0, int z0, int width)
        {
            _reversed.Clear();
            int index = goal;
            int guard = 0;
            int limit = _cameFrom.Length + 1;

            while (index >= 0 && guard++ < limit)
            {
                _reversed.Add(index);
                if (index == start) break;
                index = _cameFrom[index];
            }

            // Цепочка «пришёл из» обязана дойти до старта: обрыв означал бы битую сетку, и путь
            // тогда недействителен, а не «пройден наполовину».
            if (_reversed[_reversed.Count - 1] != start) return;

            for (int i = _reversed.Count - 1; i >= 0; i--)
            {
                int cell = _reversed[i];
                int cellX = cell % width;
                int cellZ = cell / width;

                // Высота берётся из кэша узлов: тот же сэмпл, что считала стоимость клетки.
                path.Points.Add(new Vector3(x0 + cellX, NodeHeight(cellX + 1, cellZ + 1), z0 + cellZ));
            }

            float length = 0f;
            for (int i = 1; i < path.Points.Count; i++)
            {
                float dx = path.Points[i].x - path.Points[i - 1].x;
                float dz = path.Points[i].z - path.Points[i - 1].z;
                length += Mathf.Sqrt(dx * dx + dz * dz);
            }

            path.Length = length;
        }

        // Упаковка упорядоченной пары идентификаторов POI в ключ кэша; unchecked — переполнение норма.
        private static long PackKey(long low, long high) => unchecked(low * (long)0x9E3779B97F4A7C15UL + high);

        // Буферы под сетку; между поисками только растут и переиспользуются.
        private void EnsureBuffers(int cells)
        {
            if (_gScore.Length >= cells) return;

            _gScore = new float[cells];
            _cameFrom = new int[cells];
            _closed = new byte[cells];
            _cellCost = new float[cells];
            _visitStamp = new int[cells];
            _stamp = 0;
        }

        private RoadConfig Config => _cfg != null ? _cfg : throw new InvalidOperationException("RoadPathfinder.Initialize не вызывался");

        private ITerrainSampler Terrain => _terrain != null ? _terrain : throw new InvalidOperationException("RoadPathfinder.Initialize не вызывался");

        // Логирование один раз за время жизни планировщика: сообщение в цикле залило бы консоль.
        private static void LogOnce(ref bool flag, string message)
        {
            if (flag) return;
            flag = true;
            Debug.LogWarning(message);
        }
    }
}
