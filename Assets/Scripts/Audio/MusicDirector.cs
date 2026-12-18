using System.Collections.Generic;
using UnityEngine;

public enum MusicContext
{
    Menu = 0,
    Exploration = 1,
    Dungeon = 2,
    Combat = 3
}

/// <summary>
/// Фоновая музыка: плейлист на контекст, кроссфейд между треками,
/// приглушение на паузе и стингеры поверх. Не останавливается на паузе,
/// поэтому время только unscaled.
/// </summary>
[DisallowMultipleComponent]
public sealed class MusicDirector : MonoBehaviour
{
    private const float DefaultCrossfade = 1.5f;

    public static MusicDirector Instance { get; private set; }

    private static readonly Dictionary<MusicContext, string[]> Playlists = new Dictionary<MusicContext, string[]>
    {
        { MusicContext.Menu, new[] { "music.menu" } },
        { MusicContext.Exploration, new[] { "music.exploration.1", "music.exploration.2", "music.exploration.3", "music.exploration.4" } },
        { MusicContext.Dungeon, new[] { "music.dungeon.1", "music.dungeon.2", "music.dungeon.3" } },
        { MusicContext.Combat, new[] { "music.combat" } }
    };

    private AudioSource sourceA;
    private AudioSource sourceB;
    private AudioSource stingerSource;
    private bool aIsActive = true;

    private MusicContext currentContext = MusicContext.Exploration;
    private int lastTrackIndex = -1;
    private float fadeSpeed = 1f;
    private float retryAt;
    private bool ducked;
    private bool pauseDucked;
    private bool stingerDucked;
    private float duckMultiplier = 1f;
    private SoundLibrary library;
    private bool missingReported;

    public MusicContext CurrentContext => currentContext;
    public bool IsDucked => ducked;

    public static MusicDirector EnsureExists()
    {
        if (Instance != null) return Instance;

        MusicDirector existing = FindFirstObjectByType<MusicDirector>(FindObjectsInactive.Exclude);
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("MusicDirector");
        go.AddComponent<MusicDirector>();
        return Instance;
    }

    /// <summary>Переключает контекст. Если контекст тот же и трек играет — ничего не делает.</summary>
    public void PlayContext(MusicContext context, float fade = DefaultCrossfade)
    {
        if (currentContext == context && ActiveSource.isPlaying) return;

        currentContext = context;
        retryAt = 0f;
        PlayNextTrack(fade);
    }

    public void PlayStinger(string id, float duckSeconds = 2f)
    {
        AudioClip clip = ResolveClip(id);
        if (clip == null) return;

        if (stingerSource == null) return;
        stingerSource.clip = clip;
        stingerSource.loop = false;
        stingerSource.pitch = 1f;
        stingerSource.volume = Mathf.Clamp01(AudioSettingsStore.Get(AudioChannel.Music) * 0.9f);
        stingerSource.Play();

        if (duckSeconds > 0f)
        {
            stingerDucked = true;
            ApplyDuckState();
            CancelInvoke(nameof(Unduck));
            Invoke(nameof(Unduck), duckSeconds);
        }
    }

    /// <summary>Приглушение паузой/панелями. Не конфликтует с таймером стингера.</summary>
    public void SetDucked(bool value)
    {
        pauseDucked = value;
        ApplyDuckState();
    }

    private void ApplyDuckState()
    {
        ducked = pauseDucked || stingerDucked;
        duckMultiplier = Mathf.MoveTowards(duckMultiplier, ducked ? 0.35f : 1f, Time.unscaledDeltaTime * 4f);
    }

    public void Stop(float fade = 1f)
    {
        if (sourceA != null) StartFade(sourceA, 0f, 0f, fade);
        if (sourceB != null) StartFade(sourceB, 0f, 0f, fade);
    }

    /// <summary>Пересчитывает громкость после изменения настроек.</summary>
    public void RefreshVolume()
    {
        if (ActiveSource != null)
            ActiveSource.volume = Mathf.Clamp01(AudioSettingsStore.Get(AudioChannel.Music) * duckMultiplier);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        transform.SetParent(null);
        DontDestroyOnLoad(gameObject);

        sourceA = CreateSource("Music A");
        sourceB = CreateSource("Music B");
        stingerSource = CreateSource("Stinger");
        stingerSource.spatialBlend = 0f;
        stingerSource.loop = false;

        AudioSettingsStore.Changed += RefreshVolume;
    }

    private void OnDestroy()
    {
        AudioSettingsStore.Changed -= RefreshVolume;
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        duckMultiplier = Mathf.MoveTowards(duckMultiplier, ducked ? 0.35f : 1f, Time.unscaledDeltaTime * 4f);

        AudioSource active = ActiveSource;
        if (active == null) return;

        if (fadeSpeed > 0f)
            fadeSpeed = Mathf.MoveTowards(fadeSpeed, 0f, Time.unscaledDeltaTime);

        float targetVolume = Mathf.Clamp01(AudioSettingsStore.Get(AudioChannel.Music) * duckMultiplier);

        float step = fadeSpeed > 0.001f ? Time.unscaledDeltaTime / fadeSpeed : 1f;
        active.volume = Mathf.MoveTowards(active.volume, targetVolume, step);

        AudioSource idle = aIsActive ? sourceB : sourceA;
        if (idle != null && idle.isPlaying && idle.volume > 0f)
            idle.volume = Mathf.MoveTowards(idle.volume, 0f, Time.unscaledDeltaTime / Mathf.Max(0.2f, fadeSpeed));

        // ервый трек может не найтись, если Resources ещё не готов: пробуем снова.
        if (!active.isPlaying && fadeSpeed <= 0f && Time.unscaledTime >= retryAt)
        {
            retryAt = Time.unscaledTime + 1f;
            PlayNextTrack(DefaultCrossfade);
        }
    }

    private AudioSource ActiveSource => aIsActive ? sourceA : sourceB;

    private void PlayNextTrack(float fade)
    {
        string[] playlist = Playlists.TryGetValue(currentContext, out string[] tracks) && tracks.Length > 0
            ? tracks
            : null;

        if (playlist == null)
        {
            Debug.LogWarning("[Music] нет плейлиста для контекста " + currentContext);
            return;
        }

        int index = PickIndex(playlist.Length);
        lastTrackIndex = index;

        AudioClip clip = ResolveClip(playlist[index]);
        if (clip == null)
        {
            // Библиотека не собрана: молчим, но не спамим каждую секунду.
            if (!missingReported)
            {
                missingReported = true;
                Debug.LogWarning("[Music] клип не найден: " + playlist[index] + ". Пересоберите SoundLibrary.");
            }

            return;
        }

        AudioSource next = aIsActive ? sourceB : sourceA;
        AudioSource previous = ActiveSource;

        next.clip = clip;
        next.loop = true;
        next.pitch = 1f;
        next.volume = 0f;
        next.Play();

        aIsActive = !aIsActive;
        fadeSpeed = Mathf.Max(0.2f, fade);

        if (previous != null && previous.isPlaying)
            previous.volume = Mathf.Clamp01(AudioSettingsStore.Get(AudioChannel.Music));
    }

    private int PickIndex(int count)
    {
        if (count <= 1) return 0;
        int index = Random.Range(0, count);
        if (index == lastTrackIndex) index = (index + 1) % count;
        return index;
    }

    private AudioClip ResolveClip(string id)
    {
        if (library == null) library = Resources.Load<SoundLibrary>(SoundLibrary.ResourcesPath);
        if (library == null) return null;
        return library.TryGet(id, out SoundDefinition definition) ? definition.PickClip() : null;
    }

    private AudioSource CreateSource(string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);

        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
        source.volume = 0f;
        return source;
    }

    private void StartFade(AudioSource source, float from, float to, float duration)
    {
        if (source == null) return;
        source.volume = from;
        if (to <= 0.001f) source.Stop();
    }

    private void Unduck()
    {
        stingerDucked = false;
        ApplyDuckState();
    }
}