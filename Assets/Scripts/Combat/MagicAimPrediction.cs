using UnityEngine;

/// <summary>
/// Предсказание точки, где снаряд реально столкнётся с миром или врагом.
/// Используется только визуалом прицела; формулы и SphereCast те же, что у снаряда.
/// </summary>
public static class MagicAimPrediction
{
    private const int ArcPredictionSamples = 24;

    /// <summary>
    /// Возвращает точку фактического взрыва. blocked = true, если снаряд
    /// встретит препятствие раньше точки прицела.
    /// </summary>
    public static Vector3 ResolveImpact(MagicSpellSpec spec, out bool blocked, out float impactTime)
    {
        blocked = false;
        impactTime = 0f;

        switch (spec.Delivery)
        {
            case AbilityDelivery.Projectile:
                return ResolveStraight(spec, out blocked, out impactTime);
            case AbilityDelivery.Arc:
                return ResolveArc(spec, out blocked, out impactTime);
            default:
                // Impact/Beam/Zone не имеют летящего тела: их точка — точка прицела.
                return spec.AimPoint;
        }
    }

    private static Vector3 ResolveStraight(MagicSpellSpec spec, out bool blocked, out float impactTime)
    {
        blocked = false;
        Vector3 start = spec.SpawnPoint;
        Vector3 delta = spec.AimPoint - start;
        float distance = delta.magnitude;
        float speed = Mathf.Max(0.01f, spec.Speed);

        // Нулевая скорость — мгновенный эффект в точке прицела, как у Impact.
        if (spec.Speed <= 0.0001f)
        {
            impactTime = 0f;
            return spec.AimPoint;
        }

        // Снаряд живёт ограниченное время: предсказание обязано оборваться там же.
        float lifetimeDistance = speed * Mathf.Max(0.1f, spec.Lifetime);
        float travelDistance = Mathf.Min(distance, lifetimeDistance);
        impactTime = travelDistance / speed;

        if (distance <= 0.001f) return spec.AimPoint;

        Vector3 direction = delta / distance;
        if (MagicCollision.TrySweep(spec, start, direction, travelDistance, out RaycastHit hit))
        {
            // «Перекрыт» только если препятствие реально раньше цели.
            // Попадание в стену в самой точке прицела — это нормальный выстрел в стену.
            bool obstacle = hit.collider.GetComponentInParent<IDamageable>() == null;
            blocked = obstacle && hit.distance < distance - 0.5f;
            impactTime = hit.distance / speed;
            return hit.point;
        }

        return start + direction * travelDistance;
    }

    private static Vector3 ResolveArc(MagicSpellSpec spec, out bool blocked, out float impactTime)
    {
        blocked = false;
        float gravity = spec.ResolveGravity;
        float flightTime = Mathf.Max(0.1f, spec.ArcFlightTime);
        float lifetime = Mathf.Max(0.1f, spec.Lifetime);
        float travelTime = Mathf.Min(flightTime, lifetime);
        Vector3 velocity = MagicBallistics.SolveLaunchVelocity(
            spec.SpawnPoint, spec.AimPoint, flightTime, gravity);

        Vector3 previous = spec.SpawnPoint;
        float segmentTime = travelTime / ArcPredictionSamples;

        for (int i = 1; i <= ArcPredictionSamples; i++)
        {
            float time = segmentTime * i;
            Vector3 current = MagicBallistics.Evaluate(spec.SpawnPoint, velocity, gravity, time);
            Vector3 step = current - previous;
            float distance = step.magnitude;

            if (distance > 0.001f &&
                MagicCollision.TrySweep(spec, previous, step / distance, distance, out RaycastHit hit))
            {
                bool obstacle = hit.collider.GetComponentInParent<IDamageable>() == null;
                float hitTime = segmentTime * (i - 1) +
                                segmentTime * Mathf.Clamp01(hit.distance / distance);
                blocked = obstacle && hitTime < travelTime - 0.15f;
                impactTime = hitTime;
                return hit.point;
            }

            previous = current;
        }

        impactTime = travelTime;
        return travelTime < flightTime
            ? MagicBallistics.Evaluate(spec.SpawnPoint, velocity, gravity, travelTime)
            : spec.AimPoint;
    }
}
