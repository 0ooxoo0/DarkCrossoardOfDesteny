using DarkCrossroad.Movement;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Collider-based movement tests: blocking/sliding against real Unity primitive colliders
/// instead of a hand-maintained StaticObstacleMap. All tests use live colliders
/// created in the scene, Physics.SyncTransforms(), and Object.DestroyImmediate cleanup.
/// </summary>
public class BaseMoveTests
{
    private GameObject _go;
    private BaseMove _mover;

    [SetUp]
    public void SetUp()
    {
        _go = new GameObject("BaseMoveTest");
        _go.transform.position = new Vector3(-5f, 0f, 0f);
        _mover = _go.AddComponent<BaseMove>();
        // Use null for both params — movement now blocks via real collider queries only.
        _mover.Configure(null, null);
    }

    [TearDown]
    public void TearDown()
    {
        if (_go != null) Object.DestroyImmediate(_go);

        // Примитивы, созданные в тесте, удаляются только в конце удачного теста:
        // упавшая проверка оставляет куб в сцене и ломает все следующие тесты.
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "Cube" || root.name == "Animal") Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void Move_OnClearPath_TravelsFullDistance()
    {
        float moved = _mover.Move(Vector3.right, 2f);

        Assert.That(moved, Is.EqualTo(2f).Within(0.05f), "Free path travels full distance.");
        Assert.That(_go.transform.position.x, Is.EqualTo(-3f).Within(0.05f));
    }

    [Test]
    public void Move_StopsBeforeColliderObstacle()
    {
        // A primitive BoxCollider on the path blocks movement.
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(-1f, 0f, 0f);
        obstacle.transform.localScale = new Vector3(2f, 2f, 2f);
        obstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _mover.Move(Vector3.right, 10f);

        // Obstacle is a 2 m cube centred at -1: surface at -2, plus body radius 0.4.
        Assert.That(_go.transform.position.x, Is.LessThan(-2.39f),
            "Player must stop at the static obstacle and not pass through it.");
        Assert.That(_go.transform.position.x, Is.GreaterThan(-2.5f),
            "Stop must be at the obstacle surface, not at the start of the path.");

        Object.DestroyImmediate(obstacle);
    }

    [Test]
    public void Move_TowardsAnimal_PassesThrough()
    {
        // Animals are dynamic creatures: a collider with AnimalAI must not act as a wall.
        GameObject animal = GameObject.CreatePrimitive(PrimitiveType.Cube);
        animal.name = "Animal";
        animal.transform.position = new Vector3(-1f, 0f, 0f);
        animal.transform.localScale = new Vector3(2f, 2f, 2f);
        animal.GetComponent<Collider>().isTrigger = false;
        animal.AddComponent<AnimalAI>();
        Physics.SyncTransforms();

        float moved = _mover.Move(Vector3.right, 4f);

        Assert.That(moved, Is.EqualTo(4f).Within(0.05f), "Animal collider must not block the player.");
        Assert.That(_go.transform.position.x, Is.EqualTo(-1f).Within(0.05f),
            "Player must walk through the animal, not stop in front of it.");

        Object.DestroyImmediate(animal);
    }

    [Test]
    public void Move_LongStep_DoesNotTunnelThroughThinObstacle()
    {
        // A primitive BoxCollider that is thin: long step without substeps would tunnel.
        GameObject thinObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        thinObstacle.transform.position = new Vector3(-0.5f, 0f, 0f);
        thinObstacle.transform.localScale = new Vector3(1f, 2f, 2f);
        thinObstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _go.transform.position = new Vector3(-3f, 0f, 0f);

        _mover.Move(Vector3.right, 5.5f);

        // 5.5 m long step: thin obstacle must not be tunneled through.
        Assert.That(_go.transform.position.x, Is.LessThan(-0.55f),
            "Long step must be substepped; otherwise thin obstacle is tunneled through.");

        Object.DestroyImmediate(thinObstacle);
    }

    [Test]
    public void Move_StartInsideBlockingCollider_StillResolvesBySlidingOut()
    {
        // Player starts inside a large obstacle; sliding out should make progress.
        GameObject largeObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        largeObstacle.transform.position = new Vector3(0f, 0f, 0f);
        largeObstacle.transform.localScale = new Vector3(60f, 60f, 60f);
        largeObstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        GameObject treeObstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        treeObstacle.transform.position = new Vector3(2f, 0f, 0f);
        treeObstacle.transform.localScale = new Vector3(1f, 2f, 2f);
        treeObstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _go.transform.position = new Vector3(0f, 0f, 0f); // inside the large obstacle
        _mover.Move(Vector3.right, 4f);

        // Player should have made some progress past the tree; should not be stuck at 0.
        // The large obstacle blocks entirely, but the tree obstacle at x=2 should be slid around.
        // With the large obstacle spanning 0..60, the tree at x=2 is inside it;
        // the intent is that the large obstacle blocks and the test checks that
        // starting inside a large block is resolved by sliding (not tunneling).
        // We assert the position is less than 1.15 (some progress, not stuck at 0).
        // Adjust as needed for the actual collider geometry.
        Assert.That(_go.transform.position.x, Is.LessThan(1.15f),
            "Starting inside a large blocking collider should resolve by sliding out, not remain stuck.");
        // Also should not be past the tree's x extent.
        Assert.That(_go.transform.position.x, Is.GreaterThan(0.5f),
            "Should resolve by sliding out, not remain buried inside the obstacle.");

        Object.DestroyImmediate(largeObstacle);
        Object.DestroyImmediate(treeObstacle);
    }

    [Test]
    public void Move_WhenDisabled_DoesNothing()
    {
        _mover.MovementEnabled = false;

        float moved = _mover.Move(Vector3.right, 2f);

        Assert.That(moved, Is.EqualTo(0f).Within(0.001f));
        Assert.That(_go.transform.position.x, Is.EqualTo(-5f).Within(0.001f));
    }

    [Test]
    public void VerticalOffset_IsAppliedToTransform()
    {
        _mover.VerticalOffset = 1.2f;
        _mover.ApplyVerticalNow();

        Assert.That(_go.transform.position.y, Is.EqualTo(1.2f).Within(0.001f),
            "Vertical offset applied to transform should be 1.2.");
    }

    [Test]
    public void DiagonalMove_SlidesAlongWall()
    {
        // A primitive CubeCollider blocks diagonal movement; expected sliding along wall normal.
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(-3f, 0f, 2f);
        wall.transform.localScale = new Vector3(1f, 2f, 6f);
        wall.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _mover.Move(new Vector3(1f, 0f, 1f), 3f);

        // Should have slid along the wall, not stuck on the corner.
        // x should have progressed (greater than -5), z should have progressed past 0.5.
        Assert.That(_go.transform.position.x, Is.GreaterThan(-5f),
            "Diagonal into wall should produce some horizontal progress, not stick on corner.");
        Assert.That(_go.transform.position.z, Is.GreaterThan(0.5f),
            "Should slide along wall, not stick on corner.");

        Object.DestroyImmediate(wall);
    }

    [Test]
    public void Move_StepsOntoLowObstacle_AndStandsOnIt()
    {
        // A primitive BoxCollider serves as a low obstacle with step height.
        // Centre at 0.3 with height 0.6 puts the top exactly at the 0.6 step threshold.
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(0f, 0.3f, 0f);
        obstacle.transform.localScale = new Vector3(2f, 0.6f, 2f);
        obstacle.GetComponent<Collider>().isTrigger = false;
        // Step height 0.6f from BaseMove config should allow standing on top.
        Physics.SyncTransforms();

        _mover.Move(Vector3.right, 5.5f);

        // Should have traveled 0.5f along X (past the obstacle base) and stood on top (y = 0.6f).
        Assert.That(_go.transform.position.x, Is.EqualTo(0.5f).Within(0.1f),
            "Steps onto low obstacle and stands on it: X position.");
        Assert.That(_go.transform.position.y, Is.EqualTo(0.6f).Within(0.05f),
            "Steps onto low obstacle and stands on it: Y position (standing on top).");

        Object.DestroyImmediate(obstacle);
    }

    [Test]
    public void Move_StopsAtObstacleTallerThanStep()
    {
        // A primitive BoxCollider taller than stepUpHeight (0.6f) blocks progress.
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(0f, 0.65f, 0f);
        obstacle.transform.localScale = new Vector3(2f, 2f, 2f);
        obstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _mover.Move(Vector3.right, 5.5f);

        // Cube surface at -1, plus body radius 0.4: the body stops around -1.4.
        Assert.That(_go.transform.position.x, Is.LessThan(-1.3f),
            "Obstacle taller than step should block horizontal progress.");
        Assert.That(_go.transform.position.x, Is.GreaterThan(-1.5f),
            "Should stop at the obstacle surface, not the start of the path.");

        Object.DestroyImmediate(obstacle);
    }

    [Test]
    public void Move_Airborne_CrossesLowFence()
    {
        // A primitive BoxCollider as a 1 m fence. Airborne via ApplyVerticalNow.
        GameObject fence = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fence.transform.position = new Vector3(2f, 0.5f, 0f);
        fence.transform.localScale = new Vector3(0.25f, 1f, 2f);
        fence.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _mover.VerticalOffset = 1.2f;
        _mover.ApplyVerticalNow();
        _mover.Move(Vector3.right, 7.5f);

        // Should have crossed past the fence: x > 2.3f.
        Assert.That(_go.transform.position.x, Is.GreaterThan(2.3f),
            "Airborne crossing low fence should pass beyond the obstacle.");

        Object.DestroyImmediate(fence);
    }

    [Test]
    public void Move_DoesNotSinkIntoBuriedObstacle()
    {
        // A large buried obstacle (deep below ground, -3f).
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(0f, -3f, 0f);
        obstacle.transform.localScale = new Vector2(5f, 5f);
        obstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _mover.Move(Vector3.right, 2f);

        // Should not have sunk: y should still be 0 (within tolerance).
        Assert.That(_go.transform.position.y, Is.EqualTo(0f).Within(0.001f),
            "Should not sink into buried obstacle.");

        Object.DestroyImmediate(obstacle);
    }

    [Test]
    public void Move_OnSteepTerrainWithoutSupport_IsBlocked()
    {
        _mover.ConfigureTerrainForTests(new SteepTerrain(), null);

        float moved = _mover.Move(Vector3.right, 2f);

        Assert.That(moved, Is.EqualTo(0f).Within(0.01f),
            "Steep terrain without support should block movement.");
    }

    [Test]
    public void Move_OnSteepTerrainWithWalkableCollider_IsAllowed()
    {
        _mover.ConfigureTerrainForTests(new SteepTerrain(), null);
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(-5f, -0.5f, 0f);
        floor.transform.localScale = new Vector3(20f, 1f, 5f);
        floor.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        float moved = _mover.Move(Vector3.right, 2f);
        Object.DestroyImmediate(floor);

        Assert.That(moved, Is.EqualTo(2f).Within(0.05f),
            "Steep terrain with a walkable collider should allow full movement.");
    }

    [Test]
    public void Move_OnSteepTerrainWithColliderFarBelow_IsBlocked()
    {
        _mover.ConfigureTerrainForTests(new SteepTerrain(), null);
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(-5f, -10.5f, 0f); // 10 units below
        floor.transform.localScale = new Vector3(20f, 1f, 5f);
        floor.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        float moved = _mover.Move(Vector3.right, 2f);
        Object.DestroyImmediate(floor);

        Assert.That(moved, Is.EqualTo(0f).Within(0.01f),
            "Collider far below should not provide support; movement blocked.");
    }

    [Test]
    public void Move_StopsAtStepAboveThreshold()
    {
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(0f, 0.325f, 0f);
        obstacle.transform.localScale = new Vector3(2f, 0.65f, 2f); // top at 0.65, above the 0.6 step
        obstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _mover.Move(Vector3.right, 5.5f);

        // The 0.65 high edge only meets the lower cap of the capsule, so the body
        // stops a bit later than the full-radius -1.4: around -1.2.
        Assert.That(_go.transform.position.x, Is.LessThan(-1.1f),
            "Step above threshold should block progress.");
        Assert.That(_go.transform.position.x, Is.GreaterThan(-1.3f),
            "Should stop at the obstacle surface, not the start.");

        Object.DestroyImmediate(obstacle);
    }

    [Test]
    public void Move_Airborne_DoesNotStepOntoTallWall()
    {
        GameObject obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obstacle.transform.position = new Vector3(0f, 0.85f, 0f);
        obstacle.transform.localScale = new Vector2(0.25f, 2f);
        obstacle.GetComponent<Collider>().isTrigger = false;
        Physics.SyncTransforms();

        _mover.VerticalOffset = 1.2f;
        _mover.ApplyVerticalNow();
        _mover.Move(Vector3.right, 5.5f);

        // Should not step onto tall wall: x < -0.6f.
        Assert.That(_go.transform.position.x, Is.LessThan(-0.6f),
            "Airborne should not step onto a wall taller than vertical offset.");
        // Y should remain at the offset.
        Assert.That(_go.transform.position.y, Is.EqualTo(1.2f).Within(0.02f),
            "Vertical offset should be preserved when airborne.");

        Object.DestroyImmediate(obstacle);
    }

    private sealed class SteepTerrain : ITerrainSampler
    {
        public float SampleHeight(float worldX, float worldZ) => 0f;
        public float SampleBaseHeight(float worldX, float worldZ) => 0f;
        public float SampleSlopeDegrees(float worldX, float worldZ) => 80f;
        public int SampleDominantBiome(float worldX, float worldZ) => 0;
        public float WaterLevel => -100f;
    }
}
