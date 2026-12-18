using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Пул коллайдеров растительности: стволы деревьев (квадратная призма radius × height)
    /// и только рядом с игроком. Габарит всего меша не используется: крона дала бы
    /// невидимую стену шириной в несколько метров.
    /// Фича включается в WorldConfig (`vegetationColliders`): коллайдер на каждый
    /// экземпляр дорог, поэтому пул живёт в радиусе вокруг игрока.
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

        /// <summary>
        /// Ставит коллайдер по стволу дерева; пул расширяется по мере надобности.
        /// <paramref name="basePosition"/> — точка на земле под стволом, размеры уже
        /// умножены на масштаб экземпляра.
        /// </summary>
        public void Place(Vector3 basePosition, float radius, float height)
        {
            // Низ призмы — на земле, поэтому центр поднимается на половину высоты.
            // Поворот ствола не важен: квадрат в плане одинаков со всех сторон.
            PlaceBox(basePosition + Vector3.up * (height * 0.5f), Quaternion.identity,
                new Vector3(radius * 2f, height, radius * 2f));
        }

        /// <summary>
        /// Ставит коллайдер по готовым мировым центру, повороту и размеру: так камень
        /// получает коробку по фактическим габаритам модели, включая смещение и поворот.
        /// </summary>
        public void PlaceBox(Vector3 worldCenter, Quaternion rotation, Vector3 size)
        {
            if (size.x <= 0f || size.y <= 0f || size.z <= 0f) return;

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

            collider.transform.SetPositionAndRotation(worldCenter, rotation);
            collider.center = Vector3.zero;
            collider.size = size;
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
