using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class CameraOcclusionGroupTests
{
    private readonly List<GameObject> created = new List<GameObject>();

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        created.Clear();
    }

    [Test]
    public void FindGroupRoot_WallWithThreeParts_ReturnsSharedParent()
    {
        GameObject wall = CreateGroup("Wall", true);
        Renderer left = CreateCube(wall.transform, new Vector3(-2f, 0f, 0f));
        Renderer center = CreateCube(wall.transform, Vector3.zero);
        CreateCube(wall.transform, new Vector3(2f, 0f, 0f));

        List<Renderer> candidates = CollectRenderers(wall);
        Transform groupRoot = CameraOcclusionGroup.FindGroupRoot(
            center.transform,
            wall.transform.parent,
            candidates,
            8);

        Assert.AreSame(wall.transform, groupRoot);
        CollectionAssert.Contains(candidates, left);
        CollectionAssert.Contains(candidates, center);
    }

    [Test]
    public void FindGroupRoot_HugeParent_StaysAtAnchor()
    {
        GameObject bigRoot = CreateGroup("Cemetery", true);
        Renderer anchor = CreateCube(bigRoot.transform, Vector3.zero);
        for (int i = 0; i < 20; i++)
        {
            CreateCube(bigRoot.transform, new Vector3(i + 2f, 0f, 0f));
        }

        List<Renderer> candidates = CollectRenderers(bigRoot);
        Transform groupRoot = CameraOcclusionGroup.FindGroupRoot(
            anchor.transform,
            bigRoot.transform.parent,
            candidates,
            4);

        Assert.AreSame(anchor.transform, groupRoot);
    }

    [Test]
    public void Collect_AllRenderersUnderParent_AreSelectedTogether()
    {
        GameObject crypt = CreateGroup("Crypt", true);
        Renderer body = CreateCube(crypt.transform, Vector3.zero);
        Renderer glass = CreateCube(crypt.transform, new Vector3(0.4f, 0.5f, 0f));
        Renderer door = CreateCube(crypt.transform, new Vector3(1.6f, 0f, 0f));

        List<Renderer> candidates = CollectRenderers(crypt);
        List<Renderer> results = new List<Renderer>();

        int added = CameraOcclusionGroup.Collect(
            crypt.transform,
            candidates,
            new Vector3(0f, 0f, 0.6f),
            new Vector3(0f, 0f, -4f),
            Vector3.forward,
            10f,
            0.05f,
            1.5f,
            8,
            24,
            null,
            results);

        Assert.AreEqual(3, added);
        CollectionAssert.Contains(results, body);
        CollectionAssert.Contains(results, glass);
        CollectionAssert.Contains(results, door);
    }

    [Test]
    public void Collect_RayBlockingPiecesOutsideGroup_AreSelected()
    {
        GameObject root = CreateGroup("WallRun", true);
        Renderer first = CreateCube(root.transform, Vector3.zero);
        Renderer second = CreateCube(root.transform, new Vector3(0f, 0f, 2f));

        List<Renderer> candidates = CollectRenderers(root);
        List<Renderer> results = new List<Renderer>();

        int added = CameraOcclusionGroup.Collect(
            root.transform,
            candidates,
            new Vector3(0f, 0f, 0.4f),
            new Vector3(0f, 0f, -4f),
            Vector3.forward,
            10f,
            0.05f,
            0f,
            1,
            24,
            null,
            results);

        Assert.AreEqual(2, added);
        CollectionAssert.Contains(results, first);
        CollectionAssert.Contains(results, second);
    }

    [Test]
    public void Collect_IgnoredPlayerRoot_IsNeverSelected()
    {
        GameObject root = CreateGroup("Wall", true);
        CreateCube(root.transform, Vector3.zero);

        GameObject player = CreateGroup("Player", false);
        player.transform.SetParent(root.transform, false);
        Renderer playerRenderer = CreateCube(player.transform, new Vector3(0f, 0f, 0.2f));

        List<Renderer> candidates = CollectRenderers(root);
        List<Renderer> results = new List<Renderer>();

        CameraOcclusionGroup.Collect(
            root.transform,
            candidates,
            Vector3.zero,
            new Vector3(0f, 0f, -4f),
            Vector3.forward,
            10f,
            0.05f,
            2f,
            8,
            24,
            player.transform,
            results);

        CollectionAssert.DoesNotContain(results, playerRenderer);
    }

    [Test]
    public void Collect_RespectsRendererBudget()
    {
        GameObject root = CreateGroup("Cemetery", true);
        for (int i = 0; i < 20; i++)
        {
            CreateCube(root.transform, new Vector3(i * 0.5f, 0f, 0f));
        }

        List<Renderer> candidates = CollectRenderers(root);
        List<Renderer> results = new List<Renderer>();

        int added = CameraOcclusionGroup.Collect(
            root.transform,
            candidates,
            Vector3.zero,
            new Vector3(0f, 0f, -4f),
            Vector3.forward,
            10f,
            0.05f,
            10f,
            8,
            5,
            null,
            results);

        Assert.LessOrEqual(added, 5);
        Assert.LessOrEqual(results.Count, 5);
    }

    private GameObject CreateGroup(string name, bool withCollider)
    {
        GameObject group = new GameObject(name);
        created.Add(group);

        if (withCollider)
        {
            BoxCollider collider = group.AddComponent<BoxCollider>();
            collider.size = new Vector3(20f, 4f, 4f);
        }

        return group;
    }

    private Renderer CreateCube(Transform parent, Vector3 localPosition)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(parent, false);
        cube.transform.localPosition = localPosition;
        return cube.GetComponent<Renderer>();
    }

    private static List<Renderer> CollectRenderers(GameObject root)
    {
        return new List<Renderer>(root.GetComponentsInChildren<Renderer>());
    }
}
