using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Двоичная куча минимума на массивах: Push, Pop, Count, Clear. Свой тип, а не
    /// <c>PriorityQueue</c>: нужны переиспользуемые буферы (массивы растут до максимума и дальше
    /// не аллоцируют) и разрешение равных приоритетов, иначе порядок извлечения задаёт чужая коллекция.
    /// </summary>
    public class BinaryHeap<T>
    {
        private T[] _items;
        private float[] _priorities;
        private int _count;
        private readonly IComparer<T> _tieBreaker;

        /// <summary>Создаёт кучу: при равном приоритете первым извлекается меньший по компаратору элемент.</summary>
        public BinaryHeap(int capacity = 64, IComparer<T> tieBreaker = null)
        {
            if (capacity < 1) capacity = 1;
            _items = new T[capacity];
            _priorities = new float[capacity];
            _tieBreaker = tieBreaker ?? Comparer<T>.Default;
        }

        /// <summary>Число элементов в куче.</summary>
        public int Count => _count;

        /// <summary>Добавляет элемент с приоритетом, просеивая вверх.</summary>
        public void Push(T item, float priority)
        {
            if (_count == _items.Length) Grow();

            int index = _count++;
            _items[index] = item;
            _priorities[index] = priority;

            while (index > 0)
            {
                int parent = (index - 1) >> 1;
                if (CompareAt(index, parent) >= 0) break;
                Swap(index, parent);
                index = parent;
            }
        }

        /// <summary>Извлекает элемент с минимальным приоритетом; на пустой куче бросает исключение.</summary>
        public T Pop()
        {
            if (_count == 0) throw new InvalidOperationException("BinaryHeap.Pop на пустой куче");

            T result = _items[0];
            _count--;

            if (_count > 0)
            {
                _items[0] = _items[_count];
                _priorities[0] = _priorities[_count];
                SiftDown(0);
            }

            _items[_count] = default;
            return result;
        }

        /// <summary>Очищает кучу, сохраняя память: массивы переиспользуются следующим поиском.</summary>
        public void Clear()
        {
            // Ссылочные элементы обнуляются, чтобы куча не держала их живыми между поисками.
            if (RuntimeHelpers.IsReferenceOrContainsReferences<T>()) Array.Clear(_items, 0, _count);
            _count = 0;
        }

        // Просеивает вниз, выбирая меньшего из двух потомков.
        private void SiftDown(int index)
        {
            while (true)
            {
                int left = (index << 1) + 1;
                if (left >= _count) return;

                int best = left;
                int right = left + 1;
                if (right < _count && CompareAt(right, left) < 0) best = right;
                if (CompareAt(best, index) >= 0) return;

                Swap(index, best);
                index = best;
            }
        }

        // Сравнение по приоритету, при равенстве — по компаратору элементов.
        private int CompareAt(int a, int b)
        {
            float pa = _priorities[a];
            float pb = _priorities[b];
            if (pa < pb) return -1;
            if (pa > pb) return 1;
            return _tieBreaker.Compare(_items[a], _items[b]);
        }

        private void Swap(int a, int b)
        {
            (T item, float priority) = (_items[a], _priorities[a]);
            _items[a] = _items[b];
            _priorities[a] = _priorities[b];
            _items[b] = item;
            _priorities[b] = priority;
        }

        // Удваивает ёмкость: рост случается редко и не в горячем пути поиска.
        private void Grow()
        {
            int capacity = _items.Length << 1;
            Array.Resize(ref _items, capacity);
            Array.Resize(ref _priorities, capacity);
        }
    }
}
