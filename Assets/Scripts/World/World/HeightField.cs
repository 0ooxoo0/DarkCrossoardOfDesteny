using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Единственный источник истины о высоте: шум, масштаб биома, flattening площадок POI.</summary>
    public class HeightField
    {
        /// <summary>Шаг конечных разностей для нормали и склона, в метрах.</summary>
        private const float SlopeSampleStep = 1f;

        // Кэш последнего построенного чанка и буфер весов — отдельные на каждый поток,
        // иначе фоновая генерация затрёт данные main thread.
        [ThreadStatic] private static float[] _cacheHeights;
        [ThreadStatic] private static int _cacheSize;
        [ThreadStatic] private static int _cacheOriginX;
        [ThreadStatic] private static int _cacheOriginZ;
        [ThreadStatic] private static bool _cacheValid;
        [ThreadStatic] private static float[] _weightBuffer;

        private WorldConfig _cfg;
        private BiomeConfig[] _biomes;
        private NoiseWrapper _noise;

        /// <summary>Инициализирует шум и биомы; flattening выключен до вызова BindPOISource.</summary>
        public void Initialize(WorldConfig cfg, BiomeConfig[] biomes)
        {
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            _biomes = biomes;
            _noise = new NoiseWrapper();
            _noise.Initialize(cfg);
        }

        /// <summary>Привязывает источник POI; до этого вызова SampleHeight возвращает высоту без flattening.</summary>
        public void BindPOISource(POIManager poi) => throw new NotImplementedException("M3");

        /// <summary>Высота в метрах с учётом масштаба биома и flattening площадок POI.</summary>
        public float SampleHeight(float worldX, float worldZ)
        {
            float height = SampleScaledHeight(worldX, worldZ, null);
            return ApplyPOIFlattening(worldX, worldZ, height);
        }

        /// <summary>Высота в метрах без flattening площадок POI.</summary>
        public float SampleBaseHeight(float worldX, float worldZ) => SampleScaledHeight(worldX, worldZ, null);

        /// <summary>
        /// Высота без flattening и веса биомов за один проход шума.
        /// Генератору чанка нужны оба результата в одной точке, и второй сэмпл шума был бы лишним.
        /// </summary>
        public float SampleHeightAndWeights(float worldX, float worldZ, float[] weightsInto)
        {
            float height = SampleScaledHeight(worldX, worldZ, weightsInto);
            return ApplyPOIFlattening(worldX, worldZ, height);
        }

        /// <summary>
        /// Модификатор высоты по биомам в МЕТРАХ: болото просаживает низины, горы уже учтены
        /// в самой формуле высоты (см. NoiseWrapper.SampleBaseHeight) и высоту не меняют.
        /// Модификатор — взвешенная сумма, поэтому переход между биомами непрерывен.
        /// Прибавка, а не умножение: у высоты есть постоянное смещение ~44 м, и умножение
        /// искажало бы его (болото ×0.55 уводило бы низины под воду).
        /// </summary>
        private float SampleScaledHeight(float worldX, float worldZ, float[] weightsInto)
        {
            WorldConfig cfg = Config;
            float baseHeight = _noise.SampleBaseHeight(worldX, worldZ);
            float[] weights = _noise.SampleBiomeWeights(baseHeight, worldX, worldZ, _biomes, RentWeightBuffer());

            float modifier = 0f;
            if (weights.Length > BiomeConfig.IdMountains)
                modifier += weights[BiomeConfig.IdMountains] * cfg.MountainHeightDelta;
            if (weights.Length > BiomeConfig.IdSwamp)
                modifier += weights[BiomeConfig.IdSwamp] * cfg.SwampHeightDelta;

            if (weightsInto != null)
            {
                int count = weightsInto.Length < weights.Length ? weightsInto.Length : weights.Length;
                for (int i = 0; i < count; i++) weightsInto[i] = weights[i];
            }

            float scaled = baseHeight + modifier;
            if (scaled < 0f) return 0f;
            if (scaled > cfg.HeightScale) return cfg.HeightScale;
            return scaled;
        }

        /// <summary>Y-компонента нормали рельефа для проверок склона.</summary>
        public float SampleNormalY(float worldX, float worldZ)
        {
            SlopeGradient(worldX, worldZ, out float dhdx, out float dhdz);
            return 1f / Mathf.Sqrt(1f + dhdx * dhdx + dhdz * dhdz);
        }

        /// <summary>Крутизна склона в градусах в заданной точке.</summary>
        public float SampleSlopeDegrees(float worldX, float worldZ)
        {
            SlopeGradient(worldX, worldZ, out float dhdx, out float dhdz);
            return Mathf.Atan(Mathf.Sqrt(dhdx * dhdx + dhdz * dhdz)) * Mathf.Rad2Deg;
        }

        /// <summary>Заполняет кэш высот чанка для быстрых выборок внутри него.</summary>
        public void BuildChunkCache(ChunkCoord coord, float[] heights)
        {
            if (heights == null) throw new ArgumentNullException(nameof(heights));
            int size = Config.ChunkSize;
            int expected = (size + 1) * (size + 1);
            if (heights.Length != expected)
                throw new ArgumentException("Размер массива высот не совпадает с сеткой чанка", nameof(heights));

            float[] cache = _cacheHeights;
            if (cache == null || cache.Length != expected) cache = new float[expected];
            Array.Copy(heights, cache, expected);

            _cacheHeights = cache;
            _cacheSize = size;
            _cacheOriginX = coord.X * size;
            _cacheOriginZ = coord.Z * size;
            _cacheValid = true;
        }

        /// <summary>Билинейная выборка высоты по кэшу чанка, для потребителей внутри одного чанка.</summary>
        public float SampleHeightBilinear(float worldX, float worldZ)
        {
            // За пределами кэшированного чанка честный сэмпл: данные соседа дали бы разрыв на границе.
            if (!_cacheValid) return SampleHeight(worldX, worldZ);

            int size = _cacheSize;
            float localX = worldX - _cacheOriginX;
            float localZ = worldZ - _cacheOriginZ;
            if (localX < 0f || localZ < 0f || localX > size || localZ > size) return SampleHeight(worldX, worldZ);

            int x0 = (int)localX;
            int z0 = (int)localZ;
            if (x0 >= size) x0 = size - 1;
            if (z0 >= size) z0 = size - 1;
            float tx = localX - x0;
            float tz = localZ - z0;

            int stride = size + 1;
            float[] cache = _cacheHeights;
            float h00 = cache[z0 * stride + x0];
            float h10 = cache[z0 * stride + x0 + 1];
            float h01 = cache[(z0 + 1) * stride + x0];
            float h11 = cache[(z0 + 1) * stride + x0 + 1];

            float top = h00 + (h10 - h00) * tx;
            float bottom = h01 + (h11 - h01) * tx;
            return top + (bottom - top) * tz;
        }

        /// <summary>Заглушка flattening площадок POI; реальная реализация появится в M3.</summary>
        private float ApplyPOIFlattening(float worldX, float worldZ, float height) => height;

        /// <summary>Конфиг мира, без которого высота не определена.</summary>
        private WorldConfig Config => _cfg != null ? _cfg : throw new InvalidOperationException("HeightField.Initialize не вызывался");

        /// <summary>Градиент высоты по осям X и Z центральными разностями.</summary>
        private void SlopeGradient(float worldX, float worldZ, out float dhdx, out float dhdz)
        {
            float inv = 1f / (2f * SlopeSampleStep);
            dhdx = (SampleHeight(worldX + SlopeSampleStep, worldZ) - SampleHeight(worldX - SlopeSampleStep, worldZ)) * inv;
            dhdz = (SampleHeight(worldX, worldZ + SlopeSampleStep) - SampleHeight(worldX, worldZ - SlopeSampleStep)) * inv;
        }

        /// <summary>Буфер весов, отдельный на каждый поток, чтобы фоновая генерация не делила состояние.</summary>
        private float[] RentWeightBuffer()
        {
            int count = _biomes != null ? _biomes.Length : 0;
            float[] buffer = _weightBuffer;
            if (buffer == null || buffer.Length != count)
            {
                buffer = new float[count];
                _weightBuffer = buffer;
            }

            return buffer;
        }
    }
}
