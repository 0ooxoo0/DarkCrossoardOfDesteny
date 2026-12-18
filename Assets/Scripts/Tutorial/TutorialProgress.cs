using System;
using System.Collections.Generic;

/// <summary>
/// Чистая логика прохождения обучения: текущий шаг, отметки о выполнении,
/// переходы вперёд/назад, пропуск и завершение. Не зависит от Unity UI и сцены.
/// </summary>
public sealed class TutorialProgress
{
    private readonly TutorialStepDefinition[] steps;
    private readonly bool[] completed;

    public IReadOnlyList<TutorialStepDefinition> Steps => steps;
    public int StepCount => steps.Length;
    public int CurrentIndex { get; private set; }
    public bool IsOpen { get; private set; }
    public bool IsFinished { get; private set; }

    public TutorialStepDefinition CurrentStep
    {
        get
        {
            if (!IsOpen || CurrentIndex < 0 || CurrentIndex >= steps.Length) return null;
            return steps[CurrentIndex];
        }
    }

    public bool IsCurrentComplete
    {
        get
        {
            TutorialStepDefinition step = CurrentStep;
            if (step == null) return false;
            return step.IsInformational || completed[CurrentIndex];
        }
    }

    public float Progress01
    {
        get
        {
            if (steps.Length == 0) return 0f;
            return Math.Min(1f, (CurrentIndex + 1f) / steps.Length);
        }
    }

    public TutorialProgress(IReadOnlyList<TutorialStepDefinition> steps)
    {
        if (steps == null) throw new ArgumentNullException(nameof(steps));
        if (steps.Count == 0) throw new ArgumentException("Tutorial needs at least one step.", nameof(steps));

        this.steps = new TutorialStepDefinition[steps.Count];
        for (int i = 0; i < steps.Count; i++)
        {
            this.steps[i] = steps[i] ?? throw new ArgumentException("Tutorial step cannot be null.", nameof(steps));
        }

        completed = new bool[this.steps.Length];
        CurrentIndex = -1;
    }

    /// <summary>Открывает обучение с первого шага и сбрасывает отметки о выполнении.</summary>
    public void Open()
    {
        IsOpen = true;
        IsFinished = false;
        CurrentIndex = 0;
        Array.Clear(completed, 0, completed.Length);
    }

    /// <summary>
    /// Открывает обучение с сохранённого шага и восстанавливает отметки о выполнении.
    /// Используется для продолжения после закрытия/перезапуска.
    /// </summary>
    public void OpenAt(int index, IReadOnlyList<bool> completedFlags = null)
    {
        IsOpen = true;
        IsFinished = false;
        Array.Clear(completed, 0, completed.Length);

        if (steps.Length == 0)
        {
            CurrentIndex = 0;
            return;
        }

        int clamped = index < 0 ? 0 : (index >= steps.Length ? steps.Length - 1 : index);
        CurrentIndex = clamped;

        if (completedFlags == null) return;
        int count = Math.Min(completed.Length, completedFlags.Count);
        for (int i = 0; i < count; i++)
            completed[i] = completedFlags[i];
    }

    /// <summary>Копия отметок о выполнении шагов для сохранения.</summary>
    public bool[] CopyCompleted()
    {
        var copy = new bool[completed.Length];
        Array.Copy(completed, copy, completed.Length);
        return copy;
    }

    public void Close()
    {
        IsOpen = false;
    }

    /// <summary>Отмечает текущий шаг выполненным. Возвращает true, если отметка новая.</summary>
    public bool MarkCurrentComplete()
    {
        if (!IsOpen || CurrentIndex < 0 || CurrentIndex >= steps.Length) return false;
        if (completed[CurrentIndex]) return false;

        completed[CurrentIndex] = true;
        return true;
    }

    public bool IsStepCompleted(int index)
    {
        return index >= 0 && index < completed.Length && completed[index];
    }

    /// <summary>
    /// Переход вперёд. Разрешён только когда текущий шаг выполнен или справочный.
    /// На последнем шаге закрывает обучение и выставляет IsFinished.
    /// </summary>
    public bool TryAdvance(out TutorialStepDefinition left, out TutorialStepDefinition next)
    {
        left = null;
        next = null;

        if (!IsOpen || !IsCurrentComplete) return false;

        left = CurrentStep;

        if (CurrentIndex >= steps.Length - 1)
        {
            IsOpen = false;
            IsFinished = true;
            return true;
        }

        CurrentIndex++;
        next = CurrentStep;
        return true;
    }

    /// <summary>Помечает текущий шаг выполненным, чтобы его можно было пропустить.</summary>
    public bool SkipCurrent()
    {
        if (!IsOpen) return false;
        if (!IsCurrentComplete) MarkCurrentComplete();
        return true;
    }

    /// <summary>Возвращает на предыдущий шаг, сохраняя отметки о выполнении.</summary>
    public bool GoBack()
    {
        if (!IsOpen || CurrentIndex <= 0) return false;
        CurrentIndex--;
        return true;
    }
}
