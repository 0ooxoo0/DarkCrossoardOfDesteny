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
        [SerializeField, Min(0f)] private float minObstacleHeight = 0.2f;

        /// <summary>Ограничение глубины дробления: защита от патологических иерархий.</summary>
        private const int MaxDecompositionDepth = 12;

        /// <summary>Созданная активность: живёт ровно столько же, сколько маркер.</summary>
        private GameObject _activity;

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

                    default:
                    Debug.LogWarning("AddObjectPoiMarker: масштаб маркера " + transform.lossyScale.x +
                                     " не сопоставлен ни одному префабу, взят алтарь.", this);
                    break;
            }

            if (Castle == null || Castle.Count == 0)
            {
                Debug.LogWarning("AddObjectPoiMarker: список Castle пуст, активность не создана.", this);
                gameObject.SetActive(false);
                return;
            }

            int index = Mathf.Clamp(i, 0, Castle.Count - 1);
            if (Castle[index] == null)
            {
                Debug.LogWarning("AddObjectPoiMarker: в списке Castle нет префаба для индекса " + index, this);
                gameObject.SetActive(false);
                return;
            }

            // Инстанцируем сразу в мировых координатах маркера: если создать
            // префаб в (0,0,0) и перенести следующим кадром, его коллайдеры
            // на кадр окажутся в начале мира и вытолкнут игрока/юнитов вверх.
            GameObject obj = Instantiate(Castle[index], transform.position, transform.rotation);
            _activity = obj;

            // У активностей есть точные коллайдеры по мешам: они дают и опору, и блокировку.
            // Приблизительные AABB оставляем только если твёрдых коллайдеров нет ИЛИ
            // на корне нет PoiActivitySurface: BaseMove не считает CameraOccluder опорой
            // без этой метки, и без AABB игрок провалился бы сквозь всю активность.
            bool hasSolidCollider = HasActiveSolidCollider(obj);
            bool hasMarker = obj.GetComponent<PoiActivitySurface>() != null;
            if (hasSolidCollider && !hasMarker)
            {
                Debug.LogError("AddObjectPoiMarker: у '" + obj.name +
                               "' есть коллайдеры, но нет PoiActivitySurface на корне: " +
                               "включаю запасной AABB, иначе опора пропадёт.", obj);
            }

            if (!hasSolidCollider || !hasMarker) RegisterObstacle(obj);

            gameObject.SetActive(false);
        }

        /// <summary>
        /// Активность не парентится к маркеру (маркер отмасштабирован под площадку, а постройка
        /// должна остаться в своём масштабе). Поэтому удаляем её вместе с маркером вручную:
        /// иначе выгрузка чанка оставляла бы в сцене невидимые копии со всеми коллайдерами.
        /// </summary>
        private void OnDestroy()
        {
            if (_activity == null) return;
            if (Application.isPlaying) Destroy(_activity);
            else DestroyImmediate(_activity);
            _activity = null;
        }

        /// <summary>
        /// Есть ли у постройки твёрдый активный коллайдер. Выключенные и триггерные
        /// коллайдеры опорой не служат, поэтому для них нужен запасной AABB.
        /// </summary>
        private static bool HasActiveSolidCollider(GameObject building)
        {
            Collider[] colliders = building.GetComponentsInChildren<Collider>(true);
            for (int index = 0; index < colliders.Length; index++)
            {
                Collider collider = colliders[index];
                if (collider == null || collider.isTrigger || !collider.enabled) continue;
                if (!collider.gameObject.activeInHierarchy) continue;

                MeshCollider meshCollider = collider as MeshCollider;
                if (meshCollider != null && meshCollider.sharedMesh == null) continue;

                return true;
            }

            return false;
        }

        /// <summary>
        /// Регистрирует габариты постройки как статическое препятствие. Коллайдеры не нужны:
        /// карта получает повёрнутые коробки, а движение проверяет их аналитически.
        /// </summary>
        private void RegisterObstacle(GameObject building)
        {
            StaticObstacleMap map = StaticObstacleMap.Shared;
            System.Func<float, float, float> sampleHeight = null;
            WorldBootstrap bootstrap = WorldBootstrap.Active;
            if (bootstrap != null && bootstrap.HeightField != null)
            {
                HeightField hf = bootstrap.HeightField;
                sampleHeight = (x, z) => hf.SampleHeightBilinear(x, z);
            }

            int owner = RegisterBuildingObstacles(map, building, obstacleFill, obstaclePadding,
                maxObstacleExtent, minObstacleHeight, sampleHeight);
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
            float fill, float padding, float maxExtent, float minHeight,
            System.Func<float, float, float> sampleHeight = null)
        {
            if (map == null || building == null) return 0;

            int owner = map.CreateOwner();
            int boxes = 0;
            float groundY = building.transform.position.y;
            RegisterNode(map, owner, building.transform, fill, padding, maxExtent, minHeight, groundY, sampleHeight, 0, ref boxes);

            if (boxes == 0)
            {
                map.ReleaseOwner(owner);
                return 0;
            }

            return owner;
        }

        private static void RegisterNode(StaticObstacleMap map, int owner, Transform node,
            float fill, float padding, float maxExtent, float minHeight, float groundY,
            System.Func<float, float, float> sampleHeight, int depth, ref int boxes)
        {
            if (node == null) return;

            // Имя описывает только саму ноду, а не её поддерево: контейнер Ground/Background
            // может содержать дома. Поэтому пропускаем лишь собственную коробку, детей обходим всегда.
            bool skipOwnBox = IsWalkableSurface(node.name) || IsNonBlockingDecor(node.name);

            // Регистрируем собственный рендерер узла (а не агрегат детей), чтобы не получить
            // одну огромную коробку на всю активность и не закрыть проходы между объектами.
            Renderer ownRenderer = node.GetComponent<Renderer>();
            if (!skipOwnBox && ownRenderer != null && ownRenderer.bounds.size.sqrMagnitude > 1e-6f)
            {
                Bounds bounds = ownRenderer.bounds;
                bool tooLarge = bounds.size.x > maxExtent || bounds.size.z > maxExtent;

                // Геометрия ниже уровня площадки (утопленная гора, дом в склоне) не должна
                // становиться стеной: тело снаружи её не видит, а карта считала бы её опорой.
                // Геометрия ниже уровня площадки/рельефа (утопленная гора, камень под террейном)
                // не должна становиться стеной: визуально её нет, а карта считала бы её преградой.
                float localGround = groundY;
                if (sampleHeight != null)
                {
                    float terrainY = sampleHeight(bounds.center.x, bounds.center.z);
                    if (terrainY > localGround) localGround = terrainY;
                }

                bool buried = bounds.max.y <= localGround + 0.05f;

                if (!buried && !tooLarge && bounds.size.y >= minHeight)
                {
                    float halfX = bounds.extents.x * fill + padding;
                    float halfZ = bounds.extents.z * fill + padding;
                    if (halfX >= 0.1f && halfZ >= 0.1f)
                    {
                        map.AddBox(owner, bounds.center, new Vector2(halfX, halfZ), 0f, bounds.size.y);
                        boxes++;
                    }
                }
            }

            if (depth >= MaxDecompositionDepth) return;

            for (int i = 0; i < node.childCount; i++)
            {
                RegisterNode(map, owner, node.GetChild(i), fill, padding, maxExtent, minHeight, groundY, sampleHeight, depth + 1, ref boxes);
            }
        }

        /// <summary>
        /// Ходимые поверхности (лестницы, ступени, пандусы) не регистрируются как стены:
        /// по ним нужно подниматься. Опору им даёт raycast в BaseMove, а не карта препятствий.
        /// </summary>
        private static bool IsWalkableSurface(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            return lower.Contains("stair") || lower.Contains("step") || lower.Contains("ladder") ||
                   lower.Contains("ramp") || lower.Contains("gate") || lower.Contains("door");
        }

        /// <summary>
        /// Декор/земля/фон не должны становиться стенами: иначе нельзя подойти к активностям.
        /// </summary>
        private static bool IsNonBlockingDecor(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            return lower.Contains("ground") || lower.Contains("floor") || lower.Contains("dirt") ||
                   lower.Contains("grass") || lower.Contains("terrain") || lower.Contains("sea") ||
                   lower.Contains("ocean") || lower.Contains("water") || lower.Contains("hill") ||
                   lower.Contains("background") || lower.Contains("sky") || lower.Contains("cloud") ||
                   lower.Contains("moon") || lower.Contains("sun") || lower.Contains("stars") ||
                   lower.Contains("light") || lower.Contains("particle") || lower.Contains("fx") ||
                   lower.Contains("decal") || lower.Contains("foliage") || lower.Contains("ivy") ||
                   lower.Contains("flower") || lower.Contains("bush") || lower.Contains("plant") ||
                   lower.Contains("road") || lower.Contains("path") || lower.Contains("pebble") ||
                   lower.Contains("rubble") || lower.Contains("skull") || lower.Contains("bone") ||
                   lower.Contains("debris") || lower.Contains("corpse") || lower.Contains("body") ||
                   lower.Contains("pyre") || lower.Contains("stake");
        }
    }
}
