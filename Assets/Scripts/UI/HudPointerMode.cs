using UnityEngine;

/// <summary>
/// Глобальный флаг Alt-режима свободного курсора HUD: пока он активен,
/// мышь не крутит камеру и не запускает атаку/каст, а клики принадлежат HUD.
/// Отдельный флаг полной карты нужен, чтобы бой был заблокирован и на экране карты,
/// даже когда Alt уже отпущен.
/// </summary>
public static class HudPointerMode
{
    private static bool active;
    private static bool mapOverlayActive;
    private static int activatedFrame = -1;

    /// <summary>Активен ли Alt-режим свободного курсора.</summary>
    public static bool IsActive => active;

    /// <summary>Открыта ли полная карта, которая сама владеет свободным курсором.</summary>
    public static bool IsMapOverlayActive => mapOverlayActive;

    /// <summary>Активирован ли Alt-режим именно в этом кадре.</summary>
    public static bool WasActivatedThisFrame => active && activatedFrame == Time.frameCount;

    /// <summary>Клики сейчас принадлежат HUD/карте, а не бою (Alt-режим или полная карта).</summary>
    public static bool BlocksCombatInput => active || mapOverlayActive;

    /// <summary>В Alt-режиме/на карте небоевые хоткеи (Tab/B/I) не обрабатываются.</summary>
    public static bool GameplayHotkeysBlocked => BlocksCombatInput;

    /// <summary>Включает/выключает Alt-режим. Возвращает true, если состояние изменилось.</summary>
    public static bool SetActive(bool value)
    {
        if (active == value) return false;
        active = value;
        activatedFrame = value ? Time.frameCount : -1;
        return true;
    }

    internal static void SetMapOverlayActive(bool value)
    {
        mapOverlayActive = value;
    }

    public static void ResetForTests()
    {
        active = false;
        mapOverlayActive = false;
        activatedFrame = -1;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnLoad() => ResetForTests();
}
