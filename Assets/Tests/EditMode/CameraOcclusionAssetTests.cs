using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class CameraOcclusionAssetTests
{
    private const string MaterialPath = "Assets/Shader/CameraOcclusionDissolve.mat";

    [Test]
    public void Shader_Exists()
    {
        Assert.IsNotNull(Shader.Find("Custom/CameraOcclusionDissolve"));
    }

    [Test]
    public void Material_UsesShader()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        Assert.IsNotNull(material);
        Assert.AreEqual("Custom/CameraOcclusionDissolve", material.shader.name);
    }

    [Test]
    public void Material_HasProperties()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        Assert.IsNotNull(material);
        Assert.IsTrue(material.HasProperty("_DissolveAmount"));
        Assert.IsTrue(material.HasProperty("_MainTex"));
        Assert.IsTrue(material.HasProperty("_BaseColor"));
        Assert.IsTrue(material.HasProperty("_NoiseTex"));
        Assert.IsTrue(material.HasProperty("_EdgeColor"));
    }
}
