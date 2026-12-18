using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// ScrollRect с плавной прокруткой колёсиком мыши. Штатный OnScroll двигает
/// контент рывком на один тик; здесь накапливается целевая позиция, а контент
/// догоняет её через SmoothDamp. Перетаскивание и ползунок работают штатно.
/// </summary>
[DisallowMultipleComponent]
public sealed class SmoothScrollRect : ScrollRect
{
    [SerializeField, Min(1f)] private float wheelStep = 180f;
    [SerializeField, Min(0.01f)] private float smoothTime = 0.11f;

    private float targetY;
    private float smoothVelocity;
    private float lastContentY;
    private bool dragging;
    private bool initialized;

    public float TargetY => targetY;

    protected override void OnEnable()
    {
        base.OnEnable();
        SyncFromContent();
        initialized = true;
    }

    public override void OnInitializePotentialDrag(PointerEventData eventData)
    {
        base.OnInitializePotentialDrag(eventData);
        SyncFromContent();
    }

    public override void OnBeginDrag(PointerEventData eventData)
    {
        dragging = true;
        base.OnBeginDrag(eventData);
        SyncFromContent();
    }

    public override void OnEndDrag(PointerEventData eventData)
    {
        base.OnEndDrag(eventData);
        dragging = false;
        SyncFromContent();
    }

    public override void OnScroll(PointerEventData data)
    {
        if (!IsActive() || !vertical || content == null)
        {
            base.OnScroll(data);
            return;
        }

        float raw = data != null ? data.scrollDelta.y : 0f;
        if (Mathf.Abs(raw) <= 0.0001f) return;

        // Input System UI module уже приводит значение к «тикам» (±1 за щелчок).
        // На случай другого модуля с сырыми 120-единичными значениями страхуемся.
        float ticks = Mathf.Abs(raw) > 10f ? Mathf.Sign(raw) : raw;

        if (!initialized)
        {
            SyncFromContent();
            initialized = true;
        }

        float max = MaxScroll;
        if (max <= 0.01f)
        {
            targetY = 0f;
            smoothVelocity = 0f;
            return;
        }

        // В UGUI «вверх» колеса — положительный scrollDelta, а content уезжает
        // вниз по anchoredPosition.y (к началу списка).
        targetY = Mathf.Clamp(targetY - ticks * wheelStep, 0f, max);
        velocity = Vector2.zero;
        smoothVelocity = 0f;
    }

    protected override void LateUpdate()
    {
        ApplySmoothScroll();
        base.LateUpdate();
    }

    /// <summary>Сбрасывает прокрутку в начало списка (например, при смене вкладки).</summary>
    public void ResetToTop(bool immediate = true)
    {
        targetY = 0f;
        smoothVelocity = 0f;

        if (content == null) return;

        if (immediate)
        {
            velocity = Vector2.zero;
            SetContentY(0f);
        }

        lastContentY = content.anchoredPosition.y;
        initialized = true;
    }

    /// <summary>Перечитывает целевую позицию после пересборки списка.</summary>
    public void RefreshBounds()
    {
        if (content == null) return;

        float max = MaxScroll;
        float current = Mathf.Clamp(content.anchoredPosition.y, 0f, max);
        targetY = Mathf.Clamp(targetY, 0f, max);
        smoothVelocity = 0f;
        lastContentY = current;
        initialized = true;
    }

    public void SyncFromContent()
    {
        if (content == null) return;
        targetY = Mathf.Clamp(content.anchoredPosition.y, 0f, MaxScroll);
        smoothVelocity = 0f;
        lastContentY = content.anchoredPosition.y;
        initialized = true;
    }

    private float MaxScroll
    {
        get
        {
            if (content == null || viewport == null) return 0f;
            return Mathf.Max(0f, content.rect.height - viewport.rect.height);
        }
    }

    private void ApplySmoothScroll()
    {
        if (content == null || viewport == null) return;

        if (!initialized)
        {
            SyncFromContent();
            initialized = true;
        }

        float max = MaxScroll;
        float current = content.anchoredPosition.y;

        if (max <= 0.01f)
        {
            targetY = 0f;
            smoothVelocity = 0f;
            if (Mathf.Abs(current) > 0.05f) SetContentY(0f);
            lastContentY = content.anchoredPosition.y;
            return;
        }

        targetY = Mathf.Clamp(targetY, 0f, max);

        // Пользователь тянет список или ползунок, либо ScrollRect ещё гасит
        // инерцию после перетаскивания — не мешаем штатной логике.
        bool externalMotion = Mathf.Abs(current - lastContentY) > 0.05f;
        if (dragging || velocity.sqrMagnitude > 0.01f || externalMotion)
        {
            targetY = Mathf.Clamp(current, 0f, max);
            smoothVelocity = 0f;
            lastContentY = current;
            return;
        }

        if (Mathf.Abs(current - targetY) <= 0.01f)
        {
            if (Mathf.Abs(current - targetY) > 0.001f) SetContentY(targetY);
            lastContentY = content.anchoredPosition.y;
            smoothVelocity = 0f;
            return;
        }

        float dt = Time.unscaledDeltaTime > 0f ? Time.unscaledDeltaTime : 1f / 60f;
        float next = Mathf.SmoothDamp(current, targetY, ref smoothVelocity, smoothTime,
            Mathf.Infinity, dt);
        if (Mathf.Abs(next - targetY) <= 0.05f)
        {
            next = targetY;
            smoothVelocity = 0f;
        }

        SetContentY(next);
        lastContentY = content.anchoredPosition.y;
    }

    private void SetContentY(float y)
    {
        if (content == null) return;
        Vector2 position = content.anchoredPosition;
        position.y = y;
        content.anchoredPosition = position;
    }
}
