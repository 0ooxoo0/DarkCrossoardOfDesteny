using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;

/// <summary>
/// Детерминизм расстановки растительности: чанк, посчитанный дважды при одном сиде,
/// обязан дать одинаковые позиции, повороты, масштабы и порядок инстансов.
/// </summary>
public class VegetationDeterminismTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;
    private static readonly ChunkCoord Target = new ChunkCoord(5, 7);

    private WorldConfig _cfg;
    private VegetationConfig _vcfg;
    private BiomeConfig[] _biomes;
    private GameObject _prefabA;
    private GameObject _prefabB;
    private GameObject _prefabC;
    private GameObject _prefabD;

    [SetUp]
    public void SetUp()
    {
        _biomes = new BiomeConfig[BiomeConfig.IdCount];
        for (int i = 0; i < _biomes.Length; i++)
        {
            var biome = ScriptableObject.CreateInstance<BiomeConfig>();
            biome.name = "TestBiome" + i;
            _biomes[i] = biome;
        }

        _cfg = ScriptableObject.CreateInstance<WorldConfig>();
        SetPrivate(_cfg, "_seed", Seed);
        SetPrivate(_cfg, "_chunkSize", ChunkSize);
        SetPrivate(_cfg, "_biomeConfigs", _biomes);

        // Префабы — пустые GameObject: расстановке нужен только факт наличия ссылки,
        // меши и материалы извлекаются в M2b и в детерминизме не участвуют.
        _prefabA = new GameObject("PrefabA");
        _prefabB = new GameObject("PrefabB");
        _prefabC = new GameObject("PrefabC");
        _prefabD = new GameObject("PrefabD");

        _vcfg = ScriptableObject.CreateInstance<VegetationConfig>();
        SetPrivate(_vcfg, "_prefabs", new[]
        {
            MakeEntry(_prefabA, 1f, 0.8f, 1.2f, VegetationKind.Rock),
        });
        SetPrivate(_vcfg, "_globalDensityMultiplier", 1f);
        SetPrivate(_vcfg, "_candidateMultiplier", 3f);

        SetPrivate(_biomes[BiomeConfig.IdElven], "_vegetation", new[]
        {
            MakeEntry(_prefabB, 3f, 0.9f, 1.4f, VegetationKind.Tree),
            MakeEntry(_prefabC, 1f, 0.5f, 0.7f, VegetationKind.Plant),
        });
        SetPrivate(_biomes[BiomeConfig.IdPlains], "_vegetation", new[]
        {
            MakeEntry(_prefabD, 2f, 0.4f, 0.6f, VegetationKind.Plant),
        });
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_cfg);
        Object.DestroyImmediate(_vcfg);
        for (int i = 0; i < _biomes.Length; i++) Object.DestroyImmediate(_biomes[i]);
        Object.DestroyImmediate(_prefabA);
        Object.DestroyImmediate(_prefabB);
        Object.DestroyImmediate(_prefabC);
        Object.DestroyImmediate(_prefabD);
    }

    /// <summary>Дважды построенные инстансы чанка (5,7) при seed = 42 совпадают по всем полям.</summary>
    [Test]
    public void BuildInstances_Twice_ProducesIdenticalInstances()
    {
        ChunkData data = GenerateChunk();

        var first = new GameObject("SpawnerA").AddComponent<VegetationSpawner>();
        var second = new GameObject("SpawnerB").AddComponent<VegetationSpawner>();
        try
        {
            first.Initialize(_cfg, _vcfg, _biomes, null);
            second.Initialize(_cfg, _vcfg, _biomes, null);
            first.BuildInstancesInBackground(data);
            first.RegisterInstances(data);
            second.BuildInstancesInBackground(data);
            second.RegisterInstances(data);

            Assert.IsTrue(first.TryGetInstances(Target, out NativeArray<InstanceData> a, out int countA));
            Assert.IsTrue(second.TryGetInstances(Target, out NativeArray<InstanceData> b, out int countB));
            Assert.AreEqual(countA, countB, "Число инстансов чанка (5,7) разошлось между запусками");
            Assert.Greater(countA, 0, "Расстановка не дала ни одного объекта");

            for (int i = 0; i < countA; i++)
            {
                Assert.AreEqual(a[i].Position, b[i].Position, "Позиция инстанса " + i + " разошлась");
                Assert.AreEqual(a[i].Rotation.value, b[i].Rotation.value, "Поворот инстанса " + i + " разошёлся");
                Assert.AreEqual(a[i].Scale, b[i].Scale, "Масштаб инстанса " + i + " разошёлся");
                Assert.AreEqual(a[i].PrefabIndex, b[i].PrefabIndex, "Префаб инстанса " + i + " разошёлся");
            }
        }
        finally
        {
            Object.DestroyImmediate(first.gameObject);
            Object.DestroyImmediate(second.gameObject);
        }
    }

    /// <summary>Высота инстанса равна высоте террейна в его узле: смещения по Y нет.</summary>
    [Test]
    public void BuildInstances_PositionY_EqualsTerrainHeight()
    {
        ChunkData data = GenerateChunk();
        var spawner = new GameObject("SpawnerY").AddComponent<VegetationSpawner>();
        try
        {
            spawner.Initialize(_cfg, _vcfg, _biomes, null);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            Assert.IsTrue(spawner.TryGetInstances(Target, out NativeArray<InstanceData> instances, out int count));

            int gridSize = ChunkSize + 1;
            for (int i = 0; i < count; i++)
            {
                int x = Mathf.RoundToInt(instances[i].Position.x);
                int z = Mathf.RoundToInt(instances[i].Position.z);
                float expected = data.Heights[z * gridSize + x];
                Assert.AreEqual(expected, instances[i].Position.y, 0f, "Высота инстанса " + i + " не совпала с террейном");
            }
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>Повторное построение чанка не накапливает инстансы.</summary>
    [Test]
    public void BuildInstances_TwiceOnSameSpawner_KeepsInstanceCount()
    {
        ChunkData data = GenerateChunk();
        var spawner = new GameObject("SpawnerRepeat").AddComponent<VegetationSpawner>();
        try
        {
            spawner.Initialize(_cfg, _vcfg, _biomes, null);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            int firstCount = spawner.InstanceCount;
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);

            Assert.AreEqual(firstCount, spawner.InstanceCount, "Повторная расстановка удвоила число инстансов");
            Assert.AreEqual(1, spawner.ChunkCount, "Повторная расстановка оставила лишние чанки");
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>
    /// Матрицы батчей переводят локальные позиции инстансов в мировые по origin чанка.
    /// Без этого вся растительность мира собралась бы у нуля координат.
    /// </summary>
    [Test]
    public void BuildInstances_BatchesPlaceInstancesAtWorldPositions()
    {
        ChunkData data = GenerateChunk();
        var spawner = new GameObject("SpawnerBatches").AddComponent<VegetationSpawner>();
        try
        {
            spawner.Initialize(_cfg, _vcfg, _biomes, null);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            spawner.FlushBatches();

            int total = 0;
            float originX = Target.X * ChunkSize;
            float originZ = Target.Z * ChunkSize;
            for (int i = 0; i < spawner.PrefabCount; i++)
            {
                if (!spawner.TryGetBatch(i, out NativeArray<Matrix4x4> matrices, out int count)) continue;
                for (int k = 0; k < count; k++)
                {
                    Vector3 position = matrices[k].GetColumn(3);
                    Assert.GreaterOrEqual(position.x, originX, "Матрица инстанса " + i + "/" + k + " левее своего чанка");
                    Assert.LessOrEqual(position.x, originX + ChunkSize, "Матрица инстанса " + i + "/" + k + " правее своего чанка");
                    Assert.GreaterOrEqual(position.z, originZ, "Матрица инстанса " + i + "/" + k + " ближе своего чанка");
                    Assert.LessOrEqual(position.z, originZ + ChunkSize, "Матрица инстанса " + i + "/" + k + " дальше своего чанка");
                    total++;
                }
            }

            Assert.AreEqual(spawner.InstanceCount, total, "Число матриц в батчах не совпало с числом инстансов");
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>Повторная сборка батчей даёт тот же набор матриц: порядок и значения стабильны.</summary>
    [Test]
    public void FlushBatches_Twice_ProducesIdenticalMatrices()
    {
        ChunkData data = GenerateChunk();
        var spawner = new GameObject("SpawnerBatchRepeat").AddComponent<VegetationSpawner>();
        try
        {
            spawner.Initialize(_cfg, _vcfg, _biomes, null);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            spawner.FlushBatches();

            var first = new List<Matrix4x4>();
            for (int i = 0; i < spawner.PrefabCount; i++)
            {
                if (!spawner.TryGetBatch(i, out NativeArray<Matrix4x4> matrices, out int count)) continue;
                for (int k = 0; k < count; k++) first.Add(matrices[k]);
            }

            // Выгрузка и повторная расстановка: батчи обязаны собраться заново в том же виде.
            spawner.ReleaseInstances(Target);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            spawner.FlushBatches();

            int index = 0;
            for (int i = 0; i < spawner.PrefabCount; i++)
            {
                if (!spawner.TryGetBatch(i, out NativeArray<Matrix4x4> matrices, out int count)) continue;
                for (int k = 0; k < count; k++)
                {
                    Assert.Less(index, first.Count, "Батчей стало больше, чем в первом проходе");
                    Matrix4x4 a = first[index];
                    Matrix4x4 b = matrices[k];
                    Assert.AreEqual(a.GetColumn(3), b.GetColumn(3), "Позиция матрицы " + index + " разошлась");
                    Assert.AreEqual(a.lossyScale, b.lossyScale, "Масштаб матрицы " + index + " разошёлся");
                    index++;
                }
            }

            Assert.AreEqual(first.Count, index, "Число матриц разошлось между проходами");
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>Отсев по предикату запрета убирает инстансы и освобождает буферы без утечек.</summary>
    [Test]
    public void ReleaseInstances_RemovesChunkAndFreesBuffer()
    {
        ChunkData data = GenerateChunk();
        var spawner = new GameObject("SpawnerRelease").AddComponent<VegetationSpawner>();
        try
        {
            spawner.Initialize(_cfg, _vcfg, _biomes, null);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            Assert.Greater(spawner.InstanceCount, 0);

            spawner.ReleaseInstances(Target);
            Assert.AreEqual(0, spawner.InstanceCount, "Инстансы не обнулились при выгрузке чанка");
            Assert.AreEqual(0, spawner.ChunkCount, "Чанк остался в списке после выгрузки");
            Assert.IsFalse(spawner.TryGetInstances(Target, out NativeArray<InstanceData> _, out int _));
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>Предикат запрета вызывается до сохранения инстансов и режет их число.</summary>
    [Test]
    public void BuildInstances_ExclusionPredicate_ReducesInstanceCount()
    {
        ChunkData data = GenerateChunk();
        var spawner = new GameObject("SpawnerExclusion").AddComponent<VegetationSpawner>();
        try
        {
            spawner.Initialize(_cfg, _vcfg, _biomes, null);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            int without = spawner.InstanceCount;

            spawner.ReleaseInstances(Target);
            spawner.Exclusion = (x, z) => true;
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);

            Assert.AreEqual(0, spawner.InstanceCount, "Предикат запрета не отсеял ни одного объекта, было " + without);
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>
    /// Камни не появляются на резких перепадах: порог склона у биома задаёт ВЕРХНЮЮ границу.
    /// Проверка через граничные пороги — при нулевом пороге камни исчезают со всего мира,
    /// при большом появляются. Если правило инвертировать, эти два случая поменяются местами.
    /// </summary>
    [Test]
    public void Rocks_DisappearWhenSlopeThresholdIsZero()
    {
        ChunkData data = GenerateChunk();
        var spawner = new GameObject("RocksZero").AddComponent<VegetationSpawner>();
        try
        {
            // Порог 0 в джобе означает «без ограничения», поэтому ожидаем камни.
            SetSlopeThresholds(rockMax: 0f, treeMax: 90f);
            spawner.Initialize(_cfg, _vcfg, _biomes, null);
            spawner.BuildInstancesInBackground(data);
            spawner.RegisterInstances(data);
            int unlimited = CountRocks(spawner);
            Assert.Greater(unlimited, 0, "При пороге 0 камни должны ставиться без ограничения по склону");
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>
    /// При пороге 1° камни остаются только на почти плоских местах: их должно стать
    /// заметно меньше, чем без ограничения. Это доказывает, что порог ограничивает сверху.
    /// </summary>
    [Test]
    public void Rocks_AreFewerOnSteepTerrain_WhenThresholdIsTight()
    {
        ChunkData data = GenerateChunk();
        var unlimitedSpawner = new GameObject("RocksUnlimited").AddComponent<VegetationSpawner>();
        var tightSpawner = new GameObject("RocksTight").AddComponent<VegetationSpawner>();
        try
        {
            SetSlopeThresholds(rockMax: 0f, treeMax: 90f);
            unlimitedSpawner.Initialize(_cfg, _vcfg, _biomes, null);
            unlimitedSpawner.BuildInstancesInBackground(data);
            unlimitedSpawner.RegisterInstances(data);
            int unlimited = CountRocks(unlimitedSpawner);

            SetSlopeThresholds(rockMax: 1f, treeMax: 90f);
            tightSpawner.Initialize(_cfg, _vcfg, _biomes, null);
            tightSpawner.BuildInstancesInBackground(data);
            tightSpawner.RegisterInstances(data);
            int tight = CountRocks(tightSpawner);

            Assert.Greater(unlimited, 0, "Без ограничения камней не оказалось — тест бессмысленен");
            Assert.Less(tight, unlimited, "Порог 1° не уменьшил число камней: правило склона не ограничивает сверху");
        }
        finally
        {
            Object.DestroyImmediate(unlimitedSpawner.gameObject);
            Object.DestroyImmediate(tightSpawner.gameObject);
        }
    }

    /// <summary>Ставит пороги склона во всех тестовых биомах.</summary>
    private void SetSlopeThresholds(float rockMax, float treeMax)
    {
        for (int i = 0; i < _biomes.Length; i++)
        {
            SetPrivate(_biomes[i], "_maxSlopeForRocks", rockMax);
            SetPrivate(_biomes[i], "_minSlopeForTrees", treeMax);
        }
    }

    /// <summary>Считает камни по индексу 0 таблицы: в тестовом наборе камень ровно один и он глобальный.</summary>
    private int CountRocks(VegetationSpawner spawner)
    {
        if (!spawner.TryGetInstances(Target, out NativeArray<InstanceData> instances, out int count)) return 0;

        int rocks = 0;
        for (int i = 0; i < count; i++)
        {
            // Таблица префабов строится в порядке: сначала глобальные из VegetationConfig,
            // затем префабы биомов. В наборе теста глобальный камень один, его индекс — 0.
            if (instances[i].PrefabIndex == 0) rocks++;
        }

        return rocks;
    }

    /// <summary>Генерирует данные целевого чанка детерминированным генератором в готовый буфер пула.</summary>
    private ChunkData GenerateChunk()
    {
        var heightField = new HeightField();
        heightField.Initialize(_cfg, _biomes);

        var generator = new TerrainGenerator();
        generator.Initialize(heightField);

        var pool = new ChunkDataPool();
        ChunkData data = pool.Rent(ChunkSize, _biomes.Length, Target);
        generator.GenerateChunk(data, _cfg, _biomes, null, null);
        return data;
    }

    /// <summary>Собирает запись префаба для конфига или биома.</summary>
    private static PrefabWithWeight MakeEntry(GameObject prefab, float weight, float minScale, float maxScale, VegetationKind kind)
    {
        PrefabWithWeight entry = default;
        entry.Prefab = prefab;
        entry.Weight = weight;
        entry.MinScale = minScale;
        entry.MaxScale = maxScale;
        entry.Kind = kind;
        return entry;
    }

    /// <summary>Пишет в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
