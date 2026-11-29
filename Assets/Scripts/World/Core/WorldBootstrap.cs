using System;
using UnityEngine;

#pragma warning disable CS0169, CS0414 // поля заполняются реализацией M1..M5
namespace DarkCrossroad.World
{
    /// <summary>Единственная точка входа: собирает подсистемы мира в правильном порядке.</summary>
    public class WorldBootstrap : MonoBehaviour
    {
        [Header("Конфиги")]
        [SerializeField] private WorldConfig _worldConfig;
        [SerializeField] private POIConfig _poiConfig;
        [SerializeField] private RoadConfig _roadConfig;
        [SerializeField] private AnimalConfig _animalConfig;
        [SerializeField] private VegetationConfig _vegetationConfig;
        [Header("Подсистемы")]
        [SerializeField] private ChunkManager _chunkManager;
        [SerializeField] private VegetationSpawner _vegetationSpawner;
        [SerializeField] private AnimalSpawner _animalSpawner;
        [SerializeField] private BuildingSpawner _buildingSpawner;
        [Header("Цель стриминга")]
        [SerializeField] private Transform _target;

        private POIManager _poiManager;
        private RoadNetwork _roadNetwork;
        private HeightField _heightField;

        /// <summary>Готовность всех подсистем мира к работе.</summary>
        public bool IsReady { get; private set; }
        /// <summary>Источник истины о высоте, собранный при инициализации.</summary>
        public HeightField HeightField => _heightField;

        /// <summary>Порядок инициализации: HeightField, POIManager, RoadNetwork, VegetationSpawner, ChunkManager, AnimalSpawner.</summary>
        private void Awake()
        {
            if (_worldConfig == null)
            {
                Debug.LogError("WorldBootstrap: не задан WorldConfig, мир не будет сгенерирован", this);
                return;
            }

            BiomeConfig[] biomes = _worldConfig.BiomeConfigs;
            if (biomes == null || biomes.Length == 0)
            {
                Debug.LogError("WorldBootstrap: в WorldConfig не задан ни один BiomeConfig", this);
                return;
            }

            _heightField = new HeightField();
            _heightField.Initialize(_worldConfig, biomes);

            // POIManager, RoadNetwork, VegetationSpawner и AnimalSpawner остаются заглушками
            // до своих milestone: их отсутствие не должно ломать стриминг террейна.
            if (_target == null) _target = transform;

            if (_chunkManager != null)
            {
                _chunkManager.Initialize(_worldConfig, biomes, _poiConfig, _poiManager, _target);
            }
            else
            {
                Debug.LogError("WorldBootstrap: не задан ChunkManager", this);
                return;
            }

            // Растительность подключается к готовому менеджеру: чанки, применённые до этого,
            // останутся без инстансов до ближайшей перезагрузки, поэтому порядок обязателен.
            if (_vegetationSpawner != null && _vegetationConfig != null)
            {
                _vegetationSpawner.Initialize(_worldConfig, _vegetationConfig, biomes, _heightField);
                _vegetationSpawner.SetColliderFocus(_target);
                _chunkManager.SetVegetationSpawner(_vegetationSpawner);
            }
            else if (_vegetationSpawner != null)
            {
                Debug.LogError("WorldBootstrap: у VegetationSpawner не задан VegetationConfig", this);
            }

            IsReady = true;
        }

        /// <summary>Полный пересбор мира с текущим сидом.</summary>
        public void Regenerate() => throw new NotImplementedException("M5");
        /// <summary>Включает или выключает коллайдеры растительности.</summary>
        public void ToggleColliders(bool enabled) => throw new NotImplementedException("M5");
    }
}
