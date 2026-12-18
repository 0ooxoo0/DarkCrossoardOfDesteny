using DarkCrossroad.Movement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Мирное животное: бродит вокруг стартовой точки и убегает после удара.
/// Не атакует; смерть и добычу обрабатывает <see cref="HarvestableObject"/>.
/// </summary>
[DisallowMultipleComponent]
public class AnimalAI : MonoBehaviour
{
    private enum State
    {
        Wander,
        Idle,
        Flee,
        Dead
    }

    [Header("Блуждание")]
    [SerializeField, Min(0f)] private float wanderRadius = 8f;
    [SerializeField, Min(0f)] private float wanderSpeed = 1.2f;
    [SerializeField, Min(0f)] private float idleSeconds = 2f;

    [Header("Побег")]
    [SerializeField, Min(0f)] private float fleeSpeed = 4f;
    [SerializeField, Min(0.1f)] private float fleeSeconds = 4f;

    [Header("Ссылки")]
    [SerializeField] private HarvestableObject health;

    private State state = State.Wander;
    private Vector3 homePosition;
    private Vector3 wanderTarget;
    private float stateTimer;
    private float fleeTimer;
    private Transform threat;
    private BaseMove mover;

    /// <summary>Убегает ли животное прямо сейчас.</summary>
    public bool IsFleeing => state == State.Flee;

    private void Awake()
    {
        homePosition = transform.position;

        if (health == null) health = GetComponent<HarvestableObject>();

        // Животное не должно иметь коллайдеров: они блокируют игрока и цепляют камеру.
        // Убираем до добавления BaseMove, чтобы он не подхватил старую коробку
        // как размер тела и не создал капсулу.
        StripColliders();

        // Движение ведёт BaseMove: высота, склоны и статика — данные мира. Агент выключен,
        // иначе он перетягивал бы трансформ на навмеш и спорил с движением.
        mover = GetComponent<BaseMove>();
        if (mover == null) mover = gameObject.AddComponent<BaseMove>();

        NavMeshAgent legacyAgent = GetComponent<NavMeshAgent>();
        if (legacyAgent != null) legacyAgent.enabled = false;
    }

    private void StripColliders()
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider == null) continue;
            collider.enabled = false;
            if (Application.isPlaying) Destroy(collider);
            else DestroyImmediate(collider);
        }
    }

    private void OnEnable()
    {
        if (health != null)
        {
            health.Damaged += HandleDamaged;
            health.OnDied += HandleDied;
        }
    }

    private void OnDisable()
    {
        if (health != null)
        {
            health.Damaged -= HandleDamaged;
            health.OnDied -= HandleDied;
        }
    }

    private void Start()
    {
        PickWanderTarget();
    }

    private void Update()
    {
        if (state == State.Dead) return;

        switch (state)
        {
            case State.Wander:
                if (HasArrived())
                {
                    state = State.Idle;
                    stateTimer = idleSeconds;
                    StopMoving();
                }
                else
                {
                    MoveTo(wanderTarget, wanderSpeed);
                }

                break;

            case State.Idle:
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f)
                {
                    PickWanderTarget();
                    state = State.Wander;
                }

                break;

            case State.Flee:
                fleeTimer -= Time.deltaTime;
                if (fleeTimer <= 0f)
                {
                    state = State.Idle;
                    stateTimer = idleSeconds;
                    StopMoving();
                    break;
                }

                MoveTo(ComputeFleeTarget(), fleeSpeed);
                break;
        }
    }

    private void HandleDamaged(float damage)
    {
        threat = ResolveThreat();
        state = State.Flee;
        fleeTimer = fleeSeconds;
    }

    private void HandleDied(HarvestableObject deadObject, Vector3 position)
    {
        state = State.Dead;
        StopMoving();
    }

    private Transform ResolveThreat()
    {
        PlayerHealth player = FindFirstObjectByType<PlayerHealth>();
        return player != null ? player.transform : null;
    }

    private void PickWanderTarget()
    {
        Vector2 circle = Random.insideUnitCircle * wanderRadius;
        wanderTarget = homePosition + new Vector3(circle.x, 0f, circle.y);
    }

    private Vector3 ComputeFleeTarget()
    {
        Vector3 away = threat != null
            ? transform.position - threat.position
            : transform.forward;

        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
            away = -transform.forward;

        return transform.position + away.normalized * (wanderRadius * 2f);
    }

    private bool HasArrived()
    {
        Vector3 delta = wanderTarget - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude <= 0.09f;
    }

    private void MoveTo(Vector3 position, float speed)
    {
        Vector3 direction = position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return;

        direction.Normalize();
        float step = speed * Time.deltaTime;

        if (mover != null) mover.Move(direction, step);
        else transform.position += direction * step;

        Quaternion facing = Quaternion.LookRotation(direction);
        if (mover != null) mover.SetRotation(facing);
        else transform.rotation = facing;
    }

    private void StopMoving()
    {
    }
}
