using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Ввод культивации: новый Input System (как в проекте), с откатом на legacy Input.
/// Escape не используется — его занимает UiManager.
/// </summary>
public static class CultivationInput
{
    /// <summary>Переназначаемое действие с откатом на старую клавишу вне рантайма.</summary>
    public static bool Pressed(string actionId, Key key, KeyCode legacy)
    {
        InputRemapManager remap = InputRemapManager.Instance;
        if (remap != null) return remap.GetKeyDown(actionId);
        return Pressed(key, legacy);
    }

    public static bool Pressed(Key key, KeyCode legacy)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
            return keyboard[key].wasPressedThisFrame;

        try
        {
            return Input.GetKeyDown(legacy);
        }
        catch (System.InvalidOperationException)
        {
            return false;
        }
    }
}
