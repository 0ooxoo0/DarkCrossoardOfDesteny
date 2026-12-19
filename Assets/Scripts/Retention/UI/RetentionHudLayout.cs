using DarkCrossroad.World;
using UnityEngine;

/// <summary>
/// Чистая геометрия HUD-чипа «Знамения» относительно миникарты, которая рисуется IMGUI
/// в экранных пикселях. Позиция чипа в канвас-единицах пересчитывается от scaleFactor,
/// поэтому зазор под миникартой одинаков на любом разрешении.
/// </summary>
public static class RetentionHudLayout
{
    public const float ChipWidth = 360f;
    public const float ChipHeight = 92f;
    public const float ChipGapPixels = 8f;

    /// <summary>Позиция top-right якоря чипа в канвас-единицах для заданного scaleFactor.</summary>
    public static Vector2 ComputeAnchoredPosition(float canvasScale)
    {
        float scale = canvasScale <= 0.01f ? 1f : canvasScale;
        float topPixels = MapOverlayModel.MinimapMargin + MapOverlayModel.MinimapSize + ChipGapPixels;
        return new Vector2(-MapOverlayModel.MinimapMargin / scale, -topPixels / scale);
    }

    /// <summary>
    /// Масштаб Canvas по CanvasScaler (ScaleWithScreenSize, match 0.5):
    /// лог-интерполяция между относительным масштабом ширины и высоты.
    /// </summary>
    public static float CanvasScaleFor(float width, float height, float refWidth = 1920f, float refHeight = 1080f,
        float match = 0.5f)
    {
        if (width <= 0f) width = refWidth > 0f ? refWidth : 1920f;
        if (height <= 0f) height = refHeight > 0f ? refHeight : 1080f;
        if (refWidth <= 0f) refWidth = 1920f;
        if (refHeight <= 0f) refHeight = 1080f;

        float logWidth = Mathf.Log(width / refWidth, 2f);
        float logHeight = Mathf.Log(height / refHeight, 2f);
        float logWeighted = Mathf.Lerp(logWidth, logHeight, Mathf.Clamp01(match));
        float scale = Mathf.Pow(2f, logWeighted);
        return scale <= 0.01f ? 1f : scale;
    }
}
