using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Карта мира без прогрузки чанков: бейкер обязан видеть рельеф, воду, дороги и площадки,
/// не обращаясь к ChunkData, и давать побитово одинаковый результат при повторном расчёте.
/// </summary>
public class WorldMapBakerTests
{
    /// <summary>Синтетический рельеф: у реального HeightField не получить ни плоской карты, ни озера.</summary>
    private class StubTerrain : ITerrainSampler
    {
        /// <summary>Высота суши по умолчанию.</summary>
        public float GroundHeight = 50f;
        /// <summary>Уровень воды.</summary>
        public float Water = 25f;
        /// <summary>Доминирующий биом.</summary>
        public int Biome = BiomeConfig.IdPlains;
        /// <summary>Радиус озера вокруг начала координат; 0 — воды нет.</summary>
        public float LakeRadius;

        /// <summary>Уровень воды в метрах.</summary>
        public float WaterLevel => Water;

        /// <summary>Высота: дно озера ниже уровня воды, вокруг суша.</summary>
        public float SampleHeight(float worldX, float worldZ) =>
            LakeRadius > 0f && worldX * worldX + worldZ * worldZ <= LakeRadius * LakeRadius
                ? Water - 5f
                : GroundHeight;

        /// <summary>Базовая высота: площадок POI у заглушки нет, поэтому совпадает с высотой.</summary>
        public float SampleBaseHeight(float worldX, float worldZ) => SampleHeight(worldX, worldZ);

        /// <summary>Плоский рельеф: склон не нужен бейкеру.</summary>
        public float SampleSlopeDegrees(float worldX, float worldZ) => 0f;

        /// <summary>Доминирующий биом точки.</summary>
        public int SampleDominantBiome(float worldX, float worldZ) => Biome;
    }

    private static readonly Color32[] Biomes =
    {
        new Color32(127, 176, 105, 255),
        new Color32(168, 194, 86, 255),
    };

    /// <summary>Повторный бейк той же области даёт побитово одинаковые пиксели.</summary>
    [Test]
    public void Bake_Twice_ProducesIdenticalPixels()
    {
        var terrain = new StubTerrain { LakeRadius = 150f };
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(1000f, -2000f, 640f);

        Color32[] first = Bake(terrain, area, 64, Roads(), null);
        Color32[] second = Bake(terrain, area, 64, Roads(), null);

        CollectionAssert.AreEqual(first, second, "Пиксели карты разошлись между расчётами");
    }

    /// <summary>Озеро попадает в воду, суша — в цвет биома: карта видит рельеф без загруженных чанков.</summary>
    [Test]
    public void Bake_DrawsWaterAndGroundFromTerrainOnly()
    {
        // Высота подобрана так, что оттенок по высоте равен ровно 1: тогда цвет биома попадает
        // в пиксель без округления, и проверка не зависит от порядка округления каналов.
        var terrain = new StubTerrain { LakeRadius = 100f, GroundHeight = 166f };
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);

        Color32[] pixels = Bake(terrain, area, 64, null, null);

        Assert.Contains(WorldMapBaker.WaterColor, pixels, "Вода не попала на карту");
        Assert.Contains(Biomes[BiomeConfig.IdPlains], pixels, "Цвет биома не попал на карту");
    }

    /// <summary>Ребро графа рисуется полотном дороги, даже если чанки под ним не сгенерированы.</summary>
    [Test]
    public void Bake_DrawsRoadEdges()
    {
        var terrain = new StubTerrain();
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);

        Color32[] pixels = Bake(terrain, area, 64, Roads(), null);

        Assert.Contains(WorldMapBaker.RoadColor, pixels, "Дорога не попала на карту");
    }

    /// <summary>Площадка POI отмечается контуром по своему размеру.</summary>
    [Test]
    public void Bake_DrawsPoiPlatformOutline()
    {
        var terrain = new StubTerrain();
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);
        var marks = new List<WorldMapBaker.PoiMark>
        {
            new WorldMapBaker.PoiMark { X = 0f, Z = 0f, HalfWidth = 32f, HalfHeight = 32f },
        };

        Color32[] pixels = Bake(terrain, area, 64, null, marks);

        Assert.Contains(WorldMapBaker.PoiColor, pixels, "Площадка POI не попала на карту");
    }

    /// <summary>Отрезок целиком вне области ничего не рисует и не портит пиксели вне области.</summary>
    [Test]
    public void Bake_RoadFullyOutsideArea_LeavesPixelsUntouched()
    {
        var terrain = new StubTerrain();
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);
        var roads = new List<WorldMapBaker.RoadLine>
        {
            new WorldMapBaker.RoadLine { Ax = 5000f, Az = 5000f, Bx = 6000f, Bz = 6000f },
        };

        Color32[] pixels = Bake(terrain, area, 32, roads, null);

        Assert.IsFalse(System.Array.IndexOf(pixels, WorldMapBaker.RoadColor) >= 0,
            "Дорога вне области попала на карту");
    }
    /// <summary>Мировая точка переводится в пиксель согласованно с областью; точка вне области отвергается.</summary>
    [Test]
    public void TryWorldToPixel_MapsCenterAndRejectsOutside()
    {
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(100f, 200f, 400f);

        Assert.IsTrue(WorldMapBaker.TryWorldToPixel(area, 40, 100f, 200f, out int x, out int y));
        Assert.AreEqual(20, x, "Центр области попал не в середину текстуры по X");
        Assert.AreEqual(20, y, "Центр области попал не в середину текстуры по Y");

        Assert.IsFalse(WorldMapBaker.TryWorldToPixel(area, 40, -500f, 200f, out _, out _),
            "Точка вне области признана видимой");
    }

    /// <summary>Расчёт в буфер меньшего размера ничего не делает: молчаливой порчи памяти быть не должно.</summary>
    [Test]
    public void Bake_BufferTooSmall_DoesNothing()
    {
        var terrain = new StubTerrain();
        var pixels = new Color32[16];

        WorldMapBaker.Bake(terrain, WorldMapBaker.Area.Centered(0f, 0f, 640f), 64, null, 260f, null, null, pixels);

        CollectionAssert.AreEqual(new Color32[16], pixels, "Бейкер писал в недостаточный буфер");
    }

    /// <summary>
    /// Полосовая сборка (ею пользуется игра ради бюджета кадра) обязана давать ровно тот же результат,
    /// что один проход: иначе карта зависела бы от размера полосы.
    /// </summary>
    [Test]
    public void BakeTerrainRows_InStripes_MatchesSinglePass()
    {
        var terrain = new StubTerrain { LakeRadius = 90f };
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(-400f, 250f, 800f);
        const int resolution = 48;

        var single = new Color32[resolution * resolution];
        WorldMapBaker.BakeTerrainRows(terrain, area, resolution, Biomes, 260f, single, 0, resolution);

        var striped = new Color32[resolution * resolution];
        for (int first = 0; first < resolution; first += 7)
        {
            int rows = Mathf.Min(7, resolution - first);
            Assert.IsTrue(WorldMapBaker.BakeTerrainRows(terrain, area, resolution, Biomes, 260f, striped, first, rows),
                "Полоса строк " + first + " не принята бейкером");
        }

        CollectionAssert.AreEqual(single, striped, "Полосовая сборка разошлась с одним проходом");
    }

    /// <summary>Полоса за пределами текстуры отвергается: иначе строки ушли бы за буфер.</summary>
    [Test]
    public void BakeTerrainRows_RowRangeOutsideTexture_ReturnsFalse()
    {
        var terrain = new StubTerrain();
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);
        var pixels = new Color32[32 * 32];

        Assert.IsFalse(WorldMapBaker.BakeTerrainRows(terrain, area, 32, Biomes, 260f, pixels, 30, 5),
            "Полоса, выходящая за текстуру, принята");
        Assert.IsFalse(WorldMapBaker.BakeTerrainRows(terrain, area, 32, Biomes, 260f, pixels, -1, 4),
            "Полоса с отрицательной первой строкой принята");
    }

    /// <summary>Дороги для проверок: диагональ и отрезок через центр.</summary>
    private static List<WorldMapBaker.RoadLine> Roads() => new List<WorldMapBaker.RoadLine>
    {
        new WorldMapBaker.RoadLine { Ax = -300f, Az = -300f, Bx = 300f, Bz = 300f },
    };

    /// <summary>
    /// Тайловая сборка (ею пользуется игра ради бюджета кадра) обязана давать ровно тот же результат,
    /// что один проход: тест ловит и расхождение координат, и сдвиг на границе тайлов.
    /// </summary>
    [Test]
    public void BakeTerrainTile_PlacedInGrid_MatchesSinglePass()
    {
        var terrain = new StubTerrain { LakeRadius = 90f };
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(-400f, 250f, 800f);
        const int resolution = 64;
        const int tileSize = WorldMapBaker.TileSize;

        var single = new Color32[resolution * resolution];
        WorldMapBaker.BakeTerrainRows(terrain, area, resolution, Biomes, 260f, single, 0, resolution);

        var tiled = new Color32[resolution * resolution];
        var buffer = new Color32[tileSize * tileSize];
        int side = resolution / tileSize;

        for (int tileY = 0; tileY < side; tileY++)
        {
            for (int tileX = 0; tileX < side; tileX++)
            {
                Assert.IsTrue(WorldMapBaker.BakeTerrainTile(terrain, area, resolution, Biomes, 260f,
                        WorldMapBaker.WaterColor, tileX, tileY, tileSize, buffer),
                    "Тайл (" + tileX + ", " + tileY + ") не принят бейкером");

                for (int y = 0; y < tileSize; y++)
                {
                    for (int x = 0; x < tileSize; x++)
                    {
                        tiled[(tileY * tileSize + y) * resolution + tileX * tileSize + x] = buffer[y * tileSize + x];
                    }
                }
            }
        }

        CollectionAssert.AreEqual(single, tiled, "Тайловая сборка разошлась с одним проходом");
    }

    /// <summary>Тайл за пределами текстуры отвергается: иначе пиксели ушли бы мимо буфера.</summary>
    [Test]
    public void BakeTerrainTile_OutsideTexture_ReturnsFalse()
    {
        var terrain = new StubTerrain();
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);
        var buffer = new Color32[WorldMapBaker.TileSize * WorldMapBaker.TileSize];

        Assert.IsFalse(WorldMapBaker.BakeTerrainTile(terrain, area, 32, Biomes, 260f, WorldMapBaker.WaterColor,
            2, 0, WorldMapBaker.TileSize, buffer), "Тайл целиком правее текстуры принят");
        Assert.IsFalse(WorldMapBaker.BakeTerrainTile(terrain, area, 32, Biomes, 260f, WorldMapBaker.WaterColor,
            0, -1, WorldMapBaker.TileSize, buffer), "Тайл с отрицательным индексом принят");
    }

    /// <summary>Буфер меньше тайла ничего не делает: молчаливой порчи памяти быть не должно.</summary>
    [Test]
    public void BakeTerrainTile_BufferTooSmall_DoesNothing()
    {
        var terrain = new StubTerrain();
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);
        var buffer = new Color32[16];

        Assert.IsFalse(WorldMapBaker.BakeTerrainTile(terrain, area, 32, Biomes, 260f, WorldMapBaker.WaterColor,
            0, 0, WorldMapBaker.TileSize, buffer), "Бейкер принял недостаточный буфер тайла");
        CollectionAssert.AreEqual(new Color32[16], buffer, "Бейкер писал в недостаточный буфер тайла");
    }

    /// <summary>Последний неполный тайл обрезается по resolution и не пишет за свой буфер.</summary>
    [Test]
    public void BakeTerrainTile_ClipsLastPartialTile()
    {
        var terrain = new StubTerrain();
        WorldMapBaker.Area area = WorldMapBaker.Area.Centered(0f, 0f, 640f);
        const int resolution = 40;
        const int tileSize = WorldMapBaker.TileSize;

        var buffer = new Color32[tileSize * tileSize];
        Assert.IsTrue(WorldMapBaker.BakeTerrainTile(terrain, area, resolution, Biomes, 260f,
            WorldMapBaker.WaterColor, 2, 0, tileSize, buffer), "Обрезаемый тайл не принят бейкером");

        // Столбцы 8..15 за пределами текстуры (2 * 16 + 8 = 40) обязаны остаться фоном.
        for (int y = 0; y < tileSize; y++)
        {
            for (int x = 8; x < tileSize; x++)
            {
                Assert.AreEqual(WorldMapBaker.WaterColor, buffer[y * tileSize + x],
                    "Пиксель (" + x + ", " + y + ") за границей текстуры переписан");
            }

            Assert.AreNotEqual(WorldMapBaker.WaterColor, buffer[y * tileSize],
                "Строка " + y + " обрезанного тайла не посчитана");
        }
    }

    /// <summary>Бейк в свежий буфер с цветами биомов и границами высоты.</summary>
    private static Color32[] Bake(StubTerrain terrain, in WorldMapBaker.Area area, int resolution,
        IReadOnlyList<WorldMapBaker.RoadLine> roads, IReadOnlyList<WorldMapBaker.PoiMark> pois)
    {
        var pixels = new Color32[resolution * resolution];
        WorldMapBaker.Bake(terrain, area, resolution, Biomes, 260f, roads, pois, pixels);
        return pixels;
    }
}
