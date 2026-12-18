using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Подсветка объектов, с которыми игрок может взаимодействовать прямо сейчас:
/// выбранный клавиатурой контейнер лута и книга получают тот же золотой контур.
/// </summary>
public class InteractionHighlightTests
{
    private const string OutlineMaterialPath = "Assets/Scripts/Inventary/Materials/OutlineMaterial.mat";

    private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
        }
        created.Clear();
    }

    private T Track<T>(T value) where T : UnityEngine.Object
    {
        created.Add(value);
        return value;
    }

    [Test]
    public void LootKeyboardSelection_ShowsOutline_AndReleaseHidesIt()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(OutlineMaterialPath);
        Assert.That(material, Is.Not.Null, "Нет материала контура: " + OutlineMaterialPath);

        var containerHost = Track(new GameObject("HighlightLootContainer"));
        WorldLootContainer container = containerHost.AddComponent<WorldLootContainer>();
        OutlineTarget outline = containerHost.AddComponent<OutlineTarget>();
        var outlineSerialized = new SerializedObject(outline);
        outlineSerialized.FindProperty("outlineMaterial").objectReferenceValue = material;
        outlineSerialized.ApplyModifiedPropertiesWithoutUndo();

        // Куб-меш, чтобы OutlineTarget построил вывернутую копию.
        GameObject mesh = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        UnityEngine.Object.DestroyImmediate(mesh.GetComponent<Collider>());
        mesh.transform.SetParent(containerHost.transform, false);

        var controllerHost = Track(new GameObject("HighlightLootKeyboardHost"));
        LootKeyboardController keyboard = controllerHost.AddComponent<LootKeyboardController>();

        MethodInfo setSelected = typeof(LootKeyboardController).GetMethod("SetSelected",
            BindingFlags.NonPublic | BindingFlags.Instance);
        MethodInfo releaseSelection = typeof(LootKeyboardController).GetMethod("ReleaseSelection",
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(setSelected, Is.Not.Null);
        Assert.That(releaseSelection, Is.Not.Null);

        setSelected.Invoke(keyboard, new object[] { container });

        Assert.That(outline.IsVisible, Is.True, "Выбранный клавиатурой контейнер должен подсвечиваться.");
        Assert.That(outline.CopyCount, Is.EqualTo(1));

        Transform copy = mesh.transform.Find("Outline");
        Assert.That(copy, Is.Not.Null, "OutlineTarget должен построить копию меша контейнера.");
        Assert.That(copy.gameObject.activeSelf, Is.True);

        releaseSelection.Invoke(keyboard, null);

        Assert.That(outline.IsVisible, Is.False, "После снятия выбора контур должен погаснуть.");
        Assert.That(copy.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void OutlineTarget_ShowTwice_DoesNotBuildExtraCopies()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(OutlineMaterialPath);
        Assert.That(material, Is.Not.Null);

        var host = Track(new GameObject("OutlineTargetProbe"));
        OutlineTarget outline = host.AddComponent<OutlineTarget>();
        var outlineSerialized = new SerializedObject(outline);
        outlineSerialized.FindProperty("outlineMaterial").objectReferenceValue = material;
        outlineSerialized.ApplyModifiedPropertiesWithoutUndo();

        GameObject mesh = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
        UnityEngine.Object.DestroyImmediate(mesh.GetComponent<Collider>());
        mesh.transform.SetParent(host.transform, false);

        outline.Show(true);
        outline.Show(true);
        Assert.That(outline.CopyCount, Is.EqualTo(1));
        Assert.That(outline.IsVisible, Is.True);

        outline.Show(false);
        Assert.That(outline.IsVisible, Is.False);
        Assert.That(mesh.transform.Find("Outline").gameObject.activeSelf, Is.False);
    }
}
