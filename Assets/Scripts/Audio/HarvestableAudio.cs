using UnityEngine;

/// <summary>
/// Звук разрушения дерева/камня/ящика. Удар оставляет CombatAudio,
/// здесь только смерть объекта, чтобы не дублировать.
/// </summary>
[DisallowMultipleComponent]
public class HarvestableAudio : MonoBehaviour
{
    private HarvestableObject harvestable;

    private void Awake()
    {
        harvestable = GetComponent<HarvestableObject>();
    }

    private void OnEnable()
    {
        if (harvestable != null) harvestable.OnDied += HandleDied;
    }

    private void OnDisable()
    {
        if (harvestable != null) harvestable.OnDied -= HandleDied;
    }

    private void HandleDied(HarvestableObject source, Vector3 point)
    {
        string id;
        switch (source.GetResourceType())
        {
            case ResourceType.Tree: id = "world.tree.fall"; break;
            case ResourceType.Stone: id = "world.stone.break"; break;
            case ResourceType.Crate: id = "world.crate.break"; break;
            default: id = "combat.death.animal"; break;
        }

        AudioService.EnsureExists().PlayAt(id, point);
    }
}