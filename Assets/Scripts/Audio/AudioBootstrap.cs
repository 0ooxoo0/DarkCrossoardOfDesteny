using UnityEngine;

/// <summary>
/// Поднимает аудио-инфраструктуру до загрузки первой сцены: настройки,
/// сервис звуков и музыкальный директор. Все три идемпотентны.
/// </summary>
public static class AudioBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        AudioSettingsStore.Load();
        AudioService.EnsureExists();
        MusicDirector.EnsureExists();
    }
}