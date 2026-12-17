using System;

/// <summary>Действие игрока, которое проверяет шаг обучения.</summary>
public enum TutorialRequirement
{
    None = 0,
    Move,
    Look,
    JumpOrDodge,
    AttackOrBlock,
    Ability,
    MagicAim,
    OpenInventory,
    InventoryAction,
    Loot,
    OpenPause,
    OpenCultivation,
    Meditate
}

/// <summary>Что сделать с открытой панелью/состоянием при переходе к следующему шагу.</summary>
public enum TutorialLeaveAction
{
    None = 0,
    ClosePause,
    CloseInventory,
    CloseCultivation,
    StopMeditation
}

/// <summary>Один шаг обучения: карточка-подсказка и необязательная проверка действия.</summary>
[Serializable]
public sealed class TutorialStepDefinition
{
    public string Section { get; }
    public string Title { get; }
    public string Body { get; }
    public string Objective { get; }
    public TutorialRequirement Requirement { get; }
    public TutorialLeaveAction LeaveAction { get; }

    private readonly string confirmLabelOverride;

    public bool IsInformational => Requirement == TutorialRequirement.None;

    public string ConfirmLabel
    {
        get
        {
            if (!string.IsNullOrEmpty(confirmLabelOverride)) return confirmLabelOverride;
            return IsInformational ? "Понятно" : "Далее";
        }
    }

    public TutorialStepDefinition(string section, string title, string body, string objective,
        TutorialRequirement requirement = TutorialRequirement.None,
        TutorialLeaveAction leaveAction = TutorialLeaveAction.None,
        string confirmLabel = null)
    {
        if (string.IsNullOrWhiteSpace(section)) throw new ArgumentException("Section is required.", nameof(section));
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Title is required.", nameof(title));
        if (string.IsNullOrWhiteSpace(body)) throw new ArgumentException("Body is required.", nameof(body));

        Section = section;
        Title = title;
        Body = body;
        Objective = string.IsNullOrWhiteSpace(objective)
            ? "Справочная карточка — прочитайте и нажмите «Понятно»."
            : objective;
        Requirement = requirement;
        LeaveAction = leaveAction;
        confirmLabelOverride = confirmLabel;
    }
}
