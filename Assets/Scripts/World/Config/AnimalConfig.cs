using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Настройки спавна и деспавна животных по чанкам.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/AnimalConfig", fileName = "AnimalConfig")]
    public class AnimalConfig : ScriptableObject
    {
        [Header("Спавн")]
        [Tooltip("Максимум животных на чанк; кандидаты отсеиваются по воде, склону, POI и дистанции до игрока")]
        [SerializeField] private int _maxPerChunk = 4;
        [Tooltip("Радиус от центра чанка, внутри которого животное вообще ставится: у кромки чанк может выгрузиться")]
        [SerializeField] private float _spawnRadius = 32f;
        [Tooltip("Дистанция до игрока, ближе которой животные не спавнятся: не должны появляться в лицо")]
        [SerializeField] private float _minDistanceToPlayer = 20f;
        [Tooltip("Максимальный склон в градусах, на котором стоит животное: на скалах их нет")]
        [Range(0f, 90f)]
        [SerializeField] private float _maxSlopeDegrees = 30f;
        [Tooltip("Префабы животных по индексу биома; пустой список биома означает «животных в биоме нет»")]
        [SerializeField] private PrefabWithWeight[] _biomeAnimalPrefabs;
        [Header("Деспавн")]
        [Tooltip("Дистанция от игрока, дальше которой животное возвращается в пул")]
        [SerializeField] private float _despawnDistance = 80f;
        [Tooltip("Сколько объектов держать в пуле свободными; сверх лимита объект уничтожается")]
        [SerializeField] private int _poolCapacity = 64;

        /// <summary>Максимум животных на чанк.</summary>
        public int MaxPerChunk => _maxPerChunk;
        /// <summary>Радиус расстановки животных вокруг центра чанка.</summary>
        public float SpawnRadius => _spawnRadius;
        /// <summary>Минимальная дистанция до игрока при спавне.</summary>
        public float MinDistanceToPlayer => _minDistanceToPlayer;
        /// <summary>Максимальный склон в градусах, на котором стоит животное.</summary>
        public float MaxSlopeDegrees => _maxSlopeDegrees;
        /// <summary>Префабы животных по биомам.</summary>
        public PrefabWithWeight[] BiomeAnimalPrefabs => _biomeAnimalPrefabs;
        /// <summary>Дистанция деспавна от игрока.</summary>
        public float DespawnDistance => _despawnDistance;
        /// <summary>Предел накопления свободных объектов в пуле.</summary>
        public int PoolCapacity => _poolCapacity;

        /// <summary>Правит значения, которые иначе сломали бы спавн: ноль животных или нулевой пул.</summary>
        private void OnValidate()
        {
            if (_maxPerChunk < 0) _maxPerChunk = 0;
            if (_minDistanceToPlayer < 0f) _minDistanceToPlayer = 0f;
            if (_despawnDistance < _minDistanceToPlayer) _despawnDistance = _minDistanceToPlayer;
            if (_spawnRadius <= 0f) _spawnRadius = 1f;
            if (_poolCapacity < 1) _poolCapacity = 1;

            PrefabWithWeight[] prefabs = _biomeAnimalPrefabs;
            if (prefabs == null) return;

            for (int i = 0; i < prefabs.Length; i++)
            {
                if (prefabs[i].Weight < 0f) prefabs[i].Weight = 0f;
                if (prefabs[i].MaxScale < prefabs[i].MinScale) prefabs[i].MaxScale = prefabs[i].MinScale;
            }
        }
    }
}
