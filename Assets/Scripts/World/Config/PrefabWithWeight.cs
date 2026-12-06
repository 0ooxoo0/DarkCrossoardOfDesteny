using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Префаб с весом, диапазоном масштаба и категорией для взвешенного выбора при расстановке.</summary>
    [Serializable]
    public struct PrefabWithWeight
    {
        /// <summary>Префаб для спавна.</summary>
        public GameObject Prefab;
        /// <summary>Вес при взвешенном выборе, больший вес встречается чаще.</summary>
        [Min(0f)] public float Weight;
        /// <summary>Минимальный масштаб экземпляра.</summary>
        public float MinScale;
        /// <summary>Максимальный масштаб экземпляра.</summary>
        public float MaxScale;
        /// <summary>Категория растительности, задающая правило отсева по склону.</summary>
        public VegetationKind Kind;
        /// <summary>
        /// Радиус препятствия без коллайдера: ствол дерева или основание камня, метры ДО масштаба.
        /// 0 — взять значение по категории из <see cref="VegetationConfig"/>.
        /// </summary>
        [Min(0f)] public float ObstacleRadius;
        /// <summary>Высота препятствия, метры ДО масштаба. 0 — не задана.</summary>
        [Min(0f)] public float ObstacleHeight;
    }
}
