using UnityEngine;

/// <summary>
/// Боевые звуки одним компонентом: замах, попадание, блок, смерть и каст.
/// Сначала пытается играть id из SoundLibrary, а если библиотеки нет —
/// падает на клипы, назначенные в инспекторе. Живёт на игроке.
/// </summary>
[DisallowMultipleComponent]
public class CombatAudio : MonoBehaviour
{
    [Header("Клипы (fallback)")]
    [Tooltip("Свист замаха: играет в начале удара игрока.")]
    [SerializeField] private AudioClip swingClip;
    [Tooltip("Попадание по живой цели.")]
    [SerializeField] private AudioClip hitClip;
    [Tooltip("Успешный блок.")]
    [SerializeField] private AudioClip blockClip;
    [Tooltip("Смерть цели: добивание врага.")]
    [SerializeField] private AudioClip deathClip;
    [Tooltip("Каст магии.")]
    [SerializeField] private AudioClip castClip;

    [Header("Идентификаторы библиотеки")]
    [SerializeField] private string swingId = "combat.swing.light";
    [SerializeField] private string hitId = "combat.hit.flesh";
    [SerializeField] private string blockId = "combat.block";
    [SerializeField] private string deathId = "combat.death.humanoid";
    [SerializeField] private string castId = "combat.cast.generic";

    [Header("Громкость")]
    [SerializeField, Range(0f, 1f)] private float volume = 0.7f;
    [Tooltip("Минимальный интервал между звуками попадания: спам ударов не должен трещать.")]
    [SerializeField, Min(0f)] private float impactCooldown = 0.04f;

    [Header("Ссылки")]
    [Tooltip("Источник звука. Пусто — создаётся на этом объекте.")]
    [SerializeField] private AudioSource audioSource;

    private float lastImpactTime = -10f;
    private bool initialized;

    /// <summary>Замах игрока: вызывается <see cref="PlayerController"/> на старте атаки.</summary>
    public void PlaySwing()
    {
        Play(swingId, swingClip, RandomPitch(0.95f, 1.05f));
    }

    /// <summary>Каст магии: вызывается <see cref="AbilitySystem"/> при запуске способности.</summary>
    public void PlayCast()
    {
        Play(castId, castClip, 1f);
    }

    /// <summary>
    /// Идемпотентная инициализация: в EditMode Unity не вызывает <c>Awake</c>,
    /// поэтому тесты входят этим же путём, что и игра.
    /// </summary>
    internal void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = volume;
    }

    private void Awake()
    {
        EnsureInitialized();
    }

    private void OnEnable()
    {
        CombatEvents.Impact += HandleImpact;
    }

    private void OnDisable()
    {
        CombatEvents.Impact -= HandleImpact;
    }

    /// <summary>Звук по факту попадания: блок, смерть и обычный удар различаются по виду.</summary>
    private void HandleImpact(CombatImpact impact)
    {
        // Тики яда и периодических зон не озвучиваем как удары: иначе бой
        // превращается в трещотку. Добивание всё равно должно звучать.
        if ((impact.IsDamageOverTime || impact.IsPeriodic) && impact.Kind != ImpactKind.Killed) return;

        if (impact.Kind == ImpactKind.Blocked)
        {
            Play(blockId, blockClip, 1f);
            return;
        }

        if (Time.unscaledTime - lastImpactTime < impactCooldown) return;
        lastImpactTime = Time.unscaledTime;

        if (impact.Kind == ImpactKind.Killed)
        {
            // Смерть игрока озвучивает PlayerAudioFeedback, разрушение объектов мира —
            // HarvestableAudio. десь только существа, чтобы не дублировать звук.
            string deathId = ResolveDeathId(impact.Victim);
            if (deathId != null) Play(deathId, deathClip, 1f);
            return;
        }

        Play(ResolveHitId(impact.Victim), hitClip, RandomPitch(0.97f, 1.03f));
    }

    private string ResolveHitId(Transform victim)
    {
        if (victim == null) return hitId;

        if (victim.GetComponent<HarvestableObject>() != null)
        {
            ResourceType type = victim.GetComponent<HarvestableObject>().GetResourceType();
            return type == ResourceType.Stone ? "combat.hit.stone" : "combat.hit.wood";
        }

        return hitId;
    }

    /// <summary>null — смерть озвучивает другой компонент, здесь звук не нужен.</summary>
    private string ResolveDeathId(Transform victim)
    {
        if (victim == null) return deathId;
        if (victim.GetComponent<HarvestableObject>() != null) return null;
        if (victim.GetComponent<PlayerHealth>() != null) return null;

        if (victim.GetComponent<AnimalAI>() != null) return "combat.death.animal";
        return deathId;
    }

    private void Play(string id, AudioClip fallback, float pitch)
    {
        if (string.IsNullOrEmpty(id) && fallback == null) return;

        AudioService service = AudioService.Instance;

        if (service != null && !string.IsNullOrEmpty(id) && service.Exists(id))
        {
            service.Play(id, volume, pitch);
            return;
        }

        if (fallback == null) return;

        EnsureInitialized();
        if (audioSource == null) return;

        audioSource.pitch = pitch;
        audioSource.PlayOneShot(fallback, volume);
    }

    private static float RandomPitch(float min, float max)
    {
        return Random.Range(min, max);
    }

    /// <summary>Ссылка на источник звука для тестов: он обязан быть ровно один.</summary>
    internal AudioSource SourceForTests => audioSource;
}