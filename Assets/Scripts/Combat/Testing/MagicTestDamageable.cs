#if UNITY_INCLUDE_TESTS
using UnityEngine;

/// <summary>
/// Тестовая цель для DoT: принимает урон и не зависит от сцены.
/// Живёт в runtime-сборке под UNITY_INCLUDE_TESTS, потому что AddComponent
/// не умеет вешать MonoBehaviour из editor-only тестовой сборки.
/// </summary>
public sealed class MagicTestDamageable : MonoBehaviour, IDamageable
{
    public float Health = 100f;
    public float Received;

    public bool IsDead => Health <= 0f;
    public bool WillDie => IsDead;
    public CombatTeam Team => CombatTeam.Enemy;
    public Transform DamageRoot => transform;

    public void TakeDamage(DamageInfo info)
    {
        Received += info.Amount;
        Health = Mathf.Max(0f, Health - info.Amount);
    }
}
#endif
