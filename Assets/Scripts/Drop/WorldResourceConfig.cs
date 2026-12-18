using UnityEngine;

/// <summary>
/// Ресурсный конфиг AutoMap: таблицы лута, префаб контейнера и параметры
/// детерминированного размещения ресурсных узлов и учебных манекенов у старта.
/// Лежит в Resources, чтобы ссылки на ассеты попали в плеер без сцены.
/// </summary>
[CreateAssetMenu(fileName = "WorldResourceConfig", menuName = "World/World Resource Config")]
public class WorldResourceConfig : ScriptableObject
{
    public const string ResourcesPath = "Cultivation/WorldResourceConfig";

    [Header("Таблицы лута")]
    [SerializeField] private LootTable plantLoot;
    [SerializeField] private LootTable rockLoot;
    [SerializeField] private LootTable treeLoot;
    [SerializeField] private LootTable enemyLoot;
    [SerializeField] private LootTable animalLoot;

    [Header("Префабы")]
    [SerializeField] private GameObject lootContainerPrefab;

    [Header("Размещение узлов у старта")]
    [SerializeField] private float minSpawnDistance = 8f;
    [SerializeField] private float maxSpawnDistance = 22f;
    [SerializeField] private float dummyMinDistance = 6.5f;
    [SerializeField] private float dummyMaxDistance = 10f;
    [SerializeField] private int mortalHerbNodes = 4;
    [SerializeField] private int spiritHerbNodes = 2;
    [SerializeField] private int jadeRockNodes = 3;
    [SerializeField] private int treeNodes = 2;
    [SerializeField] private int trainingDummies = 3;
    [SerializeField, Min(1f)] private float respawnDelaySeconds = 60f;

    [Header("Фильтры рельефа")]
    [SerializeField] private float waterMargin = 1f;
    [SerializeField] private float maxNodeSlopeDegrees = 25f;
    [SerializeField] private float maxStationSlopeDegrees = 18f;
    [SerializeField] private float minSeparation = 1.5f;

    [Header("Станции у старта")]
    [SerializeField] private float stationDistance = 4f;
    [SerializeField] private float alchemyStationAngleDegrees = 35f;
    [SerializeField] private float altarAngleDegrees = -35f;

    public LootTable PlantLoot => plantLoot;
    public LootTable RockLoot => rockLoot;
    public LootTable TreeLoot => treeLoot;
    public LootTable EnemyLoot => enemyLoot;
    public LootTable AnimalLoot => animalLoot;
    public GameObject LootContainerPrefab => lootContainerPrefab;
    public float MinSpawnDistance => minSpawnDistance;
    public float MaxSpawnDistance => maxSpawnDistance;
    public float DummyMinDistance => dummyMinDistance;
    public float DummyMaxDistance => dummyMaxDistance;
    public int MortalHerbNodes => mortalHerbNodes;
    public int SpiritHerbNodes => spiritHerbNodes;
    public int JadeRockNodes => jadeRockNodes;
    public int TreeNodes => treeNodes;
    public int TrainingDummies => trainingDummies;
    public float RespawnDelaySeconds => Mathf.Max(1f, respawnDelaySeconds);
    public float WaterMargin => Mathf.Max(0f, waterMargin);
    public float MaxNodeSlopeDegrees => Mathf.Max(0f, maxNodeSlopeDegrees);
    public float MaxStationSlopeDegrees => Mathf.Max(0f, maxStationSlopeDegrees);
    public float MinSeparation => Mathf.Max(0f, minSeparation);
    public float StationDistance => stationDistance;
    public float AlchemyStationAngleDegrees => alchemyStationAngleDegrees;
    public float AltarAngleDegrees => altarAngleDegrees;

    public LootTable[] GetLootTables()
    {
        return new[] { plantLoot, rockLoot, treeLoot, enemyLoot, animalLoot };
    }

    public static WorldResourceConfig Load()
    {
        return Resources.Load<WorldResourceConfig>(ResourcesPath);
    }
}
