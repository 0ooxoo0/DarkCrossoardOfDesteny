using UnityEngine;

/// <summary>
/// Магический снаряд: прямой или навесной. Летит физически, проверяет столкновения
/// по пути и взрывается в точке попадания. Компонент навешивается в рантайме на
/// VFX-префаб: коллайдеры и Rigidbody в 57 префабах добавлять не нужно.
/// </summary>
public class MagicProjectile : MonoBehaviour
{
    private static readonly Collider[] HomingBuffer = new Collider[32];
    private static readonly RaycastHit[] SweepBuffer = new RaycastHit[16];
    private const float HomingScanInterval = 1.5f;

    private MagicSpellSpec spec;
    private Vector3 velocity;
    private float gravity;
    private float elapsed;
    private float travelled;
    private float maxDistance;
    private float collisionRadius;
    private bool ballistic;
    private bool launched;
    private bool exploded;
    private CombatTeam ownerTeam = CombatTeam.Neutral;
    private Collider homingTarget;
    private float nextHomingScan;

    /// <summary>Запуск снаряда. useBallistics = true — катапультная дуга под гравитацией.</summary>
    public void Launch(MagicSpellSpec spell, bool useBallistics)
    {
        spec = spell;
        ballistic = useBallistics;
        exploded = false;
        launched = true;
        elapsed = 0f;
        travelled = 0f;

        gravity = spell.ResolveGravity;
        collisionRadius = Mathf.Clamp(spell.Radius * 0.15f, 0.12f, 0.4f);
        ownerTeam = ResolveTeam(spell.Owner);

        // У VFX-префабов бывают свои коллайдеры и Rigidbody. Они не должны
        // участвовать в физике: столкновения считает SphereCast, а не триггеры.
        Collider[] ownColliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < ownColliders.Length; i++)
        {
            if (ownColliders[i] != null) ownColliders[i].enabled = false;
        }

        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }

        Vector3 start = transform.position;
        Vector3 delta = spell.AimPoint - start;

        if (ballistic)
        {
            float flightTime = Mathf.Max(0.1f, spell.ArcFlightTime);
            velocity = MagicBallistics.SolveLaunchVelocity(start, spell.AimPoint, flightTime, gravity);
            maxDistance = float.MaxValue;
        }
        else
        {
            // Скорость 0 — мгновенный эффект в точке прицела, как было раньше
            // у Impact-магии. Без этого снаряд завис бы на месте до конца жизни.
            if (spell.Speed <= 0.0001f)
            {
                transform.position = spell.AimPoint;
                Impact(spell.AimPoint);
                return;
            }

            Vector3 direction = delta.sqrMagnitude > 0.0001f ? delta.normalized : transform.forward;
            velocity = direction * Mathf.Max(0.01f, spell.Speed);
            maxDistance = Mathf.Max(1f, delta.magnitude);
        }

        if (velocity.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(velocity);
    }

    private void Start()
    {
        // Компонент мог оказаться на объекте без Launch (ручная проверка в инспекторе).
        if (!launched) Impact(transform.position);
    }

    private void Update()
    {
        if (!launched || exploded) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        elapsed += dt;

        if (ballistic)
        {
            velocity += Vector3.down * (gravity * dt);
        }
        else if (spec.Homing)
        {
            UpdateHoming();
        }

        Vector3 origin = transform.position;
        Vector3 step = velocity * dt;
        float distance = step.magnitude;
        if (distance <= 0.0001f) return;

        if (TrySweep(origin, step, distance, out RaycastHit hit))
        {
            transform.position = hit.point;
            Impact(hit.point);
            return;
        }

        transform.position = origin + step;
        travelled += distance;

        if (velocity.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(velocity);

        bool arcArrived = ballistic && elapsed >= Mathf.Max(0.1f, spec.ArcFlightTime);
        bool straightArrived = !ballistic && travelled >= maxDistance;
        bool lifetimeOver = elapsed >= Mathf.Max(0.1f, spec.Lifetime);

        if (arcArrived || straightArrived || lifetimeOver)
            Impact(transform.position);
    }

    /// <summary>
    /// Ближайшее валидное препятствие/враг на отрезке. Своих, трупы и союзников
    /// игнорируем; стены, земля и враги считаются попаданием.
    /// </summary>
    private bool TrySweep(Vector3 origin, Vector3 step, float distance, out RaycastHit best)
    {
        best = default;
        float bestDistance = float.MaxValue;

        int count = Physics.SphereCastNonAlloc(
            origin,
            collisionRadius,
            step / distance,
            SweepBuffer,
            distance,
            spec.Layers,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = SweepBuffer[i];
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

    private void UpdateHoming()
    {
        if (Time.time >= nextHomingScan)
        {
            nextHomingScan = Time.time + HomingScanInterval;
            Collider acquired = FindHomingTarget();
            if (acquired != null) homingTarget = acquired;
        }

        if (homingTarget == null || !IsTargetAlive(homingTarget)) return;

        Vector3 toTarget = homingTarget.bounds.center - transform.position;
        if (toTarget.sqrMagnitude <= 0.0001f) return;

        velocity = toTarget.normalized * Mathf.Max(0.01f, spec.Speed);
    }

    private Collider FindHomingTarget()
    {
        int count = Physics.OverlapSphereNonAlloc(
            transform.position,
            Mathf.Max(6f, spec.Radius * 3f),
            HomingBuffer,
            spec.Layers,
            QueryTriggerInteraction.Collide);

        float best = float.MaxValue;
        Collider bestTarget = null;

        for (int i = 0; i < count; i++)
        {
            Collider hit = HomingBuffer[i];
            if (hit == null) continue;
            if (spec.Owner != null && hit.transform.root == spec.Owner.root) continue;

            IDamageable victim = hit.GetComponentInParent<IDamageable>();
            if (victim == null || victim.IsDead) continue;
            if (ownerTeam != CombatTeam.Neutral && victim.Team == ownerTeam) continue;

            float distance = (hit.bounds.center - transform.position).sqrMagnitude;
            if (distance >= best) continue;
            if (!HasLineOfSight(hit)) continue;

            best = distance;
            bestTarget = hit;
        }

        return bestTarget;
    }

    private static bool IsTargetAlive(Collider targetCollider)
    {
        if (targetCollider == null) return false;

        IDamageable victim = targetCollider.GetComponentInParent<IDamageable>();
        return victim != null && !victim.IsDead;
    }

    private bool HasLineOfSight(Collider candidate)
    {
        Vector3 origin = transform.position;
        Vector3 destination = candidate.bounds.center;
        Vector3 direction = destination - origin;
        float distance = direction.magnitude;
        if (distance <= 0.05f) return true;

        if (!Physics.Raycast(origin, direction / distance, out RaycastHit hit, distance, ~0,
                QueryTriggerInteraction.Ignore))
        {
            return true;
        }

        if (hit.collider == candidate) return true;
        if (hit.collider.transform.root == candidate.transform.root) return true;
        if (spec.Owner != null && hit.collider.transform.root == spec.Owner.root) return true;

        return hit.collider.GetComponentInParent<IDamageable>() != null;
    }

    /// <summary>
    /// Взрыв: вспышка, зона урона или яд на всех в радиусе. Магия не проверяет
    /// линию видимости от кастера: снаряд уже сам прилетел в точку и там взорвался.
    /// </summary>
    private void Impact(Vector3 point)
    {
        if (exploded) return;
        exploded = true;

        if (spec.ImpactPrefab != null)
        {
            GameObject impact = Instantiate(spec.ImpactPrefab, point, transform.rotation);
            Destroy(impact, 5f);
        }

        Transform owner = spec.Owner != null ? spec.Owner : transform.root;

        if (spec.DotOnHit)
        {
            ApplyDotInRadius(point, owner);
        }
        else
        {
            MagicZone.Spawn(point, spec.Radius, spec.Power, spec.HitboxLifetime,
                owner, spec.Layers, spec.DamageTag, false);
        }

        Destroy(gameObject);
    }

    private void ApplyDotInRadius(Vector3 point, Transform owner)
    {
        Collider[] hits = new Collider[32];
        int count = Physics.OverlapSphereNonAlloc(point, Mathf.Max(0.1f, spec.Radius), hits,
            spec.Layers, QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
        {
            Collider hit = hits[i];
            if (hit == null) continue;

            IDamageable victim = hit.GetComponentInParent<IDamageable>();
            if (victim == null || victim.IsDead) continue;
            if (ownerTeam != CombatTeam.Neutral && victim.Team == ownerTeam) continue;

            Transform dotRoot = victim.DamageRoot != null ? victim.DamageRoot : hit.transform;
            if (owner != null && dotRoot == owner.root) continue;

            MagicDotEffect.Apply(dotRoot, spec.Power, spec.DotDuration,
                spec.DotTickInterval, owner != null ? owner.gameObject : gameObject);
        }
    }

    private static CombatTeam ResolveTeam(Transform owner)
    {
        if (owner == null) return CombatTeam.Neutral;

        IDamageable damageable = owner.GetComponentInParent<IDamageable>();
        return damageable != null ? damageable.Team : CombatTeam.Neutral;
    }
}
