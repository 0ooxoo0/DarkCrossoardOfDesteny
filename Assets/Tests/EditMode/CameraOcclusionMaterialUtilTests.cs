using NUnit.Framework;
using UnityEngine;

public class CameraOcclusionMaterialUtilTests
{
    [Test]
    public void CopyBaseLook_FromUrpLit()
    {
        Shader srcShader = Shader.Find("Universal Render Pipeline/Lit");
        Shader dstShader = Shader.Find("Custom/CameraOcclusionDissolve");
        Assert.IsNotNull(srcShader, "URP Lit не найден");
        Assert.IsNotNull(dstShader, "CameraOcclusionDissolve не найден");

        Material source = new Material(srcShader);
        Material target = new Material(dstShader);
        Texture2D texture = new Texture2D(2, 2);
        Color color = new Color(0.2f, 0.3f, 0.4f, 1f);
        source.SetTexture("_BaseMap", texture);
        source.SetColor("_BaseColor", color);

        CameraOcclusionMaterialUtil.CopyBaseLook(source, target);

        Assert.AreSame(texture, target.GetTexture("_MainTex"));
        AssertColor(color, target.GetColor("_BaseColor"));

        Object.DestroyImmediate(source);
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(texture);
    }

    [Test]
    public void CopyBaseLook_FromColorOnlyShader()
    {
        Shader srcShader = Shader.Find("Sprites/Default");
        Shader dstShader = Shader.Find("Custom/CameraOcclusionDissolve");
        Assert.IsNotNull(srcShader, "Sprites/Default не найден");
        Assert.IsNotNull(dstShader, "CameraOcclusionDissolve не найден");

        Material source = new Material(srcShader);
        Material target = new Material(dstShader);
        Texture2D texture = new Texture2D(2, 2);
        Color color = new Color(0.7f, 0.1f, 0.2f, 1f);
        source.SetTexture("_MainTex", texture);
        source.SetColor("_Color", color);

        CameraOcclusionMaterialUtil.CopyBaseLook(source, target);

        Assert.AreSame(texture, target.GetTexture("_MainTex"));
        AssertColor(color, target.GetColor("_BaseColor"));

        Object.DestroyImmediate(source);
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(texture);
    }

    private static void AssertColor(Color expected, Color actual)
    {
        Assert.AreEqual(expected.r, actual.r, 0.001f);
        Assert.AreEqual(expected.g, actual.g, 0.001f);
        Assert.AreEqual(expected.b, actual.b, 0.001f);
        Assert.AreEqual(expected.a, actual.a, 0.001f);
    }
}
