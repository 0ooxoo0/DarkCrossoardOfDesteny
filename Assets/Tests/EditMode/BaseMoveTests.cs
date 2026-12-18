using DarkCrossroad.Movement;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode-проверки Rigidbody-движения: настройка тела, запрос скорости, опора,
/// прыжок, ступень и процедурные коллайдеры рельефа. Реальную интеграцию физики
/// (падение, скольжение, туннелирование) проверяют PlayMode-тесты.
/// </summary>
public class BaseMoveTests
{
    private static readonly Vector3 Origin = new Vector3(50000f, 0f, 50000f);

    private GameObject _go;
    private GameObject _floor;
    private BaseMove _mover;

    [SetUp]
    public void SetUp()
    {
        _go = new GameObject("BaseMoveTest");
        _go.tag = "Player";
        _go.transform.position = Origin + new Vector3(-5f, 0f, 0f);
        _mover = _go.AddComponent<BaseMove>();
        _mover.Configure(null, null);

        _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _floor.name = "TestFloor";
        _floor.transform.position = Origin + new Vector3(0f, -0.5f, 0f);
        _floor.transform.localScale = new Vector3(40f, 1f, 40f);
        Physics.SyncTransforms();
    }

    [TearDown]
    public void TearDown()
    {
        if (_mover != null) _mover.UseProceduralGround = false;
        if (_go != null) Object.DestroyImmediate(_go);
        if (_floor != null) Object.DestroyImmediate(_floor);

        GameObject proxy = GameObject.Find("BaseMoveTerrainColliders");
        if (proxy != null) Object.DestroyImmediate(proxy);

        // Примитивы, созданные в упавшем тесте, иначе останутся в сцене.
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "Cube" || root.name == "Step" || root.name == "ActivityRamp" || root.name == "PoiActivity" ||
                root.name == "TestFloor" || root.name == "BlockingWall")
                Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void Initialize_CreatesConfiguredRigidbody()
    {
        Rigidbody body = _mover.Body;

        Assert.That(body, Is.Not.Null, "BaseMove обязан создать Rigidbody.");
        Assert.That(body.mass, Is.EqualTo(70f).Within(0.01f), "Масса игрока ~70 кг.");
        Assert.That(body.useGravity, Is.True, "Гравитацию считает Unity.");
        Assert.That(body.isKinematic, Is.False, "Игрок некинематический.");
        Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.Interpolate));
        Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints.FreezeRotation));
        Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.ContinuousDynamic),
            "Игрок не должен туннелировать на высокой скорости.");
        Assert.That(_go.GetComponent<CapsuleCollider>(), Is.Not.Null,
            "Без готового коллайдера BaseMove добавляет капсулу.");
    }

    [Test]
    public void Initialize_DisablesLegacyGroundWalker()
    {
        GameObject legacy = new GameObject("LegacyWalker");
        GroundWalker walker = legacy.AddComponent<GroundWalker>();
        BaseMove mover = legacy.AddComponent<BaseMove>();
        mover.Configure(null, null);

        Assert.That(walker.enabled, Is.False,
            "Второй держатель высоты должен отключаться: высота принадлежит Rigidbody.");

        Object.DestroyImmediate(legacy);
    }

    [Test]
    public void Move_OnGround_SetsHorizontalVelocity()
    {
        _mover.FixedUpdateForTests(0.02f);
        Assert.That(_mover.IsPhysicallyGrounded, Is.True, "Пол под телом должен находиться.");

        _mover.Move(Vector3.right, 0.16f);
        _mover.FixedUpdateForTests(0.02f);

        Assert.That(_mover.Body.linearVelocity.x, Is.GreaterThan(0.1f),
            "Move задаёт скорость Rigidbody, а не пишет transform.position.");
        Assert.That(_mover.Body.linearVelocity.z, Is.EqualTo(0f).Within(0.01f));
    }

    [Test]
    public void SetRotation_UpdatesBodyAndSurvivesFixedStep()
    {
        Quaternion target = Quaternion.Euler(0f, 123f, 0f);

        _mover.SetRotation(target);

        Assert.That(Quaternion.Angle(_mover.Body.rotation, target), Is.LessThan(0.1f),
            "Физическое тело обязано получить тот же разворот, иначе интерполяция вернёт старый угол.");
        Assert.That(Quaternion.Angle(_go.transform.rotation, target), Is.LessThan(0.1f));

        _mover.FixedUpdateForTests(0.02f);

        Assert.That(Quaternion.Angle(_go.transform.rotation, target), Is.LessThan(0.1f),
            "После физического шага разворот не должен откатываться назад.");
    }

    [Test]
    public void Move_WhenDisabled_DoesNotAccelerate()
    {
        _mover.FixedUpdateForTests(0.02f);
        _mover.MovementEnabled = false;

        _mover.Move(Vector3.right, 0.5f);
        _mover.FixedUpdateForTests(0.02f);

        Assert.That(new Vector2(_mover.Body.linearVelocity.x, _mover.Body.linearVelocity.z).magnitude, Is.LessThan(0.01f));
    }

    [Test]
    public void NoMoveRequest_BrakesToZero()
    {
        _mover.Body.linearVelocity = new Vector3(5f, 0f, 0f);

        for (int i = 0; i < 20; i++) _mover.FixedUpdateForTests(0.02f);

        Assert.That(_mover.Body.linearVelocity.magnitude, Is.LessThan(0.01f),
            "Без запроса движения тело должно остановиться.");
    }

    [Test]
    public void Jump_FromGround_SetsUpwardVelocity()
    {
        _mover.FixedUpdateForTests(0.02f);
        Assert.That(_mover.IsGrounded, Is.True);

        Assert.That(_mover.Jump(1.2f), Is.True, "Прыжок с опоры должен разрешаться.");
        Assert.That(_mover.Body.linearVelocity.y, Is.GreaterThan(3f),
            "Вертикальная скорость должна дать высоту ~1.2 м.");
        Assert.That(_mover.Body.linearVelocity.y,
            Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 1.2f)).Within(0.15f));
    }

    [Test]
    public void Jump_WithoutGround_ReturnsFalse()
    {
        _floor.transform.position = Origin + new Vector3(0f, -100f, 0f);
        Physics.SyncTransforms();
        _mover.FixedUpdateForTests(0.02f);

        Assert.That(_mover.IsGrounded, Is.False);
        Assert.That(_mover.Jump(1.2f), Is.False);
        Assert.That(_mover.Body.linearVelocity.y, Is.EqualTo(0f).Within(0.01f));
    }

    [Test]
    public void Teleport_MovesRigidbodyAndClearsVelocity()
    {
        _mover.Body.linearVelocity = new Vector3(3f, 2f, 1f);

        _mover.Teleport(Origin + new Vector3(12f, 4f, -3f), Quaternion.Euler(0f, 90f, 0f));

        Assert.That(_mover.Body.position.x, Is.EqualTo(Origin.x + 12f).Within(0.05f));
        Assert.That(_mover.Body.position.y, Is.EqualTo(Origin.y + 4f).Within(0.08f));
        Assert.That(_mover.Body.position.z, Is.EqualTo(Origin.z - 3f).Within(0.05f));
        Assert.That(new Vector2(_mover.Body.linearVelocity.x, _mover.Body.linearVelocity.z).magnitude, Is.LessThan(0.01f));
    }

    [Test]
    public void VerticalOffset_IsLegacyNoOp()
    {
        float y = _mover.Body.position.y;

        _mover.VerticalOffset = 1.2f;
        _mover.ApplyVerticalNow();

        Assert.That(_mover.Body.position.y, Is.EqualTo(y).Within(0.02f),
            "Старый VerticalOffset больше не поднимает тело: прыжок задаёт скорость.");
    }

    [Test]
    public void ProbeGround_OnSteepSlope_IsNotGround()
    {
        MoveFloorFar();
        GameObject ramp = CreateRamp(60f, false);
        PlaceOnRamp(ramp);

        Assert.That(_mover.ProbeGroundForTests(), Is.False,
            "Склон 60° вне активности POI не должен быть опорой.");

        Object.DestroyImmediate(ramp);
    }

    [Test]
    public void ProbeGround_OnSteepActivity_IsGround()
    {
        MoveFloorFar();
        GameObject ramp = CreateRamp(60f, true);
        PlaceOnRamp(ramp);

        Assert.That(_mover.ProbeGroundForTests(), Is.True,
            "Точный меш активности POI — опора до 75°.");
        Assert.That(Vector3.Angle(_mover.GroundNormalForTests, Vector3.up), Is.EqualTo(60f).Within(2f));

        Object.DestroyImmediate(ramp.transform.parent.gameObject);
    }

    [Test]
    public void ProbeGround_OnExtremeActivitySlope_IsNotGround()
    {
        MoveFloorFar();
        GameObject ramp = CreateRamp(80f, true);
        PlaceOnRamp(ramp);

        Assert.That(_mover.ProbeGroundForTests(), Is.False,
            "Склон 80° не считается опорой даже внутри активности.");

        Object.DestroyImmediate(ramp.transform.parent.gameObject);
    }

    /// <summary>
    /// Ставит капсулу в позу покоя на плоскости: центр нижней полусферы
    /// на радиусе вдоль нормали от поверхности.
    /// </summary>
    private void PlaceOnRamp(GameObject ramp)
    {
        Vector3 normal = ramp.transform.rotation * Vector3.up;
        Vector3 resting = normal * (_mover.Radius + 0.02f) - Vector3.up * _mover.Radius;
        PlaceFeet(Origin + resting);
    }

    [Test]
    public void StepProbe_DetectsLowStep()
    {
        GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
        step.name = "Step";
        step.transform.position = Origin + new Vector3(0f, 0.15f, 0f);
        step.transform.localScale = new Vector3(2f, 0.3f, 2f);
        Physics.SyncTransforms();

        PlaceFeet(Origin + new Vector3(-1.55f, 0f, 0f));
        _mover.FixedUpdateForTests(0.02f);
        Assert.That(_mover.IsPhysicallyGrounded, Is.True);

        _mover.Move(Vector3.right, 0.16f);
        _mover.FixedUpdateForTests(0.02f);

        Assert.That(_mover.StepTargetYForTests, Is.GreaterThan(0.2f),
            "Низкий уступ должен распознаваться как цель подъёма.");
        Assert.That(_mover.StepTargetYForTests, Is.LessThan(0.6f));

        Object.DestroyImmediate(step);
    }

    [Test]
    public void StepProbe_IgnoresWalkableSlope()
    {
        MoveFloorFar();

        GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ramp.name = "ActivityRamp";
        ramp.transform.position = Origin;
        ramp.transform.rotation = Quaternion.Euler(0f, 0f, 30f);
        ramp.transform.localScale = new Vector3(2f, 1f, 2f);
        Physics.SyncTransforms();

        Vector3 normal = ramp.transform.rotation * Vector3.up;
        Vector3 resting = normal * (_mover.Radius + 0.02f) - Vector3.up * _mover.Radius;
        PlaceFeet(Origin + resting);

        _mover.FixedUpdateForTests(0.02f);
        Assert.That(_mover.IsPhysicallyGrounded, Is.True, "На склоне должна находиться опора.");

        _mover.Move(Vector3.right, 0.16f);
        _mover.FixedUpdateForTests(0.02f);

        Assert.That(float.IsNaN(_mover.StepTargetYForTests), Is.True,
            "Плавный склон не должен запускать step-up: иначе тело подбрасывает каждый шаг и камера дрожит.");

        Object.DestroyImmediate(ramp);
    }

    [Test]
    public void StepProbe_IgnoresWallTallerThanStep()
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Step";
        wall.transform.position = Origin + new Vector3(0f, 1f, 0f);
        wall.transform.localScale = new Vector3(2f, 2f, 2f);
        Physics.SyncTransforms();

        PlaceFeet(Origin + new Vector3(-1.55f, 0f, 0f));
        _mover.FixedUpdateForTests(0.02f);
        _mover.Move(Vector3.right, 0.16f);
        _mover.FixedUpdateForTests(0.02f);

        Assert.That(float.IsNaN(_mover.StepTargetYForTests), Is.True,
            "Стена выше stepUpHeight не должна становиться ступенью.");

        Object.DestroyImmediate(wall);
    }

    [Test]
    public void ProceduralGround_BuildsTilesFromTerrainSampler()
    {
        _mover.ConfigureTerrainForTests(new FlatTerrain(), new StaticObstacleMap());
        _mover.UseProceduralGround = true;

        _mover.FixedUpdateForTests(0.02f);

        GameObject root = GameObject.Find("BaseMoveTerrainColliders");
        Assert.That(root, Is.Not.Null, "Игрок обязан построить коллайдеры рельефа.");
        Assert.That(root.transform.childCount, Is.GreaterThanOrEqualTo(9),
            "Под игроком сразу строится 3×3 тайла, остальные — по бюджету.");

        _mover.UseProceduralGround = false;
        Assert.That(GameObject.Find("BaseMoveTerrainColliders"), Is.Null,
            "Отключение процедурной земли убирает коллайдеры.");
    }

    private void MoveFloorFar()
    {
        if (_floor == null) return;
        _floor.transform.position = Origin + new Vector3(0f, -100f, 0f);
        Physics.SyncTransforms();
    }

    private void PlaceFeet(Vector3 feet)
    {
        _mover.Body.position = feet;
        Physics.SyncTransforms();
    }

    private GameObject CreateRamp(float degrees, bool activity)
    {
        Transform parent = null;
        if (activity)
        {
            GameObject activityRoot = new GameObject("PoiActivity");
            activityRoot.layer = LayerMask.NameToLayer("CameraOccluder");
            activityRoot.AddComponent<PoiActivitySurface>();
            parent = activityRoot.transform;
        }

        GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ramp.name = "ActivityRamp";
        if (parent != null)
        {
            ramp.transform.SetParent(parent, false);
            ramp.layer = parent.gameObject.layer;
        }

        ramp.transform.position = Origin;
        ramp.transform.rotation = Quaternion.Euler(degrees, 0f, 0f);
        ramp.transform.localScale = new Vector3(2f, 1f, 2f);
        Physics.SyncTransforms();
        return ramp;
    }

    private sealed class FlatTerrain : ITerrainSampler
    {
        public float SampleHeight(float worldX, float worldZ) => 0f;
        public float SampleBaseHeight(float worldX, float worldZ) => 0f;
        public float SampleSlopeDegrees(float worldX, float worldZ) => 0f;
        public int SampleDominantBiome(float worldX, float worldZ) => 0;
        public float WaterLevel => -100f;
    }
}
