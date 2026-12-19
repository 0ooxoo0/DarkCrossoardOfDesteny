using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Автоподключение книг в любой сцене с игроком: собирает читалку под существующим Canvas,
/// подписывается на использование книг из инвентаря, находит ближайшую книгу в мире,
/// показывает подсказку и по клавише взаимодействия подбирает/открывает её.
/// Работает в фоне и не требует ручной настройки сцены; в меню без игрока сам себя удаляет.
/// </summary>
[DefaultExecutionOrder(-85)]
[DisallowMultipleComponent]
public class BookRuntimeBootstrap : MonoBehaviour
{
    private const float WaitForSceneSeconds = 6f;
    private const float InventorySearchSeconds = 6f;
    private const float NoticeDuration = 2f;

    private static BookRuntimeBootstrap instance;

    public static BookRuntimeBootstrap Instance => instance;

    public BookReaderUI Reader { get; private set; }
    public Inventory PlayerInventory { get; private set; }
    public BookCatalog Catalog { get; private set; }
    public bool IsReady => ready;

    private PlayerController player;
    private PlayerHealth playerHealth;
    private MeditationController meditation;
    private float nextMeditationScan;
    private Inventory subscribedInventory;
    private BookWorldHintUI worldHint;
    private BookPickup highlightedBook;
    private float inventorySearchDeadline;

    private bool ready;
    private string shownHintText;
    private bool shownHintWarning;
    private bool hintShown;
    private string noticeText;
    private float noticeUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        Boot();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Boot();
    }

    private static void Boot()
    {
        if (instance != null) return;
        if (FindFirstObjectByType<BookRuntimeBootstrap>() != null) return;

        var go = new GameObject("[Books]");
        instance = go.AddComponent<BookRuntimeBootstrap>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
    }

    private void OnDestroy()
    {
        Unsubscribe();
        HideHighlight();
        if (worldHint != null) worldHint.Hide();
        if (instance == this) instance = null;
    }

    private IEnumerator Start()
    {
        float deadline = Time.realtimeSinceStartup + WaitForSceneSeconds;

        while (Time.realtimeSinceStartup < deadline)
        {
            ResolvePlayer();
            if (PlayerInventory == null)
                PlayerInventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);

            if (player != null) break;
            yield return null;
        }

        if (player == null)
        {
            // Сцена без игрока (например, главное меню): книги тут не нужны.
            Destroy(gameObject);
            yield break;
        }

        // Даём кадр на инициализацию инвентаря и AutoMapPersistenceBootstrap.
        yield return null;

        if (PlayerInventory == null)
            PlayerInventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);

        inventorySearchDeadline = Time.realtimeSinceStartup + InventorySearchSeconds;
        Catalog = BookCatalog.Load();
        Reader = BookReaderUI.EnsureExists();
        if (Reader != null)
            worldHint = BookWorldHintUI.EnsureExists(Reader.transform.parent);

        TrySubscribeInventory();
        ready = true;

        if (Catalog == null)
        {
            Debug.LogWarning("[Books] Не найден Resources/Books/BookCatalog — книги из мира смогут " +
                             "открываться только по прямому назначению BookDefinition.");
        }

        Debug.Log("[Books] Система книг готова. Подойдите к книге и нажмите " + GetInteractKeyLabel() + ".");
    }

    private void Update()
    {
        if (!ready)
        {
            TrySubscribeInventory();
            return;
        }

        if (Reader == null)
        {
            TrySubscribeInventory();
            return;
        }

        if (Reader.IsOpen)
        {
            HideHint();
            HideHighlight();
            return;
        }

        if (IsWorldInteractBlocked())
        {
            HideHint();
            HideHighlight();
            return;
        }

        ResolvePlayer();
        if (player == null)
        {
            HideHint();
            HideHighlight();
            return;
        }

        // Короткое уведомление (например, «инвентарь полон») временно заменяет подсказку.
        if (!string.IsNullOrEmpty(noticeText))
        {
            if (Time.unscaledTime < noticeUntil)
            {
                ShowHint(noticeText, true);
                return;
            }

            noticeText = null;
        }

        BookPickup nearest = BookPickup.FindNearest(player.transform.position);
        if (nearest == null)
        {
            HideHint();
            HideHighlight();
            return;
        }

        ShowHint("[" + GetInteractKeyLabel() + "] Прочитать «" + nearest.Book.Title + "»", false);
        ShowHighlight(nearest);

        if (WasInteractPressed(nearest))
            HandleInteract(nearest);
    }

    private void OnDisable()
    {
        HideHint();
        HideHighlight();
    }

    private void ResolvePlayer()
    {
        if (player == null) player = FindFirstObjectByType<PlayerController>();
        if (player == null) return;

        if (playerHealth == null)
        {
            playerHealth = player.GetComponent<PlayerHealth>();
            if (playerHealth == null) playerHealth = FindFirstObjectByType<PlayerHealth>();
        }
    }

    internal bool IsWorldInteractBlocked()
    {
        if (PauseCoordinator.IsPaused) return true;

        GameMenuController menu = GameMenuController.Instance;
        if (menu != null && (menu.IsAnyPanelOpen || menu.IsPauseOpen)) return true;

        CultivationUIRoot cultivationUi = CultivationUIRoot.Instance;
        if (cultivationUi != null)
        {
            if (cultivationUi.IsInputBlocked) return true;
            if (cultivationUi.MeditationScreen != null && cultivationUi.MeditationScreen.IsOpen) return true;
        }

        // Во время медитации подсказка книги не должна висеть поверх оверлея/кнопки «ПРЕРВАТЬ».
        if (meditation == null && Time.unscaledTime >= nextMeditationScan)
        {
            nextMeditationScan = Time.unscaledTime + 1f;
            meditation = FindFirstObjectByType<MeditationController>(FindObjectsInactive.Include);
        }
        if (meditation != null && meditation.IsMeditating) return true;
        if (MeditationScreenUI.AnyOpen) return true;

        if (playerHealth != null && playerHealth.IsDead) return true;

        return false;
    }

    private void HandleInteract(BookPickup target)
    {
        if (target == null) return;

        BookPickupResult result = target.TryPickup(PlayerInventory, out BookDefinition pickedBook, out bool stored);
        switch (result)
        {
            case BookPickupResult.PickedUp:
                HideHint();
                HideHighlight();
                if (pickedBook != null && target.OpenReaderAfterPickup)
                {
                    noticeText = null;
                    if (Reader == null) Reader = BookReaderUI.EnsureExists();
                    if (Reader != null) Reader.OpenBook(pickedBook);
                }
                break;

            case BookPickupResult.InventoryFull:
                ShowNotice("Инвентарь полон — книгу некуда положить.");
                break;

            case BookPickupResult.NotConfigured:
                ShowNotice("Книга не настроена: нет записи в BookCatalog.");
                break;
        }
    }

    private void ShowNotice(string text)
    {
        noticeText = text;
        noticeUntil = Time.unscaledTime + NoticeDuration;
        ShowHint(noticeText, true);
    }

    private void HandleItemUseRequested(ItemData item, Inventory sourceInventory, int slotIndex)
    {
        if (item == null || item.useKind != ItemUseKind.Book) return;

        BookCatalog catalog = Catalog != null ? Catalog : (Catalog = BookCatalog.Load());
        BookDefinition book = catalog != null ? catalog.FindBook(item) : null;
        if (book == null)
        {
            Debug.LogWarning("[Books] Для предмета «" + item.DisplayName + "» не найдена книга в BookCatalog.");
            return;
        }

        if (Reader == null) Reader = BookReaderUI.EnsureExists();
        if (Reader == null) return;

        noticeText = null;
        Reader.OpenBook(book);
    }

    private void TrySubscribeInventory()
    {
        if (subscribedInventory != null) return;
        if (PlayerInventory == null && Time.realtimeSinceStartup <= inventorySearchDeadline + 0.01f && ready)
            PlayerInventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);
        if (PlayerInventory == null) return;

        subscribedInventory = PlayerInventory;
        subscribedInventory.OnItemUseRequested += HandleItemUseRequested;
    }

    private void Unsubscribe()
    {
        if (subscribedInventory == null) return;
        subscribedInventory.OnItemUseRequested -= HandleItemUseRequested;
        subscribedInventory = null;
    }

    private bool WasInteractPressed(BookPickup target)
    {
        InputRemapManager remap = InputRemapManager.Instance;
        if (remap != null) return remap.GetKeyDown(InputActionIds.Interact);

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return false;

        Key fallback = target != null ? target.FallbackInteractKey : Key.E;
        return fallback != Key.None && keyboard[fallback].wasPressedThisFrame;
    }

    private static string GetInteractKeyLabel()
    {
        InputRemapManager remap = InputRemapManager.Instance;
        string label = remap != null
            ? remap.GetBindingDisplayName(InputActionIds.Interact, InputBindingSlot.Primary)
            : null;

        if (string.IsNullOrWhiteSpace(label) || label == "—") return "E";
        return label;
    }

    private void ShowHint(string text, bool warning)
    {
        if (string.IsNullOrEmpty(text))
        {
            HideHint();
            return;
        }

        if (hintShown && shownHintText == text && shownHintWarning == warning) return;

        shownHintText = text;
        shownHintWarning = warning;
        hintShown = true;
        if (worldHint != null) worldHint.Show(text, warning);
    }

    private void HideHint()
    {
        if (!hintShown && string.IsNullOrEmpty(shownHintText)) return;

        shownHintText = null;
        hintShown = false;
        if (worldHint != null) worldHint.Hide();
    }

    /// <summary>Подсвечивает книгу, с которой сейчас можно взаимодействовать (ту же, что и в подсказке [E]).</summary>
    private void ShowHighlight(BookPickup target)
    {
        if (ReferenceEquals(highlightedBook, target)) return;

        BookPickup previous = highlightedBook;
        highlightedBook = target;

        if (previous != null) previous.SetHighlighted(false);
        if (target != null) target.SetHighlighted(true);
    }

    private void HideHighlight()
    {
        BookPickup previous = highlightedBook;
        highlightedBook = null;
        if (previous != null) previous.SetHighlighted(false);
    }
}
