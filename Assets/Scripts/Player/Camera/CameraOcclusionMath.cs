using UnityEngine;

/// <summary>Чистые расчёты камеры: земля, экранная маска и выбор рендерера.</summary>
public static class CameraOcclusionMath
{
    /// <summary>Считается ли попадание землёй: террейн, слой или верхняя нормаль.</summary>
    public static bool IsGround(
        bool isTerrainCollider,
        int layer,
        Vector3 hitNormal,
        LayerMask groundMask,
        float normalThreshold)
    {
        if (isTerrainCollider) return true;
        if ((groundMask.value & (1 << layer)) != 0) return true;
        return hitNormal.y >= normalThreshold;
    }

    /// <summary>Переводит пиксельную точку экрана в UV 0..1.</summary>
    public static Vector2 ScreenUV(Vector3 screenPoint, int screenWidth, int screenHeight)
    {
        return new Vector2(screenPoint.x / screenWidth, screenPoint.y / screenHeight);
    }

    /// <summary>Герой перед камерой (иначе эффект не нужен).</summary>
    public static bool IsInFront(Vector3 screenPoint)
    {
        return screenPoint.z > 0f;
    }

    /// <summary>Дистанция камеры с учётом земли и минимального приближения.</summary>
    public static float GroundSafeDistance(
        float idealDistance,
        float groundHitDistance,
        float clearance,
        float minDistance)
    {
        float lower = Mathf.Min(minDistance, idealDistance);
        return Mathf.Clamp(groundHitDistance - clearance, lower, idealDistance);
    }

    /// <summary>1 — пиксель ближе героя, 0 — дальше, 0.5 — на его глубине.</summary>
    public static float DepthMask(float heroDistance, float pixelDistance, float bias)
    {
        if (bias <= 0f) return pixelDistance <= heroDistance ? 1f : 0f;
        return Mathf.Clamp01((heroDistance + bias - pixelDistance) / (2f * bias));
    }

    /// <summary>Ближайший к точке попадания рендерер из кандидатов.</summary>
    public static Renderer PickClosestRenderer(Renderer[] candidates, Vector3 hitPoint)
    {
        Renderer best = null;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < candidates.Length; i++)
        {
            Renderer candidate = candidates[i];
            if (candidate == null) continue;

            float distance = candidate.bounds.SqrDistance(hitPoint);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }
}
