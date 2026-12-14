using DarkCrossroad.Movement;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Опора под Rigidbody: физический SphereCast по коллайдерам и процедурные
/// коллайдеры рельефа из HeightField. Старое вытягивание трансформа по Y удалено.
/// </summary>
public class BaseMoveGroundColliderTests
{
    private static readonly Vector3 Origin = new Vector3(60000f, 0f, 60000f);

    private GameObject _go;
    private GameObject _step;
    private BaseMove _mover;

    [SetUp]
    public void SetUp()
    {
        _go = new GameObject("Mover");
        _go.transform.position = Origin + new Vector3(-2f, 0f, 0f);
        _mover = _go.AddComponent<BaseMove>();
        _mover.Configure(null, new StaticObstacleMap());

        _step = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _step.name = "Step";
        _step.transform.position = Origin + new Vector3(0f, 0.15f, 0f);
        _step.transform.localScale = new Vector3(2f, 0.3f, 2f);
        Physics.SyncTransforms();
    }

    [TearDown]
    public void TearDown()
    {
        if (_mover != null) _mover.UseProceduralGround = false;
        if (_go != null) Object.DestroyImmediate(_go);
        if (_step != null) Object.DestroyImmediate(_step);

        GameObject proxy = GameObject.Find("BaseMoveTerrainColliders");
        if (proxy != null) Object.DestroyImmediate(proxy);
    }

    [Test]
    public void ProbeGround_FindsBoxColliderFloor()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Cube";
        floor.transform.position = Origin + new Vector3(-2f, -0.5f, 0f);
        floor.transform.localScale = new Vector3(10f, 1f, 10f);
        Physics.SyncTransforms();

        Assert.That(_mover.ProbeGroundForTests(), Is.True,
            "Коллайдер пола должен быть опорой для Rigidbody.");
        Assert.That(Vector3.Angle(_mover.GroundNormalForTests, Vector3.up), Is.LessThan(1f));

        Object.DestroyImmediate(floor);
    }

    [Test]
    public void ProbeGround_IgnoresFloorFarBelow()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Cube";
        floor.transform.position = Origin + new Vector3(-2f, -10.5f, 0f);
        floor.transform.localScale = new Vector3(10f, 1f, 10f);
        Physics.SyncTransforms();

        Assert.That(_mover.ProbeGroundForTests(), Is.False,
            "Пол в 10 м под телом не считается опорой.");

        Object.DestroyImmediate(floor);
    }

    [Test]
    public void ProbeGround_FindsHighPlatformAboveLowTerrain()
    {
        _mover.ConfigureTerrainForTests(new LowTerrain(), new StaticObstacleMap());

        GameObject platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
        platform.name = "Cube";
        platform.transform.position = Origin + new Vector3(-2f, 5.5f, 0f);
        platform.transform.localScale = new Vector3(3f, 0.6f, 3f);
        Physics.SyncTransforms();

        _mover.Body.position = Origin + new Vector3(-2f, 5.8f, 0f);
        Physics.SyncTransforms();

        Assert.That(_mover.ProbeGroundForTests(), Is.True,
            "Высокая платформа должна находиться, даже если рельеф далеко внизу.");

        Object.DestroyImmediate(platform);
    }

    [Test]
    public void ProceduralGround_StandsOnSampledTerrain()
    {
        _mover.ConfigureTerrainForTests(new FlatTerrain(5f), new StaticObstacleMap());
        _mover.UseProceduralGround = true;
        _mover.Body.position = Origin + new Vector3(-2f, 5f, 0f);
        Physics.SyncTransforms();

        _mover.FixedUpdateForTests(0.02f);

        Assert.That(_mover.IsPhysicallyGrounded, Is.True,
            "Процедурный коллайдер рельефа обязан дать опору динамическому телу.");

        GameObject root = GameObject.Find("BaseMoveTerrainColliders");
        Assert.That(root, Is.Not.Null);
        Assert.That(root.transform.childCount, Is.GreaterThanOrEqualTo(9));

        // Плитка под телом должна лежать на высоте сэмплера.
        bool foundTile = false;
        foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>())
        {
            if (collider.bounds.Contains(Origin + new Vector3(-2f, 5f, 0f)) ||
                Mathf.Abs(collider.bounds.max.y - 5f) < 0.01f)
            {
                foundTile = true;
                break;
            }
        }

        Assert.That(foundTile, Is.True, "Тайл под телом должен иметь высоту 5 м.");
    }

    [Test]
    public void ProceduralGround_DoesNotClimbTallWall()
    {
        _mover.ConfigureTerrainForTests(new FlatTerrain(0f), new StaticObstacleMap());
        _mover.UseProceduralGround = true;

        _step.transform.position = Origin + new Vector3(0f, 1.5f, 0f);
        _step.transform.localScale = new Vector3(2f, 3f, 2f);
        Physics.SyncTransforms();

        _mover.Body.position = Origin + new Vector3(-1.6f, 0f, 0f);
        Physics.SyncTransforms();

        _mover.FixedUpdateForTests(0.02f);
        _mover.Move(Vector3.right, 0.16f);
        _mover.FixedUpdateForTests(0.02f);

        Assert.That(float.IsNaN(_mover.StepTargetYForTests), Is.True,
            "Стена 3 м не должна становиться ступенью.");
    }

    private sealed class FlatTerrain : ITerrainSampler
    {
        private readonly float _height;
        public FlatTerrain(float height) => _height = height;
        public float SampleHeight(float worldX, float worldZ) => _height;
        public float SampleBaseHeight(float worldX, float worldZ) => _height;
        public float SampleSlopeDegrees(float worldX, float worldZ) => 0f;
        public int SampleDominantBiome(float worldX, float worldZ) => 0;
        public float WaterLevel => -100f;
    }

    private sealed class LowTerrain : ITerrainSampler
    {
        public float SampleHeight(float worldX, float worldZ) => -20f;
        public float SampleBaseHeight(float worldX, float worldZ) => -20f;
        public float SampleSlopeDegrees(float worldX, float worldZ) => 0f;
        public int SampleDominantBiome(float worldX, float worldZ) => 0;
        public float WaterLevel => -100f;
    }
}
