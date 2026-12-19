using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Наведение мышью на контейнер лута: подсвечивает его контуром и показывает
/// экранную панель с содержимым. Заодно сообщает <see cref="PointerGuard"/>,
/// что клик сейчас не должен превращаться в атаку.
/// Работает при свободном курсоре (Alt/панели/редактор); в Locked-курсоре
/// подбор ведёт клавиатура, чтобы луч из зафиксированной точки не мешал.
/// </summary>
public class LootPointerController : MonoBehaviour
{
    [Header("Ссылки")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private LootPanelUI panel;
    [SerializeField] private InventoryPanelUI inventoryPanel;
    [SerializeField] private LootPickupController pickupController;

    [Header("Луч")]
    [Tooltip("Слои, по которым ищем контейнер под курсором. По умолчанию только слой Loot.")]
    [SerializeField] private LayerMask rayMask = LootLayer.FallbackMask;
    [SerializeField] private float maxDistance = 100f;

    [Header("Скрытие")]
    [Tooltip("Задержка перед скрытием панели, когда курсор ушёл с контейнера.")]
    [SerializeField] private float hideDelay = 0.25f;

    [Header("Подсветка")]
    [Tooltip("Смещение точки панели над центром контейнера.")]
    [SerializeField] private float panelHeightOffset = 0.5f;

    [Header("Клавиатурный подбор")]
    [Tooltip("Пока клавиатура ведёт подбор, луч мыши молчит: панель держит выбор.")]
    [SerializeField] private LootKeyboardController keyboardController;

    private WorldLootContainer current;
    private OutlineTarget currentOutline;
    private float hideTimer;

    /// <summary>Панель сейчас показывает контейнер, найденный наведением мыши.</summary>
    public bool IsPointerHovering => current != null && panel != null && panel.IsVisible;

    /// <summary>Эффективная маска луча: всегда только слой Loot.</summary>
    public LayerMask RayMask => LootLayer.ResolveMask(rayMask);

    private void Awake()
    {
        NormalizeMask();
        LootLayer.ApplyRuntimeIsolation();
    }

    /// <summary>Связывает указатель с камерой, панелью и контроллерами подбора.</summary>
    public void Configure(Camera camera, LootPanelUI lootPanel, InventoryPanelUI inventoryPanelUI,
        LootPickupController pickup, LootKeyboardController keyboard)
    {
        if (camera != null) playerCamera = camera;
        if (lootPanel != null) panel = lootPanel;
        if (inventoryPanelUI != null) inventoryPanel = inventoryPanelUI;
        if (pickup != null) pickupController = pickup;
        if (keyboard != null) keyboardController = keyboard;

        NormalizeMask();
    }

    private void NormalizeMask()
    {
        rayMask = LootLayer.ResolveMask(rayMask);
    }

    /// <summary>
    /// Может ли наведение сейчас показать панель этого контейнера.
    /// Повторное открытие после отвода/отмены подхода не подавляется таймером.
    /// </summary>
    public bool CanShowHover(WorldLootContainer container)
    {
        bool inventoryOpen = inventoryPanel != null && inventoryPanel.IsOpen;
        bool approaching = pickupController != null && pickupController.IsApproaching;

        if (keyboardController != null && keyboardController.IsKeyboardActive) return false;

        CursorLockMode lockMode = HudPointerMode.IsActive
            ? CursorLockMode.None
            : LootInteractionRules.CurrentCursorLockMode;
        if (LootInteractionRules.ResolveMode(lockMode,
                inventoryOpen || approaching, true) != LootInputMode.Pointer)
            return false;

        return LootInteractionRules.CanShowHover(container, approaching, inventoryOpen);
    }

    private void Update()
    {
        // Под любым модальным меню/паузой/медитацией панель лута скрывается сразу,
        // не дожидаясь hideTimer (при timeScale=0 Time.deltaTime равен нулю).
        if (LootInteractionRules.IsModalActiveNow())
        {
            HideCurrent();
            PointerGuard.IsBlockingAttack = false;
            return;
        }

        // Пока открыт инвентарь, луч не нужен: он только мешал бы панели.
        if (inventoryPanel != null && inventoryPanel.IsOpen)
        {
            HideCurrent();
            PointerGuard.IsBlockingAttack = false;
            return;
        }

        // Пока персонаж идёт к луту, панель закрыта — иначе она перекрывает путь.
        if (pickupController != null && pickupController.IsApproaching)
        {
            HideCurrent();
            PointerGuard.IsBlockingAttack = false;
            return;
        }

        // В Locked-курсоре подбор ведёт клавиатура; луч из центра экрана не должен
        // перехватывать/гасить её панель. В Alt-режиме курсор свободен и владеет мышь.
        if (!HudPointerMode.IsActive && LootInteractionRules.CurrentCursorLockMode == CursorLockMode.Locked)
        {
            if (keyboardController != null && keyboardController.IsKeyboardActive)
                HideOutlineOnly(); // панель ведёт клавиатура — её не гасим
            else
                HideCurrent();
            PointerGuard.IsBlockingAttack = false;
            return;
        }

        // Клавиатурный фолбэк без pointer-контроллера: мышь не вмешивается.
        if (keyboardController != null && keyboardController.IsKeyboardActive)
        {
            // Клавиатура ведёт выбор: её контейнер подсвечивает LootKeyboardController,
            // а контур от мыши убираем, чтобы на экране не горели две цели сразу.
            HideOutlineOnly();
            PointerGuard.IsBlockingAttack = false;
            return;
        }

        if (playerCamera == null || Mouse.current == null)
        {
            HideCurrent();
            PointerGuard.IsBlockingAttack = false;
            return;
        }

        // Курсор над самой панелью лута: не скрываем её и не переключаем цель,
        // пока игрок ведёт курсор к кнопке «Забрать».
        if (panel != null && panel.IsVisible && IsPointerOverPanel())
        {
            hideTimer = 0f;
            PointerGuard.IsBlockingAttack = true;
            if (current == null && panel.CurrentContainer != null)
            {
                current = panel.CurrentContainer;
                SetOutline(current);
            }

            if (currentOutline != null) currentOutline.Show(true);
            return;
        }

        Ray ray = playerCamera.ScreenPointToRay(Mouse.current.position.ReadValue());
        bool hasHit = Physics.Raycast(ray, out RaycastHit hit, maxDistance, RayMask,
            QueryTriggerInteraction.Collide);

        WorldLootContainer container = hasHit
            ? hit.collider.GetComponentInParent<WorldLootContainer>()
            : null;

        if (container != null)
        {
            if (!CanShowHover(container))
            {
                HideCurrent();
                PointerGuard.IsBlockingAttack = false;
                return;
            }

            Show(container);
            return;
        }

        // Курсор над любым другим UI: панель держим, клик не должен уходить в атаку.
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            hideTimer = 0f;
            PointerGuard.IsBlockingAttack = true;
            return;
        }

        PointerGuard.IsBlockingAttack = false;
        hideTimer += Time.deltaTime;

        if (hideTimer >= hideDelay) HideCurrent();
    }

    private bool IsPointerOverPanel()
    {
        if (panel == null || Mouse.current == null) return false;
        if (!panel.IsVisible) return false;
        return panel.ContainsScreenPoint(Mouse.current.position.ReadValue());
    }

    private void OnDisable()
    {
        HideCurrent();
        PointerGuard.IsBlockingAttack = false;
    }

    private void Show(WorldLootContainer container)
    {
        hideTimer = 0f;
        PointerGuard.IsBlockingAttack = true;

        bool changed = current != container;
        if (changed) SetOutline(container);
        current = container;

        if (currentOutline != null) currentOutline.Show(true);

        if (panel == null) return;

        Vector3 worldPoint = container.transform.position + Vector3.up * panelHeightOffset;
        Vector3 screenPoint = playerCamera.WorldToScreenPoint(worldPoint);

        // За спиной камеры панель показывать некуда.
        if (screenPoint.z <= 0f) return;

        panel.Show(container, screenPoint);
    }

    private void SetOutline(WorldLootContainer container)
    {
        if (currentOutline != null) currentOutline.Show(false);

        currentOutline = container != null ? container.GetComponent<OutlineTarget>() : null;
    }

    private void HideCurrent()
    {
        HideOutlineOnly();

        if (panel != null) panel.Hide();
    }

    private void HideOutlineOnly()
    {
        current = null;
        if (currentOutline == null) return;

        // Если этот же контур уже ведёт клавиатурный подбор, просто отдаём ему владение:
        // гасить его здесь нельзя, иначе подсветка выбранного контейнера пропадёт.
        bool keyboardOwns = keyboardController != null && keyboardController.IsKeyboardActive &&
                            keyboardController.OwnsOutline(currentOutline);
        if (!keyboardOwns) currentOutline.Show(false);
        currentOutline = null;
    }
}
