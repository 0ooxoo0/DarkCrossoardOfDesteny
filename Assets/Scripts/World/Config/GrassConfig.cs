using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Настройки травы вокруг героя: радиус, шаг снаппинга, плотность, палитра и правила отсева.
    /// Трава — не часть меша чанка, а отдельный патч, снапнутый к мировой сетке (PROJECT_CONTEXT §4.17).
    /// </summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/GrassConfig", fileName = "GrassConfig")]
    public class GrassConfig : ScriptableObject
    {
        [Header("Область")]
        [Tooltip("Радиус отсева травы вокруг героя в метрах")]
        [Range(4f, 48f)]
        [SerializeField] private float _radiusMeters = 24f;
        [Tooltip("Шаг снаппинга патча к мировой сетке: патч прыгает на эту величину, а не ползёт")]
        [Range(1f, 16f)]
        [SerializeField] private float _cellSizeMeters = 4f;
        [Tooltip("Сторона квадрата патча. Обязана быть не меньше 2*(radius + cellSize/2), иначе " +
                 "круг травы не влезет в патч и вокруг героя будет проплешина")]
        [Range(16f, 128f)]
        [SerializeField] private float _patchSizeMeters = 56f;
        [Header("Плотность и форма")]
        [Tooltip("Травинок на квадратный метр до отсева. 10 при патче 56 м даёт 178 кандидатов " +
                 "по оси = 95 052 вершины: это больше предела UInt16 (65 535), поэтому меш травы " +
                 "идёт в IndexFormat.UInt32 (3.26 МБ вершин + 0.36 МБ индексов). Патч один, " +
                 "не на чанк, поэтому плата разовая")]
        [Range(0.5f, 20f)]
        [SerializeField] private float _densityPerSqm = 10f;
        [Tooltip("Минимальная высота травинки в метрах")]
        [SerializeField] private float _minHeight = 0.18f;
        [Tooltip("Максимальная высота травинки в метрах")]
        [SerializeField] private float _maxHeight = 0.42f;
        [Tooltip("Минимальная ширина основания в метрах")]
        [SerializeField] private float _minWidth = 0.05f;
        [Tooltip("Максимальная ширина основания в метрах")]
        [SerializeField] private float _maxWidth = 0.11f;
        [Tooltip("Максимальный наклон кончика в градусах: даёт разброс, а не строй солдат")]
        [Range(0f, 60f)]
        [SerializeField] private float _maxLeanDegrees = 28f;
        [Header("Естественность")]
        [Tooltip("Разброс позиции внутри клетки решётки: 0 — ровная сетка (видно ряды), " +
                 "1 — травинка уходит на полшага в любую сторону. Убирает «грядки»")]
        [Range(0f, 1f)]
        [SerializeField] private float _jitter = 1f;
        [Tooltip("Кучность: трава растёт куртинами, а не равномерным ковром. 0 — равномерно, " +
                 "1 — сильные проплешины между плотными пятнами")]
        [Range(0f, 1f)]
        [SerializeField] private float _clumping = 0.45f;
        [Tooltip("Размер куртины в метрах: на скольких метрах трава густеет и редеет")]
        [Range(2f, 40f)]
        [SerializeField] private float _clumpSizeMeters = 9f;
        [Header("Отсев")]
        [Tooltip("Максимальный склон в градусах, на котором растёт трава")]
        [Range(0f, 60f)]
        [SerializeField] private float _maxSlopeDegrees = 30f;
        [Tooltip("Полоса над уровнем воды, где травы нет: трава не растёт в воде и у берега")]
        [SerializeField] private float _waterAvoidanceBand = 2f;
        [Tooltip("Идентификаторы биомов, на которых растёт трава (белый список). " +
                 "0 — Elven, 1 — Plains. Биомы берутся по id, а не по имени или цвету")]
        [SerializeField] private int[] _greenBiomeIds = { BiomeConfig.IdElven, BiomeConfig.IdPlains };
        [Tooltip("Порог суммарного веса зелёных биомов: ниже него трава не ставится")]
        [Range(0f, 1f)]
        [SerializeField] private float _greenWeightThreshold = 0.5f;
        [Header("Цвет")]
        [Tooltip("Палитра травинок: выбор из неё детерминирован по позиции")]
        [SerializeField] private Color[] _palette = new Color[0];
        [Tooltip("Доля цвета земли в цвете травинки: 0 — чистая палитра, 1 — только земля")]
        [Range(0f, 1f)]
        [SerializeField] private float _groundTintStrength = 0.3f;
        [Tooltip("Затенение у корня: 1 — без затенения. Даёт объём без текстуры")]
        [Range(0.2f, 1f)]
        [SerializeField] private float _rootShade = 0.65f;
        [Tooltip("Нижняя граница разброса яркости травинки")]
        [Range(0.5f, 1f)]
        [SerializeField] private float _shadeMin = 0.85f;
        [Tooltip("Верхняя граница разброса яркости травинки")]
        [Range(1f, 1.5f)]
        [SerializeField] private float _shadeMax = 1.15f;
        [Tooltip("Множитель альбедо травинки. Яркость насыщенной палитры — 0.394 (в линейном " +
                 "пространстве), у террейна — 0.096. Полное совпадение (0.24) слило бы траву " +
                 "с землёй, поэтому берётся 0.32: травинка на четверть светлее почвы и читается")]
        [Range(0.1f, 1.5f)]
        [SerializeField] private float _albedoScale = 0.32f;
        [Tooltip("Насыщение цвета травинки: 1 — как в палитре, больше — чище тон. У земли B/G = 0.108 " +
                 "(текстура почти без синего), у палитры травы 0.44 — разница в 4 раза читается " +
                 "как седая трава. При 1.6 B/G травы становится 0.113, то есть как у земли")]
        [Range(0.5f, 2.5f)]
        [SerializeField] private float _saturation = 1.6f;
        [Header("Материал")]
        [Tooltip("Материал травы на шейдере DarkCrossroad/LowPolyGrass")]
        [SerializeField] private Material _material;
        [Header("Ветер (M7b)")]
        [Tooltip("Базовое направление ветра в мире; Y не используется")]
        [SerializeField] private Vector3 _windDirection = new Vector3(0.8f, 0f, 0.6f);
        [Tooltip("Сила ветра 0..1")]
        [Range(0f, 1f)]
        [SerializeField] private float _windStrength = 0.55f;
        [Tooltip("Скорость колебания в рад/с")]
        [Range(0f, 10f)]
        [SerializeField] private float _windSpeed = 1.1f;
        [Tooltip("Пространственная частота шума ветра, 1/м: от неё порыв идёт пятнами разного " +
                 "размера, а не ровной полосой. Меньше — крупные волны по карте")]
        [Range(0.005f, 0.5f)]
        [SerializeField] private float _windFrequency = 0.035f;
        [Tooltip("Скорость поворота направления ветра, рад/с")]
        [Range(0f, 1f)]
        [SerializeField] private float _windTurnSpeed = 0.02f;
        [Tooltip("Масштаб смещения кончика в метрах: при траве 0.25–0.55 м больше 0.4 выглядит штормом")]
        [Range(0f, 2f)]
        [SerializeField] private float _windHeightScale = 0.16f;
        [Tooltip("Карта шума для ветра: серый канал задаёт порывы. Должна быть с wrap = Repeat " +
                 "и sRGB ВЫКЛЮЧЕН (это данные, а не цвет). Пусто — ветер считается процедурно")]
        [SerializeField] private Texture2D _windNoise;
        [Tooltip("Масштаб карты шума: сколько метров мира приходится на одно повторение текстуры")]
        [Range(4f, 400f)]
        [SerializeField] private float _windNoiseScaleMeters = 90f;
        [Tooltip("Скорость движения шума ветра по карте, 1/с: от неё пятна порывов плывут, " +
                 "а не стоят на месте")]
        [Range(0f, 2f)]
        [SerializeField] private float _windNoiseSpeed = 0.35f;
        [Tooltip("Вторая частота шума: крупные порывы поверх мелкой ряби. Вторая карта делает " +
                 "ветер неповторяющимся, одной синусоидой это недостижимо")]
        [Range(0f, 1f)]
        [SerializeField] private float _windNoiseFrequency2 = 0.11f;
        [Tooltip("Вес второго слоя шума: 0 — один слой, 1 — поровну с первым")]
        [Range(0f, 1f)]
        [SerializeField] private float _windNoiseWeight2 = 0.45f;
        [Header("Приминание (M7b)")]
        [Tooltip("Радиус приминания в метрах")]
        [Range(0.1f, 5f)]
        [SerializeField] private float _trampleRadius = 0.9f;
        [Tooltip("Сила пригибания: 0 — приминания нет")]
        [Range(0f, 1f)]
        [SerializeField] private float _trampleStrength = 1f;
        [Tooltip("Доля вертикального пригибания: остальное уходит вбок, от игрока")]
        [Range(0f, 1f)]
        [SerializeField] private float _trampleDownRatio = 0.45f;
        [Tooltip("Время полного восстановления травы в секундах")]
        [Range(0.1f, 10f)]
        [SerializeField] private float _trampleLifetimeSeconds = 1.5f;
        [Tooltip("Шаг постановки точек приминания в метрах: чаще — дороже, реже — след рвётся")]
        [Range(0.05f, 2f)]
        [SerializeField] private float _trampleStepMeters = 0.3f;

        /// <summary>Палитра по умолчанию: шесть зелёных от светлого к тёмному, под цвета Elven и Plains.</summary>
        private static readonly Color[] DefaultPalette =
        {
            new Color(0.486f, 0.702f, 0.259f),   // #7CB342 светлая трава
            new Color(0.408f, 0.624f, 0.220f),   // #689F38 основная
            new Color(0.333f, 0.545f, 0.184f),   // #558B2F основная тёмная
            new Color(0.612f, 0.800f, 0.396f),   // #9CCC65 выгоревшая
            new Color(0.200f, 0.412f, 0.118f),   // #33691E тень у корней
            new Color(0.545f, 0.765f, 0.290f),   // #8BC34A молодой побег
        };

        /// <summary>Радиус отсева травы вокруг героя в метрах.</summary>
        public float RadiusMeters => _radiusMeters;
        /// <summary>Шаг снаппинга патча к мировой сетке.</summary>
        public float CellSizeMeters => _cellSizeMeters;
        /// <summary>Сторона квадрата патча в метрах.</summary>
        public float PatchSizeMeters => _patchSizeMeters;
        /// <summary>Травинок на квадратный метр до отсева.</summary>
        public float DensityPerSqm => _densityPerSqm;
        /// <summary>Шаг мировой решётки кандидатов: обратный корень из плотности.</summary>
        public float CandidateStep => 1f / Mathf.Sqrt(_densityPerSqm);
        /// <summary>Минимальная высота травинки.</summary>
        public float MinHeight => _minHeight;
        /// <summary>Максимальная высота травинки.</summary>
        public float MaxHeight => _maxHeight;
        /// <summary>Минимальная ширина основания травинки.</summary>
        public float MinWidth => _minWidth;
        /// <summary>Максимальная ширина основания травинки.</summary>
        public float MaxWidth => _maxWidth;
        /// <summary>Максимальный наклон кончика в градусах.</summary>
        public float MaxLeanDegrees => _maxLeanDegrees;
        /// <summary>Разброс позиции внутри клетки решётки, 0..1.</summary>
        public float Jitter => _jitter;
        /// <summary>Кучность травы: 0 — ровный ковёр, 1 — выраженные куртины.</summary>
        public float Clumping => _clumping;
        /// <summary>Размер куртины в метрах.</summary>
        public float ClumpSizeMeters => _clumpSizeMeters;
        /// <summary>Максимальный склон, на котором растёт трава.</summary>
        public float MaxSlopeDegrees => _maxSlopeDegrees;
        /// <summary>Полоса над уровнем воды, где травы нет.</summary>
        public float WaterAvoidanceBand => _waterAvoidanceBand;
        /// <summary>Белый список биомов, на которых растёт трава.</summary>
        public int[] GreenBiomeIds => _greenBiomeIds;
        /// <summary>Порог суммарного веса зелёных биомов.</summary>
        public float GreenWeightThreshold => _greenWeightThreshold;
        /// <summary>Палитра травинок; при пустом массиве отдаёт набор по умолчанию.</summary>
        public Color[] Palette => _palette != null && _palette.Length > 0 ? _palette : DefaultPalette;
        /// <summary>Доля цвета земли в цвете травинки.</summary>
        public float GroundTintStrength => _groundTintStrength;
        /// <summary>Затенение у корня травинки.</summary>
        public float RootShade => _rootShade;
        /// <summary>Нижняя граница разброса яркости.</summary>
        public float ShadeMin => _shadeMin;
        /// <summary>Верхняя граница разброса яркости.</summary>
        public float ShadeMax => _shadeMax;
        /// <summary>Множитель альбедо травинки: приводит её яркость к масштабу террейна.</summary>
        public float AlbedoScale => _albedoScale;
        /// <summary>Насыщение цвета травинки: уводит цвет от серого к чистому тону.</summary>
        public float Saturation => _saturation;
        /// <summary>Материал травы.</summary>
        public Material Material => _material;
        /// <summary>Базовое направление ветра в мире.</summary>
        public Vector3 WindDirection => _windDirection;
        /// <summary>Сила ветра 0..1.</summary>
        public float WindStrength => _windStrength;
        /// <summary>Скорость колебания, рад/с.</summary>
        public float WindSpeed => _windSpeed;
        /// <summary>Пространственная частота волны, 1/м.</summary>
        public float WindFrequency => _windFrequency;
        /// <summary>Скорость поворота направления ветра, рад/с.</summary>
        public float WindTurnSpeed => _windTurnSpeed;
        /// <summary>Скорость движения шума ветра по карте, 1/с.</summary>
        public float WindNoiseSpeed => _windNoiseSpeed;
        /// <summary>Карта шума ветра; null — ветер считается процедурным шумом.</summary>
        public Texture2D WindNoise => _windNoise;
        /// <summary>Сколько метров мира приходится на одно повторение карты шума.</summary>
        public float WindNoiseScaleMeters => _windNoiseScaleMeters;
        /// <summary>Вторая частота шума ветра, 1/м.</summary>
        public float WindNoiseFrequency2 => _windNoiseFrequency2;
        /// <summary>Вес второго слоя шума ветра, 0..1.</summary>
        public float WindNoiseWeight2 => _windNoiseWeight2;
        /// <summary>Масштаб смещения кончика ветром, м.</summary>
        public float WindHeightScale => _windHeightScale;
        /// <summary>Радиус приминания, м.</summary>
        public float TrampleRadius => _trampleRadius;
        /// <summary>Сила пригибания.</summary>
        public float TrampleStrength => _trampleStrength;
        /// <summary>Доля вертикального пригибания.</summary>
        public float TrampleDownRatio => _trampleDownRatio;
        /// <summary>Время полного восстановления травы, с.</summary>
        public float TrampleLifetimeSeconds => _trampleLifetimeSeconds;
        /// <summary>Шаг постановки точек приминания, м.</summary>
        public float TrampleStepMeters => _trampleStepMeters;

        /// <summary>Число кандидатов по одной оси патча: фиксировано конфигом, не зависит от отсева.</summary>
        public int CandidatesPerAxis => Mathf.CeilToInt(_patchSizeMeters / CandidateStep);

        /// <summary>Общее число кандидатов патча.</summary>
        public int CandidateCount => CandidatesPerAxis * CandidatesPerAxis;

        /// <summary>Число вершин меша травы: три на кандидата.</summary>
        public int VertexCount => CandidateCount * 3;

        /// <summary>Число узлов сетки высот по одной оси: сторона патча плюс запас на края.</summary>
        public int GridNodes => Mathf.CeilToInt(_patchSizeMeters) + 3;

        /// <summary>
        /// Проверяет инварианты: патч обязан вмещать круг травы, а вершин должно хватать в UInt16.
        /// Не бросает исключений — только пишет ошибку, чтобы конфиг нельзя было сломать в инспекторе.
        /// </summary>
        private void OnValidate()
        {
            if (_radiusMeters < 1f) _radiusMeters = 1f;
            if (_cellSizeMeters < 0.5f) _cellSizeMeters = 0.5f;
            if (_patchSizeMeters < 8f) _patchSizeMeters = 8f;
            if (_densityPerSqm < 0.1f) _densityPerSqm = 0.1f;
            if (_maxHeight < _minHeight) _maxHeight = _minHeight;
            if (_maxWidth < _minWidth) _maxWidth = _minWidth;
            if (_shadeMax < _shadeMin) _shadeMax = _shadeMin;
            if (_windSpeed < 0f) _windSpeed = 0f;
            if (_windFrequency < 0f) _windFrequency = 0f;
            if (_windTurnSpeed < 0f) _windTurnSpeed = 0f;
            if (_windHeightScale < 0f) _windHeightScale = 0f;
            if (_trampleRadius < 0.1f) _trampleRadius = 0.1f;
            if (_trampleLifetimeSeconds < 0.1f) _trampleLifetimeSeconds = 0.1f;
            if (_trampleStepMeters < 0.05f) _trampleStepMeters = 0.05f;

            // Три поля ниже санитайзятся так же, как прежние (промт §5.6). Без них сила
            // приминания и доля пригибания могли остаться отрицательными: инспектор их
            // не пустит, а ассет и код — пустят.
            if (_windStrength < 0f) _windStrength = 0f;
            if (_trampleStrength < 0f) _trampleStrength = 0f;
            if (_trampleDownRatio < 0f) _trampleDownRatio = 0f;

            float need = _radiusMeters + _cellSizeMeters * 0.5f;
            if (_patchSizeMeters * 0.5f < need)
            {
                Debug.LogError(
                    "[GrassConfig] Патч " + _patchSizeMeters + " м не вмещает круг травы радиусом " +
                    _radiusMeters + " м: нужно минимум " + (need * 2f) + " м. " +
                    "Иначе вокруг героя будет проплешина. Трава не будет построена.", this);
            }

            // Предел UInt16 больше не ошибка: NativeMeshData сам выбирает UInt32, когда вершин
            // больше 65 535 (см. его Allocate). Ошибкой остаётся только выход за жёсткий предел
            // меша Unity — 4 млрд вершин недостижимо, но проверка ловит опечатку в плотности.
            long vertices = (long)CandidateCount * 3;
            if (vertices > int.MaxValue / 4L)
            {
                Debug.LogError(
                    "[GrassConfig] " + vertices + " вершин — это заведомо больше, чем принимает " +
                    "Unity. Проверьте densityPerSqm и patchSizeMeters.", this);
            }
        }
    }
}
