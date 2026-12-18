using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class CameraOcclusionDissolveTests
{
    private const string TemplatePath = "Assets/Shader/CameraOcclusionDissolve.mat";
    private const int OccluderLayer = 18;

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
    public void LateUpdate_WallGroup_AllRenderersGetDissolveMaterial()
    {
        Material template = AssetDatabase.LoadAssetAtPath<Material>(TemplatePath);
        Assert.IsNotNull(template, "Не найден dissolve-шаблон");
        Assert.IsTrue(template.HasProperty("_DissolveAmount"));

        GameObject wall = Create("Wall");
        wall.layer = OccluderLayer;
        BoxCollider wallCollider = wall.AddComponent<BoxCollider>();
        wallCollider.size = new Vector3(8f, 3f, 2f);

        Renderer[] renderers =
        {
            CreateCube(wall.transform, new Vector3(-2f, 0f, 0f)),
            CreateCube(wall.transform, new Vector3(0f, 0f, 0f)),
            CreateCube(wall.transform, new Vector3(2f, 0f, 0f))
        };

        GameObject target = Create("Target");
        target.transform.position = Vector3.zero;

        GameObject rig = Create("OcclusionRig");
        rig.SetActive(false);

        GameObject cameraObject = Create("Camera", rig.transform);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.transform.position = new Vector3(0f, 0f, -5f);
        camera.transform.LookAt(target.transform.position);

        CameraOcclusionDissolve dissolve = rig.AddComponent<CameraOcclusionDissolve>();
        SerializedObject serialized = new SerializedObject(dissolve);
        serialized.FindProperty("target").objectReferenceValue = target.transform;
        serialized.FindProperty("cameraTransform").objectReferenceValue = camera.transform;
        serialized.FindProperty("templateMaterial").objectReferenceValue = template;
        serialized.FindProperty("occluderMask").intValue = 1 << OccluderLayer;
        serialized.FindProperty("groundMask").intValue = 1 << 31;
        serialized.FindProperty("maxOccluders").intValue = 8;
        serialized.FindProperty("maxGroupRenderers").intValue = 8;
        serialized.FindProperty("groupNeighborRadius").floatValue = 0.15f;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        rig.SetActive(true);
        Invoke(dissolve, "Awake");
        Invoke(dissolve, "LateUpdate");

        IDictionary active = (IDictionary)GetField(dissolve, "active");
        Assert.AreEqual(renderers.Length, active.Count, "В группу должны попасть все 3 части стены");

        for (int i = 0; i < renderers.Length; i++)
        {
            Material material = renderers[i].sharedMaterial;
            Assert.IsNotNull(material, "У части стены нет материала");
            Assert.AreEqual("Custom/CameraOcclusionDissolve", material.shader.name);
            Assert.IsTrue(material.HasProperty("_DissolveAmount"));
        }
    }

    [Test]
    public void LateUpdate_ColliderOnOnePart_ExpandsToTouchingSiblings()
    {
        Material template = AssetDatabase.LoadAssetAtPath<Material>(TemplatePath);
        Assert.IsNotNull(template);

        GameObject wall = Create("WallPerPart");
        wall.layer = OccluderLayer;

        Renderer left = CreateCube(wall.transform, new Vector3(-1f, 0f, 0f));
        Renderer center = CreateCube(wall.transform, new Vector3(0f, 0f, 0f));
        Renderer right = CreateCube(wall.transform, new Vector3(1f, 0f, 0f));

        // Новый POI-коллайдер стоит на каждом меше, а не на общем родителе.
        Object.DestroyImmediate(left.GetComponent<Collider>());
        Object.DestroyImmediate(right.GetComponent<Collider>());
        Object.DestroyImmediate(center.GetComponent<Collider>());
        BoxCollider partCollider = center.gameObject.AddComponent<BoxCollider>();
        partCollider.enabled = true;

        GameObject target = Create("Target");
        target.transform.position = Vector3.zero;

        GameObject rig = Create("OcclusionRig");
        rig.SetActive(false);

        GameObject cameraObject = Create("Camera", rig.transform);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.transform.position = new Vector3(0f, 0f, -5f);
        camera.transform.LookAt(target.transform.position);

        CameraOcclusionDissolve dissolve = rig.AddComponent<CameraOcclusionDissolve>();
        SerializedObject serialized = new SerializedObject(dissolve);
        serialized.FindProperty("target").objectReferenceValue = target.transform;
        serialized.FindProperty("cameraTransform").objectReferenceValue = camera.transform;
        serialized.FindProperty("templateMaterial").objectReferenceValue = template;
        serialized.FindProperty("occluderMask").intValue = 1 << OccluderLayer;
        serialized.FindProperty("groundMask").intValue = 1 << 31;
        serialized.FindProperty("maxOccluders").intValue = 8;
        serialized.FindProperty("maxGroupRenderers").intValue = 8;
        serialized.FindProperty("groupNeighborRadius").floatValue = 0.15f;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        rig.SetActive(true);
        Invoke(dissolve, "Awake");
        Invoke(dissolve, "LateUpdate");

        IDictionary active = (IDictionary)GetField(dissolve, "active");
        Assert.AreEqual(3, active.Count, "Коллайдер на одной детали должен растворить соседние");

        Assert.AreEqual("Custom/CameraOcclusionDissolve", left.sharedMaterial.shader.name);
        Assert.AreEqual("Custom/CameraOcclusionDissolve", center.sharedMaterial.shader.name);
        Assert.AreEqual("Custom/CameraOcclusionDissolve", right.sharedMaterial.shader.name);
    }

    [Test]
    public void GroundClamp_IgnoresVerticalWallBesidePlayer()
    {
        Material template = AssetDatabase.LoadAssetAtPath<Material>(TemplatePath);
        Assert.IsNotNull(template);

        GameObject target = Create("Target");
        target.transform.position = Vector3.zero;

        GameObject rig = Create("OcclusionRig");
        rig.SetActive(false);

        GameObject cameraObject = Create("Camera", rig.transform);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.transform.position = new Vector3(0f, 4f, 4f);
        camera.transform.LookAt(target.transform.position);

        // Вертикальная стена между целью и камерой на слое земли (Default).
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Wall";
        wall.layer = 0;
        wall.transform.position = new Vector3(0f, 2f, 1.5f);
        wall.transform.localScale = new Vector3(3f, 6f, 0.5f);
        created.Add(wall);

        CameraOcclusionDissolve dissolve = rig.AddComponent<CameraOcclusionDissolve>();
        SerializedObject serialized = new SerializedObject(dissolve);
        serialized.FindProperty("target").objectReferenceValue = target.transform;
        serialized.FindProperty("cameraTransform").objectReferenceValue = camera.transform;
        serialized.FindProperty("templateMaterial").objectReferenceValue = template;
        serialized.FindProperty("occluderMask").intValue = 1 << OccluderLayer;
        serialized.FindProperty("groundMask").intValue = 1;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        rig.SetActive(true);
        Invoke(dissolve, "Awake");
        Physics.SyncTransforms();

        Vector3 before = camera.transform.position;
        Invoke(dissolve, "ApplyGroundClamp", new Vector3(0f, 0.5f, 0f));

        Assert.That(Vector3.Distance(before, camera.transform.position), Is.LessThan(0.01f),
            "Вертикальная грань стены не должна считаться землёй и подтягивать камеру вниз.");
    }

    [Test]
    public void GroundClamp_IgnoresColliderOverlappingAnchor()
    {
        Material template = AssetDatabase.LoadAssetAtPath<Material>(TemplatePath);
        Assert.IsNotNull(template);

        GameObject target = Create("Target");
        target.transform.position = Vector3.zero;

        GameObject rig = Create("OcclusionRig");
        rig.SetActive(false);

        GameObject cameraObject = Create("Camera", rig.transform);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.transform.position = new Vector3(0f, 4f, 4f);
        camera.transform.LookAt(target.transform.position);

        // Коллайдер, перекрывающий точку старта сферы: SphereCast вернёт distance = 0.
        GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blocker.name = "Blocker";
        blocker.layer = 0;
        blocker.transform.position = new Vector3(0f, 0.5f, 0f);
        blocker.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
        created.Add(blocker);

        CameraOcclusionDissolve dissolve = rig.AddComponent<CameraOcclusionDissolve>();
        SerializedObject serialized = new SerializedObject(dissolve);
        serialized.FindProperty("target").objectReferenceValue = target.transform;
        serialized.FindProperty("cameraTransform").objectReferenceValue = camera.transform;
        serialized.FindProperty("templateMaterial").objectReferenceValue = template;
        serialized.FindProperty("occluderMask").intValue = 1 << OccluderLayer;
        serialized.FindProperty("groundMask").intValue = 1;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        rig.SetActive(true);
        Invoke(dissolve, "Awake");
        Physics.SyncTransforms();

        Vector3 before = camera.transform.position;
        Invoke(dissolve, "ApplyGroundClamp", new Vector3(0f, 0.5f, 0f));

        Assert.That(Vector3.Distance(before, camera.transform.position), Is.LessThan(0.01f),
            "Перекрытие сферы на старте не должно прижимать камеру к точке игрока.");
    }

    private GameObject Create(string name, Transform parent = null)
    {
        GameObject gameObject = new GameObject(name);
        if (parent != null) gameObject.transform.SetParent(parent, false);
        created.Add(gameObject);
        return gameObject;
    }

    private Renderer CreateCube(Transform parent, Vector3 localPosition)
    {
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.layer = OccluderLayer;
        cube.transform.SetParent(parent, false);
        cube.transform.localPosition = localPosition;
        created.Add(cube);
        return cube.GetComponent<Renderer>();
    }

    private static object GetField(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Не найдено поле " + name);
        return field.GetValue(target);
    }

    private static void Invoke(object target, string name, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method, "Не найден метод " + name);
        method.Invoke(target, arguments);
    }
}
