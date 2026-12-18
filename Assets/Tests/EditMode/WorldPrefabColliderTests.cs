using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Регрессии по коллайдерам мировых префабов: животные без коллайдеров,
/// стволы деревьев на кладбище имеют коллайдеры-опоры.
/// </summary>
public class WorldPrefabColliderTests
{
    private static readonly string[] AnimalPrefabs =
    {
        "Assets/Prefabs/Animals/Horse Variant.prefab",
        "Assets/Prefabs/Animals/Pig Variant.prefab",
        "Assets/Prefabs/Animals/Sheep Variant.prefab",
    };

    [Test]
    public void AnimalPrefabs_HaveNoColliders()
    {
        for (int i = 0; i < AnimalPrefabs.Length; i++)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AnimalPrefabs[i]);
            Assert.IsNotNull(prefab, "Нет префаба " + AnimalPrefabs[i]);
            Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
            Assert.That(colliders.Length, Is.EqualTo(0),
                "У животного не должно быть коллайдеров: " + AnimalPrefabs[i]);
        }
    }

    [Test]
    public void CemeteryTrees_HaveCollidersOnActivityLayer()
    {
        const string path = "Assets/Prefabs/_Scense/DarkScene/Кладбище На горе.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.IsNotNull(prefab, "Нет префаба кладбища");

        Transform trees = null;
        foreach (Transform candidate in prefab.GetComponentsInChildren<Transform>(true))
        {
            if (candidate.name == "Trees")
            {
                trees = candidate;
                break;
            }
        }

        Assert.IsNotNull(trees, "В префабе кладбища нет группы Trees");
        int withCollider = 0;
        for (int i = 0; i < trees.childCount; i++)
        {
            Transform tree = trees.GetChild(i);
            Collider[] colliders = tree.GetComponents<Collider>();
            if (colliders.Length == 0) continue;

            withCollider++;
            Assert.That(colliders[0].enabled, Is.True, "Коллайдер дерева '" + tree.name + "' выключен");
            Assert.That(colliders[0].isTrigger, Is.False, "Коллайдер дерева '" + tree.name + "' не должен быть триггером");
            Assert.That(colliders[0].gameObject.layer, Is.EqualTo(18),
                "Коллайдер дерева '" + tree.name + "' должен быть на слое CameraOccluder");
        }

        Assert.That(withCollider, Is.GreaterThan(0),
            "Стволы деревьев кладбища должны иметь коллайдеры, иначе сквозь них можно пройти.");
    }
}
