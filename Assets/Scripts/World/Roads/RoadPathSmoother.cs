using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Сглаживание пути алгоритмом Чайкина: углы срезаются, концы остаются ровно на месте.
    /// Концы фиксированы намеренно: сдвинутый конец оторвал бы дорогу от площадки POI.
    /// </summary>
    public static class RoadPathSmoother
    {
        /// <summary>
        /// Предел числа точек после сглаживания. Две итерации дают 4n-2 точки, а меш дороги —
        /// 2 вершины на точку с индекс-буфером UInt16: 32 767 точек — это 65 534 вершины, влезает.
        /// </summary>
        public const int MaxPoints = 32767;

        // Буферы потоковые: сглаживание идёт в main thread, но [ThreadStatic] дешевле любых согласований.
        [ThreadStatic] private static List<Vector3> _ping;
        [ThreadStatic] private static List<Vector3> _pong;

        /// <summary>
        /// Сглаживает <paramref name="source"/> за <paramref name="iterations"/> итераций и складывает
        /// результат в <paramref name="into"/>. Совпадающие соседние точки выбрасываются.
        /// false — точек меньше двух после чистки. Исходный список не меняется.
        /// </summary>
        public static bool Smooth(List<Vector3> source, int iterations, List<Vector3> into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (source == null || source.Count < 2) return false;

            List<Vector3> current = Ping();
            List<Vector3> next = Pong();
            current.Clear();

            // Чистка: совпавшие соседние точки дают нулевое направление и вырожденные грани.
            current.Add(source[0]);
            for (int i = 1; i < source.Count; i++)
            {
                if (XzDistance(current[current.Count - 1], source[i]) < RoadMeshBuilder.MinSegmentLength) continue;
                current.Add(source[i]);
            }

            if (current.Count < 2) return false;

            for (int iteration = 0; iteration < iterations; iteration++)
            {
                // При пределе итерации прекращаются: меш важнее гладкости, а UInt16-индексы не бесконечны.
                if (current.Count >= MaxPoints) break;
                Chaikin(current, next);
                (current, next) = (next, current);
            }

            into.AddRange(current);
            return true;
        }

        /// <summary>Одна итерация Чайкина: крайние точки копируются, каждая пара даёт точки 1:3 и 3:1.</summary>
        private static void Chaikin(List<Vector3> from, List<Vector3> to)
        {
            to.Clear();
            to.Add(from[0]);

            for (int i = 0; i < from.Count - 1; i++)
            {
                Vector3 a = from[i];
                Vector3 b = from[i + 1];
                to.Add(new Vector3(a.x * 0.75f + b.x * 0.25f, a.y * 0.75f + b.y * 0.25f, a.z * 0.75f + b.z * 0.25f));
                to.Add(new Vector3(a.x * 0.25f + b.x * 0.75f, a.y * 0.25f + b.y * 0.75f, a.z * 0.25f + b.z * 0.75f));
            }

            to.Add(from[from.Count - 1]);
        }

        /// <summary>Длина шага по XZ: высота в длину дороги не входит, иначе UV «плыл» бы на склонах.</summary>
        private static float XzDistance(Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Буфер прямого прохода Чайкина, создаётся при первом обращении.</summary>
        private static List<Vector3> Ping() => _ping ??= new List<Vector3>(512);

        /// <summary>Буфер обратного прохода Чайкина, создаётся при первом обращении.</summary>
        private static List<Vector3> Pong() => _pong ??= new List<Vector3>(512);
    }
}
