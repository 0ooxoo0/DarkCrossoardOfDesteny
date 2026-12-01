using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// аскладывает аудио-компоненты по уже существующим геймплейным объектам.
/// ичего не создаёт в сцене заранее: скрипт ищет компоненты и добавляет
/// ровно один экземпляр, поэтому повторный вызов безопасен.
/// </summary>
public static class GameplayAudioBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Attach(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        nextScan = 0f;
        Attach(scene);
    }

    private const float RescanInterval = 3f;
    private static float nextScan;

    /// <summary>овторная раскладка: панели культивации и враги появляются позже загрузки сцены.</summary>
    public static void Refresh()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + RescanInterval;
        Attach(SceneManager.GetActiveScene());
    }

    private static void Attach(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;

        PlayerController[] players = Object.FindObjectsByType<PlayerController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            PlayerController player = players[i];
            if (player == null) continue;

            if (player.GetComponent<PlayerAudioFeedback>() == null) player.gameObject.AddComponent<PlayerAudioFeedback>();
            if (player.GetComponent<PlayerFootsteps>() == null) player.gameObject.AddComponent<PlayerFootsteps>();
        }

        AbilitySystem[] abilities = Object.FindObjectsByType<AbilitySystem>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < abilities.Length; i++)
        {
            AbilitySystem system = abilities[i];
            if (system == null || system.GetComponent<AbilityAudio>() != null) continue;
            system.gameObject.AddComponent<AbilityAudio>();
        }

        Inventory[] inventories = Object.FindObjectsByType<Inventory>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < inventories.Length; i++)
        {
            Inventory inventory = inventories[i];
            if (inventory == null || inventory.GetComponent<InventoryAudio>() != null) continue;
            inventory.gameObject.AddComponent<InventoryAudio>();
        }

        HarvestableObject[] harvestables = Object.FindObjectsByType<HarvestableObject>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < harvestables.Length; i++)
        {
            HarvestableObject harvestable = harvestables[i];
            if (harvestable == null || harvestable.GetComponent<HarvestableAudio>() != null) continue;
            harvestable.gameObject.AddComponent<HarvestableAudio>();
        }

        if (Object.FindFirstObjectByType<CultivationAudio>(FindObjectsInactive.Include) == null)
        {
            CultivationSystem cultivationSystem = Object.FindFirstObjectByType<CultivationSystem>(FindObjectsInactive.Include);
            DaoSystem daoSystem = Object.FindFirstObjectByType<DaoSystem>(FindObjectsInactive.Include);

            GameObject host = cultivationSystem != null ? cultivationSystem.gameObject
                            : daoSystem != null ? daoSystem.gameObject
                            : null;

            if (host != null) host.AddComponent<CultivationAudio>();
        }
    }
}