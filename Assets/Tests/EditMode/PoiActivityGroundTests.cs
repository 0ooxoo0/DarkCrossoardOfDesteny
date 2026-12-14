using DarkCrossroad.Movement;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Точные коллайдеры POI лежат на слое CameraOccluder вместе с деревьями и фоном.
/// Игрок должен стоять на активности (корень помечен PoiActivitySurface), но не на декоре.
/// </summary>
public class PoiActivityGroundTests
{
    private static readonly Vector3 Origin = new Vector3(70000f, 0f, 70000f);

    private GameObject _moverGo;
    private GameObject _activity;
    private GameObject _surface;
    private BaseMove _mover;
    private int _cameraOccluderLayer;

    [SetUp]
    public void SetUp()
    {
        _cameraOccluderLayer = LayerMask.NameToLayer("CameraOccluder");
        Assert.That(_cameraOccluderLayer, Is.GreaterThanOrEqualTo(0),
            "В проекте должен быть слой CameraOccluder.");

        _moverGo = new GameObject("PoiMover");
        _moverGo.transform.position = Origin;
        _mover = _moverGo.AddComponent<BaseMove>();
        _mover.Configure(null, new StaticObstacleMap());

        _activity = new GameObject("PoiActivity");
        _activity.layer = _cameraOccluderLayer;
        _activity.AddComponent<PoiActivitySurface>();
    }

    [TearDown]
    public void TearDown()
    {
        if (_moverGo != null) Object.DestroyImmediate(_moverGo);
        if (_surface != null) Object.DestroyImmediate(_surface);
        if (_activity != null) Object.DestroyImmediate(_activity);
    }

    [Test]
    public void ProbeGround_FindsActivityMeshOnCameraOccluderLayer()
    {
        CreateCollisionMesh(0f);
        Physics.SyncTransforms();

        Assert.That(_mover.ProbeGroundForTests(), Is.True,
            "Меш активности на слое CameraOccluder обязан быть опорой.");
    }

    [Test]
    public void ProbeGround_IgnoresCameraOccluderWithoutActivityMarker()
    {
        Object.DestroyImmediate(_activity.GetComponent<PoiActivitySurface>());
        CreateCollisionMesh(0f);
        Physics.SyncTransforms();

        Assert.That(_mover.ProbeGroundForTests(), Is.False,
            "Без метки активности слой CameraOccluder не является опорой.");
    }

    private void CreateCollisionMesh(float topY)
    {
        if (_surface != null) Object.DestroyImmediate(_surface);

        _surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _surface.name = "ActivitySurface";
        _surface.transform.SetParent(_activity.transform, false);
        _surface.transform.position = Origin + new Vector3(0f, topY - 0.5f, 0f);
        _surface.transform.localScale = new Vector3(8f, 1f, 8f);
        _surface.layer = _cameraOccluderLayer;

        // Меш, а не бокс: настоящие коллайдеры активностей — точная геометрия.
        Mesh mesh = _surface.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(_surface.GetComponent<BoxCollider>());
        MeshCollider collider = _surface.AddComponent<MeshCollider>();
        collider.sharedMesh = mesh;
        collider.convex = false;
        collider.isTrigger = false;
    }
}
