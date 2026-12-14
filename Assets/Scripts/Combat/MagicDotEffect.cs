using UnityEngine;

/// <summary>
/// Постепенный урон (яд и другие DoT). Живёт на корне цели, тикает через IDamageable.
/// Повторное наложение продлевает эффект и берёт более сильный тик, а не плодит копии.
/// </summary>
[DisallowMultipleComponent]
public class MagicDotEffect : MonoBehaviour
{
    private IDamageable target;
    private GameObject source;
    private float damagePerTick;
    private float tickInterval = 1f;
    private float nextTickTime;
    private float endTime;

    private bool TargetGone
    {
        get
        {
            if (target == null) return true;
            if (target is Object unityObject && unityObject == null) return true;
            return target.IsDead;
        }
    }

    /// <summary>Накладывает яд на цель. totalDamage — суммарный урон за весь срок.</summary>
    public static MagicDotEffect Apply(Transform targetRoot, float totalDamage, float duration,
        float interval, GameObject source)
    {
        if (targetRoot == null || totalDamage <= 0f) return null;

        IDamageable damageable = targetRoot.GetComponentInParent<IDamageable>();
        if (damageable == null || damageable.IsDead) return null;

        Transform root = damageable.DamageRoot != null ? damageable.DamageRoot : targetRoot;
        MagicDotEffect effect = root.GetComponent<MagicDotEffect>();
        if (effect == null) effect = root.gameObject.AddComponent<MagicDotEffect>();

        effect.Merge(damageable, totalDamage, duration, interval, source);
        return effect;
    }

    private void Merge(IDamageable damageable, float totalDamage, float duration, float interval,
        GameObject effectSource)
    {
        target = damageable;
        source = effectSource != null ? effectSource : source;

        float safeDuration = Mathf.Max(0.1f, duration);
        float safeInterval = Mathf.Max(0.1f, interval);
        float ticks = Mathf.Max(1f, safeDuration / safeInterval);
        float perTick = Mathf.Max(0f, totalDamage) / ticks;

        // Два одинаковых яда не должны удваивать DPS: сильнейший тик побеждает,
        // а длительность продлевается до самой поздней.
        damagePerTick = Mathf.Max(damagePerTick, perTick);
        tickInterval = Mathf.Min(tickInterval <= 0.01f ? safeInterval : tickInterval, safeInterval);
        endTime = Mathf.Max(endTime, Time.time + safeDuration);

        // Повторное наложение не должно откладывать уже назначенный тик.
        float candidateTick = Time.time + tickInterval;
        nextTickTime = nextTickTime <= 0f ? candidateTick : Mathf.Min(nextTickTime, candidateTick);
    }

    private void Update()
    {
        if (TargetGone || Time.time >= endTime)
        {
            Destroy(this);
            return;
        }

        if (Time.time < nextTickTime) return;

        nextTickTime = Time.time + Mathf.Max(0.1f, tickInterval);
        Tick();
    }

    /// <summary>Ручной тик для EditMode-тестов: Update в редакторе не крутится.</summary>
    internal void TickForTests()
    {
        Tick();
    }

    private void Tick()
    {
        if (TargetGone || damagePerTick <= 0f) return;

        Transform root = target.DamageRoot != null ? target.DamageRoot : transform;
        Vector3 point = root.position + Vector3.up * 1.2f;

        target.TakeDamage(new DamageInfo(damagePerTick, source, point));

        bool killed = target.IsDead || target.WillDie;
        CombatEvents.Report(new CombatImpact
        {
            Point = point,
            Damage = damagePerTick,
            Attacker = source,
            Victim = root,
            Kind = killed ? ImpactKind.Killed : ImpactKind.Hit,
            IsDamageOverTime = true
        });

        if (killed || Time.time >= endTime) Destroy(this);
    }
}
