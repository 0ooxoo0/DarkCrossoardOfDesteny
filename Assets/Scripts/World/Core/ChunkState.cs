namespace DarkCrossroad.World
{
    /// <summary>Жизненный цикл чанка в стриминге: данные, меш и рендер — разные слои готовности.</summary>
    public enum ChunkState
    {
        /// <summary>Чанк не загружен, данных нет.</summary>
        Unloaded = 0,
        /// <summary>Чанк в очереди на фоновую генерацию.</summary>
        Queued = 1,
        /// <summary>Чанк генерируется в фоне.</summary>
        Generating = 2,
        /// <summary>ChunkData готов и лежит в очереди, меш ещё НЕ применён.</summary>
        DataReady = 3,
        /// <summary>Меш применён, рендер ВЫКЛЮЧЕН: чанк в заделе и ждёт подхода игрока.</summary>
        MeshApplied = 4,
        /// <summary>Рендер ВКЛЮЧЁН: чанк внутри renderRadius.</summary>
        Visible = 5,
        /// <summary>Генерация завершилась ошибкой.</summary>
        Failed = 6,
    }
}
