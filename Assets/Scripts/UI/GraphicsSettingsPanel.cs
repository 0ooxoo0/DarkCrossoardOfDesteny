using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Панель «Настройки графики»: качество, разрешение, режим экрана, VSync и лимит FPS.
/// Строит компактную рантайм-разметку поверх старого Dropdown и сохраняет выбор
/// через <see cref="GraphicsSettingsStore"/> (он же применяет настройки при старте).
/// </summary>
[DisallowMultipleComponent]
public sealed class GraphicsSettingsPanel : MonoBehaviour, ISettingsCloseGuard
{
    public const string QualityPrefsKey = GraphicsSettingsStore.QualityKey;

    private TMP_Dropdown qualityDropdown;
    private TMP_Dropdown resolutionDropdown;
    private TMP_Dropdown fullscreenDropdown;
    private TMP_Dropdown fpsDropdown;
    private Toggle vsyncToggle;
    private Button resetButton;
    private Button backButton;

    private readonly List<Vector2Int> resolutionOptions = new List<Vector2Int>();
    private TMP_FontAsset font;
    private bool built;
    private bool notifiedOpen;
    private bool closingParent;
    private bool suppressCallbacks;
    private bool snapshotCaptured;
    private GraphicsSettingsSnapshot openSnapshot;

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
        BuildIfNeeded();
        BindUi();
        RefreshFromSettings();
        openSnapshot = GraphicsSettingsStore.CaptureSnapshot();
        snapshotCaptured = true;

        GameMenuController.Instance?.OpenPanel(gameObject);
        notifiedOpen = true;
    }

    private void OnDisable()
    {
        SettingsSavePrompt.CloseFor(gameObject);

        if (notifiedOpen)
        {
            GameMenuController.Instance?.NotifyClosed(gameObject);
            notifiedOpen = false;
        }

        snapshotCaptured = false;

        if (!closingParent && gameObject.activeSelf && !gameObject.activeInHierarchy)
        {
            closingParent = true;
            gameObject.SetActive(false);
            closingParent = false;
        }
    }

    public bool HasUnsavedChanges()
    {
        return snapshotCaptured && !GraphicsSettingsStore.MatchesSnapshot(openSnapshot);
    }

    public bool TryCloseFromMenu()
    {
        return RequestClose();
    }

    /// <summary>
    /// Закрывает панель, но при изменённых настройках сначала предлагает
    /// сохранить их или отменить. Возвращает true, если панель закрыта.
    /// </summary>
    public bool RequestClose()
    {
        if (!isActiveAndEnabled) return true;

        if (!HasUnsavedChanges())
        {
            CloseImmediately();
            return true;
        }

        SettingsSavePrompt.Show(gameObject,
            "Сохранить настройки графики?",
            "Вы изменили параметры графики. Сохранить изменения или отменить их?",
            SaveAndClose,
            RevertAndClose);
        return false;
    }

    public void Close()
    {
        RequestClose();
    }

    private void SaveAndClose()
    {
        GraphicsSettingsStore.Save();
        openSnapshot = GraphicsSettingsStore.CaptureSnapshot();
        CloseImmediately();
    }

    private void RevertAndClose()
    {
        if (snapshotCaptured)
        {
            GraphicsSettingsStore.RestoreSnapshot(openSnapshot);
            RefreshFromSettings();
        }

        CloseImmediately();
    }

    private void CloseImmediately()
    {
        SettingsSavePrompt.CloseFor(gameObject);
        gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------
    // Построение компактной панели
    // ------------------------------------------------------------------

    private void BuildIfNeeded()
    {
        if (built) return;
        built = true;

        Transform legacyTitle = null;
        Transform legacyBack = null;
        TMP_Dropdown legacyDropdown = GetComponentInChildren<TMP_Dropdown>(true);

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.name == "Назад" || child.name == "Назад (1)")
                legacyBack = child;
            else if (child.GetComponent<TMP_Dropdown>() == null && child.GetComponent<TMP_Text>() != null)
                legacyTitle = child;
        }

        if (legacyTitle != null)
        {
            TMP_Text tmp = legacyTitle.GetComponent<TMP_Text>();
            if (tmp != null) font = tmp.font;
        }
        if (font == null) font = TMP_Settings.defaultFontAsset;

        var panelObject = new GameObject("Runtime Graphics Panel", typeof(RectTransform), typeof(Image));
        panelObject.transform.SetParent(transform, false);
        var panel = (RectTransform)panelObject.transform;
        panel.anchorMin = new Vector2(0.5f, 0.5f);
        panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;
        panel.sizeDelta = new Vector2(1020f, 680f);
        panelObject.GetComponent<Image>().color = new Color(0.06f, 0.05f, 0.04f, 0.93f);

        if (legacyTitle != null)
        {
            legacyTitle.SetParent(panel, false);
            legacyTitle.gameObject.SetActive(true);
            if (legacyTitle is RectTransform titleRect)
            {
                titleRect.anchorMin = titleRect.anchorMax = new Vector2(0.5f, 0.5f);
                titleRect.pivot = new Vector2(0.5f, 0.5f);
                titleRect.anchoredPosition = new Vector2(0f, 285f);
                titleRect.sizeDelta = new Vector2(600f, 64f);
            }
            TMP_Text titleText = legacyTitle.GetComponent<TMP_Text>();
            if (titleText != null)
            {
                titleText.text = "Графика";
                titleText.fontSize = 44f;
                titleText.alignment = TextAlignmentOptions.Center;
                titleText.color = new Color(0.95f, 0.91f, 0.82f, 1f);
            }
        }
        else
        {
            CreateText(panel, "Title", "Графика", 44f, new Vector2(0f, 285f), new Vector2(600f, 64f), TextAlignmentOptions.Center);
        }

        if (legacyDropdown != null)
        {
            qualityDropdown = legacyDropdown;
            qualityDropdown.transform.SetParent(panel, false);
            Place(qualityDropdown.transform, new Vector2(160f, 195f), new Vector2(400f, 46f));
            qualityDropdown.gameObject.SetActive(true);
            if (qualityDropdown.captionText != null) qualityDropdown.captionText.fontSize = 22f;
            if (qualityDropdown.itemText != null) qualityDropdown.itemText.fontSize = 20f;
        }
        else
        {
            Debug.LogWarning("[GraphicsSettings] В панели не найден TMP_Dropdown — настройки качества недоступны.");
        }

        CreateText(panel, "Quality Label", "Качество", 24f, new Vector2(-260f, 195f), new Vector2(380f, 46f), TextAlignmentOptions.Left);
        CreateText(panel, "Resolution Label", "Разрешение", 24f, new Vector2(-260f, 115f), new Vector2(380f, 46f), TextAlignmentOptions.Left);
        CreateText(panel, "Fullscreen Label", "Режим экрана", 24f, new Vector2(-260f, 35f), new Vector2(380f, 46f), TextAlignmentOptions.Left);
        CreateText(panel, "FPS Label", "Лимит FPS", 24f, new Vector2(-260f, -45f), new Vector2(380f, 46f), TextAlignmentOptions.Left);
        CreateText(panel, "VSync Label", "Вертикальная синхронизация", 24f, new Vector2(-260f, -125f), new Vector2(380f, 46f), TextAlignmentOptions.Left);

        if (qualityDropdown != null)
        {
            resolutionDropdown = CloneDropdown(qualityDropdown, "Resolution Dropdown", panel, new Vector2(160f, 115f), new Vector2(400f, 46f));
            fullscreenDropdown = CloneDropdown(qualityDropdown, "Fullscreen Dropdown", panel, new Vector2(160f, 35f), new Vector2(400f, 46f));
            fpsDropdown = CloneDropdown(qualityDropdown, "FPS Dropdown", panel, new Vector2(160f, -45f), new Vector2(400f, 46f));
        }

        vsyncToggle = CreateToggle(panel, new Vector2(20f, -125f));

        resetButton = CreateButton(panel, "Reset Graphics", "Сбросить", new Vector2(-140f, -285f), new Vector2(220f, 46f));
        resetButton.onClick.AddListener(OnReset);

        if (legacyBack != null)
        {
            backButton = legacyBack.GetComponentInChildren<Button>(true);
            legacyBack.SetParent(panel, false);
            legacyBack.gameObject.SetActive(true);
            Place(legacyBack, new Vector2(120f, -285f), new Vector2(180f, 46f));
        }
        else
        {
            backButton = CreateButton(panel, "Back", "Назад", new Vector2(120f, -285f), new Vector2(180f, 46f));
        }
    }

    private TMP_Dropdown CloneDropdown(TMP_Dropdown template, string name, Transform parent, Vector2 position, Vector2 size)
    {
        GameObject clone = Instantiate(template.gameObject, parent, false);
        clone.name = name;
        clone.SetActive(true);
        Place(clone.transform, position, size);
        TMP_Dropdown dropdown = clone.GetComponent<TMP_Dropdown>();
        if (dropdown != null)
        {
            if (dropdown.captionText != null) dropdown.captionText.fontSize = 22f;
            if (dropdown.itemText != null) dropdown.itemText.fontSize = 20f;
        }
        return dropdown;
    }

    private void BindUi()
    {
        if (qualityDropdown != null)
        {
            qualityDropdown.onValueChanged.RemoveAllListeners();
            qualityDropdown.onValueChanged.AddListener(index =>
            {
                if (!suppressCallbacks) GraphicsSettingsStore.ApplyQuality(index);
            });
        }

        if (resolutionDropdown != null)
        {
            resolutionDropdown.onValueChanged.RemoveAllListeners();
            resolutionDropdown.onValueChanged.AddListener(index =>
            {
                if (suppressCallbacks || index < 0 || index >= resolutionOptions.Count) return;
                Vector2Int res = resolutionOptions[index];
                GraphicsSettingsStore.ApplyResolution(res.x, res.y, GetSelectedFullscreenMode());
            });
        }

        if (fullscreenDropdown != null)
        {
            fullscreenDropdown.onValueChanged.RemoveAllListeners();
            fullscreenDropdown.onValueChanged.AddListener(index =>
            {
                if (suppressCallbacks || index < 0 || index >= GraphicsSettingsStore.FullscreenModes.Length) return;
                Vector2Int res = GetSelectedResolution();
                GraphicsSettingsStore.ApplyResolution(res.x, res.y, GraphicsSettingsStore.FullscreenModes[index]);
            });
        }

        if (fpsDropdown != null)
        {
            fpsDropdown.onValueChanged.RemoveAllListeners();
            fpsDropdown.onValueChanged.AddListener(index =>
            {
                if (suppressCallbacks || index < 0 || index >= GraphicsSettingsStore.FpsValues.Length) return;
                GraphicsSettingsStore.ApplyFps(GraphicsSettingsStore.FpsValues[index]);
            });
        }

        if (vsyncToggle != null)
        {
            vsyncToggle.onValueChanged.RemoveAllListeners();
            vsyncToggle.onValueChanged.AddListener(enabled =>
            {
                if (!suppressCallbacks) GraphicsSettingsStore.ApplyVSync(enabled);
            });
        }

        if (backButton != null)
        {
            backButton.onClick.RemoveAllListeners();
            backButton.onClick.AddListener(Close);
        }

        if (resetButton != null)
        {
            resetButton.onClick.RemoveAllListeners();
            resetButton.onClick.AddListener(OnReset);
        }
    }

    private void RefreshFromSettings()
    {
        suppressCallbacks = true;

        if (qualityDropdown != null)
        {
            int qualityCount = QualitySettings.names.Length;
            var options = new List<string>(qualityCount);
            for (int i = 0; i < qualityCount; i++)
                options.Add(GraphicsSettingsStore.QualityDisplayName(i));
            qualityDropdown.ClearOptions();
            qualityDropdown.AddOptions(options);
            qualityDropdown.SetValueWithoutNotify(GraphicsSettingsStore.GetQualityIndex());
            qualityDropdown.RefreshShownValue();
        }

        RefreshResolutionOptions();
        RefreshFullscreenOptions();
        RefreshFpsOptions();

        if (vsyncToggle != null)
            vsyncToggle.SetIsOnWithoutNotify(GraphicsSettingsStore.GetVSyncEnabled());

        suppressCallbacks = false;
    }

    private void RefreshResolutionOptions()
    {
        if (resolutionDropdown == null) return;

        resolutionOptions.Clear();
        Resolution[] available = Screen.resolutions;
        for (int i = 0; i < available.Length; i++)
        {
            var size = new Vector2Int(available[i].width, available[i].height);
            if (size.x > 0 && size.y > 0 && !resolutionOptions.Contains(size))
                resolutionOptions.Add(size);
        }

        var current = new Vector2Int(Screen.width, Screen.height);
        if (current.x > 0 && current.y > 0 && !resolutionOptions.Contains(current))
            resolutionOptions.Add(current);

        int savedWidth = PlayerPrefs.GetInt(GraphicsSettingsStore.ResolutionWidthKey, Screen.width);
        int savedHeight = PlayerPrefs.GetInt(GraphicsSettingsStore.ResolutionHeightKey, Screen.height);
        var saved = new Vector2Int(savedWidth, savedHeight);
        int selected = resolutionOptions.IndexOf(saved);
        if (selected < 0)
        {
            resolutionOptions.Add(saved);
            selected = resolutionOptions.Count - 1;
        }

        resolutionOptions.Sort((a, b) =>
        {
            int byWidth = a.x.CompareTo(b.x);
            return byWidth != 0 ? byWidth : a.y.CompareTo(b.y);
        });
        selected = resolutionOptions.IndexOf(saved);

        var labels = new List<string>(resolutionOptions.Count);
        for (int i = 0; i < resolutionOptions.Count; i++)
            labels.Add(resolutionOptions[i].x + "×" + resolutionOptions[i].y);

        resolutionDropdown.ClearOptions();
        resolutionDropdown.AddOptions(labels);
        resolutionDropdown.SetValueWithoutNotify(Mathf.Max(0, selected));
        resolutionDropdown.RefreshShownValue();
    }

    private void RefreshFullscreenOptions()
    {
        if (fullscreenDropdown == null) return;

        var labels = new List<string>(GraphicsSettingsStore.FullscreenLabels);
        fullscreenDropdown.ClearOptions();
        fullscreenDropdown.AddOptions(labels);

        FullScreenMode currentMode = GraphicsSettingsStore.GetFullscreenMode();
        int index = 0;
        for (int i = 0; i < GraphicsSettingsStore.FullscreenModes.Length; i++)
        {
            if (GraphicsSettingsStore.FullscreenModes[i] == currentMode)
            {
                index = i;
                break;
            }
        }
        fullscreenDropdown.SetValueWithoutNotify(index);
        fullscreenDropdown.RefreshShownValue();
    }

    private void RefreshFpsOptions()
    {
        if (fpsDropdown == null) return;

        var labels = new List<string>(GraphicsSettingsStore.FpsLabels);
        fpsDropdown.ClearOptions();
        fpsDropdown.AddOptions(labels);

        int saved = GraphicsSettingsStore.GetFpsLimit();
        int index = 3;
        for (int i = 0; i < GraphicsSettingsStore.FpsValues.Length; i++)
        {
            if (GraphicsSettingsStore.FpsValues[i] == saved)
            {
                index = i;
                break;
            }
        }
        fpsDropdown.SetValueWithoutNotify(index);
        fpsDropdown.RefreshShownValue();
    }

    private Vector2Int GetSelectedResolution()
    {
        if (resolutionDropdown != null && resolutionDropdown.value >= 0 &&
            resolutionDropdown.value < resolutionOptions.Count)
            return resolutionOptions[resolutionDropdown.value];

        int width = PlayerPrefs.GetInt(GraphicsSettingsStore.ResolutionWidthKey, Screen.width);
        int height = PlayerPrefs.GetInt(GraphicsSettingsStore.ResolutionHeightKey, Screen.height);
        return new Vector2Int(Mathf.Max(1, width), Mathf.Max(1, height));
    }

    private FullScreenMode GetSelectedFullscreenMode()
    {
        if (fullscreenDropdown != null && fullscreenDropdown.value >= 0 &&
            fullscreenDropdown.value < GraphicsSettingsStore.FullscreenModes.Length)
            return GraphicsSettingsStore.FullscreenModes[fullscreenDropdown.value];

        return GraphicsSettingsStore.GetFullscreenMode();
    }

    private void OnReset()
    {
        GraphicsSettingsStore.ResetToDefaults();
        RefreshFromSettings();
    }

    // ------------------------------------------------------------------
    // Фабрика мелких элементов
    // ------------------------------------------------------------------

    private TMP_Text CreateText(Transform parent, string name, string text, float size, Vector2 position,
        Vector2 sizeDelta, TextAlignmentOptions alignment)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = sizeDelta;

        var label = go.GetComponent<TextMeshProUGUI>();
        label.font = font != null ? font : TMP_Settings.defaultFontAsset;
        label.text = text;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = new Color(0.95f, 0.91f, 0.82f, 1f);
        label.raycastTarget = false;
        return label;
    }

    private Button CreateButton(Transform parent, string name, string text, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        Place(go.transform, position, size);

        var image = go.GetComponent<Image>();
        image.color = new Color(0.32f, 0.24f, 0.13f, 1f);

        var button = go.GetComponent<Button>();
        button.targetGraphic = image;

        CreateText(go.transform, "Label", text, 22f, Vector2.zero, size, TextAlignmentOptions.Center);
        return button;
    }

    private Toggle CreateToggle(Transform parent, Vector2 position)
    {
        var go = new GameObject("VSync Toggle", typeof(RectTransform), typeof(Toggle));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(36f, 36f);

        var background = new GameObject("Background", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(go.transform, false);
        var bgRect = (RectTransform)background.transform;
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        var bgImage = background.GetComponent<Image>();
        bgImage.color = new Color(0.12f, 0.10f, 0.08f, 1f);

        var check = new GameObject("Checkmark", typeof(RectTransform), typeof(Image));
        check.transform.SetParent(background.transform, false);
        var checkRect = (RectTransform)check.transform;
        checkRect.anchorMin = Vector2.zero;
        checkRect.anchorMax = Vector2.one;
        checkRect.offsetMin = new Vector2(6f, 6f);
        checkRect.offsetMax = new Vector2(-6f, -6f);
        var checkImage = check.GetComponent<Image>();
        checkImage.color = new Color(0.95f, 0.91f, 0.82f, 1f);

        var toggle = go.GetComponent<Toggle>();
        toggle.targetGraphic = bgImage;
        toggle.graphic = checkImage;
        return toggle;
    }

    private static void Place(Transform target, Vector2 position, Vector2 size)
    {
        if (!(target is RectTransform rect)) return;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
