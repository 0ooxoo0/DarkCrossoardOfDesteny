using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Разрежённая карта статических препятствий без коллайдеров: круги (стволы деревьев,
    /// основания камней, алтари) и повёрнутые коробки (постройки, склепы).
    /// Хранится по ячейкам сетки 8×8 м, запросы идут только по ячейкам под телом,
    /// поэтому проверка не зависит от числа объектов в мире.
    /// </summary>
    public sealed class StaticObstacleMap
    {
        /// <summary>Сторона ячейки пространственного хеша, метры.</summary>
        private const float CellSize = 8f;

        /// <summary>Крупное препятствие (постройка) хранится отдельно: его нельзя класть в сотни ячеек.</summary>
        private const int MaxCellsPerObstacle = 64;

        private const byte ShapeCircle = 0;
        private const byte ShapeBox = 1;

        private static StaticObstacleMap _shared;

        private struct Obstacle
        {
            public float X;
            public float Z;
            public float Radius;
            public float HalfX;
            public float HalfZ;
            public float Cos;
            public float Sin;
            public float Height;
            public byte Shape;
            public int Owner;
            public int Id;
        }

        private sealed class OwnerData
        {
            public readonly HashSet<long> Cells = new HashSet<long>();
        }

        private readonly Dictionary<long, List<Obstacle>> _cells = new Dictionary<long, List<Obstacle>>();
        private readonly List<Obstacle> _large = new List<Obstacle>();
        private readonly Dictionary<int, OwnerData> _owners = new Dictionary<int, OwnerData>();

        private int _nextOwner = 1;
        private int _nextId = 1;

        /// <summary>Общая карта рантайма: её наполняют растительность, POI и алтари.</summary>
        public static StaticObstacleMap Shared
        {
            get
            {
                if (_shared == null) _shared = new StaticObstacleMap();
                return _shared;
            }
        }

        /// <summary>Число владельцев препятствий: чанки, POI, алтари. Для HUD и тестов.</summary>
        public int OwnerCount => _owners.Count;

        /// <summary>Создаёт владельца: все его препятствия снимаются одним вызовом <see cref="ReleaseOwner"/>.</summary>
        public int CreateOwner()
        {
            int id = _nextOwner++;
            _owners[id] = new OwnerData();
            return id;
        }

        /// <summary>Добавляет круглое препятствие: ствол, камень, алтарь.</summary>
        public void AddCircle(int owner, float x, float z, float radius, float height = 0f)
        {
            if (radius <= 0f) return;

            OwnerData data = EnsureOwner(owner);
            var obstacle = new Obstacle
            {
                X = x,
                Z = z,
                Radius = radius,
                HalfX = radius,
                HalfZ = radius,
                Cos = 1f,
                Sin = 0f,
                Height = height,
                Shape = ShapeCircle,
                Owner = owner,
                Id = _nextId++,
            };

            Insert(obstacle, data, radius, radius, x, z);
        }

        /// <summary>Добавляет повёрнутую коробку: стены постройки, склеп, кладбищенская ограда.</summary>
        public void AddBox(int owner, Vector3 center, Vector2 halfSize, float rotationY = 0f, float height = 0f)
        {
            float halfX = Mathf.Abs(halfSize.x);
            float halfZ = Mathf.Abs(halfSize.y);
            if (halfX <= 0f || halfZ <= 0f) return;

            float radians = rotationY * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);

            // AABB повёрнутой коробки: по нему раскладываются ячейки, точная проверка — ниже.
            float extentX = Mathf.Abs(cos) * halfX + Mathf.Abs(sin) * halfZ;
            float extentZ = Mathf.Abs(sin) * halfX + Mathf.Abs(cos) * halfZ;

            OwnerData data = EnsureOwner(owner);
            var obstacle = new Obstacle
            {
                X = center.x,
                Z = center.z,
                Radius = 0f,
                HalfX = halfX,
                HalfZ = halfZ,
                Cos = cos,
                Sin = sin,
                Height = height,
                Shape = ShapeBox,
                Owner = owner,
                Id = _nextId++,
            };

            Insert(obstacle, data, extentX, extentZ, center.x, center.z);
        }

        /// <summary>Снимает все препятствия владельца: выгрузка чанка, уничтожение постройки.</summary>
        public void ReleaseOwner(int owner)
        {
            if (!_owners.TryGetValue(owner, out OwnerData data)) return;

            foreach (long key in data.Cells)
            {
                if (!_cells.TryGetValue(key, out List<Obstacle> list)) continue;

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (list[i].Owner == owner) list.RemoveAt(i);
                }

                if (list.Count == 0) _cells.Remove(key);
            }

            // Крупные препятствия не лежат в ячейках: их надо снять отдельным проходом.
            for (int i = _large.Count - 1; i >= 0; i--)
            {
                if (_large[i].Owner == owner) _large.RemoveAt(i);
            }

            _owners.Remove(owner);
        }

        /// <summary>Полная очистка при пересборке мира.</summary>
        public void Clear()
        {
            _cells.Clear();
            _large.Clear();
            _owners.Clear();
        }

        /// <summary>Пересекается ли круг тела (x, z, radius) с каким-либо препятствием.</summary>
        public bool Overlaps(float x, float z, float radius) => Query(x, z, radius, null, null);

        /// <summary>
        /// То же, но препятствия с перечисленными id игнорируются. Нужно, чтобы выпутать тело,
        /// которое уже стоит внутри статики, не отключая проверку всех остальных препятствий.
        /// </summary>
        public bool Overlaps(float x, float z, float radius, List<int> ignoreIds) =>
            Query(x, z, radius, ignoreIds, null);

        /// <summary>Собирает id препятствий, пересекающих круг тела. Список пополняется без дублей.</summary>
        public void CollectOverlaps(float x, float z, float radius, List<int> into) =>
            Query(x, z, radius, null, into);

        private bool Query(float x, float z, float radius, List<int> ignoreIds, List<int> collectInto)
        {
            if (radius < 0f) radius = 0f;

            int minX = CellIndex(x - radius);
            int maxX = CellIndex(x + radius);
            int minZ = CellIndex(z - radius);
            int maxZ = CellIndex(z + radius);

            for (int cellZ = minZ; cellZ <= maxZ; cellZ++)
            {
                for (int cellX = minX; cellX <= maxX; cellX++)
                {
                    if (!_cells.TryGetValue(Key(cellX, cellZ), out List<Obstacle> list)) continue;

                    for (int i = 0; i < list.Count; i++)
                    {
                        Obstacle obstacle = list[i];
                        if (!Overlaps(in obstacle, x, z, radius)) continue;

                        if (collectInto != null)
                        {
                            if (!collectInto.Contains(obstacle.Id)) collectInto.Add(obstacle.Id);
                            continue;
                        }

                        if (ignoreIds == null || !ignoreIds.Contains(obstacle.Id)) return true;
                    }
                }
            }

            for (int i = 0; i < _large.Count; i++)
            {
                Obstacle obstacle = _large[i];
                if (!Overlaps(in obstacle, x, z, radius)) continue;

                if (collectInto != null)
                {
                    if (!collectInto.Contains(obstacle.Id)) collectInto.Add(obstacle.Id);
                    continue;
                }

                if (ignoreIds == null || !ignoreIds.Contains(obstacle.Id)) return true;
            }

            return false;
        }

        private OwnerData EnsureOwner(int owner)
        {
            if (_owners.TryGetValue(owner, out OwnerData data)) return data;

            data = new OwnerData();
            _owners[owner] = data;
            return data;
        }

        private void Insert(Obstacle obstacle, OwnerData data, float extentX, float extentZ, float x, float z)
        {
            int minX = CellIndex(x - extentX);
            int maxX = CellIndex(x + extentX);
            int minZ = CellIndex(z - extentZ);
            int maxZ = CellIndex(z + extentZ);

            long cellCount = (long)(maxX - minX + 1) * (maxZ - minZ + 1);
            if (cellCount > MaxCellsPerObstacle)
            {
                _large.Add(obstacle);
                return;
            }

            for (int cellZ = minZ; cellZ <= maxZ; cellZ++)
            {
                for (int cellX = minX; cellX <= maxX; cellX++)
                {
                    long key = Key(cellX, cellZ);
                    if (!_cells.TryGetValue(key, out List<Obstacle> list))
                    {
                        list = new List<Obstacle>(8);
                        _cells[key] = list;
                    }

                    list.Add(obstacle);
                    data.Cells.Add(key);
                }
            }
        }

        private static bool Overlaps(in Obstacle obstacle, float x, float z, float radius)
        {
            float dx = x - obstacle.X;
            float dz = z - obstacle.Z;

            if (obstacle.Shape == ShapeCircle)
            {
                float sum = obstacle.Radius + radius;
                return dx * dx + dz * dz <= sum * sum;
            }

            // Точка в системе координат повёрнутой коробки и расстояние до её ближайшей точки.
            float localX = dx * obstacle.Cos + dz * obstacle.Sin;
            float localZ = -dx * obstacle.Sin + dz * obstacle.Cos;
            float clampedX = Mathf.Clamp(localX, -obstacle.HalfX, obstacle.HalfX);
            float clampedZ = Mathf.Clamp(localZ, -obstacle.HalfZ, obstacle.HalfZ);
            float contactX = localX - clampedX;
            float contactZ = localZ - clampedZ;

            return contactX * contactX + contactZ * contactZ <= radius * radius;
        }

        private static int CellIndex(float value) => Mathf.FloorToInt(value / CellSize);

        private static long Key(int cellX, int cellZ) => ((long)cellX << 32) | (uint)cellZ;
    }
}
