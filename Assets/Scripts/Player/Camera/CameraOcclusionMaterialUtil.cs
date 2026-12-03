using UnityEngine;

/// <summary>Переносит базовый вид исходного материала в dissolve-материал.</summary>
public static class CameraOcclusionMaterialUtil
{
    /// <summary>Копирует основную текстуру и цвет, не трогая остальные свойства.</summary>
    public static void CopyBaseLook(Material source, Material target)
    {
        if (source == null || target == null) return;

        Texture texture = source.HasProperty("_BaseMap")
            ? source.GetTexture("_BaseMap")
            : source.HasProperty("_MainTex")
                ? source.GetTexture("_MainTex")
                : source.mainTexture;

        if (texture != null) target.SetTexture("_MainTex", texture);

        Color color = source.HasProperty("_BaseColor")
            ? source.GetColor("_BaseColor")
            : source.HasProperty("_Color")
                ? source.GetColor("_Color")
                : source.color;

        target.SetColor("_BaseColor", color);
    }
}
