using System.Collections;
using DarkCrossroad.Movement;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// PlayMode-проверки реальной физики: падение на коллайдер, прыжок, ходьба,
/// склон, ступень и защита от туннелирования на высокой скорости.
/// Никаких записей transform.position в движении — только Rigidbody.
/// </summary>
public class PhysicsMovementPlayModeTests
{
    private static readonly Vector3 Origin = new Vector3(50000f, 0f, 50000f);

    private GameObject _root;
    private GameObject _floor;
    private BaseMove _mover;
    private Rigidbody _body;

    [SetUp]
    public void SetUp()
    {
        Time.timeScale = 1f;
        Physics.gravity = new Vector3(0f, -9.81f, 0f);

        _root = new GameObject("PhysicsTestRoot");
        _floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _floor.name = "Floor";
        _floor.transform.SetParent(_root.transform, false);
        _floor.transform.position = Origin + new Vector3(0f, -0.5f, 0f);
        _floor.transform.localScale = new Vector3(200f, 1f, 200f);

        CreateBody(Origin + new Vector3(0f, 3f, 0f));
    }

    [TearDown]
    public void TearDown()
    {
        if (_root != null) Object.Destroy(_root);
        Time.timeScale = 1f;
        Physics.gravity = new Vector3(0f, -9.81f, 0f);
    }

    [UnityTest]
    public IEnumerator FallsOntoCollider_AndRests()
    {
        yield return WaitFixed(1.2f);

        Assert.That(_body.position.y, Is.EqualTo(Origin.y).Within(0.18f),
            "Тело должно лечь на коллайдер пола, а не провалиться.");
        Assert.That(_mover.IsPhysicallyGrounded, Is.True, "Опора должна определяться.");
        Assert.That(_body.linearVelocity.magnitude, Is.LessThan(0.4f), "В покое тело не едет.");
    }

    [UnityTest]
    public IEnumerator Jump_RaisesAndLands()
    {
        yield return WaitFixed(1.0f);
        float startY = _body.position.y;

        Assert.That(_mover.Jump(1.2f), Is.True, "Прыжок с земли должен сработать.");

        yield return WaitFixed(0.30f);
        Assert.That(_body.position.y, Is.GreaterThan(startY + 0.35f),
            "За 0.3 с тело должно подняться по физической дуге.");

        yield return WaitFixed(1.2f);
        Assert.That(_body.position.y, Is.EqualTo(startY).Within(0.2f),
            "После прыжка тело возвращается на пол.");
        Assert.That(_mover.IsPhysicallyGrounded, Is.True);
    }

    [UnityTest]
    public IEnumerator Move_Forward_TravelsAndStops()
    {
        yield return WaitFixed(0.8f);
        float startZ = _body.position.z;

        float end = Time.time + 0.6f;
        while (Time.time < end)
        {
            _mover.Move(Vector3.forward, 5f * Time.deltaTime);
            yield return null;
        }

        Assert.That(_body.position.z, Is.GreaterThan(startZ + 1.5f),
            "Rigidbody должен реально проехать вперёд, а не только получить скорость.");

        yield return WaitFixed(0.5f);
        Vector3 velocity = _body.linearVelocity;
        Assert.That(new Vector2(velocity.x, velocity.z).magnitude, Is.LessThan(0.15f),
            "Без запроса движения тело должно остановиться.");
    }

    [UnityTest]
    public IEnumerator Step_ClimbsLowStep()
    {
        GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
        step.name = "Step";
        step.transform.SetParent(_root.transform, false);
        step.transform.position = Origin + new Vector3(7.5f, 0.15f, 0f);
        step.transform.localScale = new Vector3(12f, 0.3f, 4f);

        MoveBody(Origin + new Vector3(0f, 0.02f, 0f));
        yield return WaitFixed(0.8f);

        for (int i = 0; i < 90; i++)
        {
            _mover.Move(Vector3.right, 5f * Time.deltaTime);
            yield return null;
        }

        Assert.That(_body.position.y, Is.GreaterThan(0.2f),
            "Тело должно подняться на уступ 0.3 м через step-up.");
        Assert.That(_body.position.x, Is.GreaterThan(Origin.x + 1.0f),
            "Тело должно продвинуться на уступ, а не упереться в его грань.");
    }

    [UnityTest]
    public IEnumerator WalkableSlope_CanBeClimbed()
    {
        Object.Destroy(_floor);
        yield return null;

        GameObject ramp = CreateRamp(30f);
        MoveBody(Origin + new Vector3(0f, 0.15f, 0f));
        yield return WaitFixed(0.8f);

        float startY = _body.position.y;
        float end = Time.time + 1.0f;
        while (Time.time < end)
        {
            _mover.Move(Vector3.right, 5f * Time.deltaTime);
            yield return null;
        }

        Assert.That(_body.position.y, Is.GreaterThan(startY + 0.4f),
            "По склону 30° тело должно подниматься вверх.");
    }

    [UnityTest]
    public IEnumerator SteepSlope_IsNotClimbed()
    {
        Object.Destroy(_floor);
        yield return null;

        GameObject ramp = CreateRamp(60f);
        MoveBody(Origin + new Vector3(0f, 0.15f, 0f));
        yield return WaitFixed(0.8f);

        float startY = _body.position.y;
        float end = Time.time + 1.0f;
        while (Time.time < end)
        {
            _mover.Move(Vector3.right, 5f * Time.deltaTime);
            yield return null;
        }

        Assert.That(_body.position.y, Is.LessThan(startY + 0.5f),
            "Склон 60° не должен проходиться как лестница: тело обязано скользить вниз или стоять.");
    }

    [UnityTest]
    public IEnumerator HighSpeed_DoesNotTunnelThroughThinWall()
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Wall";
        wall.transform.SetParent(_root.transform, false);
        wall.transform.position = Origin + new Vector3(3f, 1.5f, 0f);
        wall.transform.localScale = new Vector3(0.12f, 3f, 12f);

        MoveBody(Origin + new Vector3(0f, 0.02f, 0f));
        yield return WaitFixed(0.8f);

        float end = Time.time + 0.7f;
        while (Time.time < end)
        {
            // 30 м/с — предел, на котором раньше трансформ проскакивал тонкие стены.
            _mover.Move(Vector3.right, 30f * Time.deltaTime);
            yield return null;
        }

        Assert.That(_body.position.x, Is.LessThan(Origin.x + 2.8f),
            "ContinuousDynamic Rigidbody не должен проскакивать тонкую стену на 30 м/с.");
        Assert.That(_body.position.x, Is.GreaterThan(Origin.x + 0.5f),
            "Тело должно доехать до стены, а не остаться на старте.");
    }

    private void CreateBody(Vector3 position)
    {
        GameObject go = new GameObject("Mover");
        go.tag = "Player";
        go.transform.SetParent(_root.transform, false);
        go.transform.position = position;
        _mover = go.AddComponent<BaseMove>();
        _mover.Configure(null, null);
        // Тест проверяет игрока: дальней kinematic-оптимизации здесь быть не должно.
        _mover.KinematicWhenFar = false;
        _body = _mover.Body;
    }

    private void MoveBody(Vector3 position)
    {
        _mover.Teleport(position, Quaternion.identity);
    }

    private GameObject CreateRamp(float angleDegrees)
    {
        GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ramp.name = "Ramp";
        ramp.transform.SetParent(_root.transform, false);
        ramp.transform.position = Origin;
        ramp.transform.rotation = Quaternion.Euler(0f, 0f, angleDegrees);
        ramp.transform.localScale = new Vector3(4f, 1f, 4f);
        return ramp;
    }

    private static IEnumerator WaitFixed(float seconds)
    {
        float end = Time.time + seconds;
        while (Time.time < end) yield return new WaitForFixedUpdate();
    }
}
