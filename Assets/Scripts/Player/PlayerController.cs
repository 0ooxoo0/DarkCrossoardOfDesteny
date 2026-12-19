using DarkCrossroad.Movement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Animator))]
public class PlayerController : MonoBehaviour, ICombatAnimationReceiver
{
    [Header("Movement")]
    [Tooltip("Скорость шага: неполный наклон стика (аналоговая магнитуда ввода).")]
    [SerializeField] private float walkSpeed = 1.5f;
    [Tooltip("Скорость бега: полный ввод без спринта.")]
    [SerializeField] private float runSpeed = 5f;
    [Tooltip("Скорость спринта (Shift или нажатие левого стика).")]
    [SerializeField] private float sprintSpeed = 7f;
    [Tooltip("Разгон, м/с²: как быстро герой набирает скорость с места.")]
    [SerializeField] private float acceleration = 14f;
    [Tooltip("Торможение, м/с²: гасит скорость после отпускания ввода без рывка.")]
    [SerializeField] private float deceleration = 18f;
    [SerializeField] private float rotationSpeed = 10f;

    [Header("Sprint")]
    [Tooltip("Клавиша спринта. Блок переехал на ПКМ, Shift свободен.")]
    [SerializeField] private Key sprintKey = Key.LeftShift;
    [SerializeField] private bool alsoGamepadSprint = true;

    [Header("Animation")]
    [SerializeField] private string speedParam = "Speed";
    [Tooltip("Скорость в осях героя для направленной локомоции. Параметры появляются в контроллере аниматора.")]
    [SerializeField] private string localVelocityXParam = "LocalVelX";
    [SerializeField] private string localVelocityZParam = "LocalVelZ";
    [Tooltip("Режим движения для аниматора: 0 — стоит, 1 — шаг, 2 — бег, 3 — спринт.")]
    [SerializeField] private string moveModeParam = "MoveMode";
    [SerializeField] private string attackTrigger = "Attack";
    [SerializeField] private string comboTrigger = "Combo";
    [SerializeField] private string attackIndexParam = "AttackIndex";
    [SerializeField, Min(0)] private int maxComboIndex = 2;

    [Header("Jump")]
    [Tooltip("Слой Animator с фазами прыжка. 0 — слой выключен.")]
    [SerializeField] private string jumpLayerName = "Jump";
    [Tooltip("Int-параметр слоя Jump: 1 — взлёт, 2 — падение, 3 — приземление.")]
    [SerializeField] private string jumpPhaseParam = "JumpPhase";
    [SerializeField, Min(0.1f)] private float jumpHeight = 1.2f;
    [SerializeField, Min(0.2f)] private float jumpDuration = 0.9f;
    [Tooltip("Длительность клипа приземления. Слой Jump гасится по концу клипа.")]
    [SerializeField, Min(0.05f)] private float landDuration = 0.45f;
    [Tooltip("Через сколько секунд приземления атака или уворот отменяют его.")]
    [SerializeField, Min(0f)] private float landCancelDelay = 0.18f;

    [Header("Dodge")]
    [Tooltip("Слой Animator с кувырками. 0 — слой выключен.")]
    [SerializeField] private string dodgeLayerName = "Dodge";
    [Tooltip("Int-параметр выбора кувырка: 0 — вперёд, 1 — назад, 2 — влево, 3 — вправо.")]
    [SerializeField] private string dodgeIndexParam = "DodgeIndex";
    [SerializeField] private string dodgeActiveParam = "IsDodging";
    [SerializeField] private Key dodgeKey = Key.LeftCtrl;
    [SerializeField] private bool alsoGamepadDodge = true;
    [Tooltip("Путь ролла по сторонам в метрах: вперёд, назад, влево, вправо. Снят с root motion клипов.")]
    [SerializeField] private float[] dodgeDistances = { 5.54f, 5.04f, 5.05f, 5.06f };
    [Tooltip("Длительность ролла. Должна совпадать с длиной клипа, иначе ноги скользят.")]
    [SerializeField, Min(0.1f)] private float dodgeDuration = 0.867f;
    [Tooltip("Профиль пройденного пути ролла: 0..1 от пути по доле времени. Снят с root motion клипов.")]
    [SerializeField] private AnimationCurve dodgeTravelProfile = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Tooltip("Окно неуязвимости от начала кувырка, в секундах.")]
    [SerializeField, Min(0f)] private float dodgeInvulnerability = 0.45f;
    [SerializeField, Min(0f)] private float dodgeCooldown = 0.12f;
    [Tooltip("Доля кувырка, после которой атака отменяет его.")]
    [SerializeField, Range(0.1f, 1f)] private float dodgeCancelPhase = 0.6f;

    [Header("Attack buffer")]
    [Tooltip("Нажатие атаки запоминается на это время и срабатывает при открытии окна комбо.")]
    [SerializeField, Min(0f)] private float attackBufferWindow = 0.35f;
    [Tooltip("Сколько секунд атака неотменяема: защита от спама уворота.")]
    [SerializeField, Min(0f)] private float attackCommitTime = 0.12f;

    [Header("Attack")]
    [SerializeField] private Weapon weapon;
    [SerializeField] private WeaponManager weaponManager;

    [Header("Combat References")]
    [Tooltip("Здоровье игрока. Обязательно: смерть останавливает управление.")]
    [SerializeField] private PlayerHealth health;
    [Tooltip("Блок игрока. Обязателен: блок запрещает атаку и движение.")]
    [SerializeField] private PlayerBlockController blockController;
    [Tooltip("Боевые звуки. Пусто — ищется на этом объекте.")]
    [SerializeField] private CombatAudio combatAudio;

    private BaseMove mover;
    private Animator animator;
    private PlayerControls controls;
    private PlayerInteraction playerInteraction;
    private Camera mainCamera;
    private Vector2 moveInput;
    private Transform aimTarget;
    private float attackAimTimer;
    private Vector3 attackAimPoint;
    private bool isAttacking;
    private bool isDead;
    private float currentSpeed;
    // Фактическая скорость с разгоном/торможением: ею двигаем и её же отдаём аниматору.
    private float motionSpeed;
    private Vector3 motionDirection;
    private bool isSprinting;
    private bool hasDirectionalLocomotion;
    private bool hasMoveModeParameter;
    private bool hasAttackIndexParameter;
    private bool hasAttackTriggerParameter;
    private bool hasComboTriggerParameter;
    private int localVelocityXHash;
    private int localVelocityZHash;
    private int moveModeHash;
    private Vector3 lastMoveDirection;
    private bool comboQueued;
    private bool comboWindowOpen;
    private int comboIndex;
    public event System.Action AttackStarted;
    private float attackElapsed;
    private bool isJumping;
    private bool isLanding;
    private float jumpLayerWeight;
    private int jumpPhase;
    private float jumpElapsed;
    private float landElapsed;
    private int jumpLayerIndex = -1;
    private int jumpPhaseHash;
    private bool isDodging;
    private float dodgeElapsed;
    private Vector3 dodgeDirection;
    private float dodgeTravel;
    private int dodgeLayerIndex = -1;
    private int dodgeIndexHash;
    private int dodgeActiveHash;
    private float nextDodgeTime;
    // Момент истечения буфера, а не время нажатия: сравнение с нулём
    // ломалось на самом старте игры, когда Time.time ещё равен нулю.
    private float attackBufferedUntil = -1f;
    private bool comboWindowSeen;
    private float testTimeOffset;
    private bool initialized;
    private bool subscribed;
    private bool movementLocked;
    private bool meditationLocked;
    private bool suppressArrowMove;
    private Vector2 frameInput;

    private static readonly int AttackStateTag = Animator.StringToHash("Attack");

    private void Awake()
    {
        EnsureInitialized();
    }

    /// <summary>
    /// Идемпотентная активация: ссылки, агент и подписка на смерть.
    /// В EditMode Unity не вызывает <c>Awake</c>/<c>OnEnable</c>, поэтому тесты
    /// входят этим же путём, что и игра.
    /// </summary>
    internal void EnsureInitialized()
    {
        if (!initialized)
        {
            initialized = true;

            NavMeshAgent legacyAgent = GetComponent<NavMeshAgent>();
            animator = GetComponent<Animator>();
            InitializeLocomotionParameters();
            mainCamera = Camera.main;
            controls = new PlayerControls();
            playerInteraction = GetComponent<PlayerInteraction>();
            if (combatAudio == null) combatAudio = GetComponent<CombatAudio>();

            // Движение игрока ведёт BaseMove на Rigidbody: некинематическое тело,
            // гравитация Unity, опора SphereCast'ом. Агент остаётся в префабе для
            // совместимости, но выключен: иначе он перетягивал бы трансформ на навмеш.
            mover = GetComponent<BaseMove>();
            if (mover == null) mover = gameObject.AddComponent<BaseMove>();

            // У процедурного террейна нет коллайдеров (ChunkPool создаёт только меш).
            // Игрок строит коллайдеры рельефа из HeightField вокруг себя, иначе
            // динамический Rigidbody провалился бы сквозь мир.
            mover.UseProceduralGround = true;
            mover.KinematicWhenFar = false;

            if (legacyAgent != null) legacyAgent.enabled = false;

            if (weapon == null) weapon = GetComponentInChildren<Weapon>(true);
            if (weapon != null) weapon.SetHitboxActive(false);
        }

        SubscribeHealth();
    }

    private void SubscribeHealth()
    {
        if (subscribed) return;
        subscribed = true;

        health.OnDied += HandleDied;
        health.OnRespawned += HandleRespawned;
    }

    private void UnsubscribeHealth()
    {
        if (!subscribed) return;
        subscribed = false;

        health.OnDied -= HandleDied;
        health.OnRespawned -= HandleRespawned;
    }

    private void OnEnable()
    {
        EnsureInitialized();
        EnableControls();
    }

    private void EnableControls()
    {
        controls.Enable();
        controls.Player.Move.performed += OnMove;
        controls.Player.Move.canceled += OnMove;
        controls.Player.Interact.performed += OnInteract;
        controls.Player.Attack.performed += OnAttackPressed;
        controls.Player.Jump.performed += OnJumpPressed;
    }

    private void DisableControls()
    {
        controls.Player.Move.performed -= OnMove;
        controls.Player.Move.canceled -= OnMove;
        controls.Player.Interact.performed -= OnInteract;
        controls.Player.Attack.performed -= OnAttackPressed;
        controls.Player.Jump.performed -= OnJumpPressed;
        controls.Disable();
    }

    private void Start()
    {
        AimController aim = GetComponentInChildren<AimController>();
        if (aim != null) SetAimTarget(aim.transform);

        // Смерть могла наступить до подписки: приводим управление в согласованное состояние.
        if (health.IsDead) HandleDied();
    }

    private void OnDisable()
    {
        DisableControls();
        UnsubscribeHealth();
    }

    private void OnDestroy()
    {
        UnsubscribeHealth();
    }

    public void SetAimTarget(Transform target)
    {
        aimTarget = target;
    }

    private void OnMove(InputAction.CallbackContext context)
    {
        if (InputRemapManager.Instance != null) return;
        moveInput = context.ReadValue<Vector2>();
    }

    private void OnInteract(InputAction.CallbackContext context)
    {
        // Взаимодействие обрабатывается отдельными компонентами.
    }

    private void OnAttackPressed(InputAction.CallbackContext context)
    {
        if (InputRemapManager.Instance != null) return;
        HandleAttackPressed();
    }

    internal bool AttackInputBlockedForTests =>
        SuppressAttackInput || meditationLocked || HudPointerMode.BlocksCombatInput ||
        MeditationScreenUI.AnyOpen;

    private void HandleAttackPressed()
    {
        if (AttackInputBlockedForTests) return;
        if (playerInteraction != null && !playerInteraction.CanStartAttack(comboWindowOpen))
            return;

        // Нажатие запоминается: пресс до окна комбо не должен пропадать.
        BufferAttack();

        if (TryAttack())
            AttackStarted?.Invoke();
    }

    private void Update()
    {
        PollActionInput();
        PollSprintInput();
        PollDodgeInput();
        UpdateAttackState();
        UpdateJump();
        UpdateDodge();
        HandleMovement();
        HandleRotation();
        UpdateAnimation();
    }

    /// <summary>
    /// Основной опрос переназначаемых действий. Старые PlayerControls-подписки
    /// остаются только fallback'ом для сцен/тестов без InputRemapManager.
    /// </summary>
    private void PollActionInput()
    {
        InputRemapManager remap = InputRemapManager.Instance;
        if (remap == null) return;

        Vector2 move = remap.GetMovementVector();
        if (Gamepad.current != null)
        {
            Vector2 stick = Gamepad.current.leftStick.ReadValue();
            if (stick.sqrMagnitude > 0.01f)
                move = Vector2.ClampMagnitude(move + stick, 1f);
        }
        moveInput = Vector2.ClampMagnitude(move, 1f);

        if (remap.GetKeyDown(InputActionIds.Attack) ||
            (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame))
            HandleAttackPressed();

        if (remap.GetKeyDown(InputActionIds.Jump) ||
            (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame))
            TryJump();
    }

    /// <summary>Текущая скорость как доля от максимума. Тесты проверяют остановку после смерти.</summary>
    internal float CurrentSpeedForTests => currentSpeed;

    /// <summary>Текущая горизонтальная скорость с учётом разгона, м/с.</summary>
    public float PlanarSpeed => motionSpeed;

    /// <summary>Базовая скорость бега: подход к луту и внешние системы.</summary>
    public float MoveSpeed => runSpeed;

    /// <summary>Идёт ли спринт прямо сейчас.</summary>
    public bool IsSprinting => isSprinting;

    /// <summary>Задаёт ввод движения. Тесты вызывают ту же логику, что и Input System.</summary>
    internal void SetMoveInputForTests(Vector2 input)
    {
        moveInput = input;
    }

    /// <summary>Прогон шага движения. В EditMode <c>Update</c> не тикает.</summary>
    internal void HandleMovementForTests()
    {
        HandleMovement();
    }

    /// <summary>Индекс текущего удара комбо. Тесты проверяют рост комбо.</summary>
    internal int ComboIndexForTests => comboIndex;

    /// <summary>Нажатие атаки мимо контроллера ввода: тем же путём, что и игрок.</summary>
    internal void PressAttackForTests()
    {
        BufferAttack();
        TryAttack();
    }

    /// <summary>Запоминает нажатие атаки на окно буфера.</summary>
    private void BufferAttack()
    {
        attackBufferedUntil = Time.time + attackBufferWindow;
    }

    /// <summary>Прогон шага атаки. В EditMode <c>Update</c> не тикает.</summary>
    internal void UpdateAttackStateForTests()
    {
        UpdateAttackState();
    }

    /// <summary>
    /// Направление кувырка при заданном вводе. Позволяет проверить выбор
    /// стороны без агента: в EditMode NavMesh недоступен и TryDodge откажет.
    /// </summary>
    internal Vector3 DodgeDirectionForTests(Vector2 input)
    {
        Vector2 saved = moveInput;
        moveInput = input;
        Vector3 direction = ResolveDodgeDirection();
        moveInput = saved;
        return direction;
    }

    /// <summary>Индекс клипа кувырка по мировому направлению.</summary>
    internal int DodgeIndexForTests(Vector3 worldDirection)
    {
        return DodgeIndexFor(worldDirection);
    }

    /// <summary>Игровая камера, выбранная контроллером.</summary>
    internal Camera ViewCameraForTests => ResolveViewCamera();

    /// <summary>Завершение атаки для тестов: в EditMode Update не тикает.</summary>
    internal void EndAttackForTests()
    {
        EndAttack();
    }

    /// <summary>
    /// Продвигает внутренние таймеры без ожидания реальных секунд.
    /// Сдвигается виртуальное «сейчас», а не метка буфера: иначе проверка
    /// возраста нажатия теряла бы смысл.
    /// </summary>
    internal void AdvanceAttackTimersForTests(float seconds)
    {
        attackElapsed += seconds;
        testTimeOffset += seconds;
    }

    private void HandleMovement()
    {
        // Модальное окно медитации блокирует движение, даже если FrameDelta в паузе
        // подставляет фиксированный шаг (EditMode/нулевой timeScale).
        if (MeditationScreenUI.AnyOpen)
        {
            StopVelocity();
            return;
        }

        // Стрелки в карте ввода привязаны и к Move, и к выбору в меню лута.
        // На время выбора гасим только их — WASD остаётся полностью рабочим.
        frameInput = suppressArrowMove ? WasdOnly() : moveInput;

        bool blocking = blockController.IsBlocking;

        // Кувырок ведёт себя сам: WASD во время него не мешает, а UpdateDodge
        // уже отправил шаг в BaseMove. Halt здесь обнулил бы этот шаг.
        if (isDodging)
        {
            currentSpeed = 0f;
            motionSpeed = 0f;
            return;
        }

        if (isAttacking || isDead || movementLocked || meditationLocked)
        {
            StopVelocity();
            return;
        }

        if (frameInput.sqrMagnitude < 0.0001f)
        {
            // Отпустили ввод: скорость гаснет по торможению, а не обрывается в ноль.
            currentSpeed = 0f;
            Coast();
            return;
        }

        Vector3 moveDirection = CameraRelativeDirection(frameInput);
        lastMoveDirection = moveDirection;
        motionDirection = moveDirection;

        float target = ResolveTargetSpeed(frameInput.magnitude);
        // В блоке герой не спринтует и двигается медленно: стойка остаётся читаемой.
        if (blocking)
        {
            target = Mathf.Min(target, walkSpeed * 0.75f);
            isSprinting = false;
        }

        currentSpeed = target;
        motionSpeed = Mathf.MoveTowards(motionSpeed, currentSpeed, acceleration * FrameDelta);
        MoveStep(moveDirection, motionSpeed * FrameDelta);
    }

    /// <summary>
    /// Движение по инерции после отпускания ввода: скорость падает по
    /// <see cref="deceleration"/>, направление остаётся последним.
    /// </summary>
    private void Coast()
    {
        if (motionSpeed <= 0.001f)
        {
            motionSpeed = 0f;
            return;
        }

        motionSpeed = Mathf.MoveTowards(motionSpeed, 0f, deceleration * FrameDelta);
        if (motionSpeed <= 0.01f)
        {
            motionSpeed = 0f;
            return;
        }

        Vector3 direction = motionDirection.sqrMagnitude > 0.0001f ? motionDirection : FlatForward();
        MoveStep(direction, motionSpeed * FrameDelta);
    }

    /// <summary>Целевая скорость по магнитуде ввода: шаг при малом наклоне, бег, спринт.</summary>
    private float ResolveTargetSpeed(float inputMagnitude)
    {
        float magnitude = Mathf.Clamp01(inputMagnitude);
        if (magnitude < 0.05f) return 0f;

        if (isSprinting) return Mathf.Max(magnitude, 0.5f) * sprintSpeed;
        return Mathf.Lerp(walkSpeed, runSpeed, Mathf.InverseLerp(0.05f, 0.9f, magnitude));
    }

    /// <summary>Горизонтальный шаг: скорость задаёт BaseMove, тело двигает Rigidbody.</summary>
    private void MoveStep(Vector3 direction, float distance)
    {
        if (distance <= 0f || mover == null) return;

        // Прямой записи transform.position здесь быть не должно: она ломает
        // непрерывное обнаружение столкновений и интерполяцию Rigidbody.
        mover.Move(direction, distance);
    }

    /// <summary>
    /// Дельта кадра. В EditMode <c>Time.deltaTime</c> может быть нулём,
    /// иначе разгон с торможением не сдвинулись бы вообще.
    /// </summary>
    private static float FrameDelta
    {
        get { return Time.deltaTime > 0f ? Time.deltaTime : 1f / 60f; }
    }

    private void StopVelocity()
    {
        currentSpeed = 0f;
        motionSpeed = 0f;
        if (mover != null) mover.Halt();
    }

    private void HandleRotation()
    {
        if (isDead || meditationLocked) return;

        // Разворот задан мгновенно на старте ролла: клип катится вдоль своей
        // оси, и доворот здесь уводил бы модель вбок от траектории.
        if (isDodging) return;


        if (attackAimTimer > 0f)
        {
            attackAimTimer -= Time.deltaTime;
            Vector3 attackDirection = attackAimPoint - transform.position;
            attackDirection.y = 0f;
            if (attackDirection.sqrMagnitude > 0.0001f)
            {
                Quaternion attackRotation = Quaternion.LookRotation(attackDirection);
                SetFacing(Quaternion.Slerp(transform.rotation, attackRotation, rotationSpeed * Time.deltaTime));
            }
            return;
        }

        if (aimTarget != null)
        {
            Vector3 direction = aimTarget.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(direction);
                SetFacing(Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime));
            }
            return;
        }

        if (frameInput != Vector2.zero && motionSpeed > 0.1f)
        {
            Vector3 moveDir = lastMoveDirection.sqrMagnitude > 0.0001f ? lastMoveDirection : transform.forward;
            Quaternion targetRotation = Quaternion.LookRotation(moveDir);
            SetFacing(Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime));
        }
    }

    /// <summary>
    /// Разворот модели через Rigidbody: прямое присваивание transform.rotation
    /// затирается интерполяцией физики при отпускании ввода.
    /// </summary>
    private void SetFacing(Quaternion rotation)
    {
        if (mover != null) mover.SetRotation(rotation);
        else transform.rotation = rotation;
    }

    private void UpdateAnimation()
    {
        float normalized = isDead ? 0f : motionSpeed / Mathf.Max(0.1f, runSpeed);
        SetAnimationSpeed(Mathf.Clamp01(normalized));
        UpdateDirectionalLocomotion();
    }

    private void SetAnimationSpeed(float normalizedSpeed)
    {
        if (animator != null) animator.SetFloat(speedParam, normalizedSpeed);
    }

    /// <summary>
    /// Направленная локомоция: скорость в осях героя. Пока контроллер аниматора
    /// не знает LocalVelX/LocalVelZ, параметры не пишем — работает старый бленд.
    /// </summary>
    private void UpdateDirectionalLocomotion()
    {
        if (animator == null || !hasDirectionalLocomotion) return;

        Vector3 worldVelocity = motionDirection * motionSpeed;
        Vector3 local = transform.InverseTransformDirection(worldVelocity);

        animator.SetFloat(localVelocityXHash, local.x);
        animator.SetFloat(localVelocityZHash, local.z);

        // В PlayerCombat.controller нет MoveMode: безусловный SetInteger каждый кадр
        // засорял консоль предупреждением «Parameter 'Hash ...' does not exist».
        if (hasMoveModeParameter)
            animator.SetInteger(moveModeHash, ResolveMoveMode());
    }

    /// <summary>Режим движения для аниматора: 0 — стоит, 1 — шаг, 2 — бег, 3 — спринт.</summary>
    private int ResolveMoveMode()
    {
        if (motionSpeed < 0.15f) return 0;
        if (isSprinting && motionSpeed > runSpeed) return 3;
        if (motionSpeed > walkSpeed + 0.4f) return 2;
        return 1;
    }

    /// <summary>
    /// Проверяет, знает ли контроллер аниматора параметры направленной
    /// локомоции: только тогда в аниматор уходит скорость в осях героя.
    /// </summary>
    private void InitializeLocomotionParameters()
    {
        hasDirectionalLocomotion =
            HasParameter(localVelocityXParam) && HasParameter(localVelocityZParam);
        hasMoveModeParameter = HasParameter(moveModeParam);
        hasAttackIndexParameter = HasParameter(attackIndexParam);
        hasAttackTriggerParameter = HasParameter(attackTrigger);
        hasComboTriggerParameter = HasParameter(comboTrigger);

        localVelocityXHash = Animator.StringToHash(localVelocityXParam);
        localVelocityZHash = Animator.StringToHash(localVelocityZParam);
        moveModeHash = Animator.StringToHash(moveModeParam);
    }

    private bool HasParameter(string parameterName)
    {
        if (animator == null || string.IsNullOrEmpty(parameterName)) return false;
        if (animator.runtimeAnimatorController == null) return false;

        AnimatorControllerParameter[] parameters = animator.parameters;
        if (parameters == null) return false;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name == parameterName) return true;
        }

        return false;
    }

    public void FaceTowards(Vector3 worldPoint, float duration)
    {
        attackAimPoint = worldPoint;
        attackAimTimer = duration;
    }

    private void UpdateAttackState()
    {
        if (!isAttacking)
        {
            if (animator != null)
            {
                AnimatorStateInfo idleState = animator.GetCurrentAnimatorStateInfo(0);
                if (idleState.tagHash != AttackStateTag) comboIndex = 0;
            }
            return;
        }

        attackElapsed += Time.deltaTime;

        if (!isDead && HasBufferedAttack && comboIndex < maxComboIndex)
        {
            // Окно комбо открыто — бьём сразу. Окно уже прошло — отменяем
            // восстановление анимации, чтобы следующий удар не ждал конца клипа.
            // Проверка до чтения состояния Animator: иначе буфер сгорал бы впустую.
            bool recovery = comboWindowSeen && !comboWindowOpen && attackElapsed >= attackCommitTime;

            if (comboWindowOpen || recovery) AdvanceCombo();
        }

        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        if (state.tagHash != AttackStateTag)
        {
            // Переход из атаки в Locomotion/Block/Hit.
            if (attackElapsed > 0.2f) EndAttack();
            return;
        }

        if (state.normalizedTime >= 0.99f)
            EndAttack();
    }

    private void EndAttack()
    {
        isAttacking = false;
        comboQueued = false;
        comboWindowOpen = false;
        comboWindowSeen = false;
        attackElapsed = 0f;
        attackBufferedUntil = -1f;
        testTimeOffset = 0f;

        if (weaponManager != null) weaponManager.SetHitboxActive(false, true);
        else if (weapon != null) weapon.SetHitboxActive(false);

        ResumeMovement();
    }

    public void ResetHitboxState()
    {
        if (weaponManager != null) weaponManager.SetHitboxActive(false, true);
        else if (weapon != null) weapon.SetHitboxActive(false);
    }

    public bool IsAttacking => isAttacking;

    /// <summary>Игрок держит блок: каст и атака в этот момент не запускаются.</summary>
    public bool IsBlocking => blockController != null && blockController.IsBlocking;
    public bool IsJumping => isJumping;
    public bool IsDodging => isDodging;

    /// <summary>
    /// Пока открыт выбор в меню лута, стрелки не двигают персонажа: они листают
    /// список. WASD продолжает работать — движения не блокируются.
    /// </summary>
    public bool SuppressArrowMove
    {
        get { return suppressArrowMove; }
        set { suppressArrowMove = value; }
    }

    /// <summary>
    /// Режим прицеливания магии забирает ЛКМ себе. Пока флаг включён,
    /// клик не запускает ближнюю атаку и не сбивает каст.
    /// </summary>
    public bool SuppressAttackInput { get; set; }

    /// <summary>Сбрасывает отложенное нажатие атаки перед входом в прицеливание.</summary>
    public void ClearAttackBuffer()
    {
        attackBufferedUntil = -1f;
    }

    /// <summary>Ввод только по основным привязкам движения: дополнительные (стрелки) отбрасываются.</summary>
    private static Vector2 WasdOnly()
    {
        InputRemapManager remap = InputRemapManager.Instance;
        if (remap != null) return remap.GetMovementVectorPrimaryOnly();

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return Vector2.zero;

        float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        float y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
        return new Vector2(x, y);
    }

    private void OnJumpPressed(InputAction.CallbackContext context)
    {
        if (InputRemapManager.Instance != null) return;
        TryJump();
    }

    /// <summary>
    /// Прыжок задаёт вертикальную скорость Rigidbody. Горизонталь остаётся
    /// обычной, гравитацию считает Unity — синусоидального VerticalOffset больше нет.
    /// </summary>
    public bool TryJump()
    {
        if (isDead || meditationLocked || MeditationScreenUI.AnyOpen || isJumping || isDodging) return false;
        if (isAttacking && !CanCancelAttack) return false;
        if (blockController.IsBlocking) return false;
        if (mover == null || !mover.IsGrounded) return false;

        if (isAttacking) EndAttack();

        if (!mover.Jump(jumpHeight)) return false;

        isJumping = true;
        isLanding = false;
        jumpElapsed = 0f;
        landElapsed = 0f;

        ResolveJumpLayer();
        SetJumpPhase(1);
        if (weaponManager != null) weaponManager.SetHitboxActive(false, true);

        return true;
    }

    private void UpdateJump()
    {
        if (!isJumping) return;

        if (!isLanding)
        {
            jumpElapsed += Time.deltaTime;
            float verticalSpeed = mover != null ? mover.VerticalSpeed : 0f;
            bool falling = verticalSpeed <= 0.15f;

            // 1 — взлёт, 2 — падение. Фаза определяется физической скоростью,
            // а не долей синусоиды: анимация совпадает с реальной дугой.
            SetJumpPhase(falling ? 2 : 1);

            if (falling && mover != null && mover.IsGrounded && jumpElapsed > 0.12f)
            {
                isLanding = true;
                landElapsed = 0f;
                SetJumpPhase(3);
                return;
            }

            // Страховка от зависания: упал в пустоту или застрял на геометрии.
            if (jumpElapsed >= Mathf.Max(1.5f, jumpDuration * 2f))
            {
                if (mover != null && mover.IsGrounded)
                {
                    isLanding = true;
                    landElapsed = 0f;
                    SetJumpPhase(3);
                }
                else
                {
                    CancelJump();
                }
            }

            return;
        }

        // Приземление живёт своей длительностью: без явного конца слой Jump
        // остаётся с весом 1 и Animator застывает в последней позе.
        landElapsed += Time.deltaTime;
        if (landElapsed >= Mathf.Max(0.05f, landDuration)) CancelJump();
    }

    private void ResolveJumpLayer()
    {
        if (animator == null) return;

        if (!string.IsNullOrEmpty(jumpLayerName))
        {
            jumpLayerIndex = animator.GetLayerIndex(jumpLayerName);
            jumpPhaseHash = Animator.StringToHash(jumpPhaseParam);
        }

        ResolveDodgeLayer();
    }

    private void SetJumpPhase(int phase)
    {
        if (jumpPhase == phase) return;
        jumpPhase = phase;

        // Нулевая фаза обязана гасить вес слоя: забытый вес держал бы позу приземления вечно.
        jumpLayerWeight = phase > 0 ? 1f : 0f;

        if (animator == null || jumpLayerIndex < 0) return;

        animator.SetLayerWeight(jumpLayerIndex, jumpLayerWeight);
        animator.SetInteger(jumpPhaseHash, phase);
    }

    /// <summary>Вес слоя Jump. Тесты проверяют, что после приземления он возвращается в 0.</summary>
    internal float JumpLayerWeightForTests => jumpLayerWeight;

    /// <summary>Сброс прыжка для тестов: в EditMode Update не тикает.</summary>
    internal void CancelJumpForTests()
    {
        CancelJump();
    }

    /// <summary>Сброс кувырка для тестов: в EditMode Update не тикает.</summary>
    internal void CancelDodgeForTests()
    {
        CancelDodge();
    }

    private void CancelJump()
    {
        isJumping = false;
        isLanding = false;
        jumpElapsed = 0f;
        landElapsed = 0f;

        SetJumpPhase(0);
    }

    /// <summary>
    /// Кувырок: движение ведёт сам ролл, а не ввод. i-frames берутся у PlayerHealth.
    /// </summary>
    public bool TryDodge()
    {
        if (isDead || meditationLocked || MeditationScreenUI.AnyOpen || isDodging || isJumping) return false;
        if (blockController.IsBlocking) return false;
        if (mover == null) return false;
        if (Time.time < nextDodgeTime) return false;
        if (isAttacking && !CanCancelAttack) return false;

        if (isAttacking) EndAttack();

        dodgeDirection = ResolveDodgeDirection();
        if (dodgeDirection.sqrMagnitude < 0.0001f) dodgeDirection = FlatForward();

        // Сторона считается до доворота модели: индекс выбирает клип
        // относительно текущего разворота персонажа.
        int index = DodgeIndexFor(dodgeDirection);

        isDodging = true;
        dodgeElapsed = 0f;
        dodgeTravel = 0f;
        nextDodgeTime = Time.time + dodgeDuration + dodgeCooldown;

        // Разворот мгновенный: клип катится вдоль своей оси, и плавный доворот
        // во время ролла уводил бы модель вбок от траектории.
        FaceInstantly(dodgeDirection);

        ResolveDodgeLayer();
        if (animator != null && dodgeLayerIndex >= 0)
        {
            animator.SetInteger(dodgeIndexHash, index);
            animator.SetLayerWeight(dodgeLayerIndex, 1f);
            // Bool, а не Trigger: AnyState потратил бы Trigger на первую ветку.
            animator.SetBool(dodgeActiveHash, false);
            animator.SetBool(dodgeActiveHash, true);
        }

        if (health != null && dodgeInvulnerability > 0f)
            health.SetInvulnerable(dodgeInvulnerability);

        // Хитбокс закрыт: кувырок не бьёт.
        if (weaponManager != null) weaponManager.SetHitboxActive(false, true);
        else if (weapon != null) weapon.SetHitboxActive(false);

        return true;
    }

    private void UpdateDodge()
    {
        if (!isDodging) return;

        float duration = Mathf.Max(0.1f, dodgeDuration);
        dodgeElapsed += Time.deltaTime;

        // Едем по профилю клипа: путь берётся из root motion ролла, а не из
        // равномерной скорости — иначе персонаж скользит мимо анимации.
        float t = Mathf.Clamp01(dodgeElapsed / duration);
        float target = dodgeTravelProfile.Evaluate(t) * DodgeDistanceFor(dodgeDirection);
        float step = Mathf.Max(0f, target - dodgeTravel);
        dodgeTravel += step;

        if (step > 0f)
        {
            if (mover != null) mover.Move(dodgeDirection, step);
        }

        if (dodgeElapsed >= duration) CancelDodge();
    }

    /// <summary>Путь ролла для стороны, по которой выбран клип.</summary>
    private float DodgeDistanceFor(Vector3 direction)
    {
        if (dodgeDistances == null || dodgeDistances.Length == 0) return 5.2f;

        int index = Mathf.Clamp(DodgeIndexFor(direction), 0, dodgeDistances.Length - 1);
        return Mathf.Max(0.1f, dodgeDistances[index]);
    }

    /// <summary>Мгновенный разворот по направлению с обнулённым наклоном.</summary>
    private void FaceInstantly(Vector3 direction)
    {
        Vector3 flat = direction;
        flat.y = 0f;
        if (flat.sqrMagnitude < 0.0001f) return;

        SetFacing(Quaternion.LookRotation(flat));
    }

    private void CancelDodge()
    {
        if (!isDodging) return;

        isDodging = false;
        dodgeElapsed = 0f;
        dodgeDirection = Vector3.zero;

        if (animator != null && dodgeLayerIndex >= 0)
        {
            // Вес в ноль обязателен: иначе слой держит последнюю позу ролла.
            animator.SetLayerWeight(dodgeLayerIndex, 0f);
            animator.SetBool(dodgeActiveHash, false);
            animator.SetInteger(dodgeIndexHash, 0);
        }
    }

    private void ResolveDodgeLayer()
    {
        if (animator == null || string.IsNullOrEmpty(dodgeLayerName)) return;

        dodgeLayerIndex = animator.GetLayerIndex(dodgeLayerName);
        dodgeIndexHash = Animator.StringToHash(dodgeIndexParam);
        dodgeActiveHash = Animator.StringToHash(dodgeActiveParam);
    }

    /// <summary>
    /// Направление кувырка: по WASD относительно камеры, а без ввода —
    /// вперёд по развороту модели (куда развёрнут персонаж).
    /// </summary>
    private Vector3 ResolveDodgeDirection()
    {
        if (moveInput.sqrMagnitude < 0.0001f) return FlatForward();
        return CameraRelativeDirection(moveInput);
    }

    private Vector3 FlatForward()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }

    /// <summary>
    /// Индекс клипа по стороне кувырка. Направление переводится в локальные оси:
    /// в мировых осях ролл выбирался бы по сторонам света, а не по спине персонажа.
    /// </summary>
    private int DodgeIndexFor(Vector3 worldDirection)
    {
        Vector3 local = transform.InverseTransformDirection(worldDirection);

        if (Mathf.Abs(local.z) >= Mathf.Abs(local.x)) return local.z >= 0f ? 0 : 1;
        return local.x >= 0f ? 3 : 2;
    }


    /// <summary>Запускает новую атаку или ставит следующую атаку комбо в буфер.</summary>
    public bool PlayAttackAnimation()
    {
        return TryAttack();
    }

    public bool TryAttack()
    {
        if (isDead || meditationLocked || MeditationScreenUI.AnyOpen) return false;
        if (blockController.IsBlocking) return false;
        if (animator == null) return false;

        if (isDodging)
        {
            if (!CanCancelDodge) return false;
            CancelDodge();
        }

        if (isJumping)
        {
            if (!isLanding || landElapsed < landCancelDelay) return false;
            CancelJump();
        }

        if (!isAttacking)
        {
            StartAttack(0);
            return true;
        }

        // Новый удар — только после обязательных кадров: спам не рвёт анимацию.
        if (!CanCancelAttack) return false;
        if (comboIndex >= maxComboIndex) return false;

        comboQueued = true;
        return true;
    }

    /// <summary>Есть ли в буфере свежее нажатие атаки.</summary>
    private bool HasBufferedAttack
    {
        get
        {
            return Time.time + testTimeOffset < attackBufferedUntil;
        }
    }

    /// <summary>Следующий удар комбо: индекс растёт, буфер сбрасывается.</summary>
    private void AdvanceCombo()
    {
        comboIndex++;
        comboQueued = false;
        comboWindowOpen = false;
        comboWindowSeen = false;
        attackBufferedUntil = -1f;

        if (hasAttackIndexParameter) animator.SetInteger(attackIndexParam, comboIndex);
        if (hasComboTriggerParameter)
        {
            animator.ResetTrigger(comboTrigger);
            animator.SetTrigger(comboTrigger);
        }
    }

    /// <summary>Атаку можно отменить после обязательных кадров замаха.</summary>
    private bool CanCancelAttack
    {
        get { return isAttacking && attackElapsed >= attackCommitTime; }
    }

    /// <summary>Кувырок отменяется на исходе: выход из ролла без рывка.</summary>
    private bool CanCancelDodge
    {
        get { return isDodging && dodgeElapsed >= dodgeDuration * dodgeCancelPhase; }
    }

    private void StartAttack(int index)
    {
        isAttacking = true;
        comboIndex = Mathf.Clamp(index, 0, maxComboIndex);
        comboQueued = false;
        comboWindowOpen = false;
        comboWindowSeen = false;
        attackElapsed = 0f;

        if (combatAudio != null) combatAudio.PlaySwing();

        if (hasAttackIndexParameter) animator.SetInteger(attackIndexParam, comboIndex);
        if (hasAttackTriggerParameter)
        {
            animator.ResetTrigger(attackTrigger);
            animator.SetTrigger(attackTrigger);
        }

        StopMovement();
    }

    public void StopMovement()
    {
        movementLocked = true;
        StopVelocity();
    }

    public void ResumeMovement()
    {
        if (isDead) return;
        movementLocked = false;
    }

    /// <summary>Игрок в медитации: движение, повороты, атаки, прыжки и уклонения заблокированы.</summary>
    public bool IsMeditationLocked => meditationLocked;

    /// <summary>
    /// Переводит персонажа в состояние медитации: останавливает движение и отменяет
    /// активные боевые действия, чтобы он оставался на месте в позе медитации.
    /// </summary>
    public void EnterMeditationState()
    {
        if (isDead || meditationLocked) return;

        meditationLocked = true;
        moveInput = Vector2.zero;
        frameInput = Vector2.zero;
        attackAimTimer = 0f;
        attackBufferedUntil = -1f;
        comboQueued = false;
        isSprinting = false;

        if (isAttacking) EndAttack();
        if (isDodging) CancelDodge();
        if (isJumping) CancelJump();
        if (blockController != null) blockController.CancelBlocking();

        if (weaponManager != null) weaponManager.SetHitboxActive(false, true);
        else if (weapon != null) weapon.SetHitboxActive(false);

        StopVelocity();
        SetAnimationSpeed(0f);
    }

    public void ExitMeditationState()
    {
        if (!meditationLocked) return;
        meditationLocked = false;
    }

    public void OnAttackWindowOpen()
    {
        if (weaponManager != null) weaponManager.SetHitboxActive(true, true);
        else if (weapon != null) weapon.SetHitboxActive(true);
    }

    public void OnAttackWindowClose()
    {
        if (weaponManager != null) weaponManager.SetHitboxActive(false, true);
        else if (weapon != null) weapon.SetHitboxActive(false);
    }

    public void OnComboWindowOpen()
    {
        comboWindowOpen = true;
        comboWindowSeen = true;
    }

    public void OnComboWindowClose()
    {
        comboWindowOpen = false;
    }

    /// <summary>
    /// Смерть касается только управления: движение и атака прекращаются.
    /// Анимация смерти и хитбокс — забота <see cref="PlayerDeathPresentation"/>.
    /// </summary>
    private void HandleDied()
    {
        isDead = true;
        isAttacking = false;
        comboQueued = false;
        comboWindowOpen = false;
        comboWindowSeen = false;
        attackBufferedUntil = -1f;

        CancelJump();
        CancelDodge();
        StopMovement();
        SetAnimationSpeed(0f);
    }

    private void HandleRespawned()
    {
        isDead = false;
        isAttacking = false;
        comboQueued = false;
        comboWindowOpen = false;
        comboWindowSeen = false;
        attackBufferedUntil = -1f;

        CancelJump();
        CancelDodge();
        ResumeMovement();
    }


    /// <summary>
    /// Уворот опрашивается напрямую: клавиша и кнопка геймпада не требуют
    /// отдельного action в PlayerControls, как и блок у PlayerBlockController.
    /// </summary>
    private void PollDodgeInput()
    {
        InputRemapManager remap = InputRemapManager.Instance;
        bool pressed = remap != null
            ? remap.GetKeyDown(InputActionIds.Dodge)
            : (Keyboard.current != null && Keyboard.current[dodgeKey].wasPressedThisFrame);

        if (!pressed && alsoGamepadDodge && Gamepad.current != null)
            pressed = Gamepad.current.buttonEast.wasPressedThisFrame;

        if (pressed) TryDodge();
    }


    /// <summary>
    /// Спринт опрашивается напрямую, как уворот: Shift не требует отдельного
    /// обработчика, а блок живёт на ПКМ.
    /// </summary>
    private void PollSprintInput()
    {
        InputRemapManager remap = InputRemapManager.Instance;
        bool held = remap != null
            ? remap.GetKey(InputActionIds.Sprint)
            : (Keyboard.current != null && sprintKey != Key.None && Keyboard.current[sprintKey].isPressed);

        if (!held && alsoGamepadSprint && Gamepad.current != null)
            held = Gamepad.current.leftStickButton.isPressed;

        isSprinting = held;
    }


    /// <summary>
    /// Направление ввода в мировых координатах относительно камеры.
    /// Камера может быть без тега MainCamera, поэтому ищется и по иерархии
    /// CameraContainer: иначе ходьба и кувырки шли бы по осям персонажа.
    /// </summary>
    private Vector3 CameraRelativeDirection(Vector2 input)
    {
        if (mainCamera == null)
        {
            mainCamera = ResolveViewCamera();
            if (mainCamera == null) return FlatForward();
        }

        Vector3 forward = mainCamera.transform.forward;
        Vector3 right = mainCamera.transform.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        Vector3 direction = (forward * input.y + right * input.x).normalized;
        return direction.sqrMagnitude > 0.0001f ? direction : FlatForward();
    }

    /// <summary>
    /// Игровая камера: Camera.main, иначе любой включённый Camera в сцене.
    /// Портретные камеры инвентаря (с targetTexture) пропускаются.
    /// </summary>
    internal static Camera ResolveViewCamera()
    {
        Camera main = Camera.main;
        if (main != null && main.targetTexture == null && main.isActiveAndEnabled) return main;

        Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera candidate = cameras[i];
            if (candidate == null || candidate.targetTexture != null) continue;
            if (candidate.cullingMask == 0) continue;
            return candidate;
        }

        return main;
    }
}
