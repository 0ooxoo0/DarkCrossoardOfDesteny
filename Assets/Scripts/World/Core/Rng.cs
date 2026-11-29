using System;

namespace DarkCrossroad.World
{
    /// <summary>Детерминированный PRNG и целочисленный хеш координат, без аллокаций и без UnityEngine.Random.</summary>
    public struct Rng
    {
        /// <summary>Ненулевое состояние по умолчанию для сида 0.</summary>
        private const uint SeedFallback = 0x9E3779B9u;

        private uint _state;

        /// <summary>Создаёт генератор с заданным начальным состоянием.</summary>
        public Rng(uint state) { _state = state == 0u ? SeedFallback : state; }

        /// <summary>Возвращает следующее 32-битное беззнаковое число.</summary>
        public uint NextUInt()
        {
            // xorshift32: три сдвига и три xor, состояние ненулевое всегда.
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>Возвращает число в диапазоне [0..1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        /// <summary>Возвращает целое в диапазоне [minInclusive..maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            int span = maxExclusive - minInclusive;
            if (span <= 0) return minInclusive;
            return minInclusive + (int)(NextUInt() % (uint)span);
        }

        /// <summary>Возвращает float в диапазоне [min..max).</summary>
        public float Range(float min, float max) => min + NextFloat() * (max - min);

        /// <summary>Возвращает true с заданной вероятностью [0..1].</summary>
        public bool NextBool(float probability) => NextFloat() < probability;

        /// <summary>Целочисленный детерминированный хеш координаты с солью.</summary>
        public static uint Hash(int seed, int x, int y, int salt)
        {
            // 64-битное перемешивание: биты знака сохраняются как есть, результат
            // одинаков на любой платформе и не зависит от реализации GetHashCode.
            ulong h = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL;
            h ^= (ulong)(uint)x * 0xC2B2AE3D27D4EB4FUL;
            h ^= (ulong)(uint)y * 0x165667B19E3779F9UL;
            h ^= (ulong)(uint)salt * 0x27D4EB2F165667C5UL;
            h ^= h >> 29;
            h *= 0xBF58476D1CE4E5B9UL;
            h ^= h >> 32;
            h *= 0x94D049BB133111EBUL;
            h ^= h >> 29;
            return (uint)(h ^ (h >> 32));
        }

        /// <summary>Деление с округлением вниз, корректное для отрицательных чисел.</summary>
        public static int FloorDiv(int a, int b)
        {
            int q = a / b;
            if (a % b != 0 && (a < 0) != (b < 0)) q--;
            return q;
        }
    }
}
