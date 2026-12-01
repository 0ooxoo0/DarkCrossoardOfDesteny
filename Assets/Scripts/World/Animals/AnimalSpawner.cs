using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Спавн и деспавн животных по загруженным чанкам с пулом объектов и событийными хуками.</summary>
    public class AnimalSpawner : MonoBehaviour
    {
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("AnimalSpawner.Tick");
        private static readonly ProfilerMarker BuildPointsMarker = new ProfilerMarker("AnimalSpawner.BuildPoints");

        /// <summary>Соль PRNG спавна: отделяет животных от растительности и площадок POI.</summary>
        private const int SpawnSalt = 11;

        /// <summary>Полоса над уровнем воды, в которой животные не появляются, в метрах.</summary>
        private const float WaterMargin = 0.5f;

        /// <summary>
        /// Доля размера чанка, добавляемая к дистанции деспавна при проверке «чанк рядом»:
        /// чанк считается близким, пока его центр ближе, чем despawnDistance + 0.75 × размер чанка.
        /// Без этой добавки чанк на границе то обновлялся бы, то пропускался каждый кадр.
        /// </summary>
        private const float ChunkReachFactor = 0.75f;

        [Header("Отладка")]
        [Tooltip("Сколько животных сейчас живо, для HUD")]
        [SerializeField] private int _aliveCount;

        /// <summary>
        /// Готовые точки чанка: клетки, прошедшие отсев по рельефу, и всё, что нужно для выдачи объекта.
        /// Отсев по воде, склону и площадкам POI не зависит от игрока, поэтому считается один раз при
        /// загрузке чанка. От игрока зависит только дистанция — она проверяется в <see cref="Tick"/>
        /// по готовым точкам, без шума и без сэмплов высоты.
        /// </summary>
        private sealed class ChunkAnimals
        {
            /// <summary>Мировые позиции готовых к спавну точек.</summary>
            public Vector3[] Positions;
            /// <summary>Повороты животных этих точек.</summary>
            public Quaternion[] Rotations;
            /// <summary>Масштабы животных этих точек.</summary>
            public Vector3[] Scales;
            /// <summary>Префабы животных этих точек.</summary>
            public GameObject[] Prefabs;
            /// <summary>Живые объекты по точкам; null — точка пуста.</summary>
            public GameObject[] Live;
            /// <summary>Число живых животных чанка: по нему Tick решает, нужен ли чанку пересчёт.</summary>
            public int LiveCount;
            /// <summary>Число подготовленных точек.</summary>
            public int Count;
        }

        // Чанки с подготовленными точками. ChunkManager зовёт SpawnInChunk при применении меша и
        // DespawnChunk при выгрузке, а Tick только поддерживает набор в актуальном виде.
        private readonly Dictionary<ChunkCoord, ChunkAnimals> _byChunk = new Dictionary<ChunkCoord, ChunkAnimals>();
        private readonly List<ChunkCoord> _scratchCoords = new List<ChunkCoord>(32);

        // Таблица выбора префаба по биому собирается один раз в Initialize: в горячем пути
        // остаётся линейный поиск по записям одного биома, без словарей и без аллокаций.
        private PrefabWithWeight[] _entries;
        private int[] _biomeStart;
        private float[] _biomeTotalWeight;

        private WorldConfig _cfg;
        private AnimalConfig _acfg;
        private BiomeConfig[] _biomes;
        private HeightField _height;
        private POIManager _poi;
        private AnimalPool _pool;
        private int _spawnedTotal;
        private int _despawnedTotal;

        /// <summary>Событие спавна животного, для внешнего AI.</summary>
        public event Action<GameObject> OnAnimalSpawned;
        /// <summary>Событие деспавна животного, для внешнего AI.</summary>
        public event Action<GameObject> OnAnimalDespawned;

        /// <summary>Число живых животных для HUD.</summary>
        public int AliveCount => _aliveCount;
        /// <summary>Сколько животных было заспавнено за время работы.</summary>
        public int SpawnedTotal => _spawnedTotal;
        /// <summary>Сколько животных вернулось в пул за время работы.</summary>
        public int DespawnedTotal => _despawnedTotal;
        /// <summary>Сколько объектов лежит в пуле свободными.</summary>
        public int PooledCount => _pool != null ? _pool.CountInPool : 0;
        /// <summary>Сколько объектов создал пул животных; в цикле стриминга не растёт.</summary>
        public int PoolCreatedCount => _pool != null ? _pool.CreatedCount : 0;
        /// <summary>Сколько чанков держит подготовленные точки.</summary>
        public int ChunkCount => _byChunk.Count;
        /// <summary>
        /// Готовность спавнера. Выводится из наличия пула: флаг-автосвойство Unity сериализует,
        /// и при перезагрузке домена он вернулся бы как true, тогда как пул и таблицы стали бы null.
        /// </summary>
        public bool IsInitialized => _pool != null && _height != null;

        /// <summary>Готовит пул объектов и таблицу префабов по биомам.</summary>
        public void Initialize(WorldConfig cfg, AnimalConfig acfg, BiomeConfig[] biomes, HeightField height, POIManager poi = null)
        {
            if (IsInitialized) return;

            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            _acfg = acfg != null ? acfg : throw new ArgumentNullException(nameof(acfg));
            _height = height != null ? height : throw new ArgumentNullException(nameof(height));
            _biomes = biomes;
            _poi = poi;

            BuildPrefabTable();

            _pool = new AnimalPool(_acfg.PoolCapacity);
            _pool.SetRoot(transform);
        }

        /// <summary>
        /// Регистрирует чанк и готовит его точки. Животные ставятся сразу, но не дальше зоны спавна:
        /// чанк из задела останется пустым до подхода игрока — этим занимается <see cref="Tick"/>.
        /// Повторный вызов для того же чанка ничего не делает.
        /// </summary>
        public int SpawnInChunk(ChunkCoord coord, Vector3 playerPosition)
        {
            if (!IsInitialized) return 0;
            if (_byChunk.ContainsKey(coord)) return 0;

            var record = new ChunkAnimals();
            using (BuildPointsMarker.Auto())
            {
                BuildPoints(coord, record);
            }

            _byChunk[coord] = record;

            return RefreshChunk(record, playerPosition);
        }

        /// <summary>Возвращает в пул животных выгруженного чанка и забывает сам чанк.</summary>
        public int DespawnChunk(ChunkCoord coord)
        {
            if (!IsInitialized) return 0;
            if (!_byChunk.TryGetValue(coord, out ChunkAnimals record)) return 0;

            _byChunk.Remove(coord);
            int removed = 0;
            for (int i = 0; i < record.Count; i++)
            {
                if (record.Live[i] == null) continue;
                ReturnAnimal(record.Live[i]);
                record.Live[i] = null;
                removed++;
            }

            record.LiveCount = 0;
            return removed;
        }

        /// <summary>
        /// Поддерживает население чанков в актуальном виде: животное дальше
        /// <see cref="AnimalConfig.DespawnDistance"/> уходит в пул, а опустевшая точка в пределах
        /// дистанции занимается снова. Единственное правило — дистанция до игрока, поэтому звери
        /// не копятся в дальних чанках и не исчезают навсегда при возвращении.
        /// Вызывается из ChunkManager.Update, собственного Update у спавнера нет.
        /// </summary>
        public void Tick(Vector3 playerPosition)
        {
            if (!IsInitialized) return;

            using (TickMarker.Auto())
            {
                // Пустой чанк за зоной спавна пропускается: там нечего ни гасить, ни ставить.
                // Чанк с живыми животными пересчитывается всегда — животное, до которого игрок
                // больше не дотягивается, обязано вернуться в пул и в дальнем чанке.
                foreach (KeyValuePair<ChunkCoord, ChunkAnimals> pair in _byChunk)
                {
                    if (pair.Value.LiveCount == 0 && !IsChunkInSpawnRange(pair.Key, playerPosition)) continue;
                    RefreshChunk(pair.Value, playerPosition);
                }
            }
        }

        /// <summary>Возвращает всех животных в пул при пересборке мира.</summary>
        public void ReleaseAll()
        {
            if (!IsInitialized) return;

            _scratchCoords.Clear();
            foreach (KeyValuePair<ChunkCoord, ChunkAnimals> pair in _byChunk) _scratchCoords.Add(pair.Key);
            for (int i = 0; i < _scratchCoords.Count; i++) DespawnChunk(_scratchCoords[i]);

            _byChunk.Clear();
            _aliveCount = 0;
        }

        /// <summary>
        /// Приводит набор животных чанка к правилу дистанции: пустая точка в зоне спавна занимается,
        /// занятая точка за зоной деспавна освобождается. Обе границы общие, поэтому животное
        /// на границе не мигает: спавн разрешён при dist &lt;= despawnDistance, деспавн — при dist &gt;.
        /// </summary>
        private int RefreshChunk(ChunkAnimals record, Vector3 playerPosition)
        {
            float despawn = _acfg.DespawnDistance;
            float despawnSq = despawn * despawn;
            float minSq = _acfg.MinDistanceToPlayer * _acfg.MinDistanceToPlayer;
            int spawned = 0;

            for (int i = 0; i < record.Count; i++)
            {
                Vector3 position = record.Positions[i];
                float dx = position.x - playerPosition.x;
                float dz = position.z - playerPosition.z;
                float distanceSq = dx * dx + dz * dz;

                GameObject live = record.Live[i];
                if (live != null)
                {
                    if (distanceSq > despawnSq)
                    {
                        ReturnAnimal(live);
                        record.Live[i] = null;
                        record.LiveCount--;
                    }

                    continue;
                }

                if (distanceSq > despawnSq || distanceSq < minSq) continue;

                GameObject animal = _pool.Get(record.Prefabs[i], position, record.Rotations[i]);
                animal.transform.localScale = record.Scales[i];
                record.Live[i] = animal;
                record.LiveCount++;
                _aliveCount++;
                _spawnedTotal++;
                spawned++;
                OnAnimalSpawned?.Invoke(animal);
            }

            return spawned;
        }

        /// <summary>
        /// Строит точки чанка: детерминированные клетки из хеша координаты, отсев по радиусу,
        /// воде, склону и площадкам POI. Всё, что не зависит от игрока, считается здесь один раз.
        /// ПОРЯДОК ОБХОДА ФИКСИРОВАН (PROJECT_CONTEXT §4.4): один Rng на чанк, клетки по одной на точку.
        /// </summary>
        private void BuildPoints(ChunkCoord coord, ChunkAnimals record)
        {
            int size = _cfg.ChunkSize;
            int budget = _acfg.MaxPerChunk;
            Vector3 origin = coord.ToWorldOrigin(size);
            float centerX = origin.x + size * 0.5f;
            float centerZ = origin.z + size * 0.5f;
            float radiusSq = _acfg.SpawnRadius * _acfg.SpawnRadius;

            record.Positions = new Vector3[budget];
            record.Rotations = new Quaternion[budget];
            record.Scales = new Vector3[budget];
            record.Prefabs = new GameObject[budget];
            record.Live = new GameObject[budget];

            var rng = new Rng(Rng.Hash(_cfg.Seed, coord.X, coord.Z, SpawnSalt));
            int count = 0;

            for (int i = 0; i < budget; i++)
            {
                int cellX = rng.Range(0, size);
                int cellZ = rng.Range(0, size);
                float x = origin.x + cellX + 0.5f;
                float z = origin.z + cellZ + 0.5f;

                float dx = x - centerX;
                float dz = z - centerZ;
                if (dx * dx + dz * dz > radiusSq) continue;

                // Высота — только из HeightField (§4.5): билинейный сэмпл по кэшу чанка, который
                // ChunkManager построил перед вызовом, поэтому животное стоит там же, где меш.
                float y = _height.SampleHeightBilinear(x, z);
                if (y < _cfg.WaterLevel + WaterMargin) continue;
                if (_height.SampleSlopeDegrees(x, z) > _acfg.MaxSlopeDegrees) continue;
                if (_poi != null && _poi.IsExcludedByPoi(x, z, out _)) continue;

                int biome = _height.SampleDominantBiome(x, z);
                if (!TryPickPrefab(biome, ref rng, out PrefabWithWeight pick)) continue;

                float yaw = rng.Range(0f, 360f);
                // Масштаб разыгрывается один раз вместе с клеткой: при повторном заселении
                // того же чанка животное обязано получить тот же размер.
                float scale = rng.Range(pick.MinScale, pick.MaxScale);
                if (scale <= 0f) scale = 1f;

                record.Positions[count] = new Vector3(x, y, z);
                record.Rotations[count] = Quaternion.Euler(0f, yaw, 0f);
                record.Scales[count] = new Vector3(scale, scale, scale);
                record.Prefabs[count] = pick.Prefab;
                count++;
            }

            record.Count = count;
        }

        /// <summary>Возвращает животное в пул, обновляет счётчики и сообщает подписчикам.</summary>
        private void ReturnAnimal(GameObject animal)
        {
            if (animal == null) return;

            _pool.Return(animal);
            _aliveCount--;
            _despawnedTotal++;
            if (_aliveCount < 0) _aliveCount = 0;
            OnAnimalDespawned?.Invoke(animal);
        }

        /// <summary>Чанк в зоне спавна: его точки обновляются, а животные не возвращаются в пул зря.</summary>
        private bool IsChunkInSpawnRange(ChunkCoord coord, Vector3 playerPosition)
        {
            Vector3 origin = coord.ToWorldOrigin(_cfg.ChunkSize);
            float centerX = origin.x + _cfg.ChunkSize * 0.5f;
            float centerZ = origin.z + _cfg.ChunkSize * 0.5f;
            float dx = centerX - playerPosition.x;
            float dz = centerZ - playerPosition.z;
            float reach = _acfg.DespawnDistance + _cfg.ChunkSize * ChunkReachFactor;
            return dx * dx + dz * dz <= reach * reach;
        }

        /// <summary>
        /// Собирает плоскую таблицу префабов: записи биомов лежат подряд, границы — в _biomeStart.
        /// Список берётся у биома, а если он пуст — общий список AnimalConfig по индексу биома.
        /// </summary>
        private void BuildPrefabTable()
        {
            int biomeCount = _biomes != null ? _biomes.Length : 0;
            _biomeStart = new int[biomeCount + 1];
            _biomeTotalWeight = new float[biomeCount];
            _entries = new PrefabWithWeight[CountEntries(biomeCount)];

            int cursor = 0;
            for (int b = 0; b < biomeCount; b++)
            {
                _biomeStart[b] = cursor;
                PrefabWithWeight[] prefabs = ResolvePrefabs(b);
                if (prefabs == null) continue;

                for (int i = 0; i < prefabs.Length; i++)
                {
                    if (prefabs[i].Prefab == null || prefabs[i].Weight <= 0f) continue;
                    _entries[cursor] = prefabs[i];
                    _biomeTotalWeight[b] += prefabs[i].Weight;
                    cursor++;
                }
            }

            _biomeStart[biomeCount] = cursor;
        }

        /// <summary>Считает, сколько записей попадёт в таблицу: только записи с префабом и весом.</summary>
        private int CountEntries(int biomeCount)
        {
            int total = 0;
            for (int b = 0; b < biomeCount; b++)
            {
                PrefabWithWeight[] prefabs = ResolvePrefabs(b);
                if (prefabs == null) continue;

                for (int i = 0; i < prefabs.Length; i++)
                {
                    if (prefabs[i].Prefab == null || prefabs[i].Weight <= 0f) continue;
                    total++;
                }
            }

            return total;
        }

        /// <summary>Список префабов биома; при пустом списке — общий список AnimalConfig по индексу биома.</summary>
        private PrefabWithWeight[] ResolvePrefabs(int biomeIndex)
        {
            BiomeConfig biome = _biomes != null && biomeIndex < _biomes.Length ? _biomes[biomeIndex] : null;
            if (biome != null)
            {
                PrefabWithWeight[] own = biome.AnimalPrefabs;
                if (own != null && own.Length > 0) return own;
            }

            PrefabWithWeight[] shared = _acfg.BiomeAnimalPrefabs;
            int id = biome != null ? biome.Id : biomeIndex;
            if (shared == null || id < 0 || id >= shared.Length) return null;
            return shared;
        }

        /// <summary>Взвешенный выбор префаба внутри биома; порядок записей фиксирован индексом биома.</summary>
        private bool TryPickPrefab(int biomeIndex, ref Rng rng, out PrefabWithWeight pick)
        {
            pick = default;
            if (_entries == null || _entries.Length == 0) return false;
            if (biomeIndex < 0 || biomeIndex >= _biomeTotalWeight.Length) return false;

            float total = _biomeTotalWeight[biomeIndex];
            if (total <= 0f) return false;

            float roll = rng.Range(0f, total);
            int start = _biomeStart[biomeIndex];
            int end = _biomeStart[biomeIndex + 1];

            for (int i = start; i < end; i++)
            {
                roll -= _entries[i].Weight;
                if (roll > 0f) continue;
                pick = _entries[i];
                return true;
            }

            // Сумма весов и накопленный остаток совпадают, сюда попадает только округление float.
            pick = _entries[end - 1];
            return true;
        }
    }
}
