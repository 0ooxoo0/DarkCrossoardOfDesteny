using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Готовый путь между двумя POI: точки по оси XZ, длина и признак пригодности.</summary>
    public class RoadPath
    {
        /// <summary>Точки пути от POI A к POI B с высотой рельефа, шаг 1 м; у невалидного пути пуст.</summary>
        public List<Vector3> Points { get; } = new List<Vector3>(64);

        /// <summary>Длина пути в метрах по XZ, по шагам сетки; у невалидного пути 0.</summary>
        public float Length { get; internal set; }

        /// <summary>true, если путь найден; false у отменённого, превысившего предел итераций, недостижимого.</summary>
        public bool IsValid { get; internal set; }

        // Ключ кэша — хеш пары POI, и коллизия теоретически возможна: концы хранятся рядом с путём,
        // чтобы попадание в кэш проверялось по обоим концам, а не отдавало чужой маршрут.
        internal long EndLow;
        internal long EndHigh;

        /// <summary>Строка вида "valid, 12 точек, 34.56 м".</summary>
        public override string ToString() =>
            (IsValid ? "valid" : "invalid") + ", " + Points.Count + " точек, " + Length.ToString("F2") + " м";
    }
}
