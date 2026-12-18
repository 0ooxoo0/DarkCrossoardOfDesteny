/// <summary>
/// Состояние экранов/режимов для правила видимости игрового HUD.
/// Поля-исключения (карточка обучения, панель лута, Alt-режим) сами HUD не скрывают.
/// </summary>
public struct HudVisibilityState
{
    public bool PauseMenuOpen;
    public bool AnyGameMenuPanel;
    public bool InventoryOpen;
    public bool RetentionOpen;
    public bool FullMapOpen;
    public bool CultivationPanelOpen;
    public bool DaoTreeOpen;
    public bool SkillsOpen;
    public bool AlchemyOpen;
    public bool TechniquesOpen;
    public bool BreakthroughOpen;
    public bool DaoSettingsOpen;
    public bool MeditationScreenOpen;
    public bool BookReaderOpen;
    public bool Meditating;
    public bool PauseCoordinatorActive;

    // Не считаются модальными меню и не скрывают HUD сами по себе.
    public bool TutorialCardOpen;
    public bool LootPanelOpen;
    public bool AltPointerMode;
    public bool HoveringLoot;
}

/// <summary>
/// Чистое правило скрытия игрового HUD: он пропадает при любом открытом меню/панели,
/// на полной карте и во время медитации, но остаётся в обычной игре, в Alt-режиме,
/// под карточкой обучения и панелью подбора лута (если не открыто другое меню).
/// </summary>
public static class HudVisibilityRule
{
    public static bool IsMenuOpen(in HudVisibilityState state)
    {
        return state.PauseMenuOpen ||
               state.AnyGameMenuPanel ||
               state.InventoryOpen ||
               state.RetentionOpen ||
               state.FullMapOpen ||
               state.CultivationPanelOpen ||
               state.DaoTreeOpen ||
               state.SkillsOpen ||
               state.AlchemyOpen ||
               state.TechniquesOpen ||
               state.BreakthroughOpen ||
               state.DaoSettingsOpen ||
               state.MeditationScreenOpen ||
               state.BookReaderOpen ||
               state.Meditating ||
               state.PauseCoordinatorActive;
    }

    public static bool ShouldShowHud(in HudVisibilityState state)
    {
        return !IsMenuOpen(state);
    }

    public static bool ShouldShowMinimap(in HudVisibilityState state)
    {
        return !IsMenuOpen(state);
    }
}
