using DarkCrossroad.World;
using UnityEngine;

/// <summary>
/// Small swarm spider: scuttles straight towards the player's feet, bites on contact
/// (with a cooldown), gets squashed when stepped on or held in contact, and can be
/// killed by melee/magic via <see cref="IDamageable"/>. On death it leaves a flat 2D
/// decal (green tinted spider image) on the ground.
/// </summary>
[DisallowMultipleComponent]
public class SwarmSpider : MonoBehaviour, IDamageable
{
    private const float PlayerCapsuleRadius = 0.4f;

    [Header("Movement")]
    [SerializeField, Min(0f)] private float _moveSpeed = 1.8f;
    [SerializeField, Min(0f)] private float _turnSpeed = 720f;
    [SerializeField, Min(0f)] private float _wanderAngle = 22f;
    [SerializeField, Min(0.05f)] private float _wanderPeriod = 1.6f;
    [SerializeField, Min(0f)] private float _despawnDistance = 45f;

    [Header("Combat")]
    [Tooltip("Сколько урона выдерживает паук. 1–2 HP: любой удар оружием или магией убивает.")]
    [SerializeField, Min(1f)] private float _maxHealth = 1f;
    [Tooltip("Небольшой урон укуса при контакте с игроком.")]
    [SerializeField, Min(0f)] private float _biteDamage = 2f;
    [Tooltip("Минимальный интервал между укусами одного паука.")]
    [SerializeField, Min(0.05f)] private float _biteCooldown = 2.8f;
    [Tooltip("Сколько секунд паук может оставаться вплотную к стоящему игроку, прежде чем его раздавят.")]
    [SerializeField, Min(0f)] private float _contactSquashDelay = 1.2f;
    [Tooltip("Мировой радиус триггер-коллайдера, по которому попадают оружие и магия.")]
    [SerializeField, Min(0.05f)] private float _hitRadius = 0.4f;
    [Tooltip("Мировая высота триггер-коллайдера, по которому попадают оружие и магия.")]
    [SerializeField, Min(0.1f)] private float _hitHeight = 0.9f;

    [Header("Squash")]
    [Tooltip("Horizontal contact radius of the spider. Player capsule radius is added on top.")]
    [SerializeField, Min(0.01f)] private float _squashRadius = 0.45f;
    [Tooltip("Player feet must be within this vertical distance, otherwise the player is considered airborne.")]
    [SerializeField, Min(0.05f)] private float _squashMaxHeight = 0.8f;
    [Tooltip("Player must move at least this fast for an instant step-squash. Standing still still squashes after contact delay.")]
    [SerializeField, Min(0f)] private float _squashMinPlayerSpeed = 0.2f;
    [Tooltip("Flat 2D decal spawned in place of the spider.")]
    [SerializeField] private GameObject _squashDecalPrefab;
    [SerializeField, Min(0.05f)] private float _decalSize = 0.9f;
    [Tooltip("Tint applied to the squash decal sprite.")]
    [SerializeField] private Color _decalTint = new Color(0.32f, 1f, 0.38f, 1f);
    [Tooltip("Seconds before the decal is removed. 0 keeps it on the ground forever.")]
    [SerializeField, Min(0f)] private float _decalLifetime = 25f;
    [SerializeField, Min(0f)] private float _groundOffset = 0.02f;

    private Transform _target;
    private PlayerHealth _playerHealth;
    private MeditationController _playerMeditation;
    private Animator _animator;
    private HeightField _heightField;
    private float _wanderPhase;
    private Vector3 _lastPlayerPosition;
    private bool _hasPlayerSample;
    private bool _squashed;
    private float _health;
    private float _contactTimer;
    private float _nextBiteTime;

    public bool IsSquashed => _squashed;

    /// <summary>IDamageable: смерть/раздавливание уже произошло.</summary>
    public bool IsDead => _squashed;

    /// <summary>IDamageable: паук уничтожается сразу в Squash, отдельная задержка не нужна.</summary>
    public bool WillDie => _squashed;

    /// <summary>Пауки нейтральны: урон проходит и от игрока, и от врагов.</summary>
    public CombatTeam Team => CombatTeam.Neutral;

    /// <summary>Корень, по которому CombatHitbox отличает владельца от цели.</summary>
    public Transform DamageRoot => transform;

    /// <summary>Called by the spawner right after the spider is instantiated and scaled.</summary>
    public void Initialize(Transform target, GameObject squashDecalPrefab, float decalSize, float despawnDistance)
    {
        _target = target;
        ResolveTargetComponents();

        if (squashDecalPrefab != null) _squashDecalPrefab = squashDecalPrefab;
        if (decalSize > 0f) _decalSize = decalSize;
        if (despawnDistance > 0f) _despawnDistance = despawnDistance;

        // Масштаб префаба выставляется спавнером уже после Instantiate, поэтому размер
        // мирового триггер-коллайдера пересчитываем здесь.
        EnsureHitCollider();
    }

    private void Awake()
    {
        _health = Mathf.Max(1f, _maxHealth);

        _animator = GetComponentInChildren<Animator>(true);
        if (_animator != null)
        {
            // Movement is driven by this script, root motion would fight it.
            _animator.applyRootMotion = false;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        _wanderPhase = Random.value * Mathf.PI * 2f;
        EnsureHitCollider();
    }

    private void OnEnable()
    {
        PlayRunningAnimation();
    }

    private void Start()
    {
        PlayRunningAnimation();
        SnapToGround();
        EnsureHitCollider();
    }

    private void Update()
    {
        if (_squashed) return;

        // A huge delta time right after loading would fling spiders into the player.
        float deltaTime = Mathf.Min(Time.deltaTime, 0.05f);
        if (deltaTime <= 0f) return;

        if (_target == null)
        {
            _target = ResolvePlayer();
            if (_target == null) return;
            _hasPlayerSample = false;
            ResolveTargetComponents();
        }

        // Track how fast the player is actually moving: a moving player squashes spiders
        // without delay, a standing one crushes them after a short contact delay.
        Vector3 playerPosition = _target.position;
        float playerSpeed = 0f;
        if (_hasPlayerSample)
        {
            Vector3 playerDelta = playerPosition - _lastPlayerPosition;
            playerDelta.y = 0f;
            playerSpeed = playerDelta.magnitude / deltaTime;
        }
        _lastPlayerPosition = playerPosition;
        _hasPlayerSample = true;

        Vector3 position = transform.position;
        Vector3 toTarget = playerPosition - position;
        toTarget.y = 0f;

        float distance = toTarget.magnitude;
        if (_despawnDistance > 0f && distance > _despawnDistance)
        {
            DestroySafe(gameObject);
            return;
        }

        // У медитирующего в безопасной зоне Алтаря пауки не кусают и не подходят вплотную.
        if (_playerMeditation != null && _playerMeditation.IsMeditating && _playerMeditation.IsInSafeZone &&
            distance <= SafeMeditationRespectDistance)
        {
            _contactTimer = 0f;
            SnapToGround();
            return;
        }

        if (IsWithinSquashContact())
        {
            if (TrySquash(playerSpeed)) return;

            TryBite();
            _contactTimer += deltaTime;
            if (_contactTimer >= _contactSquashDelay)
            {
                Squash();
                return;
            }

            // Паук уже у ног: не толкаем его сквозь игрока, ждём раздавливания/укуса.
            SnapToGround();
            return;
        }

        _contactTimer = 0f;
        if (TrySquash(playerSpeed)) return;

        // Идём прямо к точке под ногами игрока; лёгкий вихляющий wander только на подходе.
        Vector3 direction = distance > 0.05f ? toTarget / distance : transform.forward;
        if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;

        float contactRadius = _squashRadius + PlayerCapsuleRadius;
        _wanderPhase += deltaTime / Mathf.Max(0.05f, _wanderPeriod) * Mathf.PI * 2f;
        float wanderStrength = distance > contactRadius + 1.5f ? 1f : 0f;
        float wander = Mathf.Sin(_wanderPhase) * _wanderAngle * wanderStrength;
        direction = Quaternion.Euler(0f, wander, 0f) * direction;

        if (_turnSpeed > 0f)
        {
            Quaternion desired = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, _turnSpeed * deltaTime);
        }

        if (_moveSpeed > 0f)
        {
            transform.position = position + direction * (_moveSpeed * deltaTime);
        }

        SnapToGround();
    }

    /// <summary>Forces the walk/run state so the spider is always animated.</summary>
    private void PlayRunningAnimation()
    {
        if (_animator == null || _animator.runtimeAnimatorController == null) return;

        int walkState = Animator.StringToHash("Walk");
        if (!_animator.HasState(0, walkState)) return;

        _animator.speed = 1f;
        _animator.Play(walkState, 0, Random.value);
    }

    // ------------------------------------------------------------------
    // Урон и смерть
    // ------------------------------------------------------------------

    public void TakeDamage(DamageInfo info)
    {
        if (_squashed) return;

        float amount = Mathf.Max(0f, info.Amount);
        if (amount <= 0f) return;

        if (_health <= 0f) _health = Mathf.Max(1f, _maxHealth);
        _health -= amount;
        if (_health > 0f) return;

        Squash();
    }

    private bool TrySquash(float playerSpeed)
    {
        if (_target == null) return false;
        if (playerSpeed < _squashMinPlayerSpeed) return false;
        if (!IsWithinSquashContact()) return false;

        Squash();
        return true;
    }

    private bool IsWithinSquashContact()
    {
        if (_target == null) return false;

        Vector3 offset = transform.position - _target.position;
        offset.y = 0f;

        float radius = _squashRadius + PlayerCapsuleRadius;
        if (offset.sqrMagnitude > radius * radius) return false;

        // Jumping over a spider must not squash it.
        return Mathf.Abs(transform.position.y - _target.position.y) <= _squashMaxHeight;
    }

    private void TryBite()
    {
        if (Time.time < _nextBiteTime) return;

        if (_playerHealth == null && _target != null)
            _playerHealth = _target.GetComponentInParent<PlayerHealth>();

        if (_playerHealth == null || _playerHealth.IsDead) return;

        _nextBiteTime = Time.time + Mathf.Max(0.05f, _biteCooldown);
        if (_biteDamage <= 0f) return;

        Vector3 hitPoint = _target.position + Vector3.up;
        _playerHealth.TakeDamage(new DamageInfo(_biteDamage, gameObject, hitPoint));
    }

    private void Squash()
    {
        if (_squashed) return;
        _squashed = true;

        SpawnDecal();
        DestroySafe(gameObject);
    }

    private void EnsureHitCollider()
    {
        if (_squashed) return;

        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            if (collider == null) continue;
            if (collider is CapsuleCollider && collider.gameObject == gameObject) continue;

            collider.enabled = false;
            DestroySafe(collider);
        }

        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        if (capsule == null) capsule = gameObject.AddComponent<CapsuleCollider>();

        capsule.direction = 1;
        capsule.isTrigger = true;

        // Размер задаём в мировых единицах: префабы пауков масштабируются спавнером (0.28).
        float scaleY = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y));
        float scaleXZ = Mathf.Max(0.0001f,
            Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z)));
        float worldRadius = Mathf.Max(0.05f, _hitRadius);
        float worldHeight = Mathf.Max(worldRadius * 2f, _hitHeight);

        capsule.radius = worldRadius / scaleXZ;
        capsule.height = worldHeight / scaleY;
        capsule.center = new Vector3(0f, worldHeight * 0.5f / scaleY, 0f);
        capsule.enabled = true;
    }

    private static void DestroySafe(Object target)
    {
        if (target == null) return;
        if (Application.isPlaying) Object.Destroy(target);
        else Object.DestroyImmediate(target);
    }

    private void SpawnDecal()
    {
        if (_squashDecalPrefab == null) return;

        Vector3 position = transform.position;
        float yaw = Random.Range(0f, 360f);
        Quaternion rotation = Quaternion.Euler(-90f, yaw, 0f);

        if (TrySampleGround(position.x, position.z, out float groundY))
        {
            position.y = groundY + _groundOffset;

            // Tilt the decal to follow the terrain slope so it does not clip into hills.
            if (TrySampleGround(position.x - 0.35f, position.z, out float left) &&
                TrySampleGround(position.x + 0.35f, position.z, out float right) &&
                TrySampleGround(position.x, position.z - 0.35f, out float back) &&
                TrySampleGround(position.x, position.z + 0.35f, out float forward))
            {
                Vector3 normal = new Vector3(left - right, 0.7f, back - forward).normalized;
                rotation = Quaternion.FromToRotation(Vector3.up, normal) * rotation;
                position += normal * _groundOffset;
            }
        }

        GameObject decal = Instantiate(_squashDecalPrefab, position, rotation);

        float size = _decalSize > 0f ? _decalSize : 0.9f;
        decal.transform.localScale = new Vector3(size, size, size);

        SpriteRenderer spriteRenderer = decal.GetComponentInChildren<SpriteRenderer>(true);
        if (spriteRenderer != null) spriteRenderer.color = _decalTint;

        if (_decalLifetime > 0f) Destroy(decal, _decalLifetime);
    }

    private void SnapToGround()
    {
        Vector3 position = transform.position;
        if (TrySampleGround(position.x, position.z, out float groundY))
        {
            position.y = groundY + _groundOffset;
            transform.position = position;
        }
    }

    private bool TrySampleGround(float x, float z, out float height)
    {
        if (_heightField == null)
        {
            WorldBootstrap bootstrap = WorldBootstrap.Active;
            if (bootstrap != null) _heightField = bootstrap.HeightField;
        }

        if (_heightField != null)
        {
            height = _heightField.SampleHeight(x, z);
            return true;
        }

        height = 0f;
        return false;
    }

    private const float SafeMeditationRespectDistance = 3f;

    private void ResolveTargetComponents()
    {
        _playerHealth = _target != null ? _target.GetComponentInParent<PlayerHealth>() : null;
        _playerMeditation = _target != null ? _target.GetComponentInParent<MeditationController>() : null;
    }

    private static Transform ResolvePlayer()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null) return player.transform;

        Camera camera = Camera.main;
        return camera != null ? camera.transform : null;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.6f);
        Vector3 center = transform.position;
        Gizmos.DrawWireSphere(new Vector3(center.x, center.y + 0.05f, center.z), _squashRadius + PlayerCapsuleRadius);
    }
}
