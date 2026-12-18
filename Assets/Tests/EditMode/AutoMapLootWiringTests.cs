using DarkCrossroad.Movement;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки рантайм-подключения подбора лута в AutoMap: синтетическая иерархия
/// Player/Inventory/LootPanelUI/LootKeyboardController/LootViewArea/камера должна
/// получить недостающие компоненты и связи, а повторный вызов — не создавать дублей.
/// </summary>
public class AutoMapLootWiringTests
{
    private GameObject playerHost;
    private GameObject cameraHost;
    private GameObject panelHost;
    private GameObject inventoryPanelHost;

    private PlayerController player;
    private Inventory inventory;
    private BaseMove mover;
    private LootKeyboardController keyboard;
    private LootViewArea viewArea;
    private LootPanelUI panel;
    private InventoryPanelUI inventoryPanel;
    private Camera viewCamera;

    [SetUp]
    public void SetUp()
    {
        playerHost = new GameObject("LootWiringPlayer");
        player = playerHost.AddComponent<PlayerController>();
        inventory = playerHost.AddComponent<Inventory>();
        mover = playerHost.AddComponent<BaseMove>();
        viewArea = playerHost.AddComponent<LootViewArea>();
        keyboard = playerHost.AddComponent<LootKeyboardController>();

        cameraHost = new GameObject("LootWiringCamera");
        viewCamera = cameraHost.AddComponent<Camera>();

        panelHost = new GameObject("LootWiringPanel");
        panel = panelHost.AddComponent<LootPanelUI>();

        inventoryPanelHost = new GameObject("LootWiringInventoryPanel");
        inventoryPanel = inventoryPanelHost.AddComponent<InventoryPanelUI>();
    }

    [TearDown]
    public void TearDown()
    {
        if (inventoryPanelHost != null) Object.DestroyImmediate(inventoryPanelHost);
        if (panelHost != null) Object.DestroyImmediate(panelHost);
        if (cameraHost != null) Object.DestroyImmediate(cameraHost);
        if (playerHost != null) Object.DestroyImmediate(playerHost);
    }

    [Test]
    public void Wire_AddsMissingControllers_LinksExistingUi_AndIsIdempotent()
    {
        Assert.That(AutoMapLootBootstrap.Wire(player, inventory, panel, inventoryPanel,
            keyboard, viewArea, viewCamera), Is.True);

        LootPickupController pickup = playerHost.GetComponent<LootPickupController>();
        LootPointerController pointer = playerHost.GetComponent<LootPointerController>();
        Assert.That(pickup, Is.Not.Null, "На игрока должен добавиться LootPickupController.");
        Assert.That(pointer, Is.Not.Null, "На игрока должен добавиться LootPointerController.");

        Assert.That(ReadRef<Inventory>(pickup, "inventory"), Is.SameAs(inventory));
        Assert.That(ReadRef<BaseMove>(pickup, "mover"), Is.SameAs(mover));

        Assert.That(ReadRef<Camera>(pointer, "playerCamera"), Is.SameAs(viewCamera));
        Assert.That(ReadRef<LootPanelUI>(pointer, "panel"), Is.SameAs(panel));
        Assert.That(ReadRef<InventoryPanelUI>(pointer, "inventoryPanel"), Is.SameAs(inventoryPanel));
        Assert.That(ReadRef<LootPickupController>(pointer, "pickupController"), Is.SameAs(pickup));
        Assert.That(ReadRef<LootKeyboardController>(pointer, "keyboardController"), Is.SameAs(keyboard));

        Assert.That(ReadRef<LootViewArea>(keyboard, "viewArea"), Is.SameAs(viewArea));
        Assert.That(ReadRef<LootPanelUI>(keyboard, "panel"), Is.SameAs(panel));
        Assert.That(ReadRef<LootPickupController>(keyboard, "pickupController"), Is.SameAs(pickup));
        Assert.That(ReadRef<InventoryPanelUI>(keyboard, "inventoryPanel"), Is.SameAs(inventoryPanel));
        Assert.That(ReadRef<PlayerController>(keyboard, "playerController"), Is.SameAs(player));

        Assert.That(ReadRef<Inventory>(panel, "inventory"), Is.SameAs(inventory));
        Assert.That(ReadRef<LootPickupController>(panel, "pickupController"), Is.SameAs(pickup));
        Assert.That(ReadRef<Camera>(viewArea, "viewCamera"), Is.SameAs(viewCamera));
        Assert.That(pointer.RayMask.value, Is.EqualTo(LootLayer.Mask),
            "Луч указателя должен искать контейнеры только на слое Loot.");
        Assert.That(viewArea.ContainerMask.value, Is.EqualTo(LootLayer.Mask),
            "Область просмотра должна собирать контейнеры только со слоя Loot.");

        // Повторный вызов не создаёт дублей и сохраняет существующие компоненты.
        Assert.That(AutoMapLootBootstrap.Wire(player, inventory, panel, inventoryPanel,
            keyboard, viewArea, viewCamera), Is.True);
        Assert.That(playerHost.GetComponents<LootPickupController>().Length, Is.EqualTo(1));
        Assert.That(playerHost.GetComponents<LootPointerController>().Length, Is.EqualTo(1));
        Assert.That(playerHost.GetComponents<LootKeyboardController>().Length, Is.EqualTo(1));
        Assert.That(playerHost.GetComponents<LootViewArea>().Length, Is.EqualTo(1));
        Assert.That(ReadRef<LootPickupController>(panel, "pickupController"),
            Is.SameAs(playerHost.GetComponent<LootPickupController>()));
    }

    [Test]
    public void Wire_WithoutPlayer_ReturnsFalse_WithoutExceptions()
    {
        Assert.That(AutoMapLootBootstrap.Wire(null, null, null, null, null, null, null), Is.False);
    }

    [Test]
    public void Wire_WithoutPanel_ReturnsFalse_AndDoesNotAddPickupController()
    {
        Assert.That(AutoMapLootBootstrap.Wire(player, inventory, null, inventoryPanel,
            keyboard, viewArea, viewCamera), Is.False);
        Assert.That(playerHost.GetComponent<LootPickupController>(), Is.Null);
        Assert.That(playerHost.GetComponent<LootPointerController>(), Is.Null);
    }

    private static T ReadRef<T>(Object target, string fieldName) where T : Object
    {
        var serialized = new UnityEditor.SerializedObject(target);
        var property = serialized.FindProperty(fieldName);
        Assert.That(property, Is.Not.Null, "Поле не найдено: " + fieldName);
        return property.objectReferenceValue as T;
    }
}
