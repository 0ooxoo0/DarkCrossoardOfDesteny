using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Результат шага Alt-режима: какие переходы нужно применить к курсору и флагу.</summary>
public struct HudAltTransition
{
    public bool EnterPointer;
    public bool ExitPointer;
    public bool RestoreCursor;
    public bool IsHeld;
    public bool PointerActive;
}

/// <summary>
/// Чистая state-machine удержания Alt: Alt зажат без панелей — свободный курсор;
/// панель открылась при зажатом Alt — режим выключается, панель сама управляет курсором;
/// если панель закрыли, пока Alt всё ещё зажат — режим возвращается; отпустили Alt —
/// прежний захват курсора возвращается, только если не открыта панель.
/// </summary>
public sealed class HudAltModeState
{
    private bool acceptedHold;
    private bool pointerActive;
    private bool suppressedByPanel;

    public bool AcceptedHold => acceptedHold;
    public bool PointerActive => pointerActive;
    public bool SuppressedByPanel => suppressedByPanel;
    public bool IsHeld => acceptedHold;
    public CursorLockMode PreviousLock { get; private set; } = CursorLockMode.Locked;
    public bool PreviousVisible { get; private set; }

    public void Reset()
    {
        acceptedHold = false;
        pointerActive = false;
        suppressedByPanel = false;
        PreviousLock = CursorLockMode.Locked;
        PreviousVisible = false;
    }

    public HudAltTransition Step(bool altHeld, bool blockedInput, bool panelOpen,
        CursorLockMode currentLock, bool currentVisible)
    {
        var result = new HudAltTransition();
        bool blocked = blockedInput || panelOpen;

        if (!altHeld)
        {
            bool hadPointer = pointerActive;
            pointerActive = false;
            suppressedByPanel = false;
            acceptedHold = false;

            if (hadPointer)
            {
                result.ExitPointer = true;
                result.RestoreCursor = !blocked;
            }

            result.IsHeld = false;
            result.PointerActive = false;
            return result;
        }

        if (!acceptedHold)
        {
            if (blocked)
            {
                result.IsHeld = false;
                result.PointerActive = false;
                return result;
            }

            acceptedHold = true;
            suppressedByPanel = false;
            PreviousLock = currentLock;
            PreviousVisible = currentVisible;
            pointerActive = true;
            result.EnterPointer = true;
            result.IsHeld = true;
            result.PointerActive = true;
            return result;
        }

        if (pointerActive && blocked)
        {
            pointerActive = false;
            suppressedByPanel = true;
            result.ExitPointer = true;
            result.IsHeld = true;
            result.PointerActive = false;
            return result;
        }

        if (!pointerActive && !blocked)
        {
            pointerActive = true;
            suppressedByPanel = false;
            result.EnterPointer = true;
            result.IsHeld = true;
            result.PointerActive = true;
            return result;
        }

        result.IsHeld = true;
        result.PointerActive = pointerActive;
        return result;
    }
}

/// <summary>
/// Alt-режим HUD (как в Genshin): удержание LeftAlt/RightAlt освобождает курсор,
/// не ставя игру на паузу, а отпускание возвращает захват, если не открыта панель.
/// Runtime-бутстрап создаётся только в сценах с игроком/AutoMap и не плодит дублей.
/// </summary>
[DefaultExecutionOrder(-300)]
[DisallowMultipleComponent]
public class HudAltModeController : MonoBehaviour
{
    private const string AutoMapSceneName = "AutoMap";

    private static bool isHeld;

    private readonly HudAltModeState state = new HudAltModeState();
    private readonly HudModalProbe modalProbe = new HudModalProbe();

    /// <summary>Alt зажат в принятом режиме (включая паузу панели, открытой из Alt).</summary>
    public static bool IsHeld => isHeld;

    internal HudAltModeState StateForTests => state;

    public static bool IsAltPressedNow()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return false;
        return (keyboard.leftAltKey != null && keyboard.leftAltKey.isPressed) ||
               (keyboard.rightAltKey != null && keyboard.rightAltKey.isPressed);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        Setup(SceneManager.GetActiveScene());
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        isHeld = false;
        HudPointerMode.SetActive(false);
        Setup(scene);
    }

    private static void Setup(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (FindFirstObjectByType<HudAltModeController>(FindObjectsInactive.Include) != null) return;

        bool hasPlayer = FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include) != null;
        if (!hasPlayer && scene.name != AutoMapSceneName) return;

        var go = new GameObject("[Hud Alt Mode]");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<HudAltModeController>();
    }

    private void OnDisable()
    {
        RestoreOnDisable();
    }

    private void OnDestroy()
    {
        RestoreOnDisable();
        modalProbe.Reset();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus) return;
        if (!state.PointerActive && !state.IsHeld) return;

        // Потеря фокуса окна не должна оставлять залипший Alt-режим/курсор.
        HudAltTransition transition = state.Step(false, false, false, Cursor.lockState, Cursor.visible);
        ApplyTransition(transition, applyCursor: true);
    }

    private void RestoreOnDisable()
    {
        if (state.PointerActive)
        {
            Cursor.lockState = state.PreviousLock;
            Cursor.visible = state.PreviousVisible;
        }

        state.Reset();
        isHeld = false;
        HudPointerMode.SetActive(false);
    }

    private void Update()
    {
        bool altHeld = IsAltPressedNow();
        bool blockedInput = IsBlockedByInput();
        bool panelOpen = modalProbe.IsAnyModalOpen() || Time.timeScale <= 0f;

        HudAltTransition transition = state.Step(altHeld, blockedInput, panelOpen,
            Cursor.lockState, Cursor.visible);
        ApplyTransition(transition, applyCursor: true);
    }

    private void ApplyTransition(HudAltTransition transition, bool applyCursor)
    {
        isHeld = transition.IsHeld;
        HudPointerMode.SetActive(transition.PointerActive);

        if (!applyCursor) return;

        if (transition.EnterPointer)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (transition.ExitPointer && transition.RestoreCursor)
        {
            Cursor.lockState = state.PreviousLock;
            Cursor.visible = state.PreviousVisible;
        }
    }

    internal HudAltTransition StepForTests(bool altHeld, bool blockedInput, bool panelOpen,
        CursorLockMode currentLock, bool currentVisible)
    {
        HudAltTransition transition = state.Step(altHeld, blockedInput, panelOpen, currentLock, currentVisible);
        ApplyTransition(transition, applyCursor: false);
        return transition;
    }

    internal static void ResetForTests()
    {
        isHeld = false;
        HudPointerMode.ResetForTests();
    }

    private static bool IsBlockedByInput()
    {
        if (InputRemapManager.IsRebinding) return true;
        if (SettingsSavePrompt.IsOpen) return true;
        return IsTextInputFocused();
    }

    private static bool IsTextInputFocused()
    {
        UnityEngine.EventSystems.EventSystem current = UnityEngine.EventSystems.EventSystem.current;
        if (current == null) return false;

        GameObject selected = current.currentSelectedGameObject;
        if (selected == null || !selected.activeInHierarchy) return false;

        TMP_InputField tmp = selected.GetComponentInParent<TMP_InputField>();
        if (tmp != null && tmp.isFocused) return true;

        InputField legacy = selected.GetComponentInParent<InputField>();
        return legacy != null && legacy.isFocused;
    }
}
