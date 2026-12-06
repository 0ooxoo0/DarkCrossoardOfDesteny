using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Карта статических препятствий: круги (стволы, камни, алтари) и коробки (постройки).
/// Проверки идут без Physics: только пространственный хеш по ячейкам.
/// </summary>
public class StaticObstacleMapTests
{
    private StaticObstacleMap _map;

    [SetUp]
    public void SetUp()
    {
        _map = new StaticObstacleMap();
    }

    [Test]
    public void Circle_BlocksOnlyInsideItsRadius()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, 0f, 0f, 1f);

        Assert.That(_map.Overlaps(0f, 0f, 0.4f), Is.True, "Центр круга обязан блокировать.");
        Assert.That(_map.Overlaps(1.39f, 0f, 0.4f), Is.True, "Касание радиуса обязано блокировать.");
        Assert.That(_map.Overlaps(1.41f, 0f, 0.4f), Is.False, "За радиусом препятствия свободно.");
        Assert.That(_map.Overlaps(0f, 40f, 0.4f), Is.False, "Далёкая точка не должна видеть препятствие.");
    }

    [Test]
    public void Box_RespectsRotation()
    {
        int owner = _map.CreateOwner();
        // Длинная стена 6 x 0.4, повёрнутая на 90 градусов: длинная сторона идёт по Z.
        _map.AddBox(owner, new Vector3(0f, 0f, 0f), new Vector2(3f, 0.2f), 90f);

        Assert.That(_map.Overlaps(0f, 2.9f, 0.4f), Is.True, "Точка вдоль повёрнутой стены обязана блокироваться.");
        Assert.That(_map.Overlaps(2.9f, 0f, 0.4f), Is.False, "Поперёк повёрнутой стены должно быть свободно.");
    }

    [Test]
    public void ReleaseOwner_RemovesAllItsObstacles()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, 0f, 0f, 1f);
        _map.AddCircle(owner, 10f, 10f, 2f);
        Assert.That(_map.Overlaps(0f, 0f, 0.4f), Is.True);

        _map.ReleaseOwner(owner);

        Assert.That(_map.Overlaps(0f, 0f, 0.4f), Is.False, "После выгрузки владельца круг обязан исчезнуть.");
        Assert.That(_map.Overlaps(10f, 10f, 0.4f), Is.False, "Второй круг владельца тоже обязан исчезнуть.");
        Assert.That(_map.OwnerCount, Is.EqualTo(0), "Освобождённый владелец не должен оставаться в таблице.");
    }

    [Test]
    public void LargeBox_IsFoundFromQueryCellsFarFromItsCenter()
    {
        int owner = _map.CreateOwner();
        _map.AddBox(owner, new Vector3(0f, 0f, 0f), new Vector2(30f, 30f), 0f);

        Assert.That(_map.Overlaps(28f, 0f, 0.4f), Is.True,
            "Большая постройка обязана находиться запросом у её края, а не только в центре.");
    }

    [Test]
    public void Clear_RemovesEverything()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, 0f, 0f, 1f);

        _map.Clear();

        Assert.That(_map.Overlaps(0f, 0f, 0.4f), Is.False);
        Assert.That(_map.OwnerCount, Is.EqualTo(0));
    }
}
