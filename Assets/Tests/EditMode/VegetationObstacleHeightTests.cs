using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Высота препятствия растительности: без неё ствол остаётся «стеной до неба»,
/// и требование «высота модели 1 м → карта препятствий это учитывает» не выполняется.
/// </summary>
public class VegetationObstacleHeightTests
{
    private GameObject _root;

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.DestroyImmediate(_root);
    }

    [Test]
    public void MeasurePrefabHeight_UsesModelBounds()
    {
        _root = new GameObject("Tree");
        GameObject crown = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crown.transform.SetParent(_root.transform, false);
        crown.transform.localPosition = new Vector3(0f, 2.5f, 0f);
        crown.transform.localScale = new Vector3(1f, 5f, 1f); // 0..5 по Y

        float height = VegetationSpawner.MeasurePrefabHeight(_root, VegetationKind.Tree);

        Assert.That(height, Is.EqualTo(5f).Within(0.01f),
            "Высота берётся из габаритов модели, а не остаётся нулевой.");
    }

    [Test]
    public void MeasurePrefabHeight_EmptyAndPlant_ReturnZero()
    {
        _root = new GameObject("Bush");
        Assert.That(VegetationSpawner.MeasurePrefabHeight(_root, VegetationKind.Tree), Is.EqualTo(0f),
            "Без рендереров высота не определена.");

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(_root.transform, false);
        Assert.That(VegetationSpawner.MeasurePrefabHeight(_root, VegetationKind.Plant), Is.EqualTo(0f),
            "Трава не блокирует движение и высоты не получает.");
    }

    [Test]
    public void MeasurePrefabBounds_UsesModelBoundsForRockCollider()
    {
        _root = new GameObject("Rock");
        GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rock.transform.SetParent(_root.transform, false);
        rock.transform.localPosition = new Vector3(0.5f, 0.6f, 0f);
        rock.transform.localScale = new Vector3(2f, 1.2f, 1f);

        Bounds bounds = VegetationSpawner.MeasurePrefabBounds(_root);

        Assert.That(bounds.size.x, Is.EqualTo(2f).Within(0.01f));
        Assert.That(bounds.size.y, Is.EqualTo(1.2f).Within(0.01f));
        Assert.That(bounds.size.z, Is.EqualTo(1f).Within(0.01f));
        Assert.That(bounds.center.x, Is.EqualTo(0.5f).Within(0.01f),
            "Смещение модели от корня должно учитываться коллайдером.");
    }

    [Test]
    public void TreeTop_OnTerrain_BecomesSupportAndBlocksBody()
    {
        // Подошва на рельефе 5 м, высота модели 5 м: верх 10 м.
        var map = new StaticObstacleMap();
        int owner = map.CreateOwner();
        map.AddCircle(owner, 0f, 0f, 0.5f, 5f, 5f);

        Assert.That(map.TryGetSupportTop(0f, 0f, 10.01f, out float top), Is.True);
        Assert.That(top, Is.EqualTo(10f).Within(0.001f));
        Assert.That(map.Overlaps(0f, 0f, 0.1f, 9.5f, 11f), Is.True,
            "Ствол блокирует тело у земли.");
        Assert.That(map.Overlaps(0f, 0f, 0.1f, 10.6f, 12f), Is.False,
            "Над верхом ствола свободно.");
    }
}
