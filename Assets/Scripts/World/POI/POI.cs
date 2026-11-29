using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Точка интереса: площадка под поселение, данж или достопримечательность.</summary>
    public struct POI
    {
        /// <summary>Стабильный детерминированный идентификатор от позиции.</summary>
        public long Id;
        /// <summary>Мировая позиция центра площадки.</summary>
        public Vector3 Position;
        /// <summary>Размер площадки в метрах, ориентация по осям.</summary>
        public Vector2Int PlatformSize;
        /// <summary>Идентификатор биома под площадкой.</summary>
        public int BiomeId;
        /// <summary>Идентификатор типа POI.</summary>
        public int TypeId;
        /// <summary>Поворот площадки вокруг Y, всегда 0, площадки выровнены по осям.</summary>
        public float RotationY;
    }
}
