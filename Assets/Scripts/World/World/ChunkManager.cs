using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Стриминг чанков: планирование, фоновая генерация и применение в пределах бюджета кадра.</summary>
    public class ChunkManager : MonoBehaviour
    {
        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("ChunkManager.Update");

        [Header("Отладка")]
        [Tooltip("Сколько чанков сейчас загружено")]
        [SerializeField] private int _loadedCount;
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

        private WorldConfig _cfg;
        private BiomeConfig[] _biomes;
        private POIConfig _poiCfg;
        private POIManager _poi;
        private HeightField _heightField;
        private TerrainGenerator _generator;
        private ChunkPool _pool;
        private ChunkStreamingPlanner _planner;
        private VegetationSpawner _vegetation;
        private Transform _target;
        private Transform _chunkRoot;
        private int _maxInFlight;
        private int _inFlightCount;
        private ChunkCoord _lastPlannedCoord;
        private bool _hasPlanned;

        /// <summary>Число загруженных чанков для HUD.</summary>
        public int LoadedCount => _loadedCount;
        /// <summary>Число чанков в очереди для HUD.</summary>
        public int QueuedCount => _queuedCount;
        /// <summary>Число свободных чанков в пуле для HUD.</summary>
        public int PooledCount => _pooledCount;
        /// <summary>Число чанков, сгенерированных в фоне и ждущих применения.</summary>
        public int ReadyCount => _ready.Count;
        /// <summary>Число фоновых генераций, идущих прямо сейчас.</summary>
        public int InFlightCount => _inFlightCount;
        /// <summary>Предел одновременных фоновых генераций.</summary>
        public int MaxInFlight => _maxInFlight;
        /// <summary>Готовность менеджера после инициализации.</summary>
        public bool IsInitialized { get; private set; }
        /// <summary>Сколько чанков было применено в прошлом кадре; бюджет задаёт maxChunksAppliedPerFrame.</summary>
        public int AppliedLastFrame { get; private set; }
        /// <summary>Наибольшее число применений за кадр с момента запуска, для проверки бюджета.</summary>
        public int PeakAppliedPerFrame { get; private set; }

        /// <summary>Собирает генератор, пул и планировщик стриминга.</summary>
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
            _planner = new ChunkStreamingPlanner();

            var root = new GameObject("Chunks");
            root.transform.SetParent(transform, false);
            _chunkRoot = root.transform;

            // Больше одновременных фоновых задач душат main thread и не ускоряют стриминг.
            _maxInFlight = Mathf.Max(1, SystemInfo.processorCount - 1);
            IsInitialized = true;
        }

        /// <summary>Подключает систему растительности: чанк получает инстансы сразу после применения, теряет при выгрузке.</summary>
        public void SetVegetationSpawner(VegetationSpawner vegetation) => _vegetation = vegetation;

        /// <summary>Планирует загрузку и выгрузку и применяет готовые чанки в пределах бюджета кадра.</summary>
        private void Update()
        {
            if (!IsInitialized) return;

            using (UpdateMarker.Auto())
            {
                ApplyReadyChunks();
                PlanIfNeeded();
                StartQueuedGenerations();
                RefreshCounters();
            }
        }

        /// <summary>Возвращает все чанки в пул при пересборке мира.</summary>
        public void ReleaseAll() => throw new NotImplementedException("M5");

        /// <summary>Применяет готовые данные в main thread, не больше бюджета кадра.</summary>
        private void ApplyReadyChunks()
        {
            int budget = _cfg.MaxChunksAppliedPerFrame;
            int applied = 0;
            for (; applied < budget && _ready.Count > 0; applied++)
            {
                ChunkData data = _ready.Dequeue();
                _pending.Remove(data.Coord);
                _inFlightCount--;

                // Чанк мог быть выгружен, пока его данные считались в фоне: тогда результат просто отбрасывается.
                if (_activeChunks.TryGetValue(data.Coord, out Chunk chunk))
                {
                    chunk.ApplyChunkData(data);
                    _heightField.BuildChunkCache(data.Coord, data.Heights);
                    _vegetation?.BuildInstances(data);
                    continue;
                }

                data.MeshData?.Dispose();
            }

            if (_inFlightCount < 0) _inFlightCount = 0;
            AppliedLastFrame = applied;
            if (applied > PeakAppliedPerFrame) PeakAppliedPerFrame = applied;
        }

        /// <summary>Пересчитывает план стриминга при переходе игрока в новый чанк.</summary>
        private void PlanIfNeeded()
        {
            Vector3 position = _target.position;
            ChunkCoord playerCoord = ChunkCoord.FromWorld(position.x, position.z, _cfg.ChunkSize);
            if (_hasPlanned && playerCoord == _lastPlannedCoord) return;

            _lastPlannedCoord = playerCoord;
            _hasPlanned = true;

            int loadRadius = _cfg.ViewDistanceChunks;
            _planner.Plan(playerCoord, loadRadius, loadRadius + _cfg.UnloadHysteresis, _loaded, _toLoad, _toUnload);

            for (int i = 0; i < _toUnload.Count; i++)
            {
                ChunkCoord coord = _toUnload[i];
                if (!_activeChunks.TryGetValue(coord, out Chunk chunk)) continue;

                _activeChunks.Remove(coord);
                _loaded.Remove(coord);
                _pending.Remove(coord);
                _vegetation?.ReleaseInstances(coord);
                chunk.ReleaseTo(_pool);
            }

            for (int i = 0; i < _toLoad.Count; i++)
            {
                ChunkCoord coord = _toLoad[i];
                if (_activeChunks.ContainsKey(coord)) continue;

                Chunk chunk = _pool.Get(_chunkRoot);
                chunk.SetCoord(coord);
                _activeChunks[coord] = chunk;
                _loaded.Add(coord);
                _pending.Add(coord);
            }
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
                Debug.LogException(e);
                _pending.Remove(coord);
                _inFlightCount--;
                if (_inFlightCount < 0) _inFlightCount = 0;
                if (_activeChunks.TryGetValue(coord, out Chunk failed)) failed.MarkFailed();
                return;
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

            try
            {
                await Awaitable.BackgroundThreadAsync();

                // В фоне: только математика и запись в нативные буферы, ни одного UnityEngine.Object.
                ChunkData data = _generator.GenerateChunk(coord, _cfg, _biomes, _poiCfg, _poi);
                data.MeshData = buffers;
                MeshBuilder.BuildTerrainMeshData(data, _cfg, buffers);

                await Awaitable.MainThreadAsync();
                return data;
            }
            catch
            {
                // Возврат в main thread обязателен: нативная аллокация MeshData освобождается там же,
                // где создавалась, иначе нативный аллокатор остаётся с мусором.
                await Awaitable.MainThreadAsync();
                buffers.Dispose();
                throw;
            }
        }

        /// <summary>Обновляет счётчики для HUD без аллокаций.</summary>
        private void RefreshCounters()
        {
            _loadedCount = _activeChunks.Count;
            _queuedCount = _pending.Count - _inFlightCount;
            if (_queuedCount < 0) _queuedCount = 0;
            _pooledCount = _pool.CountInPool;
        }
    }
}
