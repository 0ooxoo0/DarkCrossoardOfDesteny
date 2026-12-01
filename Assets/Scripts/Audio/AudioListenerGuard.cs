using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Держит ровно один активный AudioListener на сцену. Unity не умеет
/// переживать несколько слушателей: часть камер в проекте выключена,
/// часть сцен приходит с нулём слушателей, поэтому чиним это в рантайме.
/// </summary>
public static class AudioListenerGuard
{
    private static bool warnedNoCamera;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Enforce();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        warnedNoCamera = false;
        Enforce();
    }

    /// <summary>Выбирает лучшего слушателя и выключает остальные. Идемпотентно.</summary>
    public static void Enforce()
    {
        AudioListener[] listeners = Object.FindObjectsByType<AudioListener>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        AudioListener chosen = PickListener(listeners);
        if (chosen == null)
        {
            CreateListenerOnBestCamera(out chosen);
            if (chosen == null)
            {
                if (!warnedNoCamera)
                {
                    warnedNoCamera = true;
                    Debug.LogWarning("[Audio] нет активной камеры — слушатель не создан.");
                }

                AudioListener.pause = false;
                return;
            }
        }

        for (int i = 0; i < listeners.Length; i++)
        {
            AudioListener listener = listeners[i];
            if (listener == null) continue;
            listener.enabled = listener == chosen;
        }

        chosen.enabled = true;
        AudioListener.pause = false;
        AudioListener.volume = AudioSettingsStore.ListenerVolume;
    }

    private static AudioListener PickListener(AudioListener[] listeners)
    {
        if (listeners == null || listeners.Length == 0) return null;

        // 1. Слушатель на включённой камере из Camera.allCameras.
        Camera[] cameras = Camera.allCameras;
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera camera = cameras[i];
            if (camera == null || !camera.isActiveAndEnabled) continue;

            AudioListener listener = camera.GetComponent<AudioListener>();
            if (listener != null && listener.gameObject.activeInHierarchy) return listener;
        }

        // 2. Любой слушатель на активном объекте.
        for (int i = 0; i < listeners.Length; i++)
        {
            AudioListener listener = listeners[i];
            if (listener != null && listener.isActiveAndEnabled) return listener;
        }

        // 3. Слушатель есть, но выключен: включать его на неактивной камере бессмысленно.
        return null;
    }

    private static void CreateListenerOnBestCamera(out AudioListener listener)
    {
        listener = null;

        Camera[] cameras = Camera.allCameras;
        Camera best = null;
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera camera = cameras[i];
            if (camera != null && camera.isActiveAndEnabled) { best = camera; break; }
        }

        if (best == null) return;

        listener = best.GetComponent<AudioListener>();
        if (listener == null) listener = best.gameObject.AddComponent<AudioListener>();
        listener.enabled = true;
    }
}