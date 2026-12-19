using System.Collections.Generic;
using System.Reflection;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки стека паузы панелей, правила ручной остановки медитации
/// и скрытого по умолчанию отладочного HUD.
/// </summary>
public class UiPauseStackTests
{
    private float savedTimeScale = 1f;

    [SetUp]
    public void SetUp()
    {
        savedTimeScale = Time.timeScale;
        PauseCoordinator.ResetForTests();
    }

    [TearDown]
    public void TearDown()
    {
        PauseCoordinator.ResetForTests();
        Time.timeScale = savedTimeScale;
    }

    [Test]
    public void EmptyStack_IsNotPaused_AndIgnoresRemovals()
    {
        var stack = new PauseStack();

        Assert.That(stack.IsPaused, Is.False);
        Assert.That(stack.Count, Is.EqualTo(0));
        Assert.That(stack.Top, Is.Null);
        Assert.That(stack.Remove("CultivationUI"), Is.False);
        Assert.That(stack.Remove(null), Is.False);
        Assert.That(stack.Push(null), Is.False);
        Assert.That(stack.Push(""), Is.False);
        Assert.That(stack.RemoveTop(out string owner), Is.False);
        Assert.That(owner, Is.Null);
    }

    [Test]
    public void ParentAndChild_CloseChild_StillPaused_CloseParent_Resumes()
    {
        var stack = new PauseStack();

        Assert.That(stack.Push("CultivationUI"), Is.True);
        Assert.That(stack.Push("SkillListUI"), Is.True);
        Assert.That(stack.IsPaused, Is.True);
        Assert.That(stack.Top, Is.EqualTo("SkillListUI"));

        Assert.That(stack.Remove("SkillListUI"), Is.True);
        Assert.That(stack.IsPaused, Is.True, "Родитель всё ещё открыт — пауза сохраняется.");
        Assert.That(stack.Top, Is.EqualTo("CultivationUI"));

        Assert.That(stack.Remove("CultivationUI"), Is.True);
        Assert.That(stack.IsPaused, Is.False, "Последний владелец закрыт — можно возобновлять.");
    }

    [Test]
    public void ParentClosedWhileChildOpen_DoesNotResumeUntilChildClosed()
    {
        var stack = new PauseStack();
        stack.Push("CultivationUI");
        stack.Push("DaoTreeUI");

        Assert.That(stack.Remove("CultivationUI"), Is.True);
        Assert.That(stack.IsPaused, Is.True, "Дочерний оверлей не даёт игре пойти под ним.");
        Assert.That(stack.Top, Is.EqualTo("DaoTreeUI"));

        Assert.That(stack.Remove("DaoTreeUI"), Is.True);
        Assert.That(stack.IsPaused, Is.False);
    }

    [Test]
    public void RepeatedPushAndRemove_AreIdempotent()
    {
        var stack = new PauseStack();

        Assert.That(stack.Push("CultivationUI"), Is.True);
        Assert.That(stack.Push("CultivationUI"), Is.False, "Повторный захват тем же владельцем — no-op.");
        Assert.That(stack.Count, Is.EqualTo(1));

        Assert.That(stack.Remove("CultivationUI"), Is.True);
        Assert.That(stack.Remove("CultivationUI"), Is.False, "Повторное закрытие безопасно.");
        Assert.That(stack.IsPaused, Is.False);
    }

    [Test]
    public void RemoveTop_ReturnsTopOwnerInOrder()
    {
        var stack = new PauseStack();
        stack.Push("CultivationUI");
        stack.Push("SkillListUI");
        stack.Push("DaoTreeUI");

        Assert.That(stack.RemoveTop(out string first), Is.True);
        Assert.That(first, Is.EqualTo("DaoTreeUI"));
        Assert.That(stack.RemoveTop(out string second), Is.True);
        Assert.That(second, Is.EqualTo("SkillListUI"));
        Assert.That(stack.Count, Is.EqualTo(1));
    }

    [Test]
    public void PauseCoordinator_HoldsPauseUntilLastOwnerReleases()
    {
        Time.timeScale = 1f;

        Assert.That(PauseCoordinator.Acquire("CultivationUI"), Is.True);
        Assert.That(Time.timeScale, Is.EqualTo(0f));

        Assert.That(PauseCoordinator.Acquire("SkillListUI"), Is.True);
        Assert.That(Time.timeScale, Is.EqualTo(0f));

        Assert.That(PauseCoordinator.Release("SkillListUI"), Is.True);
        Assert.That(Time.timeScale, Is.EqualTo(0f), "Родительская панель ещё держит паузу.");

        Assert.That(PauseCoordinator.Release("CultivationUI"), Is.True);
        Assert.That(PauseCoordinator.IsPaused, Is.False);
        if (!PauseCoordinator.IsExternalPauseActive())
            Assert.That(Time.timeScale, Is.EqualTo(1f), "Игра возобновляется после последнего владельца.");

        Assert.That(PauseCoordinator.Release("CultivationUI"), Is.False);
    }

    [Test]
    public void RetentionPanel_Close_ReleasesOnce_AndKeepsPauseForOtherOwner()
    {
        Time.timeScale = 1f;

        Assert.That(PauseCoordinator.Acquire("RetentionPanelUI"), Is.True);
        Assert.That(PauseCoordinator.Acquire("CultivationUI"), Is.True);
        Assert.That(Time.timeScale, Is.EqualTo(0f));
        Assert.That(PauseCoordinator.CanResumeGameplay(), Is.False);

        // Закрытие панели удержания по Esc/крестику снимает только её владельца.
        Assert.That(PauseCoordinator.Release("RetentionPanelUI"), Is.True);
        Assert.That(PauseCoordinator.IsPaused, Is.True);
        Assert.That(PauseCoordinator.Owners.Contains("CultivationUI"), Is.True);
        Assert.That(PauseCoordinator.CanResumeGameplay(), Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(0f),
            "Пока другой владелец держит паузу, timeScale не должен становиться 1.");

        // Повторное закрытие безопасно и не сбрасывает чужую паузу.
        Assert.That(PauseCoordinator.Release("RetentionPanelUI"), Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(0f));

        Assert.That(PauseCoordinator.Release("CultivationUI"), Is.True);
        Assert.That(PauseCoordinator.IsPaused, Is.False);
        Assert.That(PauseCoordinator.CanResumeGameplay(), Is.EqualTo(!PauseCoordinator.IsExternalPauseActive()));
        if (!PauseCoordinator.IsExternalPauseActive())
            Assert.That(Time.timeScale, Is.EqualTo(1f), "После последнего владельца игра возобновляется.");
    }

    [Test]
    public void ManualStop_PenalizesOutsideSafeZone_AndIsSoftInside()
    {
        Assert.That(MeditationController.ManualStopAppliesPenalty(true), Is.False,
            "В безопасной зоне ручная остановка мягкая.");
        Assert.That(MeditationController.ManualStopAppliesPenalty(false), Is.True,
            "Вне зоны ручная остановка (B/кнопка) даёт штраф.");
    }

    [Test]
    public void MeditationScreenUI_IsModalPauseOwner_BlocksPlayerInput_AndReleasesOnClose()
    {
        const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        Time.timeScale = 1f;
        PauseCoordinator.ResetForTests();
        var menuHost = new GameObject("MeditationModalMenuProbe");
        var screenHost = new GameObject("MeditationModalScreenProbe");
        var playerHost = new GameObject("MeditationModalPlayerProbe");
        try
        {
            GameMenuController menu = menuHost.AddComponent<GameMenuController>();
            MethodInfo awake = typeof(GameMenuController).GetMethod("Awake", privateInstance);
            Assert.That(awake, Is.Not.Null);
            awake.Invoke(menu, null);

            MeditationScreenUI screen = screenHost.AddComponent<MeditationScreenUI>();
            PlayerController player = playerHost.AddComponent<PlayerController>();
            PlayerBlockController block = playerHost.AddComponent<PlayerBlockController>();
            FieldInfo blockField = typeof(PlayerController).GetField("blockController", privateInstance);
            Assert.That(blockField, Is.Not.Null);
            blockField.SetValue(player, block);

            Assert.That(MeditationScreenUI.AnyOpen, Is.False);
            player.SetMoveInputForTests(new Vector2(0f, 1f));
            player.HandleMovementForTests();
            Assert.That(player.CurrentSpeedForTests, Is.GreaterThan(0f), "Без окна игрок набирает скорость.");

            screen.Open();
            Assert.That(screen.IsOpen, Is.True);
            Assert.That(MeditationScreenUI.AnyOpen, Is.True);
            Assert.That(PauseCoordinator.IsPaused, Is.True);
            Assert.That(PauseCoordinator.Owners.Contains("MeditationScreenUI"), Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0f), "Окно медитации ставит паузу.");
            Assert.That(menu.IsAnyPanelOpen, Is.True, "Окно входит в стек Esc.");
            Assert.That(menu.IsTopPanel(screenHost), Is.True);
            Assert.That(player.AttackInputBlockedForTests, Is.True, "Атака заблокирована окном.");
            Assert.That(player.TryJump(), Is.False);
            Assert.That(player.TryDodge(), Is.False);
            Assert.That(player.TryAttack(), Is.False);

            player.SetMoveInputForTests(new Vector2(0f, 1f));
            player.HandleMovementForTests();
            Assert.That(player.CurrentSpeedForTests, Is.EqualTo(0f), "Движение заблокировано окном медитации.");

            // Esc-путь (закрытие верхней панели) снимает окно, паузу и стек.
            menu.CloseTopPanel();
            Assert.That(screen.IsOpen, Is.False);
            Assert.That(MeditationScreenUI.AnyOpen, Is.False);
            Assert.That(PauseCoordinator.IsPaused, Is.False);
            if (!PauseCoordinator.IsExternalPauseActive())
                Assert.That(Time.timeScale, Is.EqualTo(1f), "После закрытия окна пауза снимается.");
            Assert.That(menu.IsAnyPanelOpen, Is.False);
            Assert.That(player.AttackInputBlockedForTests, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(menuHost);
            Object.DestroyImmediate(screenHost);
            Object.DestroyImmediate(playerHost);
            PauseCoordinator.ResetForTests();
            Time.timeScale = 1f;
        }
    }

    [Test]
    public void MeditationScreen_StartButton_ClosesModalThenStartsMeditation()
    {
        const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        Time.timeScale = 1f;
        PauseCoordinator.ResetForTests();

        var host = new GameObject("MeditationActionProbe");
        var realmObject = ScriptableObject.CreateInstance<CultivationRealm>();
        var pathObject = ScriptableObject.CreateInstance<DaoPath>();
        var screenHost = new GameObject("MeditationActionScreenProbe");
        var menuHost = new GameObject("MeditationActionMenuProbe");
        try
        {
            CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
            realmObject.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
                new List<string>());
            cultivation.Initialize(new List<CultivationRealm> { realmObject }, 0, 1, 100, 1.45f, 0.35f);
            QiComponent qi = host.AddComponent<QiComponent>();
            qi.Configure(100f, 1f, true);
            DaoSystem dao = host.AddComponent<DaoSystem>();
            pathObject.Setup(DaoType.Sword, "Путь Меча", string.Empty, string.Empty, Color.white, 4, null,
                new List<TechniqueData>());
            dao.Initialize(new List<DaoPath> { pathObject }, cultivation, true,
                new List<DaoType> { DaoType.Sword }, 10, 1);
            MeditationController meditation = host.AddComponent<MeditationController>();
            meditation.Initialize(cultivation, dao, qi, 1f, 15, 2, 6f, 3f);

            GameMenuController menu = menuHost.AddComponent<GameMenuController>();
            typeof(GameMenuController).GetMethod("Awake", privateInstance).Invoke(menu, null);

            MeditationScreenUI screen = screenHost.AddComponent<MeditationScreenUI>();
            typeof(MeditationScreenUI).GetField("meditation", privateInstance).SetValue(screen, meditation);
            typeof(MeditationScreenUI).GetField("cultivation", privateInstance).SetValue(screen, cultivation);

            screen.Open();
            Assert.That(PauseCoordinator.IsPaused, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0f));

            MethodInfo toggle = typeof(MeditationScreenUI).GetMethod("ToggleMeditation", privateInstance);
            Assert.That(toggle, Is.Not.Null);
            toggle.Invoke(screen, null);

            Assert.That(screen.IsOpen, Is.False, "Кнопка «Медитировать» закрывает окно.");
            Assert.That(MeditationScreenUI.AnyOpen, Is.False);
            Assert.That(PauseCoordinator.IsPaused, Is.False, "Пауза окна снимается перед медитацией.");
            if (!PauseCoordinator.IsExternalPauseActive())
                Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(meditation.IsMeditating, Is.True, "После закрытия окна медитация запускается.");
            meditation.ExitMeditation();
        }
        finally
        {
            Object.DestroyImmediate(screenHost);
            Object.DestroyImmediate(menuHost);
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(realmObject);
            Object.DestroyImmediate(pathObject);
            PauseCoordinator.ResetForTests();
            Time.timeScale = 1f;
        }
    }

    [Test]
    public void WorldDebugHUD_IsHiddenByDefault_AndTogglesByF9Action()
    {
        var host = new GameObject("DebugHudTest");
        try
        {
            var hud = host.AddComponent<WorldDebugHUD>();
            Assert.That(hud.IsVisible, Is.False, "Отладочный HUD не должен быть виден по умолчанию.");
            hud.ToggleVisibility();
            Assert.That(hud.IsVisible, Is.True, "F9 включает HUD для разработчика.");
            hud.ToggleVisibility();
            Assert.That(hud.IsVisible, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }
}
