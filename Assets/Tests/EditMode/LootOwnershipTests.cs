using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Лут: слой Loot и trigger-коллайдер, владение панелью между мышью и клавиатурой,
/// повторное открытие по наведению после отвода/отмены подхода и удержание панели
/// при курсоре над ней.
/// </summary>
public class LootOwnershipTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> created = new List<Object>();
    private float savedTimeScale;

    [SetUp]
    public void SetUp()
    {
        savedTimeScale = Time.timeScale;
        LootInteractionRules.CursorLockOverrideForTests = CursorLockMode.None;
        PauseCoordinator.ResetForTests();
        HudVisibilityController.ResetForTests();
    }

    [TearDown]
    public void TearDown()
    {
        PauseCoordinator.ResetForTests();
        HudVisibilityController.ResetForTests();
        Time.timeScale = savedTimeScale;
        LootInteractionRules.CursorLockOverrideForTests = null;
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        created.Clear();
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    [Test]
    public void LootLayer_Exists_AndMasksResolveToLootOnly()
    {
        Assert.That(LayerMask.NameToLayer(LootLayer.Name), Is.GreaterThanOrEqualTo(0),
            "Слой Loot обязан быть в TagManager.");
        Assert.That(LootLayer.Index, Is.GreaterThanOrEqualTo(0));
        Assert.That(LootLayer.Mask, Is.Not.EqualTo(0));

        Assert.That(LootLayer.ResolveMask((LayerMask)(~0)).value, Is.EqualTo(LootLayer.Mask),
            "Старая маска «все слои» должна сводиться к слою Loot.");
        Assert.That(LootLayer.ResolveMask(default).value, Is.EqualTo(LootLayer.Mask),
            "Пустая маска должна сводиться к слою Loot.");

        int custom = 1 << 6;
        Assert.That(LootLayer.ResolveMask((LayerMask)custom).value, Is.EqualTo(custom),
            "Явно заданная маска не должна перезаписываться.");
    }

    [Test]
    public void Prefabs_HaveNoSolidColliders_AndContainerIsSingleLootTrigger()
    {
        GameObject itemEffect = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Effects/ItemEffect.prefab");
        Assert.That(itemEffect, Is.Not.Null, "Не найден ItemEffect.prefab.");
        Assert.That(itemEffect.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0),
            "У визуала предмета не должно быть коллайдера.");

        GameObject containerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scripts/Inventary/Prefabs/WorldLootContainer.prefab");
        Assert.That(containerPrefab, Is.Not.Null, "Не найден WorldLootContainer.prefab.");
        Assert.That(containerPrefab.layer, Is.EqualTo(LootLayer.Index),
            "Контейнер лута обязан лежать на слое Loot.");

        Collider[] colliders = containerPrefab.GetComponentsInChildren<Collider>(true);
        Assert.That(colliders.Length, Is.EqualTo(1),
            "У контейнера лута должен быть ровно один коллайдер.");
        SphereCollider sphere = colliders[0] as SphereCollider;
        Assert.That(sphere, Is.Not.Null, "Коллайдер контейнера должен быть сферой.");
        Assert.That(sphere.isTrigger, Is.True,
            "Коллайдер контейнера обязан быть триггером и не блокировать игрока/снаряды.");
        Assert.That(sphere.radius, Is.InRange(0.55f, 0.65f));
        Assert.That(sphere.center.y, Is.EqualTo(0.4f).Within(0.05f));
    }

    [Test]
    public void Rules_ChooseSingleOwner_ByCursorState()
    {
        Assert.That(LootInteractionRules.ResolveMode(CursorLockMode.Locked, false, true),
            Is.EqualTo(LootInputMode.Keyboard),
            "В Locked-курсоре основной режим — клавиатурный.");
        Assert.That(LootInteractionRules.ResolveMode(CursorLockMode.None, false, true),
            Is.EqualTo(LootInputMode.Pointer),
            "При свободном курсоре и наличии pointer-контроллера владеет мышь.");
        Assert.That(LootInteractionRules.ResolveMode(CursorLockMode.None, false, false),
            Is.EqualTo(LootInputMode.Keyboard),
            "Без pointer-контроллера клавиатура остаётся рабочим фолбэком.");
        Assert.That(LootInteractionRules.ResolveMode(CursorLockMode.None, true, true),
            Is.EqualTo(LootInputMode.None),
            "Во время подхода/открытого инвентаря не должен владеть никто.");
        Assert.That(LootInteractionRules.CanShowHover(null, false, false), Is.False);
        Assert.That(LootInteractionRules.CanShowHover(null, true, true), Is.False);
    }

    [Test]
    public void Keyboard_YieldsToPointer_InFreeCursor_AndOwnsWhenLocked()
    {
        var host = Track(new GameObject("LootOwnerProbe"));
        host.AddComponent<LootPointerController>();
        LootKeyboardController keyboard = host.AddComponent<LootKeyboardController>();

        LootInteractionRules.CursorLockOverrideForTests = CursorLockMode.None;
        Assert.That(keyboard.IsKeyboardActive, Is.False,
            "При свободном курсоре клавиатура уступает pointer-режиму.");

        LootInteractionRules.CursorLockOverrideForTests = CursorLockMode.Locked;
        Assert.That(keyboard.IsKeyboardActive, Is.True,
            "В Locked-курсоре клавиатурный подбор основной.");
    }

    [Test]
    public void LootPanel_IsHiddenByModals_ButNotInAltWithoutMenu()
    {
        Assert.That(LootInteractionRules.IsPanelBlockedByModal(false, false, false, false), Is.False,
            "Alt-режим без открытого меню не скрывает панель лута.");
        Assert.That(LootInteractionRules.IsPanelBlockedByModal(true, false, false, false), Is.True,
            "Скрытый HUD (меню/карта/книга) скрывает и панель лута.");
        Assert.That(LootInteractionRules.IsPanelBlockedByModal(false, true, false, false), Is.True,
            "Пауза скрывает панель лута.");
        Assert.That(LootInteractionRules.IsPanelBlockedByModal(false, false, true, false), Is.True,
            "Любая модальная панель скрывает панель лута.");
        Assert.That(LootInteractionRules.IsPanelBlockedByModal(false, false, false, true), Is.True,
            "Окно медитации скрывает панель лута.");
    }

    [Test]
    public void Pointer_HidesPanel_UnderModalPause_WithoutWaitingForDeltaTime()
    {
        var cameraHost = Track(new GameObject("LootModalCamera"));
        Camera camera = cameraHost.AddComponent<Camera>();
        cameraHost.transform.position = new Vector3(0f, 1f, -5f);

        ItemData item = Track(ScriptableObject.CreateInstance<ItemData>());
        item.name = "LootModalItem";
        var containerHost = Track(new GameObject("LootModalContainer"));
        containerHost.layer = LootLayer.Index;
        WorldLootContainer container = containerHost.AddComponent<WorldLootContainer>();
        container.Add(item, 1);

        var panelHost = Track(new GameObject("LootModalPanel", typeof(RectTransform)));
        LootPanelUI panel = panelHost.AddComponent<LootPanelUI>();
        var playerHost = Track(new GameObject("LootModalPlayer"));
        LootPointerController pointer = playerHost.AddComponent<LootPointerController>();
        pointer.Configure(camera, panel, null, null, null);

        panel.Show(container, Vector2.zero);
        Assert.That(panel.IsVisible, Is.True);

        PauseCoordinator.Acquire("LootModalTest");
        Invoke(pointer, "Update");
        Assert.That(panel.IsVisible, Is.False,
            "Под модальной паузой панель лута скрывается сразу, не дожидаясь hideTimer.");
        PauseCoordinator.Release("LootModalTest");
    }

    [Test]
    public void PointerAndKeyboard_DoNotHideEachOthersPanel()
    {
        var cameraHost = Track(new GameObject("LootOwnerCamera"));
        Camera camera = cameraHost.AddComponent<Camera>();
        cameraHost.transform.position = new Vector3(0f, 1f, -5f);
        cameraHost.transform.rotation = Quaternion.identity;

        ItemData item = Track(ScriptableObject.CreateInstance<ItemData>());
        item.name = "LootOwnerItem";

        var containerHost = Track(new GameObject("LootOwnerContainer"));
        containerHost.layer = LootLayer.Index;
        WorldLootContainer container = containerHost.AddComponent<WorldLootContainer>();
        container.Add(item, 1);
        containerHost.transform.position = Vector3.zero;

        var panelHost = Track(new GameObject("LootOwnerPanel", typeof(RectTransform)));
        LootPanelUI panel = panelHost.AddComponent<LootPanelUI>();

        var playerHost = Track(new GameObject("LootOwnerPlayer"));
        LootPointerController pointer = playerHost.AddComponent<LootPointerController>();
        LootKeyboardController keyboard = playerHost.AddComponent<LootKeyboardController>();

        pointer.Configure(camera, panel, null, null, keyboard);
        keyboard.Configure(null, panel, null, null, null);

        LootInteractionRules.CursorLockOverrideForTests = CursorLockMode.None;

        // Мышь показывает панель и владеет ею.
        Invoke(pointer, "Show", container);
        Assert.That(pointer.IsPointerHovering, Is.True);
        Assert.That(panel.IsVisible, Is.True);

        // Клавиатура уступает владение и не должна гасить чужую панель.
        Invoke(keyboard, "ReleaseSelection");
        Assert.That(panel.IsVisible, Is.True,
            "Клавиатура не должна скрывать панель, которой владеет pointer-режим.");

        // Без pointer-владения клавиатура всё же скрывает свою панель.
        Invoke(pointer, "HideCurrent");
        Assert.That(panel.IsVisible, Is.False);
        panel.Show(container, Vector2.zero);
        Invoke(keyboard, "ReleaseSelection");
        Assert.That(panel.IsVisible, Is.False);
    }

    [Test]
    public void Hover_OpensEveryTime_EvenAfterRecentInteraction_AndKeyboardSuppressionClears()
    {
        ItemData item = Track(ScriptableObject.CreateInstance<ItemData>());
        item.name = "LootHoverItem";

        var containerHost = Track(new GameObject("LootHoverContainer"));
        containerHost.layer = LootLayer.Index;
        WorldLootContainer container = containerHost.AddComponent<WorldLootContainer>();
        container.Add(item, 1);

        var otherHost = Track(new GameObject("LootHoverOther"));
        otherHost.layer = LootLayer.Index;
        WorldLootContainer other = otherHost.AddComponent<WorldLootContainer>();
        other.Add(item, 1);

        var playerHost = Track(new GameObject("LootHoverPlayer"));
        LootPickupController pickup = playerHost.AddComponent<LootPickupController>();
        LootPointerController pointer = playerHost.AddComponent<LootPointerController>();
        LootKeyboardController keyboard = playerHost.AddComponent<LootKeyboardController>();

        // Имитируем недавнее взаимодействие/отмену подхода с тем же контейнером.
        SetAutoProperty(pickup, "LastInteractedContainer", container);
        SetAutoProperty(pickup, "LastInteractionTime", Time.time);

        pointer.Configure(null, null, null, pickup, keyboard);
        keyboard.Configure(null, null, pickup, null, null);

        LootInteractionRules.CursorLockOverrideForTests = CursorLockMode.None;
        Assert.That(pointer.CanShowHover(container), Is.True,
            "Hover по контейнеру обязан открывать панель каждый раз, без reopenDelay.");

        // Автопоказ клавиатуры после подхода подавляется для того же контейнера...
        Invoke(keyboard, "UpdateAutoShowSuppression");
        Assert.That(keyboard.IsAutoShowSuppressed(container), Is.True);
        Assert.That(keyboard.IsAutoShowSuppressed(other), Is.False);

        // ...но сбрасывается движением мыши.
        keyboard.NotifyMouseMoved(new Vector2(5f, 0f));
        Assert.That(keyboard.IsAutoShowSuppressed(container), Is.False,
            "Движение мыши должно снимать подавление автопоказа.");

        // ...и сбрасывается сменой контейнера.
        SetAutoProperty(pickup, "LastInteractionTime", Time.time + 0.01f);
        Invoke(keyboard, "UpdateAutoShowSuppression");
        Assert.That(keyboard.IsAutoShowSuppressed(container), Is.True);
        Invoke(keyboard, "SetSelected", other);
        Assert.That(keyboard.IsAutoShowSuppressed(container), Is.False,
            "Смена выбранного контейнера должна снимать подавление.");
    }

    [Test]
    public void Panel_ContainsScreenPoint_WhenVisible_AndKeepsForPointer()
    {
        ItemData item = Track(ScriptableObject.CreateInstance<ItemData>());
        item.name = "LootPanelItem";

        var containerHost = Track(new GameObject("LootPanelContainer"));
        containerHost.layer = LootLayer.Index;
        WorldLootContainer container = containerHost.AddComponent<WorldLootContainer>();
        container.Add(item, 1);

        var panelHost = Track(new GameObject("LootPanelProbe", typeof(RectTransform)));
        RectTransform rect = panelHost.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(240f, 120f);
        rect.localPosition = new Vector3(100f, 100f, 0f);
        LootPanelUI panel = panelHost.AddComponent<LootPanelUI>();

        Assert.That(panel.ContainsScreenPoint(new Vector2(100f, 100f)), Is.False,
            "Скрытая панель не должна считать себя под курсором.");

        panel.Show(container, new Vector2(100f, 100f));
        Assert.That(panel.IsVisible, Is.True);
        Assert.That(panel.CurrentContainer, Is.SameAs(container));
        Assert.That(panel.ContainsScreenPoint(new Vector2(100f, 100f)), Is.True,
            "Точка внутри панели должна удерживать панель под курсором.");
        Assert.That(panel.ContainsScreenPoint(new Vector2(1000f, 1000f)), Is.False,
            "Точка вне панели не должна считаться наведением на панель.");
        Assert.That(LootInteractionRules.ShouldKeepPanelForPointer(true, true), Is.True);
    }

    private static void Invoke(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, Private);
        Assert.That(method, Is.Not.Null, "Не найден приватный метод " + methodName);
        method.Invoke(target, arguments);
    }

    private static void SetAutoProperty(object target, string propertyName, object value)
    {
        FieldInfo field = target.GetType().GetField("<" + propertyName + ">k__BackingField", Private);
        Assert.That(field, Is.Not.Null, "Не найдено backing-поле свойства " + propertyName);
        field.SetValue(target, value);
    }
}
