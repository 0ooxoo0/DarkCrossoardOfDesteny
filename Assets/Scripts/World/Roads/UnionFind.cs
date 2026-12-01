namespace DarkCrossroad.World
{
    /// <summary>
    /// Система непересекающихся множеств для Краскала: объединение по рангу и сжатие путей в Find.
    /// Буферы переиспользуются между пересчётами графа, поэтому Reset не аллоцирует.
    /// </summary>
    public class UnionFind
    {
        private int[] _parent;
        private int[] _rank;
        private int _count;
        private int _components;

        /// <summary>Создаёт структуру на count элементов, каждый в своей компоненте.</summary>
        public UnionFind(int count) => Reset(count);

        /// <summary>Число элементов в структуре.</summary>
        public int Count => _count;
        /// <summary>Число непересекающихся компонент.</summary>
        public int Components => _components;

        /// <summary>
        /// Возвращает структуру к состоянию «каждый сам за себя» на count элементов.
        /// Буферы растут при необходимости и дальше не перевыделяются.
        /// </summary>
        public void Reset(int count)
        {
            if (count < 0) count = 0;

            if (_parent == null || _parent.Length < count)
            {
                _parent = new int[count];
                _rank = new int[count];
            }

            for (int i = 0; i < count; i++)
            {
                _parent[i] = i;
                _rank[i] = 0;
            }

            _count = count;
            _components = count;
        }

        /// <summary>Корень множества элемента x; путь от x до корня сжимается за два прохода.</summary>
        public int Find(int x)
        {
            int root = x;
            while (_parent[root] != root) root = _parent[root];

            // Сжатие пути: все узлы цепочки начинают указывать прямо на корень,
            // поэтому следующие Find по ним стоят один шаг.
            while (_parent[x] != root)
            {
                int next = _parent[x];
                _parent[x] = root;
                x = next;
            }

            return root;
        }

        /// <summary>Объединяет множества по рангу; false, если элементы уже в одной компоненте.</summary>
        public bool Union(int a, int b)
        {
            int rootA = Find(a);
            int rootB = Find(b);
            if (rootA == rootB) return false;

            if (_rank[rootA] < _rank[rootB])
            {
                int swap = rootA;
                rootA = rootB;
                rootB = swap;
            }

            _parent[rootB] = rootA;
            if (_rank[rootA] == _rank[rootB]) _rank[rootA]++;
            _components--;
            return true;
        }
    }
}
