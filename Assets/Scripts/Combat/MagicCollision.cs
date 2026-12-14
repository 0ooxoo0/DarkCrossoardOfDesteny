using UnityEngine;

/// <summary>
/// Общая физика магических снарядов. Один и тот же SphereCast используют
/// реальный снаряд и предсказание прицела, иначе линия прицела врёт.
/// </summary>
public static class MagicCollision
{
    private static readonly RaycastHit[] Buffer = new RaycastHit[24];

    /// <summary>
    /// Ближайшее валидное столкновение на отрезке. Свои коллайдеры, трупы,
    /// союзники и небоевые триггеры пропускаются; стены, земля и враги — попадание.
    /// </summary>
    public static bool TrySweep(MagicSpellSpec spec, Vector3 origin, Vector3 direction,
        float distance, out RaycastHit best)
    {
        best = default;
        if (distance <= 0.001f || direction.sqrMagnitude <= 0.000001f) return false;

        float radius = spec.ProjectileCollisionRadius;
        CombatTeam ownerTeam = spec.ResolveOwnerTeam();
        LayerMask layers = spec.ResolveCollisionLayers;

        int count = Physics.SphereCastNonAlloc(
            origin,
            radius,
            direction.normalized,
            Buffer,
            distance,
            layers,
            QueryTriggerInteraction.Collide);

        float bestDistance = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Buffer[i];
            if (hit.collider == null) continue;
            if (hit.distance <= 0.001f) continue;
            if (spec.Owner != null && hit.collider.transform.root == spec.Owner.root) continue;

            IDamageable victim = hit.collider.GetComponentInParent<IDamageable>();
            if (victim == null && hit.collider.isTrigger) continue;

            if (victim != null)
            {
                if (victim.IsDead) continue;
                if (ownerTeam != CombatTeam.Neutral && victim.Team == ownerTeam) continue;
            }

            if (hit.distance >= bestDistance) continue;
            bestDistance = hit.distance;
            best = hit;
        }

        return bestDistance < float.MaxValue;
    }
}
