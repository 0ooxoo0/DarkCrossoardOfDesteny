using System;
using UnityEngine;

#pragma warning disable CS0414 // поля читаются реализацией M3..M4, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Настройки генерации точек интереса и их площадок.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/POIConfig", fileName = "POIConfig")]
    public class POIConfig : ScriptableObject
    {
        [Header("Размещение")]
        [Tooltip("Плотность POI на чанк")]
        [SerializeField] private float _densityPerChunk = 0.12f;
        [Tooltip("Минимальная дистанция между POI в метрах")]
        [SerializeField] private float _minDistance = 25f;
        [Tooltip("Допустимые размеры площадок в метрах")]
        [SerializeField] private Vector2Int[] _platformSizes;
        [Tooltip("Максимальный склон площадки в градусах")]
        [Range(0f, 45f)]
        [SerializeField] private float _maxSlopeDegrees = 12f;
        [Tooltip("Предполагаемый размер чанка для проверки инварианта площадок")]
        [SerializeField] private int _assumedChunkSize = 64;
        [Header("Визуал и здания")]
        [Tooltip("Префаб маркера для NullBuildingSpawner")]
        [SerializeField] private GameObject _markerPrefab;
        [Tooltip("Конфиги зданий, которые ставит внешний BuildingSpawner")]
        [SerializeField] private BuildingConfig[] _buildingConfigs;
        /// <summary>Плотность POI на чанк.</summary>
        public float DensityPerChunk => _densityPerChunk;
        /// <summary>Минимальная дистанция между POI в метрах.</summary>
        public float MinDistance => _minDistance;
        /// <summary>Допустимые размеры площадок.</summary>
        public Vector2Int[] PlatformSizes => _platformSizes;
        /// <summary>Максимальный склон площадки в градусах.</summary>
        public float MaxSlopeDegrees => _maxSlopeDegrees;
        /// <summary>Префаб маркера POI.</summary>
        public GameObject MarkerPrefab => _markerPrefab;
        /// <summary>Конфиги зданий для внешнего спавнера.</summary>
        public BuildingConfig[] BuildingConfigs => _buildingConfigs;
        /// <summary>Проверяет инвариант max(platformSize) меньше или равно chunkSize / 2; не бросает исключений.</summary>
        private void OnValidate()
        {
            if (_minDistance < 1f) _minDistance = 1f;
            if (_densityPerChunk < 0f) _densityPerChunk = 0f;
            if (_assumedChunkSize < 2) _assumedChunkSize = 2;

            if (_platformSizes == null) return;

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
}
