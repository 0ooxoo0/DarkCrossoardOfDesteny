using System.Collections.Generic;
using DarkCrossroad.World;
using UnityEngine;

/// <summary>
/// Spawns small swarm spiders near the player, only inside a forward-facing cone
/// (45 degrees by default). Spiders are placed on the generated terrain height field.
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

    [Header("Spawning")]
    [SerializeField, Min(1)] private int _maxAlive = 10;
    [SerializeField, Min(0.05f)] private float _spawnInterval = 1.5f;
    [SerializeField, Min(0f)] private float _initialDelay = 2f;
    [SerializeField, Min(0f)] private float _minDistance = 2.5f;
    [SerializeField, Min(0f)] private float _maxDistance = 6f;
    [Tooltip("Full cone width in degrees, centered on the player's forward direction.")]
    [SerializeField, Range(1f, 180f)] private float _coneAngle = 45f;

    [Header("Spider")]
    [SerializeField, Min(0.01f)] private float _spiderScale = 0.28f;
    [SerializeField, Min(0.05f)] private float _decalSize = 0.9f;
    [Tooltip("Spiders further than this from the player are removed.")]
    [SerializeField, Min(0f)] private float _despawnDistance = 40f;

    private readonly List<SwarmSpider> _alive = new List<SwarmSpider>();
    private float _nextSpawnTime;
    private bool _missingPrefabWarningShown;

    private void Awake()
    {
        LoadFallbackReferences();
    }

    private void Start()
    {
        _nextSpawnTime = Time.time + _initialDelay;
        ResolveTarget();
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
        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            if (_alive[i] == null) _alive.RemoveAt(i);
        }

        if (_target == null) ResolveTarget();

        if (_target == null) return;
        if (Time.time < _nextSpawnTime) return;
        if (_alive.Count >= _maxAlive) return;
        if (!TrySpawn()) return;

        _nextSpawnTime = Time.time + _spawnInterval;
    }

    private bool TrySpawn()
    {
        if (_spiderPrefabs == null || _spiderPrefabs.Length == 0)
        {
            WarnMissingPrefabs();
            return false;
        }

        WorldBootstrap bootstrap = WorldBootstrap.Active;
        if (bootstrap == null || bootstrap.HeightField == null || !bootstrap.IsReady) return false;

        GameObject prefab = _spiderPrefabs[Random.Range(0, _spiderPrefabs.Length)];
        if (prefab == null) return false;

        Vector3 forward = _target.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        // Random yaw inside the cone: +/- half of the configured angle.
        float halfAngle = _coneAngle * 0.5f;
        float yaw = Random.Range(-halfAngle, halfAngle);
        Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * forward;

        float distance = Random.Range(_minDistance, Mathf.Max(_minDistance, _maxDistance));
        Vector3 position = _target.position + direction * distance;
        position.y = bootstrap.HeightField.SampleHeight(position.x, position.z) + 0.02f;

        Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        GameObject spiderObject = Instantiate(prefab, position, rotation);
        spiderObject.name = prefab.name + " (Swarm)";
        spiderObject.transform.localScale = prefab.transform.localScale * _spiderScale;

        SwarmSpider spider = spiderObject.GetComponent<SwarmSpider>();
        if (spider == null) spider = spiderObject.AddComponent<SwarmSpider>();

        spider.Initialize(_target, _squashDecalPrefab, _decalSize, _despawnDistance);
        _alive.Add(spider);
        return true;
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

        Vector3 forward = reference.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        float halfAngle = _coneAngle * 0.5f;
        Vector3 left = Quaternion.Euler(0f, -halfAngle, 0f) * forward;
        Vector3 right = Quaternion.Euler(0f, halfAngle, 0f) * forward;

        Gizmos.color = new Color(1f, 0.55f, 0.1f, 0.8f);
        Gizmos.DrawLine(reference.position, reference.position + left * _maxDistance);
        Gizmos.DrawLine(reference.position, reference.position + right * _maxDistance);

        int steps = 16;
        Vector3 previous = reference.position + left * _maxDistance;
        for (int i = 1; i <= steps; i++)
        {
            float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)steps);
            Vector3 point = reference.position + Quaternion.Euler(0f, angle, 0f) * forward * _maxDistance;
            Gizmos.DrawLine(previous, point);
            previous = point;
        }
    }
}
