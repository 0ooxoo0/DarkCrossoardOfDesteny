using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Пул коллайдеров растительности: боксы только для деревьев и только рядом с игроком.
    /// Фича выключена по умолчанию (`WorldConfig.vegetationColliders`), потому что коллайдер
    /// на каждый экземпляр — это дорого: физика получает сотни тел на каждый шаг.
    /// </summary>
    public class VegetationColliders
    {
        private readonly List<BoxCollider> _pool = new List<BoxCollider>();
        private readonly Transform _root;
        private int _active;

        /// <summary>Создаёт пул под родительским объектом сцены.</summary>
        public VegetationColliders(Transform parent)
        {
            var root = new GameObject("VegetationColliders");
            root.transform.SetParent(parent, false);
            _root = root.transform;
        }

        /// <summary>Число включённых коллайдеров после последнего обновления.</summary>
        public int ActiveCount => _active;
        /// <summary>Число созданных за всё время коллайдеров, для проверки роста пула.</summary>
        public int Created => _pool.Count;

        /// <summary>Начинает новый проход: места в пуле раздаются с нуля, лишние выключаются в EndRefresh.</summary>
        public void BeginRefresh() => _active = 0;

        /// <summary>Ставит коллайдер по экземпляру дерева; пул расширяется по мере надобности.</summary>
        public void Place(Vector3 position, Quaternion rotation, Vector3 scale, Bounds localBounds)
        {
            BoxCollider collider;
            if (_active < _pool.Count)
            {
                collider = _pool[_active];
            }
            else
            {
                var go = new GameObject("VegCollider");
                go.transform.SetParent(_root, false);
                collider = go.AddComponent<BoxCollider>();
                _pool.Add(collider);
            }

            // Локальные границы меша умножаются на масштаб экземпляра: префабы подгоняются
            // диапазоном MinScale..MaxScale, а BoxCollider в пуле один и тот же, поэтому
            // размер задаётся явно, а не берётся из префаба.
            collider.transform.SetPositionAndRotation(position, rotation);
            collider.center = Vector3.Scale(localBounds.center, scale);
            collider.size = Vector3.Scale(localBounds.size, scale);
            if (!collider.gameObject.activeSelf) collider.gameObject.SetActive(true);
            _active++;
        }

        /// <summary>Завершает проход: лишние коллайдеры выключаются, объекты остаются в пуле.</summary>
        public void EndRefresh()
        {
            for (int i = _active; i < _pool.Count; i++)
            {
                if (_pool[i].gameObject.activeSelf) _pool[i].gameObject.SetActive(false);
            }
        }

        /// <summary>Выключает все коллайдеры, сохраняя пул объектов.</summary>
        public void ReleaseAll()
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].gameObject.activeSelf) _pool[i].gameObject.SetActive(false);
            }

            _active = 0;
        }
    }
}
