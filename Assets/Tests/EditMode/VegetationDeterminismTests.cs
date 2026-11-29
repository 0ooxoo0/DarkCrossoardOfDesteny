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
            first.BuildInstances(data);
            second.BuildInstances(data);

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
            spawner.BuildInstances(data);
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
            spawner.BuildInstances(data);
            int firstCount = spawner.InstanceCount;
            spawner.BuildInstances(data);

            Assert.AreEqual(firstCount, spawner.InstanceCount, "Повторная расстановка удвоила число инстансов");
            Assert.AreEqual(1, spawner.ChunkCount, "Повторная расстановка оставила лишние чанки");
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
            spawner.BuildInstances(data);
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
            spawner.BuildInstances(data);
            int without = spawner.InstanceCount;

            spawner.ReleaseInstances(Target);
            spawner.Exclusion = (x, z) => true;
            spawner.BuildInstances(data);

            Assert.AreEqual(0, spawner.InstanceCount, "Предикат запрета не отсеял ни одного объекта, было " + without);
        }
        finally
        {
            Object.DestroyImmediate(spawner.gameObject);
        }
    }

    /// <summary>Генерирует данные целевого чанка детерминированным генератором.</summary>
    private ChunkData GenerateChunk()
    {
        var heightField = new HeightField();
        heightField.Initialize(_cfg, _biomes);

        var generator = new TerrainGenerator();
        generator.Initialize(heightField);

        ChunkData data = generator.GenerateChunk(Target, _cfg, _biomes, null, null);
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
