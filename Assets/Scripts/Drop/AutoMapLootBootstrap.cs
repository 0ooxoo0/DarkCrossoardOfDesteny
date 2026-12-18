using System.Collections;
using DarkCrossroad.Movement;
using DarkCrossroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Рантайм-подключение подбора лута в AutoMap без правки сцены и префаба:
/// добавляет недостающие LootPickupController/LootPointerController на игрока
/// и связывает существующие LootPanelUI, LootKeyboardController и LootViewArea.
/// </summary>
[DisallowMultipleComponent]
public class AutoMapLootBootstrap : MonoBehaviour
{
    private const string AutoMapSceneName = "AutoMap";
    private const float PlayerWaitSeconds = 5f;

    private static bool booted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        LootLayer.ApplyRuntimeIsolation();
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        booted = false;
        TryBoot();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        booted = false;
        TryBoot();
    }

    private static bool IsAutoMapScene()
    {
        return SceneManager.GetActiveScene().name == AutoMapSceneName || WorldBootstrap.Active != null;
    }

    private static void TryBoot()
    {
        if (booted || !IsAutoMapScene()) return;

        booted = true;
        var go = new GameObject("[AutoMapLoot]");
        go.AddComponent<AutoMapLootBootstrap>();
    }

    private IEnumerator Start()
    {
        float deadline = Time.realtimeSinceStartup + PlayerWaitSeconds;
        PlayerController player = null;
        LootPanelUI panel = null;

        while (true)
        {
            if (player == null) player = FindFirstObjectByType<PlayerController>();
            if (panel == null) panel = FindFirstObjectByType<LootPanelUI>(FindObjectsInactive.Include);
            if (player != null && panel != null) break;
            if (Time.realtimeSinceStartup >= deadline) break;
            yield return null;
        }

        bool wired = WireScene(player, panel);
        if (!wired)
        {
            Debug.LogWarning("[LootWiring] Подбор лута AutoMap не подключён: проверьте Player, Inventory и LootPanelUI.");
        }

        Destroy(gameObject);
    }

    private static bool WireScene(PlayerController player, LootPanelUI panel)
    {
        if (player == null) return Wire(null, null, panel, null, null, null, null);

        Inventory inventory = player.GetComponent<Inventory>();
        if (inventory == null)
            inventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);

        InventoryPanelUI inventoryPanel = FindFirstObjectByType<InventoryPanelUI>(FindObjectsInactive.Include);

        LootKeyboardController keyboard = player.GetComponent<LootKeyboardController>();
        if (keyboard == null)
            keyboard = FindFirstObjectByType<LootKeyboardController>(FindObjectsInactive.Include);

        LootViewArea viewArea = player.GetComponent<LootViewArea>();
        if (viewArea == null)
            viewArea = FindFirstObjectByType<LootViewArea>(FindObjectsInactive.Include);

        Camera viewCamera = PlayerController.ResolveViewCamera();
        return Wire(player, inventory, panel, inventoryPanel, keyboard, viewArea, viewCamera);
    }

    /// <summary>
    /// Связывает подбор лута с игроком и UI. Идемпотентен: недостающие компоненты
    /// добавляются только при отсутствии, существующие переиспользуются.
    /// </summary>
    public static bool Wire(PlayerController player, Inventory inventory, LootPanelUI panel,
        InventoryPanelUI inventoryPanel, LootKeyboardController keyboard, LootViewArea viewArea, Camera viewCamera)
    {
        if (player == null)
        {
            Debug.LogWarning("[LootWiring] PlayerController не найден — подбор лута не подключён.");
            return false;
        }

        if (panel == null)
        {
            Debug.LogWarning("[LootWiring] LootPanelUI не найден — подбор лута не подключён.");
            return false;
        }

        if (inventory == null) inventory = player.GetComponent<Inventory>();
        if (inventory == null)
        {
            Debug.LogWarning("[LootWiring] Inventory не найден — подбор лута не подключён.");
            return false;
        }

        LootPickupController pickup = player.GetComponent<LootPickupController>();
        if (pickup == null)
            pickup = FindFirstObjectByType<LootPickupController>(FindObjectsInactive.Include);
        if (pickup == null)
            pickup = player.gameObject.AddComponent<LootPickupController>();

        BaseMove mover = player.GetComponent<BaseMove>();
        if (mover == null) mover = player.gameObject.AddComponent<BaseMove>();
        pickup.Configure(inventory, mover);

        if (keyboard == null) keyboard = player.GetComponent<LootKeyboardController>();
        if (keyboard == null)
            keyboard = FindFirstObjectByType<LootKeyboardController>(FindObjectsInactive.Include);
        if (keyboard == null) keyboard = player.gameObject.AddComponent<LootKeyboardController>();

        if (viewArea == null) viewArea = player.GetComponent<LootViewArea>();
        if (viewArea == null)
            viewArea = FindFirstObjectByType<LootViewArea>(FindObjectsInactive.Include);
        if (viewArea == null) viewArea = player.gameObject.AddComponent<LootViewArea>();

        if (viewCamera == null) viewCamera = PlayerController.ResolveViewCamera();
        if (viewCamera != null)
            viewArea.Configure(viewCamera);

        LootPointerController pointer = player.GetComponent<LootPointerController>();
        if (pointer == null)
            pointer = FindFirstObjectByType<LootPointerController>(FindObjectsInactive.Include);
        if (pointer == null)
            pointer = player.gameObject.AddComponent<LootPointerController>();

        pointer.Configure(viewCamera, panel, inventoryPanel, pickup, keyboard);
        keyboard.Configure(viewArea, panel, pickup, inventoryPanel, player);
        panel.Configure(inventory, pickup);

        if (viewCamera == null)
        {
            Debug.LogWarning("[LootWiring] Камера игрока не найдена — наведение мышью на лут может не работать.");
        }

        return true;
    }
}
