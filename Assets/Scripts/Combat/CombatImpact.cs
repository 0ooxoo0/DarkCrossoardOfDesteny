using System;
using UnityEngine;

/// <summary>Тип попадания: обычный удар, блок или добивание.</summary>
public enum ImpactKind
{
    Hit,
    Blocked,
    Killed
}

public struct CombatImpact
{
    public Vector3 Point;
    public float Damage;
    public GameObject Attacker;
    public Transform Victim;
    public ImpactKind Kind;
    public bool IsCritical;
    /// <summary>Тик яда/DoT: фидбек не должен трясти камеру и включать хит-стоп.</summary>
    public bool IsDamageOverTime;
    /// <summary>Периодический тик зоны (смерч, луч, аура): без хит-стопа и тряски.</summary>
    public bool IsPeriodic;
}

public static class CombatEvents
{
    public static event System.Action<CombatImpact> Impact;

    public static void Report(CombatImpact impact)
    {
        if (Impact != null) Impact(impact);
    }
}
