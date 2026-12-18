using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// дна панель настроек звука для всех сцен: в Game.unity она цепляется
/// к уже нарисованному окну, в AutoMap строится кодом. огика одна:
/// 6 каналов, mute, «Проверить», «Сброс».
/// </summary>
[DisallowMultipleComponent]
public class AudioSettingsPanel : MonoBehaviour, ISettingsCloseGuard
{
    private sealed class Binding
    {
        public AudioChannel Channel;
        public Slider Slider;
        public Transform Row;
        public string RowName;
    }

    private const string DefaultRowName = "Передвижение";

    private readonly List<Binding> bindings = new List<Binding>();
    private Toggle muteToggle;
    private bool built;
    private bool notifiedOpen;
    private bool closingParent;
    private bool snapshotCaptured;
    private AudioSettingsSnapshot openSnapshot;

    private void OnEnable()
    {
        BuildIfNeeded();
        RefreshFromSettings();
        openSnapshot = AudioSettingsStore.CaptureSnapshot();
        snapshotCaptured = true;

        GameMenuController.Instance?.OpenPanel(gameObject);
        notifiedOpen = true;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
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
        AudioSettingsStore.Save();

        // анель погасил родитель (закрылось меню паузы) — гасим и себя,
        // чтобы в следующий раз открываться тем же путём.
        if (!closingParent && gameObject.activeSelf && !gameObject.activeInHierarchy)
        {
            closingParent = true;
            gameObject.SetActive(false);
            closingParent = false;
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) AudioSettingsStore.Save();
    }

    private void OnApplicationQuit()
    {
        AudioSettingsStore.Save();
    }

    public bool HasUnsavedChanges()
    {
        return snapshotCaptured && !AudioSettingsStore.MatchesSnapshot(openSnapshot);
    }

    public bool TryCloseFromMenu()
    {
        return RequestClose();
    }

    /// <summary>
    /// Закрытие панели: при изменённых настройках сначала спрашивает,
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
            "Сохранить настройки звука?",
            "Вы изменили громкость или звук. Сохранить изменения или отменить их?",
            SaveAndClose,
            RevertAndClose);
        return false;
    }

    /// <summary>Закрытие панели: кнопка «Назад»/«Закрыть» и GameMenuController.</summary>
    public void Close()
    {
        RequestClose();
    }

    private void SaveAndClose()
    {
        AudioSettingsStore.Save();
        openSnapshot = AudioSettingsStore.CaptureSnapshot();
        CloseImmediately();
    }

    private void RevertAndClose()
    {
        if (snapshotCaptured)
        {
            AudioSettingsStore.RestoreSnapshot(openSnapshot);
            RefreshFromSettings();
        }

        CloseImmediately();
    }

    private void CloseImmediately()
    {
        SettingsSavePrompt.CloseFor(gameObject);
        gameObject.SetActive(false);
    }

    /// <summary>еречитывает настройки и обновляет виджеты без рекурсии.</summary>
    public void RefreshFromSettings()
    {
        BuildIfNeeded();

        for (int i = 0; i < bindings.Count; i++)
        {
            Binding binding = bindings[i];
            if (binding.Slider == null) continue;

            binding.Slider.SetValueWithoutNotify(AudioSettingsStore.Get(binding.Channel));
            UpdateValueLabel(binding);
        }

        if (muteToggle != null)
            muteToggle.SetIsOnWithoutNotify(!AudioSettingsStore.Muted);
    }

    private void BuildIfNeeded()
    {
        if (built) return;
        built = true;

        BindChannel(AudioChannel.Master, "Общая громкость", -147f);
        BindChannel(AudioChannel.Ui, "Кнопки", 103f);
        BindChannel(AudioChannel.Ambience, "Окружение", 53f);
        BindChannel(AudioChannel.Combat, "Удары", 3f);
        BindChannel(AudioChannel.Footsteps, DefaultRowName, -47f);
        BindChannel(AudioChannel.Music, "Музыка", -97f);

        BindToggle();
        if (!BindButton("Проверить", PlayTest)) CloneButton("Проверить", new Vector2(-170f, -245f), PlayTest);
        if (!BindButton("Сброс", ResetAll)) CloneButton("Сброс", new Vector2(170f, -245f), ResetAll);
        BindButton("Назад", Close);
        BindButton("Назад (1)", Close);
        BindButton("Закрыть", Close);
        PlaceBackInsidePanel();
        PlaceTitleInsidePanel();

        if (bindings.Count == 0 && muteToggle == null)
            Debug.LogWarning("[AudioSettings] на панели нет виджетов. Дети: " + CollectNames(transform));
    }

    private void PlaceTitleInsidePanel()
    {
        Transform title = FindDeep(transform, "Text (TMP) (1)") ?? FindDeep(transform, "Title");
        if (title == null) return;

        if (title is RectTransform rect)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, 230f);
            rect.sizeDelta = new Vector2(520f, 56f);
        }

        TMP_Text text = title.GetComponent<TMP_Text>();
        if (text != null)
        {
            text.fontSize = 44f;
            text.alignment = TextAlignmentOptions.Center;
        }
    }

    private void PlaceBackInsidePanel()
    {
        Transform back = FindDeep(transform, "Назад (1)") ?? FindDeep(transform, "Назад");
        if (back == null) return;

        if (back is RectTransform rect)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, -245f);
            rect.sizeDelta = new Vector2(160f, 44f);
        }
    }

    private void BindChannel(AudioChannel channel, string rowName, float fallbackY)
    {
        Transform row = FindDeep(transform, rowName);

        if (row == null)
        {
            row = CloneRow(rowName, fallbackY);
            if (row == null)
            {
                Debug.LogWarning("[AudioSettings] нет строки «" + rowName + "». Дети панели: " + CollectNames(transform));
                return;
            }
        }

        Slider slider = row.GetComponentInChildren<Slider>(true);
        if (slider == null)
        {
            Debug.LogWarning("[AudioSettings] в строке «" + rowName + "» нет Slider.");
            return;
        }

        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        EnsureHandle(slider);
        slider.SetValueWithoutNotify(AudioSettingsStore.Get(channel));
        slider.onValueChanged.RemoveAllListeners();
        slider.onValueChanged.AddListener(value =>
        {
            AudioSettingsStore.Set(channel, value);
            UpdateValueLabel(channel, row, rowName);
        });

        var binding = new Binding
        {
            Channel = channel,
            Slider = slider,
            Row = row,
            RowName = rowName
        };

        bindings.Add(binding);
        UpdateValueLabel(binding);
    }

    /// <summary>
    /// В нарисованной панели у слайдеров не задан HandleRect — ползунок не виден.
    /// Создаём ручку в рантайме, чтобы слайдер выглядел и ощущался как слайдер.
    /// </summary>
    private static void EnsureHandle(Slider slider)
    {
        if (slider == null || slider.handleRect != null) return;

        var handleObject = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handleObject.transform.SetParent(slider.transform, false);

        var rect = (RectTransform)handleObject.transform;
        rect.anchorMin = new Vector2(0f, 0.18f);
        rect.anchorMax = new Vector2(0f, 0.82f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(14f, 0f);

        var image = handleObject.GetComponent<Image>();
        image.color = new Color(0.95f, 0.91f, 0.82f, 1f);
        image.raycastTarget = true;

        slider.handleRect = rect;
        if (slider.targetGraphic == null) slider.targetGraphic = image;
        handleObject.transform.SetAsLastSibling();
    }

    private Transform CloneRow(string rowName, float y)
    {
        Transform source = FindDeep(transform, DefaultRowName) ?? FindDeep(transform, "Удары");
        if (source == null) return null;

        GameObject clone = Instantiate(source.gameObject, source.parent);
        clone.name = rowName;

        var rect = clone.transform as RectTransform;
        if (rect != null)
        {
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(300f, 40f);
        }

        //  клона остался текст исходной подписи — заменяем его именем строки.
        TextMeshProUGUI[] tmpTexts = clone.GetComponentsInChildren<TextMeshProUGUI>(true);
        for (int i = 0; i < tmpTexts.Length; i++)
        {
            if (tmpTexts[i].text.StartsWith(DefaultRowName))
            {
                tmpTexts[i].text = rowName + ": ";
                break;
            }
        }

        Text[] legacyTexts = clone.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < legacyTexts.Length; i++)
        {
            if (legacyTexts[i].text.StartsWith(DefaultRowName))
            {
                legacyTexts[i].text = rowName + ": ";
                break;
            }
        }

        clone.SetActive(gameObject.activeInHierarchy);
        return clone.transform;
    }

    private void BindToggle()
    {
        Transform toggleTransform = FindDeep(transform, "Звук (Кулючить/выключить)") ??
                                    FindDeep(transform, "Звук вкл");
        if (toggleTransform == null)
        {
            Debug.LogWarning("[AudioSettings] нет тумблера звука. Дети: " + CollectNames(transform));
            return;
        }

        muteToggle = toggleTransform.GetComponentInChildren<Toggle>(true);
        if (muteToggle == null)
        {
            Debug.LogWarning("[AudioSettings] у тумблера нет компонента Toggle.");
            return;
        }

        muteToggle.SetIsOnWithoutNotify(!AudioSettingsStore.Muted);
        muteToggle.onValueChanged.RemoveAllListeners();
        muteToggle.onValueChanged.AddListener(isOn => AudioSettingsStore.Muted = !isOn);
    }

    private bool BindButton(string label, UnityEngine.Events.UnityAction action)
    {
        Transform target = FindDeep(transform, label);
        if (target == null) return false;

        Button button = target.GetComponentInChildren<Button>(true);
        if (button == null) return false;

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
        return true;
    }

    /// <summary>Клонирует кнопку панели: у нарисованного окна нет «Проверить» и «Сброс».</summary>
    private void CloneButton(string label, Vector2 position, UnityEngine.Events.UnityAction action)
    {
        Transform source = FindDeep(transform, "Назад (1)") ?? FindDeep(transform, "Кнопки");
        if (source == null) return;

        GameObject clone = Instantiate(source.gameObject, source.parent);
        clone.name = label;

        var rect = clone.transform as RectTransform;
        if (rect != null)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(160f, 44f);
        }

        var labels = clone.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true);
        for (int i = 0; i < labels.Length; i++) labels[i].text = label;

        Button button = clone.GetComponentInChildren<Button>(true);
        if (button == null) { Destroy(clone); return; }

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
        clone.SetActive(gameObject.activeInHierarchy);
    }

    private void PlayTest()
    {
        AudioService.EnsureExists().Play("ui.confirm");
    }

    private void ResetAll()
    {
        AudioSettingsStore.ResetToDefaults();
        RefreshFromSettings();
    }

    private void UpdateValueLabel(Binding binding)
    {
        if (binding == null) return;
        UpdateValueLabel(binding.Channel, binding.Row, binding.RowName);
    }

    private void UpdateValueLabel(AudioChannel channel, Transform row, string rowName)
    {
        if (row == null) return;

        int percent = Mathf.RoundToInt(AudioSettingsStore.Get(channel) * 100f);
        string value = rowName + ": " + percent + "%";

        // сли есть отдельный узел значения — пишем только в него,
        // иначе процент живёт прямо в подписи строки.
        Transform valueNode = row.Find("Value");
        if (valueNode != null)
        {
            TextMeshProUGUI tmpValue = valueNode.GetComponent<TextMeshProUGUI>();
            if (tmpValue != null) { tmpValue.text = percent + "%"; return; }

            Text legacyValue = valueNode.GetComponent<Text>();
            if (legacyValue != null) { legacyValue.text = percent + "%"; return; }
        }

        TextMeshProUGUI[] tmpTexts = row.GetComponentsInChildren<TextMeshProUGUI>(true);
        for (int i = 0; i < tmpTexts.Length; i++)
        {
            tmpTexts[i].text = value;
            tmpTexts[i].enableAutoSizing = true;
            tmpTexts[i].fontSizeMin = 14f;
            tmpTexts[i].fontSizeMax = Mathf.Min(tmpTexts[i].fontSize, 30f);
        }

        Text[] legacyTexts = row.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < legacyTexts.Length; i++)
            legacyTexts[i].text = value;
    }

    internal static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
            if (all[i].name == name) return all[i];

        return null;
    }

    internal static string CollectNames(Transform root)
    {
        if (root == null) return "<null>";

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        var names = new List<string>(all.Length);
        for (int i = 0; i < all.Length; i++) names.Add(all[i].name);
        return string.Join(", ", names);
    }
}