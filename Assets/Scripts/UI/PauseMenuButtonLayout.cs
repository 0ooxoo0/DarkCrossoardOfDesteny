using UnityEngine;

/// <summary>
/// Общая раскладка дополнительных кнопок меню паузы («Обучение», «Знамения»).
/// Координаты заданы в локальном пространстве контейнера PauseMenu/Кнопки (центр в 0,0)
/// и не пересекаются с основной сеткой кнопок 200×200 (x = -450..450, y = ±150).
/// </summary>
public static class PauseMenuButtonLayout
{
    public const float ButtonSize = 200f;
    public const float BackgroundWidth = 1820f;
    public const float BackgroundHeight = 980f;

    public static readonly Vector2 TutorialCenter = new Vector2(750f, 150f);
    public static readonly Vector2 RetentionCenter = new Vector2(750f, -150f);

    public static Rect CreateRect(Vector2 center)
    {
        return new Rect(center.x - ButtonSize * 0.5f, center.y - ButtonSize * 0.5f, ButtonSize, ButtonSize);
    }

    public static Rect GetTutorialRect()
    {
        return CreateRect(TutorialCenter);
    }

    public static Rect GetRetentionRect()
    {
        return CreateRect(RetentionCenter);
    }

    public static bool IsInsideBackground(Rect rect)
    {
        float halfWidth = BackgroundWidth * 0.5f;
        float halfHeight = BackgroundHeight * 0.5f;
        return rect.xMin >= -halfWidth && rect.xMax <= halfWidth &&
               rect.yMin >= -halfHeight && rect.yMax <= halfHeight;
    }

    /// <summary>Ставит кнопку в слот с единым размером 200×200.</summary>
    public static void Apply(RectTransform rect, Vector2 center)
    {
        if (rect == null) return;

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = center;
        rect.sizeDelta = new Vector2(ButtonSize, ButtonSize);
    }
}
