using NUnit.Framework;
using UnityEngine;

/// <summary>Слой для объектов, которые камера может растворять.</summary>
public class CameraOccluderLayerTests
{
    [Test]
    public void CameraOccluderLayer_Exists()
    {
        Assert.GreaterOrEqual(
            LayerMask.NameToLayer("CameraOccluder"),
            0,
            "Слой CameraOccluder не создан в TagManager");
    }
}
