using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Единая точка воспроизведения: пул 2D/3D источников, кулдауны по id,
/// лупы с фейдом и общая громкость через <see cref="AudioSettingsStore"/>.
/// Живёт между сценами; дубли уничтожаются по <see cref="Instance"/>.
/// </summary>
[DisallowMultipleComponent]
public sealed class AudioService : MonoBehaviour
{
    private const int Pool2DCount = 12;
    private const int Pool3DCount = 8;
    private const int MaxLoops = 4;

    private sealed class LoopChannel
    {
        public AudioSource Source;
        public float TargetVolume;
        public float FadeSpeed;
        public float VolumeScale = 1f;
        public bool FadingOut;
    }

    public static AudioService Instance { get; private set; }

    private static readonly HashSet<string> ReportedMissing = new HashSet<string>();

    private AudioSource[] pool2D;
    private AudioSource[] pool3D;
    private readonly Dictionary<string, LoopChannel> loops = new Dictionary<string, LoopChannel>();
    private readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
    private readonly List<LoopChannel> loopOrder = new List<LoopChannel>(MaxLoops);

    private SoundLibrary library;
    private bool libraryMissingReported;

    public bool Verbose { get; set; }

    /// <summary>сточники 2D-пула: для тестов и диагностики.</summary>
    internal AudioSource[] Pool2DForTests => pool2D;

    /// <summary>Сколько лупов сейчас живо: для тестов идемпотентности.</summary>
    internal int ActiveLoopCount => loops.Count;

    /// <summary>Создаёт (или возвращает уже живой) сервис. Идемпотентно на любом количестве сцен.</summary>
    public static AudioService EnsureExists()
    {
        if (Instance != null) return Instance;

        // FindFirstObjectByType находит и DontDestroyOnLoad-объекты между сценами.
        AudioService existing = FindFirstObjectByType<AudioService>(FindObjectsInactive.Exclude);
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("AudioService");
        AudioService service = go.AddComponent<AudioService>();
        // В EditMode AddComponent не вызывает Awake, поэтому назначаем Instance явно,
        // чтобы EnsureExists() никогда не вернул null (меню/панели зовут Play сразу).
        if (Instance == null) Instance = service;
        return Instance;
    }

    public bool Exists(string id)
    {
        return Library != null && Library.Exists(id);
    }

    public void Play(string id, float volumeScale = 1f, float pitch = 1f)
    {
        if (string.IsNullOrEmpty(id)) return;
        PlayInternal(id, null, 0f, volumeScale, pitch, false);
    }

    public void PlayAt(string id, Vector3 position, float volumeScale = 1f, float pitch = 1f)
    {
        if (string.IsNullOrEmpty(id)) return;
        PlayInternal(id, null, 0f, volumeScale, pitch, true, position);
    }

    public void PlayClip(AudioClip clip, AudioChannel channel, float volume = 1f,
                         float pitch = 1f, Vector3? position = null)
    {
        if (clip == null) return;

        AudioSource source = TakeSource(position.HasValue);
        if (source == null) return;

        source.transform.position = position ?? Vector3.zero;
        source.clip = clip;
        source.loop = false;
        source.volume = Mathf.Clamp01(AudioSettingsStore.Get(channel) * volume);
        source.pitch = Mathf.Clamp(pitch, 0.01f, 3f);
        source.spatialBlend = position.HasValue ? 1f : 0f;
        source.Play();
    }

    /// <summary>Запускает (или перезапускает) бесконечный источник: эмбиент, медитация.</summary>
    public void PlayLoop(string id, float fadeIn = 0.8f, float volumeScale = 1f)
    {
        // етер и гул подземелья генерируются кодом: их нет в SoundLibrary.
        AudioClip procedural = ResolveProcedural(id);
        if (procedural != null)
        {
            StartProceduralLoop(id, procedural, fadeIn, volumeScale);
            return;
        }

        if (Library == null || !Library.TryGet(id, out SoundDefinition definition)) { ReportMissing(id); return; }

        AudioClip clip = definition.PickClip();
        if (clip == null) { ReportMissing(id); return; }

        if (loops.TryGetValue(id, out LoopChannel existing) && existing.Source != null)
        {
            existing.VolumeScale = volumeScale;
            existing.TargetVolume = Mathf.Clamp01(AudioSettingsStore.Get(definition.channel) * definition.volume * volumeScale);
            existing.FadingOut = false;
            existing.FadeSpeed = fadeIn > 0.01f ? Time.unscaledDeltaTime : 0f;
            if (!existing.Source.isPlaying) existing.Source.Play();
            return;
        }

        AudioSource source = TakeSource(false, true);
        if (source == null) return;

        source.clip = clip;
        source.loop = true;
        source.spatialBlend = definition.spatial ? 1f : 0f;
        source.volume = 0f;
        source.pitch = 1f;
        source.Play();

        var channel = new LoopChannel
        {
            Source = source,
            TargetVolume = Mathf.Clamp01(AudioSettingsStore.Get(definition.channel) * definition.volume * volumeScale),
            FadeSpeed = fadeIn,
            VolumeScale = volumeScale,
            FadingOut = false
        };

        loops[id] = channel;
        loopOrder.Add(channel);
        TrimLoopChannels();
    }

    public void StopLoop(string id, float fadeOut = 0.8f)
    {
        if (!loops.TryGetValue(id, out LoopChannel channel) || channel.Source == null)
        {
            loops.Remove(id);
            return;
        }

        if (fadeOut <= 0.01f)
        {
            DestroyLoopChannel(id, channel);
            return;
        }

        channel.FadingOut = true;
        channel.FadeSpeed = fadeOut;
    }

    public void StopAll()
    {
        if (pool2D != null)
            for (int i = 0; i < pool2D.Length; i++) StopSource(pool2D[i]);
        if (pool3D != null)
            for (int i = 0; i < pool3D.Length; i++) StopSource(pool3D[i]);

        var keys = new List<string>(loops.Keys);
        for (int i = 0; i < keys.Count; i++)
            if (loops.TryGetValue(keys[i], out LoopChannel channel)) DestroyLoopChannel(keys[i], channel);
    }

    private SoundLibrary Library
    {
        get
        {
            if (library != null) return library;

            library = Resources.Load<SoundLibrary>(SoundLibrary.ResourcesPath);
            if (library == null && !libraryMissingReported)
            {
                libraryMissingReported = true;
                Debug.LogWarning("[Audio] SoundLibrary не найден в Resources/Audio. " +
                                 "Звуки библиотеки молчат, работают только fallback-клипы.");
            }

            return library;
        }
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

        AudioSettingsStore.Load();
        BuildPools();
        AudioSettingsStore.Changed += OnSettingsChanged;
        AudioListener.volume = AudioSettingsStore.ListenerVolume;
    }

    private void OnDestroy()
    {
        AudioSettingsStore.Changed -= OnSettingsChanged;
        if (Instance == this) Instance = null;
    }

    private void OnApplicationQuit()
    {
        AudioSettingsStore.Save();
        StopAll();
    }

    private void Update()
    {
        if (loops.Count == 0) return;

        float dt = Time.unscaledDeltaTime;
        var toRemove = new List<string>();
        var snapshot = new List<KeyValuePair<string, LoopChannel>>(loops);

        for (int i = 0; i < snapshot.Count; i++)
        {
            string id = snapshot[i].Key;
            LoopChannel channel = snapshot[i].Value;
            if (channel.Source == null) { toRemove.Add(id); continue; }

            float target = channel.FadingOut ? 0f : channel.TargetVolume;
            float step = channel.FadeSpeed > 0.001f ? Mathf.Max(channel.TargetVolume, 0.01f) / channel.FadeSpeed : float.MaxValue;
            channel.Source.volume = Mathf.MoveTowards(channel.Source.volume, target, step * dt);

            if (channel.FadingOut && channel.Source.volume <= 0.001f)
                toRemove.Add(id);
        }

        for (int i = 0; i < toRemove.Count; i++)
            if (loops.TryGetValue(toRemove[i], out LoopChannel channel)) DestroyLoopChannel(toRemove[i], channel);
    }

    private void PlayInternal(string id, AudioClip fallback, float fallbackVolume, float volumeScale,
                              float pitch, bool spatial, Vector3 position = default)
    {
        if (Library == null || !Library.TryGet(id, out SoundDefinition definition))
        {
            if (fallback != null)
                PlayClip(fallback, AudioChannel.Combat, fallbackVolume * volumeScale, pitch,
                         spatial ? position : (Vector3?)null);
            else
                ReportMissing(id);
            return;
        }

        float now = Time.unscaledTime;
        if (lastPlayed.TryGetValue(id, out float last) && now - last < definition.cooldown) return;
        lastPlayed[id] = now;

        AudioClip clip = definition.PickClip();
        if (clip == null) { ReportMissing(id); return; }

        AudioSource source = TakeSource(spatial);
        if (source == null) return;

        float randomPitch = definition.PickPitch();
        source.clip = clip;
        source.loop = false;
        source.spatialBlend = spatial ? 1f : 0f;
        source.minDistance = definition.minDistance;
        source.maxDistance = definition.maxDistance;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.pitch = Mathf.Clamp(randomPitch * pitch, 0.01f, 3f);
        source.volume = Mathf.Clamp01(AudioSettingsStore.Get(definition.channel) * definition.volume * volumeScale);

        if (spatial) source.transform.position = position;

        source.Play();
    }

    private AudioSource TakeSource(bool spatial, bool dedicated = false)
    {
        AudioSource[] pool = spatial ? pool3D : pool2D;
        if (pool == null) return null;

        for (int i = 0; i < pool.Length; i++)
        {
            AudioSource candidate = pool[i];
            if (candidate == null || candidate.isPlaying) continue;
            if (!dedicated && IsUsedByLoop(candidate)) continue;
            return candidate;
        }

        // Все заняты: переиспользуем самый тихий, чтобы спам ударов не рос бесконечно.
        AudioSource quietest = null;
        float minVolume = float.MaxValue;
        for (int i = 0; i < pool.Length; i++)
        {
            AudioSource candidate = pool[i];
            if (candidate == null) continue;
            if (!dedicated && IsUsedByLoop(candidate)) continue;
            if (candidate.volume < minVolume) { minVolume = candidate.volume; quietest = candidate; }
        }

        quietest?.Stop();
        return quietest;
    }

    private bool IsUsedByLoop(AudioSource source)
    {
        for (int i = 0; i < loopOrder.Count; i++)
            if (loopOrder[i] != null && loopOrder[i].Source == source) return true;
        return false;
    }

    private void BuildPools()
    {
        pool2D = new AudioSource[Pool2DCount];
        for (int i = 0; i < Pool2DCount; i++)
            pool2D[i] = CreateSource("2D #" + i, false);

        pool3D = new AudioSource[Pool3DCount];
        for (int i = 0; i < Pool3DCount; i++)
            pool3D[i] = CreateSource("3D #" + i, true);
    }

    private AudioSource CreateSource(string name, bool spatial)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);

        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = spatial ? 1f : 0f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.dopplerLevel = 0f;
        source.minDistance = 1f;
        source.maxDistance = 25f;
        return source;
    }

    private void DestroyLoopChannel(string id, LoopChannel channel)
    {
        loops.Remove(id);
        loopOrder.Remove(channel);
        if (channel.Source != null)
        {
            channel.Source.Stop();
            channel.Source.clip = null;
        }
    }

    private void TrimLoopChannels()
    {
        while (loopOrder.Count > MaxLoops)
        {
            LoopChannel oldest = loopOrder[0];
            loopOrder.RemoveAt(0);
            if (oldest == null || oldest.Source == null) continue;

            string key = null;
            foreach (KeyValuePair<string, LoopChannel> pair in loops)
                if (pair.Value == oldest) { key = pair.Key; break; }
            if (key != null) loops.Remove(key);

            oldest.Source.Stop();
            oldest.Source.clip = null;
        }
    }

    private void OnSettingsChanged()
    {
        AudioListener.volume = AudioSettingsStore.ListenerVolume;

        var snapshot = new List<KeyValuePair<string, LoopChannel>>(loops);
        for (int i = 0; i < snapshot.Count; i++)
        {
            string id = snapshot[i].Key;
            LoopChannel channel = snapshot[i].Value;
            if (channel == null || channel.Source == null) continue;
            if (channel.FadingOut) continue;

            if (library != null && library.TryGet(id, out SoundDefinition definition))
            {
                channel.TargetVolume = Mathf.Clamp01(AudioSettingsStore.Get(definition.channel) * definition.volume * channel.VolumeScale);
            }
            else if (ResolveProcedural(id) != null)
            {
                // роцедурный эмбиент всегда живёт в канале Ambience.
                channel.TargetVolume = Mathf.Clamp01(AudioSettingsStore.Get(AudioChannel.Ambience) * channel.VolumeScale);
            }
        }

        if (MusicDirector.Instance != null) MusicDirector.Instance.RefreshVolume();
    }

    private static AudioClip ResolveProcedural(string id)
    {
        switch (id)
        {
            case "amb.wind": return ProceduralAmbience.Wind;
            case "amb.dungeon.drone": return ProceduralAmbience.DungeonDrone;
            default: return null;
        }
    }

    private void StartProceduralLoop(string id, AudioClip clip, float fadeIn, float volumeScale)
    {
        if (loops.TryGetValue(id, out LoopChannel existing) && existing.Source != null)
        {
            existing.VolumeScale = volumeScale;
            existing.TargetVolume = Mathf.Clamp01(AudioSettingsStore.Get(AudioChannel.Ambience) * volumeScale);
            existing.FadingOut = false;
            if (!existing.Source.isPlaying) existing.Source.Play();
            return;
        }

        AudioSource source = TakeSource(false, true);
        if (source == null) return;

        source.clip = clip;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.pitch = 1f;
        source.Play();

        var channel = new LoopChannel
        {
            Source = source,
            TargetVolume = Mathf.Clamp01(AudioSettingsStore.Get(AudioChannel.Ambience) * volumeScale),
            FadeSpeed = fadeIn,
            VolumeScale = volumeScale,
            FadingOut = false
        };

        loops[id] = channel;
        loopOrder.Add(channel);
        TrimLoopChannels();
    }
    private void ReportMissing(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (!ReportedMissing.Add(id)) return;
        Debug.LogWarning("[Audio] звук не найден в SoundLibrary: " + id);
    }

    private static void StopSource(AudioSource source)
    {
        if (source == null) return;
        source.Stop();
        source.clip = null;
    }


}