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

    [Test]
    public void Box_BlocksOnlyAboveStepHeight()
    {
        int owner = _map.CreateOwner();
        _map.AddBox(owner, new Vector3(0f, 0.3f, 0f), new Vector2(2f, 2f), 0f, 0.6f); // 0..0.6

        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.61f, 2f), Is.False,
            "Верх ровно в порог шага не блокирует.");
        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.3f, 2f), Is.True,
            "Если ступни ниже верха плиты, она блокирует.");
    }

    [Test]
    public void Box_BelowFeet_DoesNotBlock()
    {
        int owner = _map.CreateOwner();
        _map.AddBox(owner, new Vector3(0f, -3f, 0f), new Vector2(10f, 10f), 0f, 3f); // -4.5..-1.5

        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.61f, 2f), Is.False,
            "Подземное препятствие не должно блокировать поверхность.");
    }

    [Test]
    public void Box_AboveHead_DoesNotBlock()
    {
        int owner = _map.CreateOwner();
        _map.AddBox(owner, new Vector3(0f, 4.5f, 0f), new Vector2(5f, 5f), 0f, 1f); // 4..5

        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.61f, 2f), Is.False,
            "Перекрытие выше макушки не блокирует проход под ним.");
    }

    [Test]
    public void Support_FindsTopWithinStepLimit()
    {
        int owner = _map.CreateOwner();
        _map.AddBox(owner, new Vector3(0f, 0.3f, 0f), new Vector2(2f, 2f), 0f, 0.6f);

        Assert.That(_map.TryGetSupportTop(0f, 0f, 0.61f, out float top), Is.True);
        Assert.That(top, Is.EqualTo(0.6f).Within(1e-4f));
        Assert.That(_map.TryGetSupportTop(0f, 0f, 0.5f, out _), Is.False,
            "Верх выше лимита не должен становиться опорой.");
        Assert.That(_map.TryGetSupportTop(3f, 0f, 0.61f, out _), Is.False,
            "Вне следа препятствия опоры нет.");
    }

    [Test]
    public void Circle_WithBaseAndHeight_BlocksOnlyWithinRange()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, 0f, 0f, 1f, 2f, 3f); // 2..5

        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 2.5f, 3f), Is.True);
        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 5.5f, 7f), Is.False, "Выше верха свободно.");
        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0f, 1.5f), Is.False, "Ниже низа свободно.");
    }

    [Test]
    public void Circle_WithoutHeight_StillBlocksAtAnyY()
    {
        int owner = _map.CreateOwner();
        _map.AddCircle(owner, 0f, 0f, 1f);

        Assert.That(_map.Overlaps(0f, 0f, 0.4f, 100f, 102f), Is.True,
            "Старый вызов без высоты обязан блокировать на любой высоте.");
    }

    [Test]
    public void NotANumberHeight_DoesNotBlockEverything()
    {
        int owner = _map.CreateOwner();
        _map.AddBox(owner, new Vector3(0f, float.NaN, 0f), new Vector2(2f, 2f), 0f, 1f);

        Assert.That(_map.Overlaps(0f, 0f, 0.4f, -100f, 100f), Is.False,
            "NaN в высоте не должен означать «блокирует на любой высоте».");
        Assert.That(_map.TryGetSupportTop(0f, 0f, 100f, out _), Is.False,
            "NaN не должен становиться опорой.");
    }
}
