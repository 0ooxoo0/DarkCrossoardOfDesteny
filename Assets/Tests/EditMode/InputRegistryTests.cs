using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// Проверки реестра действий ввода: ассет в Resources обязан быть валидным и полным,
/// менеджер должен видеть все игровые действия, а старый/частичный реестр — дополняться
/// значениями по умолчанию без сброса уже заданных привязок.
/// </summary>
public class InputRegistryTests
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly string[] ExpectedIds =
    {
        InputActionIds.MoveForward,
        InputActionIds.MoveBack,
        InputActionIds.MoveLeft,
        InputActionIds.MoveRight,
        InputActionIds.Jump,
        InputActionIds.Sprint,
        InputActionIds.Dodge,
        InputActionIds.Attack,
        InputActionIds.Block,
        InputActionIds.Interact,
        InputActionIds.Aim,
        InputActionIds.Ability1,
        InputActionIds.Ability2,
        InputActionIds.Ability3,
        InputActionIds.Ability4,
        InputActionIds.Ability5,
        InputActionIds.Inventory,
        InputActionIds.Map,
        InputActionIds.TechniquePanel,
        InputActionIds.Meditation,
        InputActionIds.LootTakeAll,
        InputActionIds.LootTakeOne,
        InputActionIds.LootNext,
        InputActionIds.LootPrev,
        InputActionIds.Zoom,
        InputActionIds.Look
    };

    private static readonly string[] GameplayActions =
    {
        InputActionIds.Attack,
        InputActionIds.MoveForward,
        InputActionIds.Block,
        InputActionIds.Aim,
        InputActionIds.Ability1,
        InputActionIds.Ability2,
        InputActionIds.Ability3,
        InputActionIds.Ability4,
        InputActionIds.Ability5,
        InputActionIds.Meditation,
        InputActionIds.LootTakeAll,
        InputActionIds.LootTakeOne,
        InputActionIds.LootNext,
        InputActionIds.LootPrev,
        InputActionIds.TechniquePanel,
        InputActionIds.Map
    };

    private GameObject host;
    private InputActionRegistry partialRegistry;

    [TearDown]
    public void TearDown()
    {
        InputRemapManager.RegistryOverride = null;
        if (host != null)
        {
            UnityEngine.Object.DestroyImmediate(host);
            host = null;
        }

        if (partialRegistry != null)
        {
            UnityEngine.Object.DestroyImmediate(partialRegistry);
            partialRegistry = null;
        }
    }

    [Test]
    public void ResourceAsset_Loads_AndContainsEveryDefaultActionWithoutDuplicates()
    {
        InputActionRegistry asset = Resources.Load<InputActionRegistry>("InputActionRegistry");
        Assert.That(asset, Is.Not.Null, "Resources/InputActionRegistry.asset не загружается как InputActionRegistry.");

        var byId = new Dictionary<string, InputActionDefinition>(StringComparer.Ordinal);
        foreach (InputActionDefinition action in asset.Actions)
        {
            Assert.That(action, Is.Not.Null, "В ассете реестра есть пустой элемент действия.");
            Assert.That(string.IsNullOrWhiteSpace(action.id), Is.False, "У действия пустой id.");
            Assert.That(byId.ContainsKey(action.id), Is.False, "Дублирующийся id действия: " + action.id);
            byId.Add(action.id, action);
        }

        foreach (string id in ExpectedIds)
            Assert.That(byId.ContainsKey(id), Is.True, "В ассете нет действия: " + id);

        InputActionRegistry defaults = InputActionRegistry.CreateDefault();
        try
        {
            Assert.That(asset.Actions.Count, Is.GreaterThanOrEqualTo(defaults.Actions.Count),
                "Ассет должен содержать не меньше действий, чем CreateDefault().");

            foreach (InputActionDefinition expected in defaults.Actions)
            {
                Assert.That(byId.TryGetValue(expected.id, out InputActionDefinition actual), Is.True,
                    "В ассете нет действия по умолчанию: " + expected.id);
                Assert.That(actual.defaultPrimary.IsEmpty, Is.False,
                    "У действия «" + expected.id + "» пустая основная привязка.");
                Assert.That(actual.defaultPrimary.controlPath, Is.EqualTo(expected.defaultPrimary.controlPath),
                    "Основная привязка «" + expected.id + "» расходится с CreateDefault().");
                Assert.That(actual.defaultSecondary.controlPath ?? string.Empty,
                    Is.EqualTo(expected.defaultSecondary.controlPath ?? string.Empty),
                    "Дополнительная привязка «" + expected.id + "» расходится с CreateDefault().");
                Assert.That(actual.valueType, Is.EqualTo(expected.valueType),
                    "Тип значения «" + expected.id + "» расходится с CreateDefault().");
                Assert.That(actual.displayName, Is.Not.Null.And.Not.Empty,
                    "У действия «" + expected.id + "» пустая подпись.");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(defaults);
        }
    }

    [Test]
    public void Manager_SeesAllGameplayActions_WithPrimaryBindings()
    {
        InputActionRegistry asset = Resources.Load<InputActionRegistry>("InputActionRegistry");
        InputRemapManager manager = CreateManager(asset);

        foreach (string id in GameplayActions)
        {
            Assert.That(manager.GetDefinition(id), Is.Not.Null, "InputRemapManager не видит действие: " + id);
            InputChord primary = manager.GetBinding(id, InputBindingSlot.Primary);
            Assert.That(primary.IsEmpty, Is.False, "У действия «" + id + "» нет основной привязки.");
        }

        Assert.That(manager.GetBinding(InputActionIds.Attack, InputBindingSlot.Primary).controlPath,
            Is.EqualTo("<Mouse>/leftButton"));
        Assert.That(manager.GetBinding(InputActionIds.Block, InputBindingSlot.Primary).controlPath,
            Is.EqualTo("<Mouse>/rightButton"));
        Assert.That(manager.GetBinding(InputActionIds.Aim, InputBindingSlot.Primary).controlPath,
            Is.EqualTo("<Keyboard>/q"));
        Assert.That(manager.GetBinding(InputActionIds.Ability(0), InputBindingSlot.Primary).controlPath,
            Is.EqualTo("<Keyboard>/1"));
        Assert.That(manager.GetDefinition(InputActionIds.Ability(0)).id, Is.EqualTo(InputActionIds.Ability1));
    }

    [Test]
    public void Manager_MergesDefaultsIntoEmptyRegistry()
    {
        partialRegistry = ScriptableObject.CreateInstance<InputActionRegistry>();

        LogAssert.Expect(LogType.Warning, new Regex("не хватает действий"));
        InputRemapManager manager = CreateManager(partialRegistry);

        foreach (string id in ExpectedIds)
        {
            Assert.That(manager.GetDefinition(id), Is.Not.Null,
                "При пустом реестре менеджер обязан добавить действие по умолчанию: " + id);
            Assert.That(manager.GetBinding(id, InputBindingSlot.Primary).IsEmpty, Is.False,
                "У добавленного действия «" + id + "» нет основной привязки.");
        }
    }

    [Test]
    public void Manager_MergesMissingDefaults_WithoutResettingExistingBindings()
    {
        partialRegistry = ScriptableObject.CreateInstance<InputActionRegistry>();
        List<InputActionDefinition> actions = GetRegistryActions(partialRegistry);
        actions.Add(new InputActionDefinition(
            InputActionIds.Attack,
            "Атака",
            "Бой",
            "<Keyboard>/f",
            "<Keyboard>/g"));

        LogAssert.Expect(LogType.Warning, new Regex("не хватает действий"));
        InputRemapManager manager = CreateManager(partialRegistry);

        Assert.That(manager.GetDefinition(InputActionIds.Attack), Is.Not.Null);
        Assert.That(manager.GetBinding(InputActionIds.Attack, InputBindingSlot.Primary).controlPath,
            Is.EqualTo("<Keyboard>/f"), "Существующая привязка не должна сбрасываться при мерже.");
        Assert.That(manager.GetBinding(InputActionIds.Attack, InputBindingSlot.Secondary).controlPath,
            Is.EqualTo("<Keyboard>/g"), "Существующая вторая привязка не должна сбрасываться при мерже.");
        Assert.That(manager.GetBinding(InputActionIds.MoveForward, InputBindingSlot.Primary).controlPath,
            Is.EqualTo("<Keyboard>/w"), "Недостающее действие должно получить привязку по умолчанию.");
        Assert.That(manager.GetDefinition(InputActionIds.LootTakeAll), Is.Not.Null,
            "Недостающее действие лута должно добавиться из CreateDefault().");
    }

    private InputRemapManager CreateManager(InputActionRegistry registry)
    {
        InputRemapManager.RegistryOverride = registry;
        host = new GameObject("InputRegistryTestsHost");
        InputRemapManager manager = host.AddComponent<InputRemapManager>();
        Invoke(manager, "BuildRegistry");
        return manager;
    }

    private static List<InputActionDefinition> GetRegistryActions(InputActionRegistry registry)
    {
        FieldInfo field = typeof(InputActionRegistry).GetField("actions", PrivateInstance);
        Assert.That(field, Is.Not.Null, "Не найдено поле InputActionRegistry.actions.");
        var list = (List<InputActionDefinition>)field.GetValue(registry);
        Assert.That(list, Is.Not.Null);
        return list;
    }

    private static void Invoke(object target, string methodName)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, PrivateInstance);
        Assert.That(method, Is.Not.Null, "Не найден приватный метод " + methodName);
        method.Invoke(target, null);
    }
}
