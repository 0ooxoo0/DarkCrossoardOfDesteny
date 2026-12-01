using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Растеризация карты мира в буфер пикселей: рельеф с водой, дороги и площадки POI.
    /// Ничего не читает из чанков — только <see cref="ITerrainSampler"/> и снятые заранее плоские
    /// массивы, поэтому карта видит и те области, которые не прогружены.
    /// Вызывается из ФОНОВОГО потока: HeightField, NoiseWrapper и POIManager держат изменяемое
    /// состояние в [ThreadStatic] и потокобезопасны, а граф дорог и площадки копируются в
    /// <see cref="RoadLine"/> и <see cref="PoiMark"/> в main thread до ухода в фон:
    /// у RoadNetwork потоковой защиты нет, и читать его из фона — гонка.
    /// </summary>
    public static class WorldMapBaker
    {
        /// <summary>Цвет воды: всё, что не выше уровня воды.</summary>
        public static readonly Color32 WaterColor = new Color32(38, 66, 112, 255);
        /// <summary>
        /// Цвет дорожного полотна: светло-тёплый. Тёмный сливался с затенёнными низинами,
        /// а холодный светлый — с заснеженными вершинами, поэтому тон намеренно песочный.
        /// </summary>
        public static readonly Color32 RoadColor = new Color32(238, 226, 186, 255);
        /// <summary>Цвет контура площадки POI: светлый, чтобы читался и на суше, и на воде.</summary>
        public static readonly Color32 PoiColor = new Color32(255, 236, 140, 255);
        /// <summary>Цвет земли, если биом не задан или его цвет вне таблицы.</summary>
        public static readonly Color32 FallbackGround = new Color32(120, 130, 110, 255);

        /// <summary>Сторона квадратного тайла бейка: 16×16 пикселей — около 1 мс на область 400 м.</summary>
        public const int TileSize = 16;

        /// <summary>Область мира, попадающая в текстуру: квадрат со стороной <see cref="Size"/>.</summary>
        public struct Area
        {
            /// <summary>Мировая X левого края.</summary>
            public float MinX;
            /// <summary>Мировая Z нижнего края.</summary>
            public float MinZ;
            /// <summary>Сторона квадрата в метрах.</summary>
            public float Size;

            /// <summary>Область по центру и стороне квадрата.</summary>
            public static Area Centered(float centerX, float centerZ, float size)
            {
                float half = size * 0.5f;
                return new Area { MinX = centerX - half, MinZ = centerZ - half, Size = size };
            }
        }

        /// <summary>Отрезок дороги в мировых XZ, снятый с графа в main thread.</summary>
        public struct RoadLine
        {
            /// <summary>Мировая X первого конца.</summary>
            public float Ax;
            /// <summary>Мировая Z первого конца.</summary>
            public float Az;
            /// <summary>Мировая X второго конца.</summary>
            public float Bx;
            /// <summary>Мировая Z второго конца.</summary>
            public float Bz;
        }

        /// <summary>Площадка POI для отметки на карте.</summary>
        public struct PoiMark
        {
            /// <summary>Мировая X центра.</summary>
            public float X;
            /// <summary>Мировая Z центра.</summary>
            public float Z;
            /// <summary>Половина ширины площадки по X, метры.</summary>
            public float HalfWidth;
            /// <summary>Половина ширины площадки по Z, метры.</summary>
            public float HalfHeight;
        }

        /// <summary>
        /// Заливает буфер картой области: рельеф, дороги, площадки. Пиксели вне буфера не трогаются.
        /// Буфер — построчный, строка 0 соответствует <see cref="Area.MinZ"/>, столбец 0 — MinX.
        /// Разом считается долго (замер: ~1.1 с на 256² в редакторе), поэтому в игре вызываются
        /// <see cref="BakeTerrainRows"/> полосами и <see cref="BakeOverlays"/> один раз в конце.
        /// </summary>
        /// <param name="terrain">Источник высот и биомов; читается только через чистые функции.</param>
        /// <param name="area">Область мира под текстуру.</param>
        /// <param name="resolution">Сторона текстуры в пикселях.</param>
        /// <param name="biomeColors">Цвета земли по индексу биома; может быть null.</param>
        /// <param name="heightScale">Верхняя граница высоты для оттенка рельефа, метры.</param>
        /// <param name="roads">Отрезки дорог; может быть null или пустым.</param>
        /// <param name="pois">Площадки POI; может быть null или пустым.</param>
        /// <param name="pixels">Приёмник размера не меньше resolution².</param>
        public static void Bake(ITerrainSampler terrain, in Area area, int resolution, Color32[] biomeColors,
            float heightScale, IReadOnlyList<RoadLine> roads, IReadOnlyList<PoiMark> pois, Color32[] pixels)
        {
            if (!BakeTerrainRows(terrain, area, resolution, biomeColors, heightScale, pixels, 0, resolution)) return;
            BakeOverlays(area, resolution, roads, pois, pixels);
        }

        /// <summary>
        /// Считает рельеф и воду для полосы строк <paramref name="rowCount"/> начиная с
        /// <paramref name="firstRow"/>. Вызывается из ФОНОВОГО потока полосами: одна полоса
        /// ограничивает время, которое бейк отнимает у кадра.
        /// false — параметры негодные, буфер не тронут.
        /// </summary>
        public static bool BakeTerrainRows(ITerrainSampler terrain, in Area area, int resolution, Color32[] biomeColors,
            float heightScale, Color32[] pixels, int firstRow, int rowCount)
        {
            if (terrain == null || pixels == null) return false;
            if (resolution < 2 || area.Size <= 0f) return false;
            if (pixels.Length < resolution * resolution) return false;
            if (firstRow < 0 || rowCount <= 0 || firstRow + rowCount > resolution) return false;

            float step = area.Size / resolution;
            float water = terrain.WaterLevel;
            float span = heightScale > water ? heightScale - water : 0f;
            int lastRow = firstRow + rowCount;

            for (int py = firstRow; py < lastRow; py++)
            {
                float worldZ = area.MinZ + (py + 0.5f) * step;
                int row = py * resolution;

                for (int px = 0; px < resolution; px++)
                {
                    float worldX = area.MinX + (px + 0.5f) * step;
                    pixels[row + px] = TerrainPixel(terrain, biomeColors, water, span, worldX, worldZ);
                }
            }

            return true;
        }

        /// <summary>
        /// Считает один квадратный тайл рельефа в отдельный буфер. Вызывается из ФОНОВОГО потока.
        /// false — параметры негодные, буфер не тронут.
        /// </summary>
        /// <param name="terrain">Источник высот и биомов; читается только через чистые функции.</param>
        /// <param name="area">Область мира под текстуру.</param>
        /// <param name="resolution">Сторона текстуры в пикселях.</param>
        /// <param name="biomeColors">Цвета земли по индексу биома; может быть null.</param>
        /// <param name="heightScale">Верхняя граница высоты для оттенка рельефа, метры.</param>
        /// <param name="background">Цвет незаполненных пикселей тайла: цвет воды, а не чёрный.</param>
        /// <param name="tileX">Индекс тайла по X, в тайлах.</param>
        /// <param name="tileY">Индекс тайла по Y, в тайлах.</param>
        /// <param name="tileSize">Сторона тайла в пикселях.</param>
        /// <param name="tileBuffer">Приёмник не меньше tileSize², раскладка построчная, шаг — tileSize.</param>
        public static bool BakeTerrainTile(ITerrainSampler terrain, in Area area, int resolution,
            Color32[] biomeColors, float heightScale, Color32 background,
            int tileX, int tileY, int tileSize, Color32[] tileBuffer)
        {
            if (terrain == null || tileBuffer == null) return false;
            if (resolution < 2 || area.Size <= 0f) return false;
            if (tileSize < 1 || tileBuffer.Length < tileSize * tileSize) return false;
            if (tileX < 0 || tileY < 0) return false;

            int originX = tileX * tileSize;
            int originY = tileY * tileSize;
            if (originX >= resolution || originY >= resolution) return false;

            // Последний столбец и строка обрезаются по resolution: при resolution % tileSize != 0
            // тайл выходит за текстуру, и писать за неё нельзя.
            int width = Mathf.Min(tileSize, resolution - originX);
            int height = Mathf.Min(tileSize, resolution - originY);
            int cells = tileSize * tileSize;
            for (int i = 0; i < cells; i++) tileBuffer[i] = background;

            float step = area.Size / resolution;
            float water = terrain.WaterLevel;
            float span = heightScale > water ? heightScale - water : 0f;

            for (int y = 0; y < height; y++)
            {
                // Формула мировых координат — та же, что в BakeTerrainRows: иначе тайлы
                // разошлись бы со старой полосовой сборкой на границе.
                float worldZ = area.MinZ + (originY + y + 0.5f) * step;
                int row = y * tileSize;

                for (int x = 0; x < width; x++)
                {
                    float worldX = area.MinX + (originX + x + 0.5f) * step;
                    tileBuffer[row + x] = TerrainPixel(terrain, biomeColors, water, span, worldX, worldZ);
                }
            }

            return true;
        }

        /// <summary>
        /// Цвет пикселя рельефа: вода ниже уровня, иначе цвет биома с отмывкой по высоте.
        /// Высота берётся БЕЗ flattening площадок: карте нужен рельеф, а площадка рисуется маркером.
        /// </summary>
        private static Color32 TerrainPixel(ITerrainSampler terrain, Color32[] biomeColors,
            float water, float span, float worldX, float worldZ)
        {
            float height = terrain.SampleBaseHeight(worldX, worldZ);
            if (height <= water) return WaterColor;

            int biome = terrain.SampleDominantBiome(worldX, worldZ);
            Color32 ground = biomeColors != null && biome >= 0 && biome < biomeColors.Length
                ? biomeColors[biome]
                : FallbackGround;

            // Отмывка по высоте: низины темнее, вершины светлее. Один множитель на все каналы —
            // так карта читается по рельефу, а биом остаётся узнаваемым по цвету.
            float shade = span > 0f ? 0.7f + 0.5f * Mathf.Clamp01((height - water) / span) : 1f;
            return new Color32(Shade(ground.r, shade), Shade(ground.g, shade), Shade(ground.b, shade), 255);
        }

        /// <summary>Рисует дороги и площадки поверх посчитанного рельефа. Вызывается один раз на слой.</summary>
        public static void BakeOverlays(in Area area, int resolution, IReadOnlyList<RoadLine> roads,
            IReadOnlyList<PoiMark> pois, Color32[] pixels)
        {
            if (pixels == null || resolution < 2 || area.Size <= 0f) return;
            if (pixels.Length < resolution * resolution) return;

            if (roads != null)
            {
                for (int i = 0; i < roads.Count; i++) DrawRoad(roads[i], area, resolution, pixels);
            }

            if (pois != null)
            {
                for (int i = 0; i < pois.Count; i++) DrawPoi(pois[i], area, resolution, pixels);
            }
        }

        /// <summary>Индекс пикселя по мировой координате; нужен вызывающему для отметки игрока.</summary>
        public static bool TryWorldToPixel(in Area area, int resolution, float worldX, float worldZ,
            out int pixelX, out int pixelY)
        {
            pixelX = 0;
            pixelY = 0;
            if (area.Size <= 0f || resolution < 1) return false;

            float step = area.Size / resolution;
            float fx = (worldX - area.MinX) / step;
            float fy = (worldZ - area.MinZ) / step;
            if (fx < 0f || fy < 0f || fx >= resolution || fy >= resolution) return false;

            pixelX = (int)fx;
            pixelY = (int)fy;
            return true;
        }

        /// <summary>Отрезок дороги: обрезается по области и рисуется линией толщиной в пиксель.</summary>
        private static void DrawRoad(in RoadLine line, in Area area, int resolution, Color32[] pixels)
        {
            float ax = line.Ax;
            float az = line.Az;
            float bx = line.Bx;
            float bz = line.Bz;
            if (!ClipToArea(ref ax, ref az, ref bx, ref bz, area)) return;

            float step = area.Size / resolution;
            int x0 = ToPixel(ax, area.MinX, step);
            int y0 = ToPixel(az, area.MinZ, step);
            int x1 = ToPixel(bx, area.MinX, step);
            int y1 = ToPixel(bz, area.MinZ, step);
            PlotLine(pixels, resolution, x0, y0, x1, y1, RoadColor);
        }

        /// <summary>Площадка POI: контур по её размеру; вырожденная в пиксель площадка рисуется точкой.</summary>
        private static void DrawPoi(in PoiMark mark, in Area area, int resolution, Color32[] pixels)
        {
            float minX = mark.X - mark.HalfWidth;
            float maxX = mark.X + mark.HalfWidth;
            float minZ = mark.Z - mark.HalfHeight;
            float maxZ = mark.Z + mark.HalfHeight;

            float step = area.Size / resolution;
            int x0 = ToPixel(minX, area.MinX, step);
            int x1 = ToPixel(maxX, area.MinX, step);
            int y0 = ToPixel(minZ, area.MinZ, step);
            int y1 = ToPixel(maxZ, area.MinZ, step);

            if (x0 == x1 && y0 == y1)
            {
                Plot(pixels, resolution, x0, y0, PoiColor);
                return;
            }

            PlotLine(pixels, resolution, x0, y0, x1, y0, PoiColor);
            PlotLine(pixels, resolution, x1, y0, x1, y1, PoiColor);
            PlotLine(pixels, resolution, x1, y1, x0, y1, PoiColor);
            PlotLine(pixels, resolution, x0, y1, x0, y0, PoiColor);
        }

        /// <summary>Мировая координата в индекс пикселя, с округлением к ближайшему.</summary>
        private static int ToPixel(float world, float origin, float step) =>
            Mathf.FloorToInt((world - origin) / step);

        /// <summary>Отрезок по Брезенхему; пиксели за буфером отбрасываются.</summary>
        private static void PlotLine(Color32[] pixels, int resolution, int x0, int y0, int x1, int y1, Color32 color)
        {
            int dx = Mathf.Abs(x1 - x0);
            int dy = -Mathf.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int error = dx + dy;

            while (true)
            {
                Plot(pixels, resolution, x0, y0, color);
                if (x0 == x1 && y0 == y1) return;

                int doubled = 2 * error;
                if (doubled >= dy)
                {
                    error += dy;
                    x0 += sx;
                }

                if (doubled <= dx)
                {
                    error += dx;
                    y0 += sy;
                }
            }
        }

        /// <summary>Ставит пиксель, если он внутри буфера.</summary>
        private static void Plot(Color32[] pixels, int resolution, int x, int y, Color32 color)
        {
            if (x < 0 || y < 0 || x >= resolution || y >= resolution) return;
            pixels[y * resolution + x] = color;
        }

        /// <summary>Отсечение отрезка по прямоугольнику области параметрическим методом Лианга — Барски.</summary>
        private static bool ClipToArea(ref float ax, ref float az, ref float bx, ref float bz, in Area area)
        {
            float t0 = 0f;
            float t1 = 1f;
            float dx = bx - ax;
            float dz = bz - az;

            if (!ClipAxis(ax, dx, area.MinX, area.MinX + area.Size, ref t0, ref t1)) return false;
            if (!ClipAxis(az, dz, area.MinZ, area.MinZ + area.Size, ref t0, ref t1)) return false;

            float startX = ax + dx * t0;
            float startZ = az + dz * t0;
            bx = ax + dx * t1;
            bz = az + dz * t1;
            ax = startX;
            az = startZ;
            return true;
        }

        /// <summary>Одна ось отсечения: сужает параметрический интервал [t0..t1].</summary>
        private static bool ClipAxis(float origin, float delta, float min, float max, ref float t0, ref float t1)
        {
            if (Mathf.Abs(delta) < 1e-6f) return origin >= min && origin <= max;

            float near = (min - origin) / delta;
            float far = (max - origin) / delta;
            if (near > far)
            {
                float swap = near;
                near = far;
                far = swap;
            }

            if (near > t0) t0 = near;
            if (far < t1) t1 = far;
            return t0 <= t1;
        }

        /// <summary>Умножает канал на оттенок с насыщением в байт.</summary>
        private static byte Shade(byte channel, float shade)
        {
            int value = (int)(channel * shade + 0.5f);
            if (value < 0) return 0;
            if (value > 255) return 255;
            return (byte)value;
        }
    }
}
