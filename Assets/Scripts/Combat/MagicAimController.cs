using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Режим прицеливания магии. Q — войти/выйти, 1–5 — выбрать заклинание,
/// ЛКМ — каст, Esc — отмена. Пока режим активен, обычные атаки и горячие
/// клавиши способностей не срабатывают, чтобы клик не превращался в удар мечом.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1100)]
public class MagicAimController : MonoBehaviour
{
    [SerializeField] private AbilitySystem abilitySystem;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private Key aimKey = Key.Q;
    [SerializeField] private Key cancelKey = Key.Escape;

    private static readonly Key[] SlotKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5
    };

    private MagicAimPreview preview;
    private PlayerHealth playerHealth;
    private UiManager uiManager;
    private float nextUiScan;
    private float nextHealthScan;
    private int selectedSlot = -1;
    private bool aiming;

    public bool IsAiming => aiming;

    internal Key CancelKeyForTests => cancelKey;

    /// <summary>Для тестов камеры: переключает состояние прицела без ввода.</summary>
    internal void SetAimingForTests(bool value)
    {
        aiming = value;
        if (!value) selectedSlot = -1;
    }
    public int SelectedSlot => selectedSlot;

    public AbilityData SelectedAbility =>
        abilitySystem != null && selectedSlot >= 0 ? abilitySystem.GetAbility(selectedSlot) : null;

    private void Awake()
    {
        // InputSystem Key.Escape == 60; сырой 0/None в старых префабах чиним на Escape.
        if (cancelKey == Key.None) cancelKey = Key.Escape;
        ResolveReferences();
        EnsurePreview();
    }

    /// <summary>
    /// Отменяет прицел по Esc до открытия паузы. Возвращает true, если прицел был активен.
    /// </summary>
    public bool TryCancelAim()
    {
        if (!aiming) return false;
        ExitAim();
        return true;
    }

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        ExitAim();
    }

    private void Update()
    {
        ResolveReferences();
        if (HudPointerMode.BlocksCombatInput)
        {
            if (aiming) ExitAim();
            return;
        }

        if (abilitySystem == null)
        {
            if (aiming) ExitAim();
            return;
        }

        if (Keyboard.current == null && InputRemapManager.Instance == null)
        {
            if (aiming) ExitAim();
            return;
        }

        if (Time.timeScale <= 0f)
        {
            if (aiming) ExitAim();
            return;
        }

        if (ShouldBlockInput())
        {
            if (aiming) ExitAim();
            return;
        }

        if (!aiming)
        {
            if (WasActionPressed(InputActionIds.Aim, aimKey) && HasAimableAbility())
                EnterAim();
            return;
        }

        HandleSlotSelection();
        UpdateSelectionIfInvalid();

        if (WasPressed(cancelKey) || WasActionPressed(InputActionIds.Aim, aimKey))
        {
            ExitAim();
            return;
        }

        bool attackPressed = InputRemapManager.Instance != null
            ? InputRemapManager.Instance.GetKeyDown(InputActionIds.Attack)
            : (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
        if (attackPressed && !IsPointerOverUi())
            CastSelected();
    }

    private static bool IsPointerOverUi()
    {
        return UnityEngine.EventSystems.EventSystem.current != null &&
               UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
    }

    private void LateUpdate()
    {
        // Камера обновляется в LateUpdate: прицел должен считаться после неё.
        if (aiming) UpdatePreview();
    }

    /// <summary>Режим перекрывает обычные 1–5, поэтому AbilitySystem молчит.</summary>
    private void EnterAim()
    {
        int first = FindFirstAimableSlot();
        if (first < 0) return;

        EnsurePreview();
        if (preview == null) return;

        selectedSlot = first;
        aiming = true;

        if (abilitySystem != null) abilitySystem.InputSuppressed = true;
        if (playerController != null)
        {
            playerController.SuppressAttackInput = true;
            playerController.ClearAttackBuffer();
        }

        preview.SetVisible(true);
        UpdatePreview();
    }

    private void ExitAim()
    {
        // Без раннего выхода: сброс флагов обязан произойти, даже если
        // aiming уже false, но ввод остался подавленным после смены оружия/сцены.
        aiming = false;
        selectedSlot = -1;

        if (abilitySystem != null) abilitySystem.InputSuppressed = false;
        if (playerController != null) playerController.SuppressAttackInput = false;
        if (preview != null) preview.Hide();
    }

    private void HandleSlotSelection()
    {
        for (int i = 0; i < AbilitySystem.SlotCount; i++)
        {
            Key key = SlotKeys[i];
            if (!WasActionPressed(InputActionIds.Ability(i), key)) continue;

            AbilityData ability = abilitySystem.GetAbility(i);
            if (ability == null || ability.type != AbilityType.Magic) continue;
            if (MagicSpellSpec.ResolveAimMode(ability.delivery) == MagicAimMode.None) continue;

            selectedSlot = i;
            UpdatePreview();
            break;
        }
    }

    private void UpdateSelectionIfInvalid()
    {
        if (!aiming) return;

        AbilityData ability = SelectedAbility;
        if (ability == null || ability.type != AbilityType.Magic ||
            MagicSpellSpec.ResolveAimMode(ability.delivery) == MagicAimMode.None)
        {
            int next = FindFirstAimableSlot();
            if (next < 0) ExitAim();
            else
            {
                selectedSlot = next;
                UpdatePreview();
            }
        }
    }

    private void CastSelected()
    {
        if (!aiming || selectedSlot < 0 || abilitySystem == null) return;
        abilitySystem.ActivateAbility(selectedSlot);
    }

    /// <summary>Выбор слота из UI во время прицеливания. Возвращает false, если слот не магический.</summary>
    public bool SelectSlot(int slot)
    {
        if (!aiming || abilitySystem == null) return false;
        if (slot < 0 || slot >= AbilitySystem.SlotCount) return false;

        AbilityData ability = abilitySystem.GetAbility(slot);
        if (ability == null || ability.type != AbilityType.Magic) return false;
        if (MagicSpellSpec.ResolveAimMode(ability.delivery) == MagicAimMode.None) return false;

        selectedSlot = slot;
        UpdatePreview();
        return aiming;
    }

    private void UpdatePreview()
    {
        if (!aiming) return;

        AbilityData ability = SelectedAbility;
        if (ability == null)
        {
            ExitAim();
            return;
        }

        EnsurePreview();
        if (preview == null)
        {
            ExitAim();
            return;
        }

        Vector3 aimPoint = abilitySystem.ResolveAimPoint(ability);
        MagicSpellSpec spec = abilitySystem.BuildSpellSpec(ability, aimPoint);

        bool canCast = abilitySystem.CanActivateAbility(selectedSlot, out string reason);
        string status = canCast ? "ЛКМ — каст   ·   Q — отмена" : reason;

        preview.Show(spec, ability, status, canCast);
    }

    private bool HasAimableAbility() => FindFirstAimableSlot() >= 0;

    private int FindFirstAimableSlot()
    {
        if (abilitySystem == null) return -1;

        for (int i = 0; i < AbilitySystem.SlotCount; i++)
        {
            AbilityData ability = abilitySystem.GetAbility(i);
            if (ability == null || ability.type != AbilityType.Magic) continue;
            if (MagicSpellSpec.ResolveAimMode(ability.delivery) == MagicAimMode.None) continue;
            return i;
        }

        return -1;
    }

    internal bool ShouldBlockInputForTests() => ShouldBlockInput();

    /// <summary>Меню, пауза, панель культивации и смерть закрывают прицел.</summary>
    private bool ShouldBlockInput()
    {
        if (HudPointerMode.BlocksCombatInput) return true;

        if (uiManager == null && Time.unscaledTime >= nextUiScan)
        {
            nextUiScan = Time.unscaledTime + 1f;
            uiManager = FindFirstObjectByType<UiManager>();
        }

        if (uiManager != null && uiManager.IsOpen) return true;

        if (CultivationUIRoot.Instance != null && CultivationUIRoot.Instance.IsInputBlocked) return true;
        if (playerController != null && playerController.IsMeditationLocked) return true;

        if (playerHealth == null && Time.unscaledTime >= nextHealthScan)
        {
            nextHealthScan = Time.unscaledTime + 1f;
            playerHealth = playerController != null
                ? playerController.GetComponent<PlayerHealth>()
                : GetComponent<PlayerHealth>();
        }

        return playerHealth != null && playerHealth.IsDead;
    }

    private void ResolveReferences()
    {
        if (abilitySystem == null) abilitySystem = GetComponent<AbilitySystem>();
        if (playerController == null) playerController = GetComponent<PlayerController>();
    }

    private void EnsurePreview()
    {
        if (preview != null) return;

        preview = GetComponent<MagicAimPreview>();
        if (preview == null) preview = gameObject.AddComponent<MagicAimPreview>();
    }

    private static bool WasPressed(Key key)
    {
        return key != Key.None && Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
    }

    private static bool WasActionPressed(string actionId, Key fallbackKey)
    {
        InputRemapManager remap = InputRemapManager.Instance;
        if (remap != null) return remap.GetKeyDown(actionId);
        return WasPressed(fallbackKey);
    }

    /// <summary>Проверка для тестов: доступные слоты и корректный выбор первого.</summary>
    internal int FindFirstAimableSlotForTests() => FindFirstAimableSlot();
}
