using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Кнопки, которые показываются рядом с полной картой мира.</summary>
    public enum MapOverlayButton
    {
        Inventory = 0,
        DaoSettings = 1,
        Close = 2
    }

    /// <summary>Прямоугольник и подпись кнопки полноэкранной карты (координаты IMGUI, сверху-слева).</summary>
    public struct MapOverlayButtonLayout
    {
        public MapOverlayButton Button;
        public string Label;
        public Rect Rect;
    }

    /// <summary>
    /// Чистая геометрия и хит-тесты карты/миникарты: без сцены и IMGUI, чтобы
    /// EditMode-тесты проверяли клики и раскладку кнопок.
    /// </summary>
    public static class MapOverlayModel
    {
        public const float MinimapMargin = 12f;
        public const float MinimapSize = 200f;
        public const float ButtonWidth = 220f;
        public const float ButtonHeight = 52f;
        public const float ButtonSpacing = 12f;
        public const int ButtonCount = 3;

        public static readonly string[] ButtonLabels = { "Инвентарь", "Настройки Дао", "Закрыть" };

        /// <summary>Прямоугольник миникарты в координатах IMGUI (начало сверху-слева).</summary>
        public static Rect MinimapRect(float screenWidth, float minimapSize = MinimapSize, float margin = MinimapMargin)
        {
            return new Rect(screenWidth - minimapSize - margin, margin, minimapSize, minimapSize);
        }

        /// <summary>
        /// Попадает ли курсор в миникарту. mouseScreenPosition — это Input.mousePosition
        /// (начало снизу-слева), поэтому Y переворачивается в систему IMGUI.
        /// </summary>
        public static bool IsPointerOverMinimap(Vector2 mouseScreenPosition, float screenWidth, float screenHeight,
            float minimapSize = MinimapSize, float margin = MinimapMargin)
        {
            float guiY = screenHeight - mouseScreenPosition.y;
            Rect rect = MinimapRect(screenWidth, minimapSize, margin);
            return rect.Contains(new Vector2(mouseScreenPosition.x, guiY));
        }

        /// <summary>Квадрат полной карты по центру экрана (IMGUI-координаты).</summary>
        public static Rect FullMapRect(float screenWidth, float screenHeight)
        {
            float side = Mathf.Min(screenWidth, screenHeight) - 48f;
            return new Rect((screenWidth - side) * 0.5f, (screenHeight - side) * 0.5f, side, side);
        }

        /// <summary>
        /// Кнопки «Инвентарь» / «Настройки Дао» / «Закрыть» столбцом рядом с картой:
        /// справа, если хватает места, иначе слева или поверх правого края карты.
        /// </summary>
        public static MapOverlayButtonLayout[] BuildFullMapButtons(float screenWidth, float screenHeight, Rect mapRect)
        {
            var layouts = new MapOverlayButtonLayout[ButtonCount];

            float x = mapRect.xMax + 20f;
            if (x + ButtonWidth > screenWidth - 12f)
                x = mapRect.x - 20f - ButtonWidth;
            if (x < 12f)
                x = Mathf.Max(12f, mapRect.xMax - ButtonWidth - 16f);

            float y = mapRect.y + 12f;
            for (int i = 0; i < ButtonCount; i++)
            {
                layouts[i] = new MapOverlayButtonLayout
                {
                    Button = (MapOverlayButton)i,
                    Label = ButtonLabels[i],
                    Rect = new Rect(x, y + i * (ButtonHeight + ButtonSpacing), ButtonWidth, ButtonHeight),
                };
            }

            return layouts;
        }

        public static string GetButtonLabel(MapOverlayButton button)
        {
            int index = Mathf.Clamp((int)button, 0, ButtonCount - 1);
            return ButtonLabels[index];
        }
    }
}
