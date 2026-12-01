using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Настройки графа дорог, поиска пути и меша дорожного полотна.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/RoadConfig", fileName = "RoadConfig")]
    public class RoadConfig : ScriptableObject
    {
        [Header("Полотно")]
        [Tooltip("Ширина дороги в метрах")]
        [SerializeField] private float _width = 4f;
        [Tooltip("Материал дорожного полотна")]
        [SerializeField] private Material _material;
        [Tooltip("Масштаб UV вдоль пути в метрах на один повтор текстуры; 4 — повтор каждые 4 м")]
        [SerializeField] private float _uvScale = 4f;
        [Tooltip("Множитель UV: X — вдоль пути (обычно 1), Y — поперёк, на ширину полотна")]
        [SerializeField] private Vector2 _uvTiling = new Vector2(1f, 1f);
        [Tooltip("Подъём полотна над рельефом в метрах: защита от z-fight с террейном")]
        [SerializeField] private float _yOffset = 0.05f;
        [Tooltip("Подъём дороги с НЕЧЁТНОЙ парой идентификаторов POI: разводит пересечения вне площадок, " +
                 "которые boolean-операциями не обрабатываются")]
        [SerializeField] private float _crossingYOffset = 0.02f;
        [Tooltip("Создавать MeshCollider дороги")]
        [SerializeField] private bool _colliderEnabled;
        [Tooltip("Итераций сглаживания пути")]
        [Range(0, 4)]
        [SerializeField] private int _smoothingIterations = 2;
        [Header("Граф")]
        [Tooltip("Максимальная длина ребра триангуляции в метрах. Подобрано замером: при плотности POI, " +
                 "которую даёт POIConfig (densityPerChunk 0.12, minDistance 25), средняя дистанция до " +
                 "соседа на реальном мире — 92 м. При 80 м фильтр выбрасывал почти все рёбра: MST терял " +
                 "треть POI (13 из 30 изолированы), и перекрёстков не появлялось вообще. При 120 м " +
                 "изолированных 3 из 30 и развилки есть.")]
        [SerializeField] private float _maxEdgeLength = 120f;
        [Tooltip("Минимальная длина ребра в метрах: короче — шум триангуляции")]
        [SerializeField] private float _minEdgeLength = 4f;
        [Tooltip("Доля дополнительных не-MST рёбер для развилок")]
        [Range(0f, 0.5f)]
        [SerializeField] private float _extraEdgePercent = 0.2f;
        [Tooltip("Минимальный интервал между пересчётами графа в секундах")]
        [SerializeField] private float _rebuildInterval = 0.5f;
        [Tooltip("Бюджет одного пересчёта графа в миллисекундах на 100 POI, справочно")]
        [SerializeField] private float _rebuildBudgetMs = 2f;
        [Header("Стоимость пути")]
        [Tooltip("Максимальный проходимый склон в градусах")]
        [Range(0f, 60f)]
        [SerializeField] private float _maxSlopeDegrees = 30f;
        [Tooltip("Стоимость прохода по воде")]
        [SerializeField] private float _waterCost = 50f;
        [Tooltip("Множитель стоимости за превышение склона")]
        [SerializeField] private float _slopeCostMultiplier = 4f;
        [Tooltip("Множитель стоимости прохода по лесу")]
        [SerializeField] private float _forestCostMultiplier = 1.8f;
        [Header("Поиск пути")]
        [Tooltip("Множитель эвристики A*: 1.0 — путь оптимален, больше — быстрее, но путь не оптимален")]
        [Range(1f, 3f)]
        [SerializeField] private float _heuristicWeight = 1f;
        [Tooltip("Предел итераций A* и предел размера сетки: защита от бесконечного поиска")]
        [SerializeField] private int _maxIterations = 200000;
        [Tooltip("Расширение локальной сетки пути вокруг пары POI, клеток с каждой стороны")]
        [Range(0, 64)]
        [SerializeField] private int _gridPadding = 8;
        [Header("Планировщик путей")]
        [Tooltip("Число фоновых воркеров расчёта путей. Больше 4 не ставить: стриминг уже занимает " +
                 "до processorCount-1 потоков, и воркеры дорог начнут с ним конкурировать")]
        [Range(1, 4)]
        [SerializeField] private int _pathWorkerCount = 2;
        [Tooltip("Бюджет запуска задач путей на кадр в миллисекундах. Оценка по среднему времени " +
                 "последних задач с запасом ×2: прервать фоновую задачу на середине нельзя")]
        [Range(0.2f, 8f)]
        [SerializeField] private float _pathBudgetMs = 2f;
        [Tooltip("Предел числа путей в кэше планировщика. Мир стримится бесконечно, и без предела " +
                 "кэш вырос бы на весь пройденный путь игрока")]
        [Range(32, 4096)]
        [SerializeField] private int _pathCacheLimit = 256;
        /// <summary>Ширина дороги в метрах.</summary>
        public float Width => _width;
        /// <summary>Материал дорожного полотна.</summary>
        public Material Material => _material;
        /// <summary>Масштаб UV дороги: метров пути на один повтор текстуры вдоль полотна.</summary>
        public float UvScale => _uvScale;
        /// <summary>Множитель UV: X — вдоль пути, Y — поперёк полотна.</summary>
        public Vector2 UvTiling => _uvTiling;
        /// <summary>Подъём полотна над рельефом в метрах.</summary>
        public float YOffset => _yOffset;
        /// <summary>Подъём дороги для разведения пересечений вне площадок POI.</summary>
        public float CrossingYOffset => _crossingYOffset;
        /// <summary>Создавать ли MeshCollider дороги.</summary>
        public bool ColliderEnabled => _colliderEnabled;
        /// <summary>Число итераций сглаживания пути.</summary>
        public int SmoothingIterations => _smoothingIterations;
        /// <summary>Максимальная длина ребра графа в метрах.</summary>
        public float MaxEdgeLength => _maxEdgeLength;
        /// <summary>Минимальная длина ребра графа в метрах.</summary>
        public float MinEdgeLength => _minEdgeLength;
        /// <summary>Доля дополнительных не-MST рёбер.</summary>
        public float ExtraEdgePercent => _extraEdgePercent;
        /// <summary>Минимальный интервал между пересчётами графа в секундах.</summary>
        public float RebuildInterval => _rebuildInterval;
        /// <summary>Бюджет одного пересчёта графа в миллисекундах на 100 POI, справочно.</summary>
        public float RebuildBudgetMs => _rebuildBudgetMs;
        /// <summary>Максимальный проходимый склон в градусах.</summary>
        public float MaxSlopeDegrees => _maxSlopeDegrees;
        /// <summary>Стоимость прохода по воде.</summary>
        public float WaterCost => _waterCost;
        /// <summary>Множитель стоимости на склоне.</summary>
        public float SlopeCostMultiplier => _slopeCostMultiplier;
        /// <summary>Множитель стоимости в лесу.</summary>
        public float ForestCostMultiplier => _forestCostMultiplier;
        /// <summary>Множитель октильной эвристики A*.</summary>
        public float HeuristicWeight => _heuristicWeight;
        /// <summary>Предел итераций A*; <see cref="int.MaxValue"/> отключает проверку бюджета итераций.</summary>
        public int MaxIterations => _maxIterations;
        /// <summary>Расширение локальной сетки пути вокруг пары POI в клетках.</summary>
        public int GridPadding => _gridPadding;
        /// <summary>Число фоновых воркеров расчёта путей.</summary>
        public int PathWorkerCount => _pathWorkerCount;
        /// <summary>Бюджет запуска задач путей на кадр в миллисекундах.</summary>
        public float PathBudgetMs => _pathBudgetMs;
        /// <summary>Предел числа путей в кэше планировщика.</summary>
        public int PathCacheLimit => _pathCacheLimit;

        /// <summary>Держит длины рёбер в разумных пределах, чтобы конфиг нельзя было сломать инспектором.</summary>
        private void OnValidate()
        {
            if (_maxEdgeLength < 0f) _maxEdgeLength = 0f;
            if (_minEdgeLength < 0f) _minEdgeLength = 0f;
            if (_minEdgeLength > _maxEdgeLength) _minEdgeLength = _maxEdgeLength;
            if (_rebuildInterval < 0f) _rebuildInterval = 0f;
            if (_rebuildBudgetMs < 0f) _rebuildBudgetMs = 0f;
            if (_width < 0f) _width = 0f;
            if (_uvScale < 0.001f) _uvScale = 0.001f;
            if (_uvTiling.x < 0f) _uvTiling.x = 0f;
            if (_uvTiling.y < 0f) _uvTiling.y = 0f;
            if (_yOffset < 0f) _yOffset = 0f;
            if (_crossingYOffset < 0f) _crossingYOffset = 0f;
            if (_waterCost < 1f) _waterCost = 1f;
            if (_forestCostMultiplier < 1f) _forestCostMultiplier = 1f;
            if (_heuristicWeight < 1f) _heuristicWeight = 1f;
            if (_gridPadding < 0) _gridPadding = 0;
            if (_pathWorkerCount < 1) _pathWorkerCount = 1;
            if (_pathWorkerCount > 4) _pathWorkerCount = 4;
            if (_pathBudgetMs < 0.2f) _pathBudgetMs = 0.2f;
            if (_pathBudgetMs > 8f) _pathBudgetMs = 8f;
            if (_pathCacheLimit < 32) _pathCacheLimit = 32;
        }
    }
}
