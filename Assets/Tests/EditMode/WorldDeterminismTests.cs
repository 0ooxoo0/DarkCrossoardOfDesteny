using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Детерминизм генерации мира: один сид обязан давать побитово одинаковый результат,
/// а стыки чанков — совпадать по высоте без обращения к данным соседа.
/// </summary>
public class WorldDeterminismTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;

    private WorldConfig _cfg;
    private BiomeConfig[] _biomes;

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
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_cfg);
        for (int i = 0; i < _biomes.Length; i++) Object.DestroyImmediate(_biomes[i]);
    }

    /// <summary>Дважды сгенерированный чанк (5,7) при seed = 42 даёт побитово одинаковые высоты.</summary>
    [Test]
    public void GenerateChunk_Twice_ProducesIdenticalHeights()
    {
        TerrainGenerator generator = CreateGenerator();

        ChunkData first = Generate(generator, new ChunkCoord(5, 7));
        ChunkData second = Generate(generator, new ChunkCoord(5, 7));

        CollectionAssert.AreEqual(first.Heights, second.Heights, "Высоты чанка (5,7) разошлись между запусками");
        CollectionAssert.AreEqual(first.BiomeWeights, second.BiomeWeights, "Веса биомов чанка (5,7) разошлись между запусками");
    }

    /// <summary>Высота на кромке x = 64 чанка (0,0) совпадает с высотой на кромке x = 0 чанка (1,0).</summary>
    [Test]
    public void GenerateChunk_NeighbourChunks_ShareEdgeHeights()
    {
        TerrainGenerator generator = CreateGenerator();

        ChunkData left = Generate(generator, new ChunkCoord(0, 0));
        ChunkData right = Generate(generator, new ChunkCoord(1, 0));

        for (int z = 0; z <= ChunkSize; z++)
        {
            float leftEdge = left.Heights[ChunkData.Index(ChunkSize, ChunkSize, z)];
            float rightEdge = right.Heights[ChunkData.Index(ChunkSize, 0, z)];
            Assert.AreEqual(leftEdge, rightEdge, 0f, "Расхождение высот на стыке чанков в z = " + z);
        }
    }

    /// <summary>Кромки x = 0 и z = 0 не «дышат»: высота зависит только от мировых координат.</summary>
    [Test]
    public void GenerateChunk_OriginEdges_MatchDirectSampling()
    {
        TerrainGenerator generator = CreateGenerator();
        var heightField = new HeightField();
        heightField.Initialize(_cfg, _biomes);

        ChunkData data = Generate(generator, new ChunkCoord(0, 0));

        for (int i = 0; i <= ChunkSize; i += 8)
        {
            Assert.AreEqual(heightField.SampleHeight(i, 0f), data.Heights[ChunkData.Index(ChunkSize, i, 0)], 0f, "Кромка z = 0, x = " + i);
            Assert.AreEqual(heightField.SampleHeight(0f, i), data.Heights[ChunkData.Index(ChunkSize, 0, i)], 0f, "Кромка x = 0, z = " + i);
        }
    }

    /// <summary>Веса биомов нормализованы: сумма равна единице в каждой случайной точке.</summary>
    [Test]
    public void SampleBiomeWeights_AlwaysNormalized()
    {
        var heightField = new HeightField();
        heightField.Initialize(_cfg, _biomes);

        var noise = new NoiseWrapper();
        noise.Initialize(_cfg);

        var weights = new float[_biomes.Length];
        var rng = new Rng(12345u);
        for (int i = 0; i < 100; i++)
        {
            float x = rng.Range(-4000f, 4000f);
            float z = rng.Range(-4000f, 4000f);
            noise.SampleBiomeWeights(x, z, _biomes, weights);

            float sum = 0f;
            for (int b = 0; b < weights.Length; b++)
            {
                Assert.GreaterOrEqual(weights[b], 0f, "Отрицательный вес биома в точке " + x + "," + z);
                sum += weights[b];
            }

            Assert.AreEqual(1f, sum, 1e-4f, "Сумма весов биомов в точке " + x + "," + z);
        }
    }

    /// <summary>Отрицательные мировые координаты дают отрицательные координаты чанка.</summary>
    [Test]
    public void FromWorld_NegativeCoordinates_FloorToPreviousChunk()
    {
        Assert.AreEqual(new ChunkCoord(-1, -1), ChunkCoord.FromWorld(-0.5f, -0.5f, ChunkSize));
        Assert.AreEqual(new ChunkCoord(-1, -2), ChunkCoord.FromWorld(-0.5f, -64.5f, ChunkSize));
        Assert.AreEqual(new ChunkCoord(0, 0), ChunkCoord.FromWorld(0f, 0f, ChunkSize));
        Assert.AreEqual(new ChunkCoord(1, 1), ChunkCoord.FromWorld(64f, 64f, ChunkSize));
    }

    /// <summary>FloorDiv округляет вниз и на отрицательных числах, в отличие от целочисленного деления.</summary>
    [Test]
    public void FloorDiv_HandlesNegatives()
    {
        Assert.AreEqual(-1, Rng.FloorDiv(-1, 64));
        Assert.AreEqual(-1, Rng.FloorDiv(-64, 64));
        Assert.AreEqual(-2, Rng.FloorDiv(-65, 64));
        Assert.AreEqual(0, Rng.FloorDiv(0, 64));
        Assert.AreEqual(1, Rng.FloorDiv(64, 64));
    }

    /// <summary>Планировщик грузит ближние чанки первыми и выгружает всё за радиусом гистерезиса.</summary>
    [Test]
    public void Planner_SortsByDistanceAndUnloadsBeyondHysteresis()
    {
        var planner = new ChunkStreamingPlanner();
        var loaded = new HashSet<ChunkCoord> { new ChunkCoord(0, 0), new ChunkCoord(20, 20) };
        var toLoad = new List<ChunkCoord>();
        var toUnload = new List<ChunkCoord>();

        planner.Plan(new ChunkCoord(0, 0), 2, 4, loaded, toLoad, toUnload);

        Assert.IsNotEmpty(toLoad, "Планировщик не нашёл чанков на загрузку");
        Assert.IsFalse(toLoad.Contains(new ChunkCoord(0, 0)), "Планировщик повторно грузит уже загруженный чанк");
        CollectionAssert.Contains(toUnload, new ChunkCoord(20, 20), "Дальний чанк не выгружен");

        // Первым идёт сам центр: он ближе всех остальных кандидатов.
        int firstDistance = toLoad[0].X * toLoad[0].X + toLoad[0].Z * toLoad[0].Z;
        for (int i = 1; i < toLoad.Count; i++)
        {
            int distance = toLoad[i].X * toLoad[i].X + toLoad[i].Z * toLoad[i].Z;
            Assert.LessOrEqual(firstDistance, distance, "Порядок загрузки не отсортирован по дистанции");
        }
    }

    /// <summary>Создаёт генератор с корректно инициализированным HeightField.</summary>
    private TerrainGenerator CreateGenerator()
    {
        var heightField = new HeightField();
        heightField.Initialize(_cfg, _biomes);

        var generator = new TerrainGenerator();
        generator.Initialize(heightField);
        return generator;
    }

    /// <summary>Генерирует чанк в буфер из пула: генератор больше не владеет памятью ChunkData.</summary>
    private ChunkData Generate(TerrainGenerator generator, ChunkCoord coord)
    {
        var pool = new ChunkDataPool();
        ChunkData data = pool.Rent(ChunkSize, _biomes.Length, coord);
        generator.GenerateChunk(data, _cfg, _biomes, null, null);
        return data;
    }

    /// <summary>Пишет в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
