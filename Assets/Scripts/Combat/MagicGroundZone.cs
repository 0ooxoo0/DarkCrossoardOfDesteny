using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Постоянная магическая зона: смерч, ядовитое облако, лужа огня.
/// Остаётся в точке прицела и либо бьёт каждым тиком, либо вешает постепенный урон.
/// VFX-префаб — визуал; коллайдеры и урон добавляются в рантайме.
/// </summary>
[DisallowMultipleComponent]
public class MagicGroundZone : MonoBehaviour
{
    private static readonly Collider[] OverlapBuffer = new Collider[64];

    private readonly HashSet<int> dottedTargets = new HashSet<int>();
    private MagicSpellSpec spec;
    private CombatTeam ownerTeam = CombatTeam.Player;
    private float damagePerTick;
    private float elapsed;
    private float tickTimer;
    private bool configured;

    public void Configure(MagicSpellSpec spell)
    {
        spec = spell;
        spec.AimPoint = transform.position;
        damagePerTick = spell.ZoneMode == MagicZoneMode.ApplyDot ? 0f : spell.ZoneDamagePerTick;

        IDamageable ownerDamageable = spec.Owner != null
            ? spec.Owner.GetComponentInParent<IDamageable>()
            : null;
        ownerTeam = ownerDamageable != null ? ownerDamageable.Team : CombatTeam.Player;

        ForceLoopingVfx();
        configured = true;
        tickTimer = 0f;
    }

    private void Update()
    {
        if (!configured) return;

        elapsed += Time.deltaTime;
        tickTimer -= Time.deltaTime;

        if (tickTimer <= 0f)
        {
            tickTimer = Mathf.Max(0.1f, spec.ZoneTickInterval);
            Tick();
        }

        if (elapsed >= Mathf.Max(0.1f, spec.Lifetime))
            Destroy(gameObject);
    }

    private void Tick()
    {
        if (spec.ZoneMode == MagicZoneMode.ApplyDot)
        {
            ApplyDotToTargets();
            return;
        }

        // Каждый тик — свежая зона: CombatHitbox сам дедуплицирует попадания
        // и не даёт одному врагу получить два удара за тик.
        MagicZone.Spawn(
            transform.position + Vector3.up * 0.15f,
            spec.Radius,
            damagePerTick,
            Mathf.Max(0.1f, spec.ZoneTickInterval * 0.9f),
            spec.Owner != null ? spec.Owner : transform,
            spec.Layers,
            spec.DamageTag,
            false,
            true);
    }

    private void ApplyDotToTargets()
    {
        int count = Physics.OverlapSphereNonAlloc(
            transform.position + Vector3.up * 0.5f,
            Mathf.Max(0.1f, spec.Radius),
            OverlapBuffer,
            spec.Layers,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
        {
            Collider hit = OverlapBuffer[i];
            if (hit == null) continue;

            IDamageable victim = hit.GetComponentInParent<IDamageable>();
            if (victim == null || victim.IsDead) continue;
            if (ownerTeam != CombatTeam.Neutral && victim.Team == ownerTeam) continue;

            Transform root = victim.DamageRoot != null ? victim.DamageRoot : hit.transform.root;
            if (spec.Owner != null && root == spec.Owner.root) continue;

            // Одна цель получает яд от одной зоны один раз: вход в облако не должен
            // перезапускать DoT каждые полсекунды.
            int id = root.GetInstanceID();
            if (!dottedTargets.Add(id)) continue;

            MagicDotEffect.Apply(root, spec.Power, spec.DotDuration, spec.DotTickInterval,
                spec.Owner != null ? spec.Owner.gameObject : gameObject);
        }
    }

    /// <summary>
    /// Долгоживущий эффект обязан действительно жить всё время действия. Некоторые
    /// префабы из пака приходят с loop = false и гаснут после первого проигрывания.
    /// </summary>
    private void ForceLoopingVfx()
    {
        ParticleSystem[] systems = GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null) continue;

            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.stopAction = ParticleSystemStopAction.None;
            system.Play(true);
        }
    }
}
