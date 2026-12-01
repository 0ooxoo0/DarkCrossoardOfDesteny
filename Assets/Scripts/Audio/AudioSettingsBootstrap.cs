using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// аходит нарисованную панель «Настройки звука» (Game.unity) и вешает на неё
/// AudioSettingsPanel. сли панели в сцене нет — строит рантайм-панель (AutoMap)
/// и добавляет F10-хоткей, потому что меню паузы там нет.
/// </summary>
public static class AudioSettingsBootstrap
{
    public const string PanelName = "Настройки звука";

    private static AudioSettingsHotkey hotkey;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Setup(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Setup(scene);
    }

    private static void Setup(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;

        GameObject panel = FindPanel(scene);
        bool runtimePanel = panel == null;

        if (runtimePanel) panel = FindRuntimePanel(scene);
        if (panel == null) panel = AudioSettingsPanelFactory.CreateRuntime();
        if (panel == null) return;

        AudioSettingsPanel component = panel.GetComponent<AudioSettingsPanel>();
        if (component == null) component = panel.AddComponent<AudioSettingsPanel>();


        if (panel.activeSelf) panel.SetActive(false);
        ConfigureHotkey(panel, runtimePanel);
    }

    private static void ConfigureHotkey(GameObject panel, bool enabled)
    {
        if (hotkey == null)
        {
            var go = new GameObject("AudioSettingsHotkey");
            Object.DontDestroyOnLoad(go);
            hotkey = go.AddComponent<AudioSettingsHotkey>();
        }

        hotkey.Panel = panel;
        hotkey.Enabled = enabled;
    }

    private static GameObject FindRuntimePanel(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();

        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] transforms = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < transforms.Length; j++)
            {
                if (transforms[j].name == AudioSettingsPanelFactory.RuntimeName)
                    return transforms[j].gameObject;
            }
        }

        return null;
    }

    private static GameObject FindPanel(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();

        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] transforms = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < transforms.Length; j++)
            {
                if (transforms[j].name == PanelName)
                    return transforms[j].gameObject;
            }
        }

        return null;
    }
}
