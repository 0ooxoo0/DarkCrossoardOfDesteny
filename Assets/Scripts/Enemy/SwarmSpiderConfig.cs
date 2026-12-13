using UnityEngine;

/// <summary>
/// Asset that points to the swarm spider prefabs and the squash decal.
/// Stored in a Resources folder so the spawner can fall back to it when
/// the scene references are not wired up.
/// </summary>
[CreateAssetMenu(fileName = "SwarmSpiderConfig", menuName = "DarkCrossroad/Swarm Spider Config")]
public class SwarmSpiderConfig : ScriptableObject
{
    [SerializeField] private GameObject[] _spiderPrefabs;
    [SerializeField] private GameObject _squashDecalPrefab;

    public GameObject[] SpiderPrefabs => _spiderPrefabs;
    public GameObject SquashDecalPrefab => _squashDecalPrefab;
}
