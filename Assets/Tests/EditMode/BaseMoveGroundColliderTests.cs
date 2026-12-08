using DarkCrossroad.Movement;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Подъём по небольшим возвышенностям: BaseMove должен опираться на дешёвые коллайдеры
/// (лестницы/платформы), когда HeightField не знает о поверхности префаба.
/// </summary>
public class BaseMoveGroundColliderTests
{
    private GameObject _go;
    private GameObject _step;
    private BaseMove _mover;

    [SetUp]
    public void SetUp()
    {
        _go = new GameObject("Mover");
        _go.transform.position = new Vector3(-2f, 0f, 0f);
        _mover = _go.AddComponent<BaseMove>();
        _mover.Configure(null, new StaticObstacleMap());

        _step = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _step.name = "Step";
        _step.transform.position = new Vector3(0f, 0.15f, 0f);
        _step.transform.localScale = new Vector3(2f, 0.3f, 2f);
    }

    [TearDown]
    public void TearDown()
    {
        if (_go != null) Object.DestroyImmediate(_go);
        if (_step != null) Object.DestroyImmediate(_step);
    }

    [Test]
    public void Move_ClimbsSmallStep_WhenColliderGroundEnabled()
    {
        _mover.Move(Vector3.right, 2.2f);
        _mover.ApplyVerticalNow();

        Assert.That(_go.transform.position.x, Is.GreaterThan(-0.2f),
            "Игрок должен дойти до ступени.");
        Assert.That(_go.transform.position.y, Is.GreaterThan(0.2f),
            "Игрок должен подняться на небольшую ступень по коллайдеру опоры.");
    }

    [Test]
    public void Move_DoesNotClimbTallWall()
    {
        _step.transform.position = new Vector3(0f, 1.5f, 0f);
        _step.transform.localScale = new Vector3(2f, 3f, 2f);

        _mover.Move(Vector3.right, 2.2f);
        _mover.ApplyVerticalNow();

        Assert.That(_go.transform.position.y, Is.LessThan(0.7f),
            "Высокая стена не должна становиться ступенькой за один шаг.");
    }
}
