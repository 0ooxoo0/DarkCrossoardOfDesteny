using Unity.Mathematics;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Параметры одного патча травы для Burst-джобы: blittable-копия полей <see cref="GrassConfig"/>
    /// без ссылок на UnityEngine.Object. Позиция патча передаётся мировыми индексами решётки,
    /// а не дробным origin: индекс целый, поэтому позиция травинки — чистая функция (seed, i, j).
    /// </summary>
    public struct GrassParams
    {
        /// <summary>Сид мира: вместе с мировыми индексами задаёт PRNG травинки.</summary>
        public int Seed;
        /// <summary>Число кандидатов по одной оси патча.</summary>
        public int Side;
        /// <summary>Шаг мировой решётки кандидатов в метрах.</summary>
        public float CandidateStep;
        /// <summary>Число узлов сетки высот по одной оси.</summary>
        public int GridNodes;
        /// <summary>Мировой индекс решётки кандидатов левого нижнего угла патча по X.</summary>
        public int GridOriginI;
        /// <summary>Мировой индекс решётки кандидатов левого нижнего угла патча по Z.</summary>
        public int GridOriginJ;
        /// <summary>Мировой origin сетки высот по X: целая координата, на 1 м левее угла патча.</summary>
        public int NodeOriginX;
        /// <summary>Мировой origin сетки высот по Z: целая координата, на 1 м левее угла патча.</summary>
        public int NodeOriginZ;
        /// <summary>Мировой origin патча по X: из него вычитается мировая позиция, давая локальную.</summary>
        public float OriginX;
        /// <summary>Мировой origin патча по Z.</summary>
        public float OriginZ;
        /// <summary>Центр патча в мировых координатах по X: вокруг него считается радиус отсева.</summary>
        public float CenterX;
        /// <summary>Центр патча в мировых координатах по Z.</summary>
        public float CenterZ;
        /// <summary>Квадрат радиуса отсева: сравнение без sqrt.</summary>
        public float RadiusSq;
        /// <summary>Уровень воды в метрах.</summary>
        public float WaterLevel;
        /// <summary>Полоса над уровнем воды, где травы нет.</summary>
        public float WaterBand;
        /// <summary>Максимальный склон в градусах, на котором растёт трава.</summary>
        public float MaxSlopeDegrees;
        /// <summary>Минимальная высота травинки.</summary>
        public float MinHeight;
        /// <summary>Максимальная высота травинки.</summary>
        public float MaxHeight;
        /// <summary>Минимальная ширина основания травинки.</summary>
        public float MinWidth;
        /// <summary>Максимальная ширина основания травинки.</summary>
        public float MaxWidth;
        /// <summary>Максимальный наклон кончика в радианах.</summary>
        public float MaxLeanRadians;
        /// <summary>Порог суммарного веса зелёных биомов.</summary>
        public float GreenWeightThreshold;
        /// <summary>Доля цвета земли в цвете травинки.</summary>
        public float GroundTintStrength;
        /// <summary>Затенение у корня травинки.</summary>
        public float RootShade;
        /// <summary>Нижняя граница разброса яркости.</summary>
        public float ShadeMin;
        /// <summary>Верхняя граница разброса яркости.</summary>
        public float ShadeMax;
        /// <summary>
        /// Множитель альбедо травинки. Нужен потому, что палитра задана sRGB-значениями
        /// «для глаза», а шейдер читает их как линейное альбедо; террейн вдобавок умножает
        /// свой цвет на текстуру, и средняя яркость этой связки в линейном пространстве — 0.096.
        /// </summary>
        public float AlbedoScale;
        /// <summary>
        /// Насыщение цвета травинки: 1 — как в палитре, больше 1 — чище тон, меньше — серее.
        /// Текстура террейна почти без синего (линейный B = 0.025), поэтому у земли B/G = 0.108,
        /// а у палитры травы — 0.44: разница в 4 раза читается как седая, выбеленная трава.
        /// </summary>
        public float Saturation;
        /// <summary>Число биомов: столько весов на узел сетки.</summary>
        public int BiomeCount;
        /// <summary>Битовая маска зелёных биомов: бит i означает, что биом i в белом списке.</summary>
        public int GreenBiomeMask;
        /// <summary>Число цветов в палитре.</summary>
        public int PaletteSize;
        /// <summary>Разброс позиции внутри клетки решётки: 0 — ровная сетка, 1 — полшага.</summary>
        public float Jitter;
        /// <summary>Кучность травы: 0 — ровный ковёр, 1 — выраженные куртины.</summary>
        public float Clumping;
        /// <summary>Обратный размер куртины в метрах: частота шума кучности.</summary>
        public float ClumpFrequency;
    }
}
