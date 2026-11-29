namespace DarkCrossroad.World
{
    /// <summary>Жизненный цикл чанка в стриминге.</summary>
    public enum ChunkState
    {
        /// <summary>Чанк не загружен, данных нет.</summary>
        Unloaded = 0,
        /// <summary>Чанк в очереди на фоновую генерацию.</summary>
        Queued = 1,
        /// <summary>Чанк генерируется в фоне.</summary>
        Generating = 2,
        /// <summary>Чанк сгенерирован и применён в main thread.</summary>
        Ready = 3,
        /// <summary>Генерация завершилась ошибкой.</summary>
        Failed = 4,
    }
}
