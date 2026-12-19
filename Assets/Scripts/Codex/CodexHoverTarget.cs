using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Альтернатива TMP-ссылке для кнопок/строк/иконок: наведение показывает тултип
/// статьи Codex, клик ЛКМ открывает статью в «Библиотеке знаний».
/// </summary>
[DisallowMultipleComponent]
public class CodexHoverTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [SerializeField] private string codexId;
    [SerializeField] private bool openOnClick = true;

    public string CodexId => codexId;
    public bool IsHovered { get; private set; }

    public void Configure(string id)
    {
        codexId = CodexRichText.ResolveLinkId(id);
    }

    /// <summary>Прикрепляет/настраивает цель на объекте.</summary>
    public static CodexHoverTarget Attach(GameObject target, string id)
    {
        if (target == null) return null;
        CodexHoverTarget hover = target.GetComponent<CodexHoverTarget>();
        if (hover == null) hover = target.AddComponent<CodexHoverTarget>();
        hover.Configure(id);
        return hover;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        string id = CodexRichText.ResolveLinkId(codexId);
        if (string.IsNullOrEmpty(id)) return;
        if (!CodexLinkBinder.IsPointerAvailable() || !CodexLinkBinder.IsGameObjectOnTopLayer(gameObject))
            return;

        IsHovered = true;
        Vector2 position = eventData != null ? eventData.position : ReadPointerPosition();
        CodexTooltipUI.Show(id, position, gameObject);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!IsHovered) return;
        IsHovered = false;
        CodexTooltipUI.Hide();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!openOnClick) return;
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
        if (!CodexLinkBinder.IsGameObjectOnTopLayer(gameObject)) return;

        string id = CodexRichText.ResolveLinkId(codexId);
        if (string.IsNullOrEmpty(id)) return;

        IsHovered = false;
        CodexTooltipUI.Hide();
        CodexPanelUI.Open(id);
    }

    private void Update()
    {
        if (!IsHovered) return;
        if (!CodexLinkBinder.IsPointerAvailable() || !CodexLinkBinder.IsGameObjectOnTopLayer(gameObject))
        {
            IsHovered = false;
            CodexTooltipUI.Hide();
            return;
        }
        CodexTooltipUI.Follow(ReadPointerPosition());
    }

    private void OnDisable()
    {
        if (!IsHovered) return;
        IsHovered = false;
        CodexTooltipUI.Hide();
    }

    private static Vector2 ReadPointerPosition()
    {
        Mouse mouse = Mouse.current;
        return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
    }
}
