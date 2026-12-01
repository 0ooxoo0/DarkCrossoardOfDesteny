namespace DarkCrossroad.World
{
    /// <summary>
    /// Рельеф для планировщика дорог: чистые функции мировых координат, без доступа к ChunkData.
    /// Путь проходит и через незагруженные чанки, поэтому опираться на данные конкретного чанка нельзя.
    /// Интерфейс нужен тестам: на реальном HeightField плоскую карту, хребет или озеро не получить,
    /// а синтетический рельеф даёт воспроизводимые проверки стоимости и запретов.
    /// </summary>
    public interface ITerrainSampler
    {
        /// <summary>Высота рельефа в метрах в мировой точке.</summary>
        float SampleHeight(float worldX, float worldZ);

        /// <summary>Высота рельефа без flattening площадок POI: карте нужен рельеф, а не площадки.</summary>
        float SampleBaseHeight(float worldX, float worldZ);

        /// <summary>Крутизна склона в градусах в мировой точке.</summary>
        float SampleSlopeDegrees(float worldX, float worldZ);

        /// <summary>Индекс доминирующего биома в мировой точке.</summary>
        int SampleDominantBiome(float worldX, float worldZ);

        /// <summary>Уровень воды в метрах: ниже него клетка считается водой.</summary>
        float WaterLevel { get; }
    }
}
