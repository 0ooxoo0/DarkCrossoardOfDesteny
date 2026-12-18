using System;
using UnityEngine;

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
        [Tooltip("Конфиг травы; пусто — трава не строится")]
        [SerializeField] private GrassConfig _grassConfig;
        [Header("Подсистемы")]
        [SerializeField] private ChunkManager _chunkManager;
        [SerializeField] private VegetationSpawner _vegetationSpawner;
        [Tooltip("Трава вокруг героя; ей нужны GrassConfig и HeightField")]
        [SerializeField] private GrassSpawner _grassSpawner;
        [SerializeField] private AnimalSpawner _animalSpawner;
        [SerializeField] private BuildingSpawner _buildingSpawner;
        [Tooltip("Полотно дорог: строится по событию пересчёта графа")]
        [SerializeField] private RoadRenderer _roadRenderer;
        [Tooltip("Плоскость воды: подписывается на ту же цель, что и стриминг чанков")]
        [SerializeField] private WaterFollower _waterFollower;
        [Tooltip("Отладочный HUD сцены AutoMap: получает POI для Gizmos границ площадок")]
        [SerializeField] private WorldDebugHUD _debugHud;
        [Header("Цель стриминга")]
        [SerializeField] private Transform _target;

        private POIManager _poiManager;
        private RoadNetwork _roadNetwork;
        private RoadPathPlanner _pathPlanner;
        private HeightField _heightField;
        private BiomeConfig[] _biomes;
        private StaticObstacleMap _obstacles;

        /// <summary>Последний собранный мир: через него движение находит HeightField и карту препятствий.</summary>
        public static WorldBootstrap Active { get; private set; }

        /// <summary>
        /// Готовность всех подсистем мира. Выводится из фактического состояния подсистем, а не из флага:
        /// флаг-автосвойство Unity сериализует, и при перезагрузке домена (правка скрипта в play mode)
        /// он восстанавливается как true, тогда как HeightField — обычный C#-объект и становится null.
        /// </summary>
        public bool IsReady => _heightField != null && _chunkManager != null && _chunkManager.IsInitialized;
        /// <summary>Источник истины о высоте, собранный при инициализации.</summary>
        public HeightField HeightField => _heightField;
        /// <summary>Граф дорог мира; null, если RoadConfig не задан. Читают отладка и M4b/M4c.</summary>
        public RoadNetwork RoadNetwork => _roadNetwork;
        /// <summary>Планировщик путей дорог; null, если RoadConfig не задан. Читает HUD и тесты.</summary>
        public RoadPathPlanner PathPlanner => _pathPlanner;
        /// <summary>Конфиг мира: нужен траве для сида, воды и потолка высоты.</summary>
        public WorldConfig WorldConfig => _worldConfig;
        /// <summary>Биомы мира: нужны траве для весов и цветов земли.</summary>
        public BiomeConfig[] Biomes => _biomes;
        /// <summary>Конфиг травы; null, если трава не настроена.</summary>
        public GrassConfig GrassConfig => _grassConfig;
        /// <summary>Цель стриминга: вокруг неё строится трава и следом идёт вода.</summary>
        public Transform Target => _target;
        /// <summary>Менеджер точек интереса; null, если POIConfig не задан.</summary>
        public POIManager PoiManager => _poiManager;
        /// <summary>Конфиг дорог: полотну нужен материал и параметры UV; null, если он не задан.</summary>
        public RoadConfig RoadConfig => _roadConfig;
        /// <summary>Единая карта статических препятствий без коллайдеров.</summary>
        public StaticObstacleMap Obstacles => _obstacles;

        /// <summary>Порядок инициализации: HeightField, POIManager, RoadNetwork, VegetationSpawner, ChunkManager, AnimalSpawner.</summary>
        private void Awake()
        {
            Active = this;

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

            // Биомы сохраняются в поле: их читают трава (веса и цвета земли) и отладочные панели.
            _biomes = biomes;

            // Карта препятствий общая и очищается на старте мира: статика прошлой сцены не должна
            // блокировать новую. Алтари и POI регистрируются позже, в Start, уже после очистки.
            _obstacles = StaticObstacleMap.Shared;
            _obstacles.Clear();

            _heightField = new HeightField();
            _heightField.Initialize(_worldConfig, biomes);

            // Порядок обязателен (PROJECT_CONTEXT §4.5): HeightField без POI → POIManager по базовым
            // высотам → обратная привязка. Это разрывает цикл HeightField ↔ POIManager.
            if (_poiConfig != null)
            {
                _poiManager = new POIManager();
                _poiManager.Initialize(_worldConfig.Seed, _poiConfig, _heightField, biomes);
                _heightField.BindPOISource(_poiManager);
            }
            else
            {
                Debug.LogWarning("WorldBootstrap: не задан POIConfig, площадки и flattening отключены", this);
            }

            // RoadNetwork и AnimalSpawner остаются заглушками до своих milestone:
            // их отсутствие не должно ломать стриминг террейна.
            if (_target == null) _target = transform;

            // Граф дорог создаётся до менеджера чанков: менеджер пересчитывает его по событию
            // смены набора POI, а первый пересчёт пойдёт в первом же кадре после инициализации.
            if (_roadConfig != null && _poiManager != null)
            {
                _roadNetwork = new RoadNetwork();
                _roadNetwork.Initialize(_roadConfig);

                // Планировщик создаётся сразу после графа: он ставит задачи на его рёбра и держит
                // ОБЩИЙ кэш путей. Кэш внутри воркеров не годится — путь, посчитанный воркером №1,
                // не увидел бы воркер №2 (PROJECT_CONTEXT §4.18).
                _pathPlanner = new RoadPathPlanner();
                _pathPlanner.Initialize(_roadConfig, _heightField, _roadNetwork);
            }
            else if (_roadConfig == null)
            {
                Debug.LogWarning("WorldBootstrap: не задан RoadConfig, дороги отключены", this);
            }

            if (_chunkManager != null)
            {
                _chunkManager.Initialize(_worldConfig, biomes, _poiConfig, _poiManager, _target);
            }
            else
            {
                Debug.LogError("WorldBootstrap: не задан ChunkManager", this);
                return;
            }

            // Спавнер зданий подключается до первого применения чанков: маркеры ставятся
            // вместе с чанком, отдельного прохода по площадкам нет.
            if (_buildingSpawner != null) _chunkManager.SetBuildingSpawner(_buildingSpawner);

            if (_roadNetwork != null) _chunkManager.SetRoadNetwork(_roadNetwork, _roadConfig);
            if (_pathPlanner != null) _chunkManager.SetPathPlanner(_pathPlanner);
            if (_roadNetwork != null && _pathPlanner != null)
            {
                float roadRadius = _roadConfig != null ? _roadConfig.Width * 0.5f : 0f;
                float avoidRadius = GetMaxRoadAvoidanceRadius(biomes);
                // +margin for obstacle footprint overhang beyond instance position.
                _chunkManager.SetRoadCorridorRadius(Mathf.Max(roadRadius, avoidRadius) + 1.5f);
            }

            // Вегетация инициализируется до первого прохода чанков, чтобы уже на старте
            // отметить броски РОС для ближайших клеток и позже без дрожания дискарда.
            if (_vegetationSpawner != null && _vegetationConfig != null)
            {
                _vegetationSpawner.Initialize(_worldConfig, _vegetationConfig, biomes, _heightField);
                _vegetationSpawner.SetColliderFocus(_target);
                _vegetationSpawner.SetObstacleMap(_obstacles);

                // Исключение: площадки POI и дорожный коридор. Читается из фонового потока
                // сборки вегетации, поэтому использует только immutable/atomic снапшоты.
                if (_poiManager != null || _roadNetwork != null)
                    _vegetationSpawner.Exclusion = IsExcludedByPoiOrRoad;

                _chunkManager.SetVegetationSpawner(_vegetationSpawner);
            }
            else if (_vegetationSpawner != null)
            {
                Debug.LogError("WorldBootstrap: у VegetationSpawner не задан VegetationConfig", this);
            }

            // Животные подключаются после растительности: их спавн ждёт до событий чанков,
            // и после активации быстро заполнит область вокруг уже созданных чанков.
            if (_animalSpawner != null && _animalConfig != null)
            {
                _animalSpawner.Initialize(_worldConfig, _animalConfig, biomes, _heightField, _poiManager);
                _chunkManager.SetAnimalSpawner(_animalSpawner);
            }
            else if (_animalSpawner != null)
            {
                Debug.LogError("WorldBootstrap: у AnimalSpawner не задан AnimalConfig", this);
            }

            // Трава подключается после растительности: ей нужны готовые HeightField и биомы.
            // Трава НЕ зависит от стриминга чанков: высота берётся из HeightField, а патч снапнут
            // к мировой сетке, поэтому дыр по границе загруженных чанков не бывает.
            if (_grassSpawner != null && _grassConfig != null)
            {
                _grassSpawner.Initialize(_worldConfig, _grassConfig, biomes, _heightField, _target);
            }
            else if (_grassSpawner != null)
            {
                Debug.LogError("WorldBootstrap: у GrassSpawner не задан GrassConfig", this);
            }

            // Вода подписывается на ту же цель, что и стриминг: иначе плоскость уезжает
            // за камерой, а на дальних чанках озёра остаются без воды.
            if (_waterFollower != null)
            {
                _waterFollower.Configure(_target, _worldConfig.ChunkSize, _worldConfig.RenderRadiusChunks);
            }

            // HUD получает POI и цель стриминга: кнопка «показать границы площадок» рисует Gizmos
            // вокруг игрока, а не вокруг начала координат.
            if (_debugHud != null) _debugHud.BindPOI(_poiManager, _target);

            // Полотно дорог инициализируется последним: ему нужны готовые HeightField и граф.
            // Сам компонент подписывается на OnNetworkChanged, поэтому порядок здесь не критичен,
            // но конфиг с материалом обязан быть задан до первой сборки меша.
            if (_roadRenderer != null && _roadNetwork != null && _roadConfig != null)
            {
                _roadRenderer.Initialize(_roadConfig, _heightField, _roadNetwork, _pathPlanner);
            }
        }

        /// <summary>
        /// Полный пересбор мира с текущим сидом: освобождаются чанки, животные и растительность,
        /// после чего стриминг наполняет мир заново по текущему положению цели.
        /// </summary>
        public void Regenerate()
        {
            if (_chunkManager == null || !_chunkManager.IsInitialized)
            {
                Debug.LogWarning("WorldBootstrap: Regenerate до инициализации мира ничего не делает", this);
                return;
            }

            _chunkManager.ReleaseAll();
        }

        /// <summary>Включает или выключает коллайдеры растительности.</summary>
        public void ToggleColliders(bool enabled)
        {
            if (_vegetationSpawner == null) return;
            _vegetationSpawner.SetCollidersEnabled(enabled);
        }

        /// <summary>
        /// Точка занята площадкой POI или дорожным коридором. Нужна спавнерам,
        /// которые не должны ставить объекты на дорогу или площадку.
        /// </summary>
        public bool IsExcludedLocation(float worldX, float worldZ)
        {
            return IsExcludedByPoiOrRoad(worldX, worldZ);
        }

        /// <summary>
        /// Предикат запрета растительности: точка ближе своего радиуса запрета к площадке POI запрещена.
        /// Радиус берётся у биома площадки, поэтому предикат корректен и на стыке двух биомов.
        /// </summary>
        private bool IsExcludedByPoiOrRoad(float worldX, float worldZ)
        {
            if (IsPoiExcluded(worldX, worldZ))
                return true;

            ChunkManager cm = _chunkManager;
            return cm != null && cm.IsRoadExcluded(worldX, worldZ);
        }

        private static float GetMaxRoadAvoidanceRadius(BiomeConfig[] biomes)
        {
            float max = 0f;
            if (biomes == null) return 0f;
            for (int i = 0; i < biomes.Length; i++)
            {
                BiomeConfig biome = biomes[i];
                if (biome == null) continue;
                if (biome.RoadAvoidanceRadius > max)
                    max = biome.RoadAvoidanceRadius;
            }
            return max;
        }
        private bool IsPoiExcluded(float worldX, float worldZ)
        {
            POIManager poi = _poiManager;
            if (poi == null) return false;
            return poi.IsExcludedByPoi(worldX, worldZ, out _);
        }

        /// <summary>
        /// Отменяет фоновые задачи планировщика и освобождает его токены. Без этого незавершённые
        /// задачи продолжали бы считаться после уничтожения мира, а <see cref="CancellationTokenSource"/>
        /// остался бы неутилизированным.
        /// </summary>
        private void OnDestroy()
        {
            _pathPlanner?.Dispose();
            _pathPlanner = null;

            if (Active == this) Active = null;
        }
    }
}
