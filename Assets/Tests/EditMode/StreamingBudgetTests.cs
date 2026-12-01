using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Двухуровневый стриминг M6: слои готовности, бюджет времени как «не начинать новую операцию»,
/// пул ChunkData и независимость радиуса отрисовки от радиуса подготовки.
/// </summary>
public class StreamingBudgetTests
{
    private const int ChunkSize = 64;

    /// <summary>Чанк между renderRadius и targetRadius обязан остаться MeshApplied: готов, но не виден.</summary>
    [Test]
    public void ChunkBetweenRadii_StaysMeshApplied_NotVisible()
    {
        Chunk visible = CreateChunk(new ChunkCoord(2, 0));
        Chunk reserve = CreateChunk(new ChunkCoord(6, 0));
        try
        {
            ChunkCoord center = new ChunkCoord(0, 0);
            const int renderRadius = 5;

            Assert.IsTrue(ChunkManager.ApplyVisibility(visible, center, renderRadius), "Ближний чанк не переключился в видимое");
            Assert.AreEqual(ChunkState.Visible, visible.State, "Ближний чанк не стал Visible");
            Assert.IsTrue(visible.IsVisible, "Рендер ближнего чанка выключен");

            // Дистанция 6 > 5: чанк подготовлен, но за пределами радиуса отрисовки.
            Assert.IsFalse(ChunkManager.ApplyVisibility(reserve, center, renderRadius), "Дальний чанк переключил видимость");
            Assert.AreEqual(ChunkState.MeshApplied, reserve.State, "Чанк в заделе не остался MeshApplied");
            Assert.IsFalse(reserve.IsVisible, "Рендер чанка в заделе включён");
        }
        finally
        {
            Object.DestroyImmediate(visible.gameObject);
            Object.DestroyImmediate(reserve.gameObject);
        }
    }

    /// <summary>Повторная проверка видимости не переключает состояние: иначе батчи перестраивались бы каждый кадр.</summary>
    [Test]
    public void ApplyVisibility_SecondCall_ReportsNoChange()
    {
        Chunk chunk = CreateChunk(new ChunkCoord(1, 0));
        try
        {
            Assert.IsTrue(ChunkManager.ApplyVisibility(chunk, new ChunkCoord(0, 0), 5));
            Assert.IsFalse(ChunkManager.ApplyVisibility(chunk, new ChunkCoord(0, 0), 5), "Повторная проверка отчиталась об изменении");
        }
        finally
        {
            Object.DestroyImmediate(chunk.gameObject);
        }
    }

    /// <summary>При нулевом бюджете в кадре не начинается ни одна операция: цикл применения пуст.</summary>
    [Test]
    public void FrameBudget_ZeroMs_AllowsNoOperation()
    {
        var exhausted = new FrameBudget(0f);
        Assert.IsFalse(exhausted.HasTimeLeft(), "Нулевой бюджет разрешил начать операцию");

        var roomy = new FrameBudget(1000f);
        Assert.IsTrue(roomy.HasTimeLeft(), "Большой бюджет запретил операцию");
        Assert.GreaterOrEqual(roomy.ElapsedMs, 0d, "Время шага отрицательное");
    }

    /// <summary>Смена радиуса отрисовки не трогает радиус подготовки: это независимые параметры.</summary>
    [Test]
    public void RenderRadius_DoesNotAffectTargetRadius()
    {
        WorldConfig cfg = ScriptableObject.CreateInstance<WorldConfig>();
        try
        {
            SetPrivate(cfg, "_renderRadiusChunks", 5);
            SetPrivate(cfg, "_targetRadiusChunks", 12);
            Assert.AreEqual(5, cfg.RenderRadiusChunks);
            Assert.AreEqual(12, cfg.TargetRadiusChunks);

            SetPrivate(cfg, "_renderRadiusChunks", 3);
            Assert.AreEqual(3, cfg.RenderRadiusChunks, "Новый радиус отрисовки не применился");
            Assert.AreEqual(12, cfg.TargetRadiusChunks, "Радиус подготовки поехал за радиусом отрисовки");
        }
        finally
        {
            Object.DestroyImmediate(cfg);
        }
    }

    /// <summary>Задел меньше видимого поднимается до видимого: OnValidate сообщает и возвращает управление.</summary>
    [Test]
    public void OnValidate_TargetSmallerThanRender_RaisesTarget()
    {
        WorldConfig cfg = ScriptableObject.CreateInstance<WorldConfig>();
        try
        {
            SetPrivate(cfg, "_renderRadiusChunks", 8);
            SetPrivate(cfg, "_targetRadiusChunks", 4);

            // OnValidate обязан сообщить об ошибке настройки и вернуть управление, а не бросить исключение.
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, "WorldConfig: targetRadiusChunks меньше renderRadiusChunks; поднят до renderRadiusChunks");
            InvokeOnValidate(cfg);

            Assert.AreEqual(8, cfg.TargetRadiusChunks, "targetRadius не поднялся до renderRadius");
        }
        finally
        {
            Object.DestroyImmediate(cfg);
        }
    }

    /// <summary>Пул ChunkData переиспользует буферы: CreatedCount не растёт при повторных выдачах.</summary>
    [Test]
    public void ChunkDataPool_ReusesBuffers_CreatedCountStable()
    {
        var pool = new ChunkDataPool();

        ChunkData first = pool.Rent(ChunkSize, 4, new ChunkCoord(0, 0));
        Assert.AreEqual(1, pool.CreatedCount, "Первый Rent не создал буфер");
        pool.Return(first);

        for (int i = 0; i < 3; i++)
        {
            ChunkData rented = pool.Rent(ChunkSize, 4, new ChunkCoord(i, i));
            Assert.AreSame(first, rented, "Пул выдал новый буфер вместо переиспользования");
            Assert.AreEqual(1, pool.CreatedCount, "CreatedCount вырос на круге " + i);
            pool.Return(rented);
        }

        Assert.AreEqual(1, pool.CountInPool, "В пуле осталось неверное число буферов");
    }

    /// <summary>Reset при выдаче из пула меняет координату и версию, но не перевыделяет массивы.</summary>
    [Test]
    public void ChunkDataPool_Rent_ResetsCoordAndKeepsArrays()
    {
        var pool = new ChunkDataPool();
        ChunkData data = pool.Rent(ChunkSize, 4, new ChunkCoord(1, 1));
        float[] heights = data.Heights;

        pool.Return(data);
        ChunkData again = pool.Rent(ChunkSize, 4, new ChunkCoord(9, -3));

        Assert.AreEqual(new ChunkCoord(9, -3), again.Coord, "Reset не применил новую координату");
        Assert.AreSame(heights, again.Heights, "Массив высот перевыделен, пул не работает");
        Assert.AreEqual(2, again.Version, "Версия не выросла при повторной выдаче");
    }

    /// <summary>Возврат ChunkData с живым MeshData — ошибка вызывающего, пул её не проглатывает.</summary>
    [Test]
    public void ChunkDataPool_ReturnWithLiveMeshData_Throws()
    {
        var pool = new ChunkDataPool();
        ChunkData data = pool.Rent(ChunkSize, 4, new ChunkCoord(0, 0));
        data.MeshData = NativeMeshData.Allocate(3, 3);
        try
        {
            Assert.Throws<System.InvalidOperationException>(() => pool.Return(data), "Пул принял буфер с живой нативной памятью");
        }
        finally
        {
            data.DisposeNativeBuffers();
        }
    }

    /// <summary>Выгрузка идёт дальними первыми: список сортируется по убыванию дистанции.</summary>
    [Test]
    public void Planner_SortsUnloadFarthestFirst()
    {
        var planner = new ChunkStreamingPlanner();
        var loaded = new HashSet<ChunkCoord>
        {
            new ChunkCoord(0, 0),
            new ChunkCoord(9, 0),
            new ChunkCoord(6, 0),
            new ChunkCoord(7, 0),
        };
        var toLoad = new List<ChunkCoord>();
        var toUnload = new List<ChunkCoord>();

        planner.Plan(new ChunkCoord(0, 0), 2, 4, loaded, toLoad, toUnload);

        Assert.GreaterOrEqual(toUnload.Count, 3, "Дальние чанки не попали в выгрузку");
        for (int i = 1; i < toUnload.Count; i++)
        {
            int previous = toUnload[i - 1].X * toUnload[i - 1].X + toUnload[i - 1].Z * toUnload[i - 1].Z;
            int current = toUnload[i].X * toUnload[i].X + toUnload[i].Z * toUnload[i].Z;
            Assert.GreaterOrEqual(previous, current, "Выгрузка не отсортирована дальними первыми");
        }
    }

    /// <summary>Создаёт чанк с применённым мешем и выключенным рендером: состояние MeshApplied.</summary>
    private static Chunk CreateChunk(ChunkCoord coord)
    {
        var go = new GameObject("Chunk" + coord.X + "_" + coord.Z);
        var meshFilter = go.AddComponent<MeshFilter>();
        var meshRenderer = go.AddComponent<MeshRenderer>();
        var chunk = go.AddComponent<Chunk>();

        chunk.Bind(meshFilter, meshRenderer, null, ChunkSize);
        chunk.SetCoord(coord);
        chunk.MarkMeshApplied();
        return chunk;
    }

    /// <summary>Пишет в приватное [SerializeField]-поле конфига, минуя инспектор.</summary>
    private static void SetPrivate(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Поле " + fieldName + " не найдено в " + target.GetType().Name);
        field.SetValue(target, value);
    }

    /// <summary>Вызывает приватный OnValidate конфига так же, как это делает инспектор.</summary>
    private static void InvokeOnValidate(WorldConfig cfg)
    {
        var method = typeof(WorldConfig).GetMethod("OnValidate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(method, "OnValidate не найден в WorldConfig");
        method.Invoke(cfg, null);
    }
}
