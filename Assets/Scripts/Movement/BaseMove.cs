using DarkCrossroad.World;
using UnityEngine;

namespace DarkCrossroad.Movement
{
    /// <summary>
    /// Единое движение по земле: горизонтальный шаг, привязка к <see cref="HeightField"/>,
    /// ограничение склона, проверка статических препятствий и вертикальное смещение прыжка.
    /// Не использует физику и NavMesh: высота и статика берутся из данных мира.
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
        [Tooltip("Максимальная высота уступа, на который тело поднимается без прыжка, метры.")]
        [SerializeField, Min(0.05f)] private float stepUpHeight = 0.6f;

        /// <summary>Запас на погрешность при сравнении верха препятствия с порогом шага.</summary>
        private const float StepEpsilon = 0.01f;

        private HeightField _heightField;
        private ITerrainSampler _terrainSampler;
        private StaticObstacleMap _obstacles;
        private Terrain _terrain;
        private bool _servicesConfigured;

        // Препятствия, внутри которых тело стояло в начале шага. Их проверка пропускается,
        // чтобы можно было выпутаться; все остальные препятствия продолжают блокировать.
        private readonly System.Collections.Generic.List<int> _startOverlaps =
            new System.Collections.Generic.List<int>(8);

        private static readonly RaycastHit[] GroundHits = new RaycastHit[8];
        private Collider[] _selfColliders;
        private float _groundY;
        private float _verticalOffset;
        private bool _initialized;
        private bool _verticalDirty = true;
        private Vector3 _velocity;

        // Кэш склона на клетку 1×1 м: шум дорогой, а крутизна за метр почти не меняется.
        private int _slopeCellX;
        private int _slopeCellZ;
        private bool _slopeCellValid;
        private bool _slopePasses;

        /// <summary>Радиус тела, используемый в проверках.</summary>
        public float Radius => bodyRadius;
        /// <summary>Высота тела.</summary>
        public float Height => bodyHeight;
        /// <summary>Мировой Y ступней с учётом прыжка: от него считается порог шага и верх тела.</summary>
        private float FeetY => _groundY + _verticalOffset;

        /// <summary>
        /// Подъём, разрешённый шагом. В прыжке ступеней нет: тело уже оторвано от земли,
        /// иначе «шаг» добавлял бы к высоте прыжка ещё 0.6 м и позволял взбираться на стены.
        /// </summary>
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
        /// Горизонтальный шаг подшагами. Возвращает фактически пройденное расстояние:
        /// если впереди препятствие, шаг обрезается, а не проталкивает сквозь него.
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

            // Если тело уже пересекает статику (спавн в дереве/постройке, чанк загрузился
            // поверх игрока), обычная проверка заморозила бы его навсегда: любой шаг
            // начинается из занятой точки. Пропускаем только те препятствия, внутри которых
            // тело стоит сейчас: остальные (деревья, камни, стены) продолжают блокировать.
            _startOverlaps.Clear();
            if (_obstacles != null)
            {
                float feet = FeetY;
                _obstacles.CollectOverlaps(start.x, start.z, bodyRadius,
                    feet + StepAllowance + StepEpsilon, feet + bodyHeight, _startOverlaps);
            }

            while (remaining > 1e-4f && guard++ < 512)
            {
                float step = Mathf.Min(remaining, stepLimit);
                Vector3 candidate = position + currentDirection * step;

                if (Passable(candidate))
                {
                    position = candidate;
                    remaining -= step;
                    continue;
                }

                // Упёрлись: пробуем скользить по одной оси, чтобы не залипать на стволах.
                bool slid = false;
                if (Mathf.Abs(currentDirection.x) >= Mathf.Abs(currentDirection.z) && Mathf.Abs(currentDirection.x) > 1e-4f)
                {
                    float sign = Mathf.Sign(currentDirection.x);
                    Vector3 slide = position + new Vector3(sign * step, 0f, 0f);
                    if (Passable(slide))
                    {
                        position = slide;
                        currentDirection = new Vector3(sign, 0f, 0f);
                        slid = true;
                    }
                }

                if (!slid && Mathf.Abs(currentDirection.z) > 1e-4f)
                {
                    float sign = Mathf.Sign(currentDirection.z);
                    Vector3 slide = position + new Vector3(0f, 0f, sign * step);
                    if (Passable(slide))
                    {
                        position = slide;
                        currentDirection = new Vector3(0f, 0f, sign);
                        slid = true;
                    }
                }

                if (!slid) break;
                remaining -= step;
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

        /// <summary>Ставит объект в точку и сразу прижимает к рельефу; сбрасывает прыжок.</summary>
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

        /// <summary>Применяет вертикальное смещение немедленно: нужно тестам и телепорту.</summary>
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

            // Блокирует только то, что попадает в тело: подземное (верх ниже ступней)
            // и перекрытие над головой проход не запрещают.
            if (_obstacles != null &&
                _obstacles.Overlaps(position.x, position.z, bodyRadius, _startOverlaps,
                    feet + StepAllowance + StepEpsilon, feet + bodyHeight)) return false;

            if ((_heightField != null || _terrainSampler != null) && maxSlopeDegrees < 89.9f &&
                !SlopePasses(position.x, position.z) && !ColliderSupportPasses(position.x, position.z))
                return false;

            return true;
        }

        /// <summary>
        /// Есть ли под точкой проходимая поверхность (лестница, платформа): тогда крутизна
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

            // Верх статики в пределах шага — тоже пол: так надгробья и низкие плиты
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
            return false;
        }

        private void ResolveServices()
        {
            if (_servicesConfigured)
            {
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
