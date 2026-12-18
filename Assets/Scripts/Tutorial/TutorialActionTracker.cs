using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Наблюдает за игровыми системами во время шага обучения и определяет,
/// выполнил ли игрок требуемое действие. Не меняет состояние игры.
/// </summary>
public sealed class TutorialActionTracker : IDisposable
{
    private const float MoveDistanceThreshold = 1.5f;
    private const float MoveKeyFallbackSeconds = 0.4f;
    private const float LookPixelThreshold = 45f;

    private PlayerController player;
    private MagicAimController magicAim;
    private InventoryPanelUI inventoryPanel;
    private Inventory inventory;
    private LootPanelUI lootPanel;
    private UiManager uiManager;
    private MeditationController meditation;
    private Transform pauseMenuRoot;

    private float nextRescanTime;
    private bool hasMoveStart;
    private Vector3 moveStartPosition;
    private float moveKeyTime;
    private float lookAccumulated;

    private bool jumpOrDodgeObserved;
    private bool attackOrBlockObserved;
    private bool abilityObserved;
    private bool magicAimObserved;
    private bool inventoryOpenObserved;
    private bool inventoryActionObserved;
    private bool lootObserved;
    private bool pauseObserved;
    private bool cultivationObserved;
    private bool meditationObserved;

    public void SetPauseMenuRoot(Transform root)
    {
        pauseMenuRoot = root;
    }

    /// <summary>Сбрасывает накопленные наблюдения и начинает отслеживание нового шага.</summary>
    public void BeginStep(TutorialRequirement requirement)
    {
        nextRescanTime = 0f;
        Rescan();

        hasMoveStart = false;
        moveStartPosition = Vector3.zero;
        moveKeyTime = 0f;
        lookAccumulated = 0f;

        jumpOrDodgeObserved = false;
        attackOrBlockObserved = false;
        abilityObserved = false;
        magicAimObserved = false;
        inventoryOpenObserved = false;
        inventoryActionObserved = false;
        lootObserved = false;
        pauseObserved = false;
        cultivationObserved = false;
        meditationObserved = false;

        if (requirement == TutorialRequirement.Move && player != null)
        {
            moveStartPosition = player.transform.position;
            hasMoveStart = true;
        }
    }

    /// <summary>Вызывается каждый кадр, пока шаг активен. true — действие выполнено.</summary>
    public bool Tick(TutorialRequirement requirement, float unscaledDeltaTime)
    {
        if (requirement == TutorialRequirement.None) return true;

        EnsureReferences();

        switch (requirement)
        {
            case TutorialRequirement.Move:
                return TickMove();
            case TutorialRequirement.Look:
                return TickLook();
            case TutorialRequirement.JumpOrDodge:
                return TickJumpOrDodge();
            case TutorialRequirement.AttackOrBlock:
                return TickAttackOrBlock();
            case TutorialRequirement.Ability:
                return TickAbility();
            case TutorialRequirement.MagicAim:
                return TickMagicAim();
            case TutorialRequirement.OpenInventory:
                return TickOpenInventory();
            case TutorialRequirement.InventoryAction:
                return inventoryActionObserved;
            case TutorialRequirement.Loot:
                return TickLoot();
            case TutorialRequirement.OpenPause:
                return TickOpenPause();
            case TutorialRequirement.OpenCultivation:
                return TickOpenCultivation();
            case TutorialRequirement.Meditate:
                return TickMeditate();
            default:
                return false;
        }
    }

    private bool TickMove()
    {
        if (!IsGameplayActive()) return false;

        if (player != null)
        {
            if (!hasMoveStart)
            {
                moveStartPosition = player.transform.position;
                hasMoveStart = true;
            }

            Vector3 delta = player.transform.position - moveStartPosition;
            delta.y = 0f;
            if (delta.sqrMagnitude >= MoveDistanceThreshold * MoveDistanceThreshold)
                return true;
        }

        bool moveKeyHeld = false;
        InputRemapManager remap = InputRemapManager.Instance;
        if (remap != null)
        {
            moveKeyHeld = remap.GetMovementVector().sqrMagnitude > 0.0001f;
        }
        else
        {
            Keyboard keyboard = Keyboard.current;
            moveKeyHeld = keyboard != null &&
                (keyboard.wKey.isPressed || keyboard.aKey.isPressed ||
                 keyboard.sKey.isPressed || keyboard.dKey.isPressed);
        }

        if (moveKeyHeld)
        {
            moveKeyTime += Time.deltaTime;
            if (moveKeyTime >= MoveKeyFallbackSeconds) return true;
        }

        return false;
    }

    private bool TickLook()
    {
        if (!IsGameplayActive()) return false;

        Mouse mouse = Mouse.current;
        if (mouse == null) return false;

        Vector2 delta = mouse.delta.ReadValue();
        lookAccumulated += delta.magnitude;
        return lookAccumulated >= LookPixelThreshold;
    }

    private bool TickJumpOrDodge()
    {
        if (!IsGameplayActive()) return false;

        if (player != null && (player.IsJumping || player.IsDodging))
            jumpOrDodgeObserved = true;

        InputRemapManager remap = InputRemapManager.Instance;
        bool pressed = remap != null
            ? remap.GetKeyDown(InputActionIds.Jump) || remap.GetKeyDown(InputActionIds.Dodge)
            : (Keyboard.current != null &&
               (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.leftCtrlKey.wasPressedThisFrame));
        if (pressed) jumpOrDodgeObserved = true;

        return jumpOrDodgeObserved;
    }

    private bool TickAttackOrBlock()
    {
        if (!IsGameplayActive()) return false;

        if (player != null && (player.IsAttacking || player.IsBlocking))
            attackOrBlockObserved = true;

        InputRemapManager remap = InputRemapManager.Instance;
        bool pressed = remap != null
            ? remap.GetKeyDown(InputActionIds.Attack) || remap.GetKey(InputActionIds.Block)
            : (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.isPressed));
        if (pressed && !IsPointerOverUi())
            attackOrBlockObserved = true;

        return attackOrBlockObserved;
    }

    private bool TickAbility()
    {
        if (!IsGameplayActive()) return false;

        InputRemapManager remap = InputRemapManager.Instance;
        if (remap != null)
        {
            for (int i = 0; i < 5; i++)
                if (remap.GetKeyDown(InputActionIds.Ability(i))) { abilityObserved = true; break; }
        }
        else
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null &&
                (keyboard.digit1Key.wasPressedThisFrame || keyboard.digit2Key.wasPressedThisFrame ||
                 keyboard.digit3Key.wasPressedThisFrame || keyboard.digit4Key.wasPressedThisFrame ||
                 keyboard.digit5Key.wasPressedThisFrame))
                abilityObserved = true;
        }

        return abilityObserved;
    }

    private bool TickMagicAim()
    {
        if (!IsGameplayActive()) return false;

        if (magicAim != null && magicAim.IsAiming)
            magicAimObserved = true;

        InputRemapManager remap = InputRemapManager.Instance;
        bool pressed = remap != null
            ? remap.GetKeyDown(InputActionIds.Aim)
            : (Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame);
        if (pressed)
            magicAimObserved = true;

        return magicAimObserved;
    }

    private bool TickOpenInventory()
    {
        if (inventoryPanel != null && inventoryPanel.IsOpen)
            inventoryOpenObserved = true;
        else if (inventoryPanel == null)
        {
            InputRemapManager remap = InputRemapManager.Instance;
            bool pressed = remap != null
                ? remap.GetKeyDown(InputActionIds.Inventory)
                : (Keyboard.current != null && Keyboard.current.iKey.wasPressedThisFrame);
            if (pressed) inventoryOpenObserved = true;
        }

        return inventoryOpenObserved;
    }

    private bool TickLoot()
    {
        if (lootPanel != null && lootPanel.IsVisible)
            lootObserved = true;

        return lootObserved;
    }

    private bool TickOpenPause()
    {
        if (uiManager != null && uiManager.IsOpen)
            pauseObserved = true;
        else if (pauseMenuRoot != null && pauseMenuRoot.gameObject.activeInHierarchy)
            pauseObserved = true;

        return pauseObserved;
    }

    private bool TickOpenCultivation()
    {
        CultivationUIRoot root = CultivationUIRoot.Instance;
        if (root != null && root.CultivationPanel != null && root.CultivationPanel.IsOpen)
            cultivationObserved = true;

        return cultivationObserved;
    }

    private bool TickMeditate()
    {
        if (meditation == null && CultivationBootstrap.Instance != null)
            meditation = CultivationBootstrap.Instance.Meditation;

        if (meditation != null && meditation.IsMeditating)
            meditationObserved = true;

        return meditationObserved;
    }

    private bool IsGameplayActive()
    {
        if (Time.timeScale <= 0f) return false;
        if (uiManager != null && uiManager.IsOpen) return false;
        if (CultivationUIRoot.Instance != null && CultivationUIRoot.Instance.IsInputBlocked) return false;
        return true;
    }

    private static bool IsPointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    private void EnsureReferences()
    {
        if (Time.unscaledTime < nextRescanTime) return;
        Rescan();
    }

    private void Rescan()
    {
        nextRescanTime = Time.unscaledTime + 1f;

        if (player == null)
            player = UnityEngine.Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
        if (magicAim == null)
            magicAim = UnityEngine.Object.FindFirstObjectByType<MagicAimController>(FindObjectsInactive.Include);
        if (inventoryPanel == null)
            inventoryPanel = UnityEngine.Object.FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);
        if (lootPanel == null)
            lootPanel = UnityEngine.Object.FindFirstObjectByType<LootPanelUI>(FindObjectsInactive.Include);
        if (uiManager == null)
            uiManager = UnityEngine.Object.FindFirstObjectByType<UiManager>(FindObjectsInactive.Include);
        if (meditation == null && CultivationBootstrap.Instance != null)
            meditation = CultivationBootstrap.Instance.Meditation;
        if (meditation == null)
            meditation = UnityEngine.Object.FindFirstObjectByType<MeditationController>(FindObjectsInactive.Include);

        Inventory resolvedInventory = UnityEngine.Object.FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);
        if (resolvedInventory != inventory)
        {
            UnsubscribeInventory();
            inventory = resolvedInventory;
            SubscribeInventory();
        }
    }

    private void SubscribeInventory()
    {
        if (inventory == null) return;

        inventory.OnItemEquipped += HandleItemEquipped;
        inventory.OnItemUnequipped += HandleItemUnequipped;
        inventory.OnItemUseRequested += HandleItemUseRequested;
        inventory.OnItemAdded += HandleItemAdded;
    }

    private void UnsubscribeInventory()
    {
        if (inventory == null) return;

        inventory.OnItemEquipped -= HandleItemEquipped;
        inventory.OnItemUnequipped -= HandleItemUnequipped;
        inventory.OnItemUseRequested -= HandleItemUseRequested;
        inventory.OnItemAdded -= HandleItemAdded;
    }

    private void HandleItemEquipped(ItemData item, EquipmentSlotType slot)
    {
        inventoryActionObserved = true;
    }

    private void HandleItemUnequipped(ItemData item, EquipmentSlotType slot)
    {
        inventoryActionObserved = true;
    }

    private void HandleItemUseRequested(ItemData item, Inventory source, int slotIndex)
    {
        inventoryActionObserved = true;
    }

    private void HandleItemAdded(ItemData item, int count)
    {
        lootObserved = true;
    }

    public void Dispose()
    {
        UnsubscribeInventory();
        inventory = null;
    }
}
