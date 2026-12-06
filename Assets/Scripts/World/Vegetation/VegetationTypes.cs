using Unity.Mathematics;

namespace DarkCrossroad.World
{
    /// <summary>Категория растительности, задающая правило отсева по склону.</summary>
    public enum VegetationKind : byte
    {
        /// <summary>Трава, цветы, кусты: растут на склоне любой крутизны.</summary>
        Plant = 0,
        /// <summary>Дерево: ставится только там, где склон не круче порога биома.</summary>
        Tree = 1,
        /// <summary>Камень: ставится только там, где склон не круче порога биома; на кручах не появляется.</summary>
        Rock = 2,
    }

    /// <summary>Один расставленный экземпляр растительности: позиция, поворот, масштаб, индекс префаба.</summary>
    public struct InstanceData
    {
        /// <summary>Локальная позиция внутри чанка, Y — ровно высота террейна.</summary>
        public float3 Position;
        /// <summary>Поворот только вокруг оси Y.</summary>
        public quaternion Rotation;
        /// <summary>Равномерный масштаб по всем осям.</summary>
        public float3 Scale;
        /// <summary>Индекс записи в таблице префабов; -1 означает отсеянного кандидата.</summary>
        public int PrefabIndex;
    }

    /// <summary>Параметры одного биома для Burst-джобы: копия полей BiomeConfig без ссылок на UnityEngine.Object.</summary>
    public struct BiomeParams
    {
        /// <summary>Плотность растительности биома на чанк, объектов.</summary>
        public float DensityPerChunk;
        /// <summary>Порог склона для деревьев: дерево ставится при slopeDegrees &lt;= этого значения.</summary>
        public float MinSlopeForTrees;
        /// <summary>Порог склона для камней: камень ставится при slopeDegrees &lt;= этого значения; 0 — без ограничения.</summary>
        public float MaxSlopeForRocks;
        /// <summary>Полоса над уровнем воды, внутри которой растительность запрещена, метров.</summary>
        public float WaterAvoidanceBand;
        /// <summary>Радиус запрета растительности вокруг площадок POI, метров.</summary>
        public float PoiAvoidanceRadius;
        /// <summary>Радиус запрета растительности вокруг дорог, метров.</summary>
        public float RoadAvoidanceRadius;
        /// <summary>
        /// Цвет земли биома, линейный RGB: нужен траве для тонирования травинок под почву.
        /// Поле в blittable-структуре обязательно: <see cref="BiomeConfig"/> — managed-объект,
        /// и в Burst-джобу его передать нельзя. Поле дописано В КОНЕЦ: порядок остальных полей
        /// менять нельзя, иначе сломается сериализация уже настроенных биомов.
        /// </summary>
        public float3 GroundColor;
    }

    /// <summary>Запись плоской таблицы префабов: вес, диапазон масштаба и биом-владелец.</summary>
    public struct PrefabEntry
    {
        /// <summary>Индекс биома-владельца или -1 для общих префабов, доступных всем биомам.</summary>
        public int BiomeIndex;
        /// <summary>Вес при взвешенном выборе, обычно умножается на вес биома в точке.</summary>
        public float Weight;
        /// <summary>Минимальный масштаб экземпляра.</summary>
        public float MinScale;
        /// <summary>Максимальный масштаб экземпляра.</summary>
        public float MaxScale;
        /// <summary>Категория, задающая правило отсева по склону.</summary>
        public VegetationKind Kind;
        /// <summary>
        /// Радиус статического препятствия в метрах ДО масштаба экземпляра: ствол дерева,
        /// основание камня. 0 — растение не блокирует движение.
        /// </summary>
        public float ObstacleRadius;
        /// <summary>Высота препятствия в метрах ДО масштаба; 0 — не задана.</summary>
        public float ObstacleHeight;
    }

    /// <summary>Неизменяемые параметры расстановки одного чанка, передаются в джобу по значению.</summary>
    public struct VegetationParams
    {
        /// <summary>Сид мира, вместе с мировыми координатами узла задаёт PRNG кандидата.</summary>
        public int Seed;
        /// <summary>Размер чанка в метрах; сетка высот имеет (ChunkSize + 1) узлов на ось.</summary>
        public int ChunkSize;
        /// <summary>Шаг сетки кандидатов в узлах высот.</summary>
        public int NodeStep;
        /// <summary>Число кандидатов по одной оси чанка.</summary>
        public int GridN;
        /// <summary>Число заполненных элементов в таблице параметров биомов.</summary>
        public int BiomeCount;
        /// <summary>Мировая координата узла (0,0) чанка по X; целая, нужна для стабильного хеша.</summary>
        public int OriginNodeX;
        /// <summary>Мировая координата узла (0,0) чанка по Z; целая, нужна для стабильного хеша.</summary>
        public int OriginNodeZ;
        /// <summary>Уровень воды в метрах.</summary>
        public float WaterLevel;
        /// <summary>Число кандидатов на СУШЕ чанка, к которому нормируется вероятность выживания.</summary>
        public float CandidateDensity;
        /// <summary>Глобальный множитель плотности из VegetationConfig.</summary>
        public float DensityMultiplier;
        /// <summary>Смещение по Y относительно высоты террейна, метров.</summary>
        public float YOffset;
    }
}
