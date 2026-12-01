using DarkCrossroad.World;
using NUnit.Framework;

/// <summary>
/// Плоскость воды: размер выводится из радиуса отрисовки, а не задаётся вручную.
/// Ошибка в размере даёт либо полосы без воды по краям обзора, либо лишние километры
/// водной глади, которые всё равно скрыты туманом и только тратят fill rate.
/// </summary>
public class WaterPlaneTests
{
    private const int ChunkSize = 64;

    /// <summary>Диаметр видимой зоны: сторона плоскости не может быть меньше него.</summary>
    [Test]
    public void PlaneSize_CoversVisibleDiameter()
    {
        const int radius = 5;
        float diameter = 2f * ChunkSize * radius;      // 640 м
        float size = WaterFollower.ComputeSize(ChunkSize, radius, 1f);
        Assert.AreEqual(diameter, size, 0.01f, "Плоскость уже видимой зоны: по краям будут полосы без воды");
    }

    /// <summary>Запас обязателен: при сдвиге на шаг сетки край не должен оголяться.</summary>
    [Test]
    public void PlaneSize_WithMargin_ExceedsDiameter()
    {
        float diameter = 2f * ChunkSize * 5;
        float size = WaterFollower.ComputeSize(ChunkSize, 5, 1.2f);
        Assert.Greater(size, diameter, "Запас не применён");
        Assert.AreEqual(diameter * 1.2f, size, 0.01f, "Запас посчитан неверно");
    }

    /// <summary>
    /// Размер не должен расти «на всякий случай»: 4 км глади при тумане на 320 м — чистый overdraw.
    /// </summary>
    [Test]
    public void PlaneSize_StaysNearFogRange()
    {
        float size = WaterFollower.ComputeSize(ChunkSize, 5, 1.2f);
        Assert.Less(size, 1000f, "Плоскость воды несоразмерна радиусу отрисовки");
    }

    /// <summary>Радиус отрисовки влияет на размер линейно.</summary>
    [Test]
    public void PlaneSize_ScalesWithRenderRadius()
    {
        float small = WaterFollower.ComputeSize(ChunkSize, 5, 1.2f);
        float large = WaterFollower.ComputeSize(ChunkSize, 10, 1.2f);
        Assert.AreEqual(small * 2f, large, 0.01f, "Размер не масштабируется с радиусом отрисовки");
    }

    /// <summary>
    /// Смещение кратно размеру чанка: при непрерывном следовании плоскость «плывёт»
    /// относительно рельефа, и береговая линия дрожит.
    /// </summary>
    [Test]
    public void Snapping_IsMultipleOfChunkSize()
    {
        // 10 / 64 = 0.156 -> ближайшее целое 0.
        Assert.AreEqual(0f, WaterFollower.SnapToGrid(10f, ChunkSize), "10 м должны округлиться до 0");
        // 100 / 64 = 1.5625 -> ближайшее целое 2, а не 1: округление идёт к БЛИЖАЙШЕМУ узлу.
        Assert.AreEqual(128f, WaterFollower.SnapToGrid(100f, ChunkSize), "100 м должны округлиться до 128");
        Assert.AreEqual(128f, WaterFollower.SnapToGrid(130f, ChunkSize), "130 м должны округлиться до 128");
        Assert.AreEqual(-128f, WaterFollower.SnapToGrid(-100f, ChunkSize), "Отрицательные координаты тоже округляются");
    }

    /// <summary>Округление не сдвигает воду больше чем на половину чанка — иначе край обзора оголится.</summary>
    [Test]
    public void Snapping_ShiftNeverExceedsHalfChunk()
    {
        for (float x = -500f; x <= 500f; x += 7f)
        {
            float shift = System.Math.Abs(WaterFollower.SnapToGrid(x, ChunkSize) - x);
            Assert.LessOrEqual(shift, ChunkSize * 0.5f + 0.001f, $"Сдвиг {shift} при x={x} больше половины чанка");
        }
    }

    /// <summary>Нулевой размер чанка не должен приводить к делению на ноль.</summary>
    [Test]
    public void Snapping_ZeroChunkSize_ReturnsInput()
    {
        Assert.AreEqual(42f, WaterFollower.SnapToGrid(42f, 0), "Нулевой размер чанка должен отключать округление");
    }
}
