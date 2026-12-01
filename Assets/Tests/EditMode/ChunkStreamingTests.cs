using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;

/// <summary>
/// План стриминга: что грузится, что остаётся в заделе и что выгружается.
/// Гистерезис проверяется как «чанк между радиусом подготовки и радиусом выгрузки не трогается»:
/// без него чанк на границе грузился бы и выгружался каждый кадр.
/// </summary>
public class ChunkStreamingTests
{
    private ChunkStreamingPlanner _planner;
    private List<ChunkCoord> _toLoad;
    private List<ChunkCoord> _toUnload;

    [SetUp]
    public void SetUp()
    {
        _planner = new ChunkStreamingPlanner();
        _toLoad = new List<ChunkCoord>();
        _toUnload = new List<ChunkCoord>();
    }

    /// <summary>План загрузки — круг радиуса подготовки: все координаты внутри радиуса и ни одной вне.</summary>
    [Test]
    public void Plan_LoadsExactlyTheDiskWithinLoadRadius()
    {
        var loaded = new HashSet<ChunkCoord>();
        const int loadRadius = 3;

        _planner.Plan(new ChunkCoord(0, 0), loadRadius, loadRadius + 2, loaded, _toLoad, _toUnload);

        int expected = 0;
        for (int dz = -loadRadius; dz <= loadRadius; dz++)
        {
            for (int dx = -loadRadius; dx <= loadRadius; dx++)
            {
                if (dx * dx + dz * dz <= loadRadius * loadRadius) expected++;
            }
        }

        Assert.AreEqual(expected, _toLoad.Count, "Число чанков в плане загрузки не совпало с площадью круга");
        for (int i = 0; i < _toLoad.Count; i++)
        {
            int dx = _toLoad[i].X;
            int dz = _toLoad[i].Z;
            Assert.LessOrEqual(dx * dx + dz * dz, loadRadius * loadRadius, "В план попал чанк за радиусом подготовки");
        }
    }

    /// <summary>Повторный план с тем же центром не содержит дублей и тех, кто уже загружен.</summary>
    [Test]
    public void Plan_SecondCallWithSameLoadedSet_ProducesNoDuplicates()
    {
        var loaded = new HashSet<ChunkCoord>();
        _planner.Plan(new ChunkCoord(0, 0), 2, 4, loaded, _toLoad, _toUnload);

        // Планировщик не мутирует набор загруженных: его обновляет вызывающий по факту применения.
        for (int i = 0; i < _toLoad.Count; i++) loaded.Add(_toLoad[i]);

        _planner.Plan(new ChunkCoord(0, 0), 2, 4, loaded, _toLoad, _toUnload);

        Assert.IsEmpty(_toLoad, "Повторный план снова грузит уже загруженное");
        Assert.IsEmpty(_toUnload, "Повторный план выгружает чанк внутри радиуса выгрузки");
    }

    /// <summary>Чанк за радиусом подготовки, но внутри радиуса выгрузки остаётся в покое: это гистерезис.</summary>
    [Test]
    public void Plan_ChunkBetweenRadii_IsNeitherLoadedNorUnloaded()
    {
        const int loadRadius = 2;
        const int unloadRadius = 4;
        var boundary = new ChunkCoord(3, 0);

        var loaded = new HashSet<ChunkCoord> { boundary };
        _planner.Plan(new ChunkCoord(0, 0), loadRadius, unloadRadius, loaded, _toLoad, _toUnload);

        Assert.IsFalse(_toUnload.Contains(boundary), "Чанк в полосе гистерезиса выгружен");
        Assert.IsFalse(_toLoad.Contains(boundary), "Чанк в полосе гистерезиса загружается повторно");
    }

    /// <summary>Чанк ровно на радиусе выгрузки остаётся: сравнение строгое, иначе граница мигала бы.</summary>
    [Test]
    public void Plan_ChunkExactlyOnUnloadRadius_IsKept()
    {
        var onRadius = new ChunkCoord(4, 0);
        var loaded = new HashSet<ChunkCoord> { onRadius };

        _planner.Plan(new ChunkCoord(0, 0), 2, 4, loaded, _toLoad, _toUnload);

        Assert.IsFalse(_toUnload.Contains(onRadius), "Чанк ровно на радиусе выгрузки выгружен");
    }

    /// <summary>Выгрузка идёт дальними первыми: под бюджетом времени первым освобождается самый ненужный чанк.</summary>
    [Test]
    public void Plan_UnloadOrder_IsFarthestFirst()
    {
        var loaded = new HashSet<ChunkCoord>
        {
            new ChunkCoord(5, 0),
            new ChunkCoord(20, 0),
            new ChunkCoord(-12, 9),
            new ChunkCoord(7, 7),
        };

        _planner.Plan(new ChunkCoord(0, 0), 2, 4, loaded, _toLoad, _toUnload);

        Assert.AreEqual(loaded.Count, _toUnload.Count, "Не все дальние чанки попали в выгрузку");
        for (int i = 1; i < _toUnload.Count; i++)
        {
            int previous = _toUnload[i - 1].X * _toUnload[i - 1].X + _toUnload[i - 1].Z * _toUnload[i - 1].Z;
            int current = _toUnload[i].X * _toUnload[i].X + _toUnload[i].Z * _toUnload[i].Z;
            Assert.GreaterOrEqual(previous, current, "Выгрузка не отсортирована дальними первыми");
        }
    }

    /// <summary>Загрузка идёт ближними первыми: игрок должен увидеть мир под ногами, а не за горизонтом.</summary>
    [Test]
    public void Plan_LoadOrder_IsNearestFirst()
    {
        _planner.Plan(new ChunkCoord(-7, 3), 5, 8, new HashSet<ChunkCoord>(), _toLoad, _toUnload);

        for (int i = 1; i < _toLoad.Count; i++)
        {
            int dxPrevious = _toLoad[i - 1].X + 7;
            int dzPrevious = _toLoad[i - 1].Z - 3;
            int dxCurrent = _toLoad[i].X + 7;
            int dzCurrent = _toLoad[i].Z - 3;

            int previous = dxPrevious * dxPrevious + dzPrevious * dzPrevious;
            int current = dxCurrent * dxCurrent + dzCurrent * dzCurrent;
            Assert.LessOrEqual(previous, current, "Загрузка не отсортирована ближними первыми");
        }
    }

    /// <summary>Отрицательный центр планирования работает так же, как положительный.</summary>
    [Test]
    public void Plan_NegativeCenter_KeepsTheSameDiskShape()
    {
        var center = new ChunkCoord(-40, -25);
        _planner.Plan(center, 2, 4, new HashSet<ChunkCoord>(), _toLoad, _toUnload);

        for (int i = 0; i < _toLoad.Count; i++)
        {
            int dx = _toLoad[i].X - center.X;
            int dz = _toLoad[i].Z - center.Z;
            Assert.LessOrEqual(dx * dx + dz * dz, 4, "В план попал чанк за радиусом при отрицательном центре");
        }

        CollectionAssert.Contains(_toLoad, center, "Сам центр не попал в план загрузки");
    }

    /// <summary>Пустой набор загруженных не роняет план, а выгрузка в нём пуста.</summary>
    [Test]
    public void Plan_NoLoadedChunks_ProducesEmptyUnload()
    {
        Assert.DoesNotThrow(() => _planner.Plan(new ChunkCoord(0, 0), 1, 3, null, _toLoad, _toUnload));
        Assert.IsNotEmpty(_toLoad, "План загрузки пуст при пустом наборе загруженных");
        Assert.IsEmpty(_toUnload, "Выгрузка не пуста при пустом наборе загруженных");
    }

    /// <summary>Пустые списки на выходе не бросают исключений: планировщик просто ничего не делает.</summary>
    [Test]
    public void Plan_NullOutputLists_DoesNotThrow()
    {
        Assert.DoesNotThrow(() => _planner.Plan(new ChunkCoord(0, 0), 2, 4, new HashSet<ChunkCoord>(), null, null));
    }

    /// <summary>Радиус 0 грузит только текущий чанк: вырожденный случай не должен ломать план.</summary>
    [Test]
    public void Plan_ZeroRadius_LoadsOnlyTheCenterChunk()
    {
        _planner.Plan(new ChunkCoord(3, -3), 0, 2, new HashSet<ChunkCoord>(), _toLoad, _toUnload);

        Assert.AreEqual(1, _toLoad.Count, "Нулевой радиус загрузил больше одного чанка");
        Assert.AreEqual(new ChunkCoord(3, -3), _toLoad[0], "Нулевой радиус загрузил не текущий чанк");
    }
}
