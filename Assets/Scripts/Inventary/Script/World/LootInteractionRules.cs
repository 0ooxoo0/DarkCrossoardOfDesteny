using UnityEngine;

/// <summary>
/// Выделенный слой лута и изоляция его от физики игрока/земли.
/// Контейнеры лута живут на слое Loot с одним trigger-коллайдером: их ищут
/// рейкастом по маске Loot, а движение/камера/снаряды их не цепляют.
/// </summary>
public static class LootLayer
{
    public const string Name = "Loot";
    public const int FallbackIndex = 19;
    /// <summary>Маска слоя Loot для инициализаторов полей (NameToLayer нельзя звать в конструкторе MonoBehaviour).</summary>
    public const int FallbackMask = 1 << FallbackIndex;

    public static int Index
    {
        get
        {
            int index = LayerMask.NameToLayer(Name);
            return index >= 0 ? index : FallbackIndex;
        }
    }

    public static int Mask => 1 << Index;

    /// <summary>Нулевая или старая маска «все слои» превращается в маску только слоя Loot.</summary>
    public static LayerMask ResolveMask(LayerMask configured)
    {
        int value = configured.value;
        if (value == 0 || value == ~0) return Mask;
        return configured;
    }

    public static void ApplyTo(GameObject target, bool includeChildren = false)
    {
        if (target == null) return;

        int layer = Index;
        target.layer = layer;
        if (!includeChildren) return;

        Transform root = target.transform;
        for (int i = 0; i < root.childCount; i++)
            ApplyTo(root.GetChild(i).gameObject, true);
    }

    /// <summary>
    /// Слой лута не участвует в физических контактах с игроком, землёй и самим собой.
    /// Рейкасты и Overlap-запросы по явной маске Loot при этом продолжают работать.
    /// </summary>
    public static void ApplyRuntimeIsolation()
    {
        int loot = Index;
        if (loot < 0 || loot > 31) return;

        Physics.IgnoreLayerCollision(loot, 0, true); // Default
        Physics.IgnoreLayerCollision(loot, 7, true); // Player
        Physics.IgnoreLayerCollision(loot, loot, true);
    }
}

/// <summary>Кто сейчас владеет панелью подбора лута.</summary>
public enum LootInputMode
{
    None,
    Keyboard,
    Pointer
}

/// <summary>
/// Чистые правила владения панелью и наведением: без физики и сцены,
/// чтобы их можно было покрыть EditMode-тестами.
/// </summary>
public static class LootInteractionRules
{
    /// <summary>Подмена состояния курсора в EditMode-тестах (в редакторе Cursor.lockState ненадёжен).</summary>
    internal static CursorLockMode? CursorLockOverrideForTests;

    /// <summary>Текущее состояние курсора с учётом тестовой подмены.</summary>
    public static CursorLockMode CurrentCursorLockMode =>
        CursorLockOverrideForTests ?? Cursor.lockState;

    /// <summary>
    /// В Locked-курсоре основной режим — клавиатурный (R/E/стрелки).
    /// При свободном курсоре владение забирает pointer-режим, если контроллер наведения есть.
    /// </summary>
    public static LootInputMode ResolveMode(CursorLockMode lockMode, bool blocked, bool hasPointerController)
    {
        if (blocked) return LootInputMode.None;
        if (lockMode == CursorLockMode.Locked) return LootInputMode.Keyboard;
        return hasPointerController ? LootInputMode.Pointer : LootInputMode.Keyboard;
    }

    /// <summary>
    /// Наведение мышью открывает панель каждый раз после отвода (без таймера reopenDelay).
    /// Блокируют только подход к контейнеру и открытый инвентарь.
    /// </summary>
    public static bool CanShowHover(WorldLootContainer hovered, bool approaching, bool inventoryOpen)
    {
        return hovered != null && !approaching && !inventoryOpen;
    }

    /// <summary>Пока курсор над самой панелью, её нельзя скрывать: игрок идёт к кнопке «Забрать».</summary>
    public static bool ShouldKeepPanelForPointer(bool panelVisible, bool pointerOverPanel)
    {
        return panelVisible && pointerOverPanel;
    }

    /// <summary>
    /// C6-15: панель лута скрывается под любым модальным меню/медитацией/паузой,
    /// но не в Alt-режиме без открытого меню.
    /// </summary>
    public static bool IsPanelBlockedByModal(bool hudHidden, bool pauseOrMenuActive,
        bool gameMenuPanelOpen, bool meditationScreenOpen)
    {
        return hudHidden || pauseOrMenuActive || gameMenuPanelOpen || meditationScreenOpen;
    }

    /// <summary>Текущее состояние модальных экранов для лута (без опоры на Time.deltaTime).</summary>
    public static bool IsModalActiveNow()
    {
        if (HudVisibilityController.CurrentHudHidden) return true;
        if (PauseCoordinator.IsPauseActive()) return true;
        if (MeditationScreenUI.AnyOpen) return true;

        GameMenuController menu = GameMenuController.Instance;
        if (menu != null && (menu.IsAnyPanelOpen || menu.IsPauseOpen)) return true;

        return false;
    }

    /// <summary>
    /// Подавление автопоказа панели после подхода/подбора: только для того же контейнера
    /// и только до истечения reopenDelay. На hover не влияет.
    /// </summary>
    public static bool IsAutoShowSuppressed(WorldLootContainer container,
        WorldLootContainer suppressedContainer, float now, float suppressedUntil)
    {
        return container != null && container == suppressedContainer && now < suppressedUntil;
    }
}
