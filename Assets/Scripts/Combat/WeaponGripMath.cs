using UnityEngine;

/// <summary>
/// Чистая математика хвата меча и хитбокса по лезвию: выравнивание модели
/// (ось лезвия и гарды) по кисти, позиционирование рукояти в ладони и
/// размещение коробки хитбокса вдоль острия. Не зависит от сцены — тестируется в EditMode.
/// </summary>
public static class WeaponGripMath
{
    public const float MinBladeLength = 0.05f;
    public const float MinBladeRadius = 0.01f;

    public static Vector3 ResolveBladeAxis(WeaponData weapon)
    {
        Vector3 axis = weapon != null ? weapon.bladeAxis : Vector3.zero;
        if (axis.sqrMagnitude < 0.0001f) return Vector3.up;
        return axis.normalized;
    }

    public static Vector3 ResolveGuardAxis(WeaponData weapon, Vector3 bladeAxis)
    {
        Vector3 guard = weapon != null ? weapon.guardAxis : Vector3.zero;
        if (guard.sqrMagnitude < 0.0001f) guard = Vector3.right;

        Vector3 projected = guard - bladeAxis * Vector3.Dot(guard, bladeAxis);
        if (projected.sqrMagnitude < 0.0001f)
        {
            projected = Vector3.Cross(bladeAxis, Vector3.forward);
            if (projected.sqrMagnitude < 0.0001f) projected = Vector3.Cross(bladeAxis, Vector3.right);
        }

        return projected.normalized;
    }

    public static Vector3 ComputeBladeCenterLocal(WeaponData weapon)
    {
        if (weapon == null) return Vector3.zero;
        Vector3 axis = ResolveBladeAxis(weapon);
        float length = Mathf.Max(MinBladeLength, weapon.bladeLength);
        return weapon.bladeBaseLocal + axis * (length * 0.5f) + weapon.hitboxLocalOffset;
    }

    public static Vector3 ComputeBladeTipLocal(WeaponData weapon)
    {
        if (weapon == null) return Vector3.zero;
        Vector3 axis = ResolveBladeAxis(weapon);
        float length = Mathf.Max(MinBladeLength, weapon.bladeLength);
        return weapon.bladeBaseLocal + axis * length + weapon.hitboxLocalOffset;
    }

    public static Vector3 ComputeHitboxSize(WeaponData weapon)
    {
        if (weapon == null) return new Vector3(0.15f, 0.15f, 1.2f);
        float diameter = Mathf.Max(MinBladeRadius, weapon.bladeRadius) * 2f;
        float length = Mathf.Max(MinBladeLength, weapon.bladeLength);
        return new Vector3(diameter, diameter, length);
    }

    /// <summary>Локальный поворот хитбокса: ось Z коробки смотрит вдоль лезвия модели.</summary>
    public static Quaternion ComputeHitboxLocalRotation(WeaponData weapon)
    {
        Vector3 axis = ResolveBladeAxis(weapon);
        return Quaternion.FromToRotation(Vector3.forward, axis);
    }

    /// <summary>
    /// Поворот модели в пространстве кисти: локальная ось лезвия смотрит вдоль
    /// handBladeDirection, ось гарды — вдоль handGuardDirection, плюс gripLocalEulerAngles.
    /// </summary>
    public static Quaternion ComputeGripRotation(WeaponData weapon, Vector3 handBladeDirection,
        Vector3 handGuardDirection)
    {
        if (weapon == null) return Quaternion.identity;

        Vector3 localBlade = ResolveBladeAxis(weapon);
        Vector3 localGuard = ResolveGuardAxis(weapon, localBlade);
        Vector3 localThird = Vector3.Cross(localGuard, localBlade);

        Vector3 targetBlade = handBladeDirection.sqrMagnitude > 0.0001f
            ? handBladeDirection.normalized
            : Vector3.forward;
        Vector3 targetGuard = handGuardDirection - targetBlade * Vector3.Dot(handGuardDirection, targetBlade);
        if (targetGuard.sqrMagnitude < 0.0001f)
        {
            targetGuard = Vector3.Cross(targetBlade, Vector3.up);
            if (targetGuard.sqrMagnitude < 0.0001f) targetGuard = Vector3.Cross(targetBlade, Vector3.right);
        }

        targetGuard.Normalize();
        Vector3 targetThird = Vector3.Cross(targetGuard, targetBlade);

        Quaternion localFrame = Quaternion.LookRotation(localThird, localBlade);
        Quaternion targetFrame = Quaternion.LookRotation(targetThird, targetBlade);
        Quaternion align = targetFrame * Quaternion.Inverse(localFrame);
        return align * Quaternion.Euler(weapon.gripLocalEulerAngles);
    }

    /// <summary>
    /// Итоговая локальная поза модели под кистью: точка gripPointLocal попадает
    /// в hand + gripLocalPosition, лезвие смотрит вдоль кисти.
    /// </summary>
    public static void ComputeModelPose(WeaponData weapon, Vector3 handBladeDirection,
        Vector3 handGuardDirection, out Vector3 localPosition, out Quaternion localRotation,
        out Vector3 localScale)
    {
        if (weapon == null)
        {
            localPosition = Vector3.zero;
            localRotation = Quaternion.identity;
            localScale = Vector3.one;
            return;
        }

        localRotation = ComputeGripRotation(weapon, handBladeDirection, handGuardDirection);
        localPosition = weapon.gripLocalPosition - localRotation * weapon.gripPointLocal;
        localScale = weapon.gripLocalScale.sqrMagnitude < 0.0001f ? Vector3.one : weapon.gripLocalScale;
    }

    /// <summary>
    /// Итоговая локальная поза модели под кистью, когда направления лезвия/гарды заданы
    /// в мировом пространстве (например, по костям Humanoid-рига). Перед расчётом
    /// переводит их в локальное пространство кисти, иначе поворот кисти/родителя
    /// накладывался бы на модель дважды.
    /// </summary>
    public static void ComputeModelPoseForHand(WeaponData weapon, Transform hand,
        Vector3 worldBladeDirection, Vector3 worldGuardDirection,
        out Vector3 localPosition, out Quaternion localRotation, out Vector3 localScale)
    {
        Vector3 localBlade = worldBladeDirection;
        Vector3 localGuard = worldGuardDirection;
        if (hand != null)
        {
            localBlade = hand.InverseTransformDirection(worldBladeDirection);
            localGuard = hand.InverseTransformDirection(worldGuardDirection);
        }

        ComputeModelPose(weapon, localBlade, localGuard, out localPosition, out localRotation, out localScale);
    }

    /// <summary>
    /// Оценка хвата/лезвия по bounds модели: длинная ось = ось лезвия,
    /// конец ближе к pivot — рукоять, дальний — острие.
    /// </summary>
    public static void EstimateFromBounds(Bounds bounds, out Vector3 bladeAxis,
        out Vector3 gripPoint, out Vector3 bladeBase, out float bladeLength)
    {
        Vector3 size = bounds.size;
        int axis = 0;
        if (size.y >= size.x && size.y >= size.z) axis = 1;
        else if (size.z >= size.x && size.z >= size.y) axis = 2;

        float minCoord = bounds.min[axis];
        float maxCoord = bounds.max[axis];
        bool pivotNearMin = Mathf.Abs(minCoord) <= Mathf.Abs(maxCoord);
        float handleEnd = pivotNearMin ? minCoord : maxCoord;
        float tipEnd = pivotNearMin ? maxCoord : minCoord;
        float sign = pivotNearMin ? 1f : -1f;
        float total = Mathf.Abs(tipEnd - handleEnd);

        Vector3 axisVector = Vector3.zero;
        axisVector[axis] = sign;
        bladeAxis = axisVector;

        gripPoint = bounds.center;
        gripPoint[axis] = handleEnd + sign * Mathf.Min(0.12f, total * 0.08f);

        bladeBase = bounds.center;
        bladeBase[axis] = handleEnd + sign * total * 0.28f;

        bladeLength = Mathf.Max(MinBladeLength, Mathf.Abs(tipEnd - bladeBase[axis]));
    }
}
