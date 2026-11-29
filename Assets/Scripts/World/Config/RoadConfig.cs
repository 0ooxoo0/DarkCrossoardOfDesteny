using UnityEngine;

#pragma warning disable CS0414 // поля читаются реализацией M4a..M4c, скелет без логики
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
        [Tooltip("Масштаб UV вдоль и поперёк пути")]
        [SerializeField] private float _uvScale = 0.1f;
        [Tooltip("Итераций сглаживания пути")]
        [Range(0, 4)]
        [SerializeField] private int _smoothingIterations = 2;
        [Header("Граф")]
        [Tooltip("Максимальная длина ребра триангуляции в метрах")]
        [SerializeField] private float _maxEdgeLength = 80f;
        [Tooltip("Доля дополнительных не-MST рёбер для развилок")]
        [Range(0f, 0.5f)]
        [SerializeField] private float _extraEdgePercent = 0.2f;
        [Header("Стоимость пути")]
        [Tooltip("Максимальный проходимый склон в градусах")]
        [Range(0f, 60f)]
        [SerializeField] private float _maxSlopeDegrees = 30f;
        [Tooltip("Стоимость прохода по воде")]
        [SerializeField] private float _waterCost = 50f;
        [Tooltip("Множитель стоимости за превышение склона")]
        [SerializeField] private float _slopeCostMultiplier = 4f;
        [Tooltip("Множитель стоимости прохода по лесу")]
        [SerializeField] private float _forestCostMultiplier = 2f;
        /// <summary>Ширина дороги в метрах.</summary>
        public float Width => _width;
        /// <summary>Материал дорожного полотна.</summary>
        public Material Material => _material;
        /// <summary>Масштаб UV дороги.</summary>
        public float UvScale => _uvScale;
        /// <summary>Число итераций сглаживания пути.</summary>
        public int SmoothingIterations => _smoothingIterations;
        /// <summary>Максимальная длина ребра графа в метрах.</summary>
        public float MaxEdgeLength => _maxEdgeLength;
        /// <summary>Доля дополнительных не-MST рёбер.</summary>
        public float ExtraEdgePercent => _extraEdgePercent;
        /// <summary>Максимальный проходимый склон в градусах.</summary>
        public float MaxSlopeDegrees => _maxSlopeDegrees;
        /// <summary>Стоимость прохода по воде.</summary>
        public float WaterCost => _waterCost;
        /// <summary>Множитель стоимости на склоне.</summary>
        public float SlopeCostMultiplier => _slopeCostMultiplier;
        /// <summary>Множитель стоимости в лесу.</summary>
        public float ForestCostMultiplier => _forestCostMultiplier;
    }
}
