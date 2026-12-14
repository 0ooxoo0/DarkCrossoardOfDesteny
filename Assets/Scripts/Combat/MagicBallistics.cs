using UnityEngine;

/// <summary>
/// Баллистика навесной магии. Одна и та же формула используется прицелом и снарядом:
/// предсказанная дуга физически совпадает с настоящей.
/// </summary>
public static class MagicBallistics
{
    /// <summary>
    /// Скорость вылета, при которой снаряд окажется в target ровно через flightTime.
    /// Решение точное: v = (delta - 0.5·g·t²) / t.
    /// </summary>
    public static Vector3 SolveLaunchVelocity(Vector3 start, Vector3 target, float flightTime, float gravity)
    {
        float time = Mathf.Max(0.05f, flightTime);
        float g = Mathf.Max(0.01f, gravity);
        Vector3 gravityVector = Vector3.down * g;
        Vector3 delta = target - start;
        return (delta - 0.5f * gravityVector * time * time) / time;
    }

    /// <summary>Позиция снаряда в момент времени time при начальной скорости velocity.</summary>
    public static Vector3 Evaluate(Vector3 start, Vector3 velocity, float gravity, float time)
    {
        float g = Mathf.Max(0f, gravity);
        return start + velocity * time + Vector3.down * (0.5f * g * time * time);
    }

    /// <summary>Высшая точка дуги над стартовой высотой. Нужна для читаемости прицела.</summary>
    public static float PeakHeight(Vector3 velocity, float gravity)
    {
        float g = Mathf.Max(0.01f, gravity);
        float up = Mathf.Max(0f, velocity.y);
        return up * up / (2f * g);
    }
}
