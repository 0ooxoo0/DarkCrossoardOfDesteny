using System;
using UnityEngine;

#pragma warning disable CS0067, CS0414 // событие и поля читаются реализацией M5, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Спавн и деспавн животных по загруженным чанкам с пулом объектов.</summary>
    public class AnimalSpawner : MonoBehaviour
    {
        [Header("Настройки")]
        [Tooltip("Конфиг животных")]
        [SerializeField] private AnimalConfig _animalConfig;
        [Tooltip("Сколько животных сейчас живо, для HUD")]
        [SerializeField] private int _aliveCount;
        /// <summary>Событие спавна животного, для внешнего AI.</summary>
        public event Action<GameObject> OnAnimalSpawned;
        /// <summary>Событие деспавна животного, для внешнего AI.</summary>
        public event Action<GameObject> OnAnimalDespawned;
        /// <summary>Число живых животных для HUD.</summary>
        public int AliveCount => _aliveCount;
        /// <summary>Готовит пул объектов и таблицу префабов по биомам.</summary>
        public void Initialize(WorldConfig cfg, AnimalConfig acfg, BiomeConfig[] biomes, HeightField height) => throw new NotImplementedException("M5");
        /// <summary>Спавнит и деспавнит животных по дистанции до игрока.</summary>
        public void Tick(Vector3 playerPosition) => throw new NotImplementedException("M5");
        /// <summary>Возвращает всех животных в пул при пересборке мира.</summary>
        public void ReleaseAll() => throw new NotImplementedException("M5");
    }
}
