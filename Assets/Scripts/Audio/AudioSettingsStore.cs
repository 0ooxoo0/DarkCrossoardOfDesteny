using System;
using UnityEngine;

/// <summary>Снимок настроек звука на момент открытия панели — для отмены изменений.</summary>
public readonly struct AudioSettingsSnapshot
{
    public readonly float Master;
    public readonly float Music;
    public readonly float Ui;
    public readonly float Ambience;
    public readonly float Combat;
    public readonly float Footsteps;
    public readonly bool Muted;

    public AudioSettingsSnapshot(float master, float music, float ui, float ambience, float combat,
        float footsteps, bool muted)
    {
        Master = master;
        Music = music;
        Ui = ui;
        Ambience = ambience;
        Combat = combat;
        Footsteps = footsteps;
        Muted = muted;
    }
}

/// <summary>
/// Единый источник громкостей для всех сцен. Значения живут в PlayerPrefs,
/// поэтому панель в Game.unity и рантайм-панель в AutoMap показывают одно и то же.
/// </summary>
public static class AudioSettingsStore
{
    public const string KeyMaster = "audio.master";
    public const string KeyMusic = "audio.music";
    public const string KeyUi = "audio.ui";
    public const string KeyAmbience = "audio.ambience";
    public const string KeyCombat = "audio.combat";
    public const string KeyFootsteps = "audio.footsteps";
    public const string KeyMuted = "audio.muted";

    private const int ChannelCount = 6;

    private static readonly float[] Defaults =
    {
        0.8f, // Master
        0.6f, // Music
        0.8f, // Ui
        0.5f, // Ambience
        0.8f, // Combat
        0.7f  // Footsteps
    };

    private static readonly float[] Values = new float[ChannelCount];
    private static bool loaded;
    private static bool muted;

    /// <summary>Любое изменение настроек: громкость канала, mute или сброс.</summary>
    public static event Action Changed;

    public static float Get(AudioChannel channel)
    {
        EnsureLoaded();
        int index = (int)channel;
        return index >= 0 && index < ChannelCount ? Values[index] : 1f;
    }

    public static void Set(AudioChannel channel, float value)
    {
        EnsureLoaded();
        int index = (int)channel;
        if (index < 0 || index >= ChannelCount) return;

        value = Mathf.Clamp01(value);
        Values[index] = value;
        PlayerPrefs.SetFloat(KeyFor(channel), value);
        Changed?.Invoke();
    }

    public static bool Muted
    {
        get
        {
            EnsureLoaded();
            return muted;
        }
        set
        {
            EnsureLoaded();
            if (muted == value) return;
            muted = value;
            PlayerPrefs.SetInt(KeyMuted, value ? 1 : 0);
            Changed?.Invoke();
        }
    }

    /// <summary>Читает PlayerPrefs один раз за сессию. Отсутствующий ключ даёт дефолт.</summary>
    public static void Load()
    {
        if (loaded) return;
        loaded = true;

        for (int i = 0; i < ChannelCount; i++)
            Values[i] = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyFor((AudioChannel)i), Defaults[i]));

        muted = PlayerPrefs.GetInt(KeyMuted, 0) == 1;
    }

    /// <summary>Сбрасывает дефолты, применяет и сохраняет.</summary>
    public static void ResetToDefaults()
    {
        EnsureLoaded();

        for (int i = 0; i < ChannelCount; i++)
        {
            Values[i] = Defaults[i];
            PlayerPrefs.SetFloat(KeyFor((AudioChannel)i), Values[i]);
        }

        muted = false;
        PlayerPrefs.SetInt(KeyMuted, 0);

        Changed?.Invoke();
        Save();
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }

    public static AudioSettingsSnapshot CaptureSnapshot()
    {
        EnsureLoaded();
        return new AudioSettingsSnapshot(Values[0], Values[1], Values[2], Values[3], Values[4], Values[5], muted);
    }

    public static bool MatchesSnapshot(AudioSettingsSnapshot snapshot)
    {
        EnsureLoaded();
        return muted == snapshot.Muted &&
               Mathf.Abs(Values[0] - snapshot.Master) < 0.0001f &&
               Mathf.Abs(Values[1] - snapshot.Music) < 0.0001f &&
               Mathf.Abs(Values[2] - snapshot.Ui) < 0.0001f &&
               Mathf.Abs(Values[3] - snapshot.Ambience) < 0.0001f &&
               Mathf.Abs(Values[4] - snapshot.Combat) < 0.0001f &&
               Mathf.Abs(Values[5] - snapshot.Footsteps) < 0.0001f;
    }

    /// <summary>Возвращает настройки к снимку, применяет их и сохраняет.</summary>
    public static void RestoreSnapshot(AudioSettingsSnapshot snapshot)
    {
        EnsureLoaded();

        Values[0] = Mathf.Clamp01(snapshot.Master);
        Values[1] = Mathf.Clamp01(snapshot.Music);
        Values[2] = Mathf.Clamp01(snapshot.Ui);
        Values[3] = Mathf.Clamp01(snapshot.Ambience);
        Values[4] = Mathf.Clamp01(snapshot.Combat);
        Values[5] = Mathf.Clamp01(snapshot.Footsteps);
        muted = snapshot.Muted;

        for (int i = 0; i < ChannelCount; i++)
            PlayerPrefs.SetFloat(KeyFor((AudioChannel)i), Values[i]);
        PlayerPrefs.SetInt(KeyMuted, muted ? 1 : 0);

        Changed?.Invoke();
        Save();
    }

    /// <summary>
    /// Итоговая громкость слушателя. Единственная точка, где считается Master + mute;
    /// применяют её AudioService и AudioListenerGuard, чтобы не дублировать логику.
    /// </summary>
    public static float ListenerVolume
    {
        get
        {
            EnsureLoaded();
            return muted ? 0f : Values[(int)AudioChannel.Master];
        }
    }

    private static void EnsureLoaded()
    {
        if (!loaded) Load();
    }

    private static string KeyFor(AudioChannel channel)
    {
        switch (channel)
        {
            case AudioChannel.Master: return KeyMaster;
            case AudioChannel.Music: return KeyMusic;
            case AudioChannel.Ui: return KeyUi;
            case AudioChannel.Ambience: return KeyAmbience;
            case AudioChannel.Combat: return KeyCombat;
            case AudioChannel.Footsteps: return KeyFootsteps;
            default: return KeyMaster;
        }
    }
}