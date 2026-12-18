using System;
using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// Проверки логики обучения: полнота контента, переходы, пропуск, завершение и сброс.
/// UI и сцена здесь не нужны — проверяется чистая машина состояний.
/// </summary>
public class TutorialTests
{
    private static TutorialStepDefinition MakeStep(string title, TutorialRequirement requirement = TutorialRequirement.None,
        TutorialLeaveAction leave = TutorialLeaveAction.None, string confirm = null)
    {
        return new TutorialStepDefinition("Section", title, "Body", null, requirement, leave, confirm);
    }

    private static TutorialProgress MakeProgress()
    {
        return new TutorialProgress(new[]
        {
            MakeStep("Intro"),
            MakeStep("Move", TutorialRequirement.Move, TutorialLeaveAction.None, "Start"),
            MakeStep("Outro")
        });
    }

    [Test]
    public void Content_HasFullCoverage_AndValidFields()
    {
        IReadOnlyList<TutorialStepDefinition> steps = TutorialContent.CreateSteps();
        Assert.That(steps, Is.Not.Null);
        Assert.That(steps.Count, Is.GreaterThanOrEqualTo(15));

        var titles = new HashSet<string>();
        var requirements = new HashSet<TutorialRequirement>();

        for (int i = 0; i < steps.Count; i++)
        {
            TutorialStepDefinition step = steps[i];
            Assert.That(step, Is.Not.Null, "Step " + i + " is null");
            Assert.That(step.Section, Is.Not.Null.And.Not.Empty, "Section is empty at " + i);
            Assert.That(step.Title, Is.Not.Null.And.Not.Empty, "Title is empty at " + i);
            Assert.That(step.Body, Is.Not.Null.And.Not.Empty, "Body is empty at " + i);
            Assert.That(step.Objective, Is.Not.Null.And.Not.Empty, "Objective is empty at " + i);
            Assert.That(titles.Add(step.Title), Is.True, "Duplicate title: " + step.Title);

            requirements.Add(step.Requirement);
            if (step.IsInformational)
                Assert.That(step.Requirement, Is.EqualTo(TutorialRequirement.None));
        }

        Assert.That(requirements, Does.Contain(TutorialRequirement.None));
        foreach (TutorialRequirement requirement in Enum.GetValues(typeof(TutorialRequirement)))
        {
            if (requirement == TutorialRequirement.None) continue;
            Assert.That(requirements, Does.Contain(requirement), "Missing requirement coverage: " + requirement);
        }

        Assert.That(steps[0].IsInformational, Is.True);
        Assert.That(steps[steps.Count - 1].IsInformational, Is.True);
        Assert.That(steps[0].ConfirmLabel, Is.EqualTo("Начать"));
    }

    [Test]
    public void Constructor_RejectsInvalidArguments()
    {
        Assert.Throws<ArgumentNullException>(() => new TutorialProgress(null));
        Assert.Throws<ArgumentException>(() => new TutorialProgress(new TutorialStepDefinition[0]));
        Assert.Throws<ArgumentException>(() => new TutorialStepDefinition("", "T", "B", "O"));
        Assert.Throws<ArgumentException>(() => new TutorialStepDefinition("S", "", "B", "O"));
        Assert.Throws<ArgumentException>(() => new TutorialStepDefinition("S", "T", "", "O"));
    }

    [Test]
    public void InformationalStep_HasDefaultObjectiveAndLabel()
    {
        var step = new TutorialStepDefinition("S", "T", "B", null);
        Assert.That(step.IsInformational, Is.True);
        Assert.That(step.Objective, Is.Not.Null.And.Not.Empty);
        Assert.That(step.ConfirmLabel, Is.EqualTo("Понятно"));
    }

    [Test]
    public void Open_StartsFromFirstStep_AndResetsProgress()
    {
        TutorialProgress progress = MakeProgress();
        progress.Open();

        Assert.That(progress.IsOpen, Is.True);
        Assert.That(progress.IsFinished, Is.False);
        Assert.That(progress.CurrentIndex, Is.EqualTo(0));
        Assert.That(progress.CurrentStep.Title, Is.EqualTo("Intro"));
        Assert.That(progress.IsCurrentComplete, Is.True);
        Assert.That(progress.Progress01, Is.EqualTo(1f / 3f).Within(0.001f));
    }

    [Test]
    public void Advance_IsBlockedUntilActionCompleted()
    {
        TutorialProgress progress = MakeProgress();
        progress.Open();

        Assert.That(progress.TryAdvance(out TutorialStepDefinition left, out TutorialStepDefinition next), Is.True);
        Assert.That(left.Title, Is.EqualTo("Intro"));
        Assert.That(next.Title, Is.EqualTo("Move"));
        Assert.That(progress.CurrentIndex, Is.EqualTo(1));
        Assert.That(progress.IsCurrentComplete, Is.False);

        Assert.That(progress.TryAdvance(out _, out _), Is.False);
        Assert.That(progress.CurrentIndex, Is.EqualTo(1));

        Assert.That(progress.MarkCurrentComplete(), Is.True);
        Assert.That(progress.MarkCurrentComplete(), Is.False);
        Assert.That(progress.IsCurrentComplete, Is.True);

        Assert.That(progress.TryAdvance(out left, out next), Is.True);
        Assert.That(left.Title, Is.EqualTo("Move"));
        Assert.That(next.Title, Is.EqualTo("Outro"));
        Assert.That(progress.CurrentIndex, Is.EqualTo(2));
        Assert.That(progress.Progress01, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void SkipCurrent_CompletesActionableStep_AndAdvances()
    {
        TutorialProgress progress = MakeProgress();
        progress.Open();
        progress.TryAdvance(out _, out _);

        Assert.That(progress.SkipCurrent(), Is.True);
        Assert.That(progress.IsCurrentComplete, Is.True);
        Assert.That(progress.TryAdvance(out _, out TutorialStepDefinition next), Is.True);
        Assert.That(next.Title, Is.EqualTo("Outro"));
    }

    [Test]
    public void AdvancingFromLastStep_FinishesAndCloses()
    {
        TutorialProgress progress = MakeProgress();
        progress.Open();
        progress.TryAdvance(out _, out _);
        progress.SkipCurrent();
        progress.TryAdvance(out _, out _);

        Assert.That(progress.TryAdvance(out TutorialStepDefinition left, out TutorialStepDefinition next), Is.True);
        Assert.That(left.Title, Is.EqualTo("Outro"));
        Assert.That(next, Is.Null);
        Assert.That(progress.IsOpen, Is.False);
        Assert.That(progress.IsFinished, Is.True);
        Assert.That(progress.CurrentStep, Is.Null);
        Assert.That(progress.IsCurrentComplete, Is.False);
    }

    [Test]
    public void GoBack_PreservesCompletion_AndStopsAtFirstStep()
    {
        TutorialProgress progress = MakeProgress();
        progress.Open();
        progress.TryAdvance(out _, out _);
        progress.MarkCurrentComplete();
        progress.TryAdvance(out _, out _);

        Assert.That(progress.GoBack(), Is.True);
        Assert.That(progress.CurrentIndex, Is.EqualTo(1));
        Assert.That(progress.IsStepCompleted(1), Is.True);
        Assert.That(progress.IsCurrentComplete, Is.True);

        Assert.That(progress.GoBack(), Is.True);
        Assert.That(progress.CurrentIndex, Is.EqualTo(0));
        Assert.That(progress.IsStepCompleted(0), Is.False);
        Assert.That(progress.IsCurrentComplete, Is.True);
        Assert.That(progress.GoBack(), Is.False);
    }

    [Test]
    public void Reopen_AfterFinish_ResetsAllMarks()
    {
        TutorialProgress progress = MakeProgress();
        progress.Open();
        progress.TryAdvance(out _, out _);
        progress.MarkCurrentComplete();
        progress.TryAdvance(out _, out _);
        progress.TryAdvance(out _, out _);
        Assert.That(progress.IsFinished, Is.True);

        progress.Open();
        Assert.That(progress.IsOpen, Is.True);
        Assert.That(progress.IsFinished, Is.False);
        Assert.That(progress.CurrentIndex, Is.EqualTo(0));
        Assert.That(progress.IsStepCompleted(1), Is.False);
    }

    [Test]
    public void ClosedProgress_RejectsNavigationAndMarks()
    {
        TutorialProgress progress = MakeProgress();

        Assert.That(progress.TryAdvance(out _, out _), Is.False);
        Assert.That(progress.MarkCurrentComplete(), Is.False);
        Assert.That(progress.SkipCurrent(), Is.False);
        Assert.That(progress.GoBack(), Is.False);
        Assert.That(progress.CurrentStep, Is.Null);
    }
}
