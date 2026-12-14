using UnityEngine;

/// <summary>
/// Точка прицела из центра экрана. Общий код для AbilitySystem и демо-кастера.
/// Камеру берём через PlayerController.ResolveViewCamera: Camera.main в сцене выключен.
/// </summary>
public static class AimResolver
{
    private static readonly RaycastHit[] Buffer = new RaycastHit[24];
    private static Camera cachedViewCamera;
    private static float nextCameraRefresh;

    /// <summary>
    /// Камера прицела с кэшем: ResolveViewCamera при отсутствии MainCamera
    /// перебирает все камеры сцены, а прицел вызывается каждый кадр.
    /// </summary>
    private static Camera ResolveViewCamera()
    {
        if (cachedViewCamera != null &&
            cachedViewCamera.isActiveAndEnabled &&
            cachedViewCamera.targetTexture == null &&
            cachedViewCamera.cullingMask != 0)
        {
            return cachedViewCamera;
        }

        bool hadCamera = !ReferenceEquals(cachedViewCamera, null);
        cachedViewCamera = null;
        if (hadCamera) nextCameraRefresh = 0f;

        if (Time.unscaledTime < nextCameraRefresh) return null;

        nextCameraRefresh = Time.unscaledTime + 1f;
        cachedViewCamera = PlayerController.ResolveViewCamera();
        return cachedViewCamera;
    }

    /// <summary>
    /// Точка прицела из центра экрана. Дальность отсчитывается от персонажа,
    /// а не от камеры: иначе на третьем лице заклинания стабильно не долетали.
    /// hintFallback — направление, если камеры нет (тесты, сцены без камеры).
    /// </summary>
    public static Vector3 Resolve(Transform casterRoot, float range, LayerMask mask,
        float aimHeight, Vector3 hintFallback)
    {
        Vector3 casterPoint = casterRoot != null
            ? casterRoot.position + Vector3.up * aimHeight
            : Vector3.zero;

        if (casterRoot == null) return casterPoint;

        Camera cam = ResolveViewCamera();
        if (cam == null)
        {
            Vector3 fallbackDirection = hintFallback.sqrMagnitude > 0.0001f
                ? hintFallback.normalized
                : Vector3.forward;
            return ClampToRange(casterPoint + fallbackDirection * Mathf.Max(1f, range),
                casterPoint, range);
        }

        float cameraToCaster = Vector3.Distance(cam.transform.position, casterPoint);
        float maxDistance = Mathf.Max(1f, range + cameraToCaster + 0.5f);
        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        int count = Physics.RaycastNonAlloc(ray, Buffer, maxDistance, mask,
            QueryTriggerInteraction.Collide);

        // Не цепляем геометрию между камерой и персонажем: иначе стена за спиной
        // становится «целью», и прицел разворачивается назад.
        float minDistance = Mathf.Max(0f, cameraToCaster - 0.35f);

        float best = float.MaxValue;
        Vector3 point = ray.GetPoint(maxDistance);
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            Collider collider = Buffer[i].collider;
            if (collider == null) continue;
            if (Buffer[i].distance < minDistance) continue;

            // Свой коллайдер (модель персонажа) препятствием не считается:
            // слой игрока = 0, поэтому маска его не исключает.
            if (collider.transform.root == casterRoot) continue;

            IDamageable damageable = collider.GetComponentInParent<IDamageable>();
            if (damageable != null && damageable.IsDead) continue;

            // Небоевые триггеры (зоны квестов, вода, звук) не должны ловить прицел.
            if (damageable == null && collider.isTrigger) continue;

            if (Buffer[i].distance >= best) continue;

            best = Buffer[i].distance;
            point = Buffer[i].point;
            found = true;
        }

        // Ничего не задели — точка на максимальной дальности вдоль луча.
        if (!found) point = ray.GetPoint(maxDistance);

        return ClampToRange(point, casterPoint, range);
    }

    /// <summary>
    /// Точка вылета снаряда перед персонажем. Если впереди стена, точка
    /// прижимается к ней, чтобы снаряд не появлялся за стеной.
    /// </summary>
    public static Vector3 ResolveMuzzle(Transform caster, float aimHeight, float spawnDistance,
        LayerMask mask)
    {
        if (caster == null) return Vector3.zero;

        Vector3 origin = caster.position + Vector3.up * aimHeight;
        float distance = Mathf.Max(0f, spawnDistance);
        if (distance <= 0.0001f) return origin;

        Vector3 direction = caster.forward;
        int count = Physics.RaycastNonAlloc(origin, direction, Buffer, distance + 0.25f, mask,
            QueryTriggerInteraction.Ignore);

        float closest = distance;

        for (int i = 0; i < count; i++)
        {
            Collider collider = Buffer[i].collider;
            if (collider == null) continue;
            if (collider.transform.root == caster) continue;
            if (collider.isTrigger) continue;
            if (Buffer[i].distance >= closest) continue;

            closest = Mathf.Max(0f, Buffer[i].distance - 0.15f);
        }

        return origin + direction * closest;
    }

    /// <summary>Точка не должна оказаться дальше magicRange от персонажа.</summary>
    public static Vector3 ClampToRange(Vector3 point, Vector3 origin, float range)
    {
        float maxRange = Mathf.Max(0.1f, range);
        Vector3 offset = point - origin;
        if (offset.sqrMagnitude <= maxRange * maxRange) return point;
        return origin + offset.normalized * maxRange;
    }

    /// <summary>
    /// Прижимает точку к земле. Получателей урона (врагов) пропускает: прицел
    /// на враге всё равно должен показать область под ним, а не на его груди.
    /// </summary>
    public static Vector3 SnapToGround(Vector3 point, float probeHeight, LayerMask mask,
        Transform ignoreRoot)
    {
        TrySnapToGround(point, probeHeight, mask, ignoreRoot, out Vector3 result);
        return result;
    }

    /// <summary>Версия с признаком успеха: нужна для честного фолбэка зон в воздухе.</summary>
    public static bool TrySnapToGround(Vector3 point, float probeHeight, LayerMask mask,
        Transform ignoreRoot, out Vector3 result)
    {
        // Стартуем чуть выше точки и смотрим вниз. Так крыша/потолок над точкой
        // не перехватывает луч: в пещере прицел должен лечь на пол, а не на свод.
        float distance = Mathf.Max(1f, probeHeight);
        Vector3 origin = point + Vector3.up * 0.5f;

        int count = Physics.RaycastNonAlloc(origin, Vector3.down, Buffer, distance, mask,
            QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        result = point;

        for (int i = 0; i < count; i++)
        {
            Collider collider = Buffer[i].collider;
            if (collider == null) continue;

            if (ignoreRoot != null && collider.transform.root == ignoreRoot) continue;
            if (collider.GetComponentInParent<IDamageable>() != null) continue;
            if (Buffer[i].distance >= best) continue;

            best = Buffer[i].distance;
            result = Buffer[i].point;
        }

        return best < float.MaxValue;
    }
}
