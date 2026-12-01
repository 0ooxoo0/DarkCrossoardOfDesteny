using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Раздаёт UiSoundEmitter всем кнопкам сцены и периодически досканирует
/// новые: панели культивации строятся в рантайме уже после загрузки.
/// </summary>
public static class UiSoundBinder
{
    private const float RescanInterval = 2f;
    private static float nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        nextScan = 0f;
        Scan();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        nextScan = 0f;
        Scan();
    }

    private static void Scan()
    {
        Button[] buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null) continue;
            if (button.GetComponent<UiSoundEmitter>() != null) continue;
            if (button.GetComponentInParent<UiSoundSuppressor>() != null) continue;

            button.gameObject.AddComponent<UiSoundEmitter>();
        }

        Slider[] sliders = Object.FindObjectsByType<Slider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sliders.Length; i++)
        {
            Slider slider = sliders[i];
            if (slider == null || slider.GetComponent<UiSelectableSound>() != null) continue;
            slider.gameObject.AddComponent<UiSelectableSound>();
        }

        Toggle[] toggles = Object.FindObjectsByType<Toggle>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < toggles.Length; i++)
        {
            Toggle toggle = toggles[i];
            if (toggle == null || toggle.GetComponent<UiSelectableSound>() != null) continue;
            if (toggle.GetComponent<AudioSettingsPanel>() != null) continue;
            toggle.gameObject.AddComponent<UiSelectableSound>();
        }
    }

    /// <summary>Вызывается из Update-хаба сцены, чтобы не держать собственный MonoBehaviour.</summary>
    public static void Tick()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + RescanInterval;
        Scan();
    }
}