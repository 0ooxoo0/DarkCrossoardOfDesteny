using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Площадки POI: глобальный детерминизм Poisson, flattening внутри функции высоты,
/// правила размещения и совпадение высот между чанками.
/// </summary>
public class PoiPlatformTests
{
    private const int Seed = 42;
    private const int ChunkSize = 64;

    private WorldConfig _cfg;
    private BiomeConfig[] _biomes;
    private POIConfig _poiCfg;
    private HeightField _height;
    private POIManager _poi;

    /// <summary>Готовит конфиги, источник высот и менеджер POI для одного теста.</summary>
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

        _poiCfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(_poiCfg, "_densityPerChunk", 0.12f);
        SetPrivate(_poiCfg, "_minDistance", 25f);
        SetPrivate(_poiCfg, "_maxSlopeDegrees", 12f);
        SetPrivate(_poiCfg, "_waterMargin", 2f);
        SetPrivate(_poiCfg, "_assumedChunkSize", ChunkSize);
        SetPrivate(_poiCfg, "_keepTypes", true);
        SetPrivate(_poiCfg, "_platformSizes", new[]
        {
            new Vector2Int(8, 8),
            new Vector2Int(12, 16),
            new Vector2Int(20, 20),
        });

        _height = new HeightField();
        _height.Initialize(_cfg, _biomes);

        _poi = new POIManager();
        _poi.Initialize(Seed, _poiCfg, _height, _biomes);
        _height.BindPOISource(_poi);
    }

    /// <summary>Уничтожает созданные ScriptableObject-конфиги.</summary>
    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_poiCfg);
        Object.DestroyImmediate(_cfg);
        for (int i = 0; i < _biomes.Length; i++) Object.DestroyImmediate(_biomes[i]);
    }

    /// <summary>Два сбора одного окна дают один и тот же список POI: те же id, позиции и размеры площадок.</summary>
    [Test]
    public void CollectPOIs_Twice_ProducesIdenticalList()
    {
        var first = new List<POI>();
        var second = new List<POI>();
        var center = new ChunkCoord(3, -2);

        _poi.CollectPOIs(center, 3, first);
        _poi.CollectPOIs(center, 3, second);

        Assert.Greater(first.Count, 0, "Окно 7x7 чанков не дало ни одного POI: проверь densityPerChunk");
        Assert.AreEqual(first.Count, second.Count, "Число POI в одном окне разошлось между сборами");

        for (int i = 0; i < first.Count; i++)
        {
            Assert.AreEqual(first[i].Id, second[i].Id, "Порядок или состав POI разошёлся на позиции " + i);
            Assert.AreEqual(first[i].Position.x, second[i].Position.x, 0f, "Позиция X POI разошлась");
            Assert.AreEqual(first[i].Position.z, second[i].Position.z, 0f, "Позиция Z POI разошлась");
            Assert.AreEqual(first[i].PlatformSize, second[i].PlatformSize, "Размер площадки разошёлся");
        }
    }

    /// <summary>POI с тем же id из другого окна имеет ту же позицию, размер площадки и тип.</summary>
    [Test]
    public void CollectPOIs_OverlappingWindows_ShareIdenticalPois()
    {
        var wide = new List<POI>();
        var narrow = new List<POI>();

        _poi.CollectPOIs(new ChunkCoord(0, 0), 4, wide);
        _poi.CollectPOIs(new ChunkCoord(1, 1), 2, narrow);

        var byId = new Dictionary<long, POI>();
        for (int i = 0; i < wide.Count; i++) byId[wide[i].Id] = wide[i];

        int shared = 0;
        for (int i = 0; i < narrow.Count; i++)
        {
            POI mine = narrow[i];
            if (!byId.TryGetValue(mine.Id, out POI other)) continue;

            shared++;
            Assert.AreEqual(other.Position.x, mine.Position.x, 0f, "Позиция POI " + mine.Id + " зависит от окна");
            Assert.AreEqual(other.Position.z, mine.Position.z, 0f, "Позиция POI " + mine.Id + " зависит от окна");
            Assert.AreEqual(other.Height, mine.Height, 0f, "Высота площадки POI " + mine.Id + " зависит от окна");
            Assert.AreEqual(other.PlatformSize, mine.PlatformSize, "Размер площадки POI " + mine.Id + " зависит от окна");
            Assert.AreEqual(other.TypeId, mine.TypeId, "Тип POI " + mine.Id + " зависит от окна");
        }

        Assert.Greater(shared, 0, "Окна не пересеклись ни одним POI: тест ничего не проверил");

        // Обратный поиск по id обязан находить тот же POI, что и сбор окном.
        for (int i = 0; i < wide.Count; i++)
        {
            Assert.IsTrue(_poi.TryGetPOI(wide[i].Id, out POI found), "TryGetPOI не нашёл POI " + wide[i].Id);
            Assert.AreEqual(wide[i].Position.x, found.Position.x, 0f, "TryGetPOI вернул другую позицию");
            Assert.AreEqual(wide[i].PlatformSize, found.PlatformSize, "TryGetPOI вернул другой размер площадки");
        }
    }

    /// <summary>Площадки не пересекаются и не подходят ближе minDistance: правила размещения соблюдены.</summary>
    [Test]
    public void CollectPOIs_RespectsSpacingAndPlatformGap()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 3, pois);

        Assert.Greater(pois.Count, 1, "Нужно минимум два POI, чтобы проверить дистанции");

        for (int i = 0; i < pois.Count; i++)
        {
            for (int j = i + 1; j < pois.Count; j++)
            {
                POI a = pois[i];
                POI b = pois[j];

                float dx = a.Position.x - b.Position.x;
                float dz = a.Position.z - b.Position.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                Assert.GreaterOrEqual(distance, _poiCfg.MinDistance - 1e-3f,
                    "POI " + a.Id + " и " + b.Id + " ближе minDistance: " + distance);

                bool overlapX = Mathf.Abs(dx) < a.HalfWidth + b.HalfWidth;
                bool overlapZ = Mathf.Abs(dz) < a.HalfHeight + b.HalfHeight;
                Assert.IsFalse(overlapX && overlapZ, "Площадки POI " + a.Id + " и " + b.Id + " пересекаются");
            }
        }
    }

    /// <summary>Ни один POI не стоит на воде и на склоне круче maxSlopeDegrees (центр и все 4 угла).</summary>
    [Test]
    public void CollectPOIs_NoWaterAndNoSteepSlope()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 3, pois);

        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        float minHeight = _cfg.WaterLevel + _poiCfg.WaterMargin;
        for (int i = 0; i < pois.Count; i++)
        {
            POI poi = pois[i];
            Assert.GreaterOrEqual(poi.Height, minHeight, "POI " + poi.Id + " стоит на воде");
            Assert.LessOrEqual(poi.Height, _cfg.HeightScale, "POI " + poi.Id + " выше потолка высот");

            float slope = _height.SampleBaseSlopeDegrees(poi.Position.x, poi.Position.z);
            Assert.LessOrEqual(slope, _poiCfg.MaxSlopeDegrees + 1e-3f,
                "POI " + poi.Id + " стоит на склоне " + slope + " градусов");

            for (int c = 0; c < 4; c++)
            {
                float cornerX = poi.Position.x + ((c & 1) == 0 ? -poi.HalfWidth : poi.HalfWidth);
                float cornerZ = poi.Position.z + ((c & 2) == 0 ? -poi.HalfHeight : poi.HalfHeight);

                Assert.GreaterOrEqual(_height.SampleBaseHeight(cornerX, cornerZ), minHeight,
                    "Угол площадки POI " + poi.Id + " уходит в воду");
                Assert.LessOrEqual(_height.SampleBaseSlopeDegrees(cornerX, cornerZ), _poiCfg.MaxSlopeDegrees + 1e-3f,
                    "Угол площадки POI " + poi.Id + " стоит на крутом склоне");
            }
        }
    }

    /// <summary>В центре площадки высота равна poi.Height, на её краю — базовой высоте без flattening.</summary>
    [Test]
    public void SampleHeight_CenterIsFlat_EdgeMatchesBaseHeight()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 3, pois);

        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        for (int i = 0; i < pois.Count; i++)
        {
            POI poi = pois[i];

            float center = _height.SampleHeight(poi.Position.x, poi.Position.z);
            Assert.AreEqual(poi.Height, center, 0.01f, "Центр площадки POI " + poi.Id + " не выровнен");

            // Внутри площадки на расстоянии половины полуширины от центра покрытие ещё полное:
            // t = 0.5, то есть высота строго между высотой площадки и базовым рельефом.
            float innerX = poi.Position.x + poi.HalfWidth * 0.5f;
            float innerBase = _height.SampleBaseHeight(innerX, poi.Position.z);
            float inner = _height.SampleHeight(innerX, poi.Position.z);
            Assert.LessOrEqual(Mathf.Abs(inner - poi.Height), Mathf.Abs(innerBase - poi.Height) + 1e-3f,
                "Площадка POI " + poi.Id + " не сходится к базовой высоте к краю");

            float edgeX = poi.Position.x + poi.HalfWidth;
            float edge = _height.SampleHeight(edgeX, poi.Position.z);
            float edgeBase = _height.SampleBaseHeight(edgeX, poi.Position.z);
            Assert.AreEqual(edgeBase, edge, 0.01f, "На краю площадки POI " + poi.Id + " высота не равна базовой");

            // Профиль площадки не зависит от того, с какой стороны его читать.
            float leftEdge = _height.SampleHeight(poi.Position.x - poi.HalfWidth, poi.Position.z);
            float mirrored = _height.SampleBaseHeight(poi.Position.x - poi.HalfWidth, poi.Position.z);
            Assert.AreEqual(mirrored, leftEdge, 0.01f, "Левый край площадки POI " + poi.Id + " не совпал с базовой высотой");
        }
    }

    /// <summary>
    /// Высоты внутри площадки, посчитанные генератором чанка, совпадают с прямым сэмплом.
    /// Прямой сэмпл не знает про окно чанка, поэтому тест ловит и разрыв flattening на границе чанков.
    /// </summary>
    [Test]
    public void GenerateChunk_InsidePlatform_MatchesDirectSampling()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 2, pois);
        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        int insidePlatform = 0;
        for (int i = 0; i < pois.Count; i++)
        {
            ChunkCoord coord = ChunkCoord.FromWorld(pois[i].Position.x, pois[i].Position.z, ChunkSize);
            ChunkData data = Generate(coord);

            Vector3 origin = coord.ToWorldOrigin(ChunkSize);
            for (int z = 0; z <= ChunkSize; z += 4)
            {
                for (int x = 0; x <= ChunkSize; x += 4)
                {
                    float worldX = origin.x + x;
                    float worldZ = origin.z + z;
                    float direct = _height.SampleHeight(worldX, worldZ);
                    float fromChunk = data.Heights[ChunkData.Index(ChunkSize, x, z)];

                    Assert.AreEqual(direct, fromChunk, 1e-3f,
                        "Высота в (" + worldX + ", " + worldZ + ") чанка " + coord + " разошлась с прямым сэмплом");

                    if (POIManager.Contains(pois[i], worldX, worldZ, 0f)) insidePlatform++;
                }
            }
        }

        Assert.Greater(insidePlatform, 0, "Ни одна проверенная точка не попала внутрь площадки: flattening не проверен");
    }

    /// <summary>Площадка на стыке двух чанков даёт одинаковую высоту на общей кромке обоих чанков.</summary>
    [Test]
    public void GenerateChunk_PlatformOnChunkBorder_EdgeHeightsMatch()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 2, pois);
        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        int checkedPairs = 0;
        for (int i = 0; i < pois.Count; i++)
        {
            POI poi = pois[i];
            float minX = poi.Position.x - poi.HalfWidth;
            float maxX = poi.Position.x + poi.HalfWidth;

            int border = Mathf.CeilToInt(minX / ChunkSize);
            if (border * ChunkSize <= minX || border * ChunkSize >= maxX) continue;

            float borderX = border * ChunkSize;
            ChunkCoord left = ChunkCoord.FromWorld(borderX - 0.5f, poi.Position.z, ChunkSize);
            ChunkCoord right = ChunkCoord.FromWorld(borderX + 0.5f, poi.Position.z, ChunkSize);
            if (left == right) continue;

            ChunkData leftData = Generate(left);
            ChunkData rightData = Generate(right);
            checkedPairs++;

            for (int z = 0; z <= ChunkSize; z++)
            {
                float worldZ = left.ToWorldOrigin(ChunkSize).z + z;
                int leftCell = ChunkData.Index(ChunkSize, ChunkSize, z);
                int rightCell = ChunkData.Index(ChunkSize, 0, z);

                Assert.AreEqual(leftData.Heights[leftCell], rightData.Heights[rightCell], 1e-3f,
                    "Ступенька на стыке чанков " + left + " и " + right + " в z = " + worldZ);
            }
        }

        Assert.Greater(checkedPairs, 0, "Ни одна площадка не пересекла границу чанков: тест ничего не проверил");
    }

    /// <summary>TryGetPlatformAt с расширением ловит точку в полосе запрета вокруг площадки.</summary>
    [Test]
    public void TryGetPlatformAt_WithExpansion_FindsBandAroundPlatform()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 2, pois);
        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        const float expand = 3f;
        for (int i = 0; i < pois.Count; i++)
        {
            POI poi = pois[i];
            float x = poi.Position.x + poi.HalfWidth + expand * 0.5f;

            Assert.IsFalse(_poi.TryGetPlatformAt(x, poi.Position.z, 0f, out _),
                "Точка вне площадки найдена без расширения");
            Assert.IsTrue(_poi.TryGetPlatformAt(x, poi.Position.z, expand, out POI hit),
                "Точка в полосе запрета не найдена с расширением");
            Assert.AreEqual(poi.Id, hit.Id, "Расширенный поиск вернул чужую площадку");
        }
    }

    /// <summary>
    /// Отсев растительности берёт радиус запрета у биома САМОЙ площадки. Полосы соседних площадок
    /// могут пересекаться, поэтому «нашли первую площадку — применили её радиус» дало бы дырки.
    /// </summary>
    [Test]
    public void IsExcludedByPoi_UsesOwnBiomeRadiusOfEachPlatform()
    {
        for (int i = 0; i < _biomes.Length; i++) SetPrivate(_biomes[i], "_poiAvoidanceRadius", 4f);
        SetPrivate(_biomes[BiomeConfig.IdPlains], "_poiAvoidanceRadius", 12f);

        var poiCfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(poiCfg, "_densityPerChunk", 0.12f);
        SetPrivate(poiCfg, "_minDistance", 25f);
        SetPrivate(poiCfg, "_maxSlopeDegrees", 30f);
        SetPrivate(poiCfg, "_keepTypes", true);
        SetPrivate(poiCfg, "_platformSizes", new[] { new Vector2Int(8, 8) });

        var height = new HeightField();
        height.Initialize(_cfg, _biomes);
        var poi = new POIManager();
        poi.Initialize(Seed, poiCfg, height, _biomes);
        height.BindPOISource(poi);

        var pois = new List<POI>();
        poi.CollectPOIs(new ChunkCoord(0, 0), 3, pois);
        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        // Эталон собирается заранее и по тому же экземпляру POIManager: сравнение с другим
        // конфигом или другим менеджером проверяло бы не то, что нужно.
        var reference = new List<POI>();
        poi.CollectPOIs(new ChunkCoord(0, 0), 8, reference);

        int plains = 0;
        for (int i = 0; i < pois.Count; i++)
        {
            POI platform = pois[i];
            float expected = _biomes[platform.BiomeId].PoiAvoidanceRadius;

            // Точка ровно за площадкой: попадает в полосу только при верном радиусе её биома.
            float inner = platform.Position.x + platform.HalfWidth + expected * 0.5f;
            float outer = platform.Position.x + platform.HalfWidth + expected + 1f;

            Assert.IsTrue(poi.IsExcludedByPoi(inner, platform.Position.z, out POI hit),
                "Точка внутри полосы запрета POI " + platform.Id + " не отсеяна");

            // Вернуться может любая площадка, накрывшая точку своей полосой: рядом стоящий POI
            // имеет право отсеять её первым. Важно, что найденная площадка действительно её накрывает.
            Assert.IsTrue(POIManager.Contains(hit, inner, platform.Position.z, _biomes[hit.BiomeId].PoiAvoidanceRadius),
                "Отсев сослался на площадку " + hit.Id + ", которая точку не накрывает");

            // Ожидание считается перебором по тому же окну: ту же точку законно может накрыть
            // полоса соседнего POI, и «отсеяно» тогда верный ответ, а не ошибка.
            Assert.AreEqual(AnyBandCovers(reference, outer, platform.Position.z),
                poi.IsExcludedByPoi(outer, platform.Position.z, out _),
                "Отсев точки за полосой площадки " + platform.Id + " разошёлся с перебором");

            if (platform.BiomeId == BiomeConfig.IdPlains) plains++;
        }

        Assert.Greater(plains, 0, "Ни одна площадка не оказалась в биоме Plains: широкий радиус не проверен");
        Object.DestroyImmediate(poiCfg);
    }

    /// <summary>
    /// Перебор: накрывает ли точку полоса запрета хоть одной площадки из набора.
    /// Каждая площадка расширяется радиусом запрета СВОЕГО биома — эталон для IsExcludedByPoi.
    /// </summary>
    private bool AnyBandCovers(List<POI> platforms, float worldX, float worldZ)
    {
        for (int i = 0; i < platforms.Count; i++)
        {
            float expand = _biomes[platforms[i].BiomeId].PoiAvoidanceRadius;
            if (POIManager.Contains(platforms[i], worldX, worldZ, expand)) return true;
        }

        return false;
    }

    /// <summary>OnValidate ругается, если площадка больше половины чанка: инвариант окна 3x3.</summary>
    [Test]
    public void PoiConfig_PlatformLargerThanHalfChunk_LogsError()
    {
        var cfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(cfg, "_assumedChunkSize", 64);
        SetPrivate(cfg, "_platformSizes", new[] { new Vector2Int(20, 48) });
        SetPrivate(cfg, "_keepTypes", true);

        LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("больше половины чанка"));
        InvokeOnValidate(cfg);

        Object.DestroyImmediate(cfg);
    }

    /// <summary>Конфиг с корректными площадками не пишет в консоль ошибок.</summary>
    [Test]
    public void PoiConfig_ValidPlatforms_LogsNothing()
    {
        var cfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(cfg, "_assumedChunkSize", 64);
        SetPrivate(cfg, "_platformSizes", new[] { new Vector2Int(32, 32) });
        SetPrivate(cfg, "_keepTypes", true);

        InvokeOnValidate(cfg);

        Object.DestroyImmediate(cfg);
    }

    /// <summary>
    /// Клетка (0,0) даёт id 0, и это законный POI, а не «пустой идентификатор»:
    /// TryGetPOI обязан его находить, иначе потребители id-API молча теряют этот POI.
    /// </summary>
    [Test]
    public void TryGetPOI_ZeroId_IsValidPoiOfOriginCell()
    {
        int accepted = 0;
        for (int seed = 0; seed < 400 && accepted == 0; seed++)
        {
            var poiCfg = ScriptableObject.CreateInstance<POIConfig>();
            SetPrivate(poiCfg, "_densityPerChunk", 0.12f);
            SetPrivate(poiCfg, "_minDistance", 25f);
            SetPrivate(poiCfg, "_maxSlopeDegrees", 12f);
            SetPrivate(poiCfg, "_keepTypes", true);

            var height = new HeightField();
            height.Initialize(_cfg, _biomes);
            var poi = new POIManager();
            poi.Initialize(seed, poiCfg, height, _biomes);
            height.BindPOISource(poi);

            if (poi.TryResolveCandidate(0, 0, out POI origin))
            {
                accepted++;
                Assert.AreEqual(0L, origin.Id, "Клетка (0,0) обязана давать id 0");

                Assert.IsTrue(poi.TryGetPOI(0L, out POI found), "TryGetPOI не нашёл POI с id 0");
                Assert.AreEqual(origin.Position.x, found.Position.x, 0f, "TryGetPOI(0) вернул другую позицию");
                Assert.AreEqual(origin.PlatformSize, found.PlatformSize, "TryGetPOI(0) вернул другой размер площадки");
            }

            Object.DestroyImmediate(poiCfg);
        }

        Assert.Greater(accepted, 0, "Ни один из 400 сидов не дал POI в клетке (0,0): тест ничего не проверил");
    }

    /// <summary>Маркер ставится по размеру площадки, повороту и высоте, а снимается по id POI.</summary>
    [Test]
    public void NullBuildingSpawner_SpawnAndDespawn_LeavesNoMarker()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 2, pois);
        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        var markerPrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        markerPrefab.name = "TestMarker";
        var prefabCollider = markerPrefab.GetComponent<Collider>();
        if (prefabCollider != null) Object.DestroyImmediate(prefabCollider);

        var markerCfg = ScriptableObject.CreateInstance<POIConfig>();
        SetPrivate(markerCfg, "_markerPrefab", markerPrefab);
        SetPrivate(markerCfg, "_keepTypes", true);

        var parent = new GameObject("ChunkParent");
        var spawnerGo = new GameObject("TestSpawner");
        var spawner = spawnerGo.AddComponent<NullBuildingSpawner>();
        SetPrivate(spawner, "_poiConfig", markerCfg);

        const int count = 3;
        for (int i = 0; i < count; i++) spawner.Spawn(pois[i], null, parent.transform);

        Assert.AreEqual(count, spawner.MarkerCount, "Поставлено не то число маркеров");
        Assert.AreEqual(count, parent.transform.childCount, "Маркеры не стали дочерними объектами чанка");

        Transform first = parent.transform.GetChild(0);
        POI firstPoi = pois[0];

        // Локальная позиция маркера: чанк стоит в мировом origin, и прямая запись мировых
        // координат увезла бы маркер на удвоенный origin.
        Assert.AreEqual(firstPoi.Position.x - parent.transform.position.x, first.localPosition.x, 0.01f,
            "Маркер смещён по X относительно центра площадки");
        Assert.AreEqual(firstPoi.Position.z - parent.transform.position.z, first.localPosition.z, 0.01f,
            "Маркер смещён по Z относительно центра площадки");
        Assert.AreEqual(firstPoi.PlatformSize.x, first.localScale.x, 0.01f, "Масштаб маркера не совпал с шириной площадки");
        Assert.AreEqual(1f, first.localScale.y, 0.01f, "Маркер сплющен не в один метр по высоте");
        Assert.AreEqual(firstPoi.PlatformSize.y, first.localScale.z, 0.01f, "Масштаб маркера не совпал с глубиной площадки");

        // Повторный Spawn того же POI не должен плодить маркеры.
        spawner.Spawn(pois[0], null, parent.transform);
        Assert.AreEqual(count, spawner.MarkerCount, "Повторный Spawn поставил второй маркер на ту же площадку");

        for (int i = 0; i < count; i++) spawner.Despawn(pois[i]);
        Assert.AreEqual(0, spawner.MarkerCount, "Despawn не снял маркеры со счётчика");

        spawner.DespawnAll();
        Assert.AreEqual(0, spawner.MarkerCount, "DespawnAll оставил маркеры в счётчике");

        Object.DestroyImmediate(spawnerGo);
        Object.DestroyImmediate(parent);
        Object.DestroyImmediate(markerCfg);
        Object.DestroyImmediate(markerPrefab);
    }

    /// <summary>Пустой markerPrefab не должен ронять спавнер и не должен ставить ничего.</summary>
    [Test]
    public void NullBuildingSpawner_WithoutMarkerPrefab_DoesNothing()
    {
        var pois = new List<POI>();
        _poi.CollectPOIs(new ChunkCoord(0, 0), 1, pois);
        Assert.Greater(pois.Count, 0, "Окно не дало ни одного POI");

        var parent = new GameObject("EmptyChunkParent");
        var spawnerGo = new GameObject("EmptySpawner");
        var spawner = spawnerGo.AddComponent<NullBuildingSpawner>();

        spawner.Spawn(pois[0], null, parent.transform);
        Assert.AreEqual(0, spawner.MarkerCount, "Спавнер без конфига поставил маркер");

        spawner.Despawn(pois[0]);
        spawner.DespawnAll();
        Assert.AreEqual(0, parent.transform.childCount, "Спавнер без конфига что-то создал в сцене");

        Object.DestroyImmediate(spawnerGo);
        Object.DestroyImmediate(parent);
    }

    /// <summary>Генерирует чанк в буфер из пула: генератор не владеет памятью ChunkData.</summary>
    private ChunkData Generate(ChunkCoord coord)
    {
        var generator = new TerrainGenerator();
        generator.Initialize(_height);

        var pool = new ChunkDataPool();
        ChunkData data = pool.Rent(ChunkSize, _biomes.Length, coord);
        generator.GenerateChunk(data, _cfg, _biomes, _poiCfg, _poi);
        return data;
    }

    /// <summary>Вызывает приватный OnValidate конфига, как это делает редактор.</summary>
    private static void InvokeOnValidate(object target)
    {
        var method = target.GetType().GetMethod("OnValidate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(method, "OnValidate не найден в " + target.GetType().Name);
        method.Invoke(target, null);
    }

    /// <summary>Пишет в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }
}
