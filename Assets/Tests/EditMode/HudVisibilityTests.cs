using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Скрытие HUD в меню (5C-3): таблица правила HudVisibilityRule для всех модальных
/// экранов/режимов и безопасность HudVisibilityController без сцены и HUD.
/// </summary>
public class HudVisibilityTests
{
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
        PauseCoordinator.ResetForTests();
        HudVisibilityController.ResetForTests();
        HudAltModeController.ResetForTests();
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        created.Clear();
        PauseCoordinator.ResetForTests();
        HudVisibilityController.ResetForTests();
        HudAltModeController.ResetForTests();
        Time.timeScale = savedTimeScale;
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private static void AssertHidden(HudVisibilityState state, string label)
    {
        Assert.That(HudVisibilityRule.ShouldShowHud(state), Is.False, "HUD обязан скрыться: " + label);
        Assert.That(HudVisibilityRule.ShouldShowMinimap(state), Is.False, "Миникарта обязана скрыться: " + label);
    }

    [Test]
    public void ClosedGameplay_ShowsHudAndMinimap()
    {
        var state = default(HudVisibilityState);
        Assert.That(HudVisibilityRule.IsMenuOpen(state), Is.False);
        Assert.That(HudVisibilityRule.ShouldShowHud(state), Is.True);
        Assert.That(HudVisibilityRule.ShouldShowMinimap(state), Is.True);
    }

    [Test]
    public void NonMenuOverlays_DoNotHideHud()
    {
        var neutral = new HudVisibilityState
        {
            TutorialCardOpen = true,
            LootPanelOpen = true,
            AltPointerMode = true,
            HoveringLoot = true,
        };

        Assert.That(HudVisibilityRule.ShouldShowHud(neutral), Is.True,
            "Карточка обучения, панель лута и Alt-режим без меню HUD не скрывают.");
        Assert.That(HudVisibilityRule.ShouldShowMinimap(neutral), Is.True);

        // Но при открытом меню HUD всё равно скрывается, даже если карточка/лут/Alt активны.
        neutral.AltPointerMode = true;
        neutral.PauseMenuOpen = true;
        AssertHidden(neutral, "пауза поверх Alt/обучения/лута");
    }

    [Test]
    public void EveryModalScreenOrMode_HidesHudAndMinimap()
    {
        AssertHidden(new HudVisibilityState { PauseMenuOpen = true }, "пауза (UiManager)");
        AssertHidden(new HudVisibilityState { AnyGameMenuPanel = true }, "панель в стеке GameMenuController");
        AssertHidden(new HudVisibilityState { InventoryOpen = true }, "инвентарь");
        AssertHidden(new HudVisibilityState { RetentionOpen = true }, "«Знамения Небес»");
        AssertHidden(new HudVisibilityState { FullMapOpen = true }, "полная карта мира");
        AssertHidden(new HudVisibilityState { CultivationPanelOpen = true }, "панель культивации");
        AssertHidden(new HudVisibilityState { DaoTreeOpen = true }, "древо Дао");
        AssertHidden(new HudVisibilityState { SkillsOpen = true }, "экран скиллов");
        AssertHidden(new HudVisibilityState { AlchemyOpen = true }, "алхимия");
        AssertHidden(new HudVisibilityState { TechniquesOpen = true }, "список техник");
        AssertHidden(new HudVisibilityState { BreakthroughOpen = true }, "прорыв");
        AssertHidden(new HudVisibilityState { DaoSettingsOpen = true }, "«Настройки Дао»");
        AssertHidden(new HudVisibilityState { MeditationScreenOpen = true }, "окно культивации/медитации");
        AssertHidden(new HudVisibilityState { BookReaderOpen = true }, "читалка книг");
        AssertHidden(new HudVisibilityState { Meditating = true }, "процесс медитации");
        AssertHidden(new HudVisibilityState { PauseCoordinatorActive = true }, "PauseCoordinator");
    }

    [Test]
    public void Combinations_StayHiddenUntilAllMenusClosed()
    {
        var state = new HudVisibilityState
        {
            TutorialCardOpen = true,
            LootPanelOpen = true,
            PauseMenuOpen = true,
            InventoryOpen = true,
            Meditating = true,
        };
        AssertHidden(state, "несколько экранов одновременно");

        state.PauseMenuOpen = false;
        AssertHidden(state, "инвентарь + медитация");

        state.InventoryOpen = false;
        state.Meditating = false;
        Assert.That(HudVisibilityRule.ShouldShowHud(state), Is.True,
            "Все меню закрыты — HUD и миникарта возвращаются.");
        Assert.That(HudVisibilityRule.ShouldShowMinimap(state), Is.True);
    }

    [Test]
    public void Controller_WithoutSceneAndHud_DoesNotThrow_AndTracksPauseFlag()
    {
        var host = Track(new GameObject("HudVisibilityProbe"));
        HudVisibilityController controller = host.AddComponent<HudVisibilityController>();

        Assert.DoesNotThrow(() => controller.TickForTests());
        Assert.That(HudVisibilityController.CurrentHudHidden, Is.False,
            "Без открытых меню пустой контроллер не скрывает HUD и не падает.");

        PauseCoordinator.Acquire("HudVisibilityTest");
        controller.TickForTests();
        Assert.That(HudVisibilityController.CurrentHudHidden, Is.True,
            "Активный PauseCoordinator скрывает HUD по правилу.");

        // Уничтожение скрывающего контроллера не должно оставлять HUD скрытым.
        // В EditMode Unity не вызывает OnDestroy у обычных MonoBehaviour, поэтому
        // проверяем сам обработчик жизненного цикла явно (в Play Mode его вызовет Unity).
        var onDestroy = typeof(HudVisibilityController).GetMethod(
            "OnDestroy",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.That(onDestroy, Is.Not.Null);
        onDestroy.Invoke(controller, null);
        Object.DestroyImmediate(host);
        created.Remove(host);
        Assert.That(HudVisibilityController.CurrentHudHidden, Is.False,
            "При уничтожении контроллер сбрасывает скрытие HUD.");

        PauseCoordinator.Release("HudVisibilityTest");
    }

    [Test]
    public void Controller_HidesLootPanel_WhenHudHiddenByMenu()
    {
        var panelHost = Track(new GameObject("HudLootPanelProbe", typeof(RectTransform)));
        LootPanelUI panel = panelHost.AddComponent<LootPanelUI>();
        var containerHost = Track(new GameObject("HudLootContainerProbe"));
        containerHost.layer = LootLayer.Index;
        WorldLootContainer container = containerHost.AddComponent<WorldLootContainer>();
        ItemData item = Track(ScriptableObject.CreateInstance<ItemData>());
        item.name = "HudLootItem";
        container.Add(item, 1);
        panel.Show(container, Vector2.zero);
        Assert.That(panel.IsVisible, Is.True);

        var controllerHost = Track(new GameObject("HudVisibilityLootProbe"));
        HudVisibilityController controller = controllerHost.AddComponent<HudVisibilityController>();
        PauseCoordinator.Acquire("HudVisibilityLootTest");
        controller.TickForTests();
        Assert.That(HudVisibilityController.CurrentHudHidden, Is.True);
        Assert.That(panel.IsVisible, Is.False, "При скрытом HUD панель лута обязана скрыться.");
        PauseCoordinator.Release("HudVisibilityLootTest");
    }

    [Test]
    public void AbilityBar_SetHudHidden_WithoutBuiltPanel_IsSafe()
    {
        var host = Track(new GameObject("AbilityBarHudProbe"));
        AbilityBarUI bar = host.AddComponent<AbilityBarUI>();
        Assert.DoesNotThrow(() => bar.SetHudHidden(true));
        Assert.DoesNotThrow(() => bar.SetHudHidden(false));
        Assert.That(bar.PanelRoot, Is.Null);
    }
}
