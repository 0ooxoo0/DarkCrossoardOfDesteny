using System.Collections.Generic;
using System.Diagnostics;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Граф дорог M4a: триангуляция Delaunay, MST Краскала, дополнительные рёбра,
/// дедупликация, детерминизм и бюджет времени пересчёта.
/// </summary>
public class RoadNetworkTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;

    private WorldConfig _cfg;
    private BiomeConfig[] _biomes;
    private POIConfig _poiCfg;
    private HeightField _height;
    private POIManager _poi;
    private RoadConfig _roadCfg;

    /// <summary>Готовит конфиги мира, POI и дорог для одного теста.</summary>
    [SetUp]
    public void SetUp()
    {
        _biomes = new BiomeConfig[BiomeConfig.IdCount];
        for (int i = 0; i < _biomes.Length; i++)
        {
            var biome = ScriptableObject.CreateInstance<BiomeConfig>();
            biome.name = "RoadTestBiome" + i;
            _biomes[i] = biome;
        }

        _cfg = ScriptableObject.CreateInstance<WorldConfig>();
        SetPrivate(_cfg, "_seed", Seed);
        SetPrivate(_cfg, "_chunkSize", ChunkSize);
        SetPrivate(_cfg, "_biomeConfigs", _biomes);

        _poiCfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(_poiCfg, "_densityPerChunk", 0.12f);
        SetPrivate(_poiCfg, "_minDistance", 25f);
        SetPrivate(_poiCfg, "_maxSlopeDegrees", 12f);
        SetPrivate(_poiCfg, "_waterMargin", 2f);
        SetPrivate(_poiCfg, "_assumedChunkSize", ChunkSize);
        SetPrivate(_poiCfg, "_keepTypes", true);

        _height = new HeightField();
        _height.Initialize(_cfg, _biomes);

        _poi = new POIManager();
        _poi.Initialize(Seed, _poiCfg, _height, _biomes);
        _height.BindPOISource(_poi);

        _roadCfg = ScriptableObject.CreateInstance<RoadConfig>();
    }

    /// <summary>Уничтожает созданные ScriptableObject-конфиги.</summary>
    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_roadCfg);
        Object.DestroyImmediate(_poiCfg);
        Object.DestroyImmediate(_cfg);
        for (int i = 0; i < _biomes.Length; i++) Object.DestroyImmediate(_biomes[i]);
    }

    /// <summary>Меньше трёх POI — пустой граф без исключений; Delaunator на таком входе падает.</summary>
    [Test]
    public void Rebuild_FewerThanThreePois_ProducesEmptyGraphWithoutThrowing()
    {
        var network = NewNetwork();
        var pois = new List<POI>();

        Assert.DoesNotThrow(() => network.Rebuild(pois, true), "Пересчёт на пустом списке бросил исключение");
        Assert.AreEqual(0, network.Edges.Count, "Пустой список дал рёбра");

        pois.Add(MakePoi(0, 0f, 0f));
        Assert.DoesNotThrow(() => network.Rebuild(pois, true), "Пересчёт на одном POI бросил исключение");
        Assert.AreEqual(0, network.Edges.Count, "Один POI дал рёбра");

        pois.Add(MakePoi(1, 40f, 0f));
        Assert.DoesNotThrow(() => network.Rebuild(pois, true), "Пересчёт на двух POI бросил исключение");
        Assert.AreEqual(0, network.Edges.Count, "Два POI дали рёбра");
    }

    /// <summary>Все POI на одной прямой: триангуляции не существует, граф остаётся пустым.</summary>
    [Test]
    public void Rebuild_CollinearPois_ProducesEmptyGraphWithoutThrowing()
    {
        var network = NewNetwork();
        var pois = new List<POI>();
        for (int i = 0; i < 5; i++) pois.Add(MakePoi(i, i * 30f, 0f));

        Assert.DoesNotThrow(() => network.Rebuild(pois, true), "Пересчёт на коллинеарных POI бросил исключение");
        Assert.AreEqual(0, network.Edges.Count, "Коллинеарные POI дали рёбра");
    }

    /// <summary>После пересчёта в графе нет двух рёбер с одинаковой парой (min, max) идентификаторов.</summary>
    [Test]
    public void Rebuild_EdgesAreUnique_NoDuplicatedPairs()
    {
        var network = NewNetwork();
        network.Rebuild(MakeGridPois(10, 10, 30f), true);
        Assert.Greater(network.Edges.Count, 0, "Сетка POI не дала ни одного ребра: тест ничего не проверил");

        var seen = new HashSet<(long, long)>();
        for (int i = 0; i < network.Edges.Count; i++)
        {
            RoadEdge edge = network.Edges[i];
            long min = edge.AId < edge.BId ? edge.AId : edge.BId;
            long max = edge.AId < edge.BId ? edge.BId : edge.AId;

            Assert.AreNotEqual(min, max, "Ребро " + edge + " соединяет POI сам с собой");
            Assert.IsTrue(seen.Add((min, max)), "Ребро (" + min + ", " + max + ") встречается в графе дважды");
        }
    }

    /// <summary>Повтор id в списке не создаёт вырожденной триангуляции и не дублирует точки графа.</summary>
    [Test]
    public void Rebuild_DuplicatePoiIds_AreIgnored()
    {
        var network = NewNetwork();
        List<POI> pois = MakeGridPois(4, 4, 30f);

        // Тот же POI, положенный в список дважды: набор POI приходит от вызывающего.
        pois.Add(pois[0]);
        pois.Add(pois[1]);
        network.Rebuild(pois, true);

        Assert.AreEqual(16, network.PointCount, "Дубли POI попали в граф как отдельные точки");
        Assert.Greater(network.Edges.Count, 0, "Граф с дублями остался пустым");
    }

    /// <summary>Ребро и его развёрнутый вид — одно и то же ребро: Equals и хеш не зависят от порядка концов.</summary>
    [Test]
    public void RoadEdge_EqualsAndHash_IgnoreEndOrder()
    {
        var forward = new RoadEdge { AId = 7, BId = 3, Length = 12f, InMST = true };
        var backward = new RoadEdge { AId = 3, BId = 7, Length = 99f, InMST = false };

        Assert.IsTrue(forward.Equals(backward), "Развёрнутые рёбра не равны");
        Assert.AreEqual(forward.GetHashCode(), backward.GetHashCode(), "Хеш развёрнутых рёбер разошёлся");

        var set = new HashSet<RoadEdge> { forward };
        Assert.IsFalse(set.Add(backward), "Множество приняло развёрнутое ребро как новое");
    }

    /// <summary>Два пересчёта одного набора POI дают идентичный список рёбер: id, длины и флаг MST.</summary>
    [Test]
    public void Rebuild_Twice_ProducesIdenticalEdges()
    {
        List<POI> pois = MakeGridPois(10, 10, 30f);

        var first = NewNetwork();
        var second = NewNetwork();
        first.Rebuild(pois, true);
        second.Rebuild(pois, true);

        Assert.Greater(first.Edges.Count, 0, "Первый пересчёт не дал рёбер");
        Assert.AreEqual(first.Edges.Count, second.Edges.Count, "Число рёбер разошлось между пересчётами");

        for (int i = 0; i < first.Edges.Count; i++)
        {
            RoadEdge a = first.Edges[i];
            RoadEdge b = second.Edges[i];
            Assert.AreEqual(a.AId, b.AId, "Порядок рёбер разошёлся на позиции " + i);
            Assert.AreEqual(a.BId, b.BId, "Порядок рёбер разошёлся на позиции " + i);
            Assert.AreEqual(a.Length, b.Length, 0f, "Длина ребра " + i + " разошлась");
            Assert.AreEqual(a.InMST, b.InMST, "Флаг MST ребра " + i + " разошёлся");
        }
    }

    /// <summary>
    /// MST — остовный лес: число его рёбер равно числу задействованных POI минус число компонент.
    /// Проверяются обе стороны: отсутствие циклов (повторный Union обязан вернуть false)
    /// и полнота покрытия (изолированными остаются только POI вне maxEdgeLength от всех прочих).
    /// </summary>
    [Test]
    public void Rebuild_MstIsSpanningForestWithoutCycles()
    {
        var network = NewNetwork();
        List<POI> pois = MakeGridPois(10, 10, 30f);
        network.Rebuild(pois, true);

        Assert.Greater(network.MstEdgeCount, 0, "MST пуст");

        var index = new Dictionary<long, int>();
        for (int i = 0; i < pois.Count; i++) index[pois[i].Id] = i;

        var mstEdges = new List<RoadEdge>();
        for (int i = 0; i < network.Edges.Count; i++)
        {
            if (network.Edges[i].InMST) mstEdges.Add(network.Edges[i]);
        }

        Assert.AreEqual(network.MstEdgeCount, mstEdges.Count, "Флаг InMST не совпал со счётчиком рёбер MST");

        // Повторное объединение тех же концов обязано вернуть false: иначе в MST есть цикл.
        var unionFind = new UnionFind(pois.Count);
        for (int i = 0; i < mstEdges.Count; i++)
        {
            RoadEdge edge = mstEdges[i];
            Assert.IsTrue(unionFind.Union(index[edge.AId], index[edge.BId]),
                "Ребро MST " + edge + " замкнуло цикл");
        }

        // Полнота: компоненты MST обязаны совпасть с компонентами полного графа допустимых пар.
        var reference = new UnionFind(pois.Count);
        for (int i = 0; i < pois.Count; i++)
        {
            for (int j = i + 1; j < pois.Count; j++)
            {
                float dx = pois[i].Position.x - pois[j].Position.x;
                float dz = pois[i].Position.z - pois[j].Position.z;
                float length = Mathf.Sqrt(dx * dx + dz * dz);
                if (length < _roadCfg.MinEdgeLength || length > _roadCfg.MaxEdgeLength) continue;
                reference.Union(i, j);
            }
        }

        Assert.AreEqual(reference.Components, unionFind.Components,
            "MST оставил POI несоединёнными, хотя в полном графе они достижимы");

        int touched = pois.Count - network.IsolatedCount;
        Assert.AreEqual(touched - unionFind.Components, network.MstEdgeCount,
            "MST не является остовным лесом: рёбер не (вершины - компоненты)");
    }

    /// <summary>Дополнительные рёбра дают развилки: в графе есть POI со степенью 3 и выше.</summary>
    [Test]
    public void Rebuild_ExtraEdges_CreateJunctions()
    {
        var network = NewNetwork();
        List<POI> pois = MakeGridPois(10, 10, 30f);

        network.Rebuild(pois, true);

        Assert.Greater(network.ExtraEdgeCount, 0, "Дополнительных рёбер нет: доля extraEdgePercent не сработала");
        Assert.Greater(network.Degree3PlusCount, 0, "Ни одного POI со степенью 3+: перекрёстков не появилось");

        int described = network.IsolatedCount + network.Degree1Count + network.Degree2Count + network.Degree3PlusCount;
        Assert.AreEqual(pois.Count, described, "Распределение степеней не покрывает все POI");
    }

    /// <summary>Доля дополнительных рёбер соответствует extraEdgePercent от числа рёбер MST.</summary>
    [Test]
    public void Rebuild_ExtraEdgePercent_MatchesConfiguredShare()
    {
        var network = NewNetwork();
        network.Rebuild(MakeGridPois(10, 10, 30f), true);

        int expected = (int)(network.MstEdgeCount * _roadCfg.ExtraEdgePercent);
        Assert.AreEqual(expected, network.ExtraEdgeCount,
            "Число дополнительных рёбер не равно extraEdgePercent от MST");
        Assert.AreEqual(network.MstEdgeCount + network.ExtraEdgeCount, network.Edges.Count,
            "Сумма рёбер MST и дополнительных не совпала с размером графа");
    }

    /// <summary>Пересчёт 100 POI укладывается в бюджет 2 мс; фактическая цифра печатается в отчёт.</summary>
    [Test]
    public void Rebuild_HundredPois_FitsTwoMillisecondBudget()
    {
        var network = NewNetwork();
        List<POI> pois = MakeGridPois(10, 10, 30f);

        // Прогрев: первый вызов инициализирует буферы списков и JIT-компилирует пути пересчёта.
        network.Rebuild(pois, true);

        const int iterations = 15;
        double best = double.MaxValue;
        double total = 0d;

        for (int i = 0; i < iterations; i++)
        {
            long start = Stopwatch.GetTimestamp();
            network.Rebuild(pois, true);
            double ms = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;

            total += ms;
            if (ms < best) best = ms;
        }

        double average = total / iterations;
        Assert.Greater(network.Edges.Count, 0, "Сетка 10x10 не дала рёбер");
        TestContext.WriteLine("Пересчёт 100 POI: лучший " + best.ToString("F3") + " мс, средний " +
                              average.ToString("F3") + " мс, рёбер " + network.Edges.Count +
                              " (MST " + network.MstEdgeCount + ", доп. " + network.ExtraEdgeCount + ")");
        TestContext.WriteLine("Степени POI: 0 — " + network.IsolatedCount + ", 1 — " + network.Degree1Count +
                              ", 2 — " + network.Degree2Count + ", 3+ — " + network.Degree3PlusCount);

        Assert.Less(best, 2.0, "Лучший пересчёт 100 POI не уложился в 2 мс: " + best.ToString("F3") + " мс");
    }

    /// <summary>Фильтр длин работает: ни одно ребро не короче minEdgeLength и не длиннее maxEdgeLength.</summary>
    [Test]
    public void Rebuild_RespectsEdgeLengthFilter()
    {
        var network = NewNetwork();
        network.Rebuild(MakeGridPois(10, 10, 30f), true);
        Assert.Greater(network.Edges.Count, 0, "Сетка POI не дала ни одного ребра");

        for (int i = 0; i < network.Edges.Count; i++)
        {
            RoadEdge edge = network.Edges[i];
            Assert.GreaterOrEqual(edge.Length, _roadCfg.MinEdgeLength, "Ребро " + edge + " короче minEdgeLength");
            Assert.LessOrEqual(edge.Length, _roadCfg.MaxEdgeLength, "Ребро " + edge + " длиннее maxEdgeLength");
        }
    }

    /// <summary>Событие изменения поднимается ровно на состоявшемся пересчёте и не поднимается на отложенном.</summary>
    [Test]
    public void Rebuild_RaisesEventOnlyWhenRebuildHappened()
    {
        var network = NewNetwork();
        int raised = 0;
        network.OnNetworkChanged += () => raised++;

        List<POI> pois = CollectRealPois(2);
        SetPrivate(_roadCfg, "_rebuildInterval", 60f);

        Assert.IsTrue(network.Rebuild(pois, false), "Первый пересчёт не состоялся");
        Assert.AreEqual(1, raised, "Событие не поднялось на состоявшемся пересчёте");

        Assert.IsFalse(network.Rebuild(pois, false), "Второй пересчёт не был отложен троттлингом");
        Assert.AreEqual(1, raised, "Событие поднялось на отложенном пересчёте");

        Assert.IsTrue(network.Rebuild(pois, true), "Пересчёт с ignoreThrottle не состоялся");
        Assert.AreEqual(2, raised, "Событие не поднялось на пересчёте в обход троттлинга");
    }

    /// <summary>Позиции POI доступны по идентификатору: по ним рисуется отладка и строятся меши M4c.</summary>
    [Test]
    public void TryGetPoint_ReturnsPositionOfKnownPoiAndFailsForUnknown()
    {
        var network = NewNetwork();
        List<POI> pois = CollectRealPois(2);
        network.Rebuild(pois, true);

        for (int i = 0; i < pois.Count; i++)
        {
            Assert.IsTrue(network.TryGetPoint(pois[i].Id, out Vector3 position), "POI " + pois[i].Id + " не найден в графе");
            Assert.AreEqual(pois[i].Position.x, position.x, 0f, "Позиция X POI " + pois[i].Id + " разошлась");
            Assert.AreEqual(pois[i].Position.z, position.z, 0f, "Позиция Z POI " + pois[i].Id + " разошлась");
        }

        Assert.IsFalse(network.TryGetPoint(long.MaxValue, out _), "Неизвестный id найден в графе");
    }

    /// <summary>Пересчёт до Initialize обязан бросить исключение, а не работать с пустым конфигом.</summary>
    [Test]
    public void Rebuild_WithoutInitialize_Throws()
    {
        var network = new RoadNetwork();
        Assert.Throws<System.InvalidOperationException>(() => network.Rebuild(CollectRealPois(2), true),
            "Пересчёт без конфига не бросил исключение");
    }

    /// <summary>
    /// Диагностика на РЕАЛЬНОМ конфиге мира: сколько POI попадает в окно графа, сколько рёбер выживает
    /// после фильтра длин и как распределены степени. Тест не падает на разреженном мире — он печатает
    /// цифры, по которым видно, хватает ли maxEdgeLength при текущей плотности POI.
    /// </summary>
    [Test]
    public void Rebuild_RealWorldPois_ReportsConnectivity()
    {
        const int radius = 6; // renderRadiusChunks + 1 при дефолтах WorldConfig
        var network = NewNetwork();
        List<POI> pois = CollectRealPois(radius);

        network.Rebuild(pois, true);

        float nearestSum = 0f;
        float nearestMin = float.MaxValue;
        for (int i = 0; i < pois.Count; i++)
        {
            float best = float.MaxValue;
            for (int j = 0; j < pois.Count; j++)
            {
                if (i == j) continue;
                float dx = pois[i].Position.x - pois[j].Position.x;
                float dz = pois[i].Position.z - pois[j].Position.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance < best) best = distance;
            }

            if (pois.Count > 1)
            {
                nearestSum += best;
                if (best < nearestMin) nearestMin = best;
            }
        }

        TestContext.WriteLine("Окно графа: радиус " + radius + " чанков, POI " + network.PointCount +
                              ", средняя дистанция до ближайшего соседа " + (nearestSum / pois.Count).ToString("F1") +
                              " м (минимум " + nearestMin.ToString("F1") + " м) при maxEdgeLength " +
                              _roadCfg.MaxEdgeLength + " м");
        TestContext.WriteLine("Рёбра: всего " + network.Edges.Count + " (MST " + network.MstEdgeCount +
                              ", доп. " + network.ExtraEdgeCount + "), пересчёт " +
                              network.LastRebuildMs.ToString("F3") + " мс");
        TestContext.WriteLine("Степени POI: 0 — " + network.IsolatedCount + ", 1 — " + network.Degree1Count +
                              ", 2 — " + network.Degree2Count + ", 3+ — " + network.Degree3PlusCount);

        int described = network.IsolatedCount + network.Degree1Count + network.Degree2Count + network.Degree3PlusCount;
        Assert.AreEqual(network.PointCount, described, "Распределение степеней не покрывает все POI графа");
    }

    /// <summary>Собирает реальные POI из окна чанков: так проверяются настоящие позиции и плотность мира.</summary>
    private List<POI> CollectRealPois(int radiusChunks)
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), radiusChunks, pois);
        Assert.Greater(pois.Count, 3, "Окно радиусом " + radiusChunks + " дало меньше четырёх POI");
        return pois;
    }

    /// <summary>Создаёт сеть с конфигом дорог текущего теста.</summary>
    private RoadNetwork NewNetwork()
    {
        var network = new RoadNetwork();
        network.Initialize(_roadCfg);
        return network;
    }

    /// <summary>POI с заданными координатами; id кодирует номер точки, чтобы он был уникален.</summary>
    private static POI MakePoi(int index, float x, float z) => new POI
    {
        Id = POI.MakeId(index + 1, index + 1),
        Position = new Vector3(x, 50f, z),
        PlatformSize = new Vector2Int(8, 8),
        BiomeId = 0,
        TypeId = 0,
        RotationY = 0f,
        Height = 50f,
    };

    /// <summary>Сетка POI с шагом больше minDistance и меньше maxEdgeLength, для замера бюджета.</summary>
    private static List<POI> MakeGridPois(int columns, int rows, float step)
    {
        var pois = new List<POI>(columns * rows);
        for (int z = 0; z < rows; z++)
        {
            for (int x = 0; x < columns; x++)
            {
                int index = z * columns + x;
                // Небольшой детерминированный сдвиг: строгая сетка даёт много равных длин,
                // и проверка устойчивости сортировки к ничьим была бы неполной.
                float jitter = ((index * 37) % 7) * 0.5f;
                pois.Add(MakePoi(index, x * step + jitter, z * step));
            }
        }

        return pois;
    }

    /// <summary>Пишет в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
