using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// M9: объект стоит на высоте рельефа, а не на физике. Высота берётся только из
/// <see cref="HeightField"/> (§4.5), сглаживается только по Y и не двигает объект вбок.
/// </summary>
public class GroundWalkerTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;

    private WorldConfig _cfg;
    private BiomeConfig[] _biomes;
    private HeightField _height;
    private GameObject _bootstrapObject;
    private WorldBootstrap _bootstrap;
    private GameObject _walkerObject;
    private GroundWalker _walker;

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

        _height = new HeightField();
        _height.Initialize(_cfg, _biomes);

        // Подставной мир: GroundWalker берёт высоту у HeightField, и только у него.
        // Объект выключен: Awake настоящего WorldBootstrap без конфигов пишет ошибку в консоль,
        // а полю HeightField это не нужно.
        _bootstrapObject = new GameObject("WorldBootstrap");
        _bootstrapObject.SetActive(false);
        _bootstrap = _bootstrapObject.AddComponent<WorldBootstrap>();
        SetPrivate(_bootstrap, "_heightField", _height);

        _walkerObject = new GameObject("Walker");
        _walker = _walkerObject.AddComponent<GroundWalker>();
        SetPrivate(_walker, "_bootstrap", _bootstrap);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_walkerObject);
        Object.DestroyImmediate(_bootstrapObject);
        Object.DestroyImmediate(_cfg);
        for (int i = 0; i < _biomes.Length; i++) Object.DestroyImmediate(_biomes[i]);
    }

    /// <summary>Высота приходит из HeightField: SampleHeight(x, z), а не из коллайдера или рейкаста.</summary>
    [Test]
    public void SampleHeight_IsTheOnlySourceOfHeight()
    {
        Assert.IsTrue(_walker.IsInitialized, "Walker не увидел HeightField подставного мира");

        SetPrivate(_walker, "_heightLerp", 0f);
        var point = new Vector3(123.5f, -500f, -87.25f);
        _walkerObject.transform.position = point;

        _walker.Step(1f);

        float expected = _height.SampleHeight(point.x, point.z);
        Assert.AreEqual(expected, _walkerObject.transform.position.y, 1e-4f, "Y не совпал с HeightField.SampleHeight");
    }

    /// <summary>Шаг ставит объект ровно на высоту рельефа плюс смещение, с точностью 1e-4.</summary>
    [Test]
    public void GroundWalker_KeepsObjectOnTerrainHeight()
    {
        SetPrivate(_walker, "_heightLerp", 0f);
        SetPrivate(_walker, "_groundOffset", 1.25f);

        var point = new Vector3(-256f, 0f, 320f);
        _walkerObject.transform.position = point;
        _walker.Step(0.02f);

        float expected = _height.SampleHeight(point.x, point.z) + 1.25f;
        Assert.AreEqual(expected, _walkerObject.transform.position.y, 1e-4f, "Y не встал на высоту рельефа со смещением");
    }

    /// <summary>Сглаживание идёт только по Y: X и Z после шага не меняются.</summary>
    [Test]
    public void GroundWalker_DoesNotChangeXZ()
    {
        SetPrivate(_walker, "_heightLerp", 18f);
        SetPrivate(_walker, "_groundOffset", 0f);

        var point = new Vector3(64.5f, 40f, 128.25f);
        _walkerObject.transform.position = point;

        for (int i = 0; i < 30; i++) _walker.Step(0.016f);

        Vector3 after = _walkerObject.transform.position;
        Assert.AreEqual(point.x, after.x, 0f, "X уехал: сглаживание затронуло горизонталь");
        Assert.AreEqual(point.z, after.z, 0f, "Z уехал: сглаживание затронуло горизонталь");
    }

    /// <summary>При скачке высоты Y растёт монотонно и не перелетает цель.</summary>
    [Test]
    public void GroundWalker_HeightLerpIsMonotonic()
    {
        SetPrivate(_walker, "_heightLerp", 18f);
        SetPrivate(_walker, "_groundOffset", 0f);

        var point = new Vector3(200f, 0f, -400f);
        _walkerObject.transform.position = new Vector3(point.x, -1000f, point.z);

        float target = _height.SampleHeight(point.x, point.z);
        Assert.Greater(target, -1000f, "Точка замера ниже старта: монотонность не проверить");

        float previous = _walkerObject.transform.position.y;
        for (int i = 0; i < 120; i++)
        {
            _walker.Step(0.016f);
            float current = _walkerObject.transform.position.y;
            Assert.GreaterOrEqual(current, previous, "Y уменьшился на подъёме, шаг " + i);
            Assert.LessOrEqual(current, target, "Y перелетел цель на шаге " + i);
            previous = current;
        }

        Assert.AreEqual(target, previous, 1e-3f, "Y не догнал высоту рельефа за 120 шагов");
    }

    /// <summary>Без источника высоты компонент молчит: не бросает и не двигает объект.</summary>
    [Test]
    public void GroundWalker_NotInitialized_DoesNothing()
    {
        Object.DestroyImmediate(_bootstrapObject);
        _bootstrapObject = null;

        Assert.IsFalse(_walker.IsInitialized, "Пустой bootstrap отчитался о готовности");

        var point = new Vector3(10f, 55f, 20f);
        _walkerObject.transform.position = point;

        Assert.DoesNotThrow(() => _walker.Step(0.016f), "Шаг без источника высоты бросил исключение");
        Assert.AreEqual(point, _walkerObject.transform.position, "Объект сдвинулся без источника высоты");
    }

    /// <summary>Пишет в приватное [SerializeField]-поле, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
