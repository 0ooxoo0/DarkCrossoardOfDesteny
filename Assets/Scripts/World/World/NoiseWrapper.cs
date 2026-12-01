using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Чистые функции шума высот и весов биомов поверх FastNoiseLite, без состояния после инициализации.</summary>
    public class NoiseWrapper
    {
        /// <summary>Соль отдельного сида шума биомов.</summary>
        private const int BiomeSeedSalt = unchecked((int)0x9E3779B9);

        /// <summary>Соль сида маски гор.</summary>
        private const int MountainMaskSeedSalt = unchecked((int)0x85EBCA6B);

        /// <summary>Соль сида куполов гор.</summary>
        private const int MountainDomeSeedSalt = unchecked((int)0xC2B2AE35);

        /// <summary>Соль сида низин.</summary>
        private const int BasinSeedSalt = unchecked((int)0x27D4EB2F);

        /// <summary>Соль сида бугров.</summary>
        private const int MidSeedSalt = unchecked((int)0x165667B1);

        /// <summary>Соль сида мелкой детали.</summary>
        private const int DetailSeedSalt = unchecked((int)0xD3A2646C);

        /// <summary>Высота в метрах, на которой вес гор достигает единицы сверх порога.</summary>
        private const float MountainRampHeight = 30f;

        private WorldConfig _cfg;

        // FastNoiseLite не потокобезопасен и хранит изменяемое состояние, поэтому экземпляры
        // создаются на каждый поток отдельно. Сид запоминается, чтобы Regenerate() с новым
        // сидом пересоздал шум, а не продолжил старый.
        [ThreadStatic] private static FastNoiseLite _heightNoise;
        [ThreadStatic] private static FastNoiseLite _biomeNoise;
        [ThreadStatic] private static FastNoiseLite _mountainMaskNoise;
        [ThreadStatic] private static FastNoiseLite _mountainDomeNoise;
        [ThreadStatic] private static FastNoiseLite _basinNoise;
        [ThreadStatic] private static FastNoiseLite _midNoise;
        [ThreadStatic] private static FastNoiseLite _detailNoise;
        [ThreadStatic] private static int _heightSeed;
        [ThreadStatic] private static int _biomeSeed;
        [ThreadStatic] private static int _mountainMaskSeed;
        [ThreadStatic] private static int _mountainDomeSeed;
        [ThreadStatic] private static int _basinSeed;
        [ThreadStatic] private static int _midSeed;
        [ThreadStatic] private static int _detailSeed;
        [ThreadStatic] private static bool _heightSeedSet;
        [ThreadStatic] private static bool _biomeSeedSet;
        [ThreadStatic] private static bool _mountainMaskSeedSet;
        [ThreadStatic] private static bool _mountainDomeSeedSet;
        [ThreadStatic] private static bool _basinSeedSet;
        [ThreadStatic] private static bool _midSeedSet;
        [ThreadStatic] private static bool _detailSeedSet;

        /// <summary>Настраивает экземпляры FastNoiseLite по конфигу мира.</summary>
        public void Initialize(WorldConfig cfg)
        {
            _cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
        }

        /// <summary>
        /// Базовая высота рельефа в метрах без масштаба биома и flattening.
        /// Формула из четырёх слоёв рельефа плюс гора:
        ///   offset + base*A + basin*A + mid*A + detail*A + mask * dome * mountainAmp
        ///
        /// Слои подобраны по масштабу персонажа (1.7 м), а не «на глаз»:
        ///   холм  350 м (идти 70 с)  — читается как холм, а не как бесконечный пандус;
        ///   низина 500 м             — широкие плоские впадины, в них ложатся озёра;
        ///   бугры 100 м              — рельеф под ногами, видно на 20–50 м;
        ///   деталь 30 м              — мелкие неровности, земля не выглядит столом.
        /// Без средних слоёв (100 м и 30 м) мир выглядит гигантским: между холмом 769 м
        /// и персонажем 1.7 м не было ничего, и игрок шёл по пандусу 154 секунды.
        /// </summary>
        public float SampleBaseHeight(float worldX, float worldZ)
        {
            WorldConfig cfg = Config;

            // Слой 1: холм. Слой 2: низина под озёра. Слои 3–4: бугры и деталь под ногами.
            float height = cfg.BaseHeightOffset
                         + GetHeightNoise(cfg).GetNoise(worldX, worldZ) * cfg.BaseHeightAmplitude
                         + GetBasinNoise(cfg).GetNoise(worldX, worldZ) * cfg.BasinAmplitude
                         + GetMidNoise(cfg).GetNoise(worldX, worldZ) * cfg.MidAmplitude
                         + GetDetailNoise(cfg).GetNoise(worldX, worldZ) * cfg.DetailAmplitude;

            // Слой 5: маска гор. Ноль почти везде — горы занимают меньшую часть мира.
            float maskNoise = GetMountainMaskNoise(cfg).GetNoise(worldX, worldZ);
            float mask = Smooth01(maskNoise, cfg.MountainMaskThreshold,
                                  cfg.MountainMaskThreshold + cfg.MountainMaskRamp);

            if (mask > 0f)
            {
                // Купола гор, [0..1]. Ближе к центру массива маска больше,
                // и та же высота читается резче — "резкие и не очень" без лишнего шума.
                float domeNoise = GetMountainDomeNoise(cfg).GetNoise(worldX, worldZ);
                float dome = domeNoise * 0.5f + 0.5f;
                if (dome < 0f) dome = 0f;

                float sharpened = dome + (dome * dome - dome) * mask;
                height += mask * sharpened * cfg.MountainAmplitude;
            }

            if (height < 0f) return 0f;
            if (height > cfg.HeightScale) return cfg.HeightScale;
            return height;
        }

        /// <summary>Заполняет переданный массив весами биомов и возвращает его, без аллокаций.</summary>
        public float[] SampleBiomeWeights(float worldX, float worldZ, BiomeConfig[] biomes, float[] into) =>
            SampleBiomeWeights(SampleBaseHeight(worldX, worldZ), worldX, worldZ, biomes, into);

        /// <summary>
        /// Заполняет массив весами биомов по уже известной базовой высоте.
        /// Перегрузка нужна, чтобы генератор чанка не считал шум высоты дважды на одну точку.
        /// </summary>
        public float[] SampleBiomeWeights(float baseHeight, float worldX, float worldZ, BiomeConfig[] biomes, float[] into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            WorldConfig cfg = Config;
            int count = into.Length;

            for (int i = 0; i < count; i++) into[i] = 0f;
            if (count == 0) return into;

            // Климатический шум: три биома делят отрезок [0..1] линейно, поэтому их сумма
            // ровно равна единице ещё до нормализации. Порядок обхода фиксирован индексом.
            float n = GetBiomeNoise(cfg).GetNoise(worldX, worldZ);
            float u = n * 0.5f + 0.5f;
            if (u < 0f) u = 0f;
            else if (u > 1f) u = 1f;
            float s = u * u * (3f - 2f * u); // smoothstep убирает изломы на границах климатов

            float dark = 1f - s;
            float elven = s > 0.5f ? (s - 0.5f) * 2f : 0f;
            float plains = 1f - dark - elven;
            if (count > BiomeConfig.IdDarkFantasy) into[BiomeConfig.IdDarkFantasy] = dark;
            if (count > BiomeConfig.IdPlains) into[BiomeConfig.IdPlains] = plains;
            if (count > BiomeConfig.IdElven) into[BiomeConfig.IdElven] = elven;

            // Правила поверх шума: горы выдавливают климат на высоте, болото — у воды.
            float mountain = Smooth01(baseHeight, cfg.MountainHeightThreshold, cfg.MountainHeightThreshold + MountainRampHeight);
            float swamp = Smooth01(cfg.WaterLevel + cfg.SwampBand - baseHeight, 0f, cfg.SwampBand);
            float boost = mountain + swamp;
            if (boost > 0f)
            {
                if (boost > 1f) boost = 1f;
                float keep = 1f - boost;
                for (int i = 0; i < count; i++) into[i] *= keep;

                float norm = mountain + swamp;
                if (norm > 0f)
                {
                    if (count > BiomeConfig.IdMountains) into[BiomeConfig.IdMountains] += boost * (mountain / norm);
                    if (count > BiomeConfig.IdSwamp) into[BiomeConfig.IdSwamp] += boost * (swamp / norm);
                }
            }

            // Страховка от накопленной погрешности float: сумма обязана быть ровно 1.
            float total = 0f;
            for (int i = 0; i < count; i++) total += into[i];
            if (total > 1e-6f)
            {
                float inv = 1f / total;
                for (int i = 0; i < count; i++) into[i] *= inv;
            }
            else
            {
                into[0] = 1f;
            }

            return into;
        }

        /// <summary>Конфиг мира, без которого шум не определён.</summary>
        private WorldConfig Config => _cfg ?? throw new InvalidOperationException("NoiseWrapper.Initialize не вызывался");

        /// <summary>Плавный переход 0..1 на отрезке [edge0..edge1].</summary>
        private static float Smooth01(float value, float edge0, float edge1)
        {
            if (edge1 <= edge0) return value >= edge1 ? 1f : 0f;
            float t = (value - edge0) / (edge1 - edge0);
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            return t * t * (3f - 2f * t);
        }

        /// <summary>Возвращает шум высот текущего потока, создавая его при первом обращении.</summary>
        private static FastNoiseLite GetHeightNoise(WorldConfig cfg)
        {
            if (!_heightSeedSet || _heightSeed != cfg.Seed || _heightNoise == null)
            {
                var noise = new FastNoiseLite();
                noise.SetSeed(cfg.Seed);
                noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                noise.SetFractalType(FastNoiseLite.FractalType.FBm);
                noise.SetFractalOctaves(cfg.NoiseOctaves);
                noise.SetFractalLacunarity(cfg.NoiseLacunarity);
                noise.SetFractalGain(cfg.NoiseGain);
                noise.SetFrequency(cfg.NoiseFrequency);
                _heightNoise = noise;
                _heightSeed = cfg.Seed;
                _heightSeedSet = true;
            }

            return _heightNoise;
        }

        /// <summary>Возвращает шум биомов текущего потока, создавая его при первом обращении.</summary>
        private static FastNoiseLite GetBiomeNoise(WorldConfig cfg)
        {
            int seed = cfg.Seed ^ BiomeSeedSalt;
            if (!_biomeSeedSet || _biomeSeed != seed || _biomeNoise == null)
            {
                var noise = new FastNoiseLite();
                noise.SetSeed(seed);
                noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                noise.SetFractalType(FastNoiseLite.FractalType.None);
                noise.SetFrequency(cfg.BiomeNoiseFrequency);
                _biomeNoise = noise;
                _biomeSeed = seed;
                _biomeSeedSet = true;
            }

            return _biomeNoise;
        }

        /// <summary>Возвращает шум низин текущего потока; широкие впадины, в которых ложатся озёра.</summary>
        private static FastNoiseLite GetBasinNoise(WorldConfig cfg)
        {
            int seed = cfg.Seed ^ BasinSeedSalt;
            if (!_basinSeedSet || _basinSeed != seed || _basinNoise == null)
            {
                var noise = new FastNoiseLite();
                noise.SetSeed(seed);
                noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                noise.SetFractalType(FastNoiseLite.FractalType.FBm);
                noise.SetFractalOctaves(2);
                noise.SetFractalLacunarity(2f);
                noise.SetFractalGain(0.5f);
                noise.SetFrequency(cfg.BasinFrequency);
                _basinNoise = noise;
                _basinSeed = seed;
                _basinSeedSet = true;
            }

            return _basinNoise;
        }

        /// <summary>Возвращает шум бугров текущего потока; рельеф, читаемый на 20–50 м.</summary>
        private static FastNoiseLite GetMidNoise(WorldConfig cfg)
        {
            int seed = cfg.Seed ^ MidSeedSalt;
            if (!_midSeedSet || _midSeed != seed || _midNoise == null)
            {
                var noise = new FastNoiseLite();
                noise.SetSeed(seed);
                noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                noise.SetFractalType(FastNoiseLite.FractalType.FBm);
                noise.SetFractalOctaves(2);
                noise.SetFractalLacunarity(2f);
                noise.SetFractalGain(0.45f);
                noise.SetFrequency(cfg.MidFrequency);
                _midNoise = noise;
                _midSeed = seed;
                _midSeedSet = true;
            }

            return _midNoise;
        }

        /// <summary>Возвращает шум мелкой детали текущего потока; неровности под ногами.</summary>
        private static FastNoiseLite GetDetailNoise(WorldConfig cfg)
        {
            int seed = cfg.Seed ^ DetailSeedSalt;
            if (!_detailSeedSet || _detailSeed != seed || _detailNoise == null)
            {
                var noise = new FastNoiseLite();
                noise.SetSeed(seed);
                noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                noise.SetFractalType(FastNoiseLite.FractalType.FBm);
                noise.SetFractalOctaves(2);
                noise.SetFractalLacunarity(2f);
                noise.SetFractalGain(0.5f);
                noise.SetFrequency(cfg.DetailFrequency);
                _detailNoise = noise;
                _detailSeed = seed;
                _detailSeedSet = true;
            }

            return _detailNoise;
        }

        /// <summary>Возвращает шум маски гор текущего потока; две октавы дают неровный контур массивов.</summary>
        private static FastNoiseLite GetMountainMaskNoise(WorldConfig cfg)
        {
            int seed = cfg.Seed ^ MountainMaskSeedSalt;
            if (!_mountainMaskSeedSet || _mountainMaskSeed != seed || _mountainMaskNoise == null)
            {
                var noise = new FastNoiseLite();
                noise.SetSeed(seed);
                noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                noise.SetFractalType(FastNoiseLite.FractalType.FBm);
                noise.SetFractalOctaves(2);
                noise.SetFractalLacunarity(2f);
                noise.SetFractalGain(0.5f);
                noise.SetFrequency(cfg.MountainMaskFrequency);
                _mountainMaskNoise = noise;
                _mountainMaskSeed = seed;
                _mountainMaskSeedSet = true;
            }

            return _mountainMaskNoise;
        }

        /// <summary>Возвращает шум куполов гор текущего потока; частота много ниже основы.</summary>
        private static FastNoiseLite GetMountainDomeNoise(WorldConfig cfg)
        {
            int seed = cfg.Seed ^ MountainDomeSeedSalt;
            if (!_mountainDomeSeedSet || _mountainDomeSeed != seed || _mountainDomeNoise == null)
            {
                var noise = new FastNoiseLite();
                noise.SetSeed(seed);
                noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
                noise.SetFractalType(FastNoiseLite.FractalType.FBm);
                noise.SetFractalOctaves(cfg.NoiseOctaves);
                noise.SetFractalLacunarity(cfg.NoiseLacunarity);
                noise.SetFractalGain(cfg.NoiseGain);
                noise.SetFrequency(cfg.MountainFrequency);
                _mountainDomeNoise = noise;
                _mountainDomeSeed = seed;
                _mountainDomeSeedSet = true;
            }

            return _mountainDomeNoise;
        }
    }
}
