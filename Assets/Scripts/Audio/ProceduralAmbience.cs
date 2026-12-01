using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Эмбиент без внешних ассетов: ветер и гул подземелья генерируются один раз
/// за сессию и бесшовно зацикливаются. Стоимость — только при первом запросе.
/// </summary>
public static class ProceduralAmbience
{
    private const int SampleRate = 44100;
    private const float Duration = 8f;
    private const float CrossfadeSeconds = 0.25f;

    private static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

    public static AudioClip Wind => Get("amb.wind", BuildWind);
    public static AudioClip DungeonDrone => Get("amb.dungeon.drone", BuildDrone);

    private static AudioClip Get(string key, System.Func<float[]> builder)
    {
        if (Cache.TryGetValue(key, out AudioClip cached) && cached != null) return cached;

        float[] samples = builder();
        AudioClip clip = AudioClip.Create(key, samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        Cache[key] = clip;
        return clip;
    }

    private static float[] BuildWind()
    {
        int count = Mathf.RoundToInt(SampleRate * Duration);
        var samples = new float[count];

        var rng = new System.Random(1337);
        float lowPass = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / SampleRate;

            float lfo = 0.55f
                        + 0.25f * Mathf.Sin(2f * Mathf.PI * 0.07f * t)
                        + 0.15f * Mathf.Sin(2f * Mathf.PI * 0.11f * t + 1.7f)
                        + 0.10f * Mathf.Sin(2f * Mathf.PI * 0.19f * t + 0.4f);

            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lowPass += (white - lowPass) * 0.02f;

            samples[i] = lowPass * lfo;
        }

        Normalize(samples, 0.125f); // ≈ -18 dBFS
        CrossfadeLoop(samples);
        return samples;
    }

    private static float[] BuildDrone()
    {
        int count = Mathf.RoundToInt(SampleRate * Duration);
        var samples = new float[count];

        var rng = new System.Random(4242);
        float lowPass = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / SampleRate;

            float a = Mathf.Sin(2f * Mathf.PI * 55f * t);
            float b = Mathf.Sin(2f * Mathf.PI * 55.7f * t + 0.9f);
            float slow = 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 0.05f * t);

            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lowPass += (white - lowPass) * 0.01f;

            samples[i] = (a + b) * 0.35f * slow + lowPass * 0.8f;
        }

        Normalize(samples, 0.15f);
        CrossfadeLoop(samples);
        return samples;
    }

    private static void Normalize(float[] samples, float peak)
    {
        float max = 0f;
        for (int i = 0; i < samples.Length; i++) max = Mathf.Max(max, Mathf.Abs(samples[i]));
        if (max <= 0.0001f) return;

        float scale = peak / max;
        for (int i = 0; i < samples.Length; i++) samples[i] *= scale;
    }

    /// <summary>Кроссфейд хвоста в начало: стык лупа не щёлкает.</summary>
    private static void CrossfadeLoop(float[] samples)
    {
        int fade = Mathf.RoundToInt(SampleRate * CrossfadeSeconds);
        if (fade * 2 >= samples.Length) return;

        int tailStart = samples.Length - fade;
        for (int i = 0; i < fade; i++)
        {
            float w = (float)i / fade;
            float head = samples[i];
            float tail = samples[tailStart + i];
            samples[i] = Mathf.Lerp(tail, head, w);
        }

        // Хвост плавно уводим в тишину, чтобы он не звучал дважды.
        for (int i = 0; i < fade; i++)
        {
            float w = (float)i / fade;
            samples[tailStart + i] *= 1f - w;
        }
    }
}