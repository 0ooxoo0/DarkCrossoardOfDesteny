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

            /// <summary>Нижняя граница по мировому Y. -inf — препятствие уходит в землю.</summary>
            public float Bottom;

            /// <summary>Верхняя граница по мировому Y. +inf — «стена без верха» (старый API).</summary>
            public float Top;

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

        /// <summary>
        /// Добавляет круглое препятствие: ствол, камень, алтарь.
        /// Перегрузка без подошвы означает «бесконечное по высоте» — так вёл себя старый API.
        /// </summary>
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
                Bottom = float.NegativeInfinity,
                Top = float.PositiveInfinity,
                Shape = ShapeCircle,
                Owner = owner,
                Id = _nextId++,
            };

            Insert(obstacle, data, radius, radius, x, z);
        }

        /// <summary>
        /// Круг с явной подошвой: <paramref name="baseY"/> — низ модели, <paramref name="height"/> —
        /// её высота. <paramref name="height"/> ≤ 0 означает «вверх бесконечно».
        /// </summary>
        public void AddCircle(int owner, float x, float z, float radius, float baseY, float height)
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
                Bottom = baseY,
                Top = height > 0f ? baseY + height : float.PositiveInfinity,
                Shape = ShapeCircle,
                Owner = owner,
                Id = _nextId++,
            };

            Insert(obstacle, data, radius, radius, x, z);
        }

        /// <summary>
        /// Добавляет повёрнутую коробку: стены постройки, склеп, кладбищенская ограда.
        /// <paramref name="height"/> &gt; 0 — коробка занимает [center.y - h/2, center.y + h/2],
        /// иначе считается бесконечной по высоте (старый API).
        /// </summary>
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

            bool hasHeight = height > 0f;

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
                Bottom = hasHeight ? center.y - height * 0.5f : float.NegativeInfinity,
                Top = hasHeight ? center.y + height * 0.5f : float.PositiveInfinity,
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

        /// <summary>Пересекается ли круг тела (x, z, radius) с каким-либо препятствием на любой высоте.</summary>
        public bool Overlaps(float x, float z, float radius) =>
            Query(x, z, radius, float.NegativeInfinity, float.PositiveInfinity, null, null);

        /// <summary>
        /// То же, но препятствия с перечисленными id игнорируются. Нужно, чтобы выпутать тело,
        /// которое уже стоит внутри статики, не отключая проверку всех остальных препятствий.
        /// </summary>
        public bool Overlaps(float x, float z, float radius, List<int> ignoreIds) =>
            Query(x, z, radius, float.NegativeInfinity, float.PositiveInfinity, ignoreIds, null);

        /// <summary>
        /// Пересекается ли круг тела с препятствием, если тело занимает по Y отрезок
        /// [<paramref name="minY"/>, <paramref name="maxY"/>]. Подземное и то, что выше макушки,
        /// не блокирует.
        /// </summary>
        public bool Overlaps(float x, float z, float radius, float minY, float maxY) =>
            Query(x, z, radius, minY, maxY, null, null);

        /// <summary>То же, что <see cref="Overlaps(float,float,float,List{int},float,float)"/>, с игнором по id.</summary>
        public bool Overlaps(float x, float z, float radius, List<int> ignoreIds, float minY, float maxY) =>
            Query(x, z, radius, minY, maxY, ignoreIds, null);

        /// <summary>Собирает id препятствий, пересекающих круг тела на любой высоте. Список пополняется без дублей.</summary>
        public void CollectOverlaps(float x, float z, float radius, List<int> into) =>
            Query(x, z, radius, float.NegativeInfinity, float.PositiveInfinity, null, into);

        /// <summary>Собирает id препятствий, пересекающих круг тела в вертикальном диапазоне [minY, maxY].</summary>
        public void CollectOverlaps(float x, float z, float radius, float minY, float maxY, List<int> into) =>
            Query(x, z, radius, minY, maxY, null, into);

        /// <summary>
        /// Ищет верх препятствия под точкой (x, z), на который можно встать: не выше
        /// <paramref name="maxTopY"/> и не «бесконечная стена». Возвращает самый высокий подходящий верх.
        /// </summary>
        public bool TryGetSupportTop(float x, float z, float maxTopY, out float top)
        {
            top = float.NegativeInfinity;
            bool found = false;

            int cellX = CellIndex(x);
            int cellZ = CellIndex(z);

            if (_cells.TryGetValue(Key(cellX, cellZ), out List<Obstacle> list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    Obstacle obstacle = list[i];
                    ConsiderSupport(in obstacle, x, z, maxTopY, ref top, ref found);
                }
            }

            for (int i = 0; i < _large.Count; i++)
            {
                Obstacle obstacle = _large[i];
                ConsiderSupport(in obstacle, x, z, maxTopY, ref top, ref found);
            }

            return found;
        }

        private static void ConsiderSupport(in Obstacle obstacle, float x, float z, float maxTopY, ref float top, ref bool found)
        {
            // Записано отрицанием, чтобы NaN и +inf («стена без верха») тоже отсекались.
            if (!(obstacle.Top <= maxTopY)) return;
            if (!Overlaps(in obstacle, x, z, 0f, float.NegativeInfinity, maxTopY)) return;

            if (obstacle.Top > top)
            {
                top = obstacle.Top;
                found = true;
            }
        }

        private bool Query(float x, float z, float radius, float minY, float maxY, List<int> ignoreIds, List<int> collectInto)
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
                        if (!Overlaps(in obstacle, x, z, radius, minY, maxY)) continue;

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
                if (!Overlaps(in obstacle, x, z, radius, minY, maxY)) continue;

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

        private static bool Overlaps(in Obstacle obstacle, float x, float z, float radius, float minY, float maxY)
        {
            // Вертикальный фильтр до геометрии: подземное не мешает, потолок над головой тоже.
            // Отрицанием отсекаем и NaN: иначе он вёл бы себя как «блокирует везде».
            if (!(obstacle.Top > minY) || !(obstacle.Bottom < maxY)) return false;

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
