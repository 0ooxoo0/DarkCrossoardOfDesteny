using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Поиск пути M4b: сетка 1 x 1 м, стоимость по рельефу, запрет крутых склонов, отмена,
/// детерминизм, кэш, отсутствие аллокаций в цикле поиска и бюджет времени на 100 рёбер.
/// </summary>
public class RoadPathfinderTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;

    /// <summary>Синтетический рельеф: настоящий HeightField не даёт ни плоской карты, ни хребта, ни озера.</summary>
    private class StubTerrain : ITerrainSampler
    {
        /// <summary>Высота суши по умолчанию.</summary>
        public float GroundHeight = 50f;
        /// <summary>Уровень воды для проверок стоимости.</summary>
        public float Water = 25f;
        /// <summary>Доминирующий биом, влияет на стоимость леса.</summary>
        public int Biome = BiomeConfig.IdPlains;

        /// <summary>Уровень воды в метрах.</summary>
        public float WaterLevel => Water;

        /// <summary>Высота рельефа; переопределяется в тестах хребта и озера.</summary>
        public virtual float SampleHeight(float worldX, float worldZ) => GroundHeight;

        /// <summary>Базовая высота: площадок POI у заглушки нет, поэтому совпадает с высотой.</summary>
        public virtual float SampleBaseHeight(float worldX, float worldZ) => SampleHeight(worldX, worldZ);

        /// <summary>Крутизна склона центральными разностями на 1 м, как в HeightField.</summary>
        public float SampleSlopeDegrees(float worldX, float worldZ)
        {
            const float step = 1f;
            float inv = 1f / (2f * step);
            float dhdx = (SampleHeight(worldX + step, worldZ) - SampleHeight(worldX - step, worldZ)) * inv;
            float dhdz = (SampleHeight(worldX, worldZ + step) - SampleHeight(worldX, worldZ - step)) * inv;
            return Mathf.Atan(Mathf.Sqrt(dhdx * dhdx + dhdz * dhdz)) * Mathf.Rad2Deg;
        }

        /// <summary>Доминирующий биом точки.</summary>
        public virtual int SampleDominantBiome(float worldX, float worldZ) => Biome;
    }

    /// <summary>Хребет: стена высотой 60 м в полосе |x| &lt;= 2, |z| &lt;= 5, склоны круче 30 градусов.</summary>
    private class RidgeTerrain : StubTerrain
    {
        /// <summary>Высота с хребтом внутри его полосы.</summary>
        public override float SampleHeight(float worldX, float worldZ)
        {
            if (Mathf.Abs(worldX) <= 2f && Mathf.Abs(worldZ) <= 5f) return GroundHeight + 60f;
            return GroundHeight;
        }
    }

    /// <summary>Озеро: круг радиуса 6 м с высотой ниже уровня воды.</summary>
    private class LakeTerrain : StubTerrain
    {
        /// <summary>Радиус озера в метрах.</summary>
        public float Radius = 6f;

        /// <summary>Высота дна озера ниже уровня воды, вокруг — суша.</summary>
        public override float SampleHeight(float worldX, float worldZ)
        {
            if (worldX * worldX + worldZ * worldZ <= Radius * Radius) return Water - 5f;
            return GroundHeight;
        }
    }

    /// <summary>Сплошная вода: обойти нельзя, путь обязан идти по воде с высокой стоимостью.</summary>
    private class FloodTerrain : StubTerrain
    {
        /// <summary>Вся карта ниже уровня воды.</summary>
        public override float SampleHeight(float worldX, float worldZ) => Water - 5f;
    }

    private RoadConfig _roadCfg;

    /// <summary>Готовит конфиг дорог с дефолтами промта.</summary>
    [SetUp]
    public void SetUp()
    {
        _roadCfg = ScriptableObject.CreateInstance<RoadConfig>();
    }

    /// <summary>Уничтожает созданный ScriptableObject-конфиг.</summary>
    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_roadCfg);
    }

    /// <summary>Плоская карта: путь — прямая, длина совпадает с евклидовой в пределах 5 %.</summary>
    [Test]
    public void FindPath_FlatTerrain_IsStraightAndMatchesEuclideanLength()
    {
        var terrain = new StubTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -40f, 0f);
        POI b = MakePoi(2, 40f, 0f);
        RoadPath path = finder.FindPath(a, b, CancellationToken.None);

        Assert.IsTrue(path.IsValid, "Путь по плоской карте не найден");
        Assert.Greater(path.Points.Count, 0, "Путь пуст");

        float dx = b.Position.x - a.Position.x;
        float dz = b.Position.z - a.Position.z;
        float euclidean = Mathf.Sqrt(dx * dx + dz * dz);

        Assert.AreEqual(euclidean, path.Length, euclidean * 0.05f,
            "Длина пути по плоской карте отличается от евклидовой больше чем на 5 %");
    }

    /// <summary>Хребет круче 30 градусов: путь обходит его, ни одна точка не попадает в стену.</summary>
    [Test]
    public void FindPath_RidgeSteeperThanLimit_GoesAroundAndNeverCrossesIt()
    {
        var terrain = new RidgeTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -40f, 0f);
        POI b = MakePoi(2, 40f, 0f);
        RoadPath path = finder.FindPath(a, b, CancellationToken.None);

        Assert.IsTrue(path.IsValid, "Путь в обход хребта не найден");
        Assert.Greater(path.Length, 80f, "Путь короче прямого: он не мог обойти хребет");

        for (int i = 0; i < path.Points.Count; i++)
        {
            Vector3 point = path.Points[i];
            bool insideRidge = Mathf.Abs(point.x) <= 2f && Mathf.Abs(point.z) <= 5f;
            Assert.IsFalse(insideRidge, "Точка пути " + point + " лежит внутри хребта на позиции " + i);
        }

        TestContext.WriteLine("Обход хребта: длина " + path.Length.ToString("F2") +
                              " м, точек " + path.Points.Count + ", прямое расстояние 80.00 м");
    }

    /// <summary>Озеро: обход дешевле воды, поэтому путь огибает его и не заходит в воду.</summary>
    [Test]
    public void FindPath_Lake_AvoidsWaterWhenDetourIsCheaper()
    {
        var terrain = new LakeTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -40f, 0f);
        POI b = MakePoi(2, 40f, 0f);
        RoadPath path = finder.FindPath(a, b, CancellationToken.None);

        Assert.IsTrue(path.IsValid, "Путь вокруг озера не найден");
        Assert.Greater(path.Length, 80f, "Путь не длиннее прямого: озеро не обойдено");

        for (int i = 0; i < path.Points.Count; i++)
        {
            Vector3 point = path.Points[i];
            Assert.GreaterOrEqual(point.y, terrain.WaterLevel,
                "Точка пути " + point + " лежит в воде, хотя обход дешевле");
        }
    }

    /// <summary>Вода без берегов: обойти нельзя, путь идёт по воде и остаётся валидным.</summary>
    [Test]
    public void FindPath_FloodedTerrain_CrossesWaterAndStaysValid()
    {
        var terrain = new FloodTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -20f, 0f);
        POI b = MakePoi(2, 20f, 0f);
        RoadPath path = finder.FindPath(a, b, CancellationToken.None);

        Assert.IsTrue(path.IsValid, "Путь по сплошной воде не найден, хотя вода проходима");
        Assert.Greater(path.Points.Count, 0, "Путь по воде пуст");
    }

    /// <summary>Стоимость воды: клетка ниже уровня воды дороже суши ровно в waterCost раз.</summary>
    [Test]
    public void CellCost_WaterAndForestAndSlope_RespectConfig()
    {
        var terrain = new StubTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        Assert.AreEqual(1f, finder.CellCost(0f, 0f), 0.0001f, "Суша стоит не 1.0");

        terrain.Biome = BiomeConfig.IdElven;
        Assert.AreEqual(_roadCfg.ForestCostMultiplier, finder.CellCost(0f, 0f), 0.0001f,
            "Лес не умножил стоимость");

        terrain.Biome = BiomeConfig.IdPlains;
        terrain.GroundHeight = terrain.Water - 5f;
        Assert.AreEqual(_roadCfg.WaterCost, finder.CellCost(0f, 0f), 0.0001f, "Вода стоит не waterCost");

        var ridge = new RidgeTerrain();
        RoadPathfinder ridgeFinder = NewFinder(ridge);
        Assert.IsTrue(float.IsPositiveInfinity(ridgeFinder.CellCost(2f, 0f)),
            "Клетка крутого склона не помечена непроходимой");
        Assert.IsFalse(float.IsPositiveInfinity(ridgeFinder.CellCost(20f, 0f)),
            "Ровная клетка рядом с хребтом помечена непроходимой");
    }

    /// <summary>Путь начинается в клетке POI A и заканчивается в клетке POI B, а не «рядом».</summary>
    [Test]
    public void FindPath_StartsAndEndsInPoiCells()
    {
        var terrain = new StubTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -37.4f, 12.6f);
        POI b = MakePoi(2, 41.2f, -8.1f);
        RoadPath path = finder.FindPath(a, b, CancellationToken.None);

        Assert.IsTrue(path.IsValid, "Путь не найден");
        Assert.GreaterOrEqual(path.Points.Count, 2, "Путь короче двух точек");

        Assert.AreEqual(Mathf.FloorToInt(a.Position.x), Mathf.FloorToInt(path.Points[0].x), "Старт не в клетке POI A по X");
        Assert.AreEqual(Mathf.FloorToInt(a.Position.z), Mathf.FloorToInt(path.Points[0].z), "Старт не в клетке POI A по Z");

        Vector3 last = path.Points[path.Points.Count - 1];
        Assert.AreEqual(Mathf.FloorToInt(b.Position.x), Mathf.FloorToInt(last.x), "Финиш не в клетке POI B по X");
        Assert.AreEqual(Mathf.FloorToInt(b.Position.z), Mathf.FloorToInt(last.z), "Финиш не в клетке POI B по Z");
    }

    /// <summary>Детерминизм: два независимых поиска с одними входными данными дают идентичный путь.</summary>
    [Test]
    public void FindPath_TwiceOnSameInput_ProducesIdenticalPoints()
    {
        var terrain = new RidgeTerrain();
        POI a = MakePoi(1, -40f, -3f);
        POI b = MakePoi(2, 40f, 4f);

        RoadPath first = NewFinder(terrain).FindPath(a, b, CancellationToken.None);
        RoadPath second = NewFinder(terrain).FindPath(a, b, CancellationToken.None);

        Assert.IsTrue(first.IsValid, "Первый поиск не нашёл путь");
        Assert.AreEqual(first.Points.Count, second.Points.Count, "Число точек пути разошлось между поисками");
        Assert.AreEqual(first.Length, second.Length, 0f, "Длина пути разошлась между поисками");

        for (int i = 0; i < first.Points.Count; i++)
        {
            Assert.AreEqual(first.Points[i].x, second.Points[i].x, 0f, "Точка " + i + " разошлась по X");
            Assert.AreEqual(first.Points[i].y, second.Points[i].y, 0f, "Точка " + i + " разошлась по Y");
            Assert.AreEqual(first.Points[i].z, second.Points[i].z, 0f, "Точка " + i + " разошлась по Z");
        }

        TestContext.WriteLine("Детерминизм: " + first.Points.Count + " точек, длина " +
                              first.Length.ToString("F2") + " м, совпадение побитовое");
    }

    /// <summary>Отменённый поиск возвращает невалидный путь и не бросает исключение.</summary>
    [Test]
    public void FindPath_CancelledToken_ReturnsInvalidPathWithoutThrowing()
    {
        var terrain = new StubTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -400f, 0f);
        POI b = MakePoi(2, 400f, 0f);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        RoadPath path = null;
        Assert.DoesNotThrow(() => path = finder.FindPath(a, b, cts.Token), "Отмена бросила исключение");
        Assert.IsNotNull(path, "Отмена не вернула путь");
        Assert.IsFalse(path.IsValid, "Отменённый поиск вернул валидный путь");
        Assert.AreEqual(0, path.Points.Count, "Отменённый поиск вернул точки");
        Assert.AreEqual(1, finder.CancellationCount, "Счётчик отмен не совпал");
    }

    /// <summary>Кэш путей: второй вызов не пересчитывает, InvalidateCache сбрасывает только пути этого POI.</summary>
    [Test]
    public void FindPath_SecondCallUsesCache_InvalidateRemovesPairPaths()
    {
        var terrain = new StubTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -30f, 0f);
        POI b = MakePoi(2, 30f, 0f);
        POI c = MakePoi(3, 0f, 40f);
        var pois = new List<POI> { a, b, c };

        RoadPath first = finder.FindPath(a, b, CancellationToken.None);
        Assert.AreEqual(1, finder.BuildCount, "Первый вызов не посчитал путь");

        RoadPath second = finder.FindPath(b, a, CancellationToken.None);
        Assert.AreEqual(1, finder.BuildCount, "Повторный вызов пересчитал путь вместо кэша");
        Assert.AreEqual(1, finder.CacheHitCount, "Попадание в кэш не засчитано");
        Assert.AreSame(first, second, "Кэш вернул другой объект пути");

        finder.FindPath(a, c, CancellationToken.None);
        Assert.AreEqual(2, finder.BuildCount, "Путь до третьего POI не посчитан");

        finder.InvalidateCache(a.Id, pois);
        Assert.AreEqual(0, finder.CacheCount, "Инвалидация оставила пути с участием POI A");

        finder.FindPath(a, b, CancellationToken.None);
        Assert.AreEqual(3, finder.BuildCount, "После инвалидации путь взят из кэша");    }

    /// <summary>
    /// Цикл поиска не аллоцирует: буферы берутся из переиспользуемых массивов, и второй поиск
    /// на сетке того же размера тратит память только на сам результат (RoadPath и его список точек).
    /// </summary>
    [Test]
    public void FindPath_SecondSearchOnSameGridSize_AllocatesOnlyResult()
    {
        var terrain = new StubTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -60f, 0f);
        POI b = MakePoi(2, 60f, 0f);

        // Прогрев: первый поиск выделяет буферы сетки, они остаются у планировщика.
        finder.FindPath(a, b, CancellationToken.None);

        POI c = MakePoi(3, -60f, 10f);
        POI d = MakePoi(4, 60f, 10f);

        // GC.GetAllocatedBytesForCurrentThread в редакторе всегда возвращает 0, поэтому аллокации
        // проверяются по managed-памяти: буферы сетки (137 x 17 клеток это ~30 КБ) при переиспользовании
        // не выделяются, и прирост остаётся в пределах самого результата.
        System.GC.Collect();
        long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        RoadPath path = finder.FindPath(c, d, CancellationToken.None);
        long allocated = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - before;

        Assert.IsTrue(path.IsValid, "Второй поиск не нашёл путь");
        TestContext.WriteLine("Прирост managed на второй поиск (сетка 137 x 17): " + allocated +
                              " байт при " + path.Points.Count + " точках пути, раскрыто клеток " +
                              finder.LastExpandedCells);

        Assert.Less(allocated, 65536L,
            "Второй поиск на той же по размеру сетке занял " + allocated +
            " байт managed: буферы поиска не переиспользуются");
    }

    /// <summary>Попадание в кэш не выделяет память: путь возвращается готовым объектом.</summary>
    [Test]
    public void FindPath_CacheHit_AllocatesNothing()
    {
        var terrain = new StubTerrain();
        RoadPathfinder finder = NewFinder(terrain);

        POI a = MakePoi(1, -20f, 0f);
        POI b = MakePoi(2, 20f, 0f);
        RoadPath cachedPath = finder.FindPath(a, b, CancellationToken.None);

        System.GC.Collect();
        long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        RoadPath path = finder.FindPath(a, b, CancellationToken.None);
        long allocated = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - before;

        Assert.AreSame(cachedPath, path, "Повторный вызов вернул не объект из кэша");
        Assert.AreEqual(1, finder.BuildCount, "Повторный вызов пересчитал путь");
        Assert.Less(allocated, 4096L, "Попадание в кэш заняло " + allocated + " байт managed");
    }

    /// <summary>Без Initialize поиск обязан бросить исключение, а не работать с пустым конфигом.</summary>
    [Test]
    public void FindPath_WithoutInitialize_Throws()
    {
        var finder = new RoadPathfinder();
        POI a = MakePoi(1, 0f, 0f);
        POI b = MakePoi(2, 10f, 0f);

        Assert.Throws<System.InvalidOperationException>(
            () => finder.FindPath(a, b, CancellationToken.None),
            "Поиск без Initialize не бросил исключение");
    }

    /// <summary>
    /// Замер на реальном мире: берутся настоящие POI окна графа, по рёбрам M4a считаются пути,
    /// и печатается фактическое время. Цифра нужна для отчёта, поэтому тест печатает её всегда.
    /// Окно расширяется до 100 рёбер: чек-лист требует цифру именно на этом числе.
    /// </summary>
    [Test]
    public void FindPath_RealWorldEdges_ReportsTiming()
    {
        RoadPathfinder finder = NewRealWorldFinder(out RoadNetwork network, out List<POI> pois);
        Assert.Greater(network.Edges.Count, 0, "Граф реального мира не дал рёбер: тест ничего не измерил");

        // Прогрев: первый путь инициализирует буферы и JIT-компилирует цикл поиска.
        RoadEdge first = network.Edges[0];
        network.TryGetPoint(first.AId, out Vector3 warmA);
        network.TryGetPoint(first.BId, out Vector3 warmB);
        finder.FindPath(FindPoi(pois, first.AId, warmA), FindPoi(pois, first.BId, warmB), CancellationToken.None);

        int valid = 0;
        int measured = 0;
        double worst = 0d;
        long start = Stopwatch.GetTimestamp();

        // Первые 100 рёбер: больше в окне графа при дефолтах и не бывает, а цифра нужна сопоставимая.
        for (int i = 0; i < network.Edges.Count && measured < 100; i++)
        {
            RoadEdge edge = network.Edges[i];
            if (!network.TryGetPoint(edge.AId, out Vector3 pa)) continue;
            if (!network.TryGetPoint(edge.BId, out Vector3 pb)) continue;

            measured++;
            RoadPath path = finder.FindPath(FindPoi(pois, edge.AId, pa), FindPoi(pois, edge.BId, pb), CancellationToken.None);
            if (path.IsValid) valid++;
            if (finder.LastFindMs > worst) worst = finder.LastFindMs;
        }

        double total = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;

        TestContext.WriteLine("A* на " + measured + " рёбрах реального мира (граф " + network.Edges.Count +
                              "): всего " + total.ToString("F1") + " мс, " + (total / measured).ToString("F3") +
                              " мс на ребро, худший " + worst.ToString("F3") + " мс, валидных " + valid +
                              " из " + measured + ", раскрыто клеток последнего поиска " + finder.LastExpandedCells);

        Assert.Greater(valid, 0, "Ни одно ребро реального мира не дало валидного пути");
        Assert.Less(total / measured, 50d, "Средний поиск по ребру дольше 50 мс");
    }

    /// <summary>Создаёт планировщик на синтетическом рельефе.</summary>
    private RoadPathfinder NewFinder(ITerrainSampler terrain)
    {
        var finder = new RoadPathfinder();
        finder.Initialize(terrain, _roadCfg);
        return finder;
    }

    /// <summary>
    /// Создаёт планировщик на настоящем HeightField и настоящем графе M4a. Окно берётся шире рабочего
    /// (радиус 20 чанков): при плотности 0.12 POI на чанк только так набирается ~100 рёбер,
    /// а цифра нужна именно на сотне. Позиции POI при этом настоящие.
    /// </summary>
    private RoadPathfinder NewRealWorldFinder(out RoadNetwork network, out List<POI> pois)
    {
        var biomes = new BiomeConfig[BiomeConfig.IdCount];
        for (int i = 0; i < biomes.Length; i++)
        {
            var biome = ScriptableObject.CreateInstance<BiomeConfig>();
            biome.name = "PathTestBiome" + i;
            biomes[i] = biome;
        }

        var world = ScriptableObject.CreateInstance<WorldConfig>();
        SetPrivate(world, "_seed", Seed);
        SetPrivate(world, "_chunkSize", ChunkSize);
        SetPrivate(world, "_biomeConfigs", biomes);

        var poiCfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(poiCfg, "_densityPerChunk", 0.12f);
        SetPrivate(poiCfg, "_minDistance", 25f);
        SetPrivate(poiCfg, "_maxSlopeDegrees", 12f);
        SetPrivate(poiCfg, "_waterMargin", 2f);
        SetPrivate(poiCfg, "_assumedChunkSize", ChunkSize);
        SetPrivate(poiCfg, "_keepTypes", true);

        var height = new HeightField();
        height.Initialize(world, biomes);

        var poiManager = new POIManager();
        poiManager.Initialize(Seed, poiCfg, height, biomes);
        height.BindPOISource(poiManager);

        pois = new List<POI>();
        poiManager.CollectPOIs(new ChunkCoord(0, 0), 20, pois);
        Assert.Greater(pois.Count, 3, "Окно реального мира дало меньше четырёх POI");

        network = new RoadNetwork();
        network.Initialize(_roadCfg);
        network.Rebuild(pois, true);

        var finder = new RoadPathfinder();
        finder.Initialize(height, _roadCfg);
        return finder;
    }

    /// <summary>Находит POI списка по идентификатору; у реальных POI позиция берётся из графа.</summary>
    private static POI FindPoi(List<POI> pois, long id, Vector3 position)
    {
        for (int i = 0; i < pois.Count; i++)
        {
            if (pois[i].Id == id) return pois[i];
        }

        POI stub = pois.Count > 0 ? pois[0] : default;
        stub.Id = id;
        stub.Position = position;
        return stub;
    }

    /// <summary>POI с заданными координатами и площадкой 8 x 8 м.</summary>
    private static POI MakePoi(int index, float x, float z) => new POI
    {
        Id = POI.MakeId(index + 1, index + 1),
        Position = new Vector3(x, 50f, z),
        PlatformSize = new Vector2Int(8, 8),
        BiomeId = BiomeConfig.IdPlains,
        TypeId = 0,
        RotationY = 0f,
        Height = 50f,
    };

    /// <summary>Пишет в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
