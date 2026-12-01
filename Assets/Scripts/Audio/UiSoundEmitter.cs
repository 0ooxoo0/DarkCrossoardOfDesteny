using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Наведение и клик по кнопке: ui.hover и ui.click.</summary>
[DisallowMultipleComponent]
public class UiSoundEmitter : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
{
    private const float HoverCooldown = 0.05f;
    private float lastHover = -10f;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (IsSuppressed()) return;
        if (!IsInteractable()) return;
        if (Time.unscaledTime - lastHover < HoverCooldown) return;

        lastHover = Time.unscaledTime;
        AudioService.EnsureExists().Play("ui.hover", 0.6f);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (IsSuppressed()) return;
        if (!IsInteractable()) return;

        AudioService.EnsureExists().Play("ui.click");
    }

    private bool IsSuppressed()
    {
        return GetComponentInParent<UiSoundSuppressor>() != null;
    }

    private bool IsInteractable()
    {
        Selectable selectable = GetComponent<Selectable>();
        return selectable == null || selectable.IsInteractable();
    }
}