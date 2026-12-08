using System.Collections.Generic;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEngine;

public class RoadCorridorIndexTests
{
    [Test]
    public void EmptyIndex_DoesNotExclude()
    {
        RoadCorridorIndex index = RoadCorridorIndex.Empty;

        Assert.IsFalse(index.IsNearRoad(0f, 0f));
        Assert.IsFalse(index.IsNearRoad(100f, -50f));
    }

    [Test]
    public void BuildFromPoints_ExcludesPointsWithinRadius_AndKeepsOutsidePoints()
    {
        var points = new List<Vector3>
        {
            new Vector3(0f, 0f, 0f),
            new Vector3(100f, 0f, 0f)
        };

        RoadCorridorIndex index = RoadCorridorIndex.BuildFromPoints(points, 6f);

        Assert.IsTrue(index.IsNearRoad(50f, 0f));
        Assert.IsTrue(index.IsNearRoad(50f, 5.9f));
        Assert.IsFalse(index.IsNearRoad(50f, 6.1f));
        Assert.IsFalse(index.IsNearRoad(150f, 0f));
    }

    [Test]
    public void BuildFromPoints_UsesDistanceToSegment_NotOnlyEndpoints()
    {
        var points = new List<Vector3>
        {
            new Vector3(0f, 0f, 0f),
            new Vector3(10f, 0f, 0f),
            new Vector3(10f, 10f, 0f)
        };

        RoadCorridorIndex index = RoadCorridorIndex.BuildFromPoints(points, 2f);

        Assert.IsTrue(index.IsNearRoad(5f, 1.5f));
        Assert.IsTrue(index.IsNearRoad(10f, 5f));
        Assert.IsFalse(index.IsNearRoad(5f, 2.5f));
    }

    [Test]
    public void PredicateCombo_PoiOrRoad_IsDeterministic()
    {
        var points = new List<Vector3>
        {
            new Vector3(0f, 0f, 0f),
            new Vector3(20f, 0f, 0f)
        };
        RoadCorridorIndex index = RoadCorridorIndex.BuildFromPoints(points, 3f);

        bool IsPoi(float x, float z) { return x > 100f && x < 110f && z > 100f && z < 110f; }
        bool IsExcluded(float x, float z) { return IsPoi(x, z) || index.IsNearRoad(x, z); }

        Assert.IsTrue(IsExcluded(10f, 1f));   // road
        Assert.IsTrue(IsExcluded(105f, 105f)); // poi
        Assert.IsFalse(IsExcluded(10f, 10f));  // neither
        Assert.AreEqual(IsExcluded(10f, 1f), IsExcluded(10f, 1f));
    }

    [Test]
    public void StaticObstacleMap_RemoveChunkOwner_ClearsRoadOverlapButKeepsOtherObstacle()
    {
        StaticObstacleMap map = new StaticObstacleMap();
        int roadChunkOwner = map.CreateOwner();
        map.AddCircle(roadChunkOwner, 50f, 50f, 2f, 2f);
        int otherOwner = map.CreateOwner();
        map.AddCircle(otherOwner, 80f, 50f, 2f, 2f);

        Assert.IsTrue(map.Overlaps(50f, 50f, 0.5f));
        Assert.IsTrue(map.Overlaps(80f, 50f, 0.5f));

        map.ReleaseOwner(roadChunkOwner);

        Assert.IsFalse(map.Overlaps(50f, 50f, 0.5f));
        Assert.IsTrue(map.Overlaps(80f, 50f, 0.5f));
    }
}