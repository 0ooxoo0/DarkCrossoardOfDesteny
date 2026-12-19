using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Панель инвентаря в игровой сцене: открытие по клавише, пауза,
/// кнопки «Сортировать», «Выбросить», «Использовать» и выбранный слот.
/// Сама логика предметов живёт в <see cref="Inventory"/>.
/// </summary>
public class InventoryPanelUI : MonoBehaviour
{
    [Header("Окно")]
    [SerializeField] private GameObject windowRoot;
    [SerializeField] private InventoryUI inventoryUI;
    [SerializeField] private Inventory inventory;
    [SerializeField] private InventoryTooltipUI tooltip;
    [SerializeField] private InventoryDragController dragController;
    [SerializeField] private InventoryConfirmDialog confirmDialog;
    [SerializeField] private InventoryTheme theme;

    [Header("Экипировка")]
    [SerializeField] private List<EquipmentSlotUI> equipmentSlots = new List<EquipmentSlotUI>();

    [Header("Кнопки")]
    [SerializeField] private Button sortButton;
    [SerializeField] private Button dropButton;
    [SerializeField] private Button deleteButton;
    [SerializeField] private Button useButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private TextMeshProUGUI footerText;

    [Header("Выброс в мир")]
    [SerializeField] private WorldLootService lootService;
    [Tooltip("Откуда считается направление выброса — обычно игрок.")]
    [SerializeField] private Transform dropOrigin;

    [Header("Управление")]
    [Tooltip("Клавиша открытия и закрытия панели.")]
    [SerializeField] private Key toggleKey = Key.I;

    [Tooltip("Ставить игру на паузу, пока панель открыта.")]
    [SerializeField] private bool pauseWhileOpen = true;

    [Tooltip("Компоненты, которые отключаются на время открытой панели (игрок, взаимодействие).")]
    [SerializeField] private List<MonoBehaviour> disableWhileOpen = new List<MonoBehaviour>();

    [Tooltip("Выбрасывать весь стак или одну единицу.")]
    [SerializeField] private bool dropWholeStack = true;

    private readonly List<bool> disablePreviousStates = new List<bool>();
    private Button codexButton;

    private int selectedIndex = -1;
    private bool isOpen;
    private float previousTimeScale = 1f;

    /// <summary>Открыта ли панель прямо сейчас.</summary>
    public bool IsOpen => isOpen;

    private void Awake()
    {
        if (inventory == null) inventory = GetComponent<Inventory>();
        if (inventory == null) inventory = FindFirstObjectByType<Inventory>();
        if (inventoryUI == null) inventoryUI = GetComponentInChildren<InventoryUI>(true);
        if (tooltip == null) tooltip = GetComponentInChildren<InventoryTooltipUI>(true);
        if (dragController == null) dragController = GetComponentInChildren<InventoryDragController>(true);

        if (sortButton != null) sortButton.onClick.AddListener(SortInventory);
        if (dropButton != null) dropButton.onClick.AddListener(DropSelected);
        if (deleteButton != null) deleteButton.onClick.AddListener(DeleteSelected);
        if (useButton != null) useButton.onClick.AddListener(UseSelected);
        if (closeButton != null) closeButton.onClick.AddListener(Close);

        if (windowRoot != null) windowRoot.SetActive(false);
        ApplyTheme();
        EnsureCodexButton();
        UpdateButtons();
    }

    /// <summary>Кнопка «?» рядом с закрытием: открывает статью Codex выбранного предмета.</summary>
    private void EnsureCodexButton()
    {
        if (codexButton != null || closeButton == null) return;
        Transform parent = closeButton.transform.parent;
        if (parent == null) return;

        const float size = 40f;
        codexButton = CultivationUIFactory.CreateButton("CodexHelp", parent, "?",
            new Vector2(size, size), OpenSelectedCodex, CultivationUIFactory.Gold, 18f);

        RectTransform closeRect = (RectTransform)closeButton.transform;
        RectTransform rect = (RectTransform)codexButton.transform;
        rect.anchorMin = closeRect.anchorMin;
        rect.anchorMax = closeRect.anchorMax;
        rect.pivot = closeRect.pivot;
        float pivotX = closeRect.pivot.x;
        Vector2 closePosition = closeRect.anchoredPosition;
        rect.anchoredPosition = new Vector2(
            closePosition.x - 8f - size - pivotX * (closeRect.sizeDelta.x - size), closePosition.y);
        rect.sizeDelta = new Vector2(size, size);
        rect.SetAsLastSibling();
    }

    /// <summary>Открывает статью Codex для выбранного в инвентаре предмета.</summary>
    public void OpenSelectedCodex()
    {
        if (inventory == null || selectedIndex < 0) return;
        InventorySlot slot = inventory.GetSlot(selectedIndex);
        if (slot == null || slot.IsEmpty || slot.itemData == null) return;
        if (string.IsNullOrWhiteSpace(slot.itemData.itemId)) return;
        CodexPanelUI.Open(CodexIds.Item(slot.itemData.itemId));
    }

    private void OnEnable()
    {
        if (inventory != null)
        {
            inventory.OnInventoryChanged += HandleInventoryChanged;
            inventory.OnItemEquipped += HandleItemEquipped;
            inventory.OnItemUnequipped += HandleItemUnequipped;
        }
    }

    private void OnDisable()
    {
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= HandleInventoryChanged;
            inventory.OnItemEquipped -= HandleItemEquipped;
            inventory.OnItemUnequipped -= HandleItemUnequipped;
        }
    }

    /// <summary>
    /// Чистое правило хоткея инвентаря: в Alt-режиме/на карте, под модальным окном
    /// медитации и под другой панелью I не открывает/не закрывает инвентарь.
    /// Инвентарь можно закрыть по I, только если он верхняя панель стека.
    /// </summary>
    public static bool CanProcessHotkey(bool isOpen, bool pointerModeBlocks, bool meditationScreenOpen,
        bool cultivationInputBlocked, bool anyPanelOpen, bool inventoryIsTopPanel)
    {
        if (pointerModeBlocks || meditationScreenOpen) return false;
        if (isOpen) return !anyPanelOpen || inventoryIsTopPanel;
        return !anyPanelOpen && !cultivationInputBlocked;
    }

    private void Update()
    {
        InputRemapManager remap = InputRemapManager.Instance;
        bool pressed;
        if (remap != null)
        {
            pressed = remap.GetKeyDown(InputActionIds.Inventory);
        }
        else
        {
            if (Keyboard.current == null) return;
            pressed = Keyboard.current[toggleKey].wasPressedThisFrame;
        }

        if (!pressed) return;

        GameMenuController menu = GameMenuController.Instance;
        CultivationUIRoot cultivationUi = CultivationUIRoot.Instance;
        bool pointerBlocks = HudPointerMode.GameplayHotkeysBlocked;
        bool meditationOpen = MeditationScreenUI.AnyOpen;
        bool cultivationBlocked = cultivationUi != null && cultivationUi.IsInputBlocked;
        bool anyPanel = menu != null && menu.IsAnyPanelOpen;
        bool topSelf = menu != null && menu.IsTopPanel(gameObject);
        if (!CanProcessHotkey(isOpen, pointerBlocks, meditationOpen, cultivationBlocked, anyPanel, topSelf))
            return;

        // Из открытой паузы инвентарь открывается тем же путём, что и кнопкой:
        // пауза закрывается, инвентарь становится отдельной панелью со своим стеком Esc.
        if (!isOpen && menu != null && menu.IsPauseOpen)
        {
            GameMenuController.Instance.OpenInventory();
            return;
        }

        Toggle();
    }

    private void OnDestroy()
    {
        // Чтобы выход из сцены не оставил игру на паузе/в стеке панелей.
        if (!isOpen) return;
        isOpen = false;
        RestoreGameState();
        GameMenuController.Instance?.NotifyClosed(gameObject);
    }

    /// <summary>Открывает панель, если она закрыта, и наоборот.</summary>
    public void Toggle()
    {
        if (isOpen) Close();
        else Open();
    }

    /// <summary>Открывает панель: показывает окно, обновляет данные и ставит игру на паузу.</summary>
    public void Open()
    {
        if (isOpen) return;
        isOpen = true;
        GameMenuController.Instance?.OpenPanel(gameObject);

        previousTimeScale = Time.timeScale;

        if (windowRoot != null) windowRoot.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (pauseWhileOpen) Time.timeScale = 0f;

        SetControlsEnabled(false);
        ClearSelection();
        RefreshViews();
        UpdateButtons();
    }

    /// <summary>Закрывает панель и возвращает игру в исходное состояние.</summary>
    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;

        dragController?.EndDrag();
        tooltip?.Hide();
        confirmDialog?.Hide();
        ClearSelection();

        if (windowRoot != null) windowRoot.SetActive(false);
        RestoreGameState();
        GameMenuController.Instance?.NotifyClosed(gameObject);
        // Не восстанавливаем «сырой» прежний LockMode: инвентарь могли открыть с карты
        // или из Alt, когда курсор уже был свободен. Решает единый владелец курсора.
        GameMenuController.Instance?.RestoreCursorIfIdle();
    }

    /// <summary>Выделяет слот для кнопок действий.</summary>
    public void SelectSlot(InventorySlotUI slot)
    {
        if (slot == null) return;
        if (selectedIndex == slot.SlotIndex)
        {
            UpdateButtons();
            return;
        }

        InventorySlotUI previous = inventoryUI != null ? inventoryUI.GetSlotView(selectedIndex) : null;
        if (previous != null) previous.SetSelected(false);

        selectedIndex = slot.SlotIndex;
        slot.SetSelected(true);

        UpdateButtons();
        UpdateFooter();
    }

    /// <summary>Сортирует сетку по типу и имени.</summary>
    public void SortInventory()
    {
        if (inventory == null) return;

        inventory.SortByTypeAndName();

        // После сортировки индексы поменялись — выделение сбрасываем.
        ClearSelection();
        RefreshViews();
    }

    /// <summary>Выбрасывает выбранный предмет в мир с подтверждением.</summary>
    public void DropSelected()
    {
        if (inventory == null) return;

        InventorySlot slot = inventory.GetSlot(selectedIndex);
        if (slot == null || slot.IsEmpty) return;

        ItemData item = slot.itemData;
        int quantity = dropWholeStack ? slot.quantity : 1;
        int index = selectedIndex;

        string message = $"Выбросить {quantity} × {item.DisplayName}?";

        if (confirmDialog != null)
        {
            confirmDialog.Show(message, () => DropToWorld(index, item, quantity), "Выбросить");
        }
        else
        {
            // Без окна подтверждения не выбрасываем: защита от случайного удаления.
            Debug.LogWarning("[InventoryPanelUI] Нет InventoryConfirmDialog — выброс отменён.");
        }
    }

    /// <summary>Удаляет выбранный предмет навсегда, без создания лута в мире.</summary>
    public void DeleteSelected()
    {
        if (inventory == null) return;

        InventorySlot slot = inventory.GetSlot(selectedIndex);
        if (slot == null || slot.IsEmpty) return;

        ItemData item = slot.itemData;
        int quantity = dropWholeStack ? slot.quantity : 1;
        int index = selectedIndex;

        string message = $"Удалить навсегда {quantity} × {item.DisplayName}?";

        if (confirmDialog != null)
        {
            confirmDialog.Show(message, () => DeleteItem(index, quantity), "Удалить");
        }
        else
        {
            Debug.LogWarning("[InventoryPanelUI] Нет InventoryConfirmDialog — удаление отменено.");
        }
    }

    /// <summary>Просит применить выбранный предмет.</summary>
    public void UseSelected()
    {
        if (inventory == null) return;

        InventorySlot slot = inventory.GetSlot(selectedIndex);
        if (slot == null || slot.IsEmpty) return;

        if (!inventory.RequestUse(selectedIndex))
        {
            SetFooter($"«{slot.itemData.DisplayName}» пока нельзя применить.");
        }

        UpdateButtons();
    }

    private void DropToWorld(int index, ItemData item, int quantity)
    {
        // Между показом окна и подтверждением слот мог измениться.
        InventorySlot slot = inventory != null ? inventory.GetSlot(index) : null;
        if (slot == null || slot.IsEmpty || slot.itemData != item)
        {
            SetFooter("Слот уже изменился — выброс отменён.");
            return;
        }

        if (lootService == null || dropOrigin == null || !lootService.TryDrop(item, quantity, dropOrigin))
        {
            // Предмет остаётся в инвентаре: потерять его из-за сбоя нельзя.
            SetFooter("Не удалось выбросить предмет.");
            return;
        }

        inventory.RemoveItem(index, quantity);
        ClearSelection();
        RefreshViews();
    }

    private void DeleteItem(int index, int quantity)
    {
        inventory?.RemoveItem(index, quantity);
        ClearSelection();
        RefreshViews();
    }

    private void RestoreGameState()
    {
        SetControlsEnabled(true);

        if (pauseWhileOpen) Time.timeScale = previousTimeScale;
    }

    /// <summary>Отключает и возвращает управление игроком на время панели.</summary>
    private void SetControlsEnabled(bool enabled)
    {
        if (disableWhileOpen == null) return;

        if (enabled)
        {
            for (int i = 0; i < disableWhileOpen.Count && i < disablePreviousStates.Count; i++)
            {
                if (disableWhileOpen[i] != null) disableWhileOpen[i].enabled = disablePreviousStates[i];
            }

            disablePreviousStates.Clear();
            return;
        }

        disablePreviousStates.Clear();
        for (int i = 0; i < disableWhileOpen.Count; i++)
        {
            MonoBehaviour component = disableWhileOpen[i];
            if (component == null) continue;

            disablePreviousStates.Add(component.enabled);
            component.enabled = false;
        }
    }

    private void HandleInventoryChanged(Inventory changed)
    {
        UpdateButtons();
        UpdateFooter();
    }

    private void HandleItemEquipped(ItemData item, EquipmentSlotType slotType)
    {
        UpdateButtons();
        UpdateFooter();
    }

    private void HandleItemUnequipped(ItemData item, EquipmentSlotType slotType)
    {
        UpdateButtons();
        UpdateFooter();
    }

    private void RefreshViews()
    {
        inventoryUI?.UpdateUI(inventory);

        if (equipmentSlots == null) return;
        for (int i = 0; i < equipmentSlots.Count; i++)
        {
            if (equipmentSlots[i] != null) equipmentSlots[i].Refresh();
        }
    }

    private void ClearSelection()
    {
        if (inventoryUI != null && selectedIndex >= 0)
        {
            InventorySlotUI view = inventoryUI.GetSlotView(selectedIndex);
            if (view != null) view.SetSelected(false);
        }

        selectedIndex = -1;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool hasSelection = false;

        if (inventory != null && selectedIndex >= 0)
        {
            InventorySlot slot = inventory.GetSlot(selectedIndex);
            hasSelection = slot != null && !slot.IsEmpty;
        }

        if (dropButton != null) dropButton.interactable = hasSelection;
        if (deleteButton != null) deleteButton.interactable = hasSelection;
        if (useButton != null) useButton.interactable = hasSelection;
        if (codexButton != null) codexButton.interactable = hasSelection;
        if (sortButton != null) sortButton.interactable = inventory != null;

        UpdateFooter();
    }

    private void UpdateFooter()
    {
        if (footerText == null) return;

        if (inventory == null || selectedIndex < 0)
        {
            SetFooter("ЛКМ — выбрать · двойной клик — использовать · ? — открыть статью · I — закрыть");
            return;
        }

        InventorySlot slot = inventory.GetSlot(selectedIndex);
        if (slot == null || slot.IsEmpty)
        {
            SetFooter("ЛКМ — выбрать · двойной клик — использовать · ? — открыть статью · I — закрыть");
            return;
        }

        SetFooter($"{slot.itemData.DisplayName} · {ItemTypeInfo.GetDisplayName(slot.itemData.type)} · ×{slot.quantity}");
    }

    private void SetFooter(string text)
    {
        if (footerText != null) footerText.text = text;
    }

    private void ApplyTheme()
    {
        if (theme == null) return;

        if (footerText != null) footerText.color = theme.mutedTextColor;

        TMP_FontAsset font = theme.ResolveFont();
        if (font != null && footerText != null) footerText.font = font;
    }
}
