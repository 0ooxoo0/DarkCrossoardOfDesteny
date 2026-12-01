using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Burst-расстановка растительности по сетке кандидатов чанка.
    /// Каждый кандидат пишет только в свой индекс выходного массива, поэтому результат
    /// не зависит от порядка выполнения потоков и от расписания джобы.
    /// </summary>
    [BurstCompile(FloatMode = FloatMode.Deterministic)]
    public struct VegetationPlacementJob : IJobParallelFor
    {
        /// <summary>Соль PRNG расстановки, отделяет её от прочих потребителей хеша координат.</summary>
        private const int PlacementSalt = 7;

        [ReadOnly] private NativeArray<float> _heights;
        [ReadOnly] private NativeArray<float> _candidateWeights;
        [ReadOnly] private NativeArray<BiomeParams> _biomes;
        [ReadOnly] private NativeArray<PrefabEntry> _prefabs;

        private VegetationParams _params;

        // WriteOnly не ставится: Execute сначала сбрасывает свою ячейку в «отсеян»,
        // и это единственная запись в неё за весь проход.
        private NativeArray<InstanceData> _out;

        /// <summary>Собирает джобу расстановки для одного чанка.</summary>
        public VegetationPlacementJob(
            NativeArray<float> heights,
            NativeArray<float> candidateWeights,
            NativeArray<BiomeParams> biomes,
            NativeArray<PrefabEntry> prefabs,
            VegetationParams parameters,
            NativeArray<InstanceData> output)
        {
            _heights = heights;
            _candidateWeights = candidateWeights;
            _biomes = biomes;
            _prefabs = prefabs;
            _params = parameters;
            _out = output;
        }

        /// <summary>Обрабатывает одного кандидата по индексу сетки кандидатов.</summary>
        public void Execute(int index)
        {
            InstanceData rejected = default;
            rejected.PrefabIndex = -1;
            _out[index] = rejected;

            int biomeCount = _params.BiomeCount;
            if (biomeCount <= 0 || _prefabs.Length == 0) return;

            int side = _params.GridN;
            int step = _params.NodeStep;
            int x = (index % side) * step;
            int z = (index / side) * step;
            int gridSize = _params.ChunkSize + 1;
            int cell = z * gridSize + x;
            float height = _heights[cell];

            int weightBase = index * biomeCount;
            int dominant = 0;
            float dominantWeight = -1f;
            float density = 0f;
            for (int i = 0; i < biomeCount; i++)
            {
                float w = _candidateWeights[weightBase + i];
                density += w * _biomes[i].DensityPerChunk;
                if (w > dominantWeight)
                {
                    dominantWeight = w;
                    dominant = i;
                }
            }

            // Нулевой вес всех биомов означает точку вне зоны генерации: ставить нечего.
            if (dominantWeight <= 0f) return;

            // Вода: полоса запрета берётся у доминирующего биома, он же задаёт цвет берега.
            // Воду джоба только отсеивает, а вероятность выживания считается от числа СУХИХ
            // кандидатов (CandidateDensity), иначе мокрый чанк получил бы меньше объектов.
            if (height < _params.WaterLevel + _biomes[dominant].WaterAvoidanceBand) return;

            float slopeDegrees = MaxSlopeDegrees(x, z, step, gridSize, _params.ChunkSize, height);

            // Плотность точки — взвешенная сумма плотностей биомов; вероятность выживания
            // нормируется на число кандидатов, поэтому ожидаемое число объектов равно
            // density * множитель, а множитель кандидатов K лишь снижает шум дискретизации.
            float candidates = _params.CandidateDensity;
            float survival = candidates > 0f ? density * _params.DensityMultiplier / candidates : 0f;
            if (survival > 1f) survival = 1f;

            // Сид — от мирового индекса узла, поэтому позиция не зависит от размера чанка,
            // числа кандидатов и порядка обхода: один и тот же узел мира даёт тот же объект.
            var rng = new Rng(Rng.Hash(_params.Seed, _params.OriginNodeX + x, _params.OriginNodeZ + z, PlacementSalt));
            if (rng.NextFloat() >= survival) return;

            int prefab = SelectPrefab(ref rng, weightBase, biomeCount, dominant, slopeDegrees);
            if (prefab < 0) return;

            PrefabEntry entry = _prefabs[prefab];
            float scale = rng.Range(entry.MinScale, entry.MaxScale);
            float yawDegrees = rng.NextFloat() * 360f;

            InstanceData instance;
            instance.Position = new float3(x, height + _params.YOffset, z);
            instance.Rotation = quaternion.RotateY(math.radians(yawDegrees));
            instance.Scale = new float3(scale, scale, scale);
            instance.PrefabIndex = prefab;
            _out[index] = instance;
        }

        /// <summary>Максимальный склон в градусах по четырём соседям узла сетки высот.</summary>
        private float MaxSlopeDegrees(int x, int z, int step, int gridSize, int size, float height)
        {
            int xMin = x - step > 0 ? x - step : 0;
            int xMax = x + step < size ? x + step : size;
            int zMin = z - step > 0 ? z - step : 0;
            int zMax = z + step < size ? z + step : size;

            float slope = 0f;
            slope = math.max(slope, Slope(height, _heights[z * gridSize + xMin], x - xMin));
            slope = math.max(slope, Slope(height, _heights[z * gridSize + xMax], xMax - x));
            slope = math.max(slope, Slope(height, _heights[zMin * gridSize + x], z - zMin));
            slope = math.max(slope, Slope(height, _heights[zMax * gridSize + x], zMax - z));
            return slope;
        }

        /// <summary>
        /// Склон одного направления в градусах. Нулевая горизонталь означает, что соседа
        /// в этом направлении нет (кромка чанка): вклад равен нулю, иначе вдоль всех границ
        /// чанков появлялись бы полосы без деревьев и с одними камнями.
        /// </summary>
        private static float Slope(float from, float to, int horizontal)
        {
            if (horizontal <= 0) return 0f;
            return math.degrees(math.atan(math.abs(to - from) / horizontal));
        }

        /// <summary>
        /// Взвешенный выбор префаба: вес записи умножается на вес биома-владельца в точке,
        /// записи с BiomeIndex = -1 доступны во всех биомах. Порядок обхода таблицы фиксирован.
        /// </summary>
        private int SelectPrefab(ref Rng rng, int weightBase, int biomeCount, int dominant, float slopeDegrees)
        {
            int count = _prefabs.Length;
            float total = 0f;
            for (int i = 0; i < count; i++)
            {
                float score = Score(i, weightBase, biomeCount, dominant, slopeDegrees);
                if (score > 0f) total += score;
            }

            if (total <= 0f) return -1;

            float pick = rng.NextFloat() * total;
            float running = 0f;
            for (int i = 0; i < count; i++)
            {
                float score = Score(i, weightBase, biomeCount, dominant, slopeDegrees);
                if (score <= 0f) continue;
                running += score;
                if (pick < running) return i;
            }

            return -1;
        }

        /// <summary>
        /// Вес префаба в точке с учётом правил склона для его категории.
        /// Пороги склона берутся у биома-владельца префаба, а для общих префабов —
        /// у доминирующего биома точки.
        /// </summary>
        private float Score(int prefabIndex, int weightBase, int biomeCount, int dominant, float slopeDegrees)
        {
            PrefabEntry entry = _prefabs[prefabIndex];
            int biome = entry.BiomeIndex;
            if (biome >= biomeCount) return 0f;

            float biomeWeight = biome >= 0 ? _candidateWeights[weightBase + biome] : 1f;
            if (biomeWeight <= 0f) return 0f;

            BiomeParams limits = _biomes[biome >= 0 ? biome : dominant];
            if (entry.Kind == VegetationKind.Tree && slopeDegrees > limits.MinSlopeForTrees) return 0f;
            // Камни — только на пологом: на кручах они висят в воздухе и читаются как мусор.
            // Порог 0 означает «без ограничения», иначе камень исчез бы со всего мира.
            if (entry.Kind == VegetationKind.Rock && limits.MaxSlopeForRocks > 0f && slopeDegrees > limits.MaxSlopeForRocks) return 0f;

            return entry.Weight * biomeWeight;
        }
    }
}
