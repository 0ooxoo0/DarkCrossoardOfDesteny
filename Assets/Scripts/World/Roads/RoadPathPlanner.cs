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
    /// Планировщик путей дорог: ставит задачи на рёбра графа по приоритету близости к игроку и считает
    /// их в фоне пулом воркеров. Связывает граф (M4a) и поиск A* (M4b-1), которых без него ничто не
    /// соединяло.
    ///
    /// ПОЧЕМУ ПУЛ, А НЕ ОДИН ЭКЗЕМПЛЯР. <see cref="RoadPathfinder"/> не потокобезопасен: буферы сетки
    /// (<c>_gScore</c>, <c>_open</c>, <c>_stamp</c>) переиспользуются между поисками. Значит у каждого
    /// воркера свой экземпляр.
    ///
    /// ПОЧЕМУ КЭШ ЗДЕСЬ, А НЕ В ВОРКЕРАХ. У <see cref="RoadPathfinder"/> кэш свой на экземпляр. Оставь
    /// его единственным — путь, посчитанный воркером №1, не увидел бы воркер №2, и та же пара
    /// пересчитывалась бы заново. Поэтому истина о посчитанном живёт здесь, а воркеры на свой кэш
    /// не полагаются.
    ///
    /// ЗАЧЕМ ЛЕНИВОСТЬ. Полный расчёт окна графа — 343 мс (23 ребра × ~15 мс) при радиусе 6 чанков
    /// и 1243 мс при 12. Игрок видит дороги только в радиусе отрисовки (320 м), остальное — впустую.
    /// Поэтому задачи берутся порциями по бюджету, начиная с ближайших к игроку.
    /// </summary>
    public class RoadPathPlanner
    {
        private static readonly ProfilerMarker PlanMarker = new ProfilerMarker("RoadPathPlanner.Plan");

        /// <summary>Сколько последних замеров держится для оценки стоимости задачи.</summary>
        private const int TimingWindow = 32;

        /// <summary>
        /// Стоимость одной задачи в ФИКСИРОВАННЫХ единицах бюджета. Бюджет кадра в миллисекундах
        /// переводится в эти единицы, а не в замеренное время: иначе число запущенных за прогон
        /// задач зависело бы от загрузки CPU, а с ним — состав кэша путей (§4.4, детерминизм).
        /// Значение 2 подобрано по прежней формуле: стартовая оценка была `_estimatedMs = 1f`,
        /// `perTask = 2 мс`, поэтому бюджет 8 мс пускал 4 задачи, а 2 мс — одну. Столько же
        /// выходит и здесь, при этом замеренная скорость машины на порцию больше не влияет.
        /// </summary>
        private const float EstimateUnits = 2f;

        /// <summary>Сколько единиц бюджета приходится на одну миллисекунду: 1 / 4 мс.</summary>
        private const float UnitsPerMs = 1f / EstimateUnits;

        /// <summary>Задача на расчёт пути одного ребра.</summary>
        private struct PathTask
        {
            /// <summary>Идентификатор первого POI; всегда меньший из пары.</summary>
            public long MinId;
            /// <summary>Идентификатор второго POI; всегда больший из пары.</summary>
            public long MaxId;
            /// <summary>Центр площадки первого POI, снятый в main thread.</summary>
            public Vector3 A;
            /// <summary>Центр площадки второго POI, снятый в main thread.</summary>
            public Vector3 B;
            /// <summary>Квадрат дистанции от игрока до СЕРЕДИНЫ ребра: ключ приоритета.</summary>
            public float Priority;
        }

        /// <summary>Запущенная задача: пара POI и её собственный токен отмены.</summary>
        private struct Running
        {
            /// <summary>Идентификатор первого POI пары.</summary>
            public long MinId;
            /// <summary>Идентификатор второго POI пары.</summary>
            public long MaxId;
            /// <summary>Токен задачи: связан с общим токеном планировщика, отменяется при выгрузке POI.</summary>
            public CancellationTokenSource Cts;
        }

        // Буферы переиспользуются между вызовами Plan: граф пересчитывается каждые 0.5 с,
        // и аллокация списков на каждый вызов дала бы мусор в main thread.
        private readonly List<PathTask> _queue = new List<PathTask>(64);
        private readonly List<PathTask> _scratch = new List<PathTask>(64);
        private readonly List<long> _keys = new List<long>(16);
        private readonly HashSet<long> _known = new HashSet<long>();
        private readonly Running[] _running = new Running[4];
        private readonly Dictionary<long, RoadPath> _cache = new Dictionary<long, RoadPath>(256);
        private readonly Dictionary<long, RoadPath> _ready = new Dictionary<long, RoadPath>(16);

        // Дистанция пары от игрока на момент расчёта: по ней вытесняются самые далёкие пути.
        // Отдельный словарь, а не поле RoadPath: путь — результат A* и о позиции игрока не знает.
        private readonly Dictionary<long, float> _distances = new Dictionary<long, float>(256);
        private readonly Dictionary<long, float> _readyDistance = new Dictionary<long, float>(16);
        private readonly Queue<int> _freeWorkers = new Queue<int>(4);
        private readonly Comparison<PathTask> _byPriority;

        private RoadConfig _cfg;
        private RoadNetwork _network;
        private RoadPathfinder[] _workers;
        private CancellationTokenSource _cts;
        private bool[] _busy;
        private float[] _timings;
        private float[] _timingSorted;
        private int _timingCursor;
        private int _timingCount;
        private int _queuedCount;
        private int _builtCount;
        private int _cancelledCount;
        private int _evictedCount;
        private float _estimatedMs = 1f;
        private float _medianMs;
        private float _lastTaskMs;
        private bool _synchronous;

        /// <summary>Создаёт планировщик с постоянным компаратором, чтобы не аллоцировать делегат на вызов.</summary>
        public RoadPathPlanner() => _byPriority = CompareByPriority;

        /// <summary>Число путей в кэше планировщика.</summary>
        public int CacheCount => _cache.Count;
        /// <summary>Число задач, ждущих расчёта.</summary>
        public int QueuedCount => _queuedCount;
        /// <summary>Сколько путей посчитано с момента создания.</summary>
        public int BuiltCount => _builtCount;
        /// <summary>Сколько путей снято: отмена при выгрузке POI либо отказ A*.</summary>
        public int CancelledCount => _cancelledCount;
        /// <summary>Сколько путей вытеснено из кэша по пределу.</summary>
        public int EvictedCount => _evictedCount;
        /// <summary>Оценка стоимости одной задачи в миллисекундах по последним замерам.</summary>
        public float EstimatedTaskMs => _estimatedMs;
        /// <summary>Медиана времени задачи по окну последних замеров, миллисекунды.</summary>
        public float MedianTaskMs => _medianMs;
        /// <summary>Время последней завершённой задачи, миллисекунды.</summary>
        public float LastTaskMs => _lastTaskMs;
        /// <summary>Число воркеров, заданное конфигом.</summary>
        public int WorkerCount => _workers != null ? _workers.Length : 0;

        /// <summary>Increments when new paths are stored into cache (main thread only).</summary>
        internal int CacheVersion { get; private set; }

        /// <summary>Сколько задач запущено в последнем вызове <see cref="Plan"/>: проверка бюджета.</summary>
        public int StartedLastPump { get; private set; }

        /// <summary>Сколько воркеров занято прямо сейчас.</summary>
        public int BusyWorkers
        {
            get
            {
                if (_busy == null) return 0;
                int busy = 0;
                for (int i = 0; i < _busy.Length; i++) if (_busy[i]) busy++;
                return busy;
            }
        }

        /// <summary>Готовность выводится из наличия воркеров, а не из авто-свойства (PROJECT_CONTEXT §5).</summary>
        public bool IsInitialized => _workers != null && _workers.Length > 0;

        /// <summary>Создаёт пул воркеров и общий кэш; повторный вызов ничего не делает.</summary>
        public void Initialize(RoadConfig cfg, ITerrainSampler terrain, RoadNetwork network)
        {
            if (IsInitialized) return;
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            if (terrain == null) throw new ArgumentNullException(nameof(terrain));

            _network = network;

            int count = cfg.PathWorkerCount;
            if (count < 1) count = 1;
            if (count > 4) count = 4;

            _workers = new RoadPathfinder[count];
            _busy = new bool[count];
            for (int i = 0; i < count; i++)
            {
                _workers[i] = new RoadPathfinder();
                _workers[i].Initialize(terrain, _cfg);
                _freeWorkers.Enqueue(i);
            }

            _timings = new float[TimingWindow];
            _timingSorted = new float[TimingWindow];
            _cts = new CancellationTokenSource();
        }

        /// <summary>Отменяет все задачи и освобождает токены; вызывается при уничтожении владельца.</summary>
        public void Dispose()
        {
            // Токены задач снимаются ДО общего: иначе связанный токен уже мёртв, а его CTS не освобождён.
            for (int i = 0; i < _running.Length; i++)
            {
                if (_running[i].Cts == null) continue;
                _running[i].Cts.Cancel();
                _running[i].Cts.Dispose();
                _running[i] = default;
            }

            if (_cts != null)
            {
                _cts.Cancel();
                _cts.Dispose();
                _cts = null;
            }

            _workers = null;
            _busy = null;
            _queue.Clear();
            _scratch.Clear();
            _keys.Clear();
            _known.Clear();
            _cache.Clear();
            _ready.Clear();
            _distances.Clear();
            _readyDistance.Clear();
            _freeWorkers.Clear();
            _queuedCount = 0;
        }

        /// <summary>
        /// Ставит задачи на рёбра графа, которых ещё нет в кэше, и запускает столько, сколько влезает
        /// в бюджет кадра. Список сортируется по дистанции от игрока до середины ребра, ближние первыми.
        ///
        /// Вызывается КАЖДЫЙ кадр, поэтому очередь НЕ сбрасывается: задачи, не влезшие в бюджет,
        /// остаются ждать следующего кадра. Сброс очереди означал бы, что при 30 задачах и бюджете
        /// на 2 задачи в кадр не выполнится ни одна — каждая снималась бы до того, как до неё дойдут.
        /// </summary>
        public void Plan(Vector3 playerPosition, IReadOnlyList<RoadEdge> edges)
        {
            if (!IsInitialized || edges == null) return;

            using (PlanMarker.Auto())
            {
                CollectResults();

                // Повторная постановка тех же задач запрещена: _known держит их до завершения.
                // Списки рёбер между вызовами почти не меняются, поэтому основная работа здесь —
                // дешёвый обход с проверкой HashSet.
                _scratch.Clear();

                for (int i = 0; i < edges.Count; i++)
                {
                    RoadEdge edge = edges[i];
                    long key = PackKey(edge.MinId, edge.MaxId);

                    // Проверка только по СВОЕМУ кэшу: кэш воркеров намеренно игнорируется,
                    // иначе вторая задача на ту же пару ушла бы вхолостую.
                    if (_cache.ContainsKey(key) || _known.Contains(key)) continue;

                    Vector3 a, b;
                    if (_network == null) continue;
                    if (!_network.TryGetPoint(edge.MinId, out a)) continue;
                    if (!_network.TryGetPoint(edge.MaxId, out b)) continue;

                    // Приоритет — по СЕРЕДИНЕ ребра, не по концам: ребро длиной 120 м может иметь
                    // дальний конец за пределами видимости, а середина при этом в кадре.
                    float midX = (a.x + b.x) * 0.5f;
                    float midZ = (a.z + b.z) * 0.5f;
                    float dx = midX - playerPosition.x;
                    float dz = midZ - playerPosition.z;

                    _known.Add(key);
                    _scratch.Add(new PathTask
                    {
                        MinId = edge.MinId,
                        MaxId = edge.MaxId,
                        A = a,
                        B = b,
                        Priority = dx * dx + dz * dz,
                    });
                }

                // Новые задачи добавляются к очереди и пересортировываются ЦЕЛИКОМ: приоритет зависит
                // от позиции игрока, и задача, бывшая дальней, могла стать ближней.
                if (_scratch.Count > 0)
                {
                    _queue.AddRange(_scratch);
                    _queue.Sort(_byPriority);
                }

                PumpTasks();
            }
        }

        /// <summary>
        /// Снимает задачи и пути, в которых участвует выгружаемый POI. Вызывается из
        /// <see cref="ChunkManager"/> после выгрузки чанка с POI.
        /// </summary>
        public void CancelPoi(long poiId)
        {
            if (!IsInitialized) return;

            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (_queue[i].MinId != poiId && _queue[i].MaxId != poiId) continue;
                _known.Remove(PackKey(_queue[i].MinId, _queue[i].MaxId));
                _queue.RemoveAt(i);
                _cancelledCount++;
            }

            // Запущенные задачи с этим POI отменяются через СВОЙ токен: общий токен планировщика
            // гасит всё разом и в мирное время не годится (§3.5 промта).
            for (int i = 0; i < _running.Length; i++)
            {
                if (_running[i].Cts == null) continue;
                if (_running[i].MinId != poiId && _running[i].MaxId != poiId) continue;
                _running[i].Cts.Cancel();
            }

            // Готовые пути с участием POI тоже уходят: площадка выгружена, путь к ней не нужен,
            // а место в кэше конечно. Признак участия — концы, а не ключ: ключ это хеш пары.
            _keys.Clear();
            foreach (KeyValuePair<long, RoadPath> pair in _cache)
            {
                RoadPath path = pair.Value;
                if (path.EndLow == poiId || path.EndHigh == poiId) _keys.Add(pair.Key);
            }

            for (int i = 0; i < _keys.Count; i++)
            {
                _cache.Remove(_keys[i]);
                _distances.Remove(_keys[i]);
                _cancelledCount++;
            }

            _queuedCount = _queue.Count;
        }


        /// <summary>
        /// Пробует взять готовый путь пары; путь доступен только после переноса в main thread.
        /// Невалидный путь (отказ A*) не отдаётся: в кэше он лежит лишь как отметка «считать нечего»,
        /// и вызывающий обязан увидеть именно «пути нет», а не пустышку (§4.14, решение 14).
        ///
        /// ВОЗВРАЩАЕТ ЖИВУЮ ССЫЛКУ на <see cref="RoadPath.Points"/>: копия не делается, потому что
        /// потребителей двое и оба читают путь в том же кадре, а копия на каждый вызов — это мусор
        /// в main thread. Мутировать точки ЗАПРЕЩЕНО: путь общий для всех потребителей и лежит
        /// в кэше планировщика. Нужна своя копия — копируй у себя (так делает RoadRenderer).
        /// </summary>
        public bool TryGetPath(long aId, long bId, out RoadPath path)
        {
            long low = aId < bId ? aId : bId;
            long high = aId < bId ? bId : aId;

            // Ключ — ХЕШ пары, и коллизия теоретически возможна: попаданием считается только
            // совпадение ОБОИХ концов, иначе при коллизии вернулся бы чужой маршрут. Проверка та же,
            // что в RoadPathfinder.FindPath; планировщик хранит концы в пути ровно для неё (§4.14).
            if (_cache.TryGetValue(PackKey(aId, bId), out path) && path.IsValid &&
                path.EndLow == low && path.EndHigh == high) return true;

            path = null;
            return false;
        }

        /// <summary>
        /// Пара посчитана — неважно, найден путь или A* отказал. Сверка концов та же, что
        /// в <see cref="TryGetPath"/>: иначе при коллизии хеша «посчитанной» считалась бы чужая пара.
        /// </summary>
        public bool IsResolved(long aId, long bId)
        {
            long low = aId < bId ? aId : bId;
            long high = aId < bId ? bId : aId;

            return _cache.TryGetValue(PackKey(aId, bId), out RoadPath path) &&
                   path.EndLow == low && path.EndHigh == high;
        }

        /// <summary>Запускает столько задач, сколько влезает в бюджет кадра по оценке.</summary>
        private void PumpTasks()
        {
            if (_cts == null) return;

            // Запас ×2 из прежней формулы ушёл вместе с миллисекундами: он существовал потому,
            // что замеренное время задачи приблизительно. Оценка берётся в ФИКСИРОВАННЫХ единицах
            // (EstimateUnits), а не в миллисекундах: цена кадра меняется от загрузки CPU, и бюджет
            // в мс решал бы, сколько пар успеет посчитаться за прогон, — а от этого зависит состав
            // кэша, то есть форма дорог на карте и в мире. Детерминизм здесь сквозное требование
            // (§4.4), поэтому он важнее точности бюджета: бюджет остаётся ограничителем времени,
            // но перестаёт быть источником недетерминизма.
            int affordable = (int)(_cfg.PathBudgetMs * UnitsPerMs);
            if (affordable < 1) affordable = 1;

            int started = 0;
            while (started < affordable && _queue.Count > 0 && _freeWorkers.Count > 0)
            {
                PathTask task = _queue[0];
                _queue.RemoveAt(0);
                int worker = _freeWorkers.Dequeue();
                _busy[worker] = true;
                started++;

                // Токен СВОЙ на задачу, связанный с общим: выгрузка POI гасит только её задачи,
                // а Dispose гасит всё разом (§3.5 промта).
                var taskCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                _running[worker] = new Running { MinId = task.MinId, MaxId = task.MaxId, Cts = taskCts };

                // «Огонь-и-забыть»: результат придёт в _ready через await MainThreadAsync,
                // Update не ждёт. Исключения гасятся внутри задачи.
                if (_synchronous) SettleTask(worker, task, taskCts, ComputePath(worker, task, taskCts.Token));
                else RunTaskAsync(worker, task, taskCts);
            }

            StartedLastPump = started;
            _queuedCount = _queue.Count;

            // Синхронный прогон доводит результат до кэша сразу: у теста нет следующего кадра,
            // в начале которого CollectResults обычно и срабатывает.
            if (_synchronous) CollectResults();
        }

        /// <summary>
        /// Считает задачи СИНХРОННО в вызывающем потоке, без <see cref="Awaitable"/>. Точка входа тестов:
        /// в EditMode Awaitable не прокручивается, а проверять кэш, приоритет и отмену надо.
        /// В игре не вызывается: там расчёт обязан идти в фоне (§4.1).
        /// </summary>
        public void PlanSynchronous(Vector3 playerPosition, IReadOnlyList<RoadEdge> edges)
        {
            _synchronous = true;
            try
            {
                Plan(playerPosition, edges);
            }
            finally
            {
                _synchronous = false;
            }
        }

        /// <summary>
        /// Считает один путь в фоне и переносит результат в main thread. Только <see cref="Awaitable"/>:
        /// смешивать его с Task в этом проекте запрещено (§4.1).
        /// </summary>
        private async void RunTaskAsync(int workerIndex, PathTask task, CancellationTokenSource taskCts)
        {
            try
            {
                CancellationToken token = taskCts.Token;

                await Awaitable.BackgroundThreadAsync();
                Result result = ComputePath(workerIndex, task, token);
                await Awaitable.MainThreadAsync();

                SettleTask(workerIndex, task, taskCts, result);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                _known.Remove(PackKey(task.MinId, task.MaxId));
                taskCts.Dispose();
                _running[workerIndex] = default;
                _busy[workerIndex] = false;
                _freeWorkers.Enqueue(workerIndex);
            }
        }

        /// <summary>Считает путь одного ребра в ТЕКУЩЕМ потоке; вызывается из фоновой секции и из тестов.</summary>
        private Result ComputePath(int workerIndex, PathTask task, CancellationToken token)
        {
            long start = Stopwatch.GetTimestamp();
            RoadPath path = _workers[workerIndex].FindPath(
                MakePoi(task.MinId, task.A), MakePoi(task.MaxId, task.B), token);
            float ms = (float)((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
            return new Result { Path = path, Ms = ms };
        }

        /// <summary>Готовый путь и время его расчёта: переносятся из фона в main thread одним значением.</summary>
        private struct Result
        {
            /// <summary>Найденный путь; невалиден при отказе A* или отмене.</summary>
            public RoadPath Path;
            /// <summary>Время поиска в миллисекундах.</summary>
            public float Ms;
        }

        /// <summary>
        /// Раскладывает результат задачи по кэшу и счётчикам. Вызывается в main thread — и из
        /// <see cref="RunTaskAsync"/> после возврата, и из синхронного прогона тестов.
        /// </summary>
        private void SettleTask(int workerIndex, PathTask task, CancellationTokenSource taskCts, Result result)
        {
            long key = PackKey(task.MinId, task.MaxId);

            RecordTiming(result.Ms);

            // Отменённый путь в кэш НЕ кладётся: следующий запрос должен посчитать заново, иначе
            // он получит пустышку и дорога исчезнет навсегда. Невалидный путь, наоборот, кладётся:
            // рельеф статичен и детерминирован, поэтому отказ A* повторится при любом следующем
            // расчёте, а ребро, разделённое хребтом, — норма (§4.14, решение 14). Без отметки
            // такая пара ставилась бы в очередь каждый кадр до конца жизни мира.
            _known.Remove(key);
            if (taskCts.Token.IsCancellationRequested) _cancelledCount++;
            else
            {
                _ready[key] = result.Path;

                // Дистанция запоминается вместе с путём: по ней кэш вытесняет самые далёкие пары.
                _readyDistance[key] = task.Priority;
            }

            // Токен задачи освобождается здесь же: свой CTS на задачу, иначе утечка.
            taskCts.Dispose();
            _running[workerIndex] = default;
            _busy[workerIndex] = false;
            _freeWorkers.Enqueue(workerIndex);
        }

        /// <summary>Переносит готовые пути из фоновой очереди в кэш; только main thread.</summary>
        private void CollectResults()
        {
            if (_ready.Count == 0) return;

            foreach (KeyValuePair<long, RoadPath> pair in _ready)
            {
                _cache[pair.Key] = pair.Value;
                _distances[pair.Key] = _readyDistance.TryGetValue(pair.Key, out float distance) ? distance : 0f;
                _builtCount++;
            }

            if (_ready.Count > 0)
                CacheVersion++;

            _ready.Clear();
            _readyDistance.Clear();
            TrimCache();
        }

        /// <summary>
        /// Держит кэш в пределе: мир стримится бесконечно, и без вытеснения кэш вырос бы на весь
        /// пройденный путь игрока. Вытесняются САМЫЕ ДАЛЁКИЕ от игрока пути, при равенстве дистанции —
        /// с большим ключом. Оба признака не зависят от порядка обхода словаря и порядка завершения
        /// фоновых задач, поэтому вытеснение детерминировано: два одинаковых прогона дают один кэш.
        /// </summary>
        private void TrimCache()
        {
            int limit = _cfg.PathCacheLimit;
            if (limit < 32) limit = 32;

            while (_cache.Count > limit)
            {
                if (!TryFindFarthest(out long victim)) return;

                _cache.Remove(victim);
                _distances.Remove(victim);
                _evictedCount++;
            }
        }

        /// <summary>Самый далёкий от игрока ключ кэша; при равенстве дистанции — наибольший ключ.</summary>
        private bool TryFindFarthest(out long victim)
        {
            victim = 0;
            bool found = false;
            float worstDistance = 0f;

            foreach (KeyValuePair<long, float> pair in _distances)
            {
                if (!_cache.ContainsKey(pair.Key)) continue;

                // Строгое «>» плюс проверка ключа: пара с равной дистанцией сравнивается по ключу,
                // поэтому результат не зависит от порядка обхода словаря.
                if (found && (pair.Value < worstDistance || (pair.Value == worstDistance && pair.Key <= victim))) continue;

                victim = pair.Key;
                worstDistance = pair.Value;
                found = true;
            }

            return found;
        }

        /// <summary>
        /// Кладёт замер времени задачи в кольцевое окно и пересчитывает оценку и p50.
        ///
        /// ЧЕСТНЫЙ ЗАМЕР ОТДЕЛЁН ОТ ПЛАНИРОВАНИЯ. `_estimatedMs` считается по РЕАЛЬНОМУ времени
        /// и потому зависит от загрузки CPU: пока бюджет планировался по нему, на медленной машине
        /// за прогон успевало посчитаться меньше пар, и состав кэша (а с ним форма дорог) расходился
        /// между одинаковыми прогонами — замерено падением теста 1577 против 1580. Планирование
        /// идёт по EstimateUnits и от замеров не зависит; здесь остаются только цифры для HUD.
        /// </summary>
        private void RecordTiming(float ms)
        {
            _timings[_timingCursor] = ms;
            _timingCursor++;
            if (_timingCursor >= _timings.Length) _timingCursor = 0;
            if (_timingCount < _timings.Length) _timingCount++;
            _lastTaskMs = ms;

            float total = 0f;
            for (int i = 0; i < _timingCount; i++) total += _timings[i];
            _estimatedMs = _timingCount > 0 ? total / _timingCount : 1f;

            // Медиана окна: копия массива и сортировка на задачу. Стоимость здесь не важна —
            // задач десятки за полёт, а HUD обязан показывать p50, а не только среднее (§5 промта).
            for (int i = 0; i < _timingCount; i++) _timingSorted[i] = _timings[i];
            System.Array.Sort(_timingSorted, 0, _timingCount);
            _medianMs = _timingCount > 0 ? _timingSorted[_timingCount / 2] : 0f;
        }

        /// <summary>Сравнивает задачи по приоритету; при равенстве — по идентификаторам, для детерминизма.</summary>
        private static int CompareByPriority(PathTask x, PathTask y)
        {
            if (x.Priority < y.Priority) return -1;
            if (x.Priority > y.Priority) return 1;
            if (x.MinId != y.MinId) return x.MinId < y.MinId ? -1 : 1;
            if (x.MaxId != y.MaxId) return x.MaxId < y.MaxId ? -1 : 1;
            return 0;
        }

        /// <summary>Ключ пары: идентификаторы упорядочены, поэтому (a,b) и (b,a) дают один ключ.</summary>
        public static long PackKey(long a, long b) => a < b ? PairHash(a, b) : PairHash(b, a);

        /// <summary>Смешивает пару идентификаторов в один ключ; формула скопирована из RoadPathfinder.</summary>
        private static long PairHash(long low, long high) => unchecked(low * (long)0x9E3779B97F4A7C15UL + high);

        /// <summary>POI-заглушка для A*: он читает только идентификатор и позицию центра площадки.</summary>
        private static POI MakePoi(long id, Vector3 position) => new POI
        {
            Id = id,
            Position = position,
            PlatformSize = new Vector2Int(1, 1),
            Height = position.y,
        };
    }
}
