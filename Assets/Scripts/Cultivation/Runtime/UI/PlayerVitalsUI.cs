using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD игрока: здоровье, Ци и текущий реалм. Собирается процедурно,
/// чтобы не зависеть от ручной разметки сцены. Полоса Ци переиспользует
/// <see cref="QiBarUI"/> и встаёт под полосой HP.
/// </summary>
[DisallowMultipleComponent]
public class PlayerVitalsUI : MonoBehaviour
{
    [Header("Вид")]
    [SerializeField] private Color healthColor = new Color(0.71f, 0.26f, 0.18f, 1f);
    [SerializeField] private Color panelColor = new Color(0.05f, 0.06f, 0.08f, 0.55f);
    [SerializeField] private Vector2 panelSize = new Vector2(360f, 100f);
    [SerializeField, Min(4f)] private float barHeight = 24f;

    private PlayerHealth health;
    private CultivationSystem cultivation;
    private MeditationScreenUI meditationScreen;

    private Slider healthSlider;
    private TextMeshProUGUI healthLabel;
    private TextMeshProUGUI realmLabel;
    private Image panelBackground;
    private Button panelButton;

    /// <summary>Полоса Ци, созданная внутри панели.</summary>
    public QiBarUI QiBar { get; private set; }

    /// <summary>Собирает панель под указанным родителем.</summary>
    public void Build(PlayerHealth healthComponent, QiComponent qiComponent,
        CultivationSystem cultivationSystem, DaoSystem daoSystem, Transform parent)
    {
        health = healthComponent;
        cultivation = cultivationSystem;

        var root = (RectTransform)transform;
        root.SetParent(parent, false);
        CultivationUIFactory.Place(root, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(40f, -40f), panelSize);

        panelBackground = CultivationUIFactory.CreatePanel("Background", root, panelColor);
        CultivationUIFactory.Stretch(panelBackground.rectTransform);
        panelBackground.raycastTarget = true;

        // Клик по HP/панели открывает окно культивации (не запускает медитацию).
        panelButton = panelBackground.gameObject.AddComponent<Button>();
        panelButton.targetGraphic = panelBackground;
        panelButton.transition = Selectable.Transition.ColorTint;
        panelButton.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = panelButton.colors;
        colors.normalColor = new Color(0.92f, 0.92f, 0.92f, 1f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
        colors.fadeDuration = 0.1f;
        panelButton.colors = colors;
        panelButton.onClick.AddListener(OpenCultivationWindow);

        realmLabel = CultivationUIFactory.CreateText("Realm", root, string.Empty, 15f,
            CultivationUIFactory.TextMain);
        CultivationUIFactory.Place(realmLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(10f, -4f), new Vector2(panelSize.x - 20f, 20f));

        var hpRect = CultivationUIFactory.CreateRect("HP", root);
        CultivationUIFactory.Place(hpRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(10f, -26f), new Vector2(panelSize.x - 20f, barHeight));

        Image backgroundImage;
        Image fillImage;
        healthSlider = CultivationUIFactory.CreateBar("Bar", hpRect, healthColor,
            out backgroundImage, out fillImage);
        CultivationUIFactory.Stretch((RectTransform)healthSlider.transform);

        healthLabel = CultivationUIFactory.CreateText("Value", hpRect, "HP —", 14f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.MidlineRight);
        CultivationUIFactory.Stretch(healthLabel.rectTransform);
        healthLabel.rectTransform.offsetMax = new Vector2(-8f, 0f);

        // QiBarUI сам встаёт под переданной полосой HP и рисует подпись «Ци».
        var qiRect = CultivationUIFactory.CreateRect("Qi Bar", root);
        QiBar = qiRect.gameObject.AddComponent<QiBarUI>();
        QiBar.Build(qiComponent, daoSystem, root, hpRect);

        Subscribe();
        RefreshHealth();
        RefreshRealm();
    }

    /// <summary>Задаёт окно культивации, открываемое кликом по HP (вызывает CultivationUIRoot).</summary>
    public void ConfigureMeditationScreen(MeditationScreenUI screen)
    {
        meditationScreen = screen;
    }

    /// <summary>Клик по виталам: открывает окно культивации, медитацию не запускает.</summary>
    public void OpenCultivationWindow()
    {
        MeditationScreenUI screen = ResolveMeditationScreen();
        if (screen == null) return;
        screen.Open();
    }

    private MeditationScreenUI ResolveMeditationScreen()
    {
        if (meditationScreen != null) return meditationScreen;
        if (CultivationUIRoot.Instance != null)
            meditationScreen = CultivationUIRoot.Instance.MeditationScreen;
        if (meditationScreen == null)
            meditationScreen = FindFirstObjectByType<MeditationScreenUI>(FindObjectsInactive.Include);
        return meditationScreen;
    }

    private void OnDestroy()
    {
        if (health != null)
            health.OnHealthChanged -= HandleHealthChanged;

        if (cultivation != null)
        {
            cultivation.OnRealmChanged -= HandleRealmChanged;
            cultivation.OnStageChanged -= HandleStageChanged;
        }
    }

    private void Subscribe()
    {
        if (health != null)
            health.OnHealthChanged += HandleHealthChanged;

        if (cultivation != null)
        {
            cultivation.OnRealmChanged += HandleRealmChanged;
            cultivation.OnStageChanged += HandleStageChanged;
        }
    }

    private void HandleHealthChanged(int current, int max)
    {
        RefreshHealth();
    }

    private void HandleRealmChanged(CultivationRealm realm)
    {
        RefreshRealm();
    }

    private void HandleStageChanged(CultivationRealm realm, int stage)
    {
        RefreshRealm();
    }

    private void RefreshHealth()
    {
        if (health == null || healthSlider == null || healthLabel == null) return;

        int current = health.Current;
        int max = health.Max;

        healthSlider.value = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
        healthLabel.text = $"HP {current}/{max}";
    }

    private void RefreshRealm()
    {
        if (realmLabel == null) return;

        if (cultivation == null || cultivation.CurrentRealm == null)
        {
            realmLabel.text = string.Empty;
            return;
        }

        realmLabel.text = $"{cultivation.CurrentRealm.RealmName} · {cultivation.CurrentStage} ступень";
    }
}
