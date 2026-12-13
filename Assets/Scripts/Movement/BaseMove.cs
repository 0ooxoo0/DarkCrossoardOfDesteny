using DarkCrossroad.World;
using UnityEngine;
using UnityEngine.Assertions;
using System;

namespace DarkCrossroad.Movement
{
    /// <summary>
    /// Collider-based movement: horizontal step, slope limiting, static obstacle checking
    /// via real Unity primitive collider queries (non-alloc), with contact-normal sliding.
    /// StaticObstacleMap is kept only as a compatibility shim; blocking is resolved
    /// against live colliders in the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BaseMove : MonoBehaviour
    {
        [Header("Тело")]
        [Tooltip("Радиус тела для проверки статики, метры.")]
        [SerializeField, Min(0.05f)] private float bodyRadius = 0.4f;
        [Tooltip("Высота тела, метры. Нужна для совместимости и будущих проверок; по земле не влияет.")]
        [SerializeField, Min(0.1f)] private float bodyHeight = 2f;
        [Tooltip("При старте взять радиус и высоту из CapsuleCollider или CharacterController, если они есть.")]
        [SerializeField] private bool fitBodyToCollider = true;

        [Header("Земля")]
        [Tooltip("Держать трансформ на высоте рельефа. Выключается для отладочных полётов.")]
        [SerializeField] private bool snapToGround = true;
        [Tooltip("Максимальный проходимый склон. Круче — шаг отклоняется.")]
        [SerializeField, Range(1f, 89f)] private float maxSlopeDegrees = 45f;
        [Tooltip("Дополнительно опираться на коллайдеры сценовых лестниц/платформ. MeshCollider не обязателен, достаточно дешёвых BoxCollider.")]
        [SerializeField] private bool sampleColliderGround = true;
        [Tooltip("Высота начала луча для поиска опоры под ногами, метры.")]
        [SerializeField, Min(1f)] private float groundProbeHeight = 20f;
        [Tooltip("Слои коллайдеров, по которым можно стоять/подниматься.")]
        [SerializeField] private LayerMask groundMask = ~0;

        [Header("Статика")]
        [Tooltip("Шаг swept-проверки, метры. Меньше самого тонкого препятствия — иначе туннелирование.")]
        [SerializeField, Min(0.05f)] private float sweepStep = 0.25f;
        [Tooltip("Максимальная высота уступа, на которое тело поднимается без прыжка, метры.")]
        [SerializeField, Min(0.05f)] private float stepUpHeight = 0.6f;

        /// <summary>Запас на погрешность при сравнении верха препятствия с порогом шага.</summary>
        private const float StepEpsilon = 0.01f;

        // Кэш результатов OverlapCapsule для проверки блокировки в старте шага.
        private Collider[] _startOverlaps = new Collider[10];

        // Препятствия, внутри которых тело стояло в начале Move. Их шаг не блокирует:
        // иначе спавн в дереве/камне замораживал бы игрока навсегда. Дальше в этом
        // же шаге они снова становятся твёрдыми.
        private readonly Collider[] _startBlockers = new Collider[16];
        private int _startBlockerCount;

        // Кэш результатов Raycast/CapsuleCast для проверки земли и препятствий.
        private RaycastHit[] _groundHits = new RaycastHit[10];

        private HeightField _heightField;
        private ITerrainSampler _terrainSampler;
        private Terrain _terrain;
        private bool _servicesConfigured;

        // Кэш склона на клетку 1×1 м: шум дорогой, а крутизна за метр почти не меняется.
        private int _slopeCellX;
        private int _slopeCellZ;
        private bool _slopeCellValid;
        private bool _slopePasses;

        /// <summary>Радиус тела, используемый в проверках.</summary>
        public float Radius => bodyRadius;
        /// <summary>Высота тела.</summary>
        public float Height => bodyHeight;
        /// <summary>Мировой Y ступень с учётом прыжка: от него считается порог шага и верх тела.</summary>
        private float _groundY;
        /// <summary>Подъём, разрешённый шагом. В прыжке ступеней нет: тело уже оторвано от земли,
        /// иначе «шаг» добавил бы к высоте прыжка ещё 0.6 м и позволял взбираться на стены.</summary>
        private float _verticalOffset;
        /// <summary>Флаг, указывающий, нужно ли обновить вертикальное позиционирование.</summary>
        private bool _verticalDirty;
        /// <summary>Флаг инициализации компонента.</summary>
        private bool _initialized;

        // Коллайдеры этого объекта и дочерних, чтобы не считать себя самим собой при проверках.
        private Collider[] _selfColliders;

        // Карта статических препятствий (оставлена для обратной совместимости API).
        private StaticObstacleMap _obstacles;

        // Кэш результатов Raycast для проверки земли.
        private static RaycastHit[] GroundHits = new RaycastHit[10];

        /// <summary>Мировой Y ступень с учётом прыжка: от него считается порог шага и верх тела.</summary>
        private float FeetY => _groundY + _verticalOffset;
        /// <summary>Подъём, разрешённый шагом. В прыжке ступеней нет: тело уже оторвано от земли,
        /// иначе «шаг» добавил бы к высоте прыжка ещё 0.6 м и позволял взбираться на стены.</summary>
        private float StepAllowance => _verticalOffset > 0.0001f ? 0f : stepUpHeight;
        /// <summary>Стоит ли объект на земле (без учёта прыжка).</summary>
        public bool IsGrounded => _verticalOffset <= 0.0001f;
        /// <summary>Есть ли источник высоты: HeightField процедурного мира или Unity Terrain.</summary>
        public bool HasGroundSource
        {
            get
            {
                ResolveServices();
                return _heightField != null || _terrain != null || _terrainSampler != null;
            }
        }
        /// <summary>Последняя горизонтальная скорость, м/с. Для анимации и шагов.</summary>
        public Vector3 Velocity => _velocity;
        /// <summary>Внешний запрет движения (атака, каст, блок).</summary>
        public bool MovementEnabled { get; set; } = true;

        private Vector3 _velocity;

        /// <summary>Вертикальное смещение над рельефом: прыжок игрока.</summary>
        public float VerticalOffset
        {
            get => _verticalOffset;
            set
            {
                float next = Mathf.Max(0f, value);
                if (Mathf.Abs(next - _verticalOffset) <= 1e-5f) return;

                _verticalOffset = next;
                _verticalDirty = true;
            }
        }

        private void Awake() => Initialize();
        private void OnEnable() => Initialize();

        /// <summary>Идемпотентная настройка: подхват коллайдера и сервисов мира.</summary>
        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            if (fitBodyToCollider) FitFromCollider();
            _selfColliders = GetComponentsInChildren<Collider>(true);

            _groundY = transform.position.y;
            ResolveServices();
            _verticalDirty = true;
        }

        /// <summary>
        /// Явно задаёт источники высоты и статики. Пустые значения отключают авто-подбор:
        /// тесты и ручные сборки не должны подхватывать Terrain открытой сцены.
        /// </summary>
        public void Configure(HeightField heightField, StaticObstacleMap obstacles)
        {
            Initialize();
            _servicesConfigured = true;
            _heightField = heightField;
            _terrainSampler = heightField;
            _obstacles = obstacles;
            _terrain = null;

            // Источник высоты сменился: старый кэш склона и высота земли относятся к прошлому миру.
            _slopeCellValid = false;
            _groundY = transform.position.y;
            _verticalDirty = true;
        }

        /// <summary>
        /// Тестовый вход: подставляет произвольный сэмплер рельефа, не обязательно HeightField.
        /// Нужен, чтобы проверить уклон и опору коллайдера без процедурного мира.
        /// </summary>
        internal void ConfigureTerrainForTests(ITerrainSampler terrain, StaticObstacleMap obstacles)
        {
            Initialize();
            _servicesConfigured = true;
            _terrainSampler = terrain;
            _heightField = terrain as HeightField;
            _terrain = null;
            _obstacles = obstacles;

            _slopeCellValid = false;
            _groundY = transform.position.y;
            _verticalDirty = true;
        }

        /// <summary>
        /// Проверка: есть ли препятствие (капсула overlap/penetration) в позиции feet/top.
        /// Использует Physics.OverlapCapsuleNonAlloc (non-alloc) с LayerMask obstacleMask.
        /// Возвращает true, если blocking коллайдер найден.
        /// </summary>
        private bool HasBlocking(Vector3 position)
        {
            GetBodyCapsule(position, out Vector3 capsuleBottom, out Vector3 capsuleTop);

            // Use OverlapCapsuleNonAlloc for non-alloc query.
            // The capsule extends from bottom to top, radius = bodyRadius.
            // We only need to know if ANY obstacle collider overlaps; we'll check later.
            int hitCount = Physics.OverlapCapsuleNonAlloc(capsuleBottom, capsuleTop, bodyRadius,
                _startOverlaps, groundMask, QueryTriggerInteraction.Ignore);

            // Своя капсула не должна блокировать себя, а животные — динамические существа:
            // игрок проходит сквозь них, как сквозь декорации, а не упирается в стену.
            int blockingCount = 0;
            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = _startOverlaps[i];
                if (hit == null) continue;
                if (IsSelfCollider(hit)) continue;
                if (IsCreatureCollider(hit)) continue;
                if (IsStartBlocker(hit)) continue;
                blockingCount++;
            }

            return blockingCount > 0;
        }

        /// <summary>
        /// Капсула тела: от порога шага (feet + StepAllowance) до макушки (feet + bodyHeight).
        /// Нижняя и верхняя точки — центры полусфер, поэтому сдвинуты внутрь на радиус.
        /// Всё, что ниже порога шага, тело перешагивает: ступени, низкие камни, бордюры.
        /// </summary>
        private void GetBodyCapsule(Vector3 position, out Vector3 bottom, out Vector3 top)
        {
            float feet = position.y;
            float lowest = feet + StepAllowance + StepEpsilon;
            float highest = feet + bodyHeight;
            float bottomCenter = lowest + bodyRadius;
            float topCenter = Mathf.Max(bottomCenter, highest - bodyRadius);
            bottom = new Vector3(position.x, bottomCenter, position.z);
            top = new Vector3(position.x, topCenter, position.z);
        }

        /// <summary>
        /// Пытаемся скользить по контакту: вычисляем следующую позицию и направление,
        /// проектируя оставшуюся проекцию на плоскость контакта (normal-slide).
        /// Возвращает true, если скольжение удалось.
        /// </summary>
        private bool TrySlide(Vector3 position, Vector3 direction, float step,
            out Vector3 nextPosition, out Vector3 nextDirection)
        {
            nextPosition = position;
            nextDirection = direction;

            // Perform a capsulecast/sweep in the direction to find the hit point and normal.
            // Using CapsuleCastNonAlloc for non-alloc; we only need the first hit.
            GetBodyCapsule(position, out Vector3 capsuleBottom, out Vector3 capsuleTop);

            // We'll do a single spherecast/sweep: cast a capsule forward and find the hit.
            // The result array needs to be pre-allocated; we use a static buffer.
            int hitCount = Physics.CapsuleCastNonAlloc(capsuleBottom, capsuleTop, bodyRadius,
                direction, _groundHits, step, groundMask, QueryTriggerInteraction.Ignore);

            if (hitCount == 0)
            {
                // No blocking collider found — full step is passable.
                nextPosition = position + direction * step;
                nextDirection = direction;
                return false; // no blocking, slide not needed
            }

            // Берём ближайший коллайдер, который действительно может остановить тело:
            // своя капсула и животные прозрачны, иначе они «съедали» бы скольжение у стены.
            int bestIdx = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit currentHit = _groundHits[i];
                Collider currentCollider = currentHit.collider;
                if (currentCollider == null) continue;
                if (IsSelfCollider(currentCollider)) continue;
                if (IsCreatureCollider(currentCollider)) continue;

                if (currentHit.distance < bestDistance)
                {
                    bestDistance = currentHit.distance;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                nextPosition = position + direction * step;
                nextDirection = direction;
                return false;
            }

            RaycastHit hit = _groundHits[bestIdx];
            float bestFraction = bestDistance / step;

            // Project remaining motion along the contact plane (slide).
            // The slide direction is the component of 'direction' tangent to hit.normal, within XZ.
            Vector3 hitNormal = hit.normal;
            // Remove the up component to get a horizontal-ish normal.
            hitNormal.y = 0f;
            if (hitNormal.sqrMagnitude < 1e-6f) { nextPosition = position + direction * step; nextDirection = direction; return false; }
            hitNormal.Normalize();

            // Slide direction: project direction onto the plane perpendicular to hitNormal.
            // We keep only X and Z components: slide = direction - (direction.dot(hitNormal)) * hitNormal, then zero Y.
            float dirDotNormal = Vector3.Dot(direction, hitNormal);
            Vector3 slideDir = direction - hitNormal * dirDotNormal;
            slideDir.y = 0f;
            slideDir.Normalize();

            // Compute next position: move up to the hit point, then slide along the surface.
            // We move to the hit point and then a small further distance along the slide direction.
            float moveToHit = step * bestFraction;
            Vector3 nextPos = position + direction * moveToHit;
            // Slide an additional small distance along the contact plane to maintain progress.
            float slideAmount = step * 0.2f; // small slide to maintain momentum
            nextPos = nextPos + slideDir * slideAmount;

            nextDirection = slideDir;
            return true;
        }

        /// <summary>
        /// Горизонтальный шаг подшагами. Возвращает фактически пройденное расстояние:
        /// если впереди препятствие, шаг обрезается, а не проталкивает сквозь него.
        /// Теперь использует Physics.OverlapCapsuleNonAlloc / CapsuleCastNonAlloc вместо
        /// StaticObstacleMap, с проскользанием по нормали контакта.
        /// </summary>
        public float Move(Vector3 direction, float distance)
        {
            Initialize();
            ResolveServices();

            if (!MovementEnabled || distance <= 0f)
            {
                _velocity = Vector3.zero;
                return 0f;
            }

            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f)
            {
                _velocity = Vector3.zero;
                return 0f;
            }

            direction.Normalize();

            Vector3 start = transform.position;
            Vector3 position = start;
            Vector3 currentDirection = direction;
            float remaining = distance;
            float stepLimit = Mathf.Max(0.05f, Mathf.Min(sweepStep, bodyRadius * 0.5f));
            int guard = 0;

            // Запоминаем препятствия, внутри которых тело оказалось в начале шага
            // (спавн в дереве, чанк загрузился поверх игрока): их HasBlocking пропускает,
            // чтобы можно было выбраться. Остальные коллайдеры блокируют как обычно.
            GetBodyCapsule(start, out Vector3 startBottom, out Vector3 startTop);
            _startBlockerCount = Physics.OverlapCapsuleNonAlloc(startBottom, startTop,
                bodyRadius, _startBlockers, groundMask, QueryTriggerInteraction.Ignore);

            while (remaining > 1e-4f && guard++ < 512)
            {
                float step = Mathf.Min(remaining, stepLimit);
                Vector3 candidate = position + currentDirection * step;

                // Passable = коллайдеры + уклон + опора под ногами. Вызывать один
                // HasBlocking нельзя: тогда крутые склоны и провалы под платформами
                // перестают блокировать и игрок ходит по стенам.
                if (Passable(candidate))
                {
                    // Full step is passable — advance.
                    position = candidate;
                    remaining -= step;
                    continue;
                }

                // Blocking detected — try to slide along the contact normal.
                bool slid = TrySlide(position, currentDirection, step,
                    out Vector3 slidPosition, out Vector3 slidDirection);

                if (slid)
                {
                    position = slidPosition;
                    currentDirection = slidDirection;
                    remaining -= step;
                    // After sliding, continue the loop; the new direction may be partly axis-only
                    // or a combination, and HasBlocking/TrySlide will handle it.
                    continue;
                }

                // Could not slide — we're stuck, stop moving.
                break;
            }

            float moved = Vector3.Distance(
                new Vector3(start.x, 0f, start.z),
                new Vector3(position.x, 0f, position.z));

            _groundY = SampleGround(position.x, position.z);
            transform.position = new Vector3(position.x, _groundY + _verticalOffset, position.z);
            _verticalDirty = false;

            float dt = Time.deltaTime;
            _velocity = dt > 1e-5f && moved > 0f ? (position - start) / dt : Vector3.zero;
            return moved;
        }

        /// <summary>
        /// Ставит объект в точку и сразу прижимает к рельефу; сбрасывает прыжок.
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            Initialize();
            ResolveServices();

            _verticalOffset = 0f;
            _verticalDirty = false;
            transform.SetPositionAndRotation(position, rotation);

            _groundY = position.y;
            if (_heightField != null || _terrain != null || _terrainSampler != null)
                _groundY = SampleGround(position.x, position.z);
            transform.position = new Vector3(position.x, _groundY, position.z);
        }

        /// <summary>
        /// Применяет вертикальное смещение немедленно: нужно тестам и телепорту.
        /// </summary>
        public void ApplyVerticalNow() => ApplyVertical();

        private void LateUpdate()
        {
            if (!_initialized || !snapToGround || !_verticalDirty) return;
            ApplyVertical();
        }

        private void ApplyVertical()
        {
            ResolveServices();

            Vector3 position = transform.position;
            if (_heightField != null || _terrain != null || _terrainSampler != null)
                _groundY = SampleGround(position.x, position.z);

            float y = _groundY + _verticalOffset;
            transform.position = new Vector3(position.x, y, position.z);
            _verticalDirty = false;
        }

        private bool Passable(Vector3 position)
        {
            float feet = FeetY;

            // Now blocking is determined by HasBlocking() which uses Physics capsule queries.
            // We no longer consult _obstacles.Overlaps() here; destructibility is automatic
            // because destroyed colliders disappear from the physics queries.
            if (HasBlocking(position)) return false;

            if ((_heightField != null || _terrainSampler != null) && maxSlopeDegrees < 89.9f &&
                !SlopePasses(position.x, position.z) && !ColliderSupportPasses(position.x, position.z))
                return false;

            return true;
        }

        /// <summary>
        /// Есть ли под точкой проходимая поверхность (лестница, платформа): тогда кретизна
        /// рельефа не мешает идти — тело опирается на коллайдер, а не на HeightField.
        /// Опора обязана лежать в пределах шага, иначе подвал или платформа в десятках метров
        /// под ногами сделали бы проходимым любой крутой склон.
        /// </summary>
        private bool ColliderSupportPasses(float x, float z)
        {
            float baseGround = SampleBaseGround(x, z, out bool hasBase);
            float minY = FeetY - stepUpHeight - StepEpsilon;
            return !float.IsNaN(SampleColliderGround(x, z, baseGround, hasBase, minY));
        }

        /// <summary>Проверка склона с кэшем на метровую клетку: без лишних выборок шума на каждом подшаге.</summary>
        private bool SlopePasses(float x, float z)
        {
            int cellX = Mathf.FloorToInt(x);
            int cellZ = Mathf.FloorToInt(z);
            if (_slopeCellValid && cellX == _slopeCellX && cellZ == _slopeCellZ) return _slopePasses;

            _slopeCellX = cellX;
            _slopeCellZ = cellZ;
            _slopeCellValid = true;

            float slope;
            if (_heightField != null) slope = _heightField.SampleSlopeDegrees(x, z);
            else if (_terrainSampler != null) slope = _terrainSampler.SampleSlopeDegrees(x, z);
            else slope = 0f;

            _slopePasses = slope <= maxSlopeDegrees;
            return _slopePasses;
        }

        private float SampleGround(float x, float z)
        {
            float baseGround = SampleBaseGround(x, z, out bool hasBase);
            float feet = FeetY;

            // Под статики в пределах шага — тоже пол: так надгробья и низкие плиты
            // становятся ступенями. Уже лежащее ниже ступней (подземное) полом не считается.
            if (_obstacles != null &&
                _obstacles.TryGetSupportTop(x, z, feet + StepAllowance + StepEpsilon, out float support) &&
                support > baseGround && support > feet - StepEpsilon)
            {
                baseGround = support;
                hasBase = true;
            }

            float colliderGround = SampleColliderGround(x, z, baseGround, hasBase);
            if (!float.IsNaN(colliderGround))
            {
                return hasBase ? Mathf.Max(baseGround, colliderGround) : colliderGround;
            }

            return baseGround;
        }

        /// <summary>Рельеф без учёта статики и коллайдеров: HeightField, затем сэмплер, затем Terrain.</summary>
        private float SampleBaseGround(float x, float z, out bool hasBase)
        {
            if (_heightField != null)
            {
                hasBase = true;
                return _heightField.SampleHeightBilinear(x, z);
            }

            if (_terrainSampler != null)
            {
                hasBase = true;
                return _terrainSampler.SampleHeight(x, z);
            }

            if (_terrain != null)
            {
                hasBase = true;
                return _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y;
            }

            hasBase = false;
            return _groundY;
        }

        /// <summary>
        /// Ищет опору под точкой по физическим коллайдерам. Нужно для лестниц/платформ
        /// внутри префабов, которых нет в HeightField. Возвращает NaN, если опоры нет.
        /// <paramref name="minY"/> ограничивает поиск снизу: опора для проверки склона должна
        /// быть в пределах шага, а не подвалом в десятках метров.
        /// </summary>
        private float SampleColliderGround(float x, float z, float baseGround, bool hasBaseGround,
            float minY = float.NegativeInfinity)
        {
            if (!sampleColliderGround) return float.NaN;

            float originY = (hasBaseGround ? baseGround : transform.position.y) + groundProbeHeight;
            Vector3 origin = new Vector3(x, originY, z);
            float distance = groundProbeHeight + 40f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, GroundHits, distance, groundMask,
                QueryTriggerInteraction.Ignore);
            if (hitCount <= 0) return float.NaN;

            float best = float.NaN;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = GroundHits[i];
                Collider collider = hit.collider;
                if (collider == null) continue;
                if (IsSelfCollider(collider)) continue;
                if (IsIgnoredGroundCollider(collider)) continue;
                if (hit.point.y < minY) continue;

                // Слишком крутая поверхность (стена/бок лестницы) не считается полом.
                float slope = Vector3.Angle(hit.normal, Vector3.up);
                if (slope > maxSlopeDegrees + 0.5f) continue;

                // Не даём "встать" на слишком высокий уступ за один шаг, но позволяем
                // постепенно подниматься по лестнице (опираемся на текущую опору, не на HeightField).
                float maxStepUp = FeetY + StepAllowance + StepEpsilon;
                if (hit.point.y > maxStepUp) continue;

                if (float.IsNaN(best) || hit.point.y > best) best = hit.point.y;
            }

            return best;
        }

        private bool IsSelfCollider(Collider collider)
        {
            if (_selfColliders == null) return false;
            for (int i = 0; i < _selfColliders.Length; i++)
            {
                if (_selfColliders[i] == collider) return true;
            }

            return false;
        }

        private static bool IsIgnoredGroundCollider(Collider collider)
        {
            int layer = collider.gameObject.layer;
            string name = LayerMask.LayerToName(layer);
            if (name == "Player" || name == "Enemy" || name == "CameraOccluder") return true;

            // Существа/контроллеры с коллайдерами не должны становиться "землёй".
            if (collider.GetComponentInParent<BaseMove>() != null) return true;
            if (IsCreatureCollider(collider)) return true;
            return false;
        }

        /// <summary>
        /// Животные — динамические существа, а не статика: игрок проходит сквозь них.
        /// Проверяем компонент, а не слой: слой CameraOccluder общий с деревьями и декорациями.
        /// </summary>
        private static bool IsCreatureCollider(Collider collider)
        {
            return collider != null && collider.GetComponentInParent<AnimalAI>() != null;
        }

        /// <summary>Коллайдер, внутри которого тело стояло в начале текущего Move.</summary>
        private bool IsStartBlocker(Collider collider)
        {
            for (int i = 0; i < _startBlockerCount; i++)
            {
                if (_startBlockers[i] == collider) return true;
            }

            return false;
        }

        private void ResolveServices()
        {
            if (_servicesConfigured)
            {
                // _obstacles may be left as-set or cleared; blocking no longer depends on it.
                // Kept for API compatibility only; actual blocking uses Physics queries.
                if (_obstacles == null) _obstacles = StaticObstacleMap.Shared;
                return;
            }

            if (_heightField == null)
            {
                WorldBootstrap bootstrap = WorldBootstrap.Active;
                if (bootstrap != null) _heightField = bootstrap.HeightField;
                // Сцена без процедурного мира (ручной Game/Terrain): высота берётся у Terrain,
                // иначе персонаж шёл бы по одной высоте спавна и вис/тонул на склонах.
                if (_heightField == null && _terrain == null) _terrain = Terrain.activeTerrain;
            }

            // Объект obstacle-map оставлен для обратной совместимости; блокировка
            // теперь происходит через Physics.OverlapCapsule / CapsuleCast queries.
            if (_obstacles == null) _obstacles = StaticObstacleMap.Shared;

            // HeightField сам реализует ITerrainSampler; держим ссылку, чтобы уклон читался
            // и через интерфейс (тесты, альтернативные миры).
            if (_heightField != null) _terrainSampler = _heightField;
        }

        private void FitFromCollider()
        {
            CapsuleCollider capsule = GetComponent<CapsuleCollider>();
            if (capsule != null && !capsule.isTrigger)
            {
                Vector3 scale = transform.lossyScale;
                float horizontal = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                bodyRadius = Mathf.Max(0.05f, capsule.radius * horizontal);
                bodyHeight = Mathf.Max(0.1f, capsule.height * Mathf.Abs(scale.y));
                return;
            }

            CharacterController controller = GetComponent<CharacterController>();
            if (controller != null && !controller.isTrigger)
            {
                Vector3 scale = transform.lossyScale;
                float horizontal = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
                bodyRadius = Mathf.Max(0.05f, controller.radius * horizontal);
                bodyHeight = Mathf.Max(0.1f, controller.height * Mathf.Abs(scale.y));
            }
        }
    }
}