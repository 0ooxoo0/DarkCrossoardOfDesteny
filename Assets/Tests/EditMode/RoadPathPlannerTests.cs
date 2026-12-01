using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Планировщик путей M4b-2: приоритет по близости к игроку, ОБЩИЙ кэш на пул воркеров,
/// бюджет запуска задач, отмена при выгрузке POI, детерминированное вытеснение кэша.
/// </summary>
public class RoadPathPlannerTests
{
    private const int Seed = 42;

    /// <summary>Синтетический рельеф: настоящий HeightField даёт и воду, и склоны, и это мешает проверкам.</summary>
    private class StubTerrain : ITerrainSampler
    {
        /// <summary>Высота суши; плоская карта даёт предсказуемое время поиска.</summary>
        public float GroundHeight = 50f;

        /// <summary>Уровень воды; плоская карта всегда выше него.</summary>
        public float WaterLevel => 25f;

        /// <summary>Высота рельефа: плоскость, поиск не упирается в препятствия.</summary>
        public float SampleHeight(float worldX, float worldZ) => GroundHeight;

        /// <summary>Базовая высота без flattening: площадок POI у заглушки нет, поэтому совпадает с высотой.</summary>
        public float SampleBaseHeight(float worldX, float worldZ) => GroundHeight;

        /// <summary>Склон плоской карты: ноль, значит проходимо везде.</summary>
        public float SampleSlopeDegrees(float worldX, float worldZ) => 0f;

        /// <summary>Доминирующий биом: равнины, без множителя леса.</summary>
        public int SampleDominantBiome(float worldX, float worldZ) => BiomeConfig.IdPlains;
    }

    private RoadConfig _roadCfg;
    private RoadNetwork _network;
    private RoadPathPlanner _planner;

    /// <summary>Готовит конфиг дорог, граф и планировщик на плоском рельефе.</summary>
    [SetUp]
    public void SetUp()
    {
        _roadCfg = ScriptableObject.CreateInstance<RoadConfig>();
        _network = new RoadNetwork();
        _network.Initialize(_roadCfg);

        _planner = new RoadPathPlanner();
        _planner.Initialize(_roadCfg, new StubTerrain(), _network);
    }

    /// <summary>Освобождает планировщик и конфиг.</summary>
    [TearDown]
    public void TearDown()
    {
        _planner?.Dispose();
        Object.DestroyImmediate(_roadCfg);
    }

    /// <summary>Пул воркеров создаётся по конфигу; их число совпадает с pathWorkerCount.</summary>
    [Test]
    public void Initialize_CreatesWorkerPerConfiguredCount()
    {
        Assert.AreEqual(2, _planner.WorkerCount, "По умолчанию воркеров должно быть два");
        Assert.IsTrue(_planner.IsInitialized, "Планировщик не готов после Initialize");
    }

    /// <summary>
    /// Главный тест milestone: путь, посчитанный одним воркером, НЕ пересчитывается другим.
    /// Кэш живёт в планировщике, а не внутри RoadPathfinder, поэтому BuildCount не растёт.
    /// </summary>
    [Test]
    public void Plan_SecondCallOnSamePair_DoesNotRebuildPath()
    {
        SetPrivate(_roadCfg, "_pathBudgetMs", 8f);
        List<RoadEdge> edges = BuildGraph(1);

        _planner.PlanSynchronous(Vector3.zero, edges);
        int builtAfterFirst = _planner.BuiltCount;

        Assert.AreEqual(1, builtAfterFirst, "Первая пара не посчиталась");
        Assert.IsTrue(_planner.TryGetPath(edges[0].MinId, edges[0].MaxId, out RoadPath first),
            "Путь не попал в общий кэш планировщика");
        Assert.IsTrue(first.IsValid, "Путь по плоской карте невалиден");

        // Второй вызов: пара уже в кэше, задачи быть не должно.
        _planner.PlanSynchronous(Vector3.zero, edges);

        Assert.AreEqual(builtAfterFirst, _planner.BuiltCount,
            "Повторный запрос той же пары пересчитал путь: кэш не общий");
        Assert.AreEqual(0, _planner.QueuedCount, "Повторная задача осталась в очереди");
    }

    /// <summary>
    /// Задачи берутся по приоритету: ближняя к игроку пара считается первой.
    /// Бюджет занижен до предела, поэтому за прогон запускается ровно одна задача.
    /// </summary>
    [Test]
    public void Plan_SortsTasksByDistanceToEdgeMiddle_NearestFirst()
    {
        SetPrivate(_roadCfg, "_pathBudgetMs", 0.2f);
        SetPrivate(_roadCfg, "_pathWorkerCount", 1);

        var planner = new RoadPathPlanner();
        planner.Initialize(_roadCfg, new StubTerrain(), _network);
        try
        {
            // Дальняя пара идёт в списке первой: если бы порядок брался из графа, посчиталась бы она.
            long nearA = POI.MakeId(0, 0);
            long nearB = POI.MakeId(1, 0);
            long farA = POI.MakeId(100, 100);
            long farB = POI.MakeId(101, 100);

            var edges = new List<RoadEdge>
            {
                new RoadEdge { AId = farA, BId = farB, Length = 100f },
                new RoadEdge { AId = nearA, BId = nearB, Length = 100f },
            };

            _network.Rebuild(new List<POI>
            {
                MakePoi(farA, 900f, 900f),
                MakePoi(farB, 990f, 900f),
                MakePoi(nearA, 0f, 0f),
                MakePoi(nearB, 90f, 0f),
            }, true);

            planner.PlanSynchronous(new Vector3(0f, 50f, 0f), edges);

            Assert.AreEqual(1, planner.StartedLastPump, "Бюджет 0.2 мс не ограничил число запусков");

            // Ближняя пара обязана быть посчитана, дальняя — ещё нет.
            Assert.IsTrue(planner.IsResolved(nearA, nearB), "Ближняя к игроку пара не посчитана первой");
            Assert.IsFalse(planner.IsResolved(farA, farB), "Дальняя пара посчитана раньше ближней");
        }
        finally
        {
            planner.Dispose();
        }
    }

    /// <summary>Отмена пар с выгруженным POI: путь снимается с учёта, счётчик отмен растёт.</summary>
    [Test]
    public void CancelPoi_RemovesQueuedTasksOfThatPoi()
    {
        SetPrivate(_roadCfg, "_pathBudgetMs", 0.2f);
        SetPrivate(_roadCfg, "_pathWorkerCount", 1);

        var planner = new RoadPathPlanner();
        planner.Initialize(_roadCfg, new StubTerrain(), _network);
        try
        {
            List<RoadEdge> edges = BuildGraph(3);

            // Сильно заниженный бюджет: PumpTasks запустит не больше одной задачи за прогон.
            planner.PlanSynchronous(Vector3.zero, edges);
            Assert.AreEqual(1, planner.StartedLastPump, "Бюджет не ограничил запуск до одной задачи");
            Assert.AreEqual(2, planner.QueuedCount, "Очередь не сохранила остальные задачи");

            // Отменяется последняя пара: она гарантированно ещё в очереди.
            RoadEdge queued = edges[edges.Count - 1];
            planner.CancelPoi(queued.MinId);

            Assert.AreEqual(1, planner.QueuedCount, "Задача с отменённым POI осталась в очереди");
            Assert.Greater(planner.CancelledCount, 0, "Счётчик отмен не вырос");
            Assert.IsFalse(planner.IsResolved(queued.MinId, queued.MaxId), "Отменённая пара попала в кэш");
        }
        finally
        {
            planner.Dispose();
        }
    }

    /// <summary>Отменённый путь НЕ кладётся в кэш: после снятия POI пара считается заново.</summary>
    [Test]
    public void CancelPoi_DropsCachedPathWithThatPoi()
    {
        SetPrivate(_roadCfg, "_pathBudgetMs", 8f);
        List<RoadEdge> edges = BuildGraph(2);
        _planner.PlanSynchronous(Vector3.zero, edges);

        long a = edges[0].MinId;
        long b = edges[0].MaxId;
        Assert.IsTrue(_planner.TryGetPath(a, b, out _), "Путь не посчитан до отмены");
        Assert.Greater(_planner.CacheCount, 0, "Кэш пуст до отмены");

        _planner.CancelPoi(a);

        Assert.IsFalse(_planner.TryGetPath(a, b, out _), "Путь с выгруженным POI остался в кэше");
        Assert.IsFalse(_planner.IsResolved(a, b), "Пара считается решённой после отмены");
    }

    /// <summary>Dispose освобождает планировщик и не бросает исключений при повторном вызове.</summary>
    [Test]
    public void Dispose_ReleasesPlannerAndIsRepeatable()
    {
        List<RoadEdge> edges = BuildGraph(2);
        _planner.PlanSynchronous(Vector3.zero, edges);

        _planner.Dispose();
        Assert.IsFalse(_planner.IsInitialized, "Планировщик считает себя готовым после Dispose");
        Assert.DoesNotThrow(() => _planner.Dispose(), "Повторный Dispose бросил исключение");
        Assert.DoesNotThrow(() => _planner.PlanSynchronous(Vector3.zero, edges),
            "Plan после Dispose бросил исключение");
    }

    /// <summary>
    /// Вытеснение работает и детерминировано: после многих пар кэш не превышает предел,
    /// а два одинаковых прогона дают одинаковый набор ключей.
    /// </summary>
    [Test]
    public void Plan_ManyPairs_RespectsCacheLimitDeterministically()
    {
        SetPrivate(_roadCfg, "_pathCacheLimit", 32);
        SetPrivate(_roadCfg, "_pathBudgetMs", 8f);

        // Пар ЗАВЕДОМО больше предела кэша: иначе вытеснять было бы нечего.
        List<RoadEdge> edges = BuildGraph(48);

        var first = new RoadPathPlanner();
        first.Initialize(_roadCfg, new StubTerrain(), _network);
        var second = new RoadPathPlanner();
        second.Initialize(_roadCfg, new StubTerrain(), _network);

        try
        {
            // Проходов много: бюджет пускает за вызов лишь несколько задач, а очередь живёт между вызовами.
            for (int pass = 0; pass < 100; pass++)
            {
                first.PlanSynchronous(Vector3.zero, edges);
                second.PlanSynchronous(Vector3.zero, edges);
            }

            Assert.LessOrEqual(first.CacheCount, 32, "Кэш превысил pathCacheLimit");
            Assert.Greater(first.EvictedCount, 0, "Вытеснение не сработало ни разу");
            Assert.AreEqual(first.CacheCount, second.CacheCount, "Два одинаковых прогона дали разный размер кэша");
            Assert.AreEqual(first.EvictedCount, second.EvictedCount, "Число вытеснений разошлось между прогонами");

            // Детерминизм по составу: ключи обеих пар совпадают.
            for (int i = 0; i < edges.Count; i++)
            {
                long a = edges[i].MinId;
                long b = edges[i].MaxId;
                Assert.AreEqual(first.IsResolved(a, b), second.IsResolved(a, b),
                    "Состав кэша разошёлся на паре (" + a + ", " + b + ")");
            }
        }
        finally
        {
            first.Dispose();
            second.Dispose();
        }
    }

    /// <summary>
    /// Кэш ОДИН на планировщик, а не на воркер: путь, посчитанный одним воркером, виден остальным.
    /// Проверяется через BuildCount всех воркеров: сумма их сборок равна числу пар, а не удвоенному.
    /// </summary>
    [Test]
    public void Plan_TwoWorkers_ShareCacheBetweenWorkers()
    {
        SetPrivate(_roadCfg, "_pathWorkerCount", 2);
        SetPrivate(_roadCfg, "_pathBudgetMs", 8f);

        var planner = new RoadPathPlanner();
        planner.Initialize(_roadCfg, new StubTerrain(), _network);
        try
        {
            Assert.AreEqual(2, planner.WorkerCount, "Конфиг не задал два воркера");

            List<RoadEdge> edges = BuildGraph(4);
            planner.PlanSynchronous(Vector3.zero, edges);

            Assert.AreEqual(4, planner.BuiltCount, "Посчитаны не все пары");
            Assert.AreEqual(4, planner.CacheCount, "В общем кэше не четыре пути");

            // Повторный запрос всех пар: кэш общий, поэтому сборок больше не становится.
            planner.PlanSynchronous(Vector3.zero, edges);
            Assert.AreEqual(4, planner.BuiltCount, "Повторный запрос пересчитал пары: кэш не общий");
        }
        finally
        {
            planner.Dispose();
        }
    }

    /// <summary>Бюджет ограничивает число задач за один вызов, а очередь переживает вызовы.</summary>
    [Test]
    public void Plan_BudgetLimitsStartedTasksPerCall()
    {
        SetPrivate(_roadCfg, "_pathWorkerCount", 1);
        SetPrivate(_roadCfg, "_pathBudgetMs", 0.2f);

        var planner = new RoadPathPlanner();
        planner.Initialize(_roadCfg, new StubTerrain(), _network);
        try
        {
            List<RoadEdge> edges = BuildGraph(5);

            planner.PlanSynchronous(Vector3.zero, edges);
            Assert.AreEqual(1, planner.StartedLastPump, "Первый вызов запустил больше одной задачи");
            Assert.AreEqual(4, planner.QueuedCount, "Очередь не сохранила остальные задачи");

            // Очередь НЕ сбрасывается между вызовами: следующая задача берётся из неё же, и ровно
            // столько, сколько влезло в бюджет. Точное число не проверяется: оценка задачи зависит
            // от скорости машины, и жёсткое ожидание сделало бы тест хрупким.
            planner.PlanSynchronous(Vector3.zero, edges);
            int secondStart = planner.StartedLastPump;
            Assert.GreaterOrEqual(secondStart, 1, "Второй вызов не запустил ни одной задачи");
            Assert.AreEqual(4 - secondStart, planner.QueuedCount, "Очередь уменьшилась не на число запусков");

            // Повторная постановка тех же рёбер не должна раздувать очередь: пары уже известны.
            int queued = planner.QueuedCount;
            planner.PlanSynchronous(Vector3.zero, edges);
            Assert.LessOrEqual(planner.QueuedCount, queued, "Повторная постановка раздула очередь");
        }
        finally
        {
            planner.Dispose();
        }
    }

    /// <summary>Планировщик не трогает кэш воркеров: TryGetPath отдаёт только пути планировщика.</summary>
    [Test]
    public void TryGetPath_UnknownPair_ReturnsFalse()    {
        List<RoadEdge> edges = BuildGraph(2);
        _planner.PlanSynchronous(Vector3.zero, edges);

        Assert.IsFalse(_planner.TryGetPath(POI.MakeId(500, 500), POI.MakeId(501, 500), out RoadPath path),
            "Чужая пара найдена в кэше");
        Assert.IsNull(path, "При промахе путь должен быть null");
    }

    /// <summary>
    /// Ключ кэша — ХЕШ пары, поэтому попаданием считается только совпадение обоих концов.
    /// Коллизия здесь не гипотетическая, а арифметическая: <c>PairHash(low, high)</c> линеен
    /// по первому концу, и пара <c>(low + 1, high − K)</c> даёт ровно тот же ключ.
    /// Без сверки концов TryGetPath вернул бы чужой маршрут — дорога нарисовалась бы «не туда».
    /// </summary>
    [Test]
    public void TryGetPath_HashCollisionWithForeignPair_ReturnsFalse()
    {
        SetPrivate(_roadCfg, "_pathBudgetMs", 8f);
        List<RoadEdge> edges = BuildGraph(1);
        _planner.PlanSynchronous(Vector3.zero, edges);

        long a = edges[0].MinId;
        long b = edges[0].MaxId;
        Assert.IsTrue(_planner.TryGetPath(a, b, out _), "Путь своей пары не посчитан до подмены");

        // PairHash(low + 1, high − K) = (low + 1) · K + high − K = low · K + high = PairHash(low, high).
        const long K = unchecked((long)0x9E3779B97F4A7C15UL);
        long foreignLow = a + 1;
        long foreignHigh = b - K;
        Assert.AreEqual(RoadPathPlanner.PackKey(a, b), RoadPathPlanner.PackKey(foreignLow, foreignHigh),
            "Коллизия ключей не подобралась — тест ничего не проверяет");

        // В кэш кладётся ТОЛЬКО чужая пара, под ключом своей: ровно то, что даёт коллизия хеша.
        var cache = (Dictionary<long, RoadPath>)GetPrivate(_planner, "_cache");
        cache.Clear();
        cache[RoadPathPlanner.PackKey(a, b)] = MakeForeignPath(foreignLow, foreignHigh);

        // Контроль: по своему ключу чужой путь ДОСТАЁТСЯ — значит промах ниже даёт сверка концов,
        // а не отсутствие записи в словаре.
        Assert.IsTrue(_planner.TryGetPath(foreignLow, foreignHigh, out RoadPath found),
            "Чужая пара не достаётся по своему ключу: проверка ниже бессмысленна");
        Assert.IsNotNull(found);

        Assert.IsFalse(_planner.TryGetPath(a, b, out RoadPath stolen),
            "Коллизия хеша отдала чужой маршрут вместо промаха");
        Assert.IsNull(stolen, "При промахе путь должен быть null");
        Assert.IsFalse(_planner.IsResolved(a, b), "Чужая пара сочтена посчитанной: рендер её пропустит");
    }

    /// <summary>Валидный путь с заданными концами: подкладывается в кэш как «чужой».</summary>
    private static RoadPath MakeForeignPath(long low, long high)
    {
        var path = new RoadPath();
        path.Points.Add(Vector3.zero);
        path.Points.Add(new Vector3(10f, 0f, 0f));
        SetPrivate(path, "<IsValid>k__BackingField", true);
        SetPrivate(path, "EndLow", low);
        SetPrivate(path, "EndHigh", high);
        return path;
    }

    /// <summary>
    /// Строит граф на n парах POI: пары расставлены по ДВУМЕРНОЙ сетке, а не в линию.
    /// Коллинеарные точки Delaunay не триангулирует, граф остался бы пустым и в консоль шла бы ошибка.
    /// </summary>
    private List<RoadEdge> BuildGraph(int pairs)
    {
        var pois = new List<POI>(pairs * 2);
        var edges = new List<RoadEdge>(pairs);

        for (int i = 0; i < pairs; i++)
        {
            // Идентификатор POI — упакованная клетка глобальной сетки, поэтому берётся из MakeId:
            // произвольное число сломало бы декодирование внутри A*.
            int column = i % 8;
            int row = i / 8;
            long a = POI.MakeId(column * 32, row * 32);
            long b = POI.MakeId(column * 32 + 8, row * 32);

            float x = column * 200f;
            float z = row * 200f;
            pois.Add(MakePoi(a, x, z));
            pois.Add(MakePoi(b, x + 60f, z));
            edges.Add(new RoadEdge { AId = a, BId = b, Length = 60f });
        }

        _network.Rebuild(pois, true);
        return edges;
    }

    /// <summary>POI-заглушка: A* читает идентификатор, позицию и размер площадки.</summary>
    private static POI MakePoi(long id, float x, float z) => new POI
    {
        Id = id,
        Position = new Vector3(x, 50f, z),
        PlatformSize = new Vector2Int(1, 1),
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

    /// <summary>Читает приватное поле: тесту нужен доступ к кэшу планировщика.</summary>
    private static object GetPrivate(object target, string fieldName)
    {
        var field = target.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        return field.GetValue(target);
    }
}
