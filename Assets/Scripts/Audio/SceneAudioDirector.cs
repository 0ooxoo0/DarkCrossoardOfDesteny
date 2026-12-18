using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Профиль звучания на сцену: музыка, эмбиент и звуки карты. Живёт в сцене,
/// поэтому при её выгрузке сам останавливает всё, что запускал.
/// </summary>
[DisallowMultipleComponent]
public class SceneAudioDirector : MonoBehaviour
{
    private string ambienceId;
    private float ambienceVolume = 1f;
    private readonly HudModalProbe modalProbe = new HudModalProbe();
    private bool mapOpen;
    private bool overlayChecked;
    private Component mapOverlay;
    private System.Reflection.FieldInfo mapOpenField;
    private System.Reflection.MethodInfo mapToggleMethod;
    private System.Reflection.PropertyInfo mapCloseKeyProperty;

    /// <summary>
    /// World-сборка не видима из Runtime, поэтому оверлей карты ищем по имени типа
    /// и читаем его приватный флаг через отражение. ет оверлея — просто тишина.
    /// </summary>
    private void ResolveMapOverlay()
    {
        System.Type overlayType = System.Type.GetType("DarkCrossroad.World.WorldMapOverlay, DarkCrossroad.World");
        if (overlayType == null) return;

        UnityEngine.Object found = FindFirstObjectByType(overlayType, FindObjectsInactive.Include);
        if (found == null) return;

        mapOverlay = found as Component;
        mapOpenField = overlayType.GetField("_fullOpen",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        mapToggleMethod = overlayType.GetMethod("ToggleFullMap",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        mapCloseKeyProperty = overlayType.GetProperty("CloseKeyLabel",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);

        if (mapCloseKeyProperty != null && InputRemapManager.Instance != null)
        {
            mapCloseKeyProperty.SetValue(mapOverlay,
                InputRemapManager.Instance.GetBindingDisplayName(InputActionIds.Map, InputBindingSlot.Primary), null);
        }
    }

    private bool ReadMapOpen(Component overlay)
    {
        if (mapOpenField == null) return !mapOpen;
        object value = mapOpenField.GetValue(overlay);
        return value is bool open && open;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Setup(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Setup(scene);
    }

    private static void Setup(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (Object.FindFirstObjectByType<SceneAudioDirector>(FindObjectsInactive.Include) != null) return;

        var go = new GameObject("SceneAudioDirector");
        SceneManager.MoveGameObjectToScene(go, scene);
        go.AddComponent<SceneAudioDirector>().Configure(scene.name);
    }

    private void Configure(string sceneName)
    {
        AudioService service = AudioService.EnsureExists();
        MusicDirector music = MusicDirector.EnsureExists();

        switch (sceneName)
        {
            case "AutoMap":
                music.PlayContext(MusicContext.Exploration);
                ambienceId = "amb.wind";
                ambienceVolume = 1f;
                break;
            case "Game":
                music.PlayContext(MusicContext.Exploration);
                ambienceId = "amb.wind";
                ambienceVolume = 0.25f;
                break;
            case "Dungeon 2.0":
                music.PlayContext(MusicContext.Dungeon);
                ambienceId = "amb.dungeon.drone";
                ambienceVolume = 0.8f;
                break;
            case "Menu":
                music.PlayContext(MusicContext.Menu);
                ambienceId = null;
                break;
            default:
                service.StopAll();
                music.Stop(1f);
                ambienceId = null;
                break;
        }

        StartAmbience(service);
    }

    private void StartAmbience(AudioService service)
    {
        if (string.IsNullOrEmpty(ambienceId)) return;

        if (ambienceId == "amb.wind")
        {
            service.PlayLoop("amb.wind", 1.5f, ambienceVolume);
            return;
        }

        if (ambienceId == "amb.dungeon.drone")
        {
            service.PlayLoop("amb.dungeon.drone", 1.5f, ambienceVolume);
            return;
        }

        service.PlayLoop(ambienceId, 1f, ambienceVolume);
    }

    private void Update()
    {
        UiSoundBinder.Tick();
        GameplayAudioBootstrap.Refresh();
        HandleMapToggle();
    }

    private void HandleMapToggle()
    {
        // Действие «Карта мира» в WorldMapOverlay. World-сборка не видит аудио,
        // поэтому ловим клавишу снаружи и озвучиваем переход.
        bool mapPressed = InputRemapManager.Instance != null
            ? InputRemapManager.Instance.GetKeyDown(InputActionIds.Map)
            : (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame);
        if (!mapPressed) return;

        // Под открытым меню/панелью M не должна открывать карту поверх них.
        if (modalProbe.IsAnyModalOpen(includeFullMap: false)) return;

        if (!overlayChecked)
        {
            overlayChecked = true;
            ResolveMapOverlay();
        }

        // Нет оверлея — нет и карты: не озвучиваем пустое нажатие.
        if (mapOverlay == null) return;

        if (mapToggleMethod != null) mapToggleMethod.Invoke(mapOverlay, null);
        else if (mapOpenField != null) mapOpenField.SetValue(mapOverlay, !ReadMapOpen(mapOverlay));

        mapOpen = ReadMapOpen(mapOverlay);
        AudioService.EnsureExists().Play(mapOpen ? "ui.open" : "ui.close");
    }

    private void OnDestroy()
    {
        AudioService service = AudioService.Instance;
        if (service == null) return;

        service.StopAll();
        if (MusicDirector.Instance != null) MusicDirector.Instance.Stop(1f);
    }
}