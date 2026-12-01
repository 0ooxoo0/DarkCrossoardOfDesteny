using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Веса биомов: нормализация, непрерывность переходов и правила высоты (горы, болото).
/// «Отсутствие резких границ» проверяется как ограничение скачка веса на шаге 1 м: разрывная
/// функция дала бы на этом шаге скачок в полную величину веса, непрерывная — только наклон × шаг.
/// </summary>
public class BiomeWeightsTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;

    /// <summary>Шаг вдоль трансекты в метрах: 1 м — размер клетки мира.</summary>
    private const float Step = 1f;

    /// <summary>Предел скачка веса на 1 м. Круче этого предела может быть только разрыв: максимум
    /// наклона даёт smoothstep болотной полосы (1.5 / 6 м = 0.25 на метр) на склоне 45°.</summary>
    private const float MaxJumpPerMeter = 0.35f;

    /// <summary>Расстояние между трансектами: граница биома — кривая во всю карту, её пересекает любая сетка.</summary>
    private const float TransectSpacing = 32f;

    /// <summary>Половина стороны проверяемой площади в метрах.</summary>
    private const float HalfExtent = 512f;

    private WorldConfig _cfg;
    private BiomeConfig[] _biomes;
    private NoiseWrapper _noise;

    [SetUp]
    public void SetUp()
    {
        _biomes = new BiomeConfig[BiomeConfig.IdCount];
        for (int i = 0; i < _biomes.Length; i++)
        {
            var biome = ScriptableObject.CreateInstance<BiomeConfig>();
            biome.name = "TestBiome" + i;
            SetPrivate(biome, "_id", i);
            _biomes[i] = biome;
        }

        _cfg = ScriptableObject.CreateInstance<WorldConfig>();
        SetPrivate(_cfg, "_seed", Seed);
        SetPrivate(_cfg, "_chunkSize", ChunkSize);
        SetPrivate(_cfg, "_biomeConfigs", _biomes);

        _noise = new NoiseWrapper();
        _noise.Initialize(_cfg);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_cfg);
        for (int i = 0; i < _biomes.Length; i++) Object.DestroyImmediate(_biomes[i]);
    }

    /// <summary>Сумма весов равна единице, ни один вес не отрицателен — на всей проверяемой площади.</summary>
    [Test]
    public void SampleBiomeWeights_AlwaysNormalizedAndNonNegative()
    {
        var weights = new float[_biomes.Length];
        const float gridStep = 8f;

        for (float z = -HalfExtent; z <= HalfExtent; z += gridStep)
        {
            for (float x = -HalfExtent; x <= HalfExtent; x += gridStep)
            {
                _noise.SampleBiomeWeights(x, z, _biomes, weights);

                float sum = 0f;
                for (int b = 0; b < weights.Length; b++)
                {
                    Assert.GreaterOrEqual(weights[b], 0f, "Отрицательный вес биома в точке " + x + "," + z);
                    sum += weights[b];
                }

                Assert.AreEqual(1f, sum, 1e-3f, "Сумма весов в точке " + x + "," + z);
            }
        }
    }

    /// <summary>
    /// Веса непрерывны: на шаге 1 м ни один биом не перескакивает больше чем на MaxJumpPerMeter.
    /// Проверяются трансекты по X через каждые 32 м по Z — разрывная граница пересекла бы их все.
    /// </summary>
    [Test]
    public void SampleBiomeWeights_NoSharpBoundaryBetweenNeighbourMeters()
    {
        var left = new float[_biomes.Length];
        var right = new float[_biomes.Length];

        for (float z = -HalfExtent; z <= HalfExtent; z += TransectSpacing)
        {
            for (float x = -HalfExtent; x < HalfExtent; x += Step)
            {
                _noise.SampleBiomeWeights(x, z, _biomes, left);
                _noise.SampleBiomeWeights(x + Step, z, _biomes, right);

                for (int b = 0; b < left.Length; b++)
                {
                    float jump = Mathf.Abs(right[b] - left[b]);
                    Assert.LessOrEqual(jump, MaxJumpPerMeter,
                        "Резкая граница биома " + b + " между " + x + " и " + (x + Step) + " при z = " + z);
                }
            }
        }
    }

    /// <summary>Один биом в списке получает вес 1: защита от нулевой суммы работает.</summary>
    [Test]
    public void SampleBiomeWeights_SingleBiome_GetsFullWeight()
    {
        var weights = new float[1];
        _noise.SampleBiomeWeights(120f, 120f, new BiomeConfig[1], weights);
        Assert.AreEqual(1f, weights[0], 1e-4f, "Единственный биом получил вес не 1");
    }

    /// <summary>Пустой список биомов не роняет сэмпл: возвращается пустой буфер.</summary>
    [Test]
    public void SampleBiomeWeights_EmptyBiomeList_DoesNotThrow()
    {
        var weights = new float[0];
        Assert.DoesNotThrow(() => _noise.SampleBiomeWeights(10f, 10f, new BiomeConfig[0], weights));
    }

    /// <summary>Веса зависят только от индекса биома в массиве, а не от содержимого конфигов.</summary>
    [Test]
    public void SampleBiomeWeights_IsIndependentOfBiomeConfigContent()
    {
        var withConfigs = new float[_biomes.Length];
        var withNulls = new float[_biomes.Length];

        _noise.SampleBiomeWeights(200f, 200f, _biomes, withConfigs);
        _noise.SampleBiomeWeights(200f, 200f, new BiomeConfig[_biomes.Length], withNulls);

        for (int b = 0; b < withConfigs.Length; b++)
        {
            Assert.AreEqual(withConfigs[b], withNulls[b], 0f,
                "Вес биома " + b + " зависит от содержимого BiomeConfig, а не только от индекса");
        }
    }

    /// <summary>Выше порога гор биом Mountains выдавливает климат: его вес близок к единице.</summary>
    [Test]
    public void SampleBiomeWeights_AboveMountainThreshold_MountainsDominate()
    {
        var weights = new float[_biomes.Length];

        // Порог гор плюс полная рампа (30 м — константа NoiseWrapper.MountainRampHeight):
        // на этой высоте горная маска максимальна, климат и болото выдавлены полностью.
        _noise.SampleBiomeWeights(_cfg.MountainHeightThreshold + 30f, 640f, -640f, _biomes, weights);

        Assert.Greater(weights[BiomeConfig.IdMountains], 0.9f, "Выше порога гор биом Mountains не доминирует");
    }

    /// <summary>Болото появляется у воды и сходит на нет за полосой SwampBand.</summary>
    [Test]
    public void SampleBiomeWeights_SwampBand_RisesAtWaterAndFadesAwayFromIt()
    {
        var atWater = new float[_biomes.Length];
        var aboveBand = new float[_biomes.Length];

        _noise.SampleBiomeWeights(_cfg.WaterLevel, 300f, -300f, _biomes, atWater);
        _noise.SampleBiomeWeights(_cfg.WaterLevel + _cfg.SwampBand * 3f, 300f, -300f, _biomes, aboveBand);

        Assert.Greater(atWater[BiomeConfig.IdSwamp], 0f, "У воды нет болота");
        Assert.AreEqual(0f, aboveBand[BiomeConfig.IdSwamp], 1e-4f, "Болото не сошло на нет за полосой SwampBand");
    }

    /// <summary>Повторный сэмпл в той же точке даёт побитово те же веса: генерация детерминирована.</summary>
    [Test]
    public void SampleBiomeWeights_Twice_ProducesIdenticalWeights()
    {
        var first = new float[_biomes.Length];
        var second = new float[_biomes.Length];

        _noise.SampleBiomeWeights(-301.5f, 77.25f, _biomes, first);
        _noise.SampleBiomeWeights(-301.5f, 77.25f, _biomes, second);

        for (int b = 0; b < first.Length; b++)
        {
            Assert.AreEqual(first[b], second[b], 0f, "Вес биома " + b + " не воспроизвёлся побитово");
        }
    }

    /// <summary>Перегрузка с готовой высотой даёт тот же результат, что и сэмпл по координатам.</summary>
    [Test]
    public void SampleBiomeWeights_WithKnownHeight_MatchesFullSample()
    {
        var full = new float[_biomes.Length];
        var withHeight = new float[_biomes.Length];

        _noise.SampleBiomeWeights(321.5f, -123.25f, _biomes, full);
        float height = _noise.SampleBaseHeight(321.5f, -123.25f);
        _noise.SampleBiomeWeights(height, 321.5f, -123.25f, _biomes, withHeight);

        for (int b = 0; b < full.Length; b++)
        {
            Assert.AreEqual(full[b], withHeight[b], 0f, "Перегрузка с высотой дала другой вес биома " + b);
        }
    }

    /// <summary>Пишет значение в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
