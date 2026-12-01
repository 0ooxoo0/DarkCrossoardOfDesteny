using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// F10 открывает и закрывает панель настроек звука. ивёт на всегда активном
/// объекте: сама панель в выключенном состоянии Update не получает.
/// </summary>
[DisallowMultipleComponent]
public class AudioSettingsHotkey : MonoBehaviour
{
    public GameObject Panel { get; set; }
    public bool Enabled { get; set; } = true;

    private void Update()
    {
        if (!Enabled || Panel == null) return;
        if (Keyboard.current == null || !Keyboard.current.f10Key.wasPressedThisFrame) return;

        bool willOpen = !Panel.activeSelf;
        Panel.SetActive(willOpen);

        AudioService.EnsureExists().Play(willOpen ? "ui.open" : "ui.close");
    }
}