using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Чем закончилась попытка подобрать книгу.</summary>
public enum BookPickupResult
{
    /// <summary>Книга подобрана (и, если был инвентарь, легла в него).</summary>
    PickedUp = 0,

    /// <summary>В инвентаре нет места — книга осталась на месте.</summary>
    InventoryFull = 1,

    /// <summary>У книги нет определения или предмета для инвентаря.</summary>
    NotConfigured = 2,

    /// <summary>Книга уже подобрана или объект выключен.</summary>
    Unavailable = 3
}

/// <summary>
/// Книга в мире: куб с <see cref="BoxCollider"/>, который можно подобрать по клавише взаимодействия.
/// Сам компонент не знает про UI: он кладёт предмет в <see cref="Inventory"/> и сообщает результат,
/// а читалку открывает <see cref="BookRuntimeBootstrap"/>. Так префаб можно использовать и в тестах.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class BookPickup : MonoBehaviour
{
    [Header("Книга")]
    [Tooltip("Содержимое книги. Меняйте это поле, чтобы получить другой том из того же префаба.")]
    [SerializeField] private BookDefinition book;

    [Tooltip("Предмет, который попадёт в инвентарь. Пусто — будет найден в BookCatalog.")]
    [SerializeField] private ItemData inventoryItem;

    [Header("Взаимодействие")]
    [Tooltip("Радиус, в котором игрок видит подсказку и может подобрать книгу.")]
    [SerializeField, Min(0.5f)] private float pickupRange = 3f;

    [Tooltip("Клавиша взаимодействия, если InputRemapManager ещё не создан.")]
    [SerializeField] private Key fallbackInteractKey = Key.E;

    [Tooltip("Убрать объект книги из мира после подбора.")]
    [SerializeField] private bool destroyAfterPickup = true;

    [Tooltip("Сразу открыть чтение после подбора.")]
    [SerializeField] private bool openReaderAfterPickup = true;

    [Header("Визуал")]
    [Tooltip("Renderer обложки. В Awake получает цвет обложки из BookDefinition.")]
    [SerializeField] private Renderer coverRenderer;

    [Tooltip("Свойство цвета в шейдере обложки (URP Lit: _BaseColor).")]
    [SerializeField] private string coverColorProperty = "_BaseColor";

    private static readonly List<BookPickup> Active = new List<BookPickup>();
    private static MaterialPropertyBlock colorBlock;

    private bool pickedUp;
    private bool highlighted;
    private OutlineTarget outlineTarget;

    /// <summary>Активные книги в сцене. Список нужен для поиска ближайшей цели и тестов.</summary>
    public static IReadOnlyList<BookPickup> ActiveBooks => Active;

    public BookDefinition Book => book;
    public float PickupRange => Mathf.Max(0.5f, pickupRange);
    public Key FallbackInteractKey => fallbackInteractKey;
    public bool DestroyAfterPickup => destroyAfterPickup;
    public bool OpenReaderAfterPickup => openReaderAfterPickup;
    public bool IsPickedUp => pickedUp;
    public bool IsHighlighted => highlighted;
    public bool CanInteract => !pickedUp && isActiveAndEnabled && book != null && book.PageCount > 0;

    /// <summary>Предмет для инвентаря: явно заданный или найденный в BookCatalog по книге.</summary>
    public ItemData InventoryItem
    {
        get
        {
            if (inventoryItem != null) return inventoryItem;
            BookCatalog catalog = BookCatalog.Load();
            return catalog != null ? catalog.FindItem(book) : null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnLoad()
    {
        Active.Clear();
        colorBlock = null;
    }

    private void Awake()
    {
        outlineTarget = GetComponent<OutlineTarget>();
        if (outlineTarget != null) outlineTarget.Show(false);
        ApplyCoverColor();
    }

    private void OnEnable()
    {
        if (!Active.Contains(this)) Active.Add(this);
    }

    private void OnDisable()
    {
        Active.Remove(this);
        SetOutlineVisible(false);
        highlighted = false;
    }

    /// <summary>
    /// Включает или выключает золотой контур. Контур есть у префабов книг;
    /// если его нет, вызов безопасно игнорируется.
    /// </summary>
    public void SetHighlighted(bool value)
    {
        if (highlighted == value && IsOutlineVisible == value) return;
        highlighted = value;
        SetOutlineVisible(value);
    }

    private bool IsOutlineVisible => outlineTarget != null && outlineTarget.IsVisible;

    private void SetOutlineVisible(bool value)
    {
        if (outlineTarget == null) outlineTarget = GetComponent<OutlineTarget>();
        if (outlineTarget != null) outlineTarget.Show(value);
    }

    /// <summary>Красит обложку цветом из BookDefinition. Можно вызвать из контекстного меню в редакторе.</summary>
    [ContextMenu("Применить цвет обложки")]
    public void ApplyCoverColor()
    {
        if (coverRenderer == null || book == null) return;

        if (colorBlock == null) colorBlock = new MaterialPropertyBlock();
        string property = string.IsNullOrWhiteSpace(coverColorProperty) ? "_BaseColor" : coverColorProperty;

        Color color = book.CoverColor;
        coverRenderer.GetPropertyBlock(colorBlock);
        colorBlock.SetColor(property, color);
        // Запасной вариант для Standard и других шейдеров с _Color.
        colorBlock.SetColor("_Color", color);
        coverRenderer.SetPropertyBlock(colorBlock);
    }

    /// <summary>
    /// Пытается подобрать книгу. Если в сцене есть инвентарь, кладёт предмет в него;
    /// при переполненном инвентаре книга остаётся на месте. Без инвентаря книгу можно
    /// прочитать, но в него она не попадёт.
    /// </summary>
    public BookPickupResult TryPickup(Inventory inventory, out BookDefinition pickedBook, out bool storedInInventory)
    {
        pickedBook = null;
        storedInInventory = false;

        if (pickedUp || !isActiveAndEnabled) return BookPickupResult.Unavailable;
        if (book == null || book.PageCount == 0) return BookPickupResult.NotConfigured;

        ItemData item = InventoryItem;
        if (inventory != null)
        {
            if (item == null)
            {
                Debug.LogWarning("[BookPickup] Для книги «" + book.Title +
                                 "» не найден предмет в BookCatalog — подбор отменён.");
                return BookPickupResult.NotConfigured;
            }

            if (inventory.GetFreeSpace(item) <= 0) return BookPickupResult.InventoryFull;
            if (!inventory.AddItem(item, 1)) return BookPickupResult.InventoryFull;
            storedInInventory = true;
        }

        pickedUp = true;
        pickedBook = book;

        if (destroyAfterPickup)
        {
            // Сначала прячем объект, чтобы он не попал в выбор ближайшей книги в этом же кадре.
            gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(gameObject);
        }

        return BookPickupResult.PickedUp;
    }

    /// <summary>
    /// Ближайшая активная книга в радиусе подбора. Учитывается горизонтальная дистанция
    /// и небольшой запас по высоте, чтобы книги на столе и полке находились с одного взгляда.
    /// </summary>
    public static BookPickup FindNearest(Vector3 playerPosition)
    {
        BookPickup nearest = null;
        float bestSqr = float.PositiveInfinity;

        for (int i = Active.Count - 1; i >= 0; i--)
        {
            BookPickup candidate = Active[i];
            if (candidate == null)
            {
                Active.RemoveAt(i);
                continue;
            }

            if (!candidate.CanInteract) continue;

            float range = candidate.PickupRange;
            Vector3 delta = candidate.transform.position - playerPosition;

            if (Mathf.Abs(delta.y) > Mathf.Max(2f, range * 0.8f)) continue;
            delta.y = 0f;

            float sqr = delta.sqrMagnitude;
            if (sqr > range * range || sqr >= bestSqr) continue;

            bestSqr = sqr;
            nearest = candidate;
        }

        return nearest;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.86f, 0.72f, 0.42f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, PickupRange);
    }
}
