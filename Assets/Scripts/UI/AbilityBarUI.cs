using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Панель пяти способностей под Canvas. Слоты строятся в рантайме из prefab
/// AbilitySlot.prefab, при его отсутствии — кодом (fallback).
/// </summary>
public class AbilityBarUI : MonoBehaviour
{
    [SerializeField] private AbilitySystem abilitySystem;
    [SerializeField] private GameObject slotPrefab;
    [SerializeField] private Canvas targetCanvas;

    [Header("Cultivation")]
    [SerializeField] private QiComponent qi;
    [SerializeField] private DaoSystem dao;
    [SerializeField] private CultivationSystem cultivation;

    private const int SlotCount = AbilitySystem.SlotCount;

    private readonly AbilitySlotUI[] slots = new AbilitySlotUI[SlotCount];
    private bool subscribedQi;
    private bool subscribedDao;
    private bool subscribedCultivation;
    private TMP_Text toastLabel;
    private TMP_Text tooltipLabel;
    private RectTransform tooltipRoot;
    private GameObject panelRoot;
    private bool hudHidden;
    private float toastTimer;
    private int persistentBlockedSlot = -1;

    /// <summary>Корень панели слотов (для скрытия HUD при открытых меню).</summary>
    public GameObject PanelRoot => panelRoot;

    /// <summary>Скрывает/показывает панель способностей вместе с подсказкой и тостом.</summary>
    public void SetHudHidden(bool hidden)
    {
        if (hudHidden == hidden) return;
        hudHidden = hidden;

        if (panelRoot != null && panelRoot.activeSelf == hidden)
            panelRoot.SetActive(!hidden);

        if (hidden)
        {
            if (tooltipRoot != null) tooltipRoot.gameObject.SetActive(false);
            HideToast();
        }
    }

    private void Start()
    {
        if (abilitySystem == null)
            abilitySystem = FindFirstObjectByType<AbilitySystem>();

        if (targetCanvas == null) targetCanvas = GetComponent<Canvas>();
        if (targetCanvas == null) targetCanvas = FindFirstObjectByType<Canvas>();

        if (targetCanvas == null)
        {
            Debug.LogWarning("[AbilityBarUI] Не найден Canvas.");
            return;
        }

        EnsureCultivationRefs();
        BuildPanel();
        Debug.Log("[AbilityBarUI] Start done abilitySystem=" + (abilitySystem != null) + " canvas=" + (targetCanvas != null));
        ShowFirstRunHint();

        if (abilitySystem != null)
        {
            abilitySystem.OnAbilitiesChanged += RefreshAbilities;
            abilitySystem.OnAbilityActivationBlocked += HandleActivationBlocked;
            RefreshAbilities();
        }
    }

    private void OnDestroy()
    {
        if (abilitySystem != null)
        {
            abilitySystem.OnAbilitiesChanged -= RefreshAbilities;
            abilitySystem.OnAbilityActivationBlocked -= HandleActivationBlocked;
        }

        if (qi != null && subscribedQi) qi.OnQiChanged -= HandleQiChanged;
        if (dao != null && subscribedDao)
        {
            dao.OnActiveDaoChanged -= HandleActiveDaoChanged;
            dao.OnDaoLevelChanged -= HandleDaoLevelChanged;
            dao.OnDaoUnlocked -= HandleDaoUnlocked;
        }
        if (cultivation != null && subscribedCultivation)
        {
            cultivation.OnRealmChanged -= HandleRealmChanged;
            cultivation.OnStageChanged -= HandleStageChanged;
        }

        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i] != null) slots[i].HoverChanged -= HandleSlotHover;
        }
    }

    private void Update()
    {
        UpdateToast();
        if (abilitySystem == null) return;

        EnsureCultivationRefs();

        for (int i = 0; i < SlotCount; i++)
            RefreshSlotState(i);
    }

    private void RefreshSlotState(int i)
    {
        AbilitySlotUI slot = slots[i];
        if (slot == null) return;

        AbilityData ability = abilitySystem.GetAbility(i);
        float total = ability != null ? ability.EffectiveCooldown : 0f;

        slot.SetCooldown(abilitySystem.GetCooldownRemaining(i), total);

        bool available = abilitySystem.CanActivateAbility(i, out string reason);
        slot.SetAvailable(available, reason);

        int cost = ability != null ? Mathf.Max(0, ability.qiCost) : 0;
        bool affordable = cost <= 0 || (qi != null && qi.HasQi(cost));
        slot.SetQiCostState(affordable);
    }

    private void RefreshSlotStates()
    {
        if (abilitySystem == null) return;
        for (int i = 0; i < SlotCount; i++)
            RefreshSlotState(i);
    }

    private void RefreshAbilities()
    {
        if (abilitySystem == null) return;

        EnsureCultivationRefs();

        for (int i = 0; i < SlotCount; i++)
        {
            AbilitySlotUI slot = slots[i];
            if (slot == null) continue;

            AbilityData ability = abilitySystem.GetAbility(i);
            KeyCode hotkey = ability != null
                ? ability.hotkey
                : (KeyCode)((int)KeyCode.Alpha1 + i);

            slot.SetAbility(ability, i, hotkey);
            slot.SetCultivationBadges(ability, dao);
        }
    }

    private void EnsureCultivationRefs()
    {
        if (qi == null) qi = FindFirstObjectByType<QiComponent>();
        if (dao == null) dao = FindFirstObjectByType<DaoSystem>();
        if (cultivation == null) cultivation = FindFirstObjectByType<CultivationSystem>();

        if (qi != null && !subscribedQi)
        {
            qi.OnQiChanged += HandleQiChanged;
            subscribedQi = true;
        }

        if (dao != null && !subscribedDao)
        {
            dao.OnActiveDaoChanged += HandleActiveDaoChanged;
            dao.OnDaoLevelChanged += HandleDaoLevelChanged;
            dao.OnDaoUnlocked += HandleDaoUnlocked;
            subscribedDao = true;
        }

        if (cultivation != null && !subscribedCultivation)
        {
            cultivation.OnRealmChanged += HandleRealmChanged;
            cultivation.OnStageChanged += HandleStageChanged;
            subscribedCultivation = true;
        }
    }

    private void HandleQiChanged(int current, int max) => RefreshSlotStates();

    private void HandleActiveDaoChanged(DaoType type)
    {
        RefreshAbilities();
        RefreshSlotStates();
    }

    private void HandleDaoLevelChanged(DaoType type, int level)
    {
        RefreshAbilities();
        RefreshSlotStates();
    }

    private void HandleDaoUnlocked(DaoType type)
    {
        RefreshAbilities();
        RefreshSlotStates();
    }

    private void HandleRealmChanged(CultivationRealm realm) => RefreshSlotStates();

    private void HandleStageChanged(CultivationRealm realm, int stage) => RefreshSlotStates();

    /// <summary>Причина блокировки каста — держится на экране, пока условие не выполнено.</summary>
    private void HandleActivationBlocked(int slot, AbilityData ability, string reason)
    {
        string name = ability != null ? ability.displayName : "Слот " + (slot + 1);
        persistentBlockedSlot = slot;
        ShowToast(name + ": " + reason, true);
    }

    private void ShowToast(string message, bool persistent = false, float duration = 2.5f)
    {
        EnsureToast();
        if (toastLabel == null) return;

        toastLabel.text = message;
        toastLabel.gameObject.SetActive(true);
        toastTimer = persistent ? 0f : Mathf.Max(0.5f, duration);
    }

    /// <summary>Один раз за установку: игрок узнаёт про клавиши 1–5, прицел и тултипы.</summary>
    private void ShowFirstRunHint()
    {
        const string hintKey = "dcod.abilityHotkeyHint.v2";

        if (PlayerPrefs.GetInt(hintKey, 0) != 0) return;
        PlayerPrefs.SetInt(hintKey, 1);
        PlayerPrefs.Save();

        ShowToast("Способности — 1–5. Q — прицеливание магии (дуга/область), ЛКМ — каст. " +
                  "Наведите курсор на слот: требования, Ци и механика.", false, 7f);
    }

    private void UpdateToast()
    {
        // Причина блокировки видна, пока способность снова не станет доступной:
        // игрок успевает прочитать, чего не хватает, вместо 2.5-секундной вспышки.
        if (persistentBlockedSlot >= 0)
        {
            if (abilitySystem == null)
            {
                HideToast();
                return;
            }

            AbilityData blocked = abilitySystem.GetAbility(persistentBlockedSlot);
            if (abilitySystem.CanActivateAbility(persistentBlockedSlot, out string reason))
            {
                HideToast();
                return;
            }

            if (toastLabel != null && !toastLabel.gameObject.activeSelf)
                toastLabel.gameObject.SetActive(true);
            if (toastLabel != null)
            {
                string name = blocked != null ? blocked.displayName : "Слот " + (persistentBlockedSlot + 1);
                toastLabel.text = name + ": " + reason;
            }
            return;
        }

        if (toastTimer <= 0f) return;

        toastTimer -= Time.unscaledDeltaTime;
        if (toastTimer <= 0f && toastLabel != null)
            toastLabel.gameObject.SetActive(false);
    }

    private void HideToast()
    {
        persistentBlockedSlot = -1;
        toastTimer = 0f;
        if (toastLabel != null)
            toastLabel.gameObject.SetActive(false);
    }

    /// <summary>Подсказка слота под курсором: tooltip с требованиями и причиной блокировки.</summary>
    private void HandleSlotHover(AbilitySlotUI slot, bool entered)
    {
        Debug.Log("[AbilityBarUI] HandleSlotHover entered=" + entered + " slot=" + (slot != null ? slot.name : "null"));
        if (!entered)
        {
            if (tooltipRoot != null) tooltipRoot.gameObject.SetActive(false);
            return;
        }

        if (hudHidden)
        {
            if (tooltipRoot != null) tooltipRoot.gameObject.SetActive(false);
            return;
        }

        EnsureTooltip();
        if (tooltipRoot == null || tooltipLabel == null)
        {
            Debug.Log("[AbilityBarUI] tooltip refs missing");
            return;
        }

        tooltipLabel.text = slot != null ? slot.Tooltip : string.Empty;
        Debug.Log("[AbilityBarUI] tooltip text len=" + tooltipLabel.text.Length + " text=" + tooltipLabel.text);
        tooltipRoot.gameObject.SetActive(!string.IsNullOrEmpty(tooltipLabel.text));
    }

    private void EnsureToast()
    {
        if (toastLabel != null) return;

        GameObject go = new GameObject("AbilityToast", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        go.transform.SetParent(targetCanvas.transform, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.sizeDelta = new Vector2(760f, 34f);
        rect.anchoredPosition = new Vector2(0f, 132f);

        toastLabel = go.GetComponent<TextMeshProUGUI>();
        toastLabel.alignment = TextAlignmentOptions.Center;
        toastLabel.fontSize = 18f;
        toastLabel.color = new Color(1f, 0.82f, 0.35f, 1f);
        toastLabel.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) toastLabel.font = TMP_Settings.defaultFontAsset;
        toastLabel.gameObject.SetActive(false);
    }

    private void EnsureTooltip()
    {
        if (tooltipRoot != null) return;

        GameObject root = new GameObject("AbilityTooltip", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(Image));
        root.transform.SetParent(targetCanvas.transform, false);

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(0.5f, 0f);
        rootRect.anchorMax = new Vector2(0.5f, 0f);
        rootRect.pivot = new Vector2(0.5f, 0f);
        rootRect.sizeDelta = new Vector2(420f, 190f);
        rootRect.anchoredPosition = new Vector2(0f, 180f);

        Image background = root.GetComponent<Image>();
        background.color = new Color(0.05f, 0.05f, 0.07f, 0.95f);
        background.raycastTarget = false;

        GameObject textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        textGo.transform.SetParent(root.transform, false);

        RectTransform textRect = textGo.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(12f, 10f);
        textRect.offsetMax = new Vector2(-12f, -10f);

        tooltipLabel = textGo.GetComponent<TextMeshProUGUI>();
        tooltipLabel.alignment = TextAlignmentOptions.TopLeft;
        tooltipLabel.fontSize = 15f;
        tooltipLabel.color = new Color(0.9f, 0.9f, 0.95f, 1f);
        tooltipLabel.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null) tooltipLabel.font = TMP_Settings.defaultFontAsset;

        tooltipRoot = rootRect;
        tooltipRoot.gameObject.SetActive(false);
    }

    private void BuildPanel()
    {
        GameObject panel = new GameObject(
            "AbilityBar",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(HorizontalLayoutGroup),
            typeof(ContentSizeFitter));

        panel.transform.SetParent(targetCanvas.transform, false);
        panelRoot = panel;
        if (hudHidden) panel.SetActive(false);

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0f);
        panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 24f);

        Image background = panel.GetComponent<Image>();
        background.color = new Color(0f, 0f, 0f, 0.35f);
        background.raycastTarget = false;

        HorizontalLayoutGroup layout = panel.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 8f;
        layout.padding = new RectOffset(8, 8, 8, 8);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panel.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        for (int i = 0; i < SlotCount; i++)
            slots[i] = CreateSlot(i, panel.transform);

        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i] != null) slots[i].HoverChanged += HandleSlotHover;
        }

        Debug.Log("[AbilityBarUI] BuildPanel done slots=" + slots.Length + " first=" + (slots[0] != null));
    }

    private AbilitySlotUI CreateSlot(int index, Transform parent)
    {
        if (slotPrefab != null)
        {
            GameObject instance = Instantiate(slotPrefab, parent);
            instance.name = "AbilitySlot_" + (index + 1);

            AbilitySlotUI slotUi = instance.GetComponent<AbilitySlotUI>();
            if (slotUi == null) slotUi = instance.AddComponent<AbilitySlotUI>();
            return slotUi;
        }

        return BuildFallbackSlot(index, parent);
    }

    private static AbilitySlotUI BuildFallbackSlot(int index, Transform parent)
    {
        GameObject root = new GameObject(
            "AbilitySlot_" + (index + 1),
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(AbilitySlotUI));

        root.transform.SetParent(parent, false);

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.sizeDelta = new Vector2(80f, 80f);

        Image background = root.GetComponent<Image>();
        background.color = new Color(0.08f, 0.08f, 0.08f, 0.9f);
        background.raycastTarget = true;

        GameObject iconGo = new GameObject(
            "Icon",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        iconGo.transform.SetParent(root.transform, false);

        RectTransform iconRect = iconGo.GetComponent<RectTransform>();
        iconRect.anchorMin = Vector2.zero;
        iconRect.anchorMax = Vector2.one;
        iconRect.offsetMin = new Vector2(6f, 6f);
        iconRect.offsetMax = new Vector2(-6f, -6f);

        Image iconImage = iconGo.GetComponent<Image>();
        iconImage.raycastTarget = false;

        GameObject overlayGo = new GameObject(
            "CooldownOverlay",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        overlayGo.transform.SetParent(root.transform, false);

        RectTransform overlayRect = overlayGo.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image overlayImage = overlayGo.GetComponent<Image>();
        overlayImage.color = new Color(0f, 0f, 0f, 0.65f);
        overlayImage.type = Image.Type.Filled;
        overlayImage.fillMethod = Image.FillMethod.Radial360;
        overlayImage.fillOrigin = (int)Image.Origin360.Top;
        overlayImage.fillClockwise = false;
        overlayImage.fillAmount = 0f;
        overlayImage.raycastTarget = false;

        TMP_Text keyLabel = BuildText(
            root.transform,
            "KeyLabel",
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(28f, 24f),
            new Vector2(8f, -6f),
            TextAlignmentOptions.TopLeft,
            18f,
            false);

        TMP_Text cooldownLabel = BuildText(
            root.transform,
            "CooldownLabel",
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(70f, 30f),
            Vector2.zero,
            TextAlignmentOptions.Center,
            22f,
            true);

        AbilitySlotUI slotUi = root.GetComponent<AbilitySlotUI>();
        slotUi.SetVisualReferences(iconImage, overlayImage, keyLabel, cooldownLabel);
        return slotUi;
    }

    private static TMP_Text BuildText(
        Transform parent,
        string name,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 size,
        Vector2 anchoredPosition,
        TextAlignmentOptions alignment,
        float fontSize,
        bool bold)
    {
        GameObject go = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));

        go.transform.SetParent(parent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        text.text = name == "KeyLabel" ? "1" : string.Empty;
        text.alignment = alignment;
        text.fontSize = fontSize;
        text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        text.color = Color.white;
        text.raycastTarget = false;

        if (TMP_Settings.defaultFontAsset != null)
            text.font = TMP_Settings.defaultFontAsset;

        return text;
    }
}
