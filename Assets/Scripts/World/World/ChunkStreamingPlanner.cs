using System;
using System.Collections.Generic;

namespace DarkCrossroad.World
{
    /// <summary>Чистая логика стриминга: какие чанки грузить и выгружать, без зависимостей от Unity.</summary>
    public class ChunkStreamingPlanner
    {
        private ChunkCoord _center;
        private readonly Comparison<ChunkCoord> _byDistance;
        private readonly Comparison<ChunkCoord> _byDistanceDescending;

        /// <summary>Создаёт планировщик с постоянными компараторами, чтобы не аллоцировать делегат на кадр.</summary>
        public ChunkStreamingPlanner()
        {
            _byDistance = CompareByDistance;
            _byDistanceDescending = CompareByDistanceDescending;
        }

        /// <summary>Заполняет списки на загрузку и выгрузку, сортирует по квадрату дистанции, без LINQ.</summary>
        public void Plan(ChunkCoord player, int loadRadius, int unloadRadius, HashSet<ChunkCoord> loaded, List<ChunkCoord> toLoad, List<ChunkCoord> toUnload)
        {
            if (toLoad == null || toUnload == null) return;

            toLoad.Clear();
            toUnload.Clear();
            _center = player;

            // Кандидаты на загрузку: квадрат радиуса загрузки вокруг игрока, ближние первыми.
            for (int dz = -loadRadius; dz <= loadRadius; dz++)
            {
                for (int dx = -loadRadius; dx <= loadRadius; dx++)
                {
                    if (dx * dx + dz * dz > loadRadius * loadRadius) continue;
                    var coord = new ChunkCoord(player.X + dx, player.Z + dz);
                    if (loaded != null && loaded.Contains(coord)) continue;
                    toLoad.Add(coord);
                }
            }

            toLoad.Sort(_byDistance);

            if (loaded == null || loaded.Count == 0) return;

            // Выгрузка идёт по гистерезису: всё, что дальше радиуса выгрузки, возвращается в пул.
            int unloadSq = unloadRadius * unloadRadius;
            foreach (ChunkCoord coord in loaded)
            {
                int dx = coord.X - player.X;
                int dz = coord.Z - player.Z;
                if (dx * dx + dz * dz > unloadSq) toUnload.Add(coord);
            }

            // ДАЛЬНИЕ ПЕРВЫМИ: выгрузка идёт по бюджету времени, и первым должен освободиться
            // тот чанк, чьи 912 КБ меша нужнее всего, а не случайный ближний.
            toUnload.Sort(_byDistanceDescending);
        }

        /// <summary>Сравнивает координаты по квадрату расстояния до центра планирования.</summary>
        private int CompareByDistance(ChunkCoord a, ChunkCoord b)
        {
            int ax = a.X - _center.X;
            int az = a.Z - _center.Z;
            int bx = b.X - _center.X;
            int bz = b.Z - _center.Z;
            int da = ax * ax + az * az;
            int db = bx * bx + bz * bz;
            if (da != db) return da < db ? -1 : 1;
            // Ничья разрешается по координатам, иначе порядок зависел бы от порядка обхода.
            if (a.Z != b.Z) return a.Z < b.Z ? -1 : 1;
            if (a.X != b.X) return a.X < b.X ? -1 : 1;
            return 0;
        }

        /// <summary>Обратный порядок по дистанции: дальние чанки выгружаются первыми.</summary>
        private int CompareByDistanceDescending(ChunkCoord a, ChunkCoord b) => -CompareByDistance(a, b);
    }
}
