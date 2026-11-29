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
        private readonly List<PrefabRange> _rangeBuffer = new List<PrefabRange>();

        private WorldConfig _cfg;
        private VegetationConfig _vcfg;
        private NativeArray<BiomeParams> _biomeParams;
        private NativeArray<PrefabEntry> _prefabs;
        private VegetationRegistry _registry;
        private VegetationColliders _colliders;
        private Transform _colliderFocus;
        private int[] _prefabCounts;
        private int[] _prefabOffsets;
        private int[] _prefabCursor;
        private int _biomeCount;
        private int _gridSize;

        /// <summary>Готовность системы растительности после Initialize.</summary>
        public bool IsInitialized { get; private set; }
        /// <summary>Число расставленных инстансов для HUD.</summary>
        public int InstanceCount => _instanceCount;
        /// <summary>Длительность последней расстановки в миллисекундах, для HUD.</summary>
        public double LastBuildMs { get; private set; }
        /// <summary>Длительность последней отрисовки в миллисекундах, для HUD.</summary>
        public double LastRenderMs { get; private set; }
        /// <summary>Число вызовов RenderMeshInstanced в последнем кадре, для HUD.</summary>
        public int LastDrawCalls { get; private set; }
        /// <summary>Число отсеянных кандидатов последнего построенного чанка, для отладки плотности.</summary>
        public int LastRejected { get; private set; }
        /// <summary>Число чанков, для которых сейчас хранятся инстансы.</summary>
        public int ChunkCount => _instances.Count;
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
            _registry = new VegetationRegistry();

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
                _registry.Register(_prefabObjects[i], castsShadows, _vcfg == null || _vcfg.ReceiveShadows);
            }

            InstancingSupported = _registry.ValidateInstancing();

            int prefabCount = _prefabs.Length;
            _prefabCounts = new int[prefabCount];
            _prefabOffsets = new int[prefabCount];
            _prefabCursor = new int[prefabCount];

            if (_cfg.VegetationColliders) _colliders = new VegetationColliders(transform);

            IsInitialized = true;
        }

        /// <summary>Освобождает нативные таблицы, инстансы всех чанков и коллайдеры.</summary>
        private void OnDestroy()
        {
            ReleaseAllInstances();
            if (_biomeParams.IsCreated) _biomeParams.Dispose();
            if (_prefabs.IsCreated) _prefabs.Dispose();
            _registry?.Dispose();
            IsInitialized = false;
        }

        /// <summary>Задаёт цель, вокруг которой включаются коллайдеры растительности.</summary>
        public void SetColliderFocus(Transform focus) => _colliderFocus = focus;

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
        /// Считает инстансы чанка Burst-джобом, собирает матрицы и хранит их до выгрузки чанка.
        /// Матрицы собираются здесь один раз, а не в кадре отрисовки.
        /// </summary>
        public void BuildInstances(ChunkData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (!IsInitialized || _prefabs.Length == 0)
            {
                LastBuildMs = 0d;
                return;
            }

            // Повторная генерация того же чанка перезаписывает прежние инстансы.
            ReleaseInstances(data.Coord);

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
                ChunkInstances stored = BuildMatrices(data, output, count);
                stored.Instances = output;
                stored.Count = count;
                _instances[data.Coord] = stored;
                _instanceCount += count;
                LastRejected = eligible - count;
            }
            finally
            {
                // TempJob освобождается сразу: держать их до конца кадра смысла нет, объём известен.
                heights.Dispose();
                weights.Dispose();
            }

            LastBuildMs = TicksToMs(Stopwatch.GetTimestamp() - started);
            OnInstancesBuilt?.Invoke(data.Coord);
        }

        /// <summary>Убирает инстансы выгруженного чанка и освобождает все его нативные буферы.</summary>
        public void ReleaseInstances(ChunkCoord coord)
        {
            if (!_instances.TryGetValue(coord, out ChunkInstances stored)) return;

            _instanceCount -= stored.Count;
            if (_instanceCount < 0) _instanceCount = 0;
            _instances.Remove(coord);
            if (stored.Instances.IsCreated) stored.Instances.Dispose();
            if (stored.Matrices.IsCreated) stored.Matrices.Dispose();
            if (stored.Ranges.IsCreated) stored.Ranges.Dispose();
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

        /// <summary>Отдаёт матрицы чанка, сгруппированные по префабам, для тестов и отладки.</summary>
        public bool TryGetMatrices(ChunkCoord coord, out NativeArray<Matrix4x4> matrices, out int count)
        {
            if (_instances.TryGetValue(coord, out ChunkInstances stored))
            {
                matrices = stored.Matrices;
                count = stored.Count;
                return true;
            }

            matrices = default;
            count = 0;
            return false;
        }

        /// <summary>Рисует инстансы всех чанков через RenderMeshInstanced и обновляет коллайдеры.</summary>
        public void RenderAll(Camera cam)
        {
            if (!IsInitialized || _registry == null) return;

            long started = Stopwatch.GetTimestamp();
            using (RenderMarker.Auto())
            {
                int draws = 0;
                foreach (KeyValuePair<ChunkCoord, ChunkInstances> pair in _instances)
                {
                    ChunkInstances chunk = pair.Value;
                    if (!chunk.Matrices.IsCreated || chunk.RangeCount == 0) continue;

                    for (int r = 0; r < chunk.RangeCount; r++)
                    {
                        PrefabRange range = chunk.Ranges[r];
                        int firstDraw = _registry.GetFirstDraw(range.PrefabIndex);
                        int drawCount = _registry.GetDrawCount(range.PrefabIndex);

                        // Параметры кэшированы в реестре; копия структуры мусора не создаёт,
                        // а worldBounds подменяется на границы чанка, иначе Unity отсечёт всё.
                        for (int d = 0; d < drawCount; d++)
                        {
                            RenderParams renderParams = _registry.GetParams(firstDraw + d);
                            renderParams.worldBounds = chunk.WorldBounds;
                            Graphics.RenderMeshInstanced(
                                renderParams,
                                _registry.GetMesh(firstDraw + d),
                                _registry.GetSubmesh(firstDraw + d),
                                chunk.Matrices,
                                range.Count,
                                range.Start);
                            draws++;
                        }
                    }
                }

                LastDrawCalls = draws;
                LastRenderMs = TicksToMs(Stopwatch.GetTimestamp() - started);
            }

            RefreshColliders();
        }

        /// <summary>Рисует растительность в LateUpdate, после стриминга чанков и обновления камеры.</summary>
        private void LateUpdate() => RenderAll(null);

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
                        if (_prefabKinds[instance.PrefabIndex] != VegetationKind.Tree) continue;

                        var position = new Vector3(origin.x + instance.Position.x, instance.Position.y, origin.z + instance.Position.z);
                        if ((position - focus).sqrMagnitude > sqrRadius) continue;

                        Bounds local = _registry.GetLocalBounds(instance.PrefabIndex);
                        var scale = new Vector3(instance.Scale.x, instance.Scale.y, instance.Scale.z);
                        _colliders.Place(position, ToQuaternion(instance.Rotation), scale, local);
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
        /// Собирает матрицы чанка, сгруппированные по префабам, и границы всего набора инстансов.
        /// Группировка — считающей сортировкой по индексу префаба: порядок внутри группы сохраняется,
        /// поэтому результат детерминирован, а рендер получает по одному вызову на префаб и подмеш.
        /// </summary>
        private ChunkInstances BuildMatrices(ChunkData data, NativeArray<InstanceData> instances, int count)
        {
            ChunkInstances result = default;
            if (count == 0) return result;

            int prefabCount = _prefabs.Length;
            for (int i = 0; i < prefabCount; i++)
            {
                _prefabCounts[i] = 0;
                _prefabCursor[i] = 0;
            }

            for (int i = 0; i < count; i++)
            {
                int prefab = instances[i].PrefabIndex;
                if (prefab >= 0 && prefab < prefabCount) _prefabCounts[prefab]++;
            }

            int offset = 0;
            for (int i = 0; i < prefabCount; i++)
            {
                _prefabOffsets[i] = offset;
                offset += _prefabCounts[i];
            }

            var matrices = new NativeArray<Matrix4x4>(count, Allocator.Persistent);
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;

            for (int i = 0; i < count; i++)
            {
                InstanceData instance = instances[i];
                int prefab = instance.PrefabIndex;
                int slot = _prefabOffsets[prefab] + _prefabCursor[prefab];
                _prefabCursor[prefab]++;

                Matrix4x4 matrix = Matrix4x4.TRS(
                    new Vector3(instance.Position.x, instance.Position.y, instance.Position.z),
                    ToQuaternion(instance.Rotation),
                    new Vector3(instance.Scale.x, instance.Scale.y, instance.Scale.z));
                matrices[slot] = matrix;

                Encapsulate(ref bounds, ref hasBounds, matrix, _registry.GetLocalBounds(prefab));
            }

            _rangeBuffer.Clear();
            for (int i = 0; i < prefabCount; i++)
            {
                if (_prefabCounts[i] == 0) continue;
                PrefabRange range = default;
                range.PrefabIndex = i;
                range.Start = _prefabOffsets[i];
                range.Count = _prefabCounts[i];
                _rangeBuffer.Add(range);
            }

            var ranges = new NativeArray<PrefabRange>(_rangeBuffer.Count, Allocator.Persistent);
            for (int i = 0; i < _rangeBuffer.Count; i++) ranges[i] = _rangeBuffer[i];

            result.Matrices = matrices;
            result.Ranges = ranges;
            result.RangeCount = _rangeBuffer.Count;
            result.WorldBounds = hasBounds ? bounds : new Bounds(Vector3.zero, Vector3.one);
            return result;
        }

        /// <summary>Расширяет границы чанка восемью углами локальных границ префаба под матрицей.</summary>
        private static void Encapsulate(ref Bounds bounds, ref bool hasBounds, Matrix4x4 matrix, Bounds local)
        {
            Vector3 center = local.center;
            Vector3 extents = local.extents;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    center.x + ((i & 1) == 0 ? -extents.x : extents.x),
                    center.y + ((i & 2) == 0 ? -extents.y : extents.y),
                    center.z + ((i & 4) == 0 ? -extents.z : extents.z));
                Vector3 world = matrix.MultiplyPoint3x4(corner);
                if (!hasBounds)
                {
                    bounds = new Bounds(world, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(world);
                }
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
                entries.Add(entry);

                // Ссылки на префабы держатся отдельными списками, а не полем PrefabEntry:
                // структура уходит в NativeArray, и ссылочное поле сделало бы её не blittable.
                _prefabObjects.Add(prefab.Prefab);
                _prefabKinds.Add(prefab.Kind);
            }
        }

        /// <summary>Переводит тики Stopwatch в миллисекунды без аллокаций.</summary>
        private static double TicksToMs(long ticks) => ticks * 1000d / Stopwatch.Frequency;

        /// <summary>Инстансы одного чанка: инстансы, матрицы по префабам, диапазоны и границы.</summary>
        private struct ChunkInstances
        {
            /// <summary>Буфер кандидатов, первые Count элементов — принятые объекты.</summary>
            public NativeArray<InstanceData> Instances;
            /// <summary>Матрицы принятых объектов, сгруппированные по префабам.</summary>
            public NativeArray<Matrix4x4> Matrices;
            /// <summary>Диапазоны матриц по префабам, по одному на префаб с ненулевым числом.</summary>
            public NativeArray<PrefabRange> Ranges;
            /// <summary>Число заполненных элементов в Ranges.</summary>
            public int RangeCount;
            /// <summary>Число принятых объектов.</summary>
            public int Count;
            /// <summary>Границы всего набора инстансов чанка для RenderParams.worldBounds.</summary>
            public Bounds WorldBounds;
        }

        /// <summary>Диапазон матриц одного префаба внутри буфера чанка.</summary>
        private struct PrefabRange
        {
            /// <summary>Индекс префаба в таблице расстановки.</summary>
            public int PrefabIndex;
            /// <summary>Первый элемент диапазона, передаётся в RenderMeshInstanced как startInstance.</summary>
            public int Start;
            /// <summary>Число элементов диапазона, передаётся как instanceCount.</summary>
            public int Count;
        }
    }
}
