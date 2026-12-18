using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Тип объекта, который размещается вокруг старта в AutoMap.</summary>
public enum WorldContentKind
{
    MortalHerb,
    SpiritHerb,
    JadeRock,
    Tree,
    TrainingDummy,
    AlchemyStation,
    Altar
}

/// <summary>Одна точка размещения ресурса/манекена в мире.</summary>
public struct WorldContentPlacement
{
    public WorldContentKind Kind;
    public Vector3 Position;
    public float Yaw;
    public int Index;
}

/// <summary>
/// Чистый детерминированный планировщик размещения ресурсных узлов и манекенов
/// вокруг точки старта. Не зависит от сцены: рельеф/вода/склоны передаются делегатами,
/// поэтому легко покрывается EditMode-тестами.
/// </summary>
public static class WorldContentPlanner
{
    private const int MaxPlacementAttempts = 64;
    private const float GoldenAngleDegrees = 137.508f;

    public static List<WorldContentPlacement> Plan(Vector3 origin, WorldResourceConfig config,
        Func<float, float, float> sampleHeight,
        Func<float, float, float> sampleSlopeDegrees,
        float waterLevel,
        Func<float, float, bool> isExcluded = null)
    {
        var result = new List<WorldContentPlacement>();
        if (config == null || sampleHeight == null) return result;

        int slot = 0;

        AddGroup(result, origin, config, sampleHeight, sampleSlopeDegrees, waterLevel, isExcluded,
            WorldContentKind.MortalHerb, config.MortalHerbNodes,
            config.MinSpawnDistance, config.MaxSpawnDistance, 0f, config.MaxNodeSlopeDegrees, ref slot);

        AddGroup(result, origin, config, sampleHeight, sampleSlopeDegrees, waterLevel, isExcluded,
            WorldContentKind.SpiritHerb, config.SpiritHerbNodes,
            config.MinSpawnDistance, config.MaxSpawnDistance, 90f, config.MaxNodeSlopeDegrees, ref slot);

        AddGroup(result, origin, config, sampleHeight, sampleSlopeDegrees, waterLevel, isExcluded,
            WorldContentKind.JadeRock, config.JadeRockNodes,
            config.MinSpawnDistance, config.MaxSpawnDistance, 180f, config.MaxNodeSlopeDegrees, ref slot);

        AddGroup(result, origin, config, sampleHeight, sampleSlopeDegrees, waterLevel, isExcluded,
            WorldContentKind.Tree, config.TreeNodes,
            config.MinSpawnDistance, config.MaxSpawnDistance, 270f, config.MaxNodeSlopeDegrees, ref slot);

        AddGroup(result, origin, config, sampleHeight, sampleSlopeDegrees, waterLevel, isExcluded,
            WorldContentKind.TrainingDummy, config.TrainingDummies,
            config.DummyMinDistance, config.DummyMaxDistance, 45f, config.MaxNodeSlopeDegrees, ref slot);

        AddStation(result, origin, config, sampleHeight, sampleSlopeDegrees, waterLevel, isExcluded,
            WorldContentKind.AlchemyStation, config.AlchemyStationAngleDegrees, config.StationDistance, ref slot);

        AddStation(result, origin, config, sampleHeight, sampleSlopeDegrees, waterLevel, isExcluded,
            WorldContentKind.Altar, config.AltarAngleDegrees, config.StationDistance, ref slot);

        return result;
    }

    private static void AddStation(List<WorldContentPlacement> result, Vector3 origin, WorldResourceConfig config,
        Func<float, float, float> sampleHeight, Func<float, float, float> sampleSlopeDegrees,
        float waterLevel, Func<float, float, bool> isExcluded,
        WorldContentKind kind, float baseAngleDegrees, float distance, ref int slotCounter)
    {
        int slot = slotCounter++;
        float radius = Mathf.Max(0.5f, distance);

        for (int attempt = 0; attempt < MaxPlacementAttempts; attempt++)
        {
            // Станции стараемся держать на заданном угле, но при воде/склоне
            // детерминированно пробуем соседние направления.
            float angleDegrees = baseAngleDegrees + attempt * 19f;
            float radians = angleDegrees * Mathf.Deg2Rad;
            float x = origin.x + Mathf.Cos(radians) * radius;
            float z = origin.z + Mathf.Sin(radians) * radius;

            float height = sampleHeight(x, z);
            if (height < waterLevel + config.WaterMargin) continue;

            float slope = sampleSlopeDegrees != null ? sampleSlopeDegrees(x, z) : 0f;
            if (slope > config.MaxStationSlopeDegrees) continue;

            if (isExcluded != null && isExcluded(x, z)) continue;
            if (!IsFarEnough(result, x, z, config.MinSeparation)) continue;

            result.Add(new WorldContentPlacement
            {
                Kind = kind,
                Position = new Vector3(x, height, z),
                Yaw = angleDegrees + 180f,
                Index = 0
            });
            return;
        }
    }

    private static void AddGroup(List<WorldContentPlacement> result, Vector3 origin, WorldResourceConfig config,
        Func<float, float, float> sampleHeight, Func<float, float, float> sampleSlopeDegrees,
        float waterLevel, Func<float, float, bool> isExcluded,
        WorldContentKind kind, int count,
        float minDistance, float maxDistance, float baseAngleDegrees, float maxSlopeDegrees,
        ref int slotCounter)
    {
        if (count <= 0) return;

        float minDist = Mathf.Min(minDistance, maxDistance);
        float maxDist = Mathf.Max(minDistance, maxDistance);

        for (int index = 0; index < count; index++)
        {
            int slot = slotCounter++;
            for (int attempt = 0; attempt < MaxPlacementAttempts; attempt++)
            {
                float angleDegrees = baseAngleDegrees + slot * GoldenAngleDegrees + attempt * 53f;
                float fraction = Fraction(0.17f + slot * 0.6180339887f + attempt * 0.31f);
                float radius = Mathf.Lerp(minDist, maxDist, fraction);
                float radians = angleDegrees * Mathf.Deg2Rad;
                float x = origin.x + Mathf.Cos(radians) * radius;
                float z = origin.z + Mathf.Sin(radians) * radius;

                float height = sampleHeight(x, z);
                if (height < waterLevel + config.WaterMargin) continue;

                float slope = sampleSlopeDegrees != null ? sampleSlopeDegrees(x, z) : 0f;
                if (slope > maxSlopeDegrees) continue;

                if (isExcluded != null && isExcluded(x, z)) continue;
                if (!IsFarEnough(result, x, z, config.MinSeparation)) continue;

                result.Add(new WorldContentPlacement
                {
                    Kind = kind,
                    Position = new Vector3(x, height, z),
                    Yaw = angleDegrees + 180f,
                    Index = index
                });
                break;
            }
        }
    }

    private static bool IsFarEnough(List<WorldContentPlacement> placements, float x, float z, float minSeparation)
    {
        if (minSeparation <= 0f) return true;

        float sqrMin = minSeparation * minSeparation;
        for (int i = 0; i < placements.Count; i++)
        {
            float dx = placements[i].Position.x - x;
            float dz = placements[i].Position.z - z;
            if (dx * dx + dz * dz < sqrMin) return false;
        }
        return true;
    }

    private static float Fraction(float value)
    {
        return value - Mathf.Floor(value);
    }
}
