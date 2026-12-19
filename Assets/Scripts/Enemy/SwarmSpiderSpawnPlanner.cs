using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Параметры скрытых зон и групп пауков. Передаётся в чистый планировщик
/// <see cref="SwarmSpiderSpawnPlanner"/> без привязки к сцене.
/// </summary>
public sealed class SwarmSpiderSpawnSettings
{
    public float MinDistance = 16f;
    public float MaxDistance = 35f;
    /// <summary>Минимальный угол от горизонтального направления камеры: ближе — считается полем зрения.</summary>
    public float MinViewAngleDegrees = 80f;
    public float MaxSlopeDegrees = 30f;
    public float WaterMargin = 0.5f;
    public int GroupSizeMin = 2;
    public int GroupSizeMax = 4;
    public float GroupSpreadMin = 1.5f;
    public float GroupSpreadMax = 3f;
    public float SafeZoneRadius = 14f;
    public int AnchorAttempts = 48;
    public int MemberAttempts = 16;
}

/// <summary>
/// Чистая логика выбора скрытых зон и групп пауков: без сцены, физики и Unity Random.
/// Рельеф, вода, склон, дороги/POI передаются делегатами, поэтому покрывается EditMode-тестами.
/// </summary>
public static class SwarmSpiderSpawnPlanner
{
    /// <summary>Точка вне текущего конуса обзора камеры (сбоку/сзади; угол от forward ≥ minAngle).</summary>
    public static bool IsHiddenFromView(Vector3 playerPosition, Vector3 point, Vector3 viewForward,
        float minViewAngleDegrees)
    {
        Vector3 toPoint = point - playerPosition;
        toPoint.y = 0f;

        Vector3 forward = viewForward;
        forward.y = 0f;

        if (toPoint.sqrMagnitude < 0.0001f) return false;
        if (forward.sqrMagnitude < 0.0001f) return true;

        float angle = Vector3.Angle(forward, toPoint);
        float minAngle = Mathf.Clamp(minViewAngleDegrees, 0f, 179f);
        return angle >= minAngle;
    }

    /// <summary>Проверка пригодности точки: не вода, не крутой склон, не дорога/POI.</summary>
    public static bool IsValidPoint(float x, float z, float height, float slopeDegrees, float waterLevel,
        SwarmSpiderSpawnSettings settings, Func<float, float, bool> isExcluded)
    {
        if (settings == null) return false;
        if (height < waterLevel + Mathf.Max(0f, settings.WaterMargin)) return false;
        if (slopeDegrees > Mathf.Max(0f, settings.MaxSlopeDegrees)) return false;
        if (isExcluded != null && isExcluded(x, z)) return false;
        return true;
    }

    public static bool CanSpawnGroup(int aliveCount, int activeGroups, int maxAlive, int maxGroups)
    {
        return aliveCount < Mathf.Max(1, maxAlive) && activeGroups < Mathf.Max(1, maxGroups);
    }

    /// <summary>
    /// Урезает размер группы под остаток лимита живых пауков. Группы бывают только
    /// 2–4 особи: если свободных слотов меньше минимума — 0 (ждать освобождения слотов).
    /// </summary>
    public static int ClampGroupSize(int rolled, int aliveCount, int maxAlive, int groupSizeMin)
    {
        int capacity = Mathf.Max(0, maxAlive - aliveCount);
        int minSize = Mathf.Max(2, groupSizeMin);
        if (capacity < minSize) return 0;

        return Mathf.Clamp(rolled, minSize, capacity);
    }

    /// <summary>Точка внутри запретной зоны спавна (безопасная зона Алтаря/старта).</summary>
    public static bool IsInsideSafeZone(float x, float z, IReadOnlyList<Vector3> safeZones, float radius)
    {
        if (safeZones == null || radius <= 0f) return false;
        float radiusSqr = radius * radius;
        for (int i = 0; i < safeZones.Count; i++)
        {
            float dx = safeZones[i].x - x;
            float dz = safeZones[i].z - z;
            if (dx * dx + dz * dz < radiusSqr) return true;
        }

        return false;
    }

    public static float RollGroupInterval(float minSeconds, float maxSeconds, Random rng)
    {
        float min = Mathf.Max(0.05f, Mathf.Min(minSeconds, maxSeconds));
        float max = Mathf.Max(min, Mathf.Max(minSeconds, maxSeconds));
        if (rng == null) return min;
        return min + (float)rng.NextDouble() * (max - min);
    }

    public static bool TryFindAnchor(Vector3 playerPosition, Vector3 viewForward,
        SwarmSpiderSpawnSettings settings,
        Func<float, float, float> sampleHeight,
        Func<float, float, float> sampleSlopeDegrees,
        float waterLevel,
        Func<float, float, bool> isExcluded,
        Random rng,
        out Vector3 anchor,
        IReadOnlyList<Vector3> safeZones = null)
    {
        anchor = default;
        if (settings == null || sampleHeight == null || rng == null) return false;

        float minDistance = Mathf.Max(0.5f, Mathf.Min(settings.MinDistance, settings.MaxDistance));
        float maxDistance = Mathf.Max(minDistance, Mathf.Max(settings.MinDistance, settings.MaxDistance));
        int attempts = Mathf.Max(1, settings.AnchorAttempts);

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            float angle = (float)rng.NextDouble() * 360f;
            float distance = minDistance + (float)rng.NextDouble() * (maxDistance - minDistance);
            float radians = angle * Mathf.Deg2Rad;
            float x = playerPosition.x + Mathf.Cos(radians) * distance;
            float z = playerPosition.z + Mathf.Sin(radians) * distance;
            float height = sampleHeight(x, z);
            float slope = sampleSlopeDegrees != null ? sampleSlopeDegrees(x, z) : 0f;

            Vector3 candidate = new Vector3(x, height, z);
            if (!IsHiddenFromView(playerPosition, candidate, viewForward, settings.MinViewAngleDegrees))
                continue;
            if (!IsValidPoint(x, z, height, slope, waterLevel, settings, isExcluded))
                continue;
            if (IsInsideSafeZone(x, z, safeZones, settings.SafeZoneRadius))
                continue;

            anchor = candidate;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Планирует группу из 2–4 пауков вокруг скрытого якоря на расстоянии 16–35 м от игрока.
    /// Точки группы лежат в радиусе spread от якоря и тоже проходят проверку рельефа/вида.
    /// </summary>
    public static bool TryPlanGroup(Vector3 playerPosition, Vector3 viewForward,
        SwarmSpiderSpawnSettings settings,
        Func<float, float, float> sampleHeight,
        Func<float, float, float> sampleSlopeDegrees,
        float waterLevel,
        Func<float, float, bool> isExcluded,
        Random rng,
        out Vector3 anchor,
        List<Vector3> positions,
        IReadOnlyList<Vector3> safeZones = null)
    {
        anchor = default;
        positions?.Clear();
        if (positions == null) return false;
        if (!TryFindAnchor(playerPosition, viewForward, settings, sampleHeight, sampleSlopeDegrees,
                waterLevel, isExcluded, rng, out anchor, safeZones))
            return false;

        int minSize = Mathf.Max(2, settings.GroupSizeMin);
        int maxSize = Mathf.Max(minSize, settings.GroupSizeMax);
        int count = minSize + rng.Next(maxSize - minSize + 1);

        positions.Add(anchor);

        float spreadMin = Mathf.Max(0f, Mathf.Min(settings.GroupSpreadMin, settings.GroupSpreadMax));
        float spreadMax = Mathf.Max(spreadMin, Mathf.Max(settings.GroupSpreadMin, settings.GroupSpreadMax));
        int memberAttempts = Mathf.Max(1, settings.MemberAttempts);

        for (int index = 1; index < count; index++)
        {
            Vector3 member = anchor;
            bool placed = false;

            for (int attempt = 0; attempt < memberAttempts; attempt++)
            {
                float angle = (float)rng.NextDouble() * 360f;
                float radius = spreadMin + (float)rng.NextDouble() * (spreadMax - spreadMin);
                float radians = angle * Mathf.Deg2Rad;
                float x = anchor.x + Mathf.Cos(radians) * radius;
                float z = anchor.z + Mathf.Sin(radians) * radius;
                float height = sampleHeight(x, z);
                float slope = sampleSlopeDegrees != null ? sampleSlopeDegrees(x, z) : 0f;

                Vector3 candidate = new Vector3(x, height, z);
                if (!IsHiddenFromView(playerPosition, candidate, viewForward, settings.MinViewAngleDegrees))
                    continue;
                if (!IsValidPoint(x, z, height, slope, waterLevel, settings, isExcluded))
                    continue;
                if (IsInsideSafeZone(x, z, safeZones, settings.SafeZoneRadius))
                    continue;

                Vector3 flat = candidate - anchor;
                flat.y = 0f;
                if (flat.sqrMagnitude < 0.04f) continue;

                member = candidate;
                placed = true;
                break;
            }

            // Если соседние точки все непригодны (вода/склон/дорога) — ставим у якоря.
            positions.Add(placed ? member : anchor);
        }

        return true;
    }
}
