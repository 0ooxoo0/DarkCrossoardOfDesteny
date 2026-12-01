using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Точка интереса: площадка под поселение, данж или достопримечательность.</summary>
    public struct POI
    {
        /// <summary>Стабильный детерминированный идентификатор от позиции, старшие 32 бита — клетка X, младшие — клетка Z.</summary>
        public long Id;
        /// <summary>Мировая позиция центра площадки; Y совпадает с <see cref="Height"/>.</summary>
        public Vector3 Position;
        /// <summary>Размер площадки в метрах, ориентация по осям.</summary>
        public Vector2Int PlatformSize;
        /// <summary>Идентификатор биома под площадкой.</summary>
        public int BiomeId;
        /// <summary>Идентификатор типа POI, индекс в <see cref="POIConfig.Types"/>.</summary>
        public int TypeId;
        /// <summary>Поворот площадки вокруг Y, всегда 0, площадки выровнены по осям.</summary>
        public float RotationY;
        /// <summary>
        /// Выровненная высота площадки: базовая высота в её центре ДО flattening.
        /// Средняя по площадке не годится — она зависит от того, какую область усреднили,
        /// и площадка «поплыла» бы при повторной генерации.
        /// </summary>
        public float Height;

        /// <summary>Половинная ширина площадки по X, метры.</summary>
        public float HalfWidth => PlatformSize.x * 0.5f;
        /// <summary>Половинная ширина площадки по Z, метры.</summary>
        public float HalfHeight => PlatformSize.y * 0.5f;

        /// <summary>Собирает идентификатор из координат клетки глобальной сетки выборки.</summary>
        public static long MakeId(int cellX, int cellZ) => ((long)cellX << 32) | (uint)cellZ;

        /// <summary>Достаёт координаты клетки из идентификатора, обратная операция к <see cref="MakeId"/>.</summary>
        public static void DecodeId(long id, out int cellX, out int cellZ)
        {
            cellX = (int)(id >> 32);
            cellZ = (int)(uint)id;
        }
    }
}
