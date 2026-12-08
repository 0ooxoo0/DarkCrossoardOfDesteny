using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Регистрация построек как препятствий: группа объектов не должна превращаться
/// в одну коробку на сотни метров, иначе игрок оказывается «внутри стены» и статика отключается.
/// </summary>
public class PoiObstacleRegistrationTests
{
    private GameObject _root;

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.DestroyImmediate(_root);
    }

    [Test]
    public void RegisterBuilding_SplitsHugeGroupIntoPerBuildingBoxes()
    {
        _root = new GameObject("Village");
        AddBlock(_root.transform, new Vector3(0f, 1.5f, 0f), new Vector3(4f, 3f, 4f));
        AddBlock(_root.transform, new Vector3(100f, 1.5f, 0f), new Vector3(4f, 3f, 4f));

        var map = new StaticObstacleMap();
        int owner = AddObjectPoiMarker.RegisterBuildingObstacles(map, _root, 0.9f, 0.3f, 30f, 0.5f);

        Assert.That(owner, Is.GreaterThan(0), "У постройки обязан появиться владелец препятствий.");
        Assert.That(map.Overlaps(0f, 0f, 0.1f), Is.True, "Дом слева обязан блокировать.");
        Assert.That(map.Overlaps(100f, 0f, 0.1f), Is.True, "Дом справа обязан блокировать.");
        Assert.That(map.Overlaps(50f, 0f, 0.1f), Is.False,
            "Пространство между домами не должно заливаться одной коробкой на всю деревню.");
    }

    [Test]
    public void RegisterBuilding_SkipsGroundAndFlatDecor()
    {
        _root = new GameObject("Village");
        AddBlock(_root.transform, new Vector3(0f, 1.5f, 0f), new Vector3(4f, 3f, 4f));
        AddBlock(_root.transform, new Vector3(0f, -0.05f, 0f), new Vector3(200f, 0.1f, 200f)); // земля
        AddBlock(_root.transform, new Vector3(10f, 0.01f, 0f), new Vector3(3f, 0.02f, 3f));   // ковёр/декаль

        var map = new StaticObstacleMap();
        AddObjectPoiMarker.RegisterBuildingObstacles(map, _root, 0.9f, 0.3f, 30f, 0.5f);

        Assert.That(map.Overlaps(0f, 0f, 0.1f), Is.True, "Дом обязан блокировать.");
        Assert.That(map.Overlaps(60f, 0f, 0.1f), Is.False, "Плоская земля не должна блокировать движение.");
        Assert.That(map.Overlaps(10f, 0f, 0.1f), Is.False, "Ковёр на земле не должен блокировать движение.");
    }

    private static void AddBlock(Transform parent, Vector3 position, Vector3 scale)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.transform.SetParent(parent, false);
        block.transform.position = position;
        block.transform.localScale = scale;
    }

    [Test]
    public void RegisterBuilding_SkipsGeometryBelowPlatformGround()
    {
        _root = new GameObject("Village");
        _root.transform.position = new Vector3(0f, 10f, 0f);
        // Первый дом утоплен в землю площадки: его верх на 9.5, ниже уровня площадки 10.
        AddBlock(_root.transform, new Vector3(0f, 8f, 0f), new Vector3(4f, 3f, 4f));
        AddBlock(_root.transform, new Vector3(20f, 11.5f, 0f), new Vector3(4f, 3f, 4f));

        var map = new StaticObstacleMap();
        int owner = AddObjectPoiMarker.RegisterBuildingObstacles(map, _root, 0.9f, 0.3f, 30f, 0.2f);

        Assert.That(owner, Is.GreaterThan(0));
        Assert.That(map.Overlaps(0f, 0f, 0.1f), Is.False, "Подземный дом не блокирует.");
        Assert.That(map.Overlaps(20f, 0f, 0.1f), Is.True, "Наземный дом блокирует.");
    }

    [Test]
    public void RegisterBuilding_SkipsSkyObjects()
    {
        _root = new GameObject("Village");
        GameObject moon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        moon.name = "Moon";
        moon.transform.SetParent(_root.transform, false);
        moon.transform.position = new Vector3(0f, 50f, 0f);
        moon.transform.localScale = new Vector3(20f, 20f, 20f);

        var map = new StaticObstacleMap();
        AddObjectPoiMarker.RegisterBuildingObstacles(map, _root, 0.9f, 0.3f, 30f, 0.2f);

        Assert.That(map.Overlaps(0f, 0f, 0.1f), Is.False, "Луна не должна быть препятствием.");
    }

    [Test]
    public void RegisterBuilding_WalksChildrenOfDecorNamedContainer()
    {
        _root = new GameObject("Village");
        GameObject ground = new GameObject("Ground");
        ground.transform.SetParent(_root.transform, false);
        AddBlock(ground.transform, new Vector3(0f, 1.5f, 0f), new Vector3(4f, 3f, 4f));

        var map = new StaticObstacleMap();
        AddObjectPoiMarker.RegisterBuildingObstacles(map, _root, 0.9f, 0.3f, 30f, 0.2f);

        Assert.That(map.Overlaps(0f, 0f, 0.1f), Is.True,
            "Дом под контейнером с «земляным» именем обязан блокировать.");
    }
}
