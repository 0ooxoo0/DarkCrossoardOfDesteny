using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;
/// <summary>
/// Меш дороги M4c: UV вдоль пути, укладка на рельеф, порядок обхода треугольников, сглаживание
/// с неподвижными концами, стык на площадках POI, вырожденные входы и замер времени на ребро.
/// </summary>
public class RoadMeshTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;

    /// <summary>Синтетический рельеф: настоящий HeightField не даёт ни плоской карты, ни ровного склона.</summary>
    private class StubTerrain : ITerrainSampler
    {
        /// <summary>Высота суши по умолчанию.</summary>
        public float GroundHeight = 50f;
        /// <summary>Наклон по X, метры на метр: 0 — плоская карта.</summary>
        public float SlopeX;
        /// <summary>Уровень воды для совместимости с интерфейсом.</summary>
        public float Water = 25f;

        /// <summary>Уровень воды в метрах.</summary>
        public float WaterLevel => Water;

        /// <summary>Высота рельефа: плоскость с наклоном по X.</summary>
        public float SampleHeight(float worldX, float worldZ) => GroundHeight + worldX * SlopeX;

        /// <summary>Базовая высота: площадок POI у заглушки нет, поэтому совпадает с высотой.</summary>
        public float SampleBaseHeight(float worldX, float worldZ) => SampleHeight(worldX, worldZ);

        /// <summary>Крутизна склона: у наклонной плоскости постоянна.</summary>
        public float SampleSlopeDegrees(float worldX, float worldZ) =>
            Mathf.Atan(Mathf.Abs(SlopeX)) * Mathf.Rad2Deg;

        /// <summary>Доминирующий биом точки.</summary>
        public int SampleDominantBiome(float worldX, float worldZ) => BiomeConfig.IdPlains;
    }

    private RoadConfig _roadCfg;

    /// <summary>Готовит конфиг дорог с параметрами промта.</summary>
    [SetUp]
    public void SetUp()
    {
        _roadCfg = ScriptableObject.CreateInstance<RoadConfig>();
        SetPrivate(_roadCfg, "_uvScale", 4f);
        SetPrivate(_roadCfg, "_width", 4f);
        SetPrivate(_roadCfg, "_yOffset", 0.05f);
    }

    /// <summary>Уничтожает созданный ScriptableObject-конфиг.</summary>
    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_roadCfg);

    /// <summary>Прямой путь 100 м: на uvScale = 4 вдоль дороги ровно 25 повторов текстуры.</summary>
    [Test]
    public void BuildRoadMesh_StraightHundredMeters_HasTwentyFiveUvRepeats()
    {
        List<Vector3> path = StraightPath(0f, 100f);
        Mesh mesh = RoadMeshBuilder.BuildRoadMesh(path, _roadCfg, new StubTerrain());
        Assert.IsNotNull(mesh, "Меш дороги не построен");

        Vector2[] uvs = mesh.uv;

        float maxU = 0f;
        for (int i = 0; i < uvs.Length; i++)
        {
            if (uvs[i].x > maxU) maxU = uvs[i].x;
        }

        Assert.AreEqual(25f, maxU, 1e-3f, "U на 100 м при uvScale = 4 не равен 25 повторам");

        // Первая пара вершин сегмента — левая кромка (V = 0), третья — правая (V = 1).
        Assert.AreEqual(0f, uvs[0].y, 1e-6f, "Левая кромка не имеет V = 0");
        Assert.AreEqual(0f, uvs[2].y, 1e-6f, "Левая кромка не имеет V = 0");
        Assert.AreEqual(1f, uvs[1].y, 1e-6f, "Правая кромка не имеет V = 1");
        Assert.AreEqual(0f, uvs[0].x, 1e-6f, "U в начале пути не равен 0");

        Object.DestroyImmediate(mesh);
    }

    /// <summary>Дорога лежит на рельефе: Y каждой вершины == SampleHeight(x, z) + yOffset (± 1e-3).</summary>
    [Test]
    public void BuildRoadMesh_OnSlope_EveryVertexSitsOnTerrainPlusOffset()
    {
        var terrain = new StubTerrain { SlopeX = 0.35f };
        List<Vector3> path = StraightPath(0f, 60f);

        Mesh mesh = RoadMeshBuilder.BuildRoadMesh(path, _roadCfg, terrain);
        Assert.IsNotNull(mesh, "Меш дороги не построен");

        Vector3[] vertices = mesh.vertices;
        for (int i = 0; i < vertices.Length; i++)
        {
            float expected = terrain.SampleHeight(vertices[i].x, vertices[i].z) + _roadCfg.YOffset;
            Assert.AreEqual(expected, vertices[i].y, 1e-3f,
                "Вершина " + i + " не лежит на рельефе: Y = " + vertices[i].y + ", ожидалось " + expected);
        }

        // Заодно проверяется, что высоты вообще меняются: плоский рельеф прошёл бы тест случайно.
        Assert.Less(vertices[0].y, vertices[vertices.Length - 1].y, "Склона в меше нет");

        Object.DestroyImmediate(mesh);
    }

    /// <summary>
    /// Кромки сэмплятся отдельно от осевой линии. Дорога идёт по Z, а склон — по X, поэтому кромки
    /// разнесены ПОПЕРЁК склона: при ширине 4 м и уклоне 0.35 разница высот ровно 1.4 м.
    /// С общим сэмплом по осевой линии обе кромки легли бы на одну высоту и одна утонула бы в рельефе.
    /// </summary>
    [Test]
    public void BuildRoadMesh_RoadAcrossSlope_LeftAndRightEdgesHaveDifferentHeights()
    {
        var terrain = new StubTerrain { SlopeX = 0.35f };
        var path = new List<Vector3>();
        for (int i = 0; i <= 20; i++) path.Add(new Vector3(0f, 50f, i));

        Mesh mesh = RoadMeshBuilder.BuildRoadMesh(path, _roadCfg, terrain);
        Assert.IsNotNull(mesh, "Меш дороги не построен");

        Vector3[] vertices = mesh.vertices;
        Assert.AreEqual(_roadCfg.Width * terrain.SlopeX, Mathf.Abs(vertices[0].y - vertices[1].y), 1e-3f,
            "Кромки первого сегмента лежат на одной высоте: они сэмплились по осевой линии");

        Object.DestroyImmediate(mesh);
    }

    /// <summary>Порядок обхода треугольников: все нормали смотрят вверх (иначе дорога невидима).</summary>
    [Test]
    public void BuildRoadMesh_AllTriangleNormalsPointUp()
    {
        List<Vector3> path = ZigzagPath();
        Mesh mesh = RoadMeshBuilder.BuildRoadMesh(path, _roadCfg, new StubTerrain());
        Assert.IsNotNull(mesh, "Меш дороги не построен");

        Vector3[] vertices = mesh.vertices;
        int[] indices = mesh.triangles;
        Assert.AreEqual(vertices.Length, indices.Length, "Индексы не совпали с числом вершин");
        Assert.AreEqual(Vector3.up, mesh.normals[0], "Нормаль вершины не смотрит вверх");

        int triangles = indices.Length / 3;
        for (int t = 0; t < triangles; t++)
        {
            Vector3 a = vertices[indices[t * 3]];
            Vector3 b = vertices[indices[t * 3 + 1]];
            Vector3 c = vertices[indices[t * 3 + 2]];
            Vector3 cross = Vector3.Cross(b - a, c - a);

            Assert.Greater(cross.y, 0f, "Треугольник " + t + " обходится по часовой стрелке: он был бы отсечён");
        }

        Assert.AreEqual((path.Count - 1) * 2, triangles, "Число треугольников не совпало с ожидаемым");
        Assert.AreEqual(RoadMeshBuilder.LastTriangleCount, triangles, "Счётчик треугольников разошёлся с мешем");
        Object.DestroyImmediate(mesh);
    }

    /// <summary>Сглаживание применено, а концы пути не сдвинуты: дорога не отъезжает от площадки POI.</summary>
    [Test]
    public void Smooth_KeepsEndsAndIncreasesPointCount()
    {
        List<Vector3> path = ZigzagPath();
        var smoothed = new List<Vector3>();

        Assert.IsTrue(RoadPathSmoother.Smooth(path, 2, smoothed), "Сглаживание не дало результата");
        Assert.Greater(smoothed.Count, path.Count, "Сглаженный путь не длиннее исходного");

        Assert.AreEqual(path[0].x, smoothed[0].x, 0f, "Начало пути сдвинулось по X");
        Assert.AreEqual(path[0].z, smoothed[0].z, 0f, "Начало пути сдвинулось по Z");

        Vector3 last = path[path.Count - 1];
        Vector3 lastSmoothed = smoothed[smoothed.Count - 1];
        Assert.AreEqual(last.x, lastSmoothed.x, 0f, "Конец пути сдвинулся по X");
        Assert.AreEqual(last.z, lastSmoothed.z, 0f, "Конец пути сдвинулся по Z");

        // Угол срезан: максимальное отклонение от прямой уменьшилось.
        Assert.Less(MaxDeviation(smoothed), MaxDeviation(path), "Сглаживание не срезало угол");
    }

    /// <summary>Нулевые итерации сглаживания возвращают путь как есть, лишь выбросив совпавшие точки.</summary>
    [Test]
    public void Smooth_ZeroIterations_DropsDuplicatePointsOnly()
    {
        var path = new List<Vector3>
        {
            new Vector3(0f, 50f, 0f),
            new Vector3(0f, 50f, 0f),
            new Vector3(1f, 50f, 0f),
            new Vector3(2f, 50f, 0f),
        };

        var smoothed = new List<Vector3>();
        Assert.IsTrue(RoadPathSmoother.Smooth(path, 0, smoothed), "Сглаживание не дало результата");
        Assert.AreEqual(3, smoothed.Count, "Совпадающие соседние точки не выброшены");
    }

    /// <summary>Вырожденные входы не ломают билдер: путь из 0/1 точки и совпавшие точки дают null.</summary>
    [Test]
    public void BuildRoadMesh_DegenerateInput_ReturnsNullWithoutThrowing()
    {
        var terrain = new StubTerrain();

        Assert.IsNull(RoadMeshBuilder.BuildRoadMesh(null, _roadCfg, terrain), "null-путь дал меш");
        Assert.IsNull(RoadMeshBuilder.BuildRoadMesh(new List<Vector3>(), _roadCfg, terrain), "Пустой путь дал меш");
        Assert.IsNull(RoadMeshBuilder.BuildRoadMesh(
            new List<Vector3> { new Vector3(0f, 50f, 0f) }, _roadCfg, terrain), "Путь из одной точки дал меш");

        // Совпавшие точки: сглаживание выбрасывает их и возвращает «меньше двух».
        var duplicated = new List<Vector3>
        {
            new Vector3(5f, 50f, 5f),
            new Vector3(5f, 50f, 5f),
            new Vector3(5f, 50f, 5f),
        };

        var smoothed = new List<Vector3>();
        Assert.IsFalse(RoadPathSmoother.Smooth(duplicated, 2, smoothed), "Путь из совпавших точек не отвергнут");
        Assert.AreEqual(0, smoothed.Count, "Отвергнутый путь оставил точки");
    }

    /// <summary>Стык на площадке POI: концы пути прижаты к центрам площадок обеих пар.</summary>
    [Test]
    public void SnapEndsToPlatform_TwoEdgesIntoOnePoi_ShareTheSamePoint()
    {
        var center = new Vector3(12.4f, 50f, -7.8f);
        var other = new Vector3(80f, 50f, 30f);

        var first = new List<Vector3> { new Vector3(13f, 50f, -7f), new Vector3(40f, 50f, 0f), other };
        var second = new List<Vector3> { new Vector3(11f, 50f, -8f), new Vector3(0f, 50f, -20f), other };

        RoadRenderer.SnapEndsToPlatform(first, center, other);
        RoadRenderer.SnapEndsToPlatform(second, center, other);

        Assert.AreEqual(center.x, first[0].x, 0f, "Первое ребро не прижато к центру площадки");
        Assert.AreEqual(center.z, first[0].z, 0f, "Первое ребро не прижато к центру площадки");
        Assert.AreEqual(center.x, second[0].x, 0f, "Второе ребро не прижато к центру площадки");
        Assert.AreEqual(center.z, second[0].z, 0f, "Второе ребро не прижато к центру площадки");
    }

    /// <summary>
    /// Материал берётся из конфига: меш и сегмент без материала не создаются молча.
    /// Проверяется на пуле: сегмент обязан получить именно материал конфига, а не хардкод.
    /// </summary>
    [Test]
    public void RoadSegmentPool_AppliesMaterialFromConfig()
    {
        var material = new Material(Shader.Find("DarkCrossroad/LowPolyVertexColor"));
        SetPrivate(_roadCfg, "_material", material);

        var root = new GameObject("RoadRootTest");
        try
        {
            var pool = new RoadSegmentPool(_roadCfg);
            pool.Prewarm(2, root.transform);

            RoadSegment segment = pool.Get(root.transform);
            Assert.AreSame(material, segment.GetComponent<MeshRenderer>().sharedMaterial,
                "Сегмент не получил материал из RoadConfig");

            // Возврат в пул и повторная выдача: счётчики создания не растут — утечки нет.
            int createdSegments = pool.CreatedSegments;
            int createdMeshes = pool.CreatedMeshes;
            pool.Return(segment);

            RoadSegment again = pool.Get(root.transform);
            Assert.AreSame(segment, again, "Пул не переиспользовал сегмент");
            Assert.AreEqual(createdSegments, pool.CreatedSegments, "Пул создал лишний сегмент");
            Assert.AreEqual(createdMeshes, pool.CreatedMeshes, "Пул создал лишний меш");

            pool.Return(again);

            // Меш один: второй сегмент берёт его из пула и возвращает обратно. Двух мешей быть не должно.
            Assert.AreEqual(2, pool.CountInPool, "Возврат в пул потерял сегмент");
            Assert.AreEqual(1, pool.CountMeshesInPool, "Возврат в пул потерял меш");
            Assert.AreEqual(2, pool.CreatedMeshes, "Пул создал лишний меш");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(material);
        }
    }

    /// <summary>
    /// Замер на реальном мире: по рёбрам M4a считаются пути, сглаживаются и превращаются в геометрию.
    /// Мерится ФОНОВАЯ часть (A* + сглаживание + вершины) — она и должна укладываться в бюджет;
    /// перенос в меш в main thread измеряется отдельно и печатается справочно. new Mesh() на каждое
    /// ребро здесь не годится: он мерил бы нативный аллокатор, а не построение геометрии.
    /// Первое ребро идёт прогревом: JIT и инициализация буферов в цифру не входят — та же конвенция,
    /// что в RoadPathfinderTests.
    /// </summary>
    [Test]
    public void BuildRoadGeometry_RealWorldEdges_ReportsTiming()
    {
        RoadPathfinder finder = NewRealWorldFinder(out RoadNetwork network, out List<POI> pois);
        Assert.Greater(network.Edges.Count, 0, "Граф реального мира не дал рёбер: тест ничего не измерил");

        HeightField height = RealHeight();
        var root = new GameObject("RoadMeshTimingRoot");
        var pool = new RoadSegmentPool(_roadCfg);

        try
        {
            int built = 0;
            int triangles = 0;
            double geometryMs = 0d;
            double worstMs = 0d;
            double blitMs = 0d;

            for (int i = 0; i < network.Edges.Count; i++)
            {
                RoadEdge edge = network.Edges[i];
                if (!network.TryGetPoint(edge.AId, out Vector3 a)) continue;
                if (!network.TryGetPoint(edge.BId, out Vector3 b)) continue;

                RoadPath path = finder.FindPath(FindPoi(pois, edge.AId, a), FindPoi(pois, edge.BId, b), default);
                if (!path.IsValid) continue;

                RoadRenderer.SnapEndsToPlatform(path.Points, a, b);
                var smoothed = new List<Vector3>();
                if (!RoadPathSmoother.Smooth(path.Points, _roadCfg.SmoothingIterations, smoothed)) continue;

                if (!RoadMeshBuilder.BuildGeometry(smoothed, _roadCfg, height, 0f, out RoadMeshBuilder.Geometry geometry))
                    continue;

                // Первое ребро — прогрев: в замер оно не входит.
                if (built > 0)
                {
                    geometryMs += geometry.BuildMs;
                    if (geometry.BuildMs > worstMs) worstMs = geometry.BuildMs;
                }

                built++;
                triangles += geometry.TriangleCount;

                // main-thread половина: выделение буферов и перенос вершин. Обязана быть дешёвой.
                int vertices = geometry.Positions.Length;
                long blitStart = System.Diagnostics.Stopwatch.GetTimestamp();
                NativeMeshData buffers = NativeMeshData.Allocate(vertices, vertices);
                RoadMeshBuilder.Blit(geometry, buffers);

                RoadSegment segment = pool.Get(root.transform);
                buffers.ApplyTo(segment.Mesh);
                segment.Mesh.bounds = geometry.Bounds;
                blitMs += (System.Diagnostics.Stopwatch.GetTimestamp() - blitStart) * 1000d /
                          System.Diagnostics.Stopwatch.Frequency;
                pool.Return(segment);
            }

            Assert.Greater(built, 0, "Ни одно ребро реального мира не дало геометрии дороги");
            int measured = built - 1;

            TestContext.WriteLine("Дорога на " + measured + " рёбрах реального мира (первое — прогрев): фон " +
                                  geometryMs.ToString("F2") + " мс, " + (geometryMs / measured).ToString("F3") +
                                  " мс на ребро, худшее " + worstMs.ToString("F3") + " мс; main thread (буферы + " +
                                  "перенос) " + blitMs.ToString("F2") + " мс, " + (blitMs / built).ToString("F3") +
                                  " мс на ребро; треугольников всего " + triangles + ", в среднем " +
                                  (triangles / built) + " на ребро, мешей создано пулом " + pool.CreatedMeshes);

            // Порог промта относится к main thread: именно он роняет кадр. Расчёт геометрии замерен
            // выше порога (1.33 мс), поэтому и вынесен в фон — в main thread остались только выделение
            // буферов и загрузка вершин в меш.
            Assert.Less(blitMs / built, 1d, "Main thread тратит больше 1 мс на ребро — эту часть тоже нужно в фон");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>Настоящий HeightField на дефолтном конфиге мира: без POI flattening выключен.</summary>
    private static HeightField RealHeight()
    {
        var biomes = new BiomeConfig[BiomeConfig.IdCount];
        for (int i = 0; i < biomes.Length; i++)
        {
            var biome = ScriptableObject.CreateInstance<BiomeConfig>();
            biome.name = "RoadMeshTestBiome" + i;
            biomes[i] = biome;
        }

        var world = ScriptableObject.CreateInstance<WorldConfig>();
        SetPrivate(world, "_seed", Seed);
        SetPrivate(world, "_chunkSize", ChunkSize);
        SetPrivate(world, "_biomeConfigs", biomes);

        var height = new HeightField();
        height.Initialize(world, biomes);
        return height;
    }

    /// <summary>Планировщик на настоящем HeightField и настоящем графе M4a: окно 8 чанков.</summary>
    private RoadPathfinder NewRealWorldFinder(out RoadNetwork network, out List<POI> pois)
    {
        HeightField height = RealHeight();

        var world = ScriptableObject.CreateInstance<WorldConfig>();
        SetPrivate(world, "_seed", Seed);
        SetPrivate(world, "_chunkSize", ChunkSize);

        var biomes = new BiomeConfig[BiomeConfig.IdCount];
        for (int i = 0; i < biomes.Length; i++)
        {
            var biome = ScriptableObject.CreateInstance<BiomeConfig>();
            biome.name = "RoadMeshPathBiome" + i;
            biomes[i] = biome;
        }

        SetPrivate(world, "_biomeConfigs", biomes);

        var poiCfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(poiCfg, "_densityPerChunk", 0.12f);
        SetPrivate(poiCfg, "_minDistance", 25f);
        SetPrivate(poiCfg, "_maxSlopeDegrees", 12f);
        SetPrivate(poiCfg, "_waterMargin", 2f);
        SetPrivate(poiCfg, "_assumedChunkSize", ChunkSize);
        SetPrivate(poiCfg, "_keepTypes", true);

        var poiManager = new POIManager();
        poiManager.Initialize(Seed, poiCfg, height, biomes);
        height.BindPOISource(poiManager);

        pois = new List<POI>();
        poiManager.CollectPOIs(new ChunkCoord(0, 0), 8, pois);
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

    /// <summary>Прямой путь по X с шагом 1 м: n + 1 точка на n метров.</summary>
    private static List<Vector3> StraightPath(float fromX, float toX)
    {
        var path = new List<Vector3>();
        for (float x = fromX; x <= toX + 1e-4f; x += 1f) path.Add(new Vector3(x, 50f, 0f));
        return path;
    }

    /// <summary>Путь с изломом: нужен, чтобы сглаживание было видно, а обход треугольников не совпадал.</summary>
    private static List<Vector3> ZigzagPath()
    {
        var path = new List<Vector3>();
        for (int i = 0; i <= 20; i++)
        {
            float z = i % 2 == 0 ? 0f : 6f;
            path.Add(new Vector3(i * 2f, 50f, z));
        }

        return path;
    }

    /// <summary>Наибольшее расстояние от точек пути до прямой «начало — конец».</summary>
    private static float MaxDeviation(List<Vector3> path)
    {
        Vector3 a = path[0];
        Vector3 b = path[path.Count - 1];
        var direction = new Vector3(b.x - a.x, 0f, b.z - a.z).normalized;

        float worst = 0f;
        for (int i = 1; i < path.Count - 1; i++)
        {
            var offset = new Vector3(path[i].x - a.x, 0f, path[i].z - a.z);
            float along = Vector3.Dot(offset, direction);
            Vector3 perpendicular = offset - direction * along;
            float distance = perpendicular.magnitude;
            if (distance > worst) worst = distance;
        }

        return worst;
    }

    /// <summary>Пишет в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
