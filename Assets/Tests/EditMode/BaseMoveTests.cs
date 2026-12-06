using DarkCrossroad.Movement;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Единое движение: горизонтальный шаг, swept-проверка статики и вертикальное смещение прыжка.
/// HeightField в тестах не задаётся: проверяется только то, что не требует рельефа.
/// </summary>
public class BaseMoveTests
{
    private GameObject _go;
    private BaseMove _mover;
    private StaticObstacleMap _map;

    [SetUp]
    public void SetUp()
    {
        _map = new StaticObstacleMap();
        _go = new GameObject("BaseMoveTest");
        _go.transform.position = new Vector3(-5f, 0f, 0f);
        _mover = _go.AddComponent<BaseMove>();
        _mover.Configure(null, _map);
    }

    [TearDown]
    public void TearDown()
    {
        if (_go != null) Object.DestroyImmediate(_go);
    }

    [Test]
    public void Move_OnClearPath_TravelsFullDistance()
    {
        float moved = _mover.Move(Vector3.right, 2f);

        Assert.That(moved, Is.EqualTo(2f).Within(0.05f), "Свободный путь проходится целиком.");
        Assert.That(_go.transform.position.x, Is.EqualTo(-3f).Within(0.05f));
    }

    [Test]
    public void Move_StopsBeforeStaticObstacle()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, 0f, 0f, 1f);

        _mover.Move(Vector3.right, 10f);

        // Радиус тела 0.4 + радиус ствола 1.0: центр не должен зайти дальше -1.4.
        Assert.That(_go.transform.position.x, Is.LessThan(-1.39f),
            "Игрок обязан упереться в статику и не пройти сквозь неё.");
        Assert.That(_go.transform.position.x, Is.GreaterThan(-2f),
            "Остановка должна быть у поверхности препятствия, а не в начале пути.");
    }

    [Test]
    public void Move_LongStep_DoesNotTunnelThroughThinObstacle()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, 0f, 0f, 0.2f);
        _go.transform.position = new Vector3(-3f, 0f, 0f);

        // 5.5 м — длина кувырка: без подшагов тонкое препятствие было бы пройдено насквозь.
        _mover.Move(Vector3.right, 5.5f);

        Assert.That(_go.transform.position.x, Is.LessThan(-0.55f),
            "Длинный шаг обязан проверяться подшагами, иначе тонкое препятствие туннелируется.");
    }

    [Test]
    public void Move_StartInsideLargeBox_StillBlockedByTree()
    {
        // Регрессия: деревня регистрировалась одной коробкой в сотни метров. Тело оказывалось
        // «внутри препятствия», и проверка статики отключалась целиком — игрок шёл сквозь деревья.
        int boxOwner = _map.CreateOwner();
        _map.AddBox(boxOwner, new Vector3(0f, 0f, 0f), new Vector2(60f, 60f));

        int treeOwner = _map.CreateOwner();
        _map.AddCircle(treeOwner, 2f, 0f, 0.5f);

        _go.transform.position = new Vector3(0f, 0f, 0f); // тело стоит внутри большой коробки
        _mover.Move(Vector3.right, 4f);

        // Радиус тела 0.4 + ствол 0.5: центр не должен зайти дальше 1.1.
        Assert.That(_go.transform.position.x, Is.LessThan(1.15f),
            "Ствол обязан остановить игрока, даже если он стартует внутри большой коробки.");
        Assert.That(_go.transform.position.x, Is.GreaterThan(0.5f),
            "Игрок должен выйти из стартовой точки и упереться в дерево, а не замереть.");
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
            "Прыжок обязан поднимать трансформ на высоту смещения.");
    }

    [Test]
    public void DiagonalMove_SlidesAlongObstacle()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, -3f, 2f, 1f);
        _go.transform.position = new Vector3(-5f, 0f, 0f);

        // Идём по диагонали в стену: полный шаг блокируется, но скольжение по X обязано остаться.
        _mover.Move(new Vector3(1f, 0f, 1f), 3f);

        Assert.That(_go.transform.position.x, Is.GreaterThan(-5f),
            "Упёршись в препятствие, персонаж обязан скользить вдоль него, а не замирать.");
    }
}
