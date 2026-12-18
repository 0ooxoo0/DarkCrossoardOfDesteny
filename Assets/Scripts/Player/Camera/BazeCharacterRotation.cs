using UnityEngine;

public class BazeCharacterRotation : MonoBehaviour
{
    [Header("Camera Settings")]
    [SerializeField] private float sensitivity = 1.5f;
    [Tooltip("Скорость сглаживания позиции камеры, 1/с. Больше — отзывчивее и жёстче.")]
    [SerializeField, Min(0f)] private float smoothTime = 10f;
    [Tooltip("Скорость сглаживания поворота камеры, 1/с. Поворот тоже должен сглаживаться, иначе наклон камеры дрожит от микродвижений цели.")]
    [SerializeField, Min(0f)] private float rotationSmoothTime = 18f;
    [Tooltip("Если цель сместилась дальше этого расстояния за кадр (телепорт/респавн), камера переносится мгновенно.")]
    [SerializeField, Min(1f)] private float teleportSnapDistance = 15f;
    [SerializeField] private float cameraDistance = 5f;
    [SerializeField] private float minVerticalAngle = -60f;
    [SerializeField] private float maxVerticalAngle = 80f;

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

    // Плавное движение
    private Vector3 currentCameraPosition;
    private Vector3 smoothedPivot;
    private bool pivotInitialized;
    private bool rotationInitialized;

    void Start()
    {
        // Настройка курсора
        //MenuSystem.Instance.moustrue();

        // Инициализация позиции камеры
        if (cameraTransform != null)
        {
            currentCameraPosition = cameraTransform.position;
        }

        // Автоматическое назначение цели, если не задано
        if (target == null)
        {
            target = transform.parent;
        }

        if (target != null)
        {
            smoothedPivot = target.position;
            pivotInitialized = true;
        }
    }

    void LateUpdate()
    {
        if (target == null || cameraTransform == null) return;

        // Получение ввода мыши
        float mouseX = Input.GetAxis("Mouse X");
        float mouseY = Input.GetAxis("Mouse Y");

        // Обновление углов
        currentHorizontalAngle += mouseX * sensitivity;
        currentVerticalAngle -= mouseY * sensitivity;
        currentVerticalAngle = Mathf.Clamp(currentVerticalAngle, minVerticalAngle, maxVerticalAngle);

        float deltaTime = Time.deltaTime;
        Vector3 rawPivot = target.position;

        // Телепорт/респавн: переносим камеру сразу, без пролёта через полкарты.
        if (!pivotInitialized ||
            (rawPivot - smoothedPivot).sqrMagnitude > teleportSnapDistance * teleportSnapDistance)
        {
            smoothedPivot = rawPivot;
            pivotInitialized = true;
            rotationInitialized = false;
            currentCameraPosition = CalculateCameraPosition(smoothedPivot);
            cameraTransform.position = currentCameraPosition;
        }

        // Плавное перемещение камеры и точки, на которую она смотрит.
        // Экспоненциальное сглаживание зависит только от реального dt, а не от его
        // произведения на smoothTime: на просадках FPS камера не становится вязкой
        // и не дёргается из-за скачущего шага сглаживания.
        float blend = smoothTime > 0f
            ? 1f - Mathf.Exp(-smoothTime * deltaTime)
            : 1f;

        smoothedPivot = Vector3.Lerp(smoothedPivot, rawPivot, blend);
        Vector3 idealCameraPosition = CalculateCameraPosition(smoothedPivot);
        currentCameraPosition = Vector3.Lerp(currentCameraPosition, idealCameraPosition, blend);
        cameraTransform.position = currentCameraPosition;

        // Поворот считается по сглаженной точке, а не по «сырому» transform цели:
        // микроколебания физики больше не передаются в наклон камеры.
        Vector3 lookPoint = smoothedPivot + offset;
        Vector3 lookDirection = lookPoint - currentCameraPosition;
        if (lookDirection.sqrMagnitude > 0.000001f)
        {
            Quaternion desiredRotation = Quaternion.LookRotation(lookDirection, Vector3.up);
            if (!rotationInitialized)
            {
                cameraTransform.rotation = desiredRotation;
                rotationInitialized = true;
            }
            else
            {
                float rotationBlend = rotationSmoothTime > 0f
                    ? 1f - Mathf.Exp(-rotationSmoothTime * deltaTime)
                    : 1f;
                cameraTransform.rotation = Quaternion.Slerp(cameraTransform.rotation, desiredRotation, rotationBlend);
            }
        }
    }

    /// <summary>
    /// Применяет позицию после внешнего ограничения (например, прижима к земле)
    /// и сразу пересчитывает поворот под неё, чтобы кадр не дёргался.
    /// </summary>
    public void ApplyClampedCameraPosition(Vector3 clampedPosition)
    {
        currentCameraPosition = clampedPosition;
        if (cameraTransform == null) return;

        cameraTransform.position = clampedPosition;

        Vector3 pivot = pivotInitialized
            ? smoothedPivot
            : (target != null ? target.position : clampedPosition);
        Vector3 lookDirection = pivot + offset - clampedPosition;
        if (lookDirection.sqrMagnitude <= 0.000001f) return;

        cameraTransform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);
        rotationInitialized = true;
    }

    Vector3 CalculateCameraPosition(Vector3 pivot)
    {
        // Преобразуем углы в направление
        float horizontalRad = currentHorizontalAngle * Mathf.Deg2Rad;
        float verticalRad = currentVerticalAngle * Mathf.Deg2Rad;

        // Расчет позиции камеры в сферических координатах
        float x = cameraDistance * Mathf.Cos(verticalRad) * Mathf.Sin(horizontalRad);
        float y = cameraDistance * Mathf.Sin(verticalRad);
        float z = cameraDistance * Mathf.Cos(verticalRad) * Mathf.Cos(horizontalRad);

        return pivot + new Vector3(x, y + 1.5f, z); // 1.5f - высота от земли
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