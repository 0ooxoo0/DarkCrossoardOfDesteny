using UnityEngine;

/// <summary>
/// Один переиспользуемый экземпляр огня в руке при прицеливании/касте магии.
/// Префабы костров (Blue Fire и др.) рассчитаны на сцену, поэтому при создании
/// нормализуются: малый масштаб, без дыма/дисторшна/фона, ограниченный maxParticles,
/// playOnAwake=false и loop=false. Включается только в прицеле или коротко на касте.
/// </summary>
[DisallowMultipleComponent]
public class SpellHandVfx : MonoBehaviour
{
    public const float HandScale = 0.085f;
    public const float CastHoldSeconds = 0.5f;
    public const int MaxParticlesPerSystem = 64;

    private static readonly string[] DisabledSystemNames =
    {
        "Smoke", "DistortionSmoke", "BackgroundFire", "BackFire", "BlackFire"
    };

    [Tooltip("Префаб огня в руке: Blue Fire / Real Fire / Pixel Fire (будет нормализован).")]
    [SerializeField] private GameObject handFirePrefab;
    [Tooltip("Масштаб экземпляра огня в руке (0.07–0.10).")]
    [SerializeField] private float handScale = HandScale;
    [Tooltip("Сколько секунд огонь держится в руке после каста.")]
    [SerializeField] private float castHoldSeconds = CastHoldSeconds;

    private SpellHandAnchor anchor;
    private MagicAimController aimController;
    private PlayerHealth health;
    private PlayerController playerController;
    private WeaponManager weaponManager;
    private UiManager uiManager;
    private float nextUiScan;
    private GameObject instance;
    private ParticleSystem[] activeSystems = new ParticleSystem[0];
    private float castRemaining;
    private bool emitting;
    private bool weaponSubscribed;

    public bool IsEmitting => emitting;
    public GameObject Instance => instance;
    public float CastRemaining => castRemaining;

    /// <summary>Чистая логика включения: огонь горит только в прицеле/на касте и не в блокировке.</summary>
    public static bool ShouldEmit(bool aiming, bool casting, bool blocked)
    {
        return !blocked && (aiming || casting);
    }

    public static bool IsDisabledSystemName(string systemName)
    {
        if (string.IsNullOrEmpty(systemName)) return false;
        for (int i = 0; i < DisabledSystemNames.Length; i++)
        {
            if (string.Equals(systemName, DisabledSystemNames[i], System.StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>Нормализует экземпляр префаба костра под огонь в руке.</summary>
    public static void ConfigureInstance(GameObject root, float instanceScale = HandScale)
    {
        if (root == null) return;

        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one * Mathf.Clamp(instanceScale, 0.05f, 0.12f);

        ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null) continue;

            if (IsDisabledSystemName(system.gameObject.name))
            {
                system.gameObject.SetActive(false);
                continue;
            }

            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = Mathf.Min(Mathf.Max(1, main.maxParticles), MaxParticlesPerSystem);
            main.stopAction = ParticleSystemStopAction.None;
        }
    }

    public void Initialize(SpellHandAnchor anchorOverride, GameObject prefabOverride = null)
    {
        anchor = anchorOverride != null ? anchorOverride : ResolveAnchor();
        if (anchor != null) anchor.EnsureInitialized();
        if (prefabOverride != null) handFirePrefab = prefabOverride;
        ResolveReferences(false);
    }

    public void NotifyCast(float seconds = -1f)
    {
        float hold = seconds > 0f ? seconds : Mathf.Max(0.05f, castHoldSeconds);
        castRemaining = Mathf.Max(castRemaining, hold);
    }

    public void NotifyWeaponChanged()
    {
        castRemaining = 0f;
        ApplyEmission(false);
    }

    private void Awake()
    {
        ResolveReferences(true);
    }

    private void OnEnable()
    {
        ResolveReferences(true);
    }

    private void OnDisable()
    {
        ApplyEmission(false);
    }

    private void OnDestroy()
    {
        if (weaponManager != null) weaponManager.OnWeaponEquipped -= HandleWeaponEquipped;
        weaponSubscribed = false;
        SafeDestroy(instance);
        instance = null;
        activeSystems = new ParticleSystem[0];
    }

    private void Update()
    {
        ResolveReferences(true);

        float dt = Time.deltaTime;
        if (castRemaining > 0f) castRemaining = Mathf.Max(0f, castRemaining - dt);

        bool aiming = aimController != null && aimController.IsAiming;
        bool casting = castRemaining > 0f;
        bool blocked = IsBlocked();
        ApplyEmission(ShouldEmit(aiming, casting, blocked));
    }

    internal void TickForTests(float deltaTime, bool aiming, bool blocked)
    {
        if (deltaTime > 0f && castRemaining > 0f)
            castRemaining = Mathf.Max(0f, castRemaining - deltaTime);

        ApplyEmission(ShouldEmit(aiming, castRemaining > 0f, blocked));
    }

    private bool IsBlocked()
    {
        if (Time.timeScale <= 0f) return true;
        if (health != null && health.IsDead) return true;
        if (playerController != null && playerController.IsMeditationLocked) return true;
        if (uiManager != null && uiManager.IsOpen) return true;
        if (CultivationUIRoot.Instance != null && CultivationUIRoot.Instance.IsInputBlocked) return true;
        return false;
    }

    private void ResolveReferences(bool scanUi)
    {
        if (anchor == null) anchor = ResolveAnchor();
        if (anchor != null) anchor.EnsureInitialized();
        if (aimController == null) aimController = GetComponent<MagicAimController>();
        if (health == null) health = GetComponent<PlayerHealth>();
        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (weaponManager == null)
        {
            weaponManager = GetComponent<WeaponManager>();
            SubscribeWeapon();
        }

        if (scanUi && uiManager == null && Time.unscaledTime >= nextUiScan)
        {
            nextUiScan = Time.unscaledTime + 1f;
            uiManager = FindFirstObjectByType<UiManager>();
        }
    }

    private SpellHandAnchor ResolveAnchor()
    {
        SpellHandAnchor found = GetComponent<SpellHandAnchor>();
        if (found == null) found = gameObject.AddComponent<SpellHandAnchor>();
        return found;
    }

    private void SubscribeWeapon()
    {
        if (weaponSubscribed || weaponManager == null) return;
        weaponManager.OnWeaponEquipped += HandleWeaponEquipped;
        weaponSubscribed = true;
    }

    private void HandleWeaponEquipped(WeaponData weapon)
    {
        NotifyWeaponChanged();
    }

    private void ApplyEmission(bool value)
    {
        if (value == emitting && !(value && instance == null)) return;

        if (value)
        {
            EnsureInstance();
            if (instance == null)
            {
                emitting = false;
                return;
            }

            instance.SetActive(true);
            if (Application.isPlaying)
            {
                for (int i = 0; i < activeSystems.Length; i++)
                {
                    ParticleSystem system = activeSystems[i];
                    if (system == null) continue;
                    if (system.gameObject.activeInHierarchy) system.Play(true);
                }
            }

            emitting = true;
            return;
        }

        if (instance != null)
        {
            if (Application.isPlaying)
            {
                for (int i = 0; i < activeSystems.Length; i++)
                {
                    ParticleSystem system = activeSystems[i];
                    if (system != null) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }

            instance.SetActive(false);
        }

        emitting = false;
    }

    private void EnsureInstance()
    {
        if (instance != null) return;
        if (anchor == null) anchor = ResolveAnchor();
        if (anchor == null) return;
        anchor.EnsureInitialized();
        if (anchor.Muzzle == null && anchor.Hand == null) return;
        if (handFirePrefab == null) return;

        Transform parent = anchor.Muzzle != null ? anchor.Muzzle : anchor.Hand;
        instance = Instantiate(handFirePrefab, parent, false);
        instance.name = "SpellHandFire";
        ConfigureInstance(instance, handScale);

        // Собираем активные PS, пока корень ещё включён: выключенные дым/фон не трогаем.
        ParticleSystem[] all = instance.GetComponentsInChildren<ParticleSystem>(true);
        int activeCount = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.activeInHierarchy) activeCount++;
        }

        activeSystems = new ParticleSystem[activeCount];
        int write = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.activeInHierarchy)
                activeSystems[write++] = all[i];
        }

        instance.SetActive(false);
    }

    private static void SafeDestroy(GameObject target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
