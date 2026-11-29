using UnityEngine;

#pragma warning disable CS0414 // поля читаются реализацией M2..M5, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Настройки одного биома: цвета, масштаб рельефа, растительность, отсев.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/BiomeConfig", fileName = "BiomeConfig")]
    public class BiomeConfig : ScriptableObject
    {
        /// <summary>Идентификатор биома Elven.</summary>
        public const int IdElven = 0;
        /// <summary>Идентификатор биома Plains.</summary>
        public const int IdPlains = 1;
        /// <summary>Идентификатор биома Mountains.</summary>
        public const int IdMountains = 2;
        /// <summary>Идентификатор биома Swamp.</summary>
        public const int IdSwamp = 3;
        /// <summary>Идентификатор биома DarkFantasy.</summary>
        public const int IdDarkFantasy = 4;
        /// <summary>Число биомов стартового набора.</summary>
        public const int IdCount = 5;

        [Header("Идентификация")]
        [Tooltip("Числовой идентификатор биома, совпадает с индексом в WorldConfig")]
        [SerializeField] private int _id;
        [Tooltip("Отображаемое имя биома")]
        [SerializeField] private string _displayName = "Biome";
        [Header("Цвета")]
        [Tooltip("Цвет земли, умножается на вес биома")]
        [SerializeField] private Color _vertexColorGround = Color.white;
        [Tooltip("Цвет скал на крутых склонах")]
        [SerializeField] private Color _vertexColorRock = Color.gray;
        [Header("Рельеф")]
        [Tooltip("Множитель высоты для этого биома")]
        [SerializeField] private float _mountainScale = 1f;
        [Tooltip("Дополнительный множитель высоты в низинах")]
        [SerializeField] private float _swampScale = 1f;
        [Header("Растительность")]
        [Tooltip("Префабы растительности биома с весами")]
        [SerializeField] private PrefabWithWeight[] _vegetation;
        [Tooltip("Плотность растительности на чанк")]
        [SerializeField] private float _densityPerChunk = 40f;
        [Tooltip("Минимальный склон в градусах, с которого появляются деревья")]
        [Range(0f, 90f)]
        [SerializeField] private float _minSlopeForTrees = 35f;
        [Tooltip("Максимальный склон в градусах, на котором ещё ставятся камни")]
        [Range(0f, 90f)]
        [SerializeField] private float _maxSlopeForRocks = 45f;
        [Header("Отсев")]
        [Tooltip("Радиус запрета растительности вокруг дорог")]
        [SerializeField] private float _roadAvoidanceRadius = 6f;
        [Tooltip("Радиус запрета растительности вокруг площадок POI")]
        [SerializeField] private float _poiAvoidanceRadius = 3f;
        [Tooltip("Полоса над уровнем воды, внутри которой растительность не ставится")]
        [SerializeField] private float _waterAvoidanceBand = 1.5f;
        [Header("Животные")]
        [Tooltip("Префабы животных биома с весами")]
        [SerializeField] private PrefabWithWeight[] _animalPrefabs;
        /// <summary>Числовой идентификатор биома.</summary>
        public int Id => _id;
        /// <summary>Отображаемое имя биома.</summary>
        public string DisplayName => _displayName;
        /// <summary>Цвет земли биома.</summary>
        public Color VertexColorGround => _vertexColorGround;
        /// <summary>Цвет скал биома.</summary>
        public Color VertexColorRock => _vertexColorRock;
        /// <summary>Множитель высоты биома.</summary>
        public float MountainScale => _mountainScale;
        /// <summary>Множитель высоты в низинах.</summary>
        public float SwampScale => _swampScale;
        /// <summary>Префабы растительности биома.</summary>
        public PrefabWithWeight[] Vegetation => _vegetation;
        /// <summary>Плотность растительности на чанк.</summary>
        public float DensityPerChunk => _densityPerChunk;
        /// <summary>Минимальный склон для деревьев в градусах.</summary>
        public float MinSlopeForTrees => _minSlopeForTrees;
        /// <summary>Максимальный склон для камней в градусах.</summary>
        public float MaxSlopeForRocks => _maxSlopeForRocks;
        /// <summary>Радиус запрета растительности у дорог.</summary>
        public float RoadAvoidanceRadius => _roadAvoidanceRadius;
        /// <summary>Радиус запрета растительности у POI.</summary>
        public float PoiAvoidanceRadius => _poiAvoidanceRadius;
        /// <summary>Полоса над уровнем воды, внутри которой растительность не ставится.</summary>
        public float WaterAvoidanceBand => _waterAvoidanceBand;
        /// <summary>Префабы животных биома.</summary>
        public PrefabWithWeight[] AnimalPrefabs => _animalPrefabs;

        /// <summary>Приводит диапазоны масштаба и плотность в допустимый вид; исключений не бросает.</summary>
        private void OnValidate()
        {
            if (_densityPerChunk < 0f) _densityPerChunk = 0f;
            if (_waterAvoidanceBand < 0f) _waterAvoidanceBand = 0f;
            if (_roadAvoidanceRadius < 0f) _roadAvoidanceRadius = 0f;
            if (_poiAvoidanceRadius < 0f) _poiAvoidanceRadius = 0f;
            Sanitize(_vegetation);
            Sanitize(_animalPrefabs);
        }

        /// <summary>Исправляет вес и диапазон масштаба в наборе префабов.</summary>
        private static void Sanitize(PrefabWithWeight[] prefabs)
        {
            if (prefabs == null) return;

            for (int i = 0; i < prefabs.Length; i++)
            {
                if (prefabs[i].Weight < 0f) prefabs[i].Weight = 0f;
                if (prefabs[i].MaxScale < prefabs[i].MinScale) prefabs[i].MaxScale = prefabs[i].MinScale;
            }
        }
    }
}
