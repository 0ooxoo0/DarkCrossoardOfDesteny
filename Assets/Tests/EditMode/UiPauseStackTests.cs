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
