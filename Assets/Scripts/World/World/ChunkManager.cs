using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Стриминг чанков: дешёвая видимость мгновенно, дорогое применение и выгрузка — под бюджетом времени.
    /// Порядок шагов в кадре фиксирован: видимость, применение, выгрузка, планирование, запуск фоновых задач.
    /// </summary>
    public class ChunkManager : MonoBehaviour
    {
        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("ChunkManager.Update");

        [Header("Отладка")]
        [Tooltip("Сколько чанков сейчас загружено")]
        [SerializeField] private int _loadedCount;
        [Tooltip("Сколько чанков видно")]
        [SerializeField] private int _visibleCount;
        [Tooltip("Сколько чанков ждёт в очереди")]
        [SerializeField] private int _queuedCount;
        [Tooltip("Сколько чанков свободно в пуле")]
        [SerializeField] private int _pooledCount;

        // Все коллекции ниже трогает только main thread: фоновая генерация не имеет к ним доступа,
        // она возвращает результат через await Awaitable.MainThreadAsync() и очередь _ready.
        private readonly List<ChunkCoord> _toLoad = new List<ChunkCoord>();
        private readonly List<ChunkCoord> _toUnload = new List<ChunkCoord>();
        private readonly HashSet<ChunkCoord> _loaded = new HashSet<ChunkCoord>();
        private readonly Dictionary<ChunkCoord, Chunk> _activeChunks = new Dictionary<ChunkCoord, Chunk>();
        private readonly HashSet<ChunkCoord> _pending = new HashSet<ChunkCoord>();
        private readonly Queue<ChunkData> _ready = new Queue<ChunkData>();

        /// <summary>Координаты чанков с включённым рендером; этот же набор читает растительность.</summary>
        private readonly HashSet<ChunkCoord> _visibleCoords = new HashSet<ChunkCoord>();

        /// <summary>Окно времени стриминга за 60 кадров для пика в HUD.</summary>
        private readonly float[] _streamingMsWindow = new float[60];

        private WorldConfig _cfg;
        private BiomeConfig[] _biomes;
        private POIConfig _poiCfg;
        private POIManager _poi;
        private HeightField _heightField;
        private TerrainGenerator _generator;
        private ChunkPool _pool;
        private ChunkDataPool _dataPool;
        private ChunkStreamingPlanner _planner;
        private VegetationSpawner _vegetation;
        private AnimalSpawner _animalSpawner;
        private BuildingSpawner _buildingSpawner;
        private Transform _target;
        private Transform _chunkRoot;
        private int _maxInFlight;
        private int _inFlightCount;
        private int _streamingMsCursor;
        private int _meshAppliedCount;
        private int _generatingCount;
        private int _poiCount;
        private ChunkCoord _lastPlannedCoord;
        private bool _hasPlanned;

        // Пики собраны здесь, а не авто-свойствами: Unity сериализует авто-свойство как
        // `<Имя>k__BackingField`, и после перезагрузки домена пик восстанавливался бы вместе
        // с ним, отчитываясь о работе, которой в текущем домене не было (§5 PROJECT_CONTEXT).
        // Обычное поле без [SerializeField] не сериализуется и честно начинается с нуля.
        private int _peakAppliedPerFrame;
        private float _peakVisibilityMs;
        private float _peakApplyMs;
        private float _peakUnloadMs;
        private float _peakAcquireMs;

        /// <summary>Буфер окна POI: заполняется в main thread, поэтому не шарится с фоновой генерацией.</summary>
        private readonly List<POI> _poiScratch = new List<POI>(16);

        /// <summary>Буфер окна дорожного графа: расширен на один чанк за радиусом отрисовки.</summary>
        private readonly List<POI> _roadScratch = new List<POI>(64);

        private RoadNetwork _roadNetwork;
        private RoadConfig _roadConfig;
        private RoadPathPlanner _pathPlanner;
        private bool _roadsDirty;
        private int _roadPoiCount;
        private RoadCorridorIndex _roadCorridor = RoadCorridorIndex.Empty;
        private int _lastRoadPathCacheVersion = -1;
        private float _roadCorridorRadius;
        private readonly List<ChunkCoord> _roadCorridorCleanupCoords = new List<ChunkCoord>(64);
        private int _roadCorridorCleanupCursor;

        /// <summary>Число загруженных чанков для HUD.</summary>
        public int LoadedCount => _loadedCount;
        /// <summary>Число видимых чанков для HUD.</summary>
        public int VisibleCount => _visibleCount;
        /// <summary>Число чанков в очереди для HUD.</summary>
        public int QueuedCount => _queuedCount;
        /// <summary>Число свободных чанков в пуле для HUD.</summary>
        public int PooledCount => _pooledCount;
        /// <summary>Число чанков с применённым мешем, но выключенным рендером.</summary>
        public int MeshAppliedCount => _meshAppliedCount;
        /// <summary>Число чанков, генерирующихся в фоне прямо сейчас.</summary>
        public int GeneratingCount => _generatingCount;
        /// <summary>Число чанков, сгенерированных в фоне и ждущих применения.</summary>
        public int ReadyCount => _ready.Count;
        /// <summary>Число фоновых генераций, идущих прямо сейчас.</summary>
        public int InFlightCount => _inFlightCount;
        /// <summary>Предел одновременных фоновых генераций.</summary>
        public int MaxInFlight => _maxInFlight;
        /// <summary>
        /// Готовность менеджера. Выводится из наличия пула, а не из отдельного флага:
        /// авто-свойство-флаг Unity сериализует как backing field, и при перезагрузке домена
        /// (правка скрипта в play mode) он восстанавливается как true, тогда как plain-классы
        /// (_pool, _generator, _planner) не сериализуются и становятся null. Итог — NRE каждый кадр,
        /// потому что Initialize() выходит по флагу, не создав подсистемы.
        /// </summary>
        public bool IsInitialized => _pool != null;
        /// <summary>Сколько чанков было применено в прошлом кадре.</summary>
        public int AppliedLastFrame { get; private set; }
        /// <summary>Сколько переключений рендера произошло в прошлом кадре.</summary>
        public int VisibilityChangesLastFrame { get; private set; }
        /// <summary>Сколько чанков было выгружено в прошлом кадре.</summary>
        public int UnloadedLastFrame { get; private set; }
        /// <summary>Время стриминга в прошлом кадре, миллисекунды.</summary>
        public float StreamingMsLastFrame { get; private set; }
        /// <summary>Пик времени стриминга за последние 60 кадров, миллисекунды.</summary>
        public float StreamingMsPeak60 { get; private set; }
        /// <summary>Наибольшее число применений за кадр с момента запуска, для проверки бюджета.</summary>
        public int PeakAppliedPerFrame => _peakAppliedPerFrame;
        /// <summary>Сколько ChunkData создано пулом; в цикле стриминга не растёт.</summary>
        public int ChunkDataCreated => _dataPool != null ? _dataPool.CreatedCount : 0;
        /// <summary>Сколько ChunkData лежит в пуле свободными.</summary>
        public int ChunkDataPooled => _dataPool != null ? _dataPool.CountInPool : 0;
        /// <summary>Время шага видимости в прошлом кадре, миллисекунды.</summary>
        public float VisibilityMsLastFrame { get; private set; }
        /// <summary>Время шага применения мешей в прошлом кадре, миллисекунды.</summary>
        public float ApplyMsLastFrame { get; private set; }
        /// <summary>Время шага выгрузки в прошлом кадре, миллисекунды.</summary>
        public float UnloadMsLastFrame { get; private set; }
        /// <summary>Время планирования в прошлом кадре, миллисекунды.</summary>
        public float PlanMsLastFrame { get; private set; }
        /// <summary>Время получения чанков из пула в прошлом кадре, миллисекунды.</summary>
        public float AcquireMsLastFrame { get; private set; }
        /// <summary>Сколько чанков получено из пула в прошлом кадре.</summary>
        public int AcquiredLastFrame { get; private set; }
        /// <summary>Пик времени шага видимости за всю работу, миллисекунды.</summary>
        public float PeakVisibilityMs => _peakVisibilityMs;
        /// <summary>Пик времени применения мешей за всю работу, миллисекунды.</summary>
        public float PeakApplyMs => _peakApplyMs;
        /// <summary>Пик времени выгрузки за всю работу, миллисекунды.</summary>
        public float PeakUnloadMs => _peakUnloadMs;
        /// <summary>Пик времени получения чанков из пула за всю работу, миллисекунды.</summary>
        public float PeakAcquireMs => _peakAcquireMs;
        /// <summary>Время шага пересчёта графа дорог в прошлом кадре, миллисекунды.</summary>
        public float RoadMsLastFrame { get; private set; }
        /// <summary>Время деспавна животных в прошлом кадре, миллисекунды.</summary>
        public float AnimalMsLastFrame { get; private set; }
        /// <summary>Число POI в окне 3x3 вокруг последнего сгенерированного чанка, для HUD.</summary>
        public int PoiCount => _poiCount;
        /// <summary>Число POI в окне графа дорог, для HUD.</summary>
        public int RoadPoiCount => _roadPoiCount;
        /// <summary>Время последнего пересчёта графа дорог, миллисекунды.</summary>
        public float RoadRebuildMs => _roadNetwork != null ? _roadNetwork.LastRebuildMs : 0f;
        /// <summary>Время шага постановки задач планировщику в прошлом кадре, миллисекунды.</summary>
        public float PathPlanMsLastFrame { get; private set; }
        /// <summary>Число путей в кэше планировщика, для HUD.</summary>
        public int PathCacheCount { get; private set; }
        /// <summary>Число задач путей, ждущих расчёта, для HUD.</summary>
        public int PathsQueued { get; private set; }
        /// <summary>Сколько путей посчитано с момента старта, для HUD.</summary>
        public int PathsBuilt { get; private set; }
        /// <summary>Сколько путей снято: отмена, выгрузка POI или отказ A*, для HUD.</summary>
        public int PathsCancelled { get; private set; }
        /// <summary>Число занятых воркеров планировщика, для HUD.</summary>
        public int BusyPathWorkers { get; private set; }
        /// <summary>Оценка стоимости одной задачи пути в миллисекундах, для HUD.</summary>
        public float EstimatedPathMs { get; private set; }

        /// <summary>Медиана времени задачи планировщика по окну последних замеров, мс.</summary>
        public float PathMedianMs { get; private set; }

        /// <summary>Время последней завершённой задачи планировщика, мс.</summary>
        public float PathLastMs { get; private set; }

        /// <summary>Число воркеров планировщика, заданное RoadConfig.</summary>
        public int PathWorkerCount { get; private set; }

        /// <summary>Собирает генератор, пулы и планировщик стриминга.</summary>
        public void Initialize(WorldConfig cfg, BiomeConfig[] biomes, POIConfig poiCfg, POIManager poi, Transform target)
        {
            if (IsInitialized) return;
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            _target = target != null ? target : throw new ArgumentNullException(nameof(target));
            _biomes = biomes;
            _poiCfg = poiCfg;
            _poi = poi;

            _heightField = new HeightField();
            _heightField.Initialize(_cfg, _biomes);
            if (_poi != null) _heightField.BindPOISource(_poi);

            _generator = new TerrainGenerator();
            _generator.Initialize(_heightField);

            _pool = new ChunkPool(_cfg, _cfg.TerrainMaterial);
            _dataPool = new ChunkDataPool();
            _planner = new ChunkStreamingPlanner();

            var root = new GameObject("Chunks");
            root.transform.SetParent(transform, false);
            _chunkRoot = root.transform;

            // Прогрев пула на весь круг задела: GameObject, компоненты и меш создаются один раз
            // при загрузке сцены, а не всплеском на телепорте. Без прогрева первый круг полёта
            // создаёт 441 объект внутри кадров и тянет за собой сборку мусора на секунды:
            // замерено p50 роста managed на круге 1008 -> 1228 МБ и кадры по 2-3 с.
            _pool.Prewarm(LatticeCount(_cfg.TargetRadiusChunks + _cfg.UnloadHysteresis + 1), _chunkRoot);

            // Больше одновременных фоновых задач душат main thread и не ускоряют стриминг.
            _maxInFlight = Mathf.Max(1, SystemInfo.processorCount - 1);
        }

        /// <summary>Подключает растительность: она получает набор видимых чанков и рисует только их.</summary>
        public void SetVegetationSpawner(VegetationSpawner vegetation)
        {
            _vegetation = vegetation;
            _vegetation?.SetVisibleChunks(_visibleCoords);
        }

        /// <summary>Подключает спавнер зданий: он ставит маркеры POI на площадках вместе с чанком.</summary>
        public void SetBuildingSpawner(BuildingSpawner spawner) => _buildingSpawner = spawner;

        /// <summary>Подключает спавнер животных: он получает событие загрузки и выгрузки каждого чанка.</summary>
        public void SetAnimalSpawner(AnimalSpawner spawner) => _animalSpawner = spawner;

        /// <summary>Подключает граф дорог: он пересчитывается по событию смены набора POI, не каждый кадр.</summary>
        public void SetRoadNetwork(RoadNetwork roads, RoadConfig cfg)
        {
            _roadNetwork = roads;
            _roadConfig = cfg;
            _roadsDirty = true;
        }

        /// <summary>
        /// Подключает планировщик путей: он получает рёбра графа и позицию игрока, а считает
        /// задачи в своих фоновых воркерах. Без него граф остаётся без путей (только Gizmos).
        /// </summary>
        public void SetPathPlanner(RoadPathPlanner planner) => _pathPlanner = planner;

        internal void SetRoadCorridorRadius(float radius)
        {
            _roadCorridorRadius = Mathf.Max(0f, radius);
        }

        internal bool IsRoadExcluded(float worldX, float worldZ)
        {
            RoadCorridorIndex corridor = _roadCorridor;
            return corridor != null && corridor.IsNearRoad(worldX, worldZ);
        }

        /// <summary>
        /// Порядок шагов важен: сначала видимость (игрок видит мир), потом применение (наполняем задел),
        /// потом выгрузка (освобождаем память). Обратный порядок дал бы кадр, где дальнее уже выгружено,
        /// а ближнее ещё не применено.
        /// </summary>
        private void Update()
        {
            if (!IsInitialized) return;

            using (UpdateMarker.Auto())
            {
                var budget = new FrameBudget(_cfg.StreamingBudgetMs);

                // 1. Дешёвое: видимость. Без бюджета по времени, но с лимитом изменений на кадр.
                long stepStart = Stopwatch.GetTimestamp();
                VisibilityChangesLastFrame = UpdateVisibility(_cfg.RenderRadiusChunks, _cfg.MaxVisibilityChangesPerFrame);
                if (VisibilityChangesLastFrame > 0) _vegetation?.MarkBatchesDirty();
                VisibilityMsLastFrame = StepMs(stepStart);

                // 2. Дорогое: применение мешей, под бюджетом времени.
                stepStart = Stopwatch.GetTimestamp();
                ApplyReadyChunksWithinBudget(budget);
                ApplyMsLastFrame = StepMs(stepStart);

                // 3. Выгрузка, тоже под бюджетом и ПОСЛЕ применения.
                stepStart = Stopwatch.GetTimestamp();
                UnloadWithinBudget(budget);
                UnloadMsLastFrame = StepMs(stepStart);

                // 4. Планирование: только при смене чанка игрока, оно дешёвое (списки координат).
                stepStart = Stopwatch.GetTimestamp();
                PlanIfNeeded();
                PlanMsLastFrame = StepMs(stepStart);

                // 5. Материализация плана под бюджетом: _pool.Get создаёт GameObject, MeshFilter,
                //    MeshRenderer и Mesh, и при телепорте это сотни объектов за кадр — тот самый фриз.
                stepStart = Stopwatch.GetTimestamp();
                AcquiredLastFrame = AcquireWithinBudget(budget);
                AcquireMsLastFrame = StepMs(stepStart);

                // 6. Запуск фоновых генераций — по числу, они не в main thread.
                StartQueuedGenerations();

                // 7. Граф дорог: только по событию смены набора POI, с троттлингом внутри Rebuild.
                stepStart = Stopwatch.GetTimestamp();
                RebuildRoadsIfNeeded();
                RoadMsLastFrame = StepMs(stepStart);

                // 8. Планировщик путей ПОСЛЕ графа: он ставит задачи на его рёбра. Сам расчёт идёт
                //    в фоновых воркерах, здесь только постановка задач и перенос готовых результатов.
                stepStart = Stopwatch.GetTimestamp();
                PlanPathsIfNeeded();
                RefreshRoadCorridorIfNeeded();
                PathPlanMsLastFrame = StepMs(stepStart);

                // 8. Животные: деспавн по дистанции. Спавн идёт по событию применения чанка,
                // своего Update у спавнера нет — иначе он обходил бы чанки вне порядка кадра.
                stepStart = Stopwatch.GetTimestamp();
                _animalSpawner?.Tick(_target.position);
                AnimalMsLastFrame = StepMs(stepStart);

                StreamingMsLastFrame = (float)budget.ElapsedMs;
                PushStreamingTime(StreamingMsLastFrame);
                if (VisibilityMsLastFrame > _peakVisibilityMs) _peakVisibilityMs = VisibilityMsLastFrame;
                if (ApplyMsLastFrame > _peakApplyMs) _peakApplyMs = ApplyMsLastFrame;
                if (UnloadMsLastFrame > _peakUnloadMs) _peakUnloadMs = UnloadMsLastFrame;
                if (AcquireMsLastFrame > _peakAcquireMs) _peakAcquireMs = AcquireMsLastFrame;
                RefreshCounters();
            }
        }

        /// <summary>
        /// Освобождает нативную память при выключении объекта: без этого MeshData и инстансы
        /// резидентных чанков остаются в нативном аллокаторе до перезагрузки домена.
        /// </summary>
        private void OnDestroy()
        {
            if (IsInitialized) ReleaseAll();
        }

        /// <summary>Возвращает все чанки в пул при пересборке мира.</summary>
        public void ReleaseAll()
        {
            _animalSpawner?.ReleaseAll();
            _vegetation?.ReleaseAllInstances();

            foreach (KeyValuePair<ChunkCoord, Chunk> pair in _activeChunks)
            {
                ChunkData data = pair.Value.ReleaseTo(_pool);
                data?.DisposeNativeBuffers();
                if (data != null) _dataPool.Return(data);
            }

            _activeChunks.Clear();
            _loaded.Clear();
            _pending.Clear();
            _visibleCoords.Clear();

            // Готовые, но не применённые данные держат нативную память: без этого цикла
            // Regenerate оставлял бы в пуле нативные буферы мешей навсегда.
            while (_ready.Count > 0)
            {
                ChunkData ready = _ready.Dequeue();
                ready.DisposeNativeBuffers();
                _dataPool.Return(ready);
            }

            _toLoad.Clear();
            _toUnload.Clear();
            _inFlightCount = 0;
            _hasPlanned = false;
            _roadsDirty = true;

            // Материализация плана вернёт эти чанки первой же итерацией AcquireWithinBudget:
            // вызов не обязан сам грузить мир заново, планировщик увидит пустой набор загруженных.
            RefreshCounters();
        }

        /// <summary>
        /// Число координат в квадрате со стороной 2r+1. Пул греется по КВАДРАТУ, а не по кругу:
        /// планировщик грузит круг радиуса targetRadius, а выгрузка держит квадрат гистерезиса,
        /// и запас на квадрат гарантирует, что на телепорте новые объекты не создаются вообще.
        /// </summary>
        private static int LatticeCount(int radius)
        {
            int side = radius * 2 + 1;
            return side * side;
        }

        /// <summary>Квадрат расстояния между координатами чанков.</summary>
        public static int SquaredDistance(ChunkCoord a, ChunkCoord b)
        {
            int dx = a.X - b.X;
            int dz = a.Z - b.Z;
            return dx * dx + dz * dz;
        }

        /// <summary>
        /// Применяет видимость одного чанка по дистанции до центра.
        /// Возвращает true, только если состояние действительно изменилось: дёргать enabled каждый кадр
        /// нельзя, это триггерит перестройку батчей.
        /// </summary>
        public static bool ApplyVisibility(Chunk chunk, ChunkCoord center, int renderRadius)
        {
            if (chunk == null) return false;
            if (chunk.State != ChunkState.MeshApplied && chunk.State != ChunkState.Visible) return false;

            bool visible = SquaredDistance(chunk.Coord, center) <= renderRadius * renderRadius;
            if (visible == chunk.IsVisible) return false;

            chunk.SetVisible(visible);
            return true;
        }

        /// <summary>Переключает рендер чанков по радиусу отрисовки; число переключений за кадр ограничено.</summary>
        public int UpdateVisibility(int renderRadius, int maxChanges)
        {
            Vector3 position = _target.position;
            ChunkCoord playerCoord = ChunkCoord.FromWorld(position.x, position.z, _cfg.ChunkSize);

            int changes = 0;
            _visibleCoords.Clear();

            foreach (KeyValuePair<ChunkCoord, Chunk> pair in _activeChunks)
            {
                Chunk chunk = pair.Value;
                if (chunk.State != ChunkState.MeshApplied && chunk.State != ChunkState.Visible) continue;

                // Лимит не сбрасывает уже видимое: иначе включённый рендер погас бы до следующего кадра.
                if (changes >= maxChanges)
                {
                    if (chunk.IsVisible) _visibleCoords.Add(pair.Key);
                    continue;
                }

                if (ApplyVisibility(chunk, playerCoord, renderRadius)) changes++;
                if (chunk.IsVisible) _visibleCoords.Add(pair.Key);
            }

            return changes;
        }

        /// <summary>
        /// Применяет готовые данные в main thread. Бюджет — это «не начинать новую операцию, если он исчерпан»:
        /// применение меша атомарно и прервать его на середине нельзя.
        /// </summary>
        public int ApplyReadyChunksWithinBudget(in FrameBudget budget)
        {
            int cap = _cfg.MaxChunksAppliedPerFrame;
            int applied = 0;

            while (_ready.Count > 0 && applied < cap && budget.HasTimeLeft())
            {
                ChunkData data = _ready.Dequeue();
                _pending.Remove(data.Coord);
                _inFlightCount--;

                // Чанк мог быть выгружен, пока его данные считались в фоне: тогда результат просто отбрасывается.
                if (_activeChunks.TryGetValue(data.Coord, out Chunk chunk) && chunk.State == ChunkState.DataReady)
                {
                    chunk.ApplyChunkData(data);
                    _heightField.BuildChunkCache(data.Coord, data.Heights);

                    // Инстансы посчитаны в фоне вместе с мешем, здесь только регистрация результата.
                    _vegetation?.RegisterInstances(data);
                    SpawnPoiMarkers(chunk);

                    // Животные появляются после HeightField.BuildChunkCache: спавнер берёт высоту
                    // билинейно по кэшу этого чанка, поэтому звери стоят ровно на меше.
                    if (_animalSpawner != null) _animalSpawner.SpawnInChunk(data.Coord, _target.position);

                    applied++;
                    continue;
                }

                data.DisposeNativeBuffers();
                _dataPool.Return(data);
            }

            if (_inFlightCount < 0) _inFlightCount = 0;
            AppliedLastFrame = applied;
            if (applied > _peakAppliedPerFrame) _peakAppliedPerFrame = applied;
            return applied;
        }

        /// <summary>
        /// Выгружает дальние чанки по бюджету. Список готовит <see cref="PlanIfNeeded"/> и сортирует дальние
        /// первыми, поэтому при телепорте за кадр освобождается столько чанков, сколько влезает в бюджет.
        /// </summary>
        public int UnloadWithinBudget(in FrameBudget budget)
        {
            int processed = 0;

            for (int i = 0; i < _toUnload.Count; i++)
            {
                if (!budget.HasTimeLeft()) break;

                ChunkCoord coord = _toUnload[i];
                processed++;
                if (!_activeChunks.TryGetValue(coord, out Chunk chunk)) continue;

                _activeChunks.Remove(coord);
                _loaded.Remove(coord);
                _pending.Remove(coord);
                _roadsDirty = true;

                // Порядок важен: ReleaseInstances должен увидеть чанк ещё видимым, иначе он не
                // пометит батчи грязными и матрицы выгруженного чанка останутся в отрисовке.
                _vegetation?.ReleaseInstances(coord);
                _visibleCoords.Remove(coord);

                // Животные чанка уходят в пул вместе с ним: их высота и площадка POI живут
                // в данных чанка, которого после ReleaseTo уже нет.
                _animalSpawner?.DespawnChunk(coord);

                // Маркеры снимаются до возврата чанка в пул: спавнер ищет объекты по id POI,
                // и после ReleaseTo координата чанка уже сброшена.
                DespawnPoiMarkers(chunk);

                // Задачи путей с POI этого чанка снимаются: площадка уходит, путь к ней больше
                // не нужен, а его кэш занимает место. Список POI берётся ДО возврата чанка в пул.
                CancelPathsForChunk(chunk);

                // MeshData и инстансы — нативная память: освобождаются здесь, пул ChunkData её не касается.
                ChunkData data = chunk.ReleaseTo(_pool);
                data?.DisposeNativeBuffers();
                if (data != null) _dataPool.Return(data);
            }

            if (processed > 0) _toUnload.RemoveRange(0, processed);
            UnloadedLastFrame = processed;
            return processed;
        }

        /// <summary>
        /// Достаёт из пула объекты чанков для координат, накопленных <see cref="PlanIfNeeded"/>.
        /// <see cref="ChunkPool.Get"/> создаёт GameObject с компонентами и меш — при телепорте это сотни
        /// объектов за один кадр, поэтому шаг идёт под бюджетом времени, как применение и выгрузка.
        /// Пул переиспользует объекты, так что после первого круга работа тут почти нулевая.
        /// </summary>
        public int AcquireWithinBudget(in FrameBudget budget)
        {
            int acquired = 0;

            for (int i = 0; i < _toLoad.Count; i++)
            {
                if (!budget.HasTimeLeft()) break;

                ChunkCoord coord = _toLoad[i];
                if (!_activeChunks.ContainsKey(coord))
                {
                    Chunk chunk = _pool.Get(_chunkRoot);
                    chunk.SetCoord(coord);
                    _activeChunks[coord] = chunk;
                    _loaded.Add(coord);
                    _pending.Add(coord);
                }

                acquired++;
            }

            if (acquired > 0) _toLoad.RemoveRange(0, acquired);
            return acquired;
        }

        /// <summary>Формирует список загрузки и выгрузки при переходе игрока в новый чанк; сам ничего не грузит.</summary>
        private void PlanIfNeeded()
        {
            Vector3 position = _target.position;
            ChunkCoord playerCoord = ChunkCoord.FromWorld(position.x, position.z, _cfg.ChunkSize);
            if (_hasPlanned && playerCoord == _lastPlannedCoord) return;

            _lastPlannedCoord = playerCoord;
            _hasPlanned = true;
            _roadsDirty = true;

            int targetRadius = _cfg.TargetRadiusChunks;
            _planner.Plan(playerCoord, targetRadius, targetRadius + _cfg.UnloadHysteresis, _loaded, _toLoad, _toUnload);

            // _toLoad материализуется по бюджету в AcquireWithinBudget, который пропускает уже
            // активные координаты сам: отдельная фильтрация здесь была бы лишним проходом.
        }

        /// <summary>Запускает фоновые генерации для чанков в состоянии Queued в пределах лимита.</summary>
        private void StartQueuedGenerations()
        {
            if (_inFlightCount >= _maxInFlight) return;

            foreach (KeyValuePair<ChunkCoord, Chunk> pair in _activeChunks)
            {
                if (_inFlightCount >= _maxInFlight) break;
                Chunk chunk = pair.Value;
                if (chunk.State != ChunkState.Queued) continue;

                chunk.MarkGenerating();
                _inFlightCount++;
                RunQueuedGeneration(chunk.Coord);
            }
        }

        /// <summary>Запускает генерацию чанка и кладёт результат в очередь готовых, не блокируя Update.</summary>
        private void RunQueuedGeneration(ChunkCoord coord)
        {
            // Огонь-и-забывание: ожидать здесь нельзя, иначе Update встанет на время всей генерации.
            // Ошибки перехватываются внутри EnqueueWhenReadyAsync, поэтому потерянных исключений нет.
#pragma warning disable CS4014
            EnqueueWhenReadyAsync(coord);
#pragma warning restore CS4014
        }

        /// <summary>
        /// Ждёт фоновую генерацию чанка и кладёт результат в очередь готовых.
        /// Запись в очередь происходит в main thread, поэтому ChunkData не шарится между потоками.
        /// </summary>
        private async Awaitable EnqueueWhenReadyAsync(ChunkCoord coord)
        {
            ChunkData data;
            try
            {
                data = await GenerateAsync(coord);
            }
            catch (Exception e)
            {
                // Без этой ветки чанк навсегда остался бы в Generating и не попал ни в Ready, ни в Failed.
                UnityEngine.Debug.LogException(e);
                _pending.Remove(coord);
                _inFlightCount--;
                if (_inFlightCount < 0) _inFlightCount = 0;
                if (_activeChunks.TryGetValue(coord, out Chunk failed)) failed.MarkFailed();
                return;
            }

            EnqueueReady(data);
        }

        /// <summary>Кладёт готовые данные в очередь применения; вызывается из main thread.</summary>
        public void EnqueueReady(ChunkData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            if (_activeChunks.TryGetValue(data.Coord, out Chunk chunk) && chunk.State == ChunkState.Generating)
            {
                chunk.MarkDataReady();
            }

            _ready.Enqueue(data);
        }

        /// <summary>
        /// Генерирует данные чанка в фоне и возвращает управление в main thread;
        /// запись ChunkData завершена до возврата, поэтому читать её можно без синхронизации.
        /// </summary>
        public async Awaitable<ChunkData> GenerateAsync(ChunkCoord coord)
        {
            // AllocateWritableMeshData вызывается ТОЛЬКО из main thread (проверено на живом Unity:
            // из фонового потока летит "CreateNewMeshDatas can only be called from the main thread").
            // Сама аллокация стоит около 0.003 мс, тогда как заполнение 24 576 вершин — это те ~5 мс,
            // которые и должны уходить в фон. Поэтому буферы выделяются здесь, а пишутся в фоне.
            NativeMeshData buffers = NativeMeshData.Allocate(
                MeshBuilder.VertexCountFor(_cfg.ChunkSize),
                MeshBuilder.IndexCountFor(_cfg.ChunkSize));

            // Буфер данных берётся из пула тоже в main thread: Stack пула не потокобезопасен.
            ChunkData data = _dataPool.Rent(_cfg.ChunkSize, _biomes.Length, coord);

            try
            {
                await Awaitable.BackgroundThreadAsync();

                // В фоне: только математика и запись в нативные буферы, ни одного UnityEngine.Object.
                _generator.GenerateChunk(data, _cfg, _biomes, _poiCfg, _poi);
                data.MeshData = buffers;
                MeshBuilder.BuildTerrainMeshData(data, _cfg, buffers);

                // Расстановка растительности — часть ФОНОВОЙ генерации чанка, а не применения:
                // внутри job.Schedule(...).Complete(), и в фоне этот Complete никого не блокирует.
                _vegetation?.BuildInstancesInBackground(data);

                await Awaitable.MainThreadAsync();
                return data;
            }
            catch
            {
                // Возврат в main thread обязателен: нативная аллокация MeshData освобождается там же,
                // где создавалась, иначе нативный аллокатор остаётся с мусором. Буфер данных — в пул.
                await Awaitable.MainThreadAsync();
                buffers.Dispose();
                data.DisposeNativeBuffers();
                _dataPool.Return(data);
                throw;
            }
        }

        /// <summary>
        /// Пересчитывает граф дорог по событию: набор POI меняется при загрузке, выгрузке
        /// и переходе игрока в новый чанк. Окно сбора расширено на один чанк за радиусом отрисовки:
        /// POI ровно на границе зоны иначе то появляется, то исчезает, и сеть рвётся рывками.
        /// POI из внешнего кольца участвуют в графе, но маркеров и дорог в их чанках нет.
        /// </summary>
        private void RebuildRoadsIfNeeded()
        {
            if (!_roadsDirty || _roadNetwork == null || _poi == null) return;

            _roadsDirty = false;

            int radius = _cfg.RenderRadiusChunks + 1;
            Vector3 position = _target.position;
            ChunkCoord playerCoord = ChunkCoord.FromWorld(position.x, position.z, _cfg.ChunkSize);

            _roadScratch.Clear();
            _poi.CollectPOIs(playerCoord, radius, _roadScratch);
            _roadPoiCount = _roadScratch.Count;

            // Отложенный троттлингом пересчёт не теряется: следующий кадр снова увидит флаг.
            if (!_roadNetwork.Rebuild(_roadScratch, false)) _roadsDirty = true;
        }

        /// <summary>
        /// Ставит задачи планировщику на рёбра графа. Вызывается каждый кадр, но работа внутри
        /// дешёвая: планировщик пропускает пары, чей путь уже в кэше, и запускает задачи порциями
        /// по бюджету <c>RoadConfig.pathBudgetMs</c>. Сам A* идёт в фоновых воркерах.
        /// </summary>
        private void RefreshRoadCorridorIfNeeded()
        {
            if (_pathPlanner == null || _roadNetwork == null || _roadCorridorRadius <= 0f)
            {
                ProcessRoadCorridorCleanupQueue();
                return;
            }

            int version = _pathPlanner.CacheVersion;
            if (version != _lastRoadPathCacheVersion)
            {
                _lastRoadPathCacheVersion = version;
                _roadCorridor = RoadCorridorIndex.Build(_roadNetwork, _pathPlanner, _roadCorridorRadius);
                if (_roadCorridor.SegmentCount > 0)
                    ScheduleRoadCorridorCleanup();
            }

            ProcessRoadCorridorCleanupQueue();
        }

        private void ScheduleRoadCorridorCleanup()
        {
            _roadCorridorCleanupCoords.Clear();
            _roadCorridorCleanupCursor = 0;
            if (_vegetation == null) return;

            foreach (KeyValuePair<ChunkCoord, Chunk> pair in _activeChunks)
                _roadCorridorCleanupCoords.Add(pair.Key);
        }

        private void ProcessRoadCorridorCleanupQueue()
        {
            if (_vegetation == null) return;
            if (_roadCorridorCleanupCursor >= _roadCorridorCleanupCoords.Count) return;
            if (_roadCorridor == null || _roadCorridor.SegmentCount == 0)
            {
                _roadCorridorCleanupCoords.Clear();
                _roadCorridorCleanupCursor = 0;
                return;
            }

            int budget = 8;
            int processed = 0;
            while (_roadCorridorCleanupCursor < _roadCorridorCleanupCoords.Count && processed < budget)
            {
                ChunkCoord coord = _roadCorridorCleanupCoords[_roadCorridorCleanupCursor++];
                processed++;
                _vegetation.RemoveInstancesNearRoad(coord, _roadCorridor);
            }
        }

        private void PlanPathsIfNeeded()
        {
            if (_pathPlanner == null || _roadNetwork == null) return;

            // Позиция берётся у цели стриминга: приоритет путей считается от игрока, а не от камеры.
            Vector3 position = _target.position;
            _pathPlanner.Plan(position, _roadNetwork.Edges);
            PathCacheCount = _pathPlanner.CacheCount;
            PathsQueued = _pathPlanner.QueuedCount;
            PathsBuilt = _pathPlanner.BuiltCount;
            PathsCancelled = _pathPlanner.CancelledCount;
            BusyPathWorkers = _pathPlanner.BusyWorkers;
            EstimatedPathMs = _pathPlanner.EstimatedTaskMs;
            PathMedianMs = _pathPlanner.MedianTaskMs;
            PathLastMs = _pathPlanner.LastTaskMs;
            PathWorkerCount = _pathPlanner.WorkerCount;
        }

        /// <summary>
        /// Ставит маркеры POI, чьи площадки попадают в применённый чанк. Окно сборки — 3x3:
        /// площадка у границы чанка целиком принадлежит соседу, но её маркер обязан появиться и здесь.
        /// </summary>
        private void SpawnPoiMarkers(Chunk chunk)
        {
            if (_poi == null) return;

            _poiScratch.Clear();
            _poi.CollectPOIs(chunk.Coord, 1, _poiScratch);
            _poiCount = _poiScratch.Count;

            // Счётчик обновляется до проверки спавнера: HUD обязан показывать POI и тогда,
            // когда маркеры не ставятся (спавнер не задан).
            if (_buildingSpawner == null) return;

            float size = _cfg.ChunkSize;
            Vector3 origin = chunk.Coord.ToWorldOrigin(_cfg.ChunkSize);
            for (int i = 0; i < _poiScratch.Count; i++)
            {
                POI poi = _poiScratch[i];
                if (!IsInsideChunk(poi, origin, size)) continue;
                _buildingSpawner.Spawn(poi, BuildingConfigFor(poi), chunk.transform);
            }
        }

        /// <summary>Снимает маркеры POI выгружаемого чанка.</summary>
        private void DespawnPoiMarkers(Chunk chunk)
        {
            if (_buildingSpawner == null || _poi == null) return;

            _poiScratch.Clear();
            _poi.CollectPOIs(chunk.Coord, 1, _poiScratch);

            float size = _cfg.ChunkSize;
            Vector3 origin = chunk.Coord.ToWorldOrigin(_cfg.ChunkSize);
            for (int i = 0; i < _poiScratch.Count; i++)
            {
                POI poi = _poiScratch[i];
                if (!IsInsideChunk(poi, origin, size)) continue;
                _buildingSpawner.Despawn(poi);
            }
        }

        /// <summary>
        /// Снимает задачи и кэшированные пути для POI выгружаемого чанка. Мир стримится бесконечно:
        /// без этого кэш планировщика вырос бы на все площадки, мимо которых прошёл игрок.
        /// </summary>
        private void CancelPathsForChunk(Chunk chunk)
        {
            if (_pathPlanner == null || _poi == null) return;

            _poiScratch.Clear();
            _poi.CollectPOIs(chunk.Coord, 1, _poiScratch);

            float size = _cfg.ChunkSize;
            Vector3 origin = chunk.Coord.ToWorldOrigin(_cfg.ChunkSize);
            for (int i = 0; i < _poiScratch.Count; i++)
            {
                POI poi = _poiScratch[i];
                if (!IsInsideChunk(poi, origin, size)) continue;
                _pathPlanner.CancelPoi(poi.Id);
            }
        }

        /// <summary>Центр площадки лежит внутри этого чанка; маркер ставит ровно один чанк из окна.</summary>
        private static bool IsInsideChunk(in POI poi, Vector3 origin, float size)
        {
            if (poi.PlatformSize.x == 0) return false;

            float dx = poi.Position.x - origin.x;
            float dz = poi.Position.z - origin.z;
            return dx >= 0f && dz >= 0f && dx < size && dz < size;
        }

        /// <summary>Конфиг здания для типа POI; пустой список конфигов означает «зданий нет».</summary>
        private BuildingConfig BuildingConfigFor(in POI poi)
        {
            if (_poiCfg == null) return null;

            POIType[] types = _poiCfg.Types;
            if (poi.TypeId >= 0 && poi.TypeId < types.Length)
            {
                BuildingConfig fromType = types[poi.TypeId].BuildingConfig;
                if (fromType != null) return fromType;
            }

            BuildingConfig[] configs = _poiCfg.BuildingConfigs;
            if (configs == null || configs.Length == 0) return null;

            // Фолбэк по типу POI: у конфига здания есть собственный typeId, и первый совпавший
            // подходит POI больше, чем произвольный нулевой.
            for (int i = 0; i < configs.Length; i++)
            {
                if (configs[i] != null && configs[i].TypeId == poi.TypeId) return configs[i];
            }

            return configs[0];
        }

        /// <summary>Обновляет счётчики для HUD без аллокаций.</summary>
        private void RefreshCounters()
        {
            int visible = 0;
            int meshApplied = 0;
            int generating = 0;
            int queued = 0;

            foreach (KeyValuePair<ChunkCoord, Chunk> pair in _activeChunks)
            {
                switch (pair.Value.State)
                {
                    case ChunkState.Visible:
                        visible++;
                        break;
                    case ChunkState.MeshApplied:
                        meshApplied++;
                        break;
                    case ChunkState.DataReady:
                        // Данные готовы, но ждут бюджета: считается как «готово к применению», не как меш.
                        break;
                    case ChunkState.Generating:
                        generating++;
                        break;
                    case ChunkState.Queued:
                        queued++;
                        break;
                }
            }

            _loadedCount = _activeChunks.Count;
            _visibleCount = visible;
            _meshAppliedCount = meshApplied;
            _generatingCount = generating;
            _queuedCount = queued;
            _pooledCount = _pool.CountInPool;

            float peak = 0f;
            for (int i = 0; i < _streamingMsWindow.Length; i++)
            {
                if (_streamingMsWindow[i] > peak) peak = _streamingMsWindow[i];
            }

            StreamingMsPeak60 = peak;
        }

        /// <summary>Считает прошедшие миллисекунды с отметки шага.</summary>
        private static float StepMs(long startTicks) =>
            (float)((Stopwatch.GetTimestamp() - startTicks) * 1000d / Stopwatch.Frequency);

        /// <summary>Кладёт время стриминга кадра в кольцевое окно на 60 кадров.</summary>
        private void PushStreamingTime(float ms)
        {
            _streamingMsWindow[_streamingMsCursor] = ms;
            _streamingMsCursor++;
            if (_streamingMsCursor >= _streamingMsWindow.Length) _streamingMsCursor = 0;
        }
    }
}
