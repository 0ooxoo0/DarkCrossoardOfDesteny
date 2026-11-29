using UnityEngine;

#pragma warning disable CS0414 // поля читаются реализацией M5, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Настройки спавна и деспавна животных по чанкам.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/AnimalConfig", fileName = "AnimalConfig")]
    public class AnimalConfig : ScriptableObject
    {
        [Header("Спавн")]
        [Tooltip("Максимум животных на чанк")]
        [SerializeField] private int _maxPerChunk = 3;
        [Tooltip("Радиус разброса точки спавна внутри чанка")]
        [SerializeField] private float _spawnRadius = 24f;
        [Tooltip("Префабы животных по биомам, индекс = BiomeId")]
        [SerializeField] private PrefabWithWeight[] _biomeAnimalPrefabs;
        [Header("Деспавн")]
        [Tooltip("Дистанция от игрока, дальше которой животное возвращается в пул")]
        [SerializeField] private float _despawnDistance = 120f;
        /// <summary>Максимум животных на чанк.</summary>
        public int MaxPerChunk => _maxPerChunk;
        /// <summary>Радиус разброса точки спавна.</summary>
        public float SpawnRadius => _spawnRadius;
        /// <summary>Префабы животных по биомам.</summary>
        public PrefabWithWeight[] BiomeAnimalPrefabs => _biomeAnimalPrefabs;
        /// <summary>Дистанция деспавна от игрока.</summary>
        public float DespawnDistance => _despawnDistance;
    }
}
