using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Регрессии по коллайдерам мировых префабов: животные без коллайдеров.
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
}
