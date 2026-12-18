using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using DarkCrossroad.World;

/// <summary>
/// Рантайм-наполнение AutoMap без правки сцены: ресурсные узлы (травы, руда, дерево)
/// и учебные манекены вокруг старта, их возобновление и единый WorldLootService.
/// </summary>
[DefaultExecutionOrder(-95)]
public class AutoMapWorldContentBootstrap : MonoBehaviour
{
    private const string AutoMapSceneName = "AutoMap";
    private const float PlayerWaitSeconds = 5f;

    private static bool booted;

    public static AutoMapWorldContentBootstrap Instance { get; private set; }
    public WorldResourceConfig Config => config;
    public int SpawnedSlotCount => slots.Count;
    public int SpawnedStationCount => spawnedStations;

    private WorldResourceConfig config;
    private WorldLootService lootService;
    private Transform contentRoot;
    private int spawnedStations;
    private readonly List<RespawnSlot> slots = new List<RespawnSlot>();

    private sealed class RespawnSlot
    {
        public WorldContentPlacement Placement;
        public GameObject Current;
        public float RespawnAt = -1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        booted = false;
        TryBoot();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        booted = false;
        TryBoot();
    }

    private static bool IsAutoMapScene()
    {
        return SceneManager.GetActiveScene().name == AutoMapSceneName || WorldBootstrap.Active != null;
    }

    private static void TryBoot()
    {
        if (booted || !IsAutoMapScene()) return;

        booted = true;
        var go = new GameObject("[AutoMapWorldContent]");
        go.AddComponent<AutoMapWorldContentBootstrap>();
    }

    private void Awake()
    {
        Instance = this;
        config = WorldResourceConfig.Load();
    }

    private IEnumerator Start()
    {
        if (config == null)
        {
            Debug.LogError("[WorldContent] Не найден Resources/Cultivation/WorldResourceConfig — " +
                           "ресурсы и манекены AutoMap не созданы.");
            Destroy(gameObject);
            yield break;
        }

        float deadline = Time.realtimeSinceStartup + PlayerWaitSeconds;
        PlayerController player = null;
        WorldBootstrap world = null;

        while (true)
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (world == null) world = WorldBootstrap.Active;

            bool ready = player != null && world != null && world.HeightField != null;
            if (ready || Time.realtimeSinceStartup >= deadline) break;
            yield return null;
        }

        if (player == null || world == null || world.HeightField == null)
        {
            Debug.LogWarning("[WorldContent] Нет игрока или HeightField — контент AutoMap не создан.");
            Destroy(gameObject);
            yield break;
        }

        EnsureLootService();

        HeightField field = world.HeightField;
        Vector3 origin = player.transform.position;
        List<WorldContentPlacement> placements = WorldContentPlanner.Plan(
            new Vector3(origin.x, 0f, origin.z),
            config,
            (x, z) => field.SampleHeight(x, z),
            (x, z) => field.SampleSlopeDegrees(x, z),
            field.WaterLevel);

        var rootObject = new GameObject("[WorldContent]");
        contentRoot = rootObject.transform;

        for (int i = 0; i < placements.Count; i++)
        {
            WorldContentPlacement placement = placements[i];
            if (placement.Kind == WorldContentKind.AlchemyStation)
            {
                SpawnAlchemyStation(placement);
                continue;
            }
            if (placement.Kind == WorldContentKind.Altar)
            {
                SpawnAltar(placement);
                continue;
            }

            var slot = new RespawnSlot { Placement = placement };
            slots.Add(slot);
            SpawnSlot(slot);
        }

        Debug.Log("[WorldContent] Создано объектов у старта: " + slots.Count + ", станций: " + spawnedStations + ".");
    }

    private void EnsureLootService()
    {
        lootService = FindFirstObjectByType<WorldLootService>(FindObjectsInactive.Include);
        if (lootService == null)
        {
            var go = new GameObject("[WorldLootService]");
            lootService = go.AddComponent<WorldLootService>();
        }

        if (config.LootContainerPrefab != null)
            lootService.Configure(config.LootContainerPrefab);
        else
            Debug.LogError("[WorldContent] В WorldResourceConfig не задан lootContainerPrefab — лут не появится.");
    }

    private void SpawnSlot(RespawnSlot slot)
    {
        WorldContentPlacement placement = slot.Placement;
        var go = new GameObject(placement.Kind + "_" + placement.Index);
        go.transform.SetParent(contentRoot, false);
        go.transform.position = placement.Position;
        go.transform.rotation = Quaternion.Euler(0f, placement.Yaw, 0f);
        slot.Current = go;

        if (placement.Kind == WorldContentKind.TrainingDummy)
        {
            AddCapsuleCollider(go, 0.4f, 1.8f);
            Renderer visualRenderer = AddVisual(go, PrimitiveType.Capsule, new Vector3(0f, 0.9f, 0f),
                new Vector3(0.6f, 0.9f, 0.6f), new Color(0.72f, 0.6f, 0.4f, 1f));
            EnemyHealth health = ConfigureTrainingDummy(go, config, visualRenderer);
            health.OnDied += () => HandleDied(slot);
            return;
        }

        ResourceType resourceType;
        LootTable table;
        int level;
        float maxHealth;

        switch (placement.Kind)
        {
            case WorldContentKind.MortalHerb:
            case WorldContentKind.SpiritHerb:
                resourceType = ResourceType.Crate;
                table = config.PlantLoot;
                level = 1;
                maxHealth = 20f;
                AddCapsuleCollider(go, 0.35f, 1.0f);
                AddVisual(go, PrimitiveType.Cylinder, new Vector3(0f, 0.5f, 0f),
                    new Vector3(0.35f, 0.5f, 0.35f),
                    placement.Kind == WorldContentKind.MortalHerb
                        ? new Color(0.35f, 0.72f, 0.32f, 1f)
                        : new Color(0.25f, 0.55f, 0.85f, 1f));
                break;

            case WorldContentKind.JadeRock:
                resourceType = ResourceType.Stone;
                table = config.RockLoot;
                level = 2;
                maxHealth = 35f;
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.5f, 0f);
                box.size = new Vector3(1.1f, 1f, 1.1f);
                AddVisual(go, PrimitiveType.Cube, new Vector3(0f, 0.5f, 0f),
                    new Vector3(1f, 0.8f, 1f), new Color(0.25f, 0.65f, 0.52f, 1f));
                break;

            case WorldContentKind.Tree:
            default:
                resourceType = ResourceType.Tree;
                table = config.TreeLoot;
                level = 2;
                maxHealth = 40f;
                AddCapsuleCollider(go, 0.4f, 2.4f);
                AddVisual(go, PrimitiveType.Cylinder, new Vector3(0f, 1.1f, 0f),
                    new Vector3(0.4f, 1.1f, 0.4f), new Color(0.45f, 0.3f, 0.18f, 1f));
                break;
        }

        HarvestableObject harvest = go.AddComponent<HarvestableObject>();
        harvest.Configure(resourceType, level, maxHealth, table);
        harvest.OnDied += (_, __) => HandleDied(slot);
    }

    private void SpawnAlchemyStation(WorldContentPlacement placement)
    {
        var go = new GameObject("AlchemyStation");
        go.transform.SetParent(contentRoot, false);
        go.transform.position = placement.Position;
        go.transform.rotation = Quaternion.Euler(0f, placement.Yaw, 0f);

        AddVisual(go, PrimitiveType.Cylinder, new Vector3(0f, 0.6f, 0f),
            new Vector3(0.8f, 0.6f, 0.8f), new Color(0.8f, 0.45f, 0.2f, 1f));

        AlchemyStation station = go.AddComponent<AlchemyStation>();
        CultivationConfig cultivationConfig = CultivationConfig.Load();
        if (cultivationConfig != null)
            station.Configure(cultivationConfig.AlchemyConfig, cultivationConfig.AlchemyRecipes);
        spawnedStations++;
    }

    private void SpawnAltar(WorldContentPlacement placement)
    {
        var go = new GameObject("DaoAltar");
        go.transform.SetParent(contentRoot, false);
        go.transform.position = placement.Position;
        go.transform.rotation = Quaternion.Euler(0f, placement.Yaw, 0f);

        AddVisual(go, PrimitiveType.Cylinder, new Vector3(0f, 0.5f, 0f),
            new Vector3(1f, 0.5f, 1f), new Color(0.85f, 0.72f, 0.35f, 1f));

        BoxCollider box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 1f, 0f);
        box.size = new Vector3(3f, 2f, 3f);

        go.AddComponent<Altar>();
        spawnedStations++;
    }

    private void HandleDied(RespawnSlot slot)
    {
        if (slot == null || config == null) return;
        slot.RespawnAt = Time.time + config.RespawnDelaySeconds;
    }

    private void Update()
    {
        if (config == null || contentRoot == null) return;

        for (int i = 0; i < slots.Count; i++)
        {
            RespawnSlot slot = slots[i];
            if (slot.RespawnAt > 0f)
            {
                if (Time.time < slot.RespawnAt) continue;

                slot.RespawnAt = -1f;
                if (slot.Current != null) Destroy(slot.Current);
                SpawnSlot(slot);
            }
            else if (slot.Current == null && slot.RespawnAt < 0f)
            {
                // Объект исчез без события смерти — вернём его по таймеру.
                slot.RespawnAt = Time.time + config.RespawnDelaySeconds;
            }
        }
    }

    /// <summary>
    /// Собирает учебный манекен: 45 HP, таблица лута, world-space HP-бар и реакция на удар
    /// (вспышка без отскока). Выделено отдельно, чтобы конфигурацию проверяли EditMode-тесты.
    /// </summary>
    internal static EnemyHealth ConfigureTrainingDummy(GameObject go, WorldResourceConfig worldConfig,
        Renderer visualRenderer = null)
    {
        EnemyHealth health = go.AddComponent<EnemyHealth>();
        health.Configure(worldConfig != null ? worldConfig.EnemyLoot : null, 12, true, 0f, 45f);

        EnemyHealthBar healthBar = go.AddComponent<EnemyHealthBar>();
        healthBar.Initialize(health, go.transform);

        EnemyHitReaction reaction = go.AddComponent<EnemyHitReaction>();
        reaction.Configure(visualRenderer != null ? new[] { visualRenderer } : null, 0f);
        return health;
    }

    private static void AddCapsuleCollider(GameObject go, float radius, float height)
    {
        var collider = go.AddComponent<CapsuleCollider>();
        collider.radius = radius;
        collider.height = Mathf.Max(height, radius * 2f);
        collider.center = new Vector3(0f, collider.height * 0.5f, 0f);
    }

    private static Renderer AddVisual(GameObject root, PrimitiveType type, Vector3 localPosition,
        Vector3 localScale, Color color)
    {
        GameObject visual = GameObject.CreatePrimitive(type);
        visual.name = "Visual";

        Collider collider = visual.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            Destroy(collider);
        }

        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = localPosition;
        visual.transform.localScale = localScale;

        Renderer renderer = visual.GetComponent<Renderer>();
        if (renderer != null)
        {
            Material material = renderer.material;
            if (material != null && material.HasProperty("_Color")) material.color = color;
        }

        return renderer;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
