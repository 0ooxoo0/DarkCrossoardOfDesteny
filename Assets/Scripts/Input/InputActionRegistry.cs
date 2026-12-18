using System.Collections.Generic;
using UnityEngine;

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
