using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Область просмотра камеры: подбор клавиатурой обязан видеть только то,
/// что перед игроком, включая лут у ног, и не тянуться к контейнеру за спиной.
/// </summary>
public class LootViewAreaTests
{
    private GameObject cameraHost;
    private GameObject containerHost;
    private LootViewArea area;

    [SetUp]
    public void SetUp()
    {
        cameraHost = new GameObject("ProbeCamera");
        var camera = cameraHost.AddComponent<Camera>();
        cameraHost.transform.position = Vector3.zero;
        cameraHost.transform.rotation = Quaternion.identity;

        containerHost = new GameObject("ProbeContainer");
        containerHost.layer = LootLayer.Index;
        containerHost.AddComponent<WorldLootContainer>();

        var areaHost = new GameObject("ProbeArea");
        area = areaHost.AddComponent<LootViewArea>();

        var serialized = new UnityEditor.SerializedObject(area);
        serialized.FindProperty("viewCamera").objectReferenceValue = camera;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(area.gameObject);
        Object.DestroyImmediate(containerHost);
        Object.DestroyImmediate(cameraHost);
    }

    [Test]
    public void ContainerInFrontOfCamera_IsVisible()
    {
        containerHost.transform.position = new Vector3(0f, 0f, 3f);
        AddLoot();

        area.Refresh();

        Assert.That(area.Visible.Count, Is.EqualTo(1),
            "Контейнер прямо перед камерой обязан попасть в область просмотра.");
    }

    [Test]
    public void ContainerBehindCamera_IsIgnored()
    {
        containerHost.transform.position = new Vector3(0f, 0f, -3f);
        AddLoot();

        area.Refresh();

        Assert.That(area.Visible.Count, Is.EqualTo(0),
            "Контейнер за спиной не должен становиться целью подбора.");
    }

    [Test]
    public void ContainerBeyondViewDistance_IsIgnored()
    {
        containerHost.transform.position = new Vector3(0f, 0f, 60f);
        AddLoot();

        area.Refresh();

        Assert.That(area.Visible.Count, Is.EqualTo(0),
            "Слишком далёкий контейнер не должен попадать в область просмотра.");
    }

    [Test]
    public void ContainerFarSideways_IsIgnored()
    {
        containerHost.transform.position = new Vector3(25f, 0f, 3f);
        AddLoot();

        area.Refresh();

        Assert.That(area.Visible.Count, Is.EqualTo(0),
            "Контейнер далеко в стороне не должен попадать в область просмотра.");
    }

    [Test]
    public void ContainerNearFeetBelowCamera_IsVisible()
    {
        // Лут у ног: близко к камере по глубине и заметно ниже её уровня.
        containerHost.transform.position = new Vector3(1.2f, -1.2f, 1f);
        AddLoot();

        area.Refresh();

        Assert.That(area.Visible.Count, Is.EqualTo(1),
            "Контейнер у ног не должен выпадать из области просмотра.");
    }

    [Test]
    public void ContainerOnNonLootLayer_IsIgnored()
    {
        containerHost.layer = 0;
        containerHost.transform.position = new Vector3(0f, 0f, 3f);
        AddLoot();

        area.Refresh();

        Assert.That(area.Visible.Count, Is.EqualTo(0),
            "Контейнеры ищутся только на слое Loot.");
    }

    [Test]
    public void EmptyContainer_IsIgnored()
    {
        containerHost.transform.position = new Vector3(0f, 0f, 3f);

        area.Refresh();

        Assert.That(area.Visible.Count, Is.EqualTo(0),
            "Пустой контейнер незачем предлагать к подбору.");
    }

    [Test]
    public void NearestContainerComesFirst()
    {
        containerHost.transform.position = new Vector3(0f, 0f, 8f);
        AddLoot();

        var nearHost = new GameObject("ProbeNear");
        try
        {
            nearHost.layer = LootLayer.Index;
            nearHost.AddComponent<WorldLootContainer>();
            nearHost.transform.position = new Vector3(0f, 0f, 2f);
            AddLoot(nearHost);

            area.Refresh();

            Assert.That(area.Visible.Count, Is.EqualTo(2), "Оба контейнера в кадре.");
            Assert.That(area.Visible[0].gameObject.name, Is.EqualTo("ProbeNear"),
                "Ближний контейнер обязан идти первым: клавиатура выбирает его.");
        }
        finally
        {
            Object.DestroyImmediate(nearHost);
        }
    }

    [Test]
    public void Refresh_ThrottlesContainerSearch_AndForceRefreshRebuilds()
    {
        containerHost.transform.position = new Vector3(0f, 0f, 3f);
        AddLoot();

        area.Refresh();
        Assert.That(area.Visible.Count, Is.EqualTo(1));
        Assert.That(area.CacheRebuildCount, Is.EqualTo(1));
        Assert.That(area.RefreshIntervalSeconds, Is.InRange(0.2f, 0.5f),
            "Кэш контейнеров обновляется по таймеру 0.2–0.5 с, а не каждый кадр.");

        // Сдвигаем таймер вперёд: повторные Refresh внутри интервала не вызывают FindObjectsByType.
        FieldInfo nextField = typeof(LootViewArea).GetField("nextRefreshTime",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(nextField, Is.Not.Null);
        nextField.SetValue(area, Time.unscaledTime + 100f);

        area.Refresh();
        area.Refresh();
        Assert.That(area.CacheRebuildCount, Is.EqualTo(1),
            "Повторный Refresh в том же интервале не должен пересобирать кэш контейнеров.");

        area.ForceRefresh();
        Assert.That(area.CacheRebuildCount, Is.EqualTo(2),
            "ForceRefresh пересобирает кэш по требованию.");
        Assert.That(area.Visible.Count, Is.EqualTo(1));
    }

    private void AddLoot(GameObject target = null)
    {
        var host = target != null ? target : containerHost;
        var container = host.GetComponent<WorldLootContainer>();
        container.Add(Item(), 1);
    }

    private static ItemData Item()
    {
        var item = ScriptableObject.CreateInstance<ItemData>();
        item.name = "ProbeItem";
        return item;
    }
}
