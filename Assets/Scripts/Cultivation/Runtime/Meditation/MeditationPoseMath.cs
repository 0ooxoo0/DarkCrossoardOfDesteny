using UnityEngine;

/// <summary>
/// Чистая математика позы медитации (лотос): направления бёдер/голеней/стоп/рук
/// в локальных осях персонажа (x = вправо, y = вверх, z = вперёд), углы,
/// посадка таза на землю, плавность веса и дыхание. Покрывается EditMode-тестами.
/// </summary>
public static class MeditationPoseMath
{
    public const float BlendInSpeed = 3.5f;
    public const float BlendOutSpeed = 4.0f;
    public const float BreathFrequencyHz = 0.18f;
    public const float HipGroundClearance = 0.035f;
    public const float HipMinHeightAboveGround = 0.20f;

    public const float BreathSpineDegrees = 1.4f;
    public const float BreathChestDegrees = 1.0f;
    public const float BreathHeadDegrees = 0.6f;

    // Детерминированная лотос-поза (целевые точки в локальных осях персонажа:
    // x — вправо, y — вверх от земли, z — вперёд). Геометрия подобрана под
    // пропорции BaseMale (бедро ~0.51 м, голень ~0.42 м, бёдра ±0.17 м).
    public const float LotusSeatHeight = 0.24f;
    public const float AnkleHeight = 0.085f;
    public const float AnkleCrossX = 0.0f;
    public const float LeftAnkleForward = 0.17f;
    public const float RightAnkleForward = 0.19f;
    public const float HandHeight = 0.30f;
    public const float HandOutward = 0.26f;
    public const float HandForward = 0.35f;

    public const float HipLeanDegrees = 4f;
    public const float SpineLeanDegrees = 3f;
    public const float ChestLeanDegrees = 1f;
    public const float NeckLeanDegrees = -2f;
    public const float HeadLeanDegrees = -2f;

    /// <summary>Целевое смещение стопы от центра площадки (стопы скрещены перед тазом).</summary>
    public static Vector3 AnkleTargetOffset(bool left)
    {
        float cross = AnkleCrossX * (left ? -1f : 1f);
        return new Vector3(cross, AnkleHeight, left ? LeftAnkleForward : RightAnkleForward);
    }

    /// <summary>Целевое смещение кисти: около колена, ладонь на бедре/мудра.</summary>
    public static Vector3 HandTargetOffset(bool left)
    {
        return new Vector3(left ? -HandOutward : HandOutward, HandHeight, HandForward);
    }

    /// <summary>Полюс колена: колени разведены в стороны-вперёд и чуть вверх.</summary>
    public static Vector3 KneePole(bool left)
    {
        float sign = left ? -1f : 1f;
        return new Vector3(sign, 0.35f, 0.1f).normalized;
    }

    /// <summary>Полюс локтя: локти чуть согнуты и разведены наружу/назад.</summary>
    public static Vector3 ElbowPole(bool left)
    {
        float sign = left ? -1f : 1f;
        return new Vector3(sign, -0.2f, -0.4f).normalized;
    }

    /// <summary>Ограничивает цель двухзвенной цепи достижимой дальностью (чуть меньше полного выпрямления).</summary>
    public static Vector3 ClampTwoBoneTarget(Vector3 root, Vector3 target, float upperLength, float lowerLength)
    {
        float upper = Mathf.Max(0.001f, upperLength);
        float lower = Mathf.Max(0.001f, lowerLength);
        Vector3 toTarget = target - root;
        float distance = toTarget.magnitude;
        float maxReach = Mathf.Max(0.002f, upper + lower - 0.002f);
        float minReach = Mathf.Max(0.001f, Mathf.Abs(upper - lower) + 0.001f);
        if (distance < 0.0001f) return root + Vector3.down * minReach;
        float clamped = Mathf.Clamp(distance, minReach, maxReach);
        return root + toTarget * (clamped / distance);
    }

    /// <summary>
    /// Двухзвенная IK-решатель: возвращает позицию колена/локтя (joint) между
    /// корнем цепи и достижимой целью, с изгибом в сторону poleDirection (в мире).
    /// </summary>
    public static Vector3 SolveTwoBoneJoint(Vector3 root, Vector3 target, Vector3 poleDirection,
        float upperLength, float lowerLength)
    {
        float upper = Mathf.Max(0.001f, upperLength);
        float lower = Mathf.Max(0.001f, lowerLength);
        Vector3 end = ClampTwoBoneTarget(root, target, upper, lower);
        Vector3 toEnd = end - root;
        float distance = toEnd.magnitude;
        if (distance < 0.0001f) return root + Vector3.up * upper;

        Vector3 direction = toEnd / distance;
        float along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));

        Vector3 pole = poleDirection - direction * Vector3.Dot(poleDirection, direction);
        if (pole.sqrMagnitude < 0.000001f)
        {
            pole = Vector3.Cross(direction, Vector3.up);
            if (pole.sqrMagnitude < 0.000001f) pole = Vector3.Cross(direction, Vector3.right);
        }

        pole.Normalize();
        return root + direction * along + pole * height;
    }

    /// <summary>Плавный вес позы 0..1 к цели (без накопления).</summary>
    public static float AdvanceWeight(float current, float target, float deltaTime, float speed)
    {
        return Mathf.MoveTowards(current, target, Mathf.Max(0f, speed) * Mathf.Max(0f, deltaTime));
    }

    /// <summary>Синус дыхания: период ~5.56 с (0.18 Гц).</summary>
    public static float ComputeBreathAngle(float unscaledTime)
    {
        return Mathf.Sin(unscaledTime * Mathf.PI * 2f * BreathFrequencyHz);
    }

    /// <summary>Бедро: сгиб вперёд + разворот наружу (колени разведены в стороны).</summary>
    public static Vector3 ThighDirection(bool left)
    {
        float sign = left ? -1f : 1f;
        return new Vector3(0.72f * sign, -0.22f, 0.62f).normalized;
    }

    /// <summary>Голень: сгиб колена внутрь к противоположному бедру (стопа уходит к центру).</summary>
    public static Vector3 ShinDirection(bool left)
    {
        float sign = left ? -1f : 1f;
        return new Vector3(-0.88f * sign, -0.32f, -0.10f).normalized;
    }

    /// <summary>Стопа: укладывается на противоположное бедро носком внутрь/вперёд.</summary>
    public static Vector3 FootDirection(bool left)
    {
        float sign = left ? -1f : 1f;
        return new Vector3(-0.78f * sign, -0.15f, 0.50f).normalized;
    }

    /// <summary>Плечо: опущено вдоль тела, чуть вперёд и наружу.</summary>
    public static Vector3 UpperArmDirection(bool left)
    {
        float sign = left ? -1f : 1f;
        return new Vector3(0.15f * sign, -0.90f, 0.32f).normalized;
    }

    /// <summary>Предплечье: локти согнуты (~58°), кисти у колен/перед собой ладонями вверх.</summary>
    public static Vector3 LowerArmDirection(bool left)
    {
        float sign = left ? -1f : 1f;
        return new Vector3(-0.30f * sign, -0.30f, 0.90f).normalized;
    }

    /// <summary>Переводит локальное направление (right/up/forward) в мировое по осям персонажа.</summary>
    public static Vector3 ToWorldDirection(Vector3 localDirection, Transform basis)
    {
        if (basis == null) return localDirection.normalized;
        Vector3 world = basis.right * localDirection.x + basis.up * localDirection.y +
                        basis.forward * localDirection.z;
        return world.sqrMagnitude > 0.000001f ? world.normalized : basis.forward;
    }

    /// <summary>Угол между направлениями бедра и голени (0 — прямая нога, 130+ — сложенный лотос).</summary>
    public static float KneeAngleDegrees(Vector3 thighDirection, Vector3 shinDirection)
    {
        if (thighDirection.sqrMagnitude < 0.000001f || shinDirection.sqrMagnitude < 0.000001f) return 0f;
        return Vector3.Angle(thighDirection, shinDirection);
    }

    /// <summary>Угол между направлениями плеча и предплечья (0 — прямая рука, 60 — согнутый локоть).</summary>
    public static float ElbowAngleDegrees(Vector3 upperArmDirection, Vector3 lowerArmDirection)
    {
        if (upperArmDirection.sqrMagnitude < 0.000001f || lowerArmDirection.sqrMagnitude < 0.000001f) return 0f;
        return Vector3.Angle(upperArmDirection, lowerArmDirection);
    }

    /// <summary>Смещение таза по вертикали (world Y), чтобы самая низкая кость была на groundY + clearance.</summary>
    public static float ComputeSeatDrop(float minBoneWorldY, float groundY, float clearance = HipGroundClearance)
    {
        return groundY + Mathf.Max(0f, clearance) - minBoneWorldY;
    }

    /// <summary>Не позволяет тазу провалиться ниже минимальной высоты над землёй.</summary>
    public static float ClampSeatDropForHipHeight(float seatDrop, float currentHipWorldY, float groundY,
        float minHipHeight = HipMinHeightAboveGround)
    {
        float minHipY = groundY + Mathf.Max(0f, minHipHeight);
        float resultingHipY = currentHipWorldY + seatDrop;
        if (resultingHipY >= minHipY) return seatDrop;
        return seatDrop + (minHipY - resultingHipY);
    }

    /// <summary>Длительность плавного входа/выхода при заданной скорости (для справки/тестов).</summary>
    public static float BlendDuration(float speed)
    {
        return speed > 0.0001f ? 1f / speed : 0f;
    }
}
