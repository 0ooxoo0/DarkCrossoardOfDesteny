using NUnit.Framework;
using UnityEngine;

public class CameraOcclusionMathTests
{
    [Test]
    public void IsGround_TerrainCollider_True()
    {
        Assert.IsTrue(CameraOcclusionMath.IsGround(true, 0, Vector3.right, 0, 0.7f));
    }

    [Test]
    public void IsGround_LayerInMask_True()
    {
        LayerMask mask = 1 << 18;
        Assert.IsTrue(CameraOcclusionMath.IsGround(false, 18, Vector3.right, mask, 0.7f));
    }

    [Test]
    public void IsGround_UpNormal_True()
    {
        Assert.IsTrue(CameraOcclusionMath.IsGround(false, 0, Vector3.up, 0, 0.7f));
    }

    [Test]
    public void IsGround_WallNormal_False()
    {
        Assert.IsFalse(CameraOcclusionMath.IsGround(false, 0, Vector3.right, 0, 0.7f));
    }

    [Test]
    public void GroundSafeDistance_ClampsToMinimum()
    {
        Assert.AreEqual(1.2f, CameraOcclusionMath.GroundSafeDistance(5f, 1f, 0.35f, 1.2f), 0.001f);
    }

    [Test]
    public void GroundSafeDistance_KeepsClearance()
    {
        Assert.AreEqual(2.65f, CameraOcclusionMath.GroundSafeDistance(5f, 3f, 0.35f, 1.2f), 0.001f);
    }

    [Test]
    public void GroundSafeDistance_DoesNotExceedIdeal()
    {
        Assert.AreEqual(0.8f, CameraOcclusionMath.GroundSafeDistance(0.8f, 0.4f, 0.35f, 1.2f), 0.001f);
    }

    [Test]
    public void DepthMask_Closer_One()
    {
        Assert.AreEqual(1f, CameraOcclusionMath.DepthMask(5f, 4f, 0.05f), 0.001f);
    }

    [Test]
    public void DepthMask_Farther_Zero()
    {
        Assert.AreEqual(0f, CameraOcclusionMath.DepthMask(5f, 6f, 0.05f), 0.001f);
    }

    [Test]
    public void DepthMask_Equal_Half()
    {
        Assert.AreEqual(0.5f, CameraOcclusionMath.DepthMask(5f, 5f, 0.05f), 0.001f);
    }

    [Test]
    public void ScreenUV_MapsCenter()
    {
        Vector2 uv = CameraOcclusionMath.ScreenUV(new Vector3(960f, 540f, 5f), 1920, 1080);
        Assert.AreEqual(0.5f, uv.x, 0.001f);
        Assert.AreEqual(0.5f, uv.y, 0.001f);
    }

    [Test]
    public void IsInFront_BehindCamera_False()
    {
        Assert.IsFalse(CameraOcclusionMath.IsInFront(new Vector3(0f, 0f, -1f)));
    }

    [Test]
    public void PickClosestRenderer_PicksHitChild()
    {
        GameObject a = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        a.transform.position = Vector3.zero;
        b.transform.position = new Vector3(10f, 0f, 0f);

        Renderer picked = CameraOcclusionMath.PickClosestRenderer(
            new[] { a.GetComponent<Renderer>(), b.GetComponent<Renderer>() },
            new Vector3(9.9f, 0f, 0f));

        Assert.AreSame(b.GetComponent<Renderer>(), picked);

        Object.DestroyImmediate(a);
        Object.DestroyImmediate(b);
    }
}
