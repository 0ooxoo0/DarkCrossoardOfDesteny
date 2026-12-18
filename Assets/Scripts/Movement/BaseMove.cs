using DarkCrossroad.World;
using UnityEngine;
using System;
using System.Collections.Generic;

namespace DarkCrossroad.Movement
{
    /// <summary>
    /// Движение персонажа через Unity Rigidbody. Горизонталь задаётся скоростью тела
    /// в FixedUpdate, вертикаль — гравитацией Unity; опора определяется SphereCast'ом,
    /// ступени поднимаются коротким CapsuleCast'ом и подъёмом rb.position.
    ///
    /// Публичный API сохранён: Move/Teleport/VerticalOffset/IsGrounded/Velocity/
    /// MovementEnabled/Configure. VerticalOffset и ResampleGroundWhenIdle оставлены
    /// ради совместимости, но больше не двигают трансформ.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BaseMove : MonoBehaviour
    {
        [Header("Тело")]
        [Tooltip("Радиус тела для проверок опоры и ступеней, метры.")]
        [SerializeField, Min(0.05f)] private float bodyRadius = 0.4f;
        [Tooltip("Высота тела, метры.")]
        [SerializeField, Min(0.1f)] private float bodyHeight = 2f;
        [Tooltip("При старте взять радиус и высоту из CapsuleCollider, CharacterController или BoxCollider.")]
        [SerializeField] private bool fitBodyToCollider = true;
        [Tooltip("Масса Rigidbody. Игроку ~70 кг; существам хватает того же порядка.")]
        [SerializeField, Min(1f)] private float mass = 70f;
        [Tooltip("Назначать коллайдерам материал с нулевым трением: персонаж не липнет к стенам.")]
        [SerializeField] private bool useFrictionlessMaterial = true;

        [Header("Земля")]
        [Tooltip("Обрабатывать опору и прижимать тело к земле. Выключается для отладочных полётов.")]
        [SerializeField] private bool snapToGround = true;
        [Tooltip("Устарело: высоту теперь держит физика. Оставлено для совместимости с префабами.")]
        [SerializeField] private bool resampleGroundWhenIdle = false;
        [Tooltip("Максимальный проходимый склон. Круче — поверхность не считается опорой.")]
        [SerializeField, Range(1f, 89f)] private float maxSlopeDegrees = 45f;
        [Tooltip("Слои коллайдеров, по которым можно стоять/подниматься.")]
        [SerializeField] private LayerMask groundMask = ~0;
        [Tooltip("Насколько ниже ступней искать опору, метры.")]
        [SerializeField, Min(0.05f)] private float groundCheckDistance = 0.4f;
        [Tooltip("Сколько секунд после схода с края прыжок ещё разрешён.")]
        [SerializeField, Min(0f)] private float coyoteTime = 0.15f;
        [Tooltip("Скорость прижатия к земле, м/с. Не даёт капсуле отрываться на спусках.")]
        [SerializeField, Min(0f)] private float groundStickSpeed = 2f;
        [Tooltip("Торможение в воздухе без ввода, м/с².")]
        [SerializeField, Min(0f)] private float brakeAcceleration = 40f;
        [Tooltip("Предел горизонтальной скорости, м/с. Защита от туннелирования.")]
        [SerializeField, Min(1f)] private float maxSpeed = 30f;

        [Header("Ступени")]
        [Tooltip("Устарело: длина старого swept-шага. Оставлено для совместимости.")]
        [SerializeField, Min(0.05f)] private float sweepStep = 0.25f;
        [Tooltip("Максимальная высота уступа, на который тело поднимается без прыжка, метры.")]
        [SerializeField, Min(0.05f)] private float stepUpHeight = 0.6f;
        [Tooltip("Скорость подъёма на уступ, м/с.")]
        [SerializeField, Min(0.1f)] private float stepRiseSpeed = 8f;
        [SerializeField] private bool enableStepUp = true;

        [Header("Дальние существа")]
        [Tooltip("Дальние не-игровые тела переводятся в kinematic и держатся на HeightField: дешевле физики.")]
        [SerializeField] private bool kinematicWhenFar = true;
        [Tooltip("Дистанция до игрока, после которой существо становится kinematic, метры.")]
        [SerializeField, Min(1f)] private float farKinematicDistance = 28f;

        [Header("Процедурная земля")]
        [Tooltip("Строить коллайдеры рельефа из HeightField вокруг тела. Нужно игроку: у чанков мира нет коллайдеров.")]
        [SerializeField] private bool useProceduralGround = false;
        [Tooltip("Сторона тайла коллайдера рельефа, метры. 8 м при шаге 1 м совпадает с визуальным мешем.")]
        [SerializeField, Min(4f)] private float groundTileSize = 8f;
        [Tooltip("Радиус сетки тайлов вокруг тела, в тайлах. 4 = покрытие 72×72 м.")]
        [SerializeField, Range(1, 8)] private int groundTileRadius = 4;
        [Tooltip("Сколько тайлов рельефа строить за FixedUpdate.")]
        [SerializeField, Min(1)] private int groundTilesPerFrame = 4;

        /// <summary>Запас на погрешность при сравнении верха препятствия с порогом шага.</summary>
        private const float StepEpsilon = 0.01f;

        /// <summary>Предел уклона для точных мешей активностей POI. Их геометрия рукотворная
        /// (скалы, насыпи, лестницы), и на 45–70° всё ещё должна быть опорой.</summary>
        private const float ActivitySlopeLimit = 75f;

        // Кэш результатов запросов, чтобы FixedUpdate не аллоцировал.
        private readonly Collider[] _overlaps = new Collider[16];
        private readonly RaycastHit[] _groundHits = new RaycastHit[16];

        private int _cameraOccluderLayer = -2;

        private HeightField _heightField;
        private ITerrainSampler _terrainSampler;
        private Terrain _terrain;
        private bool _servicesConfigured;
        private StaticObstacleMap _obstacles;

        private Rigidbody _rb;
        private Collider[] _selfColliders;
        private float _bottomOffset;

        private bool _initialized;
        private bool _isPlayer;
        private bool _isAnimal;

        private Vector3 _desiredDirection;
        private float _desiredSpeed;
        private int _requestFrame = -10000;
        private bool _hasRequest;

        private bool _grounded;
        private float _lastGroundedTime = -1000f;
        private Vector3 _groundNormal = Vector3.up;
        private float _groundDistance = float.MaxValue;
        private float _ignoreGroundUntil;
        private bool _jumpInProgress;
        private float _idleTime;

        private float _stepTargetY = float.NaN;
        private float _stepDeadline;
        private float _nextStepProbeTime;
        private Vector3 _velocity;

        private bool _farKinematic;

        private static PhysicsMaterial _frictionlessMaterial;
        private static Transform _cachedPlayer;
        private static float _nextPlayerLookup;

        /// <summary>Радиус тела, используемый в проверках.</summary>
        public float Radius => bodyRadius;
        /// <summary>Высота тела.</summary>
        public float Height => bodyHeight;
        /// <summary>Rigidbody, которым управляет компонент. Может быть null до Initialize.</summary>
        public Rigidbody Body => _rb;
        /// <summary>Есть ли источник высоты: HeightField процедурного мира или Unity Terrain.</summary>
        public bool HasGroundSource
        {
            get
            {
                ResolveServices();
                return _heightField != null || _terrain != null || _terrainSampler != null;
            }
        }

        /// <summary>
        /// Стоит ли объект на опоре. Включает coyote time: сразу после схода с края
        /// прыжок ещё разрешён, хотя капсула уже в воздухе.
        /// </summary>
        public bool IsGrounded => _grounded ||
            (!_jumpInProgress && Time.time - _lastGroundedTime <= coyoteTime);

        /// <summary>Опора найдена физическим запросом именно сейчас (без coyote).</summary>
        public bool IsPhysicallyGrounded => _grounded;

        /// <summary>Последняя горизонтальная скорость, м/с. Для анимации и шагов.</summary>
        public Vector3 Velocity => _velocity;

        /// <summary>Вертикальная скорость Rigidbody, м/с. Для фаз прыжка.</summary>
        public float VerticalSpeed => _rb != null && !_rb.isKinematic ? _rb.linearVelocity.y : 0f;

        /// <summary>Внешний запрет движения (атака, каст, блок).</summary>
        public bool MovementEnabled { get; set; } = true;

        /// <summary>
        /// Устарело: высоту держит физика. Свойство оставлено, чтобы старые вызовы компилировались.
        /// </summary>
        public bool ResampleGroundWhenIdle
        {
            get => resampleGroundWhenIdle;
            set => resampleGroundWhenIdle = value;
        }

        /// <summary>
        /// Устарело: прыжок теперь задаёт вертикальную скорость Rigidbody. Значение хранится
        /// только для обратной совместимости и не двигает трансформ.
        /// </summary>
        public float VerticalOffset { get; set; }

        /// <summary>Строить процедурные коллайдеры рельефа вокруг этого тела.</summary>
        public bool UseProceduralGround
        {
            get => useProceduralGround;
            set
            {
                useProceduralGround = value;
                if (!value) TerrainGroundProxy.Release();
            }
        }

        /// <summary>Переводить дальние не-игровые тела в kinematic.</summary>
        public bool KinematicWhenFar
        {
            get => kinematicWhenFar;
            set => kinematicWhenFar = value;
        }

        private void Awake() => Initialize();
        private void OnEnable() => Initialize();

        private void OnDestroy()
        {
            if (useProceduralGround) TerrainGroundProxy.Release();
        }

        /// <summary>Идемпотентная настройка: коллайдер, Rigidbody, сервисы мира.</summary>
        public void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            if (fitBodyToCollider) FitFromCollider();
            _isPlayer = gameObject.CompareTag("Player");
            _isAnimal = GetComponent<AnimalAI>() != null;
            EnsureBody();

            _selfColliders = GetComponentsInChildren<Collider>(true);
            _bottomOffset = ResolveBottomOffset();

            if (_cameraOccluderLayer == -2) _cameraOccluderLayer = LayerMask.NameToLayer("CameraOccluder");

            // Второй держатель высоты (старый GroundWalker) каждый LateUpdate тянет
            // трансформ к HeightField и спорит с физикой. Высота принадлежит Rigidbody.
            GroundWalker legacyWalker = GetComponent<GroundWalker>();
            if (snapToGround && legacyWalker != null) legacyWalker.enabled = false;

            // CharacterController и Rigidbody на одном объекте дерутся за позу.
            CharacterController controller = GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;

            ResolveServices();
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

            _grounded = false;
            _lastGroundedTime = -1000f;
            _farKinematic = false;
        }

        /// <summary>
        /// Тестовый вход: подставляет произвольный сэмплер рельефа, не обязательно HeightField.
        /// </summary>
        internal void ConfigureTerrainForTests(ITerrainSampler terrain, StaticObstacleMap obstacles)
        {
            Initialize();
            _servicesConfigured = true;
            _terrainSampler = terrain;
            _heightField = terrain as HeightField;
            _terrain = null;
            _obstacles = obstacles;

            _grounded = false;
            _lastGroundedTime = -1000f;
            _farKinematic = false;
        }

        /// <summary>
        /// Задаёт горизонтальное движение на этот кадр. <paramref name="distance"/> —
        /// путь, который вызывающий прошёл бы за <c>Time.deltaTime</c>; компонент
        /// переводит его в целевую скорость Rigidbody и применяет в FixedUpdate.
        /// Возвращает фактический путь за последний физический шаг (для анимации).
        /// </summary>
        public float Move(Vector3 direction, float distance)
        {
            Initialize();

            if (!MovementEnabled || distance <= 0f)
            {
                ClearRequest();
                return 0f;
            }

            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f)
            {
                ClearRequest();
                return 0f;
            }

            direction.Normalize();

            float dt = Time.deltaTime > 1e-5f ? Time.deltaTime : 1f / 60f;
            _desiredDirection = direction;
            _desiredSpeed = Mathf.Min(distance / dt, maxSpeed);
            _requestFrame = Time.frameCount;
            _hasRequest = true;

            if (_rb == null || _farKinematic) return distance;
            if (_rb.IsSleeping()) _rb.WakeUp();

            // Фактическая скорость вдоль запрошенного направления: у стены она падает,
            // и анимация существ не изображает бег на месте.
            float projected = _rb.linearVelocity.x * direction.x + _rb.linearVelocity.z * direction.z;
            _idleTime = 0f;
            return Mathf.Clamp(projected * dt, 0f, distance);
        }

        /// <summary>
        /// Прыжок вертикальной скоростью. Возвращает false, если тело не на опоре
        /// (с учётом coyote time) или движение запрещено.
        /// </summary>
        public bool Jump(float height)
        {
            Initialize();
            if (_rb == null || _farKinematic) return false;
            if (!MovementEnabled || !snapToGround) return false;
            if (!IsGrounded || _jumpInProgress) return false;

            float h = Mathf.Max(0.05f, height);
            float speed = Mathf.Sqrt(2f * Mathf.Abs(Physics.gravity.y) * h);
            Vector3 v = _rb.linearVelocity;
            _rb.linearVelocity = new Vector3(v.x, speed, v.z);
            _rb.WakeUp();

            _jumpInProgress = true;
            _grounded = false;
            _lastGroundedTime = -1000f;
            _ignoreGroundUntil = Time.time + 0.12f;
            _stepTargetY = float.NaN;
            _idleTime = 0f;
            return true;
        }

        /// <summary>
        /// Поворачивает тело. Rigidbody с интерполяцией перезаписывает transform.rotation
        /// своей физической позой, поэтому разворот нужно задавать и физическому телу:
        /// иначе после остановки модель возвращается к старому углу.
        /// </summary>
        public void SetRotation(Quaternion rotation)
        {
            Initialize();
            if (_rb != null)
            {
                _rb.rotation = rotation;
                if (_rb.IsSleeping()) _rb.WakeUp();
            }

            transform.rotation = rotation;
        }

        /// <summary>Гасит горизонтальную скорость. Вертикаль (падение) не трогает.</summary>
        public void Halt()
        {
            Initialize();
            ClearRequest();
            if (_rb == null || _rb.isKinematic) return;

            Vector3 v = _rb.linearVelocity;
            _rb.linearVelocity = _grounded ? Vector3.zero : new Vector3(0f, v.y, 0f);
            if (_grounded) _rb.Sleep();
        }

        /// <summary>
        /// Ставит тело в точку (мировые координаты ступней) и сбрасывает прыжок.
        /// Позицию задаёт Rigidbody, а не transform: иначе физика вернёт старое место.
        /// </summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            Initialize();
            ClearRequest();

            _grounded = false;
            _lastGroundedTime = -1000f;
            _jumpInProgress = false;
            _stepTargetY = float.NaN;
            _idleTime = 0f;
            _farKinematic = false;

            Vector3 bodyPosition = position + Vector3.up * 0.02f - Vector3.up * _bottomOffset;

            if (_rb != null)
            {
                _rb.isKinematic = false;
                _rb.useGravity = true;
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.position = bodyPosition;
                _rb.rotation = rotation;
                // Телепорт не должен интерполироваться через полкарты: синхронизируем
                // и трансформ. Это разовый перенос, а не движение по кадрам.
                transform.SetPositionAndRotation(bodyPosition, rotation);
                _rb.WakeUp();
            }
            else
            {
                transform.SetPositionAndRotation(bodyPosition, rotation);
            }

            // Новая точка может быть далеко: процедурная земля под ней нужна сразу,
            // иначе первый физический шаг начнётся в пустоте.
            if (useProceduralGround)
            {
                ResolveServices();
                if (_terrainSampler != null)
                {
                    TerrainGroundProxy.EnsureAround(position, _terrainSampler,
                        groundTileSize, groundTileRadius);
                }
            }

            // Телепорт/респавн может перенести игрока через полкарты: LOD
            // должен включить коллайдеры новой активности в этом же кадре.
            PoiColliderLod.RefreshAll();
        }

        /// <summary>Устарело: вертикалью управляет физика. Оставлено для совместимости.</summary>
        public void ApplyVerticalNow()
        {
            Initialize();
            ProbeGround();
        }

        /// <summary>Тестовый вход в LateUpdate. Теперь LateUpdate ничего не делает.</summary>
        internal void TickLateUpdateForTests()
        {
        }

        private void FixedUpdate()
        {
            FixedUpdateCore(Time.fixedDeltaTime);
        }

        /// <summary>Прогон физического шага без ожидания FixedUpdate: нужен EditMode-тестам.</summary>
        internal void FixedUpdateForTests(float deltaTime)
        {
            FixedUpdateCore(deltaTime);
        }

        /// <summary>Опора, найденная последним запросом. Для EditMode-тестов.</summary>
        internal bool ProbeGroundForTests()
        {
            ProbeGround();
            return _grounded;
        }

        /// <summary>Цель подъёма на ступень, NaN если подъёма нет. Для EditMode-тестов.</summary>
        internal float StepTargetYForTests => _stepTargetY;

        /// <summary>Нормаль последней опоры. Для EditMode-тестов.</summary>
        internal Vector3 GroundNormalForTests => _groundNormal;

        private void FixedUpdateCore(float dt)
        {
            if (!_initialized) Initialize();
            if (_rb == null) return;

            UpdateFarMode();
            if (_farKinematic)
            {
                ApplyKinematicStep(dt);
                return;
            }

            if (useProceduralGround)
            {
                ResolveServices();
                if (_terrainSampler != null)
                {
                    TerrainGroundProxy.Tick(transform.position, _terrainSampler,
                        groundTileSize, groundTileRadius, groundTilesPerFrame);
                }
            }

            // Сразу после прыжка капсула ещё касается земли: опору не читаем,
            // иначе вертикальная скорость прыжка была бы обнулена.
            if (Time.time < _ignoreGroundUntil)
            {
                _grounded = false;
            }
            else
            {
                ProbeGround();
            }

            if (_grounded)
            {
                _lastGroundedTime = Time.time;
                _jumpInProgress = false;
            }

            bool request = _hasRequest && MovementEnabled && Time.frameCount - _requestFrame <= 1;
            Vector3 desired = request ? _desiredDirection * _desiredSpeed : Vector3.zero;

            // Опора «под ногами» и реальное касание — разные вещи: в пределах
            // groundCheckDistance тело ещё считается стоящим для прыжка, но если
            // до поверхности далеко, вертикаль обязана падать, а не зависать.
            bool contact = _grounded && _groundDistance <= 0.08f;

            // Ступень проверяем раньше стены: вертикальная грань уступа иначе
            // обнулила бы движение, и тело не поднялось бы на него.
            if (contact && enableStepUp && desired.sqrMagnitude > 0.01f)
                TryStepUp(desired.normalized, dt);
            else
                _stepTargetY = float.NaN;

            if (desired.sqrMagnitude > 0.0001f && float.IsNaN(_stepTargetY))
                ProjectAgainstSteepWall(ref desired);

            ApplyStepRise(dt);

            Vector3 velocity = _rb.linearVelocity;

            if (contact)
            {
                // На склоне движение идёт вдоль плоскости опоры: это даёт подъём/спуск
                // без ручной правки Y и без отрыва капсулы от земли.
                Vector3 alongSlope = Vector3.ProjectOnPlane(desired, _groundNormal);
                if (alongSlope.y < -3f) alongSlope.y = -3f;

                if (request || desired.sqrMagnitude > 0.0001f)
                {
                    _idleTime = 0f;
                    velocity = alongSlope;
                }
                else
                {
                    // Стоим: гасим остаток и быстро засыпаем. Сон удерживает тело
                    // на склоне, где трение материала равно нулю. Пока тело не спит,
                    // компенсируем тангенциальную гравитацию, иначе оно сползает.
                    if (!_rb.IsSleeping())
                    {
                        Vector3 gravityTangent = Vector3.ProjectOnPlane(Physics.gravity, _groundNormal);
                        if (gravityTangent.sqrMagnitude > 1e-6f)
                            _rb.AddForce(-gravityTangent, ForceMode.Acceleration);
                    }

                    velocity = new Vector3(0f, -Mathf.Min(groundStickSpeed, 1f), 0f);
                    _idleTime += dt;
                    if (_idleTime > 0.08f)
                    {
                        _rb.linearVelocity = Vector3.zero;
                        _rb.Sleep();
                        _velocity = Vector3.zero;
                        return;
                    }
                }
            }
            else
            {
                // В воздухе горизонталь управляемая, вертикаль — гравитация Unity.
                Vector3 horizontal = new Vector3(desired.x, 0f, desired.z);
                if (!request)
                    horizontal = Vector3.MoveTowards(
                        new Vector3(velocity.x, 0f, velocity.z), Vector3.zero, brakeAcceleration * dt);

                velocity.x = horizontal.x;
                velocity.z = horizontal.z;
                _idleTime = 0f;
            }

            velocity.x = Mathf.Clamp(velocity.x, -maxSpeed, maxSpeed);
            velocity.z = Mathf.Clamp(velocity.z, -maxSpeed, maxSpeed);

            _rb.linearVelocity = velocity;
            _velocity = new Vector3(velocity.x, 0f, velocity.z);
        }

        private void ClearRequest()
        {
            _hasRequest = false;
            _desiredSpeed = 0f;
            _desiredDirection = Vector3.zero;
        }

        /// <summary>
        /// Ищет опору SphereCast'ом сверху вниз. Старт высоко над ступнями, поэтому
        /// капсула не перекрывает склон в начале броска: на 30–75° вырожденная нормаль
        /// больше не возвращается, а дистанция до поверхности остаётся честной.
        /// </summary>
        private void ProbeGround()
        {
            _grounded = false;
            _groundNormal = Vector3.up;
            _groundDistance = float.MaxValue;

            if (!snapToGround || _rb == null || _rb.isKinematic) return;

            float feetY = _rb.position.y + _bottomOffset;
            float clearance = 1.5f;
            float radius = Mathf.Max(0.05f, bodyRadius * 0.9f);
            Vector3 origin = new Vector3(_rb.position.x, feetY + clearance, _rb.position.z);
            float castDistance = clearance + groundCheckDistance + 0.25f;

            int hitCount = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, _groundHits,
                castDistance, groundMask, QueryTriggerInteraction.Ignore);

            float bestDistance = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _groundHits[i];
                Collider collider = hit.collider;
                if (collider == null) continue;
                if (IsSelfCollider(collider)) continue;
                if (IsCreatureCollider(collider)) continue;
                if (IsIgnoredGroundCollider(collider)) continue;
                if (hit.normal.y < 0.1f) continue;

                // Расстояние по вертикали от ступней до поверхности: у SphereCast
                // нижняя точка сферы стартует на (clearance - radius) выше ступней.
                float belowFeet = hit.distance - (clearance - radius);
                if (belowFeet < -0.1f) continue; // поверхность выше ступней: не опора
                if (belowFeet > groundCheckDistance + 0.1f) continue;

                float slope = Vector3.Angle(hit.normal, Vector3.up);
                float slopeLimit = IsActivityCollider(collider) ? ActivitySlopeLimit : maxSlopeDegrees;
                if (slope > slopeLimit + 0.5f) continue;

                if (belowFeet < bestDistance)
                {
                    bestDistance = belowFeet;
                    _groundNormal = hit.normal;
                }
            }

            if (bestDistance == float.MaxValue) return;
            _grounded = true;
            _groundDistance = Mathf.Max(0f, bestDistance);
        }

        /// <summary>
        /// Не даёт вскарабкаться на стену/слишком крутой склон: гасит составляющую
        /// скорости, направленную в поверхность. Скольжение вдоль стены остаётся.
        /// </summary>
        private void ProjectAgainstSteepWall(ref Vector3 desired)
        {
            Vector3 direction = desired.normalized;
            float radius = Mathf.Max(0.05f, bodyRadius * 0.9f);
            Vector3 origin = _rb.position + Vector3.up * (groundCheckDistance + radius * 0.5f);
            float castDistance = bodyRadius + sweepStep + 0.1f;

            int count = Physics.SphereCastNonAlloc(origin, radius, direction, _groundHits,
                castDistance, groundMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _groundHits[i];
                Collider collider = hit.collider;
                if (collider == null) continue;
                if (IsSelfCollider(collider)) continue;
                if (IsCreatureCollider(collider)) continue;
                if (IsIgnoredGroundCollider(collider)) continue;
                if (hit.normal.sqrMagnitude < 1e-6f) continue;

                float slope = Vector3.Angle(hit.normal, Vector3.up);
                float limit = IsActivityCollider(collider) ? ActivitySlopeLimit : maxSlopeDegrees;
                if (slope <= limit + 0.5f) continue;

                // Низкий уступ — не стена: его верхняя грань горизонтальна и лежит
                // в пределах stepUpHeight. Пропускаем, чтобы step-up успел поднять тело.
                if (IsSteppableTop(hit, direction)) continue;

                // Гасим только горизонтальную составляющую «в поверхность»:
                // для стены это вход в стену, для крутого склона — подъём в гору.
                // Скольжение вдоль стены и спуск при этом сохраняются.
                Vector3 intoSurface = new Vector3(-hit.normal.x, 0f, -hit.normal.z);
                if (intoSurface.sqrMagnitude < 1e-6f)
                {
                    desired = Vector3.zero;
                    return;
                }

                intoSurface.Normalize();
                float into = Vector3.Dot(desired, intoSurface);
                if (into > 0f) desired -= intoSurface * into;
                if (desired.sqrMagnitude < 1e-6f) desired = Vector3.zero;
                return;
            }
        }

        /// <summary>
        /// Верхняя грань препятствия — проходимый уступ? Луч сверху ищет площадку
        /// в пределах stepUpHeight, наклон которой не круче предела склона.
        /// </summary>
        private bool IsSteppableTop(RaycastHit wallHit, Vector3 direction)
        {
            float feetY = _rb.position.y + _bottomOffset;
            Vector3 topOrigin = new Vector3(wallHit.point.x, feetY + stepUpHeight + 0.35f, wallHit.point.z)
                + direction * 0.05f;

            if (!Physics.Raycast(topOrigin, Vector3.down, out RaycastHit topHit,
                    stepUpHeight + 0.6f, groundMask, QueryTriggerInteraction.Ignore))
                return false;

            if (IsSelfCollider(topHit.collider) || IsCreatureCollider(topHit.collider) ||
                IsIgnoredGroundCollider(topHit.collider))
                return false;

            float topSlope = Vector3.Angle(topHit.normal, Vector3.up);
            float slopeLimit = IsActivityCollider(topHit.collider) ? ActivitySlopeLimit : maxSlopeDegrees;
            if (topSlope > slopeLimit + 0.5f) return false;

            float rise = topHit.point.y - feetY;
            return rise > 0.03f && rise <= stepUpHeight + StepEpsilon;
        }

        /// <summary>
        /// Ищет низкий уступ впереди: короткий SphereCast у ступней, затем луч сверху
        /// вниз для высоты верхней грани. Поднимает только если над уступом есть место.
        /// </summary>
        private void TryStepUp(Vector3 direction, float dt)
        {
            if (Time.time < _nextStepProbeTime) return;
            if (!float.IsNaN(_stepTargetY)) return;

            float feetY = _rb.position.y + _bottomOffset;
            float probeRadius = Mathf.Clamp(bodyRadius * 0.45f, 0.08f, 0.22f);
            Vector3 origin = new Vector3(_rb.position.x, feetY + probeRadius + 0.04f, _rb.position.z);
            float castDistance = bodyRadius + probeRadius + 0.12f;

            // Ищем именно вертикальную грань уступа. На плавном склоне тот же
            // SphereCast у щиколотки первым попадает в наклонную поверхность
            // земли; если принять её за ступень, тело каждые 0.1 с подбрасывает
            // вверх, и камера дрожит при ходьбе по склону.
            int hitCount = Physics.SphereCastNonAlloc(origin, probeRadius, direction, _groundHits,
                castDistance, groundMask, QueryTriggerInteraction.Ignore);

            RaycastHit forwardHit = default;
            bool hasFaceHit = false;
            float nearestFaceDistance = float.MaxValue;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _groundHits[i];
                if (hit.collider == null) continue;
                if (hit.distance <= 0.0001f) continue;
                if (IsSelfCollider(hit.collider) || IsCreatureCollider(hit.collider) ||
                    IsIgnoredGroundCollider(hit.collider))
                    continue;

                float faceSlope = Vector3.Angle(hit.normal, Vector3.up);
                float faceLimit = IsActivityCollider(hit.collider) ? ActivitySlopeLimit : maxSlopeDegrees;
                if (faceSlope <= faceLimit + 0.5f) continue; // плавный склон/земля, не ступень

                if (hit.distance < nearestFaceDistance)
                {
                    nearestFaceDistance = hit.distance;
                    forwardHit = hit;
                    hasFaceHit = true;
                }
            }

            if (!hasFaceHit) return;

            // Верхняя грань может быть чуть дальше точки контакта: луч из точки
            // над препятствием ищет именно горизонтальную площадку.
            Vector3 topOrigin = new Vector3(forwardHit.point.x, feetY + stepUpHeight + 0.35f, forwardHit.point.z)
                + direction * (probeRadius * 0.5f);
            if (!Physics.Raycast(topOrigin, Vector3.down, out RaycastHit topHit,
                    stepUpHeight + 0.6f, groundMask, QueryTriggerInteraction.Ignore))
                return;

            if (IsSelfCollider(topHit.collider) || IsCreatureCollider(topHit.collider) ||
                IsIgnoredGroundCollider(topHit.collider))
                return;

            float topSlope = Vector3.Angle(topHit.normal, Vector3.up);
            float slopeLimit = IsActivityCollider(topHit.collider) ? ActivitySlopeLimit : maxSlopeDegrees;
            if (topSlope > slopeLimit + 0.5f) return;

            float rise = topHit.point.y - feetY;
            if (rise <= 0.03f || rise > stepUpHeight + StepEpsilon) return;

            // Место над уступом должно быть свободно, иначе подъём вдавит капсулу в стену.
            Vector3 raisedBody = _rb.position + Vector3.up * (rise + 0.03f);
            GetBodyCapsule(raisedBody, out Vector3 bottom, out Vector3 top);
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, bodyRadius * 0.95f,
                _overlaps, groundMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _overlaps[i];
                if (collider == null) continue;
                if (IsSelfCollider(collider)) continue;
                if (IsCreatureCollider(collider)) continue;
                if (collider == topHit.collider || collider == forwardHit.collider) continue;
                return;
            }

            _stepTargetY = _rb.position.y + rise + 0.03f;
            _stepDeadline = Time.time + 0.4f;
        }

        private void ApplyStepRise(float dt)
        {
            if (float.IsNaN(_stepTargetY)) return;

            if (Time.time > _stepDeadline)
            {
                _stepTargetY = float.NaN;
                _nextStepProbeTime = Time.time + 0.1f;
                return;
            }

            Vector3 position = _rb.position;
            if (position.y >= _stepTargetY - 0.005f)
            {
                _stepTargetY = float.NaN;
                _nextStepProbeTime = Time.time + 0.1f;
                return;
            }

            float newY = Mathf.MoveTowards(position.y, _stepTargetY, stepRiseSpeed * dt);
            // Подъём на уступ: переносим тело Rigidbody в свободное место над ступенью.
            // MovePosition на dynamic-теле Unity применяет не на каждом шаге, поэтому
            // используем позицию тела; transform.position не трогаем.
            _rb.position = new Vector3(position.x, newY, position.z);

            Vector3 velocity = _rb.linearVelocity;
            if (velocity.y < 0f)
            {
                velocity.y = 0f;
                _rb.linearVelocity = velocity;
            }
        }

        private void GetBodyCapsule(Vector3 bodyPosition, out Vector3 bottom, out Vector3 top)
        {
            float feet = bodyPosition.y + _bottomOffset;
            float lowest = feet + bodyRadius + 0.02f;
            float highest = feet + bodyHeight;
            float bottomCenter = lowest;
            float topCenter = Mathf.Max(bottomCenter, highest - bodyRadius);
            bottom = new Vector3(bodyPosition.x, bottomCenter, bodyPosition.z);
            top = new Vector3(bodyPosition.x, topCenter, bodyPosition.z);
        }

        private void UpdateFarMode()
        {
            // Животные без коллайдера всегда идут kinematic-путём по рельефу:
            // динамика без опоры уронила бы их под землю.
            if (_isAnimal)
            {
                if (!_farKinematic && snapToGround) SetFarKinematic(true);
                return;
            }

            if (!kinematicWhenFar || _isPlayer)
            {
                if (_farKinematic) SetFarKinematic(false);
                return;
            }

            Transform player = ResolvePlayer();
            if (player == null)
            {
                if (_farKinematic) SetFarKinematic(false);
                return;
            }

            float sqrDistance = (player.position - transform.position).sqrMagnitude;
            float enter = farKinematicDistance * farKinematicDistance;
            float exit = (farKinematicDistance - 4f) * (farKinematicDistance - 4f);

            if (!_farKinematic && sqrDistance > enter) SetFarKinematic(true);
            else if (_farKinematic && sqrDistance < exit) SetFarKinematic(false);
        }

        private void SetFarKinematic(bool far)
        {
            if (_rb == null || _farKinematic == far) return;
            _farKinematic = far;

            if (far)
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.isKinematic = true;
                _rb.useGravity = false;
                _grounded = true;
                _lastGroundedTime = Time.time;
                _jumpInProgress = false;
                _stepTargetY = float.NaN;
                return;
            }

            _rb.isKinematic = false;
            _rb.useGravity = true;
            SnapToPhysicsGround();
            _grounded = false;
            _lastGroundedTime = -1000f;
            _rb.WakeUp();
        }

        /// <summary>
        /// После выхода из far-kinematic тело стояло на HeightField, который может быть
        /// выше реального коллайдера (скала/крипта). Находим физическую опору и ставим
        /// тело на неё, иначе оно «телепортируется высоко и падает».
        /// </summary>
        private void SnapToPhysicsGround()
        {
            Vector3 position = _rb.position;
            float feet = position.y + _bottomOffset;
            Vector3 origin = new Vector3(position.x, feet + 2f, position.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _groundHits, 20f,
                groundMask, QueryTriggerInteraction.Ignore);

            float best = float.NaN;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _groundHits[i];
                Collider collider = hit.collider;
                if (collider == null) continue;
                if (IsSelfCollider(collider)) continue;
                if (IsCreatureCollider(collider)) continue;
                if (IsIgnoredGroundCollider(collider)) continue;
                if (Vector3.Angle(hit.normal, Vector3.up) > maxSlopeDegrees + 0.5f) continue;
                if (float.IsNaN(best) || hit.point.y > best) best = hit.point.y;
            }

            if (float.IsNaN(best)) return;
            float targetY = best - _bottomOffset + 0.02f;
            if (Mathf.Abs(targetY - position.y) > 0.02f)
                _rb.position = new Vector3(position.x, targetY, position.z);
        }

        /// <summary>Дальние существа: kinematic-перемещение с опорой на HeightField.</summary>
        private void ApplyKinematicStep(float dt)
        {
            bool request = _hasRequest && MovementEnabled && Time.frameCount - _requestFrame <= 1;
            Vector3 delta = request
                ? _desiredDirection * Mathf.Min(_desiredSpeed * dt, maxSpeed * dt)
                : Vector3.zero;

            Vector3 position = _rb.position + delta;

            if (snapToGround)
            {
                float y = SampleGroundHeight(position.x, position.z, out bool found);
                if (found) position.y = y + 0.02f - _bottomOffset;
            }

            _rb.MovePosition(position);
            _velocity = dt > 1e-5f ? delta / dt : Vector3.zero;
            _grounded = true;
            _lastGroundedTime = Time.time;
        }

        private static Transform ResolvePlayer()
        {
            if (_cachedPlayer != null) return _cachedPlayer;
            if (Time.unscaledTime < _nextPlayerLookup) return null;

            _nextPlayerLookup = Time.unscaledTime + 1f;
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null) _cachedPlayer = player.transform;
            return _cachedPlayer;
        }

        private float SampleGroundHeight(float x, float z, out bool found)
        {
            ResolveServices();

            if (_heightField != null)
            {
                found = true;
                return _heightField.SampleHeight(x, z);
            }

            if (_terrainSampler != null)
            {
                found = true;
                return _terrainSampler.SampleHeight(x, z);
            }

            if (_terrain != null)
            {
                found = true;
                return _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y;
            }

            found = false;
            return transform.position.y;
        }

        private void EnsureBody()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();

            _rb.mass = Mathf.Max(1f, mass);
            _rb.linearDamping = 0f;
            _rb.angularDamping = 0.05f;
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.maxDepenetrationVelocity = 5f;
            _rb.maxLinearVelocity = Mathf.Max(10f, maxSpeed * 1.5f);
            _rb.sleepThreshold = 0.01f;

            if (_isAnimal)
            {
                // У животных нет коллайдера: динамическое тело без опоры провалилось бы
                // сквозь рельеф. Ведём их kinematic-шагом по HeightField, как дальних существ.
                _rb.isKinematic = true;
                _rb.useGravity = false;
                _rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                _farKinematic = true;
                _grounded = true;
                _lastGroundedTime = Time.time;
            }
            else
            {
                _rb.useGravity = true;
                _rb.isKinematic = false;
                _rb.collisionDetectionMode = _isPlayer
                    ? CollisionDetectionMode.ContinuousDynamic
                    : CollisionDetectionMode.ContinuousSpeculative;
            }

            Collider[] colliders = GetComponentsInChildren<Collider>(true);
            bool hasSolid = false;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null || collider.isTrigger) continue;
                if (!collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                hasSolid = true;
                break;
            }

            // Животным коллайдер не нужен: они не должны быть твёрдым телом
            // и блокировать игрока/камеру. Игроку и прочим юнитам без коллайдера
            // капсула добавляется как раньше.
            if (!hasSolid && !_isAnimal)
            {
                CapsuleCollider created = gameObject.AddComponent<CapsuleCollider>();
                created.direction = 1;
                created.radius = bodyRadius;
                created.height = Mathf.Max(bodyHeight, bodyRadius * 2f);
                created.center = new Vector3(0f, created.height * 0.5f, 0f);
            }

            if (!useFrictionlessMaterial) return;

            PhysicsMaterial material = FrictionlessMaterial;
            colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider collider = colliders[i];
                if (collider == null || collider.isTrigger) continue;
                collider.sharedMaterial = material;
            }
        }

        private static PhysicsMaterial FrictionlessMaterial
        {
            get
            {
                if (_frictionlessMaterial != null) return _frictionlessMaterial;

                _frictionlessMaterial = new PhysicsMaterial("BaseMoveFrictionless")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                    hideFlags = HideFlags.HideAndDontSave
                };
                return _frictionlessMaterial;
            }
        }

        private float ResolveBottomOffset()
        {
            CapsuleCollider capsule = GetComponent<CapsuleCollider>();
            if (capsule != null && !capsule.isTrigger)
                return (capsule.center.y - capsule.height * 0.5f) * transform.lossyScale.y;

            BoxCollider box = GetComponent<BoxCollider>();
            if (box != null && !box.isTrigger)
                return (box.center.y - box.size.y * 0.5f) * transform.lossyScale.y;

            return 0f;
        }

        private bool IsSelfCollider(Collider collider)
        {
            if (collider == null) return false;
            if (_selfColliders == null) return false;
            for (int i = 0; i < _selfColliders.Length; i++)
            {
                if (_selfColliders[i] == collider) return true;
            }

            return false;
        }

        /// <summary>
        /// Животные — динамические существа, а не статика: на них нельзя стоять.
        /// Проверяем компонент, а не слой: слой CameraOccluder общий с декором.
        /// </summary>
        private bool IsCreatureCollider(Collider collider)
        {
            if (collider == null) return false;
            if (collider.GetComponentInParent<BaseMove>() != null) return true;
            return collider.GetComponentInParent<AnimalAI>() != null;
        }

        private bool IsActivityCollider(Collider collider)
        {
            return collider != null && collider.GetComponentInParent<PoiActivitySurface>() != null;
        }

        private bool IsIgnoredGroundCollider(Collider collider)
        {
            if (collider == null) return true;

            int layer = collider.gameObject.layer;

            // Слой CameraOccluder общий с деревьями и декором, поэтому по умолчанию
            // он не опора. Исключение — точные коллайдеры активностей POI.
            if (layer == _cameraOccluderLayer && !IsActivityCollider(collider)) return true;

            string name = LayerMask.LayerToName(layer);
            if (name == "Player" || name == "Enemy") return true;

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
                if (_heightField == null && _terrain == null) _terrain = Terrain.activeTerrain;
            }

            if (_obstacles == null) _obstacles = StaticObstacleMap.Shared;
            if (_heightField != null) _terrainSampler = _heightField;
        }

        private void FitFromCollider()
        {
            Vector3 scale = transform.lossyScale;
            float horizontal = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float vertical = Mathf.Abs(scale.y);

            CapsuleCollider capsule = GetComponent<CapsuleCollider>();
            if (capsule != null && !capsule.isTrigger)
            {
                bodyRadius = Mathf.Max(0.05f, capsule.radius * horizontal);
                bodyHeight = Mathf.Max(0.1f, capsule.height * vertical);
                return;
            }

            CharacterController controller = GetComponent<CharacterController>();
            if (controller != null && !controller.isTrigger)
            {
                bodyRadius = Mathf.Max(0.05f, controller.radius * horizontal);
                bodyHeight = Mathf.Max(0.1f, controller.height * vertical);
                return;
            }

            BoxCollider box = GetComponent<BoxCollider>();
            if (box != null && !box.isTrigger)
            {
                bodyRadius = Mathf.Max(0.05f, Mathf.Max(box.size.x, box.size.z) * 0.5f * horizontal);
                bodyHeight = Mathf.Max(0.1f, box.size.y * vertical);
            }
        }

        /// <summary>
        /// Коллайдеры рельефа вокруг игрока. У чанков процедурного мира нет коллайдеров
        /// (ChunkPool создаёт только меш), поэтому динамическому Rigidbody нужна опора.
        /// Тайлы 8×8 м с шагом 1 м повторяют визуальный меш чанка и не пересчитываются
        /// при движении: они мировые, сетка только достраивает недостающие.
        /// </summary>
        private static class TerrainGroundProxy
        {
            private const int Subdivisions = 8;
            private const int VerticesPerSide = Subdivisions + 1;

            private static readonly Dictionary<Vector2Int, GameObject> Tiles =
                new Dictionary<Vector2Int, GameObject>();
            private static readonly List<Vector2Int> Stale = new List<Vector2Int>(64);
            private static readonly int[] Indices = BuildIndices();

            private static GameObject _root;
            private static ITerrainSampler _sampler;
            private static float _tileSize = 8f;
            private static int _radius;
            private static int _centerX;
            private static int _centerZ;
            private static bool _hasCenter;
            private static bool _initialBuild;

            /// <summary>Достраивает сетку с бюджетом на кадр.</summary>
            public static void Tick(Vector3 focus, ITerrainSampler sampler, float tileSize, int radius, int budget)
            {
                if (sampler == null) return;
                if (!EnsureRoot(sampler, tileSize))
                {
                    Release();
                    return;
                }

                _radius = Mathf.Max(1, radius);
                int centerX = Mathf.FloorToInt(focus.x / _tileSize);
                int centerZ = Mathf.FloorToInt(focus.z / _tileSize);

                if (!_hasCenter || centerX != _centerX || centerZ != _centerZ)
                {
                    _centerX = centerX;
                    _centerZ = centerZ;
                    _hasCenter = true;
                    RemoveStale(_radius + 1);
                }

                if (_initialBuild)
                {
                    _initialBuild = false;
                    BuildRing(1);
                }

                BuildMissing(_radius, Mathf.Max(0, budget));
            }

            /// <summary>Строит 3×3 тайла под точкой немедленно: нужно телепорту и первому кадру.</summary>
            public static void EnsureAround(Vector3 focus, ITerrainSampler sampler, float tileSize, int radius)
            {
                if (sampler == null) return;
                if (!EnsureRoot(sampler, tileSize))
                {
                    Release();
                    return;
                }

                _radius = Mathf.Max(1, radius);
                _centerX = Mathf.FloorToInt(focus.x / _tileSize);
                _centerZ = Mathf.FloorToInt(focus.z / _tileSize);
                _hasCenter = true;
                _initialBuild = false;
                RemoveStale(_radius + 1);
                BuildRing(1);
            }

            public static void Release()
            {
                foreach (GameObject tile in Tiles.Values)
                {
                    if (tile == null) continue;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(tile);
                    else UnityEngine.Object.DestroyImmediate(tile);
                }

                Tiles.Clear();
                if (_root != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
                    else UnityEngine.Object.DestroyImmediate(_root);
                }

                _root = null;
                _sampler = null;
                _hasCenter = false;
                _initialBuild = false;
            }

            private static bool EnsureRoot(ITerrainSampler sampler, float tileSize)
            {
                if (_root != null && _sampler == sampler && Mathf.Approximately(_tileSize, tileSize))
                    return true;

                if (_root != null)
                {
                    Release();
                }
                else
                {
                    // Сцена выгрузилась вместе с корнем: старые ссылки на тайлы мертвы.
                    Tiles.Clear();
                    Stale.Clear();
                }

                _sampler = sampler;
                _tileSize = Mathf.Max(1f, tileSize);
                _root = new GameObject("BaseMoveTerrainColliders");
                _root.hideFlags = HideFlags.DontSave;
                _root.layer = 0;
                _hasCenter = false;
                _initialBuild = true;
                return true;
            }

            private static void BuildRing(int ring)
            {
                for (int z = -ring; z <= ring; z++)
                {
                    for (int x = -ring; x <= ring; x++)
                        BuildTile(_centerX + x, _centerZ + z);
                }
            }

            private static void BuildMissing(int radius, int budget)
            {
                int built = 0;
                for (int ring = 0; ring <= radius && built < budget; ring++)
                {
                    for (int z = -ring; z <= ring && built < budget; z++)
                    {
                        for (int x = -ring; x <= ring && built < budget; x++)
                        {
                            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != ring) continue;
                            Vector2Int key = new Vector2Int(_centerX + x, _centerZ + z);
                            if (Tiles.ContainsKey(key)) continue;
                            BuildTile(key.x, key.y);
                            built++;
                        }
                    }
                }
            }

            private static void RemoveStale(int keepRadius)
            {
                Stale.Clear();
                foreach (Vector2Int key in Tiles.Keys)
                {
                    if (Mathf.Abs(key.x - _centerX) > keepRadius ||
                        Mathf.Abs(key.y - _centerZ) > keepRadius)
                        Stale.Add(key);
                }

                for (int i = 0; i < Stale.Count; i++)
                {
                    Vector2Int key = Stale[i];
                    if (!Tiles.TryGetValue(key, out GameObject tile)) continue;
                    if (tile != null)
                    {
                        if (Application.isPlaying) UnityEngine.Object.Destroy(tile);
                        else UnityEngine.Object.DestroyImmediate(tile);
                    }

                    Tiles.Remove(key);
                }

                Stale.Clear();
            }

            private static void BuildTile(int tileX, int tileZ)
            {
                Vector2Int key = new Vector2Int(tileX, tileZ);
                if (Tiles.ContainsKey(key)) return;

                float step = _tileSize / Subdivisions;
                float originX = tileX * _tileSize;
                float originZ = tileZ * _tileSize;

                Vector3[] vertices = new Vector3[VerticesPerSide * VerticesPerSide];
                float minY = float.MaxValue;
                float maxY = float.MinValue;

                for (int z = 0; z < VerticesPerSide; z++)
                {
                    for (int x = 0; x < VerticesPerSide; x++)
                    {
                        float wx = originX + x * step;
                        float wz = originZ + z * step;
                        float wy = _sampler.SampleHeight(wx, wz);
                        if (wy < minY) minY = wy;
                        if (wy > maxY) maxY = wy;
                        vertices[z * VerticesPerSide + x] = new Vector3(wx, wy, wz);
                    }
                }

                Mesh mesh = new Mesh
                {
                    name = "BaseMoveGround_" + tileX + "_" + tileZ,
                    hideFlags = HideFlags.DontSave
                };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(Indices, 0, true);

                float padding = 1f;
                mesh.bounds = new Bounds(
                    new Vector3(originX + _tileSize * 0.5f, (minY + maxY) * 0.5f, originZ + _tileSize * 0.5f),
                    new Vector3(_tileSize + padding, maxY - minY + padding, _tileSize + padding));

                GameObject tile = new GameObject("GroundTile_" + tileX + "_" + tileZ);
                tile.hideFlags = HideFlags.DontSave;
                tile.layer = 0;
                tile.transform.SetParent(_root.transform, false);

                MeshCollider collider = tile.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = false;

                Tiles.Add(key, tile);
            }

            private static int[] BuildIndices()
            {
                int[] indices = new int[Subdivisions * Subdivisions * 6];
                int cursor = 0;
                for (int z = 0; z < Subdivisions; z++)
                {
                    for (int x = 0; x < Subdivisions; x++)
                    {
                        int a = z * VerticesPerSide + x;
                        int b = (z + 1) * VerticesPerSide + x;
                        int c = z * VerticesPerSide + x + 1;
                        int d = (z + 1) * VerticesPerSide + x + 1;

                        indices[cursor++] = a;
                        indices[cursor++] = b;
                        indices[cursor++] = c;
                        indices[cursor++] = b;
                        indices[cursor++] = d;
                        indices[cursor++] = c;
                    }
                }

                return indices;
            }
        }
    }
}
