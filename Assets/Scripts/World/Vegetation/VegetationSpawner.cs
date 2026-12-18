using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Burst-расстановка растительности по чанку и отрисовка инстансами без GameObject на объект.</summary>
    public class VegetationSpawner : MonoBehaviour
    {
        private static readonly ProfilerMarker BuildMarker = new ProfilerMarker("VegetationSpawner.BuildInstances");
        private static readonly ProfilerMarker RenderMarker = new ProfilerMarker("VegetationSpawner.RenderAll");

        /// <summary>Соль PRNG расстановки, отделяет её от прочих потребителей хеша координат.</summary>
        private const int PlacementSalt = 7;

        /// <summary>Имя материала-шаблона dissolve в Resources (без расширения).</summary>
        private const string OccluderTemplateResource = "CameraOcclusionVegetation";

        [Header("Настройки")]
        [Tooltip("Конфиг растительности")]
        [SerializeField] private VegetationConfig _vegetationConfig;
        [Tooltip("Число расставленных инстансов, для HUD")]
        [SerializeField] private int _instanceCount;

        // Инстансы чанков живут в нативной памяти: на объект сцены не приходится ни одного
        // GameObject, а выгрузка чанка освобождает буферы целиком.
        private readonly Dictionary<ChunkCoord, ChunkInstances> _instances = new Dictionary<ChunkCoord, ChunkInstances>();
        private readonly List<ChunkCoord> _releaseBuffer = new List<ChunkCoord>();
        private readonly List<GameObject> _prefabObjects = new List<GameObject>();
        private readonly List<VegetationKind> _prefabKinds = new List<VegetationKind>();
        private readonly List<Bounds> _prefabBounds = new List<Bounds>();

        /// <summary>Координаты чанков с включённым рендером; набор принадлежит ChunkManager.</summary>
        private HashSet<ChunkCoord> _visibleChunks;

        private WorldConfig _cfg;
        private VegetationConfig _vcfg;
        private NativeArray<BiomeParams> _biomeParams;
        private NativeArray<PrefabEntry> _prefabs;
        private VegetationRegistry _registry;
        private VegetationColliders _colliders;
        private Transform _colliderFocus;
        private HeightField _heightField;
        private StaticObstacleMap _obstacles;
        private readonly Dictionary<ChunkCoord, int> _obstacleOwners = new Dictionary<ChunkCoord, int>();
        private Batch[] _batches;
        private bool[] _hasBounds;
        private int[] _prefabCounts;
        private int[] _prefabCursor;
        private int _biomeCount;
        private int _gridSize;

        // Пики и счётчики «за всю работу» — обычные поля, а не авто-свойства: Unity сериализует
        // авто-свойство как `<Имя>k__BackingField`, и после перезагрузки домена счётчик
        // восстанавливался бы вместе с ним, отчитываясь о работе прошлого домена (§5).
        private double _peakRebuildMs;
        private int _rebuildCount;
        private bool _batchesDirty = true;

        /// <summary>
        /// Готовность системы растительности. Выводится из наличия таблицы префабов, а не из флага:
        /// флаг-автосвойство Unity сериализует, и при перезагрузке домена он вернётся как true,
        /// тогда как NativeArray и реестр не сериализуются и станут пустыми.
        /// </summary>
        public bool IsInitialized => _prefabs.IsCreated;
        /// <summary>Число расставленных инстансов для HUD.</summary>
        public int InstanceCount => _instanceCount;
        /// <summary>Длительность последней расстановки в миллисекундах, для HUD.</summary>
        public double LastBuildMs { get; private set; }
        /// <summary>Число чанков, инстансы которых сейчас в нативной памяти.</summary>
        public int ResidentChunkCount => _instances.Count;
        /// <summary>Длительность последней отрисовки в миллисекундах, для HUD.</summary>
        public double LastRenderMs { get; private set; }
        /// <summary>Число вызовов RenderMeshInstanced в последнем кадре, для HUD.</summary>
        public int LastDrawCalls { get; private set; }
        /// <summary>Число отсеянных кандидатов последнего построенного чанка, для отладки плотности.</summary>
        public int LastRejected { get; private set; }
        /// <summary>Число чанков, для которых сейчас хранятся инстансы.</summary>
        public int ChunkCount => _instances.Count;
        /// <summary>Число чанков, инстансы которых попали в батчи отрисовки в этом кадре.</summary>
        public int RenderedChunkCount { get; private set; }
        /// <summary>Длительность последней пересборки батчей, миллисекунды, для HUD.</summary>
        public double LastRebuildMs { get; private set; }
        /// <summary>Пик длительности пересборки батчей за всю работу, миллисекунды.</summary>
        public double PeakRebuildMs => _peakRebuildMs;
        /// <summary>Сколько пересборок батчей произошло за всю работу.</summary>
        public int RebuildCount => _rebuildCount;
        /// <summary>Число префабов в таблице расстановки.</summary>
        public int PrefabCount => _prefabs.IsCreated ? _prefabs.Length : 0;
        /// <summary>Число материалов, о которых написано предупреждение об отсутствии instancing.</summary>
        public int InstancingWarnings => _registry != null ? _registry.InstancingWarnings : 0;
        /// <summary>Поддерживают ли все материалы растительности GPU instancing.</summary>
        public bool InstancingSupported { get; private set; }
        /// <summary>Число включённых коллайдеров растительности, для HUD.</summary>
        public int ActiveColliders => _colliders != null ? _colliders.ActiveCount : 0;

        /// <summary>
        /// Предикат запрета растительности по мировым координатам: true — точка запрещена.
        /// Подключается к площадкам POI в M3 и к дорогам в M4; null означает «запретов нет».
        /// </summary>
        public Func<float, float, bool> Exclusion { get; set; }

        /// <summary>Событие о готовности инстансов чанка, для дорог и животных.</summary>
        public event Action<ChunkCoord> OnInstancesBuilt;

        /// <summary>Готовит таблицы биомов и префабов и проверяет поддержку инстансинга материалами.</summary>
        public void Initialize(WorldConfig cfg, VegetationConfig vcfg, BiomeConfig[] biomes, HeightField height)
        {
            if (IsInitialized) return;
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            if (biomes == null || biomes.Length == 0) throw new ArgumentException("Нужен хотя бы один биом", nameof(biomes));

            _vcfg = vcfg;
            _biomeCount = biomes.Length;
            _gridSize = cfg.ChunkSize + 1;
            _heightField = height;
            _registry = new VegetationRegistry();

            // Материал-шаблон dissolve лежит в Resources: сцена не обязана знать о нём,
            // а растительность рисуется инстансингом и без этого шейдера не растворится.
            _registry.SetOccluderTemplate(Resources.Load<Material>(OccluderTemplateResource));

            _biomeParams = new NativeArray<BiomeParams>(_biomeCount, Allocator.Persistent);
            for (int i = 0; i < _biomeCount; i++)
            {
                BiomeConfig biome = biomes[i];
                BiomeParams parameters = default;
                if (biome != null)
                {
                    parameters.DensityPerChunk = biome.DensityPerChunk;
                    parameters.MinSlopeForTrees = biome.MinSlopeForTrees;
                    parameters.MaxSlopeForRocks = biome.MaxSlopeForRocks;
                    parameters.WaterAvoidanceBand = biome.WaterAvoidanceBand;
                    parameters.PoiAvoidanceRadius = biome.PoiAvoidanceRadius;
                    parameters.RoadAvoidanceRadius = biome.RoadAvoidanceRadius;

                    // Цвет земли переводится в blittable-структуру здесь: трава читает его из джобы,
                    // а BiomeConfig — managed-объект, который в Burst передать нельзя.
                    Color ground = biome.VertexColorGround;
                    parameters.GroundColor = new float3(ground.r, ground.g, ground.b);
                }

                _biomeParams[i] = parameters;
            }

            BuildPrefabTable(biomes);

            // Реестр регистрируется в том же порядке, что и таблица префабов: индекс джобы
            // обязан совпадать с индексом записи рендера, иначе деревья рисуются чужими мешами.
            for (int i = 0; i < _prefabObjects.Count; i++)
            {
                bool castsShadows = _prefabKinds[i] != VegetationKind.Plant
                    ? (_vcfg == null || _vcfg.CastsShadows)
                    : (_vcfg != null && _vcfg.SmallCastsShadows);
                // Деревья и камни обязаны растворяться под камерой, трава — нет: она не закрывает героя.
                bool isOccluder = _prefabKinds[i] != VegetationKind.Plant;
                _registry.Register(_prefabObjects[i], castsShadows, _vcfg == null || _vcfg.ReceiveShadows, isOccluder);
            }

            InstancingSupported = _registry.ValidateInstancing();

            int prefabCount = _prefabs.Length;
            _prefabCounts = new int[prefabCount];
            _prefabCursor = new int[prefabCount];
            _batches = new Batch[prefabCount];
            _hasBounds = new bool[prefabCount];

            if (_cfg.VegetationColliders) _colliders = new VegetationColliders(transform);
        }

        /// <summary>Освобождает нативные таблицы, инстансы всех чанков и коллайдеры.</summary>
        private void OnDestroy()
        {
            ReleaseAllInstances();
            ReleaseBatches();
            if (_biomeParams.IsCreated) _biomeParams.Dispose();
            if (_prefabs.IsCreated) _prefabs.Dispose();
            _registry?.Dispose();
        }

        /// <summary>Задаёт цель, вокруг которой включаются коллайдеры растительности.</summary>
        public void SetColliderFocus(Transform focus) => _colliderFocus = focus;

        /// <summary>
        /// Подключает карту статических препятствий: стволы деревьев и камни блокируют движение
        /// без коллайдеров. Уже зарегистрированные чанки пересобираются в новую карту.
        /// </summary>
        public void SetObstacleMap(StaticObstacleMap obstacles)
        {
            if (_obstacles == obstacles) return;

            if (_obstacles != null)
            {
                foreach (KeyValuePair<ChunkCoord, int> pair in _obstacleOwners) _obstacles.ReleaseOwner(pair.Value);
            }

            _obstacleOwners.Clear();
            _obstacles = obstacles;

            if (_obstacles == null) return;

            foreach (KeyValuePair<ChunkCoord, ChunkInstances> pair in _instances)
            {
                RegisterChunkObstacles(pair.Key, pair.Value);
            }
        }

        /// <summary>Включает или выключает коллайдеры растительности.</summary>
        public void SetCollidersEnabled(bool enabled)
        {
            if (enabled)
            {
                if (_colliders == null) _colliders = new VegetationColliders(transform);
            }
            else
            {
                _colliders?.ReleaseAll();
            }
        }

        /// <summary>
        /// Задаёт набор координат видимых чанков; рендерятся только они.
        /// Набор принадлежит ChunkManager и обновляется в его Update, здесь хранится ссылка.
        /// </summary>
        public void SetVisibleChunks(HashSet<ChunkCoord> visible) => _visibleChunks = visible;

        /// <summary>
        /// Считает инстансы чанка Burst-джобом в ФОНОВОМ потоке и кладёт заполненный буфер в ChunkData.
        /// Здесь нельзя трогать Transform, GameObject, Material и Mesh: только нативные буферы и математика.
        /// JobHandle.Complete() обязателен до возврата в main thread: результат читается в main,
        /// а без Complete это гонка. В фоне Complete никого не блокирует.
        /// </summary>
        public void BuildInstancesInBackground(ChunkData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (!IsInitialized || _prefabs.Length == 0)
            {
                data.Instances = default;
                data.InstanceCount = 0;
                data.VegetationBuildMs = 0f;
                return;
            }

            long started = Stopwatch.GetTimestamp();
            int candidates = CandidateGrid(data, out int step, out int side, out int dryNodes);

            // Вода отсеивает кандидата ДО броска на выживание, поэтому знаменателем вероятности
            // обязано быть число кандидатов на суше, а не общее: иначе мокрый чанк получит
            // в несколько раз меньше объектов, чем сухой, при той же плотности биома.
            // Доля суши оценивается по полной сетке высот: сама сетка кандидатов её не показывает.
            int totalNodes = _gridSize * _gridSize;
            int eligible = (int)((long)candidates * dryNodes / totalNodes);
            if (eligible < 1) eligible = 1;

            var parameters = new VegetationParams
            {
                Seed = _cfg.Seed,
                ChunkSize = _cfg.ChunkSize,
                NodeStep = step,
                GridN = side,
                BiomeCount = _biomeCount,
                OriginNodeX = data.Coord.X * _cfg.ChunkSize,
                OriginNodeZ = data.Coord.Z * _cfg.ChunkSize,
                WaterLevel = _cfg.WaterLevel,
                CandidateDensity = eligible,
                DensityMultiplier = _vcfg != null ? _vcfg.GlobalDensityMultiplier : 1f,
                YOffset = _vcfg != null ? _vcfg.YOffset : 0f,
            };

            var heights = new NativeArray<float>(data.Heights, Allocator.TempJob);
            var weights = new NativeArray<float>(candidates * _biomeCount, Allocator.TempJob);

            try
            {
                int stride = _gridSize * _gridSize;

                // Веса биомов берутся в узлах сетки кандидатов: джоба не считает шум
                // (FastNoiseLite не Burst-совместим), а читает уже готовые веса чанка.
                for (int z = 0; z < side; z++)
                {
                    int nodeZ = z * step;
                    for (int x = 0; x < side; x++)
                    {
                        int cell = nodeZ * _gridSize + x * step;
                        int weightBase = (z * side + x) * _biomeCount;
                        for (int b = 0; b < _biomeCount; b++) weights[weightBase + b] = data.BiomeWeights[b * stride + cell];
                    }
                }

                var output = new NativeArray<InstanceData>(candidates, Allocator.Persistent);
                var job = new VegetationPlacementJob(heights, weights, _biomeParams, _prefabs, parameters, output);
                using (BuildMarker.Auto())
                {
                    job.Schedule(candidates, 64).Complete();
                }

                int count = ApplyExclusion(data, output, candidates);
                data.Instances = output;
                data.InstanceCount = count;
                data.RejectedInstances = eligible - count;
            }
            finally
            {
                // TempJob освобождается сразу: держать их до конца кадра смысла нет, объём известен.
                heights.Dispose();
                weights.Dispose();
            }

            data.VegetationBuildMs = (float)TicksToMs(Stopwatch.GetTimestamp() - started);
        }

        /// <summary>
        /// Регистрирует посчитанные в фоне инстансы в main thread: сложить буфер по координате.
        /// Единственная операция на чанк, поэтому бюджета времени не требует; батчи помечаются грязными.
        /// </summary>
        public void RegisterInstances(ChunkData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (!data.Instances.IsCreated) return;

            // Повторная генерация того же чанка перезаписывает прежние инстансы.
            ReleaseInstances(data.Coord);

            ChunkInstances stored = default;
            stored.Instances = data.Instances;
            stored.Count = data.InstanceCount;
            _instances[data.Coord] = stored;
            _instanceCount += stored.Count;
            LastRejected = data.RejectedInstances;
            LastBuildMs = data.VegetationBuildMs;
            RegisterChunkObstacles(data.Coord, stored);

            // Пересборка батчей — самая дорогая операция здесь (матрицы всех видимых инстансов).
            // Чанк за пределами renderRadius в батчи не попадает, поэтому и повода пересобирать их нет:
            // его появление отметит ChunkManager, когда чанк войдёт в радиус отрисовки.
            if (IsChunkVisible(data.Coord)) _batchesDirty = true;

            // Владение нативным буфером перешло к словарю: ChunkData больше его не освобождает.
            data.Instances = default;
            data.InstanceCount = 0;
            data.RejectedInstances = 0;

            OnInstancesBuilt?.Invoke(data.Coord);
        }

        /// <summary>Убирает инстансы выгруженного чанка и освобождает его нативный буфер.</summary>
        public void ReleaseInstances(ChunkCoord coord)
        {
            // Препятствия снимаются даже если инстансов нет: владелец мог остаться от прошлой карты.
            ReleaseChunkObstacles(coord);

            if (!_instances.TryGetValue(coord, out ChunkInstances stored)) return;

            // Видимость снимается ДО удаления: матрицы выгруженного чанка уже скопированы в батчи,
            // и без пересборки растительность осталась бы висеть в воздухе после выгрузки.
            bool wasVisible = IsChunkVisible(coord);

            _instanceCount -= stored.Count;
            if (_instanceCount < 0) _instanceCount = 0;
            _instances.Remove(coord);
            if (stored.Instances.IsCreated) stored.Instances.Dispose();
            if (wasVisible) _batchesDirty = true;
        }

        /// <summary>
        /// Регистрирует препятствия чанка в карте: стволы деревьев и основания камней.
        /// Радиус берётся из таблицы префабов, умножается на масштаб конкретного экземпляра.
        /// Трава (Plant) в карту не попадает и движение не блокирует.
        /// </summary>
        private void RegisterChunkObstacles(ChunkCoord coord, in ChunkInstances chunk)
        {
            if (_obstacles == null || !chunk.Instances.IsCreated || chunk.Count <= 0) return;

            int owner = _obstacles.CreateOwner();
            Vector3 origin = coord.ToWorldOrigin(_cfg.ChunkSize);

            for (int i = 0; i < chunk.Count; i++)
            {
                InstanceData instance = chunk.Instances[i];
                int prefab = instance.PrefabIndex;
                if (prefab < 0 || prefab >= _prefabs.Length) continue;

                float radius = _prefabs[prefab].ObstacleRadius;
                if (radius <= 0f) continue;

                float scale = Mathf.Max(instance.Scale.x, instance.Scale.z);
                if (scale <= 0f) continue;

                float worldX = origin.x + instance.Position.x;
                float worldZ = origin.z + instance.Position.z;
                float worldRadius = radius * scale;
                float worldHeight = _prefabs[prefab].ObstacleHeight * scale;

                // Подошва — рельеф под стволом: без неё верх препятствия оказывался бы
                // на уровне нуля, и склон с деревьями везде считался бы «непроходимым» или наоборот.
                if (_heightField != null)
                {
                    float baseY = _heightField.SampleHeight(worldX, worldZ);
                    _obstacles.AddCircle(owner, worldX, worldZ, worldRadius, baseY, worldHeight);
                }
                else
                {
                    _obstacles.AddCircle(owner, worldX, worldZ, worldRadius);
                }
            }

            _obstacleOwners[coord] = owner;
        }

        /// <summary>
        /// Удаляет из уже собранного чанка инстансы, попавшие в дорожный коридор.
        /// Вызывается на main thread после появления нового пути. Возвращает число удалённых.
        /// </summary>
        internal int RemoveInstancesNearRoad(ChunkCoord coord, RoadCorridorIndex corridor)
        {
            if (corridor == null || corridor.SegmentCount == 0) return 0;
            if (!_instances.TryGetValue(coord, out ChunkInstances stored)) return 0;
            if (!stored.Instances.IsCreated || stored.Count <= 0) return 0;

            int chunkSize = _cfg.ChunkSize;
            Vector3 origin = coord.ToWorldOrigin(chunkSize);
            int removed = 0;

            // Первый проход: считаем оставшиеся.
            for (int i = 0; i < stored.Count; i++)
            {
                InstanceData inst = stored.Instances[i];
                float wx = origin.x + inst.Position.x;
                float wz = origin.z + inst.Position.z;
                if (corridor.IsNearRoad(wx, wz))
                    removed++;
            }

            if (removed == 0) return 0;

            int newCount = stored.Count - removed;
            NativeArray<InstanceData> newArray = default;
            if (newCount > 0)
            {
                newArray = new NativeArray<InstanceData>(newCount, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                int dst = 0;
                for (int i = 0; i < stored.Count; i++)
                {
                    InstanceData inst = stored.Instances[i];
                    float wx = origin.x + inst.Position.x;
                    float wz = origin.z + inst.Position.z;
                    if (corridor.IsNearRoad(wx, wz))
                        continue;
                    newArray[dst++] = inst;
                }
            }

            bool wasVisible = IsChunkVisible(coord);
            ReleaseChunkObstacles(coord);

            if (stored.Instances.IsCreated)
                stored.Instances.Dispose();

            _instanceCount -= removed;
            if (_instanceCount < 0) _instanceCount = 0;

            if (newCount > 0)
            {
                ChunkInstances compacted;
                compacted.Instances = newArray;
                compacted.Count = newCount;
                _instances[coord] = compacted;
                RegisterChunkObstacles(coord, in compacted);
            }
            else
            {
                _instances.Remove(coord);
            }

            if (wasVisible)
                _batchesDirty = true;

            return removed;
        }
        /// <summary>Снимает препятствия выгруженного чанка.</summary>
        private void ReleaseChunkObstacles(ChunkCoord coord)
        {
            if (!_obstacleOwners.TryGetValue(coord, out int owner)) return;

            _obstacleOwners.Remove(coord);
            _obstacles?.ReleaseOwner(owner);
        }

        /// <summary>Освобождает инстансы всех чанков, например при пересборке мира.</summary>
        public void ReleaseAllInstances()
        {
            _releaseBuffer.Clear();
            foreach (KeyValuePair<ChunkCoord, ChunkInstances> pair in _instances) _releaseBuffer.Add(pair.Key);
            for (int i = 0; i < _releaseBuffer.Count; i++) ReleaseInstances(_releaseBuffer[i]);
            _releaseBuffer.Clear();
            _instanceCount = 0;
            _colliders?.ReleaseAll();

            // Владельцы препятствий могли остаться без инстансов (пустой чанк): снимаем всех.
            if (_obstacleOwners.Count > 0)
            {
                if (_obstacles != null)
                {
                    foreach (KeyValuePair<ChunkCoord, int> pair in _obstacleOwners) _obstacles.ReleaseOwner(pair.Value);
                }

                _obstacleOwners.Clear();
            }
        }

        /// <summary>Отдаёт буфер инстансов чанка для тестов; первые Count элементов — принятые объекты.</summary>
        public bool TryGetInstances(ChunkCoord coord, out NativeArray<InstanceData> instances, out int count)
        {
            if (_instances.TryGetValue(coord, out ChunkInstances stored))
            {
                instances = stored.Instances;
                count = stored.Count;
                return true;
            }

            instances = default;
            count = 0;
            return false;
        }

        /// <summary>Число инстансов префаба в текущем наборе чанков, для тестов и отладки.</summary>
        public int GetBatchCount(int prefabIndex) => _batches != null && prefabIndex >= 0 && prefabIndex < _batches.Length ? _batches[prefabIndex].Count : 0;

        /// <summary>Матрицы батча префаба для тестов и отладки; заполнены первые GetBatchCount элементов.</summary>
        public bool TryGetBatch(int prefabIndex, out NativeArray<Matrix4x4> matrices, out int count)
        {
            if (_batches != null && prefabIndex >= 0 && prefabIndex < _batches.Length && _batches[prefabIndex].Matrices.IsCreated)
            {
                matrices = _batches[prefabIndex].Matrices;
                count = _batches[prefabIndex].Count;
                return true;
            }

            matrices = default;
            count = 0;
            return false;
        }

        /// <summary>Пересобирает батчи немедленно, минуя отложенную пересборку в кадре.</summary>
        public void FlushBatches()
        {
            if (_batchesDirty) RebuildBatches();
        }

        /// <summary>
        /// Рисует инстансы через RenderMeshInstanced: один вызов на префаб и подмеш.
        /// Рисуются только видимые чанки: батчи собраны из них, дальние остаются в нативной памяти.
        /// </summary>
        public void RenderAll(Camera cam)
        {
            if (!IsInitialized || _registry == null) return;

            long started = Stopwatch.GetTimestamp();
            using (RenderMarker.Auto())
            {
                if (_batchesDirty) RebuildBatches();

                int draws = 0;
                for (int p = 0; p < _batches.Length; p++)
                {
                    Batch batch = _batches[p];
                    if (!batch.Matrices.IsCreated || batch.Count == 0) continue;

                    int firstDraw = _registry.GetFirstDraw(p);
                    int drawCount = _registry.GetDrawCount(p);

                    // Параметры кэшированы в реестре; копия структуры мусора не создаёт,
                    // а worldBounds подменяется на границы батча, иначе Unity отсечёт всё.
                    for (int d = 0; d < drawCount; d++)
                    {
                        RenderParams renderParams = _registry.GetParams(firstDraw + d);
                        renderParams.worldBounds = batch.WorldBounds;
                        Graphics.RenderMeshInstanced(
                            renderParams,
                            _registry.GetMesh(firstDraw + d),
                            _registry.GetSubmesh(firstDraw + d),
                            batch.Matrices,
                            batch.Count,
                            0);
                        draws++;
                    }
                }

                LastDrawCalls = draws;
                LastRenderMs = TicksToMs(Stopwatch.GetTimestamp() - started);
            }

            RefreshColliders();
        }

        /// <summary>
        /// Рисует растительность в LateUpdate, после стриминга чанков и обновления камеры.
        /// Набор видимых координат к этому моменту уже обновлён ChunkManager.Update.
        /// </summary>
        private void LateUpdate() => RenderAll(null);

        /// <summary>
        /// Пересобирает батчи: по одному массиву матриц на префаб, со своими границами.
        /// Вызов на каждый чанк и префаб давал бы больше двух тысяч вызовов отрисовки за кадр;
        /// батч на префаб сводит их к числу подмешей и укладывается в бюджет main thread.
        /// Пересборка идёт только при изменении набора чанков, не каждый кадр.
        /// В батчи попадают ТОЛЬКО видимые чанки: при targetRadius 12 резидентных чанков 452,
        /// и собирать матрицы для всех — это работа на каждый подход игрока без единого пикселя на экране.
        /// </summary>
        private void RebuildBatches()
        {
            long rebuildStarted = Stopwatch.GetTimestamp();
            int prefabCount = _prefabs.Length;
            int renderedChunks = 0;
            for (int i = 0; i < prefabCount; i++) _prefabCounts[i] = 0;

            foreach (KeyValuePair<ChunkCoord, ChunkInstances> pair in _instances)
            {
                if (!IsChunkVisible(pair.Key)) continue;
                renderedChunks++;
                ChunkInstances chunk = pair.Value;
                if (!chunk.Instances.IsCreated) continue;
                for (int i = 0; i < chunk.Count; i++)
                {
                    int prefab = chunk.Instances[i].PrefabIndex;
                    if (prefab >= 0 && prefab < prefabCount) _prefabCounts[prefab]++;
                }
            }

            for (int i = 0; i < prefabCount; i++)
            {
                _prefabCursor[i] = 0;
                EnsureCapacity(i, _prefabCounts[i]);
            }

            for (int i = 0; i < prefabCount; i++)
            {
                Batch batch = _batches[i];
                batch.Count = 0;
                batch.WorldBounds = new Bounds(Vector3.zero, Vector3.one);
                _batches[i] = batch;
                _hasBounds[i] = false;
            }

            foreach (KeyValuePair<ChunkCoord, ChunkInstances> pair in _instances)
            {
                if (!IsChunkVisible(pair.Key)) continue;
                ChunkInstances chunk = pair.Value;
                if (!chunk.Instances.IsCreated) continue;

                // Позиция в InstanceData локальная внутри чанка (0..chunkSize): мировой origin
                // добавляется здесь, иначе вся растительность мира собралась бы у нуля координат.
                Vector3 origin = pair.Key.ToWorldOrigin(_cfg.ChunkSize);

                for (int i = 0; i < chunk.Count; i++)
                {
                    InstanceData instance = chunk.Instances[i];
                    int prefab = instance.PrefabIndex;
                    if (prefab < 0 || prefab >= prefabCount) continue;

                    Batch batch = _batches[prefab];

                    // Буфер у каждого префаба свой, поэтому индекс — это счётчик этого префаба,
                    // а не суммарное смещение: общий массив матриц не собирается.
                    int slot = _prefabCursor[prefab];
                    _prefabCursor[prefab]++;

                    Matrix4x4 matrix = Matrix4x4.TRS(
                        new Vector3(origin.x + instance.Position.x, instance.Position.y, origin.z + instance.Position.z),
                        ToQuaternion(instance.Rotation),
                        new Vector3(instance.Scale.x, instance.Scale.y, instance.Scale.z));
                    batch.Matrices[slot] = matrix;

                    Bounds bounds = batch.WorldBounds;
                    Encapsulate(ref bounds, ref _hasBounds[prefab], matrix, _registry.GetLocalBounds(prefab));
                    batch.WorldBounds = bounds;
                    batch.Count++;
                    _batches[prefab] = batch;
                }
            }

            RenderedChunkCount = renderedChunks;
            LastRebuildMs = TicksToMs(Stopwatch.GetTimestamp() - rebuildStarted);
            _rebuildCount++;
            if (LastRebuildMs > _peakRebuildMs) _peakRebuildMs = LastRebuildMs;
            _batchesDirty = false;
        }

        /// <summary>Расширяет буфер батча, если прежней ёмкости не хватает; иначе переиспользует.</summary>
        private void EnsureCapacity(int prefabIndex, int needed)
        {
            Batch batch = _batches[prefabIndex];
            if (batch.Matrices.IsCreated)
            {
                if (batch.Matrices.Length >= needed) return;
                batch.Matrices.Dispose();
            }

            // Ёмкость берётся с запасом и растёт вдвое: при стриминге число инстансов
            // колеблется, и перевыделение на каждый чанк дало бы лишние нативные аллокации.
            int capacity = needed > 16 ? 16 : needed;
            while (capacity < needed) capacity *= 2;

            batch.Matrices = new NativeArray<Matrix4x4>(capacity > 0 ? capacity : 1, Allocator.Persistent);
            batch.Count = 0;
            _batches[prefabIndex] = batch;
        }

        /// <summary>Обновляет коллайдеры деревьев вокруг цели, если они включены в WorldConfig.</summary>
        private void RefreshColliders()
        {
            if (_colliders == null) return;

            _colliders.BeginRefresh();
            float radius = _vcfg != null ? _vcfg.ColliderRadius : 0f;
            if (_colliderFocus != null && radius > 0f)
            {
                Vector3 focus = _colliderFocus.position;
                float sqrRadius = radius * radius;

                foreach (KeyValuePair<ChunkCoord, ChunkInstances> pair in _instances)
                {
                    ChunkInstances chunk = pair.Value;
                    if (!chunk.Instances.IsCreated) continue;

                    Vector3 origin = pair.Key.ToWorldOrigin(_cfg.ChunkSize);
                    for (int i = 0; i < chunk.Count; i++)
                    {
                        InstanceData instance = chunk.Instances[i];
                        int prefabIndex = instance.PrefabIndex;
                        if (prefabIndex < 0 || prefabIndex >= _prefabs.Length) continue;

                        VegetationKind kind = _prefabKinds[prefabIndex];
                        if (kind != VegetationKind.Tree && kind != VegetationKind.Rock) continue;

                        var position = new Vector3(origin.x + instance.Position.x, instance.Position.y, origin.z + instance.Position.z);
                        if ((position - focus).sqrMagnitude > sqrRadius) continue;

                        if (kind == VegetationKind.Rock)
                        {
                            // Камни рисуются инстансами и не имеют GameObject, поэтому без
                            // физической коробки персонаж проходит сквозь них. Берём габариты
                            // префаба: они совпадают с видимой моделью и учитывают масштаб с поворотом.
                            if (prefabIndex >= _prefabBounds.Count) continue;
                            Bounds local = _prefabBounds[prefabIndex];
                            if (local.size.sqrMagnitude <= 1e-6f) continue;

                            Vector3 scale = new Vector3(instance.Scale.x, instance.Scale.y, instance.Scale.z);
                            Vector3 size = Vector3.Scale(local.size, scale);
                            Quaternion rotation = ToQuaternion(instance.Rotation);
                            Vector3 worldCenter = position + rotation * Vector3.Scale(local.center, scale);
                            _colliders.PlaceBox(worldCenter, rotation, size);
                            continue;
                        }

                        // Радиус ствола, а не габарит кроны: иначе вокруг дерева появляется
                        // невидимая стена шириной в несколько метров.
                        float trunkRadius = _prefabs[prefabIndex].ObstacleRadius;
                        float trunkHeight = _prefabs[prefabIndex].ObstacleHeight;
                        if (trunkRadius <= 0f || trunkHeight <= 0.1f) continue;

                        float horizontalScale = Mathf.Max(instance.Scale.x, instance.Scale.z);
                        _colliders.Place(position, trunkRadius * horizontalScale, trunkHeight * instance.Scale.y);
                    }
                }
            }

            _colliders.EndRefresh();
        }

        /// <summary>
        /// Строит сетку кандидатов под целевое число объектов и считает, сколько узлов пригодны.
        /// Плотность биома трактуется как «объектов на чанк СУШИ»: в болоте, где под водой
        /// стоит 80 % площади, иначе на оставшиеся 20 % приходилось бы впятеро меньше объектов,
        /// чем в лесу, и биом выглядел бы пустым.
        /// </summary>
        private int CandidateGrid(ChunkData data, out int step, out int side, out int dryNodes)
        {
            int stride = _gridSize * _gridSize;
            float drySum = 0f;
            int nodes = 0;

            // Проход фиксированный (z, затем x), суммы накапливаются в одном порядке:
            // размер сетки кандидатов обязан быть одинаковым при каждом построении чанка.
            for (int z = 0; z <= _cfg.ChunkSize; z++)
            {
                for (int x = 0; x <= _cfg.ChunkSize; x++)
                {
                    int cell = z * _gridSize + x;
                    if (data.Heights[cell] < _cfg.WaterLevel + WaterBandAt(data, cell, stride)) continue;

                    float density = 0f;
                    for (int b = 0; b < _biomeCount; b++) density += data.BiomeWeights[b * stride + cell] * _biomeParams[b].DensityPerChunk;
                    drySum += density;
                    nodes++;
                }
            }

            dryNodes = nodes;
            float waterScale = nodes > 0 ? (float)nodes / stride : 0.05f;
            if (waterScale < 0.05f) waterScale = 0.05f;

            float meanDryDensity = nodes > 0 ? drySum / nodes : 0f;
            float multiplier = _vcfg != null ? _vcfg.GlobalDensityMultiplier : 1f;
            float k = _vcfg != null ? _vcfg.CandidateMultiplier : 3f;

            // Целевое число кандидатов раздувается обратно на долю суши: кандидаты раскиданы
            // по всей площади чанка, и без этого на сухих узлах их не хватило бы.
            float target = meanDryDensity * multiplier * k / waterScale;

            int chunkSize = _cfg.ChunkSize;
            step = (int)math.round(chunkSize / math.sqrt(math.max(target, 1f)));
            if (step < 1) step = 1;
            else if (step > chunkSize) step = chunkSize;

            side = chunkSize / step + 1;
            return side * side;
        }

        /// <summary>Полоса запрета по воде для узла: берётся у биома с наибольшим весом в этом узле.</summary>
        private float WaterBandAt(ChunkData data, int cell, int stride)
        {
            int dominant = 0;
            float best = -1f;
            for (int b = 0; b < _biomeCount; b++)
            {
                float w = data.BiomeWeights[b * stride + cell];
                if (w > best)
                {
                    best = w;
                    dominant = b;
                }
            }

            return best > 0f ? _biomeParams[dominant].WaterAvoidanceBand : 0f;
        }

        /// <summary>Применяет предикат запрета и сжимает массив, сохраняя порядок кандидатов.</summary>
        private int ApplyExclusion(ChunkData data, NativeArray<InstanceData> instances, int candidates)
        {
            Vector3 origin = data.Coord.ToWorldOrigin(_cfg.ChunkSize);
            bool hasExclusion = Exclusion != null;
            int kept = 0;

            for (int i = 0; i < candidates; i++)
            {
                InstanceData instance = instances[i];
                if (instance.PrefabIndex < 0) continue;

                float worldX = origin.x + instance.Position.x;
                float worldZ = origin.z + instance.Position.z;
                if (hasExclusion && Exclusion(worldX, worldZ)) continue;

                if (kept != i) instances[kept] = instance;
                kept++;
            }

            return kept;
        }

        /// <summary>
        /// Расширяет границы батча локальными границами префаба под матрицей.
        /// Восемь углов на инстанс — это 8 × 26 000 вызовов на пересборку (замерено 22.9 мс пика);
        /// вместо этого центр переводится матрицей, а полуразмеры масштабируются модулем базиса.
        /// Результат — AABB, охватывающий повёрнутую коробку: для worldBounds отсечения этого достаточно,
        /// и он гарантированно не меньше настоящего.
        /// </summary>
        private static void Encapsulate(ref Bounds bounds, ref bool hasBounds, Matrix4x4 matrix, Bounds local)
        {
            Vector3 worldCenter = matrix.MultiplyPoint3x4(local.center);
            Vector3 e = local.extents;
            Vector3 worldExtents = new Vector3(
                Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y + Mathf.Abs(matrix.m02) * e.z,
                Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y + Mathf.Abs(matrix.m12) * e.z,
                Mathf.Abs(matrix.m20) * e.x + Mathf.Abs(matrix.m21) * e.y + Mathf.Abs(matrix.m22) * e.z);

            var box = new Bounds(worldCenter, worldExtents * 2f);
            if (!hasBounds)
            {
                bounds = box;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(box);
            }
        }

        /// <summary>Переводит поворот из математики в кватернион Unity без лишних преобразований.</summary>
        private static Quaternion ToQuaternion(quaternion rotation) =>
            new Quaternion(rotation.value.x, rotation.value.y, rotation.value.z, rotation.value.w);

        /// <summary>Собирает плоскую таблицу префабов: сначала общие, затем по биомам, и ищет дубли.</summary>
        private void BuildPrefabTable(BiomeConfig[] biomes)
        {
            var entries = new List<PrefabEntry>(32);
            var seen = new HashSet<GameObject>();
            var duplicates = new HashSet<GameObject>();

            Append(_vcfg != null ? _vcfg.Prefabs : null, -1, entries, seen, duplicates);
            for (int i = 0; i < biomes.Length; i++)
            {
                if (biomes[i] == null) continue;
                Append(biomes[i].Vegetation, i, entries, seen, duplicates);
            }

            foreach (GameObject duplicate in duplicates)
            {
                UnityEngine.Debug.LogWarning("VegetationSpawner: префаб " + duplicate.name + " встречается в таблице растительности несколько раз; лишние записи работают как отдельные веса");
            }

            _prefabs = new NativeArray<PrefabEntry>(entries.Count, Allocator.Persistent);
            for (int i = 0; i < entries.Count; i++) _prefabs[i] = entries[i];
        }

        /// <summary>Добавляет набор префабов одного владельца в таблицу, отбрасывая пустые записи.</summary>
        private void Append(PrefabWithWeight[] source, int biomeIndex, List<PrefabEntry> entries, HashSet<GameObject> seen, HashSet<GameObject> duplicates)
        {
            if (source == null) return;

            for (int i = 0; i < source.Length; i++)
            {
                PrefabWithWeight prefab = source[i];
                if (prefab.Prefab == null) continue;
                if (!seen.Add(prefab.Prefab)) duplicates.Add(prefab.Prefab);

                PrefabEntry entry;
                entry.BiomeIndex = biomeIndex;
                entry.Weight = prefab.Weight;
                entry.MinScale = prefab.MinScale;
                entry.MaxScale = prefab.MaxScale > prefab.MinScale ? prefab.MaxScale : prefab.MinScale;
                entry.Kind = prefab.Kind;
                entry.ObstacleRadius = ResolveObstacleRadius(prefab);
                entry.ObstacleHeight = prefab.ObstacleHeight > 0f
                    ? prefab.ObstacleHeight
                    : MeasurePrefabHeight(prefab.Prefab, prefab.Kind);
                entries.Add(entry);

                // Ссылки на префабы держатся отдельными списками, а не полем PrefabEntry:
                // структура уходит в NativeArray, и ссылочное поле сделало бы её не blittable.
                _prefabObjects.Add(prefab.Prefab);
                _prefabKinds.Add(prefab.Kind);
                _prefabBounds.Add(MeasurePrefabBounds(prefab.Prefab));
            }
        }

        /// <summary>
        /// Локальные габариты префаба относительно его корня: по ним ставится коробка камня.
        /// Пустые рендереры дают нулевой размер, такой префаб не получает коллайдер.
        /// </summary>
        internal static Bounds MeasurePrefabBounds(GameObject prefab)
        {
            if (prefab == null) return default;

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Transform root = prefab.transform;
            bool hasBounds = false;
            Bounds result = default;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                Bounds world = renderer.bounds;
                if (world.size.sqrMagnitude <= 1e-6f) continue;

                Vector3 min = world.min;
                Vector3 max = world.max;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = new Vector3(
                        (corner & 1) == 0 ? min.x : max.x,
                        (corner & 2) == 0 ? min.y : max.y,
                        (corner & 4) == 0 ? min.z : max.z);
                    Vector3 local = root.InverseTransformPoint(point);

                    if (!hasBounds)
                    {
                        result = new Bounds(local, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        result.Encapsulate(local);
                    }
                }
            }

            return hasBounds ? result : default;
        }

        /// <summary>
        /// Радиус препятствия префаба: явное значение из ассета, иначе значение по категории.
        /// Трава и кусты не блокируют движение, поэтому для Plant всегда 0.
        /// </summary>
        private float ResolveObstacleRadius(in PrefabWithWeight prefab)
        {
            if (prefab.ObstacleRadius > 0f) return prefab.ObstacleRadius;

            switch (prefab.Kind)
            {
                case VegetationKind.Tree:
                    return _vcfg != null ? _vcfg.DefaultTreeObstacleRadius : 0.35f;
                case VegetationKind.Rock:
                    return _vcfg != null ? _vcfg.DefaultRockObstacleRadius : 0.7f;
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Высота препятствия по габаритам самой модели, если в ассете она не задана.
        /// Без этого поле оставалось нулевым, и ствол превращался в стену до неба:
        /// у регистрации пропадал верх, а «реальная высота» не выполнялась.
        /// </summary>
        internal static float MeasurePrefabHeight(GameObject prefab, VegetationKind kind)
        {
            if (prefab == null || kind == VegetationKind.Plant) return 0f;

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            float bottom = 0f;
            float top = 0f;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;

                Bounds bounds = renderer.bounds;
                if (bounds.size.sqrMagnitude <= 1e-6f) continue;

                if (!hasBounds)
                {
                    bottom = bounds.min.y;
                    top = bounds.max.y;
                    hasBounds = true;
                }
                else
                {
                    bottom = Mathf.Min(bottom, bounds.min.y);
                    top = Mathf.Max(top, bounds.max.y);
                }
            }

            // Ноль означает «высота не определена»: вызывающий решает, оставить старое поведение.
            return hasBounds ? Mathf.Max(0f, top - bottom) : 0f;
        }

        /// <summary>Освобождает нативные буферы батчей.</summary>
        private void ReleaseBatches()
        {
            if (_batches == null) return;

            for (int i = 0; i < _batches.Length; i++)
            {
                if (_batches[i].Matrices.IsCreated) _batches[i].Matrices.Dispose();
                _batches[i].Count = 0;
            }

            _batchesDirty = true;
        }

        /// <summary>Помечает батчи грязными: видимый набор чанков изменился, пересборка нужна в кадре.</summary>
        public void MarkBatchesDirty() => _batchesDirty = true;

        /// <summary>
        /// true, если инстансы чанка сейчас должны рисоваться.
        /// Пока набор видимых не передан (юнит-тесты, ручной вызов), рисуется всё: иначе
        /// растительность молча исчезла бы у вызывающего, который про видимость не знает.
        /// </summary>
        public bool IsChunkVisible(ChunkCoord coord) => _visibleChunks == null || _visibleChunks.Contains(coord);

        /// <summary>Переводит тики Stopwatch в миллисекунды без аллокаций.</summary>
        private static double TicksToMs(long ticks) => ticks * 1000d / Stopwatch.Frequency;

        /// <summary>Инстансы одного чанка; матрицы не хранятся здесь, их собирает батч префаба.</summary>
        private struct ChunkInstances
        {
            /// <summary>Буфер кандидатов, первые Count элементов — принятые объекты.</summary>
            public NativeArray<InstanceData> Instances;
            /// <summary>Число принятых объектов.</summary>
            public int Count;
        }

        /// <summary>Диапазон матриц одного префаба внутри общего батча.</summary>
        private struct Batch
        {
            /// <summary>Матрицы всех инстансов префаба, ёмкость растёт с запасом.</summary>
            public NativeArray<Matrix4x4> Matrices;
            /// <summary>Число заполненных матриц.</summary>
            public int Count;
            /// <summary>Границы всех инстансов префаба для RenderParams.worldBounds.</summary>
            public Bounds WorldBounds;
        }
    }
}
