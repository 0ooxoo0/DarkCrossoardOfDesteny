using System.Collections.Generic;
using DarkCrossroad.World;
using UnityEngine;

/// <summary>
/// Спавнит небольшие группы (2–4) пауков в скрытых зонах на расстоянии 16–35 м
/// от игрока: вне конуса обзора камеры, не в воде, не на крутом склоне и не на дороге/POI.
/// Держит лимит групп и живых особей, убирает ушедших дальше 45 м.
/// </summary>
[DisallowMultipleComponent]
public class SwarmSpiderSpawner : MonoBehaviour
{
    [Header("Prefabs")]
    [Tooltip("Random spider prefab is picked for every spawn.")]
    [SerializeField] private GameObject[] _spiderPrefabs;
    [Tooltip("Flat 2D spider image left on the ground after a spider is squashed.")]
    [SerializeField] private GameObject _squashDecalPrefab;

    [Header("Target")]
    [Tooltip("Leave empty to find the object tagged Player automatically.")]
    [SerializeField] private Transform _target;

    [Header("Spawning / limits")]
    [SerializeField, Min(1)] private int _maxAlive = 12;
    [Tooltip("Задержка перед первой группой после старта сцены.")]
    [SerializeField, Min(0f)] private float _initialDelay = 10f;
    [SerializeField, Min(1)] private int _maxGroups = 2;
    [SerializeField, Min(1f)] private float _groupIntervalMin = 28f;
    [SerializeField, Min(1f)] private float _groupIntervalMax = 30f;

    [Header("Hidden spawn zones")]
    [Tooltip("Минимальное расстояние от игрока до скрытой зоны.")]
    [SerializeField, Min(1f)] private float _minSpawnDistance = 16f;
    [Tooltip("Максимальное расстояние от игрока до скрытой зоны.")]
    [SerializeField, Min(1f)] private float _maxSpawnDistance = 35f;
    [Tooltip("Зона считается скрытой, если угол от направления камеры больше этого (90° — строго сбоку/сзади).")]
    [SerializeField, Range(10f, 179f)] private float _minViewAngleDegrees = 80f;
    [SerializeField, Min(0f)] private float _maxSlopeDegrees = 30f;
    [SerializeField, Min(0f)] private float _waterMargin = 0.5f;
    [Tooltip("Радиус безопасной зоны у Алтаря/старта, где пауки не спавнятся.")]
    [SerializeField, Min(0f)] private float _safeZoneRadius = 14f;

    [Header("Group")]
    [SerializeField, Min(2)] private int _groupSizeMin = 2;
    [SerializeField, Min(2)] private int _groupSizeMax = 4;
    [SerializeField, Min(0f)] private float _groupSpreadMin = 1.5f;
    [SerializeField, Min(0f)] private float _groupSpreadMax = 3f;

    [Header("Spider")]
    [SerializeField, Min(0.01f)] private float _spiderScale = 0.28f;
    [SerializeField, Min(0.05f)] private float _decalSize = 0.9f;
    [Tooltip("Spiders further than this from the player are removed.")]
    [SerializeField, Min(0f)] private float _despawnDistance = 45f;

    private sealed class SpiderGroup
    {
        public readonly List<SwarmSpider> Members = new List<SwarmSpider>(4);
    }

    private readonly List<SwarmSpider> _alive = new List<SwarmSpider>();
    private readonly List<SpiderGroup> _groups = new List<SpiderGroup>();
    private readonly List<Vector3> _plannedPositions = new List<Vector3>(4);
    private readonly List<Vector3> _safeZones = new List<Vector3>(4);
    private readonly SwarmSpiderSpawnSettings _settings = new SwarmSpiderSpawnSettings();
    private System.Random _rng;
    private float _nextSpawnTime;
    private bool _missingPrefabWarningShown;

    public int AliveCount => _alive.Count;
    public int ActiveGroupCount => _groups.Count;

    private void Awake()
    {
        _rng = new System.Random();
        LoadFallbackReferences();
    }

    private void Start()
    {
        ResolveTarget();
        CaptureSafeZones();
        _nextSpawnTime = Time.time + _initialDelay;
    }

    /// <summary>Запоминает стартовую площадку и Алтари: там пауки не спавнятся.</summary>
    private void CaptureSafeZones()
    {
        _safeZones.Clear();
        if (_target != null) _safeZones.Add(_target.position);

        Altar[] altars = FindObjectsByType<Altar>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < altars.Length; i++)
        {
            if (altars[i] != null) _safeZones.Add(altars[i].transform.position);
        }
    }

    /// <summary>
    /// Creates a spawner automatically in world scenes so the swarm works even
    /// when the scene has no spawner object wired up.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateIfMissing()
    {
        if (FindFirstObjectByType<SwarmSpiderSpawner>(FindObjectsInactive.Include) != null) return;
        if (WorldBootstrap.Active == null) return;

        GameObject host = new GameObject("Swarm Spider Spawner (Auto)");
        host.AddComponent<SwarmSpiderSpawner>();
    }

    private void LoadFallbackReferences()
    {
        bool hasSpiderPrefabs = _spiderPrefabs != null && _spiderPrefabs.Length > 0;
        if (hasSpiderPrefabs && _squashDecalPrefab != null) return;

        SwarmSpiderConfig config = Resources.Load<SwarmSpiderConfig>("SwarmSpiderConfig");
        if (config == null) return;

        if (!hasSpiderPrefabs) _spiderPrefabs = config.SpiderPrefabs;
        if (_squashDecalPrefab == null) _squashDecalPrefab = config.SquashDecalPrefab;
    }

    private void Update()
    {
        PruneMissing();

        if (_target == null) ResolveTarget();
        if (_target == null) return;

        DespawnDistant();

        if (Time.time < _nextSpawnTime) return;

        if (!SwarmSpiderSpawnPlanner.CanSpawnGroup(_alive.Count, _groups.Count, _maxAlive, _maxGroups))
        {
            // Лимит достигнут: не крутим RNG каждый кадр, проверим чуть позже.
            _nextSpawnTime = Time.time + 2f;
            return;
        }

        if (!TrySpawnGroup())
        {
            _nextSpawnTime = Time.time + 2f;
            return;
        }

        _nextSpawnTime = Time.time + SwarmSpiderSpawnPlanner.RollGroupInterval(
            _groupIntervalMin, _groupIntervalMax, _rng);
    }

    private void PruneMissing()
    {
        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            if (_alive[i] == null) _alive.RemoveAt(i);
        }

        for (int g = _groups.Count - 1; g >= 0; g--)
        {
            List<SwarmSpider> members = _groups[g].Members;
            for (int i = members.Count - 1; i >= 0; i--)
            {
                if (members[i] == null) members.RemoveAt(i);
            }

            if (members.Count == 0) _groups.RemoveAt(g);
        }
    }

    private void DespawnDistant()
    {
        if (_despawnDistance <= 0f || _target == null) return;

        float limitSqr = _despawnDistance * _despawnDistance;
        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            SwarmSpider spider = _alive[i];
            if (spider == null) continue;

            Vector3 delta = spider.transform.position - _target.position;
            delta.y = 0f;
            if (delta.sqrMagnitude <= limitSqr) continue;

            _alive.RemoveAt(i);
            DestroySpider(spider);
        }
    }

    private bool TrySpawnGroup()
    {
        if (_spiderPrefabs == null || _spiderPrefabs.Length == 0)
        {
            WarnMissingPrefabs();
            return false;
        }

        WorldBootstrap bootstrap = WorldBootstrap.Active;
        HeightField heightField = bootstrap != null ? bootstrap.HeightField : null;
        if (heightField == null || !bootstrap.IsReady) return false;

        Vector3 viewForward = ResolveViewForward();
        FillSettings();

        bool planned = SwarmSpiderSpawnPlanner.TryPlanGroup(
            _target.position,
            viewForward,
            _settings,
            (x, z) => heightField.SampleHeight(x, z),
            (x, z) => heightField.SampleSlopeDegrees(x, z),
            heightField.WaterLevel,
            (x, z) => bootstrap.IsExcludedLocation(x, z),
            _rng,
            out _,
            _plannedPositions,
            _safeZones);

        if (!planned || _plannedPositions.Count == 0) return false;

        int count = SwarmSpiderSpawnPlanner.ClampGroupSize(
            _plannedPositions.Count, _alive.Count, _maxAlive, _groupSizeMin);
        if (count <= 0) return false;

        var group = new SpiderGroup();
        int spawned = 0;

        for (int i = 0; i < count; i++)
        {
            GameObject prefab = _spiderPrefabs[Random.Range(0, _spiderPrefabs.Length)];
            if (prefab == null) continue;

            Vector3 position = _plannedPositions[i];
            position.y += 0.02f;
            Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            GameObject spiderObject = Instantiate(prefab, position, rotation);
            spiderObject.name = prefab.name + " (Swarm)";
            spiderObject.transform.localScale = prefab.transform.localScale * _spiderScale;

            SwarmSpider spider = spiderObject.GetComponent<SwarmSpider>();
            if (spider == null) spider = spiderObject.AddComponent<SwarmSpider>();

            spider.Initialize(_target, _squashDecalPrefab, _decalSize, _despawnDistance);
            _alive.Add(spider);
            group.Members.Add(spider);
            spawned++;
        }

        if (spawned == 0) return false;

        _groups.Add(group);
        return true;
    }

    private void FillSettings()
    {
        _settings.MinDistance = _minSpawnDistance;
        _settings.MaxDistance = _maxSpawnDistance;
        _settings.MinViewAngleDegrees = _minViewAngleDegrees;
        _settings.MaxSlopeDegrees = _maxSlopeDegrees;
        _settings.WaterMargin = _waterMargin;
        _settings.GroupSizeMin = _groupSizeMin;
        _settings.GroupSizeMax = _groupSizeMax;
        _settings.GroupSpreadMin = _groupSpreadMin;
        _settings.GroupSpreadMax = _groupSpreadMax;
        _settings.SafeZoneRadius = _safeZoneRadius;
    }

    private Vector3 ResolveViewForward()
    {
        Camera view = Camera.main;
        if (view != null)
        {
            Vector3 forward = view.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.0001f) return forward.normalized;
        }

        Vector3 fallback = _target != null ? _target.forward : transform.forward;
        fallback.y = 0f;
        return fallback.sqrMagnitude > 0.0001f ? fallback.normalized : Vector3.forward;
    }

    private static void DestroySpider(SwarmSpider spider)
    {
        if (spider == null) return;
        if (Application.isPlaying) Destroy(spider.gameObject);
        else DestroyImmediate(spider.gameObject);
    }

    private void ResolveTarget()
    {
        if (_target != null) return;

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            _target = player.transform;
            return;
        }

        Camera camera = Camera.main;
        if (camera != null) _target = camera.transform;
    }

    private void WarnMissingPrefabs()
    {
        if (_missingPrefabWarningShown) return;
        _missingPrefabWarningShown = true;
        Debug.LogWarning("SwarmSpiderSpawner: no spider prefabs assigned.", this);
    }

    private void OnDrawGizmosSelected()
    {
        Transform reference = _target != null ? _target : transform;
        Vector3 center = reference.position;

        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.7f);
        Gizmos.DrawWireSphere(center, _minSpawnDistance);
        Gizmos.DrawWireSphere(center, _maxSpawnDistance);

        Vector3 forward = ResolveViewForward();
        float hiddenAngle = Mathf.Clamp(_minViewAngleDegrees, 0f, 179f);
        Gizmos.color = new Color(0.9f, 0.25f, 0.25f, 0.7f);
        Gizmos.DrawLine(center, center + Quaternion.Euler(0f, -hiddenAngle, 0f) * forward * _maxSpawnDistance);
        Gizmos.DrawLine(center, center + Quaternion.Euler(0f, hiddenAngle, 0f) * forward * _maxSpawnDistance);
    }
}
