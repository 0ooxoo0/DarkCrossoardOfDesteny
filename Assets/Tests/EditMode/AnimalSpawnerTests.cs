using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Спавн, деспавн и пул животных: лимит на чанк, отсев по воде и склону, детерминизм точек,
/// возврат объектов в пул вместо Destroy и событийные хуки для внешнего AI.
/// Тесты работают без сцены: спавнер создаётся на пустом GameObject, высота берётся из HeightField.
/// </summary>
public class AnimalSpawnerTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;
    private static readonly ChunkCoord Target = new ChunkCoord(5, 7);

    /// <summary>Игрок в центре целевого чанка: вокруг него и раскрывается зона спавна.</summary>
    private static readonly Vector3 NearPlayer = new Vector3(Target.X * ChunkSize + ChunkSize * 0.5f, 0f, Target.Z * ChunkSize + ChunkSize * 0.5f);

    /// <summary>Игрок далеко за пределами зоны спавна и деспавна: чанк обязан опустеть.</summary>
    private static readonly Vector3 FarPlayer = new Vector3(8000f, 0f, 8000f);

    /// <summary>Чанк и восемь его соседей: при дистанции деспавна 200 м все они попадают в зону.</summary>
    private static readonly ChunkCoord[] ChunkSet = BuildChunkSet();

    private WorldConfig _cfg;
    private AnimalConfig _acfg;
    private BiomeConfig[] _biomes;
    private HeightField _height;
    private GameObject _prefabHorse;
    private GameObject _prefabPig;
    private GameObject _prefabSheep;
    private GameObject _spawnerObject;
    private AnimalSpawner _spawner;
    private readonly List<GameObject> _extraObjects = new List<GameObject>();
    private readonly List<Transform> _collected = new List<Transform>();

    [SetUp]
    public void SetUp()
    {
        // Пустые GameObject: спавнеру нужен только факт наличия префаба, компоненты клонирует Unity.
        _prefabHorse = new GameObject("HorsePrefab");
        _prefabPig = new GameObject("PigPrefab");
        _prefabSheep = new GameObject("SheepPrefab");

        _biomes = new BiomeConfig[BiomeConfig.IdCount];
        for (int i = 0; i < _biomes.Length; i++)
        {
            var biome = ScriptableObject.CreateInstance<BiomeConfig>();
            biome.name = "TestBiome" + i;
            SetPrivate(biome, "_id", i);
            SetPrivate(biome, "_animalPrefabs", new[]
            {
                MakeEntry(_prefabHorse, 3f, 1f, 1f),
                MakeEntry(_prefabPig, 1f, 1f, 1f),
            });
            _biomes[i] = biome;
        }

        // Равнине достаётся только овца: по имени животного видно, чей список префабов сработал.
        SetPrivate(_biomes[BiomeConfig.IdPlains], "_animalPrefabs", new[]
        {
            MakeEntry(_prefabSheep, 1f, 1f, 1f),
        });

        _cfg = ScriptableObject.CreateInstance<WorldConfig>();
        SetPrivate(_cfg, "_seed", Seed);
        SetPrivate(_cfg, "_chunkSize", ChunkSize);
        SetPrivate(_cfg, "_biomeConfigs", _biomes);

        _acfg = ScriptableObject.CreateInstance<AnimalConfig>();
        SetPrivate(_acfg, "_maxPerChunk", 6);
        SetPrivate(_acfg, "_spawnRadius", ChunkSize);
        SetPrivate(_acfg, "_minDistanceToPlayer", 0f);
        SetPrivate(_acfg, "_maxSlopeDegrees", 90f);
        SetPrivate(_acfg, "_despawnDistance", 200f);
        SetPrivate(_acfg, "_poolCapacity", 256);

        _height = new HeightField();
        _height.Initialize(_cfg, _biomes);

        _spawnerObject = new GameObject("AnimalSpawner");
        _spawner = _spawnerObject.AddComponent<AnimalSpawner>();
        _spawner.Initialize(_cfg, _acfg, _biomes, _height);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = 0; i < _extraObjects.Count; i++) Object.DestroyImmediate(_extraObjects[i]);
        _extraObjects.Clear();
        Object.DestroyImmediate(_spawnerObject);
        Object.DestroyImmediate(_cfg);
        Object.DestroyImmediate(_acfg);
        for (int i = 0; i < _biomes.Length; i++) Object.DestroyImmediate(_biomes[i]);
        Object.DestroyImmediate(_prefabHorse);
        Object.DestroyImmediate(_prefabPig);
        Object.DestroyImmediate(_prefabSheep);
    }

    /// <summary>Пул переиспользует объект: второй Get после Return не создаёт новый экземпляр.</summary>
    [Test]
    public void AnimalPool_ReturnThenGet_ReusesSameInstance()
    {
        var pool = new AnimalPool(4);
        GameObject first = pool.Get(_prefabHorse, Vector3.zero, Quaternion.identity);
        pool.Return(first);

        Assert.AreEqual(1, pool.CountInPool, "Объект не вернулся в пул");
        Assert.IsFalse(first.activeSelf, "Объект в пуле остался включённым");

        GameObject second = pool.Get(_prefabHorse, new Vector3(10f, 0f, 10f), Quaternion.identity);
        Assert.AreSame(first, second, "Пул создал новый объект вместо переиспользования");
        Assert.AreEqual(1, pool.CreatedCount, "Пул создал лишний объект");
        Assert.IsTrue(second.activeSelf, "Выданный объект выключен");
        Assert.AreEqual(new Vector3(10f, 0f, 10f), second.transform.position, "Позиция не применилась при выдаче");

        pool.Return(second);
    }

    /// <summary>Сверх лимита объект уничтожается: пул не растёт бесконечно при телепортах.</summary>
    [Test]
    public void AnimalPool_OverCapacity_DestroysExcessObjects()
    {
        var pool = new AnimalPool(1);
        GameObject first = pool.Get(_prefabHorse, Vector3.zero, Quaternion.identity);
        GameObject second = pool.Get(_prefabHorse, Vector3.zero, Quaternion.identity);

        pool.Return(first);
        pool.Return(second);

        Assert.AreEqual(1, pool.CountInPool, "В пуле осталось больше объектов, чем лимит");
        Assert.AreEqual(1, pool.DestroyedCount, "Лишний объект не уничтожен");
    }

    /// <summary>Животных на чанк не больше maxPerChunk, и повторный вызов ничего не добавляет.</summary>
    [Test]
    public void SpawnInChunk_NeverExceedsMaxPerChunk_AndSecondCallDoesNothing()
    {
        SetPrivate(_acfg, "_maxPerChunk", 3);

        int spawned = _spawner.SpawnInChunk(Target, NearPlayer);
        Assert.LessOrEqual(spawned, 3, "На чанк попало больше животных, чем maxPerChunk");
        Assert.AreEqual(0, _spawner.SpawnInChunk(Target, NearPlayer), "Повторный вызов добавил животных");
        Assert.LessOrEqual(_spawner.AliveCount, 3, "Живых животных больше maxPerChunk");
    }

    /// <summary>Два спавнера с одним сидом ставят животных в те же точки и те же префабы.</summary>
    [Test]
    public void SpawnInChunk_TwoSpawnersSameSeed_ProduceIdenticalAnimals()
    {
        var secondObject = new GameObject("AnimalSpawner2");
        _extraObjects.Add(secondObject);
        AnimalSpawner second = secondObject.AddComponent<AnimalSpawner>();
        second.Initialize(_cfg, _acfg, _biomes, _height);

        int firstCount = 0;
        int secondCount = 0;
        for (int i = 0; i < ChunkSet.Length; i++)
        {
            firstCount += _spawner.SpawnInChunk(ChunkSet[i], NearPlayer);
            secondCount += second.SpawnInChunk(ChunkSet[i], NearPlayer);
        }

        Assert.AreEqual(firstCount, secondCount, "Разное число животных при одном сиде");
        Assert.Greater(firstCount, 0, "Ни одного животного: тест детерминизма ничего не проверяет");

        List<Transform> firstAnimals = CollectActive(_spawnerObject.transform);
        List<Transform> secondAnimals = CollectActive(secondObject.transform);
        Assert.AreEqual(firstAnimals.Count, secondAnimals.Count, "Разное число активных животных");

        for (int i = 0; i < firstAnimals.Count; i++)
        {
            Assert.AreEqual(firstAnimals[i].position, secondAnimals[i].position, "Точка животного " + i + " не совпала");
            Assert.AreEqual(firstAnimals[i].rotation, secondAnimals[i].rotation, "Поворот животного " + i + " не совпал");
            Assert.AreEqual(firstAnimals[i].localScale, secondAnimals[i].localScale, "Масштаб животного " + i + " не совпал");
            Assert.AreEqual(firstAnimals[i].name, secondAnimals[i].name, "Префаб животного " + i + " не совпал");
        }
    }

    /// <summary>Ни одно животное не стоит в воде, на склоне круче предела и не висит над мешем.</summary>
    [Test]
    public void SpawnInChunk_NeverPlacesAnimalsInWaterOrOnSteepSlope()
    {
        SetPrivate(_acfg, "_maxSlopeDegrees", 30f);

        int total = 0;
        for (int i = 0; i < ChunkSet.Length; i++) total += _spawner.SpawnInChunk(ChunkSet[i], NearPlayer);
        Assert.Greater(total, 0, "Ни одного животного: тест отсева ничего не проверяет");

        List<Transform> animals = CollectActive(_spawnerObject.transform);
        Assert.AreEqual(total, animals.Count, "Число активных объектов не совпало со счётчиком спавна");

        for (int i = 0; i < animals.Count; i++)
        {
            Vector3 position = animals[i].position;
            Assert.GreaterOrEqual(position.y, _cfg.WaterLevel + 0.5f - 1e-3f, "Животное " + i + " стоит в воде");
            Assert.LessOrEqual(_height.SampleSlopeDegrees(position.x, position.z), 30f + 1e-3f,
                "Животное " + i + " стоит на склоне круче предела");
            Assert.AreEqual(_height.SampleHeightBilinear(position.x, position.z), position.y, 1e-3f,
                "Высота животного " + i + " не совпала с HeightField");
        }
    }

    /// <summary>Животные не появляются ближе minDistanceToPlayer: в лицо игроку никто не выходит.</summary>
    [Test]
    public void SpawnInChunk_KeepsEveryoneAtLeastMinDistanceAway()
    {
        SetPrivate(_acfg, "_minDistanceToPlayer", 20f);
        SetPrivate(_acfg, "_despawnDistance", 200f);

        int total = 0;
        for (int i = 0; i < ChunkSet.Length; i++) total += _spawner.SpawnInChunk(ChunkSet[i], NearPlayer);
        Assert.Greater(total, 0, "Ни одного животного: дистанцию проверять не на чем");

        List<Transform> animals = CollectActive(_spawnerObject.transform);
        for (int i = 0; i < animals.Count; i++)
        {
            float dx = animals[i].position.x - NearPlayer.x;
            float dz = animals[i].position.z - NearPlayer.z;
            float distance = Mathf.Sqrt(dx * dx + dz * dz);
            Assert.GreaterOrEqual(distance, 20f - 1e-3f, "Животное " + i + " появилось ближе minDistanceToPlayer");
        }
    }

    /// <summary>Радиус запрета больше зоны спавна полностью гасит спавн: фильтр дистанции работает.</summary>
    [Test]
    public void SpawnInChunk_MinDistanceLargerThanChunk_SpawnsNobody()
    {
        SetPrivate(_acfg, "_minDistanceToPlayer", ChunkSize * 4f);
        Assert.AreEqual(0, _spawner.SpawnInChunk(Target, NearPlayer), "Животные появились внутри радиуса запрета");

        // То же правило и для соседнего чанка: ограничение по дистанции, а не по чанку.
        Assert.AreEqual(0, _spawner.SpawnInChunk(new ChunkCoord(Target.X + 1, Target.Z), NearPlayer),
            "Соседний чанк заселился внутри радиуса запрета");

        SetPrivate(_acfg, "_minDistanceToPlayer", 0f);
        _spawner.Tick(NearPlayer);
        Assert.Greater(_spawner.AliveCount, 0, "После снятия радиуса запрета животные не появились");
    }

    /// <summary>Животное дальше despawnDistance уходит в пул, а следующее приближение заселяет точку снова.</summary>
    [Test]
    public void Tick_FarPlayer_ReturnsEveryoneToPool_AndReturnSpawnsThemBack()
    {
        SetPrivate(_acfg, "_despawnDistance", 80f);

        int count = _spawner.SpawnInChunk(Target, NearPlayer);
        Assert.Greater(count, 0, "Ни одного животного");
        Assert.AreEqual(count, _spawner.SpawnedTotal, "Счётчик спавна не совпал");

        _spawner.Tick(FarPlayer);

        Assert.AreEqual(0, _spawner.AliveCount, "Животные остались живы при уходе игрока");
        Assert.AreEqual(count, _spawner.DespawnedTotal, "Счётчик деспавна не совпал");
        Assert.AreEqual(count, _spawner.PooledCount, "Животные не вернулись в пул");

        // Возвращение игрока заселяет те же точки: набор клеток берётся из того же хеша.
        _spawner.Tick(NearPlayer);
        Assert.AreEqual(count, _spawner.AliveCount, "Чанк не заселился при возвращении игрока");
        Assert.AreEqual(count, _spawner.PoolCreatedCount, "Повторное заселение создало новые объекты");
    }

    /// <summary>Животные дальше 80 м не появляются вовсе: чанк вне зоны деспавна остаётся пустым.</summary>
    [Test]
    public void SpawnInChunk_ChunkBeyondDespawnDistance_StaysEmpty()
    {
        SetPrivate(_acfg, "_despawnDistance", 80f);

        // Чанк на два шага в стороне: даже ближняя его клетка дальше 80 м от игрока.
        int spawned = _spawner.SpawnInChunk(new ChunkCoord(Target.X + 2, Target.Z), NearPlayer);

        Assert.AreEqual(0, spawned, "Животные появились за пределами дистанции деспавна");
        Assert.AreEqual(0, _spawner.AliveCount, "Живые животные есть вне зоны деспавна");
        Assert.AreEqual(1, _spawner.ChunkCount, "Чанк не зарегистрирован: точки не подготовлены");
    }

    /// <summary>На каждое поставленное животное приходит событие спавна, на возвращённое — деспавна.</summary>
    [Test]
    public void SpawnAndDespawn_RaiseEventsForEveryAnimal()
    {
        var spawned = new List<GameObject>();
        var despawned = new List<GameObject>();
        _spawner.OnAnimalSpawned += spawned.Add;
        _spawner.OnAnimalDespawned += despawned.Add;

        int count = _spawner.SpawnInChunk(Target, NearPlayer);
        Assert.Greater(count, 0, "Ни одного животного: события проверять не на чем");
        Assert.AreEqual(count, spawned.Count, "Число событий спавна не совпало с числом животных");

        _spawner.DespawnChunk(Target);
        Assert.AreEqual(count, despawned.Count, "Число событий деспавна не совпало с числом животных");
        Assert.AreEqual(0, _spawner.AliveCount, "Живые животные остались после выгрузки чанка");

        for (int i = 0; i < spawned.Count; i++)
        {
            Assert.AreSame(spawned[i], despawned[i], "Событие деспавна пришло для другого объекта");
            Assert.IsFalse(spawned[i].activeSelf, "Возвращённое животное осталось включённым");
        }
    }

    /// <summary>Выгрузка чанка возвращает всех его животных в пул, и пул переиспользует те же объекты.</summary>
    [Test]
    public void DespawnChunk_ReturnsAnimalsToPool_AndPoolDoesNotGrow()
    {
        int count = _spawner.SpawnInChunk(Target, NearPlayer);
        Assert.Greater(count, 0, "Ни одного животного");

        int created = _spawner.PoolCreatedCount;
        Assert.AreEqual(count, _spawner.DespawnChunk(Target), "DespawnChunk вернул не то число животных");

        Assert.AreEqual(count, _spawner.PooledCount, "В пул вернулось не то число объектов");
        Assert.AreEqual(created, _spawner.PoolCreatedCount, "Возврат в пул создал новые объекты");
        Assert.AreEqual(0, _spawner.ChunkCount, "Запись чанка осталась после выгрузки");

        int again = _spawner.SpawnInChunk(Target, NearPlayer);
        Assert.AreEqual(count, again, "Повторный спавн дал другое число животных");
        Assert.AreEqual(created, _spawner.PoolCreatedCount, "Повторный спавн создал новые объекты вместо переиспользования");
    }

    /// <summary>Рядом с игроком животные переживают Tick: деспавн идёт только по дистанции.</summary>
    [Test]
    public void Tick_PlayerNearby_KeepsEveryAnimal()
    {
        int count = 0;
        for (int i = 0; i < ChunkSet.Length; i++) count += _spawner.SpawnInChunk(ChunkSet[i], NearPlayer);
        Assert.Greater(count, 0, "Ни одного животного");

        _spawner.Tick(NearPlayer);

        Assert.AreEqual(count, _spawner.AliveCount, "Животные пропали без причины");
        Assert.AreEqual(0, _spawner.DespawnedTotal, "Счётчик деспавна вырос без причины");
    }

    /// <summary>ReleaseAll возвращает всех животных в пул: пересборка мира не оставляет сирот.</summary>
    [Test]
    public void ReleaseAll_ReturnsEveryAnimalToPool()
    {
        int first = _spawner.SpawnInChunk(Target, NearPlayer);
        int second = _spawner.SpawnInChunk(new ChunkCoord(Target.X + 1, Target.Z), NearPlayer);
        Assert.Greater(first + second, 0, "Ни одного животного");

        _spawner.ReleaseAll();

        Assert.AreEqual(0, _spawner.AliveCount, "Животные остались после ReleaseAll");
        Assert.AreEqual(first + second, _spawner.PooledCount, "В пул вернулись не все объекты");
        Assert.AreEqual(0, _spawner.ChunkCount, "Записи чанков остались после ReleaseAll");
    }

    /// <summary>Без AnimalConfig инициализация падает с внятным исключением, а не молча ничего не делает.</summary>
    [Test]
    public void Initialize_WithoutAnimalConfig_Throws()
    {
        var go = new GameObject("AnimalSpawnerNoConfig");
        _extraObjects.Add(go);
        AnimalSpawner spawner = go.AddComponent<AnimalSpawner>();

        Assert.Throws<System.ArgumentNullException>(() => spawner.Initialize(_cfg, null, _biomes, _height));
        Assert.IsFalse(spawner.IsInitialized, "Спавнер считается готовым без конфига");
    }

    /// <summary>До инициализации спавн, Tick и ReleaseAll ничего не делают и не бросают исключений.</summary>
    [Test]
    public void BeforeInitialize_SpawnAndTick_DoNothing()
    {
        var go = new GameObject("AnimalSpawnerIdle");
        _extraObjects.Add(go);
        AnimalSpawner spawner = go.AddComponent<AnimalSpawner>();

        Assert.DoesNotThrow(() => Assert.AreEqual(0, spawner.SpawnInChunk(Target, NearPlayer)));
        Assert.DoesNotThrow(() => spawner.Tick(NearPlayer));
        Assert.DoesNotThrow(() => spawner.ReleaseAll());
        Assert.AreEqual(0, spawner.AliveCount, "До инициализации животные появились");
    }

    /// <summary>Собирает включённых детей корня в порядке иерархии: спавн добавляет их именно в этом порядке.</summary>
    private List<Transform> CollectActive(Transform root)
    {
        _collected.Clear();
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.gameObject.activeSelf) _collected.Add(child);
        }

        return _collected;
    }

    /// <summary>Целевой чанк и восемь соседей: при дистанции деспавна 200 м все они в зоне.</summary>
    private static ChunkCoord[] BuildChunkSet()
    {
        var set = new ChunkCoord[9];
        int index = 0;
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                set[index] = new ChunkCoord(Target.X + dx, Target.Z + dz);
                index++;
            }
        }

        return set;
    }

    /// <summary>Создаёт запись префаба с весом и масштабом.</summary>
    private static PrefabWithWeight MakeEntry(GameObject prefab, float weight, float minScale, float maxScale) => new PrefabWithWeight
    {
        Prefab = prefab,
        Weight = weight,
        MinScale = minScale,
        MaxScale = maxScale,
        Kind = VegetationKind.Plant,
    };

    /// <summary>Пишет значение в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
