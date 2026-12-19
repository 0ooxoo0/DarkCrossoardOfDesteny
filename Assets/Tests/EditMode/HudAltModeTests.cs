using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Alt-режим HUD: чистая state-machine удержания Alt, восстановление курсора,
/// блокировка атаки/прицела/камеры/клавиатурного лута и совместимость с владельцами курсора.
/// </summary>
public class HudAltModeTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> created = new List<Object>();
    private float savedTimeScale;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [SetUp]
    public void SetUp()
    {
        savedTimeScale = Time.timeScale;
        HudAltModeController.ResetForTests();
        PauseCoordinator.ResetForTests();
        LootInteractionRules.CursorLockOverrideForTests = null;
        GameMenuController.CursorSetterForTests = null;
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        created.Clear();
        HudAltModeController.ResetForTests();
        PauseCoordinator.ResetForTests();
        LootInteractionRules.CursorLockOverrideForTests = null;
        GameMenuController.CursorSetterForTests = null;
        Time.timeScale = savedTimeScale;
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    [Test]
    public void PointerMode_StaticFlag_TracksStateAndResets()
    {
        Assert.That(HudPointerMode.IsActive, Is.False);
        Assert.That(HudPointerMode.BlocksCombatInput, Is.False);

        Assert.That(HudPointerMode.SetActive(true), Is.True);
        Assert.That(HudPointerMode.IsActive, Is.True);
        Assert.That(HudPointerMode.WasActivatedThisFrame, Is.True);
        Assert.That(HudPointerMode.BlocksCombatInput, Is.True);
        Assert.That(HudPointerMode.GameplayHotkeysBlocked, Is.True,
            "В Alt-режиме B/Tab/I не должны обрабатываться.");
        Assert.That(HudPointerMode.SetActive(true), Is.False, "Повторная активация — no-op.");

        Assert.That(HudPointerMode.SetActive(false), Is.True);
        Assert.That(HudPointerMode.IsActive, Is.False);

        HudPointerMode.SetMapOverlayActive(true);
        Assert.That(HudPointerMode.IsActive, Is.False);
        Assert.That(HudPointerMode.IsMapOverlayActive, Is.True);
        Assert.That(HudPointerMode.BlocksCombatInput, Is.True,
            "Открытая полная карта тоже блокирует боевой ввод.");
        Assert.That(HudPointerMode.GameplayHotkeysBlocked, Is.True);

        HudPointerMode.ResetForTests();
        Assert.That(HudPointerMode.IsActive, Is.False);
        Assert.That(HudPointerMode.IsMapOverlayActive, Is.False);
    }

    [Test]
    public void StateMachine_HoldEntersPointer_ReleaseRestoresPreviousCursor()
    {
        var state = new HudAltModeState();

        HudAltTransition enter = state.Step(true, false, false, CursorLockMode.Locked, false);
        Assert.That(enter.EnterPointer, Is.True);
        Assert.That(enter.IsHeld, Is.True);
        Assert.That(enter.PointerActive, Is.True);
        Assert.That(enter.ExitPointer, Is.False);
        Assert.That(state.PreviousLock, Is.EqualTo(CursorLockMode.Locked));
        Assert.That(state.PreviousVisible, Is.False);

        HudAltTransition stay = state.Step(true, false, false, CursorLockMode.None, true);
        Assert.That(stay.EnterPointer, Is.False, "Повторный кадр удержания не должен заново входить.");
        Assert.That(stay.ExitPointer, Is.False);
        Assert.That(stay.PointerActive, Is.True);

        HudAltTransition exit = state.Step(false, false, false, CursorLockMode.None, true);
        Assert.That(exit.ExitPointer, Is.True);
        Assert.That(exit.RestoreCursor, Is.True);
        Assert.That(exit.IsHeld, Is.False);
        Assert.That(exit.PointerActive, Is.False);
        Assert.That(state.PointerActive, Is.False);
        Assert.That(state.PreviousLock, Is.EqualTo(CursorLockMode.Locked));
        Assert.That(state.PreviousVisible, Is.False);

        // Если до Alt курсор был свободен — возвращаем именно свободный курсор.
        state.Step(true, false, false, CursorLockMode.None, true);
        HudAltTransition exitFree = state.Step(false, false, false, CursorLockMode.None, true);
        Assert.That(exitFree.RestoreCursor, Is.True);
        Assert.That(state.PreviousLock, Is.EqualTo(CursorLockMode.None));
        Assert.That(state.PreviousVisible, Is.True);
    }

    [Test]
    public void StateMachine_PanelOpenedWhileAltHeld_ForceExits_AndReentersWithOriginalPrevious()
    {
        var state = new HudAltModeState();
        state.Step(true, false, false, CursorLockMode.Locked, false);

        HudAltTransition forced = state.Step(true, false, true, CursorLockMode.None, true);
        Assert.That(forced.ExitPointer, Is.True, "Панель, открытая из Alt, забирает курсор себе.");
        Assert.That(forced.RestoreCursor, Is.False, "Нельзя возвращать Locked поверх открытой панели.");
        Assert.That(forced.IsHeld, Is.True);
        Assert.That(forced.PointerActive, Is.False);
        Assert.That(state.SuppressedByPanel, Is.True);
        Assert.That(state.PreviousLock, Is.EqualTo(CursorLockMode.Locked),
            "Прежнее состояние курсора сохраняется до отпускания Alt.");

        HudAltTransition stillPanel = state.Step(true, false, true, CursorLockMode.None, true);
        Assert.That(stillPanel.ExitPointer, Is.False);
        Assert.That(stillPanel.EnterPointer, Is.False);
        Assert.That(stillPanel.PointerActive, Is.False);

        // Панель закрыли, Alt всё ещё зажат — возвращаемся в Alt-режим.
        HudAltTransition reopen = state.Step(true, false, false, CursorLockMode.None, true);
        Assert.That(reopen.EnterPointer, Is.True);
        Assert.That(reopen.PointerActive, Is.True);
        Assert.That(state.PreviousLock, Is.EqualTo(CursorLockMode.Locked),
            "Повторный вход не должен перезаписывать исходное состояние курсора.");

        // Alt отпустили — восстанавливаем исходный Locked, а не None от панели.
        HudAltTransition release = state.Step(false, false, false, CursorLockMode.None, true);
        Assert.That(release.ExitPointer, Is.True);
        Assert.That(release.RestoreCursor, Is.True);
        Assert.That(state.PreviousLock, Is.EqualTo(CursorLockMode.Locked));
    }

    [Test]
    public void StateMachine_PanelOpenedThenAltReleased_DoesNotTouchCursorPanel()
    {
        var state = new HudAltModeState();
        state.Step(true, false, false, CursorLockMode.Locked, false);
        state.Step(true, false, true, CursorLockMode.None, true);

        HudAltTransition release = state.Step(false, false, true, CursorLockMode.None, true);
        Assert.That(release.ExitPointer, Is.False);
        Assert.That(release.RestoreCursor, Is.False,
            "Alt отпущен, пока панель открыта: курсором распоряжается панель.");
        Assert.That(release.IsHeld, Is.False);
        Assert.That(state.IsHeld, Is.False);
    }

    [Test]
    public void StateMachine_AltOrBlockedInputWhilePanelOpen_DoesNotActivate()
    {
        var state = new HudAltModeState();

        HudAltTransition inPanel = state.Step(true, false, true, CursorLockMode.None, true);
        Assert.That(inPanel.EnterPointer, Is.False);
        Assert.That(inPanel.PointerActive, Is.False);
        Assert.That(inPanel.IsHeld, Is.False,
            "Alt, зажатый при открытом меню, не должен включать Alt-режим.");

        state.Step(false, false, true, CursorLockMode.None, true);

        HudAltTransition blocked = state.Step(true, true, false, CursorLockMode.Locked, false);
        Assert.That(blocked.EnterPointer, Is.False, "Во время ребинда/ввода текста Alt не активируется.");
        Assert.That(blocked.PointerActive, Is.False);
        Assert.That(blocked.IsHeld, Is.False);
    }

    [Test]
    public void Controller_AppliesTransitionsToStaticFlags_AndGameMenuSeesHeldAlt()
    {
        var host = Track(new GameObject("HudAltControllerProbe"));
        HudAltModeController controller = host.AddComponent<HudAltModeController>();

        HudAltTransition enter = controller.StepForTests(true, false, false, CursorLockMode.Locked, false);
        Assert.That(enter.EnterPointer, Is.True);
        Assert.That(HudPointerMode.IsActive, Is.True);
        Assert.That(HudAltModeController.IsHeld, Is.True);
        Assert.That(GameMenuController.CursorRestoreBlockedByAlt, Is.True,
            "Владельцы курсора не должны захватывать мышь, пока Alt зажат.");
        Assert.That(controller.StateForTests.PreviousLock, Is.EqualTo(CursorLockMode.Locked));

        HudAltTransition forced = controller.StepForTests(true, false, true, CursorLockMode.None, true);
        Assert.That(forced.ExitPointer, Is.True);
        Assert.That(HudPointerMode.IsActive, Is.False, "При открытии панели Alt-режим выключается.");
        Assert.That(HudAltModeController.IsHeld, Is.True);
        Assert.That(GameMenuController.CursorRestoreBlockedByAlt, Is.True);

        controller.StepForTests(false, false, true, CursorLockMode.None, true);
        Assert.That(HudAltModeController.IsHeld, Is.False);
        Assert.That(HudPointerMode.IsActive, Is.False);
        Assert.That(GameMenuController.CursorRestoreBlockedByAlt, Is.False);
    }

    [Test]
    public void CombatAndCamera_RespectPointerMode()
    {
        var playerHost = Track(new GameObject("HudAltPlayerProbe"));
        PlayerController player = playerHost.AddComponent<PlayerController>();
        PlayerInteraction interaction = playerHost.AddComponent<PlayerInteraction>();

        Assert.That(player.AttackInputBlockedForTests, Is.False);

        HudPointerMode.SetActive(true);
        Assert.That(player.AttackInputBlockedForTests, Is.True,
            "В Alt-режиме ЛКМ не должен запускать удар.");
        Assert.That(interaction.IsAttackBlockedForTests(), Is.True,
            "Клик по HUD в Alt-режиме не должен превращаться в атаку.");

        HudPointerMode.SetActive(false);
        Assert.That(player.AttackInputBlockedForTests, Is.False);
    }

    [Test]
    public void MagicAim_BlocksAndExitsAim_InAltMode()
    {
        var host = Track(new GameObject("HudAltAimProbe"));
        MagicAimController aim = host.AddComponent<MagicAimController>();

        Assert.That(aim.ShouldBlockInputForTests(), Is.False);

        HudPointerMode.SetActive(true);
        Assert.That(aim.ShouldBlockInputForTests(), Is.True);

        aim.SetAimingForTests(true);
        Invoke(aim, "Update");
        Assert.That(aim.IsAiming, Is.False, "При входе в Alt-режим прицел обязан закрыться.");
    }

    [Test]
    public void CameraLook_ReturnsZero_InAltMode()
    {
        var host = Track(new GameObject("HudAltCameraProbe"));
        BazeCharacterRotation rotation = host.AddComponent<BazeCharacterRotation>();

        HudPointerMode.SetActive(true);
        rotation.ReadLookInput(out float x, out float y);
        Assert.That(x, Is.EqualTo(0f));
        Assert.That(y, Is.EqualTo(0f));
    }

    [Test]
    public void LootKeyboard_YieldsToPointerMode_WhenAltHeld()
    {
        var host = Track(new GameObject("HudAltLootProbe"));
        host.AddComponent<LootPointerController>();
        LootKeyboardController keyboard = host.AddComponent<LootKeyboardController>();

        LootInteractionRules.CursorLockOverrideForTests = CursorLockMode.Locked;
        Assert.That(keyboard.IsKeyboardActive, Is.True, "В обычном Locked-режиме клавиатура активна.");

        HudPointerMode.SetActive(true);
        Assert.That(keyboard.IsKeyboardActive, Is.False,
            "В Alt-режиме курсор свободен: подбор ведёт мышь, а не R/E.");

        HudPointerMode.SetActive(false);
        Assert.That(keyboard.IsKeyboardActive, Is.True);
    }

    [Test]
    public void MapOverlayFlag_AlsoBlocksCombatInput()
    {
        var playerHost = Track(new GameObject("HudAltMapPlayerProbe"));
        PlayerController player = playerHost.AddComponent<PlayerController>();

        HudPointerMode.SetMapOverlayActive(true);
        Assert.That(player.AttackInputBlockedForTests, Is.True,
            "На открытой полной карте клики по кнопкам не должны бить.");
        HudPointerMode.SetMapOverlayActive(false);
        Assert.That(player.AttackInputBlockedForTests, Is.False);
    }

    [Test]
    public void InventoryClose_AfterMapOrAlt_RestoresCursorOnlyWhenAltReleased()
    {
        var menuHost = Track(new GameObject("InventoryCursorMenuProbe"));
        GameMenuController menu = menuHost.AddComponent<GameMenuController>();
        Invoke(menu, "Awake");

        var inventoryHost = Track(new GameObject("InventoryCursorProbe"));
        var window = new GameObject("InventoryWindowProbe");
        window.transform.SetParent(inventoryHost.transform, false);
        InventoryPanelUI inventory = inventoryHost.AddComponent<InventoryPanelUI>();
        SetField(inventory, "windowRoot", window);
        SetField(inventory, "pauseWhileOpen", false);

        var applied = new List<CursorLockMode>();
        GameMenuController.CursorSetterForTests = (mode, visible) =>
        {
            applied.Add(mode);
            Assert.That(visible, Is.False, "После закрытия инвентаря курсор должен быть скрыт.");
        };

        // 1) Инвентарь открыт с полной карты/Alt (курсор уже свободен), карта закрылась,
        // Alt не зажат: закрытие обязано вернуть захват курсора, а не старый None.
        HudPointerMode.SetMapOverlayActive(true);
        inventory.Open();
        HudPointerMode.SetMapOverlayActive(false);
        inventory.Close();

        Assert.That(inventory.IsOpen, Is.False);
        Assert.That(applied, Is.Not.Empty, "Закрытие инвентаря должно вернуть захват курсора.");
        Assert.That(applied, Has.All.EqualTo(CursorLockMode.Locked),
            "Без зажатого Alt курсор после инвентаря обязан стать Locked, а не None.");
        foreach (CursorLockMode mode in applied)
            Assert.That(mode, Is.EqualTo(CursorLockMode.Locked));

        // 2) Alt всё ещё зажат: курсор остаётся свободным до отпускания Alt.
        applied.Clear();
        var altHost = Track(new GameObject("InventoryCursorAltProbe"));
        HudAltModeController alt = altHost.AddComponent<HudAltModeController>();
        alt.StepForTests(true, false, false, CursorLockMode.Locked, false);
        Assert.That(GameMenuController.CursorRestoreBlockedByAlt, Is.True);

        inventory.Open();
        inventory.Close();

        Assert.That(applied, Is.Empty,
            "Пока Alt зажат, закрытие инвентаря не должно захватывать курсор.");
        Assert.That(GameMenuController.CursorRestoreBlockedByAlt, Is.True);
    }

    [Test]
    public void InventoryHotkey_IsBlockedInAltAndModals_ButAllowedForTopInventoryAndPause()
    {
        // Alt/карта и окно медитации блокируют I.
        Assert.That(InventoryPanelUI.CanProcessHotkey(false, true, false, false, false, false), Is.False);
        Assert.That(InventoryPanelUI.CanProcessHotkey(false, false, true, false, false, false), Is.False);
        // Другая модальная панель/культивация не даёт открыть инвентарь по I.
        Assert.That(InventoryPanelUI.CanProcessHotkey(false, false, false, true, false, false), Is.False);
        Assert.That(InventoryPanelUI.CanProcessHotkey(false, false, false, false, true, false), Is.False);
        // Обычная игра и открытие из паузы (пауза не входит в anyPanel/cultivationBlocked) разрешены.
        Assert.That(InventoryPanelUI.CanProcessHotkey(false, false, false, false, false, false), Is.True);
        // Закрыть инвентарь по I можно, только когда он верхняя панель.
        Assert.That(InventoryPanelUI.CanProcessHotkey(true, false, false, false, true, true), Is.True);
        Assert.That(InventoryPanelUI.CanProcessHotkey(true, false, false, false, true, false), Is.False);
        Assert.That(InventoryPanelUI.CanProcessHotkey(true, true, false, false, true, true), Is.False);
    }

    [Test]
    public void BookWorldInteractBlocked_WhenMeditating_AndReturnsAfterExit()
    {
        var bookHost = Track(new GameObject("BookBlockProbe"));
        BookRuntimeBootstrap book = bookHost.AddComponent<BookRuntimeBootstrap>();
        var meditationHost = Track(new GameObject("BookBlockMeditationProbe"));
        MeditationController meditation = meditationHost.AddComponent<MeditationController>();
        var backing = typeof(MeditationController).GetField("<IsMeditating>k__BackingField", Private);
        Assert.That(backing, Is.Not.Null);

        PauseCoordinator.ResetForTests();
        backing.SetValue(meditation, false);
        Assert.That(book.IsWorldInteractBlocked(), Is.False,
            "Без медитации/меню подсказка книги не блокируется.");

        backing.SetValue(meditation, true);
        Assert.That(book.IsWorldInteractBlocked(), Is.True,
            "Во время медитации подсказка книги обязана скрываться.");
        backing.SetValue(meditation, false);
        Assert.That(book.IsWorldInteractBlocked(), Is.False,
            "После выхода из медитации подсказка снова доступна.");
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Private);
        Assert.That(field, Is.Not.Null, "Не найдено поле " + name);
        field.SetValue(target, value);
    }

    private static void Invoke(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, Private);
        Assert.That(method, Is.Not.Null, "Не найден метод " + methodName);
        method.Invoke(target, arguments);
    }
}
