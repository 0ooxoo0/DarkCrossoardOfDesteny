using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Обработчик TMP-ссылок Codex на тексте: при наведении (свободный курсор, Alt-режим
/// или открытая панель) показывает тултип статьи, по клику ЛКМ открывает «Библиотеку знаний».
/// В Locked-режиме боя ссылки не перехватывают курсор и ничего не делают.
/// </summary>
[DisallowMultipleComponent]
public class CodexLinkBinder : MonoBehaviour
{
    [SerializeField] private TMP_Text text;
    [SerializeField] private bool openOnClick = true;

    private Canvas cachedCanvas;
    private string hoveredId = string.Empty;

    public TMP_Text TargetText => text;
    public string HoveredId => hoveredId;
    public bool IsHoveringLink => !string.IsNullOrEmpty(hoveredId);

    /// <summary>Снимает префикс codex: (делегат к <see cref="CodexRichText.ResolveLinkId"/>).</summary>
    public static string ResolveLinkId(string linkId)
    {
        return CodexRichText.ResolveLinkId(linkId);
    }

    /// <summary>Вешает (или находит готовый) биндер на TMP-текст.</summary>
    public static CodexLinkBinder Attach(TMP_Text target)
    {
        if (target == null) return null;
        CodexLinkBinder binder = target.GetComponent<CodexLinkBinder>();
        if (binder == null) binder = target.gameObject.AddComponent<CodexLinkBinder>();
        binder.Bind(target);
        return binder;
    }

    public void Bind(TMP_Text target)
    {
        ClearHover();
        text = target;
        cachedCanvas = text != null ? text.GetComponentInParent<Canvas>() : null;
    }

    /// <summary>Курсор доступен для наведения: свободен, видим, Alt-режим или открыта панель.</summary>
    public static bool IsPointerAvailable()
    {
        if (HudPointerMode.IsActive) return true;
        if (Cursor.lockState != CursorLockMode.Locked) return true;
        if (Cursor.visible) return true;
        if (GameMenuController.Instance != null && GameMenuController.Instance.IsAnyPanelOpen) return true;
        return false;
    }

    private void OnEnable()
    {
        if (text == null) text = GetComponent<TMP_Text>();
        cachedCanvas = text != null ? text.GetComponentInParent<Canvas>() : null;
        hoveredId = string.Empty;
    }

    private void OnDisable()
    {
        ClearHover();
    }

    private void Update()
    {
        if (text == null) return;

        if (!IsPointerAvailable() || !text.gameObject.activeInHierarchy || !text.enabled)
        {
            ClearHover();
            return;
        }

        Vector2 mousePosition = ReadPointerPosition();
        Camera camera = null;
        if (cachedCanvas == null) cachedCanvas = text.GetComponentInParent<Canvas>();
        if (cachedCanvas != null && cachedCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            camera = cachedCanvas.worldCamera;

        int linkIndex = TMP_TextUtilities.FindIntersectingLink(text, mousePosition, camera);
        if (linkIndex < 0)
        {
            ClearHover();
            return;
        }

        TMP_LinkInfo linkInfo = text.textInfo.linkInfo[linkIndex];
        string rawLink = linkInfo.GetLinkID();
        string codexId = CodexRichText.ResolveLinkId(rawLink);
        if (string.IsNullOrEmpty(codexId))
        {
            ClearHover();
            return;
        }

        CodexDatabase database = CodexDatabase.Load();
        if (database == null || !database.TryGet(codexId, out CodexEntry entry))
        {
            ClearHover();
            return;
        }

        if (!string.Equals(hoveredId, codexId, StringComparison.OrdinalIgnoreCase))
        {
            hoveredId = codexId;
            CodexTooltipUI.Show(entry, mousePosition);
        }
        else
        {
            CodexTooltipUI.Follow(mousePosition);
        }

        if (openOnClick && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            string targetId = codexId;
            ClearHover();
            CodexPanelUI.Open(targetId);
        }
    }

    /// <summary>Сбрасывает текущее наведение и скрывает тултип (например, после смены текста).</summary>
    public void ClearHover()
    {
        if (string.IsNullOrEmpty(hoveredId)) return;
        hoveredId = string.Empty;
        CodexTooltipUI.Hide();
    }

    private static Vector2 ReadPointerPosition()
    {
        Mouse mouse = Mouse.current;
        return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
    }
}
