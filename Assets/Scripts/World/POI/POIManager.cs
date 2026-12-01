using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Глобальный детерминированный Poisson-disk и сбор POI из окна чанков.
    /// Существование и параметры POI зависят только от мировых координат клетки выборки:
    /// ни загруженные чанки, ни порядок обхода, ни радиус отрисовки на результат не влияют.
    /// </summary>
    public class POIManager
    {
        private static readonly ProfilerMarker CollectMarker = new ProfilerMarker("POIManager.CollectPOIs");

        /// <summary>Соль хеша позиции кандидата внутри клетки.</summary>
        private const int SaltPosition = 0x7017;
        /// <summary>Соль хеша приоритета кандидата.</summary>
        private const int SaltPriority = 0x1F35;
        /// <summary>Соль хеша размера площадки.</summary>
        private const int SaltPlatform = 0x2C71;
        /// <summary>Соль хеша типа POI.</summary>
        private const int SaltType = 0x39A5;
        /// <summary>Соль хеша прореживания по плотности.</summary>
        private const int SaltDensity = 0x4E19;

        // Кэш решённых клеток: без него TryGetPlatformAt пересчитывал бы шум и склоны
        // для одних и тех же клеток на каждом сэмпле высоты. Кэш потоковый, потому что
        // сбор POI идёт в фоновых потоках генерации.
        // Ключ — младшие 5 бит координат клетки, поэтому в записи хранятся сами координаты:
        // несовпадение означает коллизию кэша, и клетка считается заново.
        private const int CacheBits = 5;
        private const int CacheMask = (1 << CacheBits) - 1;
        private const int CacheSize = 1 << (CacheBits * 2);

        [ThreadStatic] private static int[] _cacheCellX;
        [ThreadStatic] private static int[] _cacheCellZ;
        [ThreadStatic] private static byte[] _cacheResolved;
        [ThreadStatic] private static int[] _cacheEpochOf;
        [ThreadStatic] private static POI[] _cachePoi;

        // Кэш статический, а параметры отбора принадлежат экземпляру: без метки эпохи
        // второй POIManager с другими minDistance/сидом читал бы решения первого.
        // Счётчик эпохи процессный и атомарный: у [ThreadStatic]-счётчика каждый поток
        // начинал бы с нуля, и два менеджера из разных потоков получили бы одну метку.
        private static int _cacheEpoch;
        private int _epoch;

        // Карта последнего собранного окна: заполнена только на время генерации чанка.
        // Обращение вне окна уходит в медленный путь с разрешением клеток по кэшу.
        [ThreadStatic] private static byte[] _windowFlags;
        [ThreadStatic] private static int _windowMinCellX;
        [ThreadStatic] private static int _windowMaxCellX;
        [ThreadStatic] private static int _windowMinCellZ;
        [ThreadStatic] private static int _windowMaxCellZ;
        [ThreadStatic] private static bool _windowValid;
        [ThreadStatic] private static int _windowCount;

        private int _seed;
        private HeightField _height;
        private float _minDistance;
        private float _cellSize;
        private float _densityChance;
        private float _maxSlopeDegrees;
        private float _waterMargin;
        private float _platformGap;
        private float _waterLevel;
        private float _heightScale;
        private int _chunkSize;
        private int _priorityRadius;
        private int _platformCellRadius;
        private Vector2Int[] _platformSizes;
        private POIType[] _types;
        private float[] _avoidanceRadius;
        private float _maxAvoidanceRadius;

        /// <summary>Число POI в последнем собранном окне, для HUD.</summary>
        public int LastWindowCount => _windowCount;

        /// <summary>
        /// Настраивает сид, конфиг, источник высот и биомы.
        /// Читает у <see cref="HeightField"/> только базовые высоты и склоны: flattening в этот момент выключен.
        /// </summary>
        public void Initialize(int seed, POIConfig cfg, HeightField height, BiomeConfig[] biomes)
        {
            if (cfg == null) throw new ArgumentNullException(nameof(cfg));
            if (biomes == null || biomes.Length == 0) throw new ArgumentException("Нужен хотя бы один биом", nameof(biomes));
            _height = height != null ? height : throw new ArgumentNullException(nameof(height));

            _seed = seed;
            _chunkSize = _height.ChunkSize;
            _waterLevel = _height.WaterLevel;
            _heightScale = _height.HeightScale;
            _minDistance = cfg.MinDistance;
            _maxSlopeDegrees = cfg.MaxSlopeDegrees;
            _waterMargin = cfg.WaterMargin;
            _platformGap = cfg.PlatformGap;
            _platformSizes = cfg.PlatformSizes;
            _types = cfg.Types;

            // Клетка выборки minDistance / sqrt(2): при разбросе кандидата внутри своей клетки
            // минимальная дистанция между кандидатами двух соседних клеток не меньше minDistance.
            _cellSize = _minDistance / Mathf.Sqrt(2f);

            float chunkArea = (float)_chunkSize * _chunkSize;

            float maxHalfX = 0f;
            float maxHalfZ = 0f;
            for (int i = 0; i < _platformSizes.Length; i++)
            {
                float halfX = _platformSizes[i].x * 0.5f;
                float halfZ = _platformSizes[i].y * 0.5f;
                if (halfX > maxHalfX) maxHalfX = halfX;
                if (halfZ > maxHalfZ) maxHalfZ = halfZ;
            }

            // Радиус отбора: площадки не пересекаются, поэтому кандидат отвергается, если рядом есть
            // кандидат с большим приоритетом — либо ближе minDistance, либо с пересекающейся площадкой.
            float overlapX = maxHalfX * 2f + _platformGap;
            float overlapZ = maxHalfZ * 2f + _platformGap;
            float radius = Mathf.Max(_minDistance, Mathf.Sqrt(overlapX * overlapX + overlapZ * overlapZ));
            _priorityRadius = Mathf.CeilToInt(radius / _cellSize) + 1;

            // Отбор приоритетом оставляет примерно одну клетку из квадрата (2r+1)^2, поэтому
            // densityPerChunk нельзя сравнивать с шансом на клетку напрямую: сначала переводим
            // «POI на чанк» в шанс выживания уже победившей клетки.
            int candidatesPerWinner = (2 * _priorityRadius + 1) * (2 * _priorityRadius + 1);
            _densityChance = Mathf.Clamp01(cfg.DensityPerChunk * _cellSize * _cellSize * candidatesPerWinner / chunkArea);

            _platformCellRadius = Mathf.CeilToInt(Mathf.Max(maxHalfX, maxHalfZ) / _cellSize) + 1;

            // Радиусы запрета растительности по биомам: площадка запрещает точку по СВОЕМУ биому,
            // а не по биому точки, поэтому таблица индексируется BiomeId площадки.
            _avoidanceRadius = new float[biomes.Length];
            _maxAvoidanceRadius = 0f;
            for (int i = 0; i < biomes.Length; i++)
            {
                float avoid = biomes[i] != null ? biomes[i].PoiAvoidanceRadius : 0f;
                _avoidanceRadius[i] = avoid;
                if (avoid > _maxAvoidanceRadius) _maxAvoidanceRadius = avoid;
            }

            EnsureCacheArrays();

            // Новый экземпляр начинает новую эпоху: решения прежнего считались по другим параметрам.
            _epoch = System.Threading.Interlocked.Increment(ref _cacheEpoch);
            if (_epoch == 0) _epoch = System.Threading.Interlocked.Increment(ref _cacheEpoch);

            // Инвариант окна 3x3 проверяется против РЕАЛЬНОГО размера чанка, а не против
            // assumedChunkSize в конфиге: смена chunkSize в WorldConfig иначе молча вернула бы швы.
            int limit = _chunkSize / 2;
            for (int i = 0; i < _platformSizes.Length; i++)
            {
                Vector2Int size = _platformSizes[i];
                if (size.x <= limit && size.y <= limit) continue;
                UnityEngine.Debug.LogError(
                    "[POIManager] Площадка " + size.x + "x" + size.y + " больше половины чанка (" + limit +
                    " м): окно 3x3 чанков не накроет все площадки, будут швы на границах.");
            }
        }

        /// <summary>Собирает POI из окна чанков в переданный список, без аллокаций.</summary>
        public void CollectPOIs(ChunkCoord center, int radiusChunks, List<POI> into)
        {
            if (into == null) return;
            EnsureCacheArrays();

            using (CollectMarker.Auto())
            {
                int span = radiusChunks * 2 + 1;
                int minX = (center.X - radiusChunks) * _chunkSize;
                int minZ = (center.Z - radiusChunks) * _chunkSize;
                int maxX = minX + span * _chunkSize;
                int maxZ = minZ + span * _chunkSize;

                // Окно расширяется на радиус площадки: тогда flattening внутри чанка обходится
                // без повторного разрешения клеток вокруг каждой точки высоты.
                int cx0 = CellIndex(minX) - _platformCellRadius - 1;
                int cz0 = CellIndex(minZ) - _platformCellRadius - 1;
                int cx1 = CellIndex(maxX) + _platformCellRadius + 1;
                int cz1 = CellIndex(maxZ) + _platformCellRadius + 1;

                int side = cx1 - cx0 + 1;
                int cells = side * (cz1 - cz0 + 1);
                EnsureWindowCapacity(cells);

                _windowMinCellX = cx0;
                _windowMaxCellX = cx1;
                _windowMinCellZ = cz0;
                _windowMaxCellZ = cz1;
                _windowValid = true;
                _windowCount = 0;

                Array.Clear(_windowFlags, 0, cells);

                // ПОРЯДОК ОБХОДА ЗАФИКСИРОВАН: for z, затем for x. От него зависит порядок POI в списке.
                for (int cz = cz0; cz <= cz1; cz++)
                {
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        if (!TryResolveCandidate(cx, cz, out POI poi)) continue;
                        into.Add(poi);
                        _windowFlags[(cz - cz0) * side + (cx - cx0)] = 1;
                        _windowCount++;
                    }
                }
            }
        }

        /// <summary>Пробует получить POI по стабильному идентификатору.</summary>
        public bool TryGetPOI(long id, out POI poi)
        {
            poi = default;
            EnsureCacheArrays();

            // Идентификатор 0 — это законная клетка (0, 0), а не «пустой id»: отдельного
            // признака отсутствия у POI нет, и «не найден» определяется по несовпадению.
            POI.DecodeId(id, out int cellX, out int cellZ);
            if (!TryResolveCandidate(cellX, cellZ, out POI candidate)) return false;
            if (candidate.Id != id) return false;

            poi = candidate;
            return true;
        }

        /// <summary>Проверяет, попадает ли мировая точка внутрь площадки какого-либо POI, для flattening.</summary>
        public bool TryGetPlatformAt(float worldX, float worldZ, out POI poi) =>
            TryGetPlatformAt(worldX, worldZ, 0f, out poi);

        /// <summary>
        /// То же, но площадка считается увеличенной на <paramref name="expand"/> метров по каждой оси.
        /// Нужно отсеву растительности: у каждого биома свой радиус запрета вокруг площадки.
        /// </summary>
        public bool TryGetPlatformAt(float worldX, float worldZ, float expand, out POI poi) =>
            Search(worldX, worldZ, expand, null, out poi);

        /// <summary>
        /// true, если точка попадает в полосу запрета вокруг площадки POI: у каждого POI радиус
        /// берётся у его собственного биома. Полосы соседних площадок могут пересекаться, поэтому
        /// проверять «нашли площадку — применили её радиус» нельзя: нужен перебор кандидатов.
        /// </summary>
        public bool IsExcludedByPoi(float worldX, float worldZ, out POI poi) =>
            Search(worldX, worldZ, 0f, _avoidanceRadius, out poi);

        /// <summary>Наибольший радиус запрета среди биомов, для расширения окна поиска.</summary>
        private float MaxAvoidanceRadius => _maxAvoidanceRadius;

        /// <summary>
        /// Общий поиск площадки: расширение либо одинаково для всех (<paramref name="expand"/>),
        /// либо берётся у биома площадки (<paramref name="perBiome"/>).
        /// </summary>
        private bool Search(float worldX, float worldZ, float expand, float[] perBiome, out POI poi)
        {
            poi = default;
            if (_height == null) return false;
            EnsureCacheArrays();

            float reach = expand;
            if (perBiome != null && MaxAvoidanceRadius > reach) reach = MaxAvoidanceRadius;

            // Быстрый путь: если клетки вокруг точки уже собраны окном, площадка ищется по нему.
            if (SearchInWindow(worldX, worldZ, reach, perBiome, out poi)) return true;

            int cx = CellIndex(worldX);
            int cz = CellIndex(worldZ);
            int radius = _platformCellRadius + (reach > 0f ? Mathf.CeilToInt(reach / _cellSize) : 0);

            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (!TryResolveCandidate(cx + dx, cz + dz, out POI candidate)) continue;
                    if (!Contains(candidate, worldX, worldZ, ExpandFor(candidate, expand, perBiome))) continue;
                    poi = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Радиус запрета для конкретной площадки: общий либо по её биому.</summary>
        private static float ExpandFor(in POI poi, float expand, float[] perBiome)
        {
            if (perBiome == null) return expand;
            if (poi.BiomeId < 0 || poi.BiomeId >= perBiome.Length) return 0f;
            return perBiome[poi.BiomeId];
        }

        /// <summary>Индекс клетки глобальной сетки выборки по мировой координате.</summary>
        private int CellIndex(float world) => Mathf.FloorToInt(world / _cellSize);

        /// <summary>
        /// Разрешает клетку: есть ли в ней принятый POI. Чистая функция координат клетки,
        /// поэтому результат не зависит от того, какие чанки загружены и в каком порядке шёл обход.
        /// </summary>
        public bool TryResolveCandidate(int cellX, int cellZ, out POI poi)
        {
            poi = default;
            EnsureCacheArrays();

            int slot = ((cellX & CacheMask) << CacheBits) | (cellZ & CacheMask);
            if (_cacheResolved[slot] != 0 && _cacheEpochOf[slot] == _epoch && _cacheCellX[slot] == cellX && _cacheCellZ[slot] == cellZ)
            {
                POI cached = _cachePoi[slot];
                if (cached.PlatformSize.x == 0) return false;
                poi = cached;
                return true;
            }

            // Кэш хранит и отвергнутые клетки: повторный отбор по шуму был бы лишней работой,
            // а отрицательный результат так же детерминирован, как положительный.
            bool accepted = BuildCandidate(cellX, cellZ, out poi);
            _cacheCellX[slot] = cellX;
            _cacheCellZ[slot] = cellZ;
            _cacheEpochOf[slot] = _epoch;
            _cacheResolved[slot] = 1;
            _cachePoi[slot] = accepted ? poi : default;
            return accepted;
        }

        /// <summary>Позиция кандидата клетки: чистая функция координат, без обращения к террейну.</summary>
        public void CandidatePosition(int cellX, int cellZ, out float worldX, out float worldZ)
        {
            uint h = Rng.Hash(_seed, cellX, cellZ, SaltPosition);
            float u = (h & 0xFFFFu) * (1f / 65536f);
            float v = ((h >> 16) & 0xFFFFu) * (1f / 65536f);
            worldX = (cellX + u) * _cellSize;
            worldZ = (cellZ + v) * _cellSize;
        }

        /// <summary>Приоритет кандидата: им разрешаются конфликты соседей, поэтому порядок обхода не важен.</summary>
        public uint CandidatePriority(int cellX, int cellZ) => Rng.Hash(_seed, cellX, cellZ, SaltPriority);

        /// <summary>Размер площадки кандидата: детерминированный выбор из списка конфига по хешу клетки.</summary>
        public Vector2Int CandidatePlatformSize(int cellX, int cellZ) =>
            _platformSizes[(int)(Rng.Hash(_seed, cellX, cellZ, SaltPlatform) % (uint)_platformSizes.Length)];

        /// <summary>Проверяет точку на принадлежность площадке POI с расширением по осям.</summary>
        public static bool Contains(in POI poi, float worldX, float worldZ, float expand)
        {
            float halfX = poi.HalfWidth + expand;
            float halfZ = poi.HalfHeight + expand;
            float dx = worldX - poi.Position.x;
            float dz = worldZ - poi.Position.z;
            if (dx < 0f) dx = -dx;
            if (dz < 0f) dz = -dz;
            return dx <= halfX && dz <= halfZ;
        }

        /// <summary>Ищет площадку точки по уже собранному окну клеток.</summary>
        private bool SearchInWindow(float worldX, float worldZ, float reach, float[] perBiome, out POI poi)
        {
            poi = default;
            if (!_windowValid) return false;

            int radius = _platformCellRadius + (reach > 0f ? Mathf.CeilToInt(reach / _cellSize) : 0);
            int cx = CellIndex(worldX);
            int cz = CellIndex(worldZ);

            // Окно годится, только если оно целиком накрывает клетки, которые нужно проверить.
            if (cx - radius < _windowMinCellX || cx + radius > _windowMaxCellX) return false;
            if (cz - radius < _windowMinCellZ || cz + radius > _windowMaxCellZ) return false;

            int side = _windowMaxCellX - _windowMinCellX + 1;
            for (int dz = -radius; dz <= radius; dz++)
            {
                int row = (cz + dz - _windowMinCellZ) * side - _windowMinCellX;
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (_windowFlags[row + cx + dx] == 0) continue;
                    if (!TryResolveCandidate(cx + dx, cz + dz, out POI candidate)) continue;
                    if (!Contains(candidate, worldX, worldZ, ExpandFor(candidate, reach, perBiome))) continue;
                    poi = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Строит кандидата клетки: позицию, размер площадки, тип, высоту площадки и биом.
        /// Возвращает false, если кандидат не принят по правилам размещения.
        /// </summary>
        private bool BuildCandidate(int cellX, int cellZ, out POI poi)
        {
            poi = default;

            CandidatePosition(cellX, cellZ, out float x, out float z);
            uint priority = CandidatePriority(cellX, cellZ);
            Vector2Int size = CandidatePlatformSize(cellX, cellZ);
            float halfW = size.x * 0.5f;
            float halfH = size.y * 0.5f;

            // Poisson-отбор: кандидат выживает, только если он старший по приоритету среди соседей.
            // Проверка симметрична для любой пары, поэтому результат не зависит от порядка обхода,
            // а значит и от того, какой чанк её запустил.
            for (int dz = -_priorityRadius; dz <= _priorityRadius; dz++)
            {
                for (int dx = -_priorityRadius; dx <= _priorityRadius; dx++)
                {
                    if (dx == 0 && dz == 0) continue;

                    int otherX = cellX + dx;
                    int otherZ = cellZ + dz;
                    uint otherPriority = CandidatePriority(otherX, otherZ);
                    if (!IsHigher(otherPriority, otherX, otherZ, priority, cellX, cellZ)) continue;

                    CandidatePosition(otherX, otherZ, out float ox, out float oz);

                    // Ближе minDistance — конфликт по дистанции.
                    float ddx = ox - x;
                    float ddz = oz - z;
                    if (ddx * ddx + ddz * ddz < _minDistance * _minDistance) return false;

                    // Площадки пересекаются — тоже конфликт, объединять их нельзя.
                    Vector2Int otherSize = CandidatePlatformSize(otherX, otherZ);
                    if (Overlaps(x, z, halfW, halfH, ox, oz, otherSize.x * 0.5f, otherSize.y * 0.5f)) return false;
                }
            }

            // Прореживание по плотности: отбор уже дал максимально плотную упаковку,
            // densityPerChunk задаёт, какая доля кандидатов её переживает.
            uint densityHash = Rng.Hash(_seed, cellX, cellZ, SaltDensity);
            float roll = (densityHash & 0xFFFFFFu) * (1f / 16777216f);
            if (roll >= _densityChance) return false;

            if (!ValidatePlacement(x, z, halfW, halfH, out float height, out int biomeId)) return false;

            poi.Id = POI.MakeId(cellX, cellZ);
            poi.Position = new Vector3(x, height, z);
            poi.PlatformSize = size;
            poi.BiomeId = biomeId;
            poi.TypeId = _types.Length > 0 ? (int)(Rng.Hash(_seed, cellX, cellZ, SaltType) % (uint)_types.Length) : 0;
            poi.RotationY = 0f;
            poi.Height = height;
            return true;
        }

        /// <summary>Проверяет правила размещения площадки: вода, склон, выход за границы высот.</summary>
        private bool ValidatePlacement(float x, float z, float halfW, float halfH, out float height, out int biomeId)
        {
            height = _height.SampleBaseHeight(x, z);
            biomeId = _height.SampleDominantBiome(x, z);

            float minHeight = _waterLevel + _waterMargin;
            if (height < minHeight) return false;
            if (height >= _heightScale) return false;
            if (_height.SampleBaseSlopeDegrees(x, z) > _maxSlopeDegrees) return false;

            // Углы площадки проверяются отдельно: центр может быть сухим и ровным,
            // а угол площадки — уйти в воду или в склон.
            for (int i = 0; i < 4; i++)
            {
                float cornerX = x + ((i & 1) == 0 ? -halfW : halfW);
                float cornerZ = z + ((i & 2) == 0 ? -halfH : halfH);

                float cornerHeight = _height.SampleBaseHeight(cornerX, cornerZ);
                if (cornerHeight < minHeight || cornerHeight >= _heightScale) return false;
                if (_height.SampleBaseSlopeDegrees(cornerX, cornerZ) > _maxSlopeDegrees) return false;
            }

            return true;
        }

        /// <summary>Сравнивает приоритеты кандидатов; при равенстве решают координаты клетки.</summary>
        private static bool IsHigher(uint priorityA, int xA, int zA, uint priorityB, int xB, int zB)
        {
            if (priorityA != priorityB) return priorityA > priorityB;
            if (xA != xB) return xA > xB;
            return zA > zB;
        }

        /// <summary>Проверяет пересечение двух площадок с учётом зазора по каждой оси.</summary>
        private bool Overlaps(float ax, float az, float ahw, float ahh, float bx, float bz, float bhw, float bhh)
        {
            float dx = ax - bx;
            float dz = az - bz;
            if (dx < 0f) dx = -dx;
            if (dz < 0f) dz = -dz;
            return dx < ahw + bhw + _platformGap && dz < ahh + bhh + _platformGap;
        }

        /// <summary>Готовит потоковый кэш клеток при первом обращении.</summary>
        private static void EnsureCacheArrays()
        {
            if (_cacheResolved != null) return;
            _cacheCellX = new int[CacheSize];
            _cacheCellZ = new int[CacheSize];
            _cacheEpochOf = new int[CacheSize];
            _cacheResolved = new byte[CacheSize];
            _cachePoi = new POI[CacheSize];
        }

        /// <summary>Расширяет карту окна под требуемое число клеток; окно при этом сбрасывается.</summary>
        private static void EnsureWindowCapacity(int cells)
        {
            if (_windowFlags == null || _windowFlags.Length < cells)
            {
                _windowFlags = new byte[cells];
            }

            _windowValid = false;
        }
    }
}
