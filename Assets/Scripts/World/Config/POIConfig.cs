using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Настройки генерации точек интереса и их площадок.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/POIConfig", fileName = "POIConfig")]
    public class POIConfig : ScriptableObject
    {
        /// <summary>Идентификатор типа «поселение или лагерь».</summary>
        public const int TypeSettlement = 0;
        /// <summary>Идентификатор типа «вход в данж или руины».</summary>
        public const int TypeDungeon = 1;
        /// <summary>Идентификатор типа «природная достопримечательность».</summary>
        public const int TypeLandmark = 2;

        /// <summary>Размер площадок по умолчанию, если список в конфиге пуст.</summary>
        private static readonly Vector2Int[] DefaultPlatformSizes =
        {
            new Vector2Int(8, 8),
            new Vector2Int(12, 16),
            new Vector2Int(20, 20),
        };

        [Header("Размещение")]
        [Tooltip("Плотность POI на чанк")]
        [SerializeField] private float _densityPerChunk = 0.12f;
        [Tooltip("Минимальная дистанция между центрами POI в метрах")]
        [SerializeField] private float _minDistance = 25f;
        [Tooltip("Минимальный зазор между площадками соседних POI в метрах")]
        [SerializeField] private float _platformGap = 0.5f;
        [Tooltip("Допустимые размеры площадок в метрах")]
        [SerializeField] private Vector2Int[] _platformSizes;
        [Tooltip("Максимальный склон площадки в градусах")]
        [Range(0f, 45f)]
        [SerializeField] private float _maxSlopeDegrees = 12f;
        [Tooltip("Запас над уровнем воды: центр и углы площадки не ниже waterLevel + это значение")]
        [SerializeField] private float _waterMargin = 2f;
        [Tooltip("Предполагаемый размер чанка для проверки инварианта площадок")]
        [SerializeField] private int _assumedChunkSize = 64;
        [Header("Типы")]
        [Tooltip("Типы POI: индекс совпадает с POI.TypeId")]
        [SerializeField] private POIType[] _types;
        [Tooltip("Не подменять типы по умолчанию: нужно тестам и внешним наборам типов")]
        [SerializeField] private bool _keepTypes;
        [Header("Визуал и здания")]
        [Tooltip("Префаб маркера для NullBuildingSpawner")]
        [SerializeField] private GameObject _markerPrefab;
        [Tooltip("Конфиги зданий, которые ставит внешний BuildingSpawner")]
        [SerializeField] private BuildingConfig[] _buildingConfigs;
        /// <summary>Плотность POI на чанк.</summary>
        public float DensityPerChunk => _densityPerChunk;
        /// <summary>Минимальная дистанция между центрами POI в метрах.</summary>
        public float MinDistance => _minDistance;
        /// <summary>Минимальный зазор между площадками соседних POI в метрах.</summary>
        public float PlatformGap => _platformGap;
        /// <summary>Допустимые размеры площадок; при пустом списке отдаёт набор по умолчанию.</summary>
        public Vector2Int[] PlatformSizes =>
            _platformSizes != null && _platformSizes.Length > 0 ? _platformSizes : DefaultPlatformSizes;
        /// <summary>Максимальный склон площадки в градусах.</summary>
        public float MaxSlopeDegrees => _maxSlopeDegrees;
        /// <summary>Запас над уровнем воды для центра и углов площадки, метры.</summary>
        public float WaterMargin => _waterMargin;
        /// <summary>Типы POI; при пустом списке отдаёт три типа по умолчанию.</summary>
        public POIType[] Types => _types != null && _types.Length > 0 ? _types : DefaultTypes;
        /// <summary>Префаб маркера POI.</summary>
        public GameObject MarkerPrefab => _markerPrefab;
        /// <summary>Конфиги зданий для внешнего спавнера.</summary>
        public BuildingConfig[] BuildingConfigs => _buildingConfigs;

        /// <summary>Типы POI по умолчанию: поселение, данж, достопримечательность.</summary>
        private static readonly POIType[] DefaultTypes = BuildDefaultTypes();

        /// <summary>Создаёт набор типов по умолчанию: поселение, данж, достопримечательность.</summary>
        private static POIType[] BuildDefaultTypes()
        {
            var types = new POIType[3];
            types[TypeSettlement] = new POIType(null, 3f);
            types[TypeDungeon] = new POIType(null, 2f);
            types[TypeLandmark] = new POIType(null, 1f);
            return types;
        }

        /// <summary>Проверяет инвариант max(platformSize) меньше или равно chunkSize / 2; не бросает исключений.</summary>
        private void OnValidate()
        {
            if (_minDistance < 1f) _minDistance = 1f;
            if (_densityPerChunk < 0f) _densityPerChunk = 0f;
            if (_assumedChunkSize < 2) _assumedChunkSize = 2;
            if (_platformGap < 0f) _platformGap = 0f;
            if (_waterMargin < 0f) _waterMargin = 0f;

            if (_platformSizes == null) _platformSizes = DefaultPlatformSizes;
            if (!_keepTypes && (_types == null || _types.Length == 0)) _types = DefaultTypes;

            int limit = _assumedChunkSize / 2;
            for (int i = 0; i < _platformSizes.Length; i++)
            {
                Vector2Int size = _platformSizes[i];
                if (size.x > limit || size.y > limit)
                {
                    Debug.LogError(
                        $"[POIConfig] Площадка {size.x}x{size.y} больше половины чанка ({limit} м). " +
                        "Окно 3x3 чанков не накроет все площадки, будут швы на границах. " +
                        "Уменьши platformSizes или увеличь chunkSize.", this);
                }
            }
        }
    }

    /// <summary>Тип POI: какое здание ставит внешний спавнер и насколько охотно к нему ведут дороги.</summary>
    [Serializable]
    public struct POIType
    {
        [Tooltip("Конфиг здания для BuildingSpawner, может быть пустым")]
        [SerializeField] private BuildingConfig _buildingConfig;
        [Tooltip("Приоритет дороги: больше значение — охотнее соединяем с соседями")]
        [Min(0f)]
        [SerializeField] private float _roadPriority;

        /// <summary>Создаёт описание типа POI.</summary>
        public POIType(BuildingConfig buildingConfig, float roadPriority)
        {
            _buildingConfig = buildingConfig;
            _roadPriority = roadPriority;
        }

        /// <summary>Конфиг здания этого типа, может быть null.</summary>
        public BuildingConfig BuildingConfig => _buildingConfig;
        /// <summary>Приоритет дороги для M4a, больше — важнее соединить.</summary>
        public float RoadPriority => _roadPriority;
    }
}
