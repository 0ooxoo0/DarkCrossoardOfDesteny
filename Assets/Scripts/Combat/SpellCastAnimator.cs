using UnityEngine;

/// <summary>
/// Каст-анимации поверх единого PlayerCombat.controller без подмены runtimeAnimatorController:
/// слой CastAim (CastingLoop на верхнюю часть тела при прицеле магии) и слой Cast
/// (SpellCast one-shot на время каста). Индексы слоёв и клип кэшируются, веса
/// меняются плавно; работает одинаково с мечом и кулаками.
/// </summary>
[DisallowMultipleComponent]
public class SpellCastAnimator : MonoBehaviour
{
    public const string CastAimLayerName = "CastAim";
    public const string CastLayerName = "Cast";
    public const string CastingLoopClipName = "CastingLoop";
    public const string SpellCastClipName = "SpellCast";
    public const float AimWeightSpeed = 8f;
    public const float CastFadeSpeed = 10f;
    public const float CastClipSpeed = 1.25f;
    public const float DefaultCastDuration = 1.2f;

    [SerializeField] private Animator animator;
    [SerializeField] private string castAimLayer = CastAimLayerName;
    [SerializeField] private string castLayer = CastLayerName;

    private MagicAimController aimController;
    private PlayerHealth health;
    private PlayerController playerController;
    private AnimationClip layerCastClip;
    private RuntimeAnimatorController cachedController;
    private int castAimLayerIndex = -1;
    private int castLayerIndex = -1;
    private int castAimStateHash;
    private int castStateHash;
    private float aimWeight;
    private float castWeight;
    private float castRemaining;
    private float castDuration;
    private bool castActive;
    private bool initialized;

    public bool HasCastLayers => castAimLayerIndex >= 0 && castLayerIndex >= 0;
    public float AimWeight => aimWeight;
    public float CastWeight => castWeight;
    public bool IsCastPlaying => castActive;
    public float CastDuration => castDuration;
    internal int CastAimLayerIndex => castAimLayerIndex;
    internal int CastLayerIndex => castLayerIndex;
    internal AnimationClip LayerCastClip => layerCastClip;

    private void Awake()
    {
        EnsureInitialized();
    }

    /// <summary>Чистая логика плавного веса: MoveTowards без рывков.</summary>
    public static float StepWeight(float current, float target, float speed, float deltaTime)
    {
        if (deltaTime <= 0f) return current;
        return Mathf.MoveTowards(current, target, Mathf.Max(0f, speed) * deltaTime);
    }

    public void EnsureInitialized()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (aimController == null) aimController = GetComponent<MagicAimController>();
        if (health == null) health = GetComponent<PlayerHealth>();
        if (playerController == null) playerController = GetComponent<PlayerController>();

        if (animator == null) return;
        RuntimeAnimatorController controller = animator.runtimeAnimatorController;
        if (initialized && cachedController == controller) return;

        cachedController = controller;
        initialized = true;
        aimWeight = 0f;
        castWeight = 0f;
        castRemaining = 0f;
        castActive = false;
        castAimLayerIndex = -1;
        castLayerIndex = -1;
        castAimStateHash = 0;
        castStateHash = 0;
        layerCastClip = null;

        if (controller == null) return;

        castAimLayerIndex = ResolveLayerIndex(animator, castAimLayer);
        castLayerIndex = ResolveLayerIndex(animator, castLayer);
        if (castAimLayerIndex < 0 || castLayerIndex < 0)
        {
            castAimLayerIndex = -1;
            castLayerIndex = -1;
            return;
        }

        castAimStateHash = Animator.StringToHash(CastingLoopClipName);
        castStateHash = Animator.StringToHash(SpellCastClipName);

        AnimationClip[] clips = controller.animationClips;
        if (clips != null)
        {
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                if (clip != null && clip.name == SpellCastClipName)
                {
                    layerCastClip = clip;
                    break;
                }
            }
        }

        ApplyWeights();
    }

    /// <summary>Можно ли проиграть каст слоем Cast (SpellCast), а не override-фолбэком.</summary>
    public bool CanPlay(AnimationClip clip)
    {
        EnsureInitialized();
        if (!HasCastLayers) return false;
        if (clip == null) return true;
        if (layerCastClip == null) return clip.name == SpellCastClipName;
        return clip == layerCastClip || clip.name == layerCastClip.name || clip.name == SpellCastClipName;
    }

    /// <summary>Запускает одноразовую анимацию каста SpellCast на слое Cast.</summary>
    public bool PlayCast(AnimationClip clip = null)
    {
        if (!CanPlay(clip)) return false;

        float clipLength = layerCastClip != null
            ? layerCastClip.length
            : (clip != null ? clip.length : DefaultCastDuration);
        castDuration = Mathf.Max(0.15f, clipLength / CastClipSpeed);
        castRemaining = castDuration;
        castActive = true;
        castWeight = 1f;

        if (animator != null && Application.isPlaying)
        {
            if (castLayerIndex >= 0)
            {
                animator.Play(castStateHash, castLayerIndex, 0f);
                animator.SetLayerWeight(castLayerIndex, castWeight);
            }
        }

        return true;
    }

    private void Update()
    {
        EnsureInitialized();
        float dt = Time.deltaTime;
        bool aiming = aimController != null && aimController.IsAiming;
        bool blocked = IsBlocked();
        Tick(dt, aiming, blocked);
    }

    internal void TickForTests(float deltaTime, bool aiming, bool blocked)
    {
        EnsureInitialized();
        Tick(deltaTime, aiming, blocked);
    }

    private void Tick(float dt, bool aiming, bool blocked)
    {
        float aimTarget = aiming && !blocked ? 1f : 0f;
        aimWeight = StepWeight(aimWeight, aimTarget, AimWeightSpeed, dt);

        if (castRemaining > 0f)
        {
            castRemaining = Mathf.Max(0f, castRemaining - Mathf.Max(0f, dt));
            if (castRemaining <= 0f) castActive = false;
        }

        if (castActive && !blocked)
            castWeight = 1f;
        else
            castWeight = StepWeight(castWeight, 0f, CastFadeSpeed, dt);

        ApplyWeights();
    }

    private void ApplyWeights()
    {
        if (!Application.isPlaying) return;
        if (animator == null || castAimLayerIndex < 0 || castLayerIndex < 0) return;
        animator.SetLayerWeight(castAimLayerIndex, aimWeight);
        animator.SetLayerWeight(castLayerIndex, castWeight);
    }

    /// <summary>
    /// Индекс слоя по имени. В EditMode Animator ещё не создал playable-граф,
    /// поэтому есть фолбэк через reflection к layers контроллера (без UnityEditor).
    /// </summary>
    private static int ResolveLayerIndex(Animator target, string layerName)
    {
        if (target == null || string.IsNullOrEmpty(layerName)) return -1;

        int index = target.GetLayerIndex(layerName);
        if (index >= 0) return index;

        RuntimeAnimatorController controller = target.runtimeAnimatorController;
        if (controller == null) return -1;

        System.Reflection.PropertyInfo layersProperty = controller.GetType().GetProperty("layers");
        if (layersProperty == null) return -1;

        object value = layersProperty.GetValue(controller, null);
        if (!(value is System.Array layers)) return -1;

        for (int i = 0; i < layers.Length; i++)
        {
            object layer = layers.GetValue(i);
            if (layer == null) continue;
            System.Reflection.PropertyInfo nameProperty = layer.GetType().GetProperty("name");
            string name = nameProperty != null ? nameProperty.GetValue(layer, null) as string : null;
            if (name == layerName) return i;
        }

        return -1;
    }

    private bool IsBlocked()
    {
        if (Time.timeScale <= 0f) return true;
        if (health != null && health.IsDead) return true;
        if (playerController != null && playerController.IsMeditationLocked) return true;
        return false;
    }
}
