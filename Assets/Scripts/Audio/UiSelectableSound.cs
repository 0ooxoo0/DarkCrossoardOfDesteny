using UnityEngine;
using UnityEngine.UI;

/// <summary>Слайдер и тумблер: звук на изменение значения, без спама.</summary>
[DisallowMultipleComponent]
public class UiSelectableSound : MonoBehaviour
{
    [SerializeField] private string soundId = "ui.slider";
    [SerializeField, Min(0f)] private float cooldown = 0.08f;

    private float lastPlayed = -10f;

    private void Awake()
    {
        Slider slider = GetComponent<Slider>();
        if (slider != null)
        {
            soundId = string.IsNullOrEmpty(soundId) || soundId == "ui.slider" ? "ui.slider" : soundId;
            slider.onValueChanged.AddListener(_ => Play());
            return;
        }

        Toggle toggle = GetComponent<Toggle>();
        if (toggle != null)
        {
            soundId = "ui.toggle";
            toggle.onValueChanged.AddListener(_ => Play());
        }
    }

    private void Play()
    {
        if (GetComponentInParent<UiSoundSuppressor>() != null) return;
        if (Time.unscaledTime - lastPlayed < cooldown) return;

        lastPlayed = Time.unscaledTime;
        AudioService.EnsureExists().Play(soundId, 0.5f);
    }
}