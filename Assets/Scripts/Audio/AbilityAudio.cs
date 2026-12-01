using UnityEngine;

/// <summary>Звуки способностей: каст по стихии Дао и отказ по требованиям.</summary>
[DisallowMultipleComponent]
public class AbilityAudio : MonoBehaviour
{
    private AbilitySystem abilities;

    private void Awake()
    {
        abilities = GetComponent<AbilitySystem>();
    }

    private void OnEnable()
    {
        if (abilities == null) return;
        abilities.OnAbilityActivated += HandleActivated;
        abilities.OnAbilityActivationBlocked += HandleBlocked;
    }

    private void OnDisable()
    {
        if (abilities == null) return;
        abilities.OnAbilityActivated -= HandleActivated;
        abilities.OnAbilityActivationBlocked -= HandleBlocked;
    }

    private void HandleActivated(int index, AbilityData ability)
    {
        AudioService.EnsureExists().Play(ResolveCastId(ability));
    }

    private void HandleBlocked(int index, AbilityData ability, string reason)
    {
        AudioService.EnsureExists().Play("combat.spell.fail");
    }

    internal static string ResolveCastId(AbilityData ability)
    {
        DaoType? dao = ability != null ? ability.requiredDao : null;
        return ResolveCastId(dao);
    }

    internal static string ResolveCastId(DaoType? dao)
    {
        if (!dao.HasValue) return "combat.cast.generic";

        switch (dao.Value)
        {
            case DaoType.Fire: return "combat.cast.fire";
            case DaoType.Thunder: return "combat.cast.thunder";
            default: return "combat.cast.generic";
        }
    }
}