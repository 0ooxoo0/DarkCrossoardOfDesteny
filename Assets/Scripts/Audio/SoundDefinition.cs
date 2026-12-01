using System;
using UnityEngine;

/// <summary>Один звук библиотеки: набор вариантов клипов и правила воспроизведения.</summary>
[Serializable]
public class SoundDefinition
{
    [Tooltip("Стабильный идентификатор, по нему играет весь код.")]
    public string id;
    [Tooltip("Варианты клипа: выбирается случайный, чтобы не было повторов.")]
    public AudioClip[] clips;
    public AudioChannel channel = AudioChannel.Ui;
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("Разброс тона на каждое проигрывание.")]
    public Vector2 pitchRange = new Vector2(0.97f, 1.03f);
    [Tooltip("Минимальный интервал между повторами этого id.")]
    public float cooldown = 0.02f;
    public bool loop;
    public bool spatial;
    public float minDistance = 1f;
    public float maxDistance = 25f;

    public bool HasClips
    {
        get
        {
            if (clips == null) return false;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) return true;
            return false;
        }
    }

    public AudioClip PickClip()
    {
        if (!HasClips) return null;
        if (clips.Length == 1) return clips[0];

        int start = UnityEngine.Random.Range(0, clips.Length);
        for (int i = 0; i < clips.Length; i++)
        {
            AudioClip candidate = clips[(start + i) % clips.Length];
            if (candidate != null) return candidate;
        }

        return null;
    }

    public float PickPitch()
    {
        if (pitchRange.x <= 0f && pitchRange.y <= 0f) return 1f;
        float min = Mathf.Max(0.01f, Mathf.Min(pitchRange.x, pitchRange.y));
        float max = Mathf.Max(min, Mathf.Max(pitchRange.x, pitchRange.y));
        return UnityEngine.Random.Range(min, max);
    }
}