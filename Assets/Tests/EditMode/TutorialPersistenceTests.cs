using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// Проверки сохранения обучения: захват/восстановление шага и отметок,
/// флаг отказа от авто-старта и честные тексты карточек.
/// </summary>
public class TutorialPersistenceTests
{
    private static TutorialStepDefinition MakeStep(string title, TutorialRequirement requirement = TutorialRequirement.None)
    {
        return new TutorialStepDefinition("Раздел", title, "Текст шага", "Цель шага", requirement);
    }

    private static TutorialProgress MakeProgress()
    {
        return new TutorialProgress(new[]
        {
            MakeStep("Интро"),
            MakeStep("Движение", TutorialRequirement.Move),
            MakeStep("Финал")
        });
    }

    [Test]
    public void CaptureAndParse_RoundTripsStepCompletedAndFinished()
    {
        TutorialProgress progress = MakeProgress();
        progress.Open();
        Assert.That(progress.TryAdvance(out _, out _), Is.True);

        Assert.That(progress.MarkCurrentComplete(), Is.True);

        TutorialSaveState state = TutorialPersistence.Capture(progress, dismissed: false);
        Assert.That(state.currentIndex, Is.EqualTo(1));
        Assert.That(state.finished, Is.False);
        Assert.That(state.dismissed, Is.False);
        Assert.That(state.completed[1], Is.True);
        Assert.That(state.completed[0], Is.False);

        string json = TutorialPersistence.Serialize(state);
        TutorialSaveState parsed;
        Assert.That(TutorialPersistence.TryParse(json, out parsed), Is.True);
        Assert.That(parsed.version, Is.EqualTo(TutorialPersistence.CurrentVersion));
        Assert.That(parsed.currentIndex, Is.EqualTo(1));
        Assert.That(parsed.finished, Is.False);
        Assert.That(parsed.completed[1], Is.True);

        // Завершение последнего шага выставляет finished и запрещает авто-старт.
        progress.SkipCurrent();
        progress.TryAdvance(out _, out _);
        Assert.That(progress.TryAdvance(out _, out _), Is.True);
        Assert.That(progress.IsFinished, Is.True);

        TutorialSaveState finished = TutorialPersistence.Capture(progress, dismissed: false);
        Assert.That(finished.finished, Is.True);
        Assert.That(finished.dismissed, Is.True, "Завершённое обучение не навязывается повторно.");
        Assert.That(TutorialPersistence.ShouldAutoStart(finished), Is.False);
    }

    [Test]
    public void ClosingTutorial_DoesNotResetProgress_AndReopenRestoresIt()
    {
        TutorialProgress first = MakeProgress();
        first.Open();
        first.TryAdvance(out _, out _);
        first.MarkCurrentComplete();

        // Закрытие (F3/крестик): прогресс сохраняется, но выставляется флаг dismissed.
        TutorialSaveState closed = TutorialPersistence.Capture(first, dismissed: true);
        Assert.That(closed.currentIndex, Is.EqualTo(1));
        Assert.That(closed.completed[1], Is.True);
        Assert.That(closed.dismissed, Is.True);
        Assert.That(TutorialPersistence.ShouldAutoStart(closed), Is.False,
            "После закрытия авто-обучение повторно не запускается.");

        TutorialProgress reopened = MakeProgress();
        bool resumed = TutorialPersistence.RestoreProgress(reopened, closed);
        Assert.That(resumed, Is.True);
        Assert.That(reopened.IsOpen, Is.True);
        Assert.That(reopened.CurrentIndex, Is.EqualTo(1), "Закрытие не сбрасывает текущий шаг.");
        Assert.That(reopened.IsStepCompleted(1), Is.True, "Отметки о выполнении сохраняются.");
    }

    [Test]
    public void ShouldAutoStart_OnlyWhenNotDismissedAndNotFinished()
    {
        Assert.That(TutorialPersistence.ShouldAutoStart(TutorialPersistence.CreateDefault()), Is.True,
            "Новый игрок получает обучение автоматически.");
        Assert.That(TutorialPersistence.ShouldAutoStart(new TutorialSaveState { dismissed = true }), Is.False);
        Assert.That(TutorialPersistence.ShouldAutoStart(new TutorialSaveState { finished = true }), Is.False);
        Assert.That(TutorialPersistence.ShouldAutoStart(new TutorialSaveState { currentIndex = 2 }), Is.True,
            "Прерванное обучение (без флага) продолжается при следующем запуске.");
    }

    [Test]
    public void RestoreProgress_AfterFinish_StartsFreshReplay()
    {
        TutorialProgress progress = MakeProgress();
        var finished = new TutorialSaveState
        {
            currentIndex = 2,
            finished = true,
            dismissed = true,
            completed = new[] { false, true, false }
        };

        bool resumed = TutorialPersistence.RestoreProgress(progress, finished);
        Assert.That(resumed, Is.False, "Завершённое обучение по кнопке начинается заново.");
        Assert.That(progress.IsOpen, Is.True);
        Assert.That(progress.IsFinished, Is.False);
        Assert.That(progress.CurrentIndex, Is.EqualTo(0));
        Assert.That(progress.IsStepCompleted(1), Is.False);
    }

    [Test]
    public void TryParse_InvalidAndLegacyJson_AreHandledSafely()
    {
        TutorialSaveState state;
        Assert.That(TutorialPersistence.TryParse("{ not json", out state), Is.False);
        Assert.That(TutorialPersistence.TryParse(string.Empty, out state), Is.False);

        const string legacy = "{\"currentIndex\":2,\"finished\":false,\"dismissed\":true}";
        Assert.That(TutorialPersistence.TryParse(legacy, out state), Is.True);
        Assert.That(state.version, Is.EqualTo(TutorialPersistence.CurrentVersion));
        Assert.That(state.currentIndex, Is.EqualTo(2));
        Assert.That(state.completed, Is.Not.Null);
        Assert.That(state.dismissed, Is.True);
    }

    [Test]
    public void Content_FirstGoalAndTexts_MatchActualMechanics()
    {
        IReadOnlyList<TutorialStepDefinition> steps = TutorialContent.CreateSteps();
        string allText = string.Empty;
        for (int i = 0; i < steps.Count; i++)
            allText += steps[i].Body + "\n" + steps[i].Objective + "\n";

        Assert.That(steps[0].Body, Does.Contain("соберите траву и совершите первый прорыв"));
        Assert.That(allText, Does.Not.Contain("удерживайтесь 3 секунды"));
        Assert.That(allText, Does.Contain("переживите 3 секунды"));
        Assert.That(allText, Does.Not.Contain("если она подключена"));
        Assert.That(TutorialContent.CreateSteps()[0].ConfirmLabel, Is.EqualTo("Начать"));
    }

    [Test]
    public void Content_MatchesDaoMeditationAltAndSeedUx()
    {
        IReadOnlyList<TutorialStepDefinition> steps = TutorialContent.CreateSteps();
        string allText = string.Empty;
        for (int i = 0; i < steps.Count; i++)
            allText += steps[i].Title + "\n" + steps[i].Body + "\n" + steps[i].Objective + "\n";

        Assert.That(allText, Does.Not.Contain("Промт"));
        Assert.That(allText, Does.Not.Contain("слот 1–5"));
        Assert.That(allText, Does.Not.Contain("Навыки"));
        Assert.That(allText, Does.Contain("Скиллы"));
        Assert.That(allText, Does.Contain("Изучить"));
        Assert.That(allText, Does.Contain("слот 4"));
        Assert.That(allText, Does.Contain("слот 5"));
        Assert.That(allText, Does.Contain("Семена Дао"));
        Assert.That(allText, Does.Contain("60"));
        Assert.That(allText, Does.Contain("Alt"));
        Assert.That(allText, Does.Contain("Забрать"));
        Assert.That(allText, Does.Contain("Срыв Ци"));
        Assert.That(allText, Does.Contain("без штрафа"));
        Assert.That(allText, Does.Contain("Древо Дао"));
    }

    [Test]
    public void Content_ExplainsRetentionLoop()
    {
        IReadOnlyList<TutorialStepDefinition> steps = TutorialContent.CreateSteps();
        string allText = string.Empty;
        int retentionIndex = -1;
        for (int i = 0; i < steps.Count; i++)
        {
            allText += steps[i].Body + "\n" + steps[i].Objective + "\n";
            if (steps[i].Title == "Знамения Небес") retentionIndex = i;
        }

        Assert.That(allText, Does.Contain("Знамения"));
        Assert.That(allText, Does.Contain("Знамение дня"));
        Assert.That(allText, Does.Contain("духовные камни"));
        Assert.That(allText, Does.Contain("Испытания Знамения"));
        Assert.That(allText, Does.Contain("Печать дня"));
        Assert.That(allText, Does.Contain("Лавке Скитальца Дао"));
        Assert.That(allText, Does.Contain("Непрерывность Пути"));
        Assert.That(allText, Does.Contain("20 духовных камней"));

        Assert.That(retentionIndex, Is.GreaterThanOrEqualTo(0), "Карточка «Знамения Небес» должна существовать.");
        Assert.That(retentionIndex, Is.LessThan(14), "Карточка «Знамения Небес» переносится в начало обучения (13-я).");
        Assert.That(steps[retentionIndex - 1].Title, Is.EqualTo("Меню паузы"),
            "Карточка «Знамения Небес» идёт сразу после «Меню паузы».");
        Assert.That(steps[retentionIndex].Body, Does.Contain("чип"));
        Assert.That(steps[retentionIndex].Body, Does.Contain("Alt"));
        Assert.That(steps[retentionIndex].Body, Does.Contain("кнопка «Знамения»"));
    }
}
