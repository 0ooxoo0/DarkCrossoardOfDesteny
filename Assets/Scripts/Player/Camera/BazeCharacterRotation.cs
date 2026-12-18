using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Чистая математика камеры: орбита, плечевой сдвиг при прицеле, ограничение дистанции.
/// Вынесена из MonoBehaviour, чтобы EditMode-тесты проверяли поведение без сцены и ввода.
/// </summary>
public static class CameraRigMath
{
    public const float PivotHeightOffset = 1.5f;

    public static Vector3 OrbitPosition(Vector3 pivot, float horizontalDegrees, float verticalDegrees,
        float distance, float heightOffset = PivotHeightOffset)
    {
        float horizontalRad = horizontalDegrees * Mathf.Deg2Rad;
        float verticalRad = verticalDegrees * Mathf.Deg2Rad;

        float x = distance * Mathf.Cos(verticalRad) * Mathf.Sin(horizontalRad);
        float y = distance * Mathf.Sin(verticalRad);
        float z = distance * Mathf.Cos(verticalRad) * Mathf.Cos(horizontalRad);

        return pivot + new Vector3(x, y + heightOffset, z);
    }

    /// <summary>Горизонтальное «вправо» камеры по направлению взгляда.</summary>
    public static Vector3 CameraRight(Vector3 cameraPosition, Vector3 lookPoint)
    {
        Vector3 forward = lookPoint - cameraPosition;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) return Vector3.right;

        return Vector3.Cross(Vector3.up, forward.normalized);
    }

    /// <summary>Сдвиг камеры и точки взгляда влево (персонаж уходит правее центра).</summary>
    public static Vector3 ShoulderShift(Vector3 cameraPosition, Vector3 lookPoint, float shoulderOffset, float blend)
    {
        float amount = Mathf.Max(0f, shoulderOffset) * Mathf.Clamp01(blend);
        if (amount <= 0.0001f) return Vector3.zero;

        return -CameraRight(cameraPosition, lookPoint) * amount;
    }

    public static float AdvanceBlend(float current, float target, float speed, float deltaTime)
    {
        return Mathf.MoveTowards(current, target, Mathf.Max(0f, speed) * Mathf.Max(0f, deltaTime));
    }

    public static Vector3 ApplyDistanceLimit(Vector3 anchor, Vector3 position, float maxDistance)
    {
        if (maxDistance <= 0f || float.IsNaN(maxDistance) || float.IsInfinity(maxDistance)) return position;

        Vector3 delta = position - anchor;
        float distance = delta.magnitude;
        if (distance <= maxDistance || distance <= 0.0001f) return position;

        return anchor + delta * (maxDistance / distance);
    }
}

public class BazeCharacterRotation : MonoBehaviour
{
    private const float MouseAxisScale = 0.1f; // как sensitivity 0.1 у осей Mouse X/Y в InputManager

    [Header("Camera Settings")]
    [SerializeField] private float sensitivity = 3f;
    [Tooltip("Скорость следования камеры за целью, 1/с. Поворот от мыши отзывчив независимо от неё.")]
    [SerializeField, Min(1f)] private float pivotFollowSpeed = 35f;
    [Tooltip("Сглаживание поворота камеры, 1/с. 0 — мгновенный LookRotation без запаздывания.")]
    [SerializeField, Min(0f)] private float rotationSmoothTime = 0f;
    [Tooltip("Если цель сместилась дальше этого расстояния за кадр (телепорт/респавн), камера переносится мгновенно.")]
    [SerializeField, Min(1f)] private float teleportSnapDistance = 15f;
    [SerializeField] private float cameraDistance = 5f;
    [SerializeField] private float minVerticalAngle = -60f;
    [SerializeField] private float maxVerticalAngle = 80f;

    [Header("Aim Shoulder Offset")]
    [Tooltip("Сдвиг камеры влево при прицеливании магии, метры: персонаж не закрывает траекторию.")]
    [SerializeField, Min(0f)] private float aimShoulderOffset = 0.7f;
    [Tooltip("Скорость входа/выхода из плечевого сдвига, 1/с.")]
    [SerializeField, Min(0f)] private float aimBlendSpeed = 10f;

    [Header("Obstacle Avoidance")]
    [SerializeField] private Vector3 offset;
    [SerializeField] private float obstacleCheckRadius = 0.3f;
    [SerializeField] private LayerMask obstacleLayer = -1;

    [Header("References")]
    [SerializeField] private Transform target; // Цель (персонаж)
    [SerializeField] private Transform cameraTransform; // Трансформ камеры

    // Углы вращения
    private float currentHorizontalAngle = 0f;
    private float currentVerticalAngle = 30f;

    // Позиция и следование
    private Vector3 currentCameraPosition;
    private Vector3 smoothedPivot;
    private Vector3 unclampedCameraPosition;
    private bool pivotInitialized;
    private bool rotationInitialized;

    // Плечевой сдвиг при прицеливании
    private float aimBlend;
    private MagicAimController aimController;

    // Внешнее ограничение дистанции (прижим к земле из CameraOcclusionDissolve)
    private bool hasExternalLimit;
    private Vector3 externalLimitAnchor;
    private float externalLimitDistance;
    private float lastAppliedLimit;
    private float releaseLimitDistance = float.PositiveInfinity;
    private Vector3 releaseLimitAnchor;

    private bool legacyFollowerDisabled;

    /// <summary>Позиция камеры до прижима к земле (но уже с плечевым сдвигом).</summary>
    public Vector3 UnclampedCameraPosition => unclampedCameraPosition;

    /// <summary>Текущая доля плечевого сдвига 0..1 (для тестов/диагностики).</summary>
    public float AimBlend => aimBlend;

    private void OnEnable()
    {
        DisableLegacyFollower();
    }

    void Start()
    {
        DisableLegacyFollower();

        if (target == null) target = transform.parent;

        if (target != null)
        {
            smoothedPivot = target.position;
            pivotInitialized = true;
        }

        if (cameraTransform != null)
        {
            // Сразу ставим камеру в расчётную орбитальную позицию, а не в позицию из префаба:
            // иначе первый кадр летит через полкарты.
            SnapToPivot(target != null ? target.position : transform.position);
        }
    }

    void LateUpdate()
    {
        if (target == null || cameraTransform == null) return;

        ReadLookInput(out float mouseX, out float mouseY);
        Step(Time.deltaTime, Time.unscaledDeltaTime, mouseX, mouseY);
    }

    /// <summary>Ввод обзора: только при захваченном курсоре. Возвращает единицы как у Input.GetAxis.</summary>
    internal void ReadLookInput(out float mouseX, out float mouseY)
    {
        mouseX = 0f;
        mouseY = 0f;

        if (HudPointerMode.BlocksCombatInput || Cursor.lockState != CursorLockMode.Locked) return;

        InputRemapManager remap = InputRemapManager.Instance;
        if (remap != null && remap.GetDefinition(InputActionIds.Look) != null)
        {
            Vector2 look = remap.GetVector2(InputActionIds.Look);
            mouseX = look.x * MouseAxisScale;
            mouseY = look.y * MouseAxisScale;
            return;
        }

        if (Mouse.current != null)
        {
            Vector2 delta = Mouse.current.delta.ReadValue();
            mouseX = delta.x * MouseAxisScale;
            mouseY = delta.y * MouseAxisScale;
            return;
        }

        mouseX = Input.GetAxis("Mouse X");
        mouseY = Input.GetAxis("Mouse Y");
    }

    internal void Step(float deltaTime, float unscaledDeltaTime, float mouseX, float mouseY)
    {
        if (target == null || cameraTransform == null) return;

        DisableLegacyFollower();
        ResolveAimController();

        currentHorizontalAngle += mouseX * sensitivity;
        currentVerticalAngle = Mathf.Clamp(currentVerticalAngle - mouseY * sensitivity,
            minVerticalAngle, maxVerticalAngle);

        Vector3 rawPivot = target.position;

        // Телепорт/респавн: переносим камеру сразу, без пролёта через полкарты.
        if (!pivotInitialized ||
            (rawPivot - smoothedPivot).sqrMagnitude > teleportSnapDistance * teleportSnapDistance)
        {
            SnapToPivot(rawPivot);
        }
        else if (pivotFollowSpeed > 0f && deltaTime > 0f)
        {
            // Один слой быстрого следования за целью: поворот от мыши от него не зависит.
            float pivotBlend = 1f - Mathf.Exp(-pivotFollowSpeed * deltaTime);
            smoothedPivot = Vector3.Lerp(smoothedPivot, rawPivot, pivotBlend);
        }
        else
        {
            smoothedPivot = rawPivot;
        }

        bool aiming = aimController != null && aimController.IsAiming;
        aimBlend = CameraRigMath.AdvanceBlend(aimBlend, aiming ? 1f : 0f, aimBlendSpeed, unscaledDeltaTime);

        Vector3 lookPoint = smoothedPivot + offset;
        Vector3 cameraPosition = CameraRigMath.OrbitPosition(
            smoothedPivot, currentHorizontalAngle, currentVerticalAngle, cameraDistance);

        // Параллельный сдвиг влево: персонаж правее центра, траектория магии видна.
        Vector3 shoulderShift = CameraRigMath.ShoulderShift(cameraPosition, lookPoint, aimShoulderOffset, aimBlend);
        cameraPosition += shoulderShift;
        lookPoint += shoulderShift;

        unclampedCameraPosition = cameraPosition;

        if (hasExternalLimit)
        {
            lastAppliedLimit = externalLimitDistance;
            cameraPosition = CameraRigMath.ApplyDistanceLimit(externalLimitAnchor, cameraPosition, externalLimitDistance);
        }
        else if (!float.IsInfinity(releaseLimitDistance))
        {
            float fullDistance = (cameraPosition - releaseLimitAnchor).magnitude;
            float blend = deltaTime > 0f
                ? 1f - Mathf.Exp(-Mathf.Max(1f, pivotFollowSpeed) * deltaTime)
                : 1f;
            releaseLimitDistance = Mathf.Lerp(releaseLimitDistance, fullDistance, blend);
            if (fullDistance - releaseLimitDistance < 0.01f)
            {
                releaseLimitDistance = float.PositiveInfinity;
            }
            else
            {
                cameraPosition = CameraRigMath.ApplyDistanceLimit(releaseLimitAnchor, cameraPosition, releaseLimitDistance);
            }
        }

        currentCameraPosition = cameraPosition;
        cameraTransform.position = cameraPosition;

        Vector3 lookDirection = lookPoint - cameraPosition;
        if (lookDirection.sqrMagnitude <= 0.000001f) return;

        Quaternion desiredRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
        if (!rotationInitialized || rotationSmoothTime <= 0f)
        {
            cameraTransform.rotation = desiredRotation;
            rotationInitialized = true;
        }
        else
        {
            float rotationBlend = deltaTime > 0f
                ? 1f - Mathf.Exp(-rotationSmoothTime * deltaTime)
                : 1f;
            cameraTransform.rotation = Quaternion.Slerp(cameraTransform.rotation, desiredRotation, rotationBlend);
        }
    }

    private void SnapToPivot(Vector3 pivot)
    {
        smoothedPivot = pivot;
        pivotInitialized = true;
        rotationInitialized = false;
        aimBlend = 0f;

        Vector3 lookPoint = smoothedPivot + offset;
        Vector3 cameraPosition = CameraRigMath.OrbitPosition(
            smoothedPivot, currentHorizontalAngle, currentVerticalAngle, cameraDistance);
        unclampedCameraPosition = cameraPosition;
        currentCameraPosition = cameraPosition;

        if (cameraTransform == null) return;

        cameraTransform.position = cameraPosition;
        Vector3 lookDirection = lookPoint - cameraPosition;
        if (lookDirection.sqrMagnitude > 0.000001f)
        {
            cameraTransform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            rotationInitialized = true;
        }
    }

    private void ResolveAimController()
    {
        if (aimController != null) return;

        Transform anchor = target != null ? target : transform;
        if (anchor != null)
        {
            aimController = anchor.GetComponentInParent<MagicAimController>();
            if (aimController == null && anchor.root != null)
                aimController = anchor.root.GetComponentInChildren<MagicAimController>(true);
        }

        if (aimController == null) aimController = GetComponentInParent<MagicAimController>();
    }

    /// <summary>
    /// Внешнее ограничение дистанции (прижим к земле). Baze сам применяет его к орбитальной
    /// позиции, не переписывая поворот рывком; при снятии лимита камера плавно возвращается.
    /// </summary>
    public void ApplyExternalDistanceLimit(float maxDistance)
    {
        ApplyExternalDistanceLimit(smoothedPivot, maxDistance);
    }

    public void ApplyExternalDistanceLimit(Vector3 anchor, float maxDistance)
    {
        if (maxDistance <= 0f || float.IsNaN(maxDistance) || float.IsInfinity(maxDistance))
        {
            ClearExternalDistanceLimit();
            return;
        }

        hasExternalLimit = true;
        externalLimitAnchor = anchor;
        externalLimitDistance = maxDistance;
        lastAppliedLimit = maxDistance;
        releaseLimitDistance = float.PositiveInfinity;
    }

    public void ClearExternalDistanceLimit()
    {
        if (!hasExternalLimit) return;

        hasExternalLimit = false;
        releaseLimitDistance = lastAppliedLimit > 0f ? lastAppliedLimit : float.PositiveInfinity;
        releaseLimitAnchor = externalLimitAnchor;
    }

    /// <summary>
    /// Применяет позицию после внешнего ограничения. По умолчанию поворот не переписывается
    /// (keepRotation = true): иначе камера дёргалась бы при каждом срабатывании клэмпа.
    /// </summary>
    public void ApplyClampedCameraPosition(Vector3 clampedPosition, bool keepRotation = true)
    {
        currentCameraPosition = clampedPosition;
        if (cameraTransform == null) return;

        cameraTransform.position = clampedPosition;
        if (keepRotation) return;

        Vector3 pivot = pivotInitialized
            ? smoothedPivot
            : (target != null ? target.position : clampedPosition);
        Vector3 lookDirection = pivot + offset - clampedPosition;
        if (lookDirection.sqrMagnitude <= 0.000001f) return;

        cameraTransform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
        rotationInitialized = true;
    }

    private void DisableLegacyFollower()
    {
        if (legacyFollowerDisabled) return;
        legacyFollowerDisabled = true;

        // FollowObjectView из старой сцены двигал контейнер в FixedUpdate и спорил с LateUpdate.
        FollowObjectView follower = GetComponent<FollowObjectView>();
        if (follower != null && follower.enabled) follower.enabled = false;
    }

    Vector3 CalculateCameraPosition(Vector3 pivot)
    {
        return CameraRigMath.OrbitPosition(pivot, currentHorizontalAngle, currentVerticalAngle, cameraDistance);
    }

    Vector3 AvoidObstacles(Vector3 targetPosition)
    {
        if (target == null) return targetPosition;

        Vector3 direction = targetPosition - target.position;
        float distance = direction.magnitude;

        // Проверяем, нет ли препятствий между камерой и персонажем
        RaycastHit hit;
        if (Physics.SphereCast(
            target.position + offset,
            obstacleCheckRadius,
            direction.normalized,
            out hit,
            distance,
            obstacleLayer))
        {
            // Если попали во что-то, кроме самого персонажа
            if (hit.collider.transform != target && !hit.collider.transform.IsChildOf(target))
            {
                // Возвращаем точку перед препятствием
                return hit.point - direction.normalized * 0.9f;
            }
        }

        return targetPosition;
    }

    public Transform Target => target;

    public Vector3 CurrentCameraPosition
    {
        get => currentCameraPosition;
        set => currentCameraPosition = value;
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        aimController = null;
    }

    void OnDrawGizmosSelected()
    {
        if (target != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(target.position + Vector3.up * 1.5f, CalculateCameraPosition(target.position));

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(target.position + Vector3.up * 1.5f, obstacleCheckRadius);
        }
    }
}
