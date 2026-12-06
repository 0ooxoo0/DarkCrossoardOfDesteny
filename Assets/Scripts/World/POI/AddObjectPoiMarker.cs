using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    public class AddObjectPoiMarker : MonoBehaviour
    {
        public List<GameObject> Castle;
        private int i = 0;

        [Header("Препятствие постройки")]
        [Tooltip("Доля габаритов постройки, которая блокирует движение. 1 — весь AABB.")]
        [SerializeField, Range(0.1f, 1f)] private float obstacleFill = 0.9f;
        [Tooltip("Запас вокруг габаритов, метры.")]
        [SerializeField, Min(0f)] private float obstaclePadding = 0.3f;
        [Tooltip("Максимальный горизонтальный размер одной коробки, метры. Крупная группа дробится на части.")]
        [SerializeField, Min(1f)] private float maxObstacleExtent = 30f;
        [Tooltip("Минимальная высота препятствия, метры. Плоские ковры, земля и декали не блокируют.")]
        [SerializeField, Min(0f)] private float minObstacleHeight = 0.5f;

        /// <summary>Ограничение глубины дробления: защита от патологических иерархий.</summary>
        private const int MaxDecompositionDepth = 12;

        void Start()
        {
            switch (transform.lossyScale.x)
            {
                case <=8:
                    i = 0;
                    break;

                case 12:
                    i = 1;
                    break;

                case 20:
                    i = 2;
                    break;

                case >20:
                    i = 3;
                    break;

                    default: break;
            }


            GameObject obj = Instantiate(Castle[i]);
            obj.transform.position = this.transform.position;
            obj.transform.rotation = this.transform.rotation;
            RegisterObstacle(obj);
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Регистрирует габариты постройки как статическое препятствие. Коллайдеры не нужны:
        /// карта получает повёрнутые коробки, а движение проверяет их аналитически.
        /// </summary>
        private void RegisterObstacle(GameObject building)
        {
            StaticObstacleMap map = StaticObstacleMap.Shared;
            int owner = RegisterBuildingObstacles(map, building, obstacleFill, obstaclePadding,
                maxObstacleExtent, minObstacleHeight);
            if (owner <= 0) return;

            StaticObstacleLifetime lifetime = building.AddComponent<StaticObstacleLifetime>();
            lifetime.Bind(map, owner);
        }

        /// <summary>
        /// Раскладывает габариты постройки в препятствия. Если группа целиком больше
        /// <paramref name="maxExtent"/> (деревня с десятками домов), она дробится по детям:
        /// иначе одна коробка в сотни метров накрыла бы игрока, и статика перестала бы работать.
        /// Возвращает владельца препятствий или 0, если блокировать нечего.
        /// </summary>
        internal static int RegisterBuildingObstacles(StaticObstacleMap map, GameObject building,
            float fill, float padding, float maxExtent, float minHeight)
        {
            if (map == null || building == null) return 0;

            int owner = map.CreateOwner();
            int boxes = 0;
            RegisterNode(map, owner, building.transform, fill, padding, maxExtent, minHeight, 0, ref boxes);

            if (boxes == 0)
            {
                map.ReleaseOwner(owner);
                return 0;
            }

            return owner;
        }

        private static void RegisterNode(StaticObstacleMap map, int owner, Transform node,
            float fill, float padding, float maxExtent, float minHeight, int depth, ref int boxes)
        {
            if (node == null) return;
            if (!TryGetBounds(node, out Bounds bounds)) return;

            bool fits = bounds.size.x <= maxExtent && bounds.size.z <= maxExtent;
            if (fits)
            {
                if (bounds.size.y < minHeight) return;

                float halfX = bounds.extents.x * fill + padding;
                float halfZ = bounds.extents.z * fill + padding;
                if (halfX < 0.1f || halfZ < 0.1f) return;

                map.AddBox(owner, bounds.center, new Vector2(halfX, halfZ), 0f, bounds.size.y);
                boxes++;
                return;
            }

            if (depth >= MaxDecompositionDepth) return;

            for (int i = 0; i < node.childCount; i++)
            {
                RegisterNode(map, owner, node.GetChild(i), fill, padding, maxExtent, minHeight, depth + 1, ref boxes);
            }
        }

        /// <summary>Мировые габариты всех видимых рендереров узла; пустые рендереры пропускаются.</summary>
        private static bool TryGetBounds(Transform node, out Bounds bounds)
        {
            bounds = default;
            bool hasBounds = false;

            Renderer[] renderers = node.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.bounds.size.sqrMagnitude <= 1e-6f) continue;

                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return hasBounds;
        }
    }
}
