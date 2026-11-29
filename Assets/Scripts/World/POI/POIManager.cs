using System;
using System.Collections.Generic;

namespace DarkCrossroad.World
{
    /// <summary>Глобальный детерминированный Poisson-disk и сбор POI из окна чанков.</summary>
    public class POIManager
    {
        /// <summary>Настраивает сид, конфиг, источник высот и биомы.</summary>
        public void Initialize(int seed, POIConfig cfg, HeightField height, BiomeConfig[] biomes) => throw new NotImplementedException("M3");
        /// <summary>Собирает POI из окна чанков в переданный список, без аллокаций.</summary>
        public void CollectPOIs(ChunkCoord center, int radiusChunks, List<POI> into) => throw new NotImplementedException("M3");
        /// <summary>Пробует получить POI по стабильному идентификатору.</summary>
        public bool TryGetPOI(long id, out POI poi) => throw new NotImplementedException("M3");
        /// <summary>Проверяет, попадает ли мировая точка внутрь площадки какого-либо POI, для flattening.</summary>
        public bool TryGetPlatformAt(float worldX, float worldZ, out POI poi) => throw new NotImplementedException("M3");
    }
}
