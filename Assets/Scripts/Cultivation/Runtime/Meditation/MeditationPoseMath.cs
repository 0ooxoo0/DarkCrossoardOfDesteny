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
