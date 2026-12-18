using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Декларативное описание действия. Именно здесь, а не в логике менеджера,
/// задаются идентификаторы, подписи и клавиши по умолчанию.
/// </summary>
[Serializable]
public sealed class InputActionDefinition
{
    [Tooltip("Стабильный идентификатор действия. Не меняйте после релиза — он попадает в сохранение.")]
    public string id = "";

    [Tooltip("Подпись для игрока.")]
    public string displayName = "";

    [Tooltip("Группа в списке настроек.")]
    public string category = "Общее";

    [Tooltip("Что читает действие: кнопку, ось или вектор.")]
    public InputValueType valueType = InputValueType.Button;

    [Tooltip("Можно ли переназначать действие из UI.")]
    public bool rebindable = true;

    [Tooltip("Разрешена ли вторая (дополнительная) привязка.")]
    public bool allowSecondary = true;

    [Tooltip("Можно ли использовать Shift/Ctrl/Alt в комбинации.")]
    public bool allowModifiers = true;

    [Tooltip("Можно ли очистить привязку.")]
    public bool allowUnbind = true;

    public InputChord defaultPrimary = new InputChord(string.Empty);
    public InputChord defaultSecondary = new InputChord(string.Empty);

    public InputActionDefinition() { }

    public InputActionDefinition(
        string id,
        string displayName,
        string category,
        string primary,
        string secondary = "",
        InputValueType valueType = InputValueType.Button,
        bool rebindable = true,
        bool allowSecondary = true,
        bool allowModifiers = true,
        bool allowUnbind = true)
    {
        this.id = id;
        this.displayName = displayName;
        this.category = category;
        this.valueType = valueType;
        this.rebindable = rebindable;
        this.allowSecondary = allowSecondary;
        this.allowModifiers = allowModifiers;
        this.allowUnbind = allowUnbind;
        defaultPrimary = new InputChord(primary);
        defaultSecondary = new InputChord(secondary);
    }

    public InputActionDefinition Clone()
    {
        return new InputActionDefinition
        {
            id = id,
            displayName = displayName,
            category = category,
            valueType = valueType,
            rebindable = rebindable,
            allowSecondary = allowSecondary,
            allowModifiers = allowModifiers,
            allowUnbind = allowUnbind,
            defaultPrimary = defaultPrimary.Normalized(),
            defaultSecondary = defaultSecondary.Normalized()
        };
    }

    /// <summary>Проверка описания перед регистрацией в менеджере.</summary>
    public bool IsValid(out string error)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            error = "У действия пустой id.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            error = "У действия «" + id + "» пустое displayName.";
            return false;
        }

        if (valueType != InputValueType.Button && allowSecondary && !string.IsNullOrEmpty(defaultSecondary.controlPath))
        {
            // Для осей вторая привязка не имеет смысла, но это не ошибка —
            // просто предупреждение о неочевидной конфигурации.
            Debug.LogWarning("[InputRemap] У осевого действия «" + id + "» задана вторая привязка.");
        }

        error = null;
        return true;
    }
}

/// <summary>Стабильные id действий, которые читает геймплей.</summary>
public static class InputActionIds
{
    public const string Attack = "Attack";
    public const string Block = "Block";
    public const string Interact = "Interact";
    public const string Aim = "Aim";

    public const string MoveForward = "MoveForward";
    public const string MoveBack = "MoveBack";
    public const string MoveLeft = "MoveLeft";
    public const string MoveRight = "MoveRight";
    public const string Jump = "Jump";
    public const string Sprint = "Sprint";
    public const string Dodge = "Dodge";

    public const string Inventory = "Inventory";
    public const string Map = "Map";
    public const string TechniquePanel = "TechniquePanel";
    public const string Meditation = "Meditation";

    public const string LootTakeAll = "LootTakeAll";
    public const string LootTakeOne = "LootTakeOne";
    public const string LootNext = "LootNext";
    public const string LootPrev = "LootPrev";

    public const string Zoom = "Zoom";
    public const string Look = "Look";

    public const string Ability1 = "Ability1";
    public const string Ability2 = "Ability2";
    public const string Ability3 = "Ability3";
    public const string Ability4 = "Ability4";
    public const string Ability5 = "Ability5";

    private static readonly string[] AbilityIds =
    {
        Ability1, Ability2, Ability3, Ability4, Ability5
    };

    public static string Ability(int index)
    {
        if (index < 0) return Ability1;
        return index < AbilityIds.Length ? AbilityIds[index] : AbilityIds[AbilityIds.Length - 1];
    }
}

/// <summary>
/// Список действий. Можно создать ассет через
/// Assets → Create → Input → Input Action Registry
/// и положить его в Resources/InputActionRegistry, чтобы менеджер подхватил его автоматически.
/// </summary>
[CreateAssetMenu(menuName = "Input/Input Action Registry", fileName = "InputActionRegistry")]
public sealed class InputActionRegistry : ScriptableObject
{
    [SerializeField] private List<InputActionDefinition> actions = new List<InputActionDefinition>();

    public IReadOnlyList<InputActionDefinition> Actions => actions;

    /// <summary>
    /// Набор по умолчанию для этого проекта. Совпадает с клавишами,
    /// которые реально используются в геймплее: движение, бой, способности,
    /// инвентарь, карта и панели культивации.
    /// </summary>
    public static InputActionRegistry CreateDefault()
    {
        var registry = CreateInstance<InputActionRegistry>();

        registry.actions = new List<InputActionDefinition>
        {
            // Движение
            new InputActionDefinition(InputActionIds.MoveForward, "Вперёд", "Движение", "<Keyboard>/w", "<Keyboard>/upArrow"),
            new InputActionDefinition(InputActionIds.MoveBack, "Назад", "Движение", "<Keyboard>/s", "<Keyboard>/downArrow"),
            new InputActionDefinition(InputActionIds.MoveLeft, "Влево", "Движение", "<Keyboard>/a", "<Keyboard>/leftArrow"),
            new InputActionDefinition(InputActionIds.MoveRight, "Вправо", "Движение", "<Keyboard>/d", "<Keyboard>/rightArrow"),
            new InputActionDefinition(InputActionIds.Jump, "Прыжок", "Движение", "<Keyboard>/space"),
            new InputActionDefinition(InputActionIds.Sprint, "Бег", "Движение", "<Keyboard>/leftShift"),
            new InputActionDefinition(InputActionIds.Dodge, "Уклонение", "Движение", "<Keyboard>/leftCtrl"),

            // Бой и способности
            new InputActionDefinition(InputActionIds.Attack, "Атака / каст", "Бой", "<Mouse>/leftButton", "<Keyboard>/enter"),
            new InputActionDefinition(InputActionIds.Block, "Блок", "Бой", "<Mouse>/rightButton", allowSecondary: false),
            new InputActionDefinition(InputActionIds.Interact, "Взаимодействие", "Бой", "<Keyboard>/e"),
            new InputActionDefinition(InputActionIds.Aim, "Магический прицел", "Бой", "<Keyboard>/q", allowSecondary: false),
            new InputActionDefinition(InputActionIds.Ability1, "Способность 1", "Способности", "<Keyboard>/1", "<Keyboard>/numpad1"),
            new InputActionDefinition(InputActionIds.Ability2, "Способность 2", "Способности", "<Keyboard>/2", "<Keyboard>/numpad2"),
            new InputActionDefinition(InputActionIds.Ability3, "Способность 3", "Способности", "<Keyboard>/3", "<Keyboard>/numpad3"),
            new InputActionDefinition(InputActionIds.Ability4, "Способность 4", "Способности", "<Keyboard>/4", "<Keyboard>/numpad4"),
            new InputActionDefinition(InputActionIds.Ability5, "Способность 5", "Способности", "<Keyboard>/5", "<Keyboard>/numpad5"),

            // Интерфейс и мир
            new InputActionDefinition(InputActionIds.Inventory, "Инвентарь", "Интерфейс", "<Keyboard>/i", allowSecondary: false),
            new InputActionDefinition(InputActionIds.Map, "Карта мира", "Интерфейс", "<Keyboard>/m", allowSecondary: false),
            new InputActionDefinition(InputActionIds.TechniquePanel, "Панель техник", "Интерфейс", "<Keyboard>/tab", "<Keyboard>/c"),
            new InputActionDefinition(InputActionIds.Meditation, "Медитация", "Интерфейс", "<Keyboard>/b", allowSecondary: false),
            new InputActionDefinition(InputActionIds.LootTakeAll, "Забрать всё", "Лут", "<Keyboard>/r", allowSecondary: false),
            new InputActionDefinition(InputActionIds.LootTakeOne, "Забрать предмет", "Лут", "<Keyboard>/e", allowSecondary: false),
            new InputActionDefinition(InputActionIds.LootNext, "Следующий лут", "Лут", "<Keyboard>/downArrow", allowSecondary: false),
            new InputActionDefinition(InputActionIds.LootPrev, "Предыдущий лут", "Лут", "<Keyboard>/upArrow", allowSecondary: false),

            // Аналоговые действия — только для чтения, не переназначаются из UI.
            new InputActionDefinition(
                InputActionIds.Zoom, "Приближение", "Камера", "<Mouse>/scroll/y",
                valueType: InputValueType.Axis, rebindable: false, allowSecondary: false),
            new InputActionDefinition(
                InputActionIds.Look, "Обзор", "Камера", "<Mouse>/delta",
                valueType: InputValueType.Vector2, rebindable: false, allowSecondary: false)
        };

        return registry;
    }
}
