using DarkCrossroad.World;
using UnityEngine;

/// <summary>
/// Small swarm spider: scuttles towards the player, always plays the "Walk" state
/// and gets squashed when the player steps on it. On death it leaves a flat 2D
/// decal (green tinted spider image) on the ground.
/// </summary>
[DisallowMultipleComponent]
public class SwarmSpider : MonoBehaviour
{
    private const float PlayerCapsuleRadius = 0.4f;

    [Header("Movement")]
    [SerializeField, Min(0f)] private float _moveSpeed = 1.8f;
    [SerializeField, Min(0f)] private float _turnSpeed = 720f;
    [SerializeField, Min(0f)] private float _wanderAngle = 22f;
    [SerializeField, Min(0.05f)] private float _wanderPeriod = 1.6f;
    [Tooltip("Spiders keep this distance from the player instead of running into them.")]
    [SerializeField, Min(0.2f)] private float _standoffDistance = 1.4f;
    [Tooltip("Distance band around the standoff distance where the spider circles the player.")]
    [SerializeField, Min(0.01f)] private float _standoffTolerance = 0.25f;
    [SerializeField, Min(0f)] private float _despawnDistance = 40f;

    [Header("Squash")]
    [Tooltip("Horizontal contact radius of the spider. Player capsule radius is added on top.")]
    [SerializeField, Min(0.01f)] private float _squashRadius = 0.45f;
    [Tooltip("Player feet must be within this vertical distance, otherwise the player is considered airborne.")]
    [SerializeField, Min(0.05f)] private float _squashMaxHeight = 0.8f;
    [Tooltip("Player must move at least this fast for a spider to count as stepped on.")]
    [SerializeField, Min(0f)] private float _squashMinPlayerSpeed = 0.25f;
    [Tooltip("Flat 2D decal spawned in place of the spider.")]
    [SerializeField] private GameObject _squashDecalPrefab;
    [SerializeField, Min(0.05f)] private float _decalSize = 0.9f;
    [Tooltip("Tint applied to the squash decal sprite.")]
    [SerializeField] private Color _decalTint = new Color(0.32f, 1f, 0.38f, 1f);
    [Tooltip("Seconds before the decal is removed. 0 keeps it on the ground forever.")]
    [SerializeField, Min(0f)] private float _decalLifetime;
    [SerializeField, Min(0f)] private float _groundOffset = 0.02f;

    private Transform _target;
    private Animator _animator;
    private HeightField _heightField;
    private float _wanderPhase;
    private float _orbitSign;
    private Vector3 _lastPlayerPosition;
    private bool _hasPlayerSample;
    private bool _squashed;

    public bool IsSquashed => _squashed;

    /// <summary>Called by the spawner right after the spider is instantiated.</summary>
    public void Initialize(Transform target, GameObject squashDecalPrefab, float decalSize, float despawnDistance)
    {
        _target = target;

        if (squashDecalPrefab != null) _squashDecalPrefab = squashDecalPrefab;
        if (decalSize > 0f) _decalSize = decalSize;
        if (despawnDistance > 0f) _despawnDistance = despawnDistance;
    }

    private void Awake()
    {
        _animator = GetComponentInChildren<Animator>(true);
        if (_animator != null)
        {
            // Movement is driven by this script, root motion would fight it.
            _animator.applyRootMotion = false;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        _wanderPhase = Random.value * Mathf.PI * 2f;
        _orbitSign = Random.value < 0.5f ? -1f : 1f;
    }

    private void OnEnable()
    {
        PlayRunningAnimation();
    }

    private void Start()
    {
        PlayRunningAnimation();
        SnapToGround();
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
        }

        // Track how fast the player is actually moving: only a walking player
        // steps spiders dead, a standing one must not squash them by accident.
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

        if (TrySquash(playerSpeed)) return;

        Vector3 position = transform.position;
        Vector3 toTarget = _target.position - position;
        toTarget.y = 0f;

        float distance = toTarget.magnitude;
        if (_despawnDistance > 0f && distance > _despawnDistance)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 direction = distance > 0.05f ? toTarget / distance : transform.forward;
        if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;

        // Keep a ring around the player: approach, back off, or circle at the standoff
        // distance. This way spiders stay alive until the player actually steps on them.
        Vector3 radial = direction;
        float speedMultiplier = 1f;

        if (distance > _standoffDistance + _standoffTolerance)
        {
            direction = radial;
        }
        else if (distance < _standoffDistance - _standoffTolerance)
        {
            direction = -radial;
        }
        else
        {
            direction = Vector3.Cross(Vector3.up, radial) * _orbitSign;
            speedMultiplier = 0.8f;
        }

        _wanderPhase += deltaTime / Mathf.Max(0.05f, _wanderPeriod) * Mathf.PI * 2f;
        float wanderStrength = distance > _standoffDistance + _standoffTolerance ? 1f : 0.3f;
        float wander = Mathf.Sin(_wanderPhase) * _wanderAngle * wanderStrength;
        direction = Quaternion.Euler(0f, wander, 0f) * direction;

        if (_turnSpeed > 0f)
        {
            Quaternion desired = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, _turnSpeed * deltaTime);
        }

        if (_moveSpeed > 0f)
        {
            transform.position = position + direction * (_moveSpeed * speedMultiplier * deltaTime);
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

    private bool TrySquash(float playerSpeed)
    {
        if (_target == null) return false;

        if (playerSpeed < _squashMinPlayerSpeed) return false;

        Vector3 playerPosition = _target.position;
        Vector3 offset = transform.position - playerPosition;
        offset.y = 0f;

        float radius = _squashRadius + PlayerCapsuleRadius;
        if (offset.sqrMagnitude > radius * radius) return false;

        // Jumping over a spider must not squash it.
        if (Mathf.Abs(transform.position.y - playerPosition.y) > _squashMaxHeight) return false;

        Squash();
        return true;
    }

    private void Squash()
    {
        if (_squashed) return;
        _squashed = true;

        SpawnDecal();
        Destroy(gameObject);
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
