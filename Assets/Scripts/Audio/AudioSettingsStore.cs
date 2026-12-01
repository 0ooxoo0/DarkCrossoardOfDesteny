using System;
using UnityEngine;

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