using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Оживляет панель «Настройки графики»: связывает выпадающий список с уровнями качества,
/// сохраняет выбранный уровень в PlayerPrefs и возвращает его при следующем открытии.
/// </summary>
[DisallowMultipleComponent]
public sealed class GraphicsSettingsPanel : MonoBehaviour
{
    public const string QualityPrefsKey = "graphics.quality";

    private TMP_Dropdown dropdown;
    private bool notifiedOpen;
    private bool closingParent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void HookSceneLoading()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallForFirstScene()
    {
        Install(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Install(scene);
    }

    private static void Install(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;

        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name != "Настройки графики") continue;

            GameObject panel = all[i].gameObject;
            if (panel.GetComponent<GraphicsSettingsPanel>() == null)
                panel.AddComponent<GraphicsSettingsPanel>();
            if (panel.activeSelf) panel.SetActive(false);
            return;
        }
    }

    private void OnEnable()
    {
        ResolveDropdown();
        BindUi();
        RefreshFromSettings();

        GameMenuController.Instance?.OpenPanel(gameObject);
        notifiedOpen = true;
    }

    private void OnDisable()
    {
        if (notifiedOpen)
        {
            GameMenuController.Instance?.NotifyClosed(gameObject);
            notifiedOpen = false;
        }

        if (!closingParent && gameObject.activeSelf && !gameObject.activeInHierarchy)
        {
            closingParent = true;
            gameObject.SetActive(false);
            closingParent = false;
        }
    }

    public void Close()
    {
        gameObject.SetActive(false);
    }

    private void ResolveDropdown()
    {
        if (dropdown != null) return;
        dropdown = GetComponentInChildren<TMP_Dropdown>(true);
    }

    private void BindUi()
    {
        ResolveDropdown();

        if (dropdown != null)
        {
            dropdown.onValueChanged.RemoveAllListeners();
            dropdown.onValueChanged.AddListener(ApplyQuality);
        }

        Transform back = FindDeep(transform, "Назад") ?? FindDeep(transform, "Назад (1)");
        if (back != null)
        {
            Button button = back.GetComponentInChildren<Button>(true);
            if (button != null)
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(Close);
            }
        }
    }

    private void RefreshFromSettings()
    {
        ResolveDropdown();
        int qualityCount = QualitySettings.names.Length;
        if (dropdown == null || qualityCount <= 0) return;

        if (dropdown.options.Count != qualityCount)
        {
            dropdown.ClearOptions();
            dropdown.AddOptions(new List<string>(QualitySettings.names));
        }

        int saved = Mathf.Clamp(PlayerPrefs.GetInt(QualityPrefsKey, QualitySettings.GetQualityLevel()), 0, qualityCount - 1);
        dropdown.SetValueWithoutNotify(saved);
        dropdown.RefreshShownValue();
        QualitySettings.SetQualityLevel(saved, true);
    }

    private void ApplyQuality(int index)
    {
        int qualityCount = QualitySettings.names.Length;
        if (qualityCount <= 0) return;

        index = Mathf.Clamp(index, 0, qualityCount - 1);
        QualitySettings.SetQualityLevel(index, true);
        PlayerPrefs.SetInt(QualityPrefsKey, index);
        PlayerPrefs.Save();
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            if (all[i].name == name) return all[i];

        return null;
    }
}
