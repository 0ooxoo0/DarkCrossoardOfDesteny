using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Оверлей медитации: виньетка, живые шкалы/строки опыта Ци, очков Дао, Прозрения,
/// накопления сессии, плашка «что дальше» (Прорыв/Древо) и кнопка «Прервать».
/// </summary>
[DisallowMultipleComponent]
public class MeditationUI : MonoBehaviour
{
    private MeditationController meditation;
    private CultivationSystem cultivation;
    private DaoSystem dao;

    private TextMeshProUGUI multiplierLabel;
    private TextMeshProUGUI zoneLabel;
    private TextMeshProUGUI experienceLabel;
    private TextMeshProUGUI comprehensionLabel;
    private TextMeshProUGUI daoLabel;
    private TextMeshProUGUI rateLabel;
    private TextMeshProUGUI sessionLabel;
    private TextMeshProUGUI pointsHintLabel;
    private TextMeshProUGUI nextStepLabel;
    private Slider xpBar;
    private Slider daoBar;
    private Image daoBarFill;
    private Image glowImage;

    private float refreshTimer;

    public void Build(MeditationController meditationController, CultivationSystem cultivationSystem, DaoSystem daoSystem)
    {
        meditation = meditationController;
        cultivation = cultivationSystem;
        dao = daoSystem;

        BuildHierarchy();
        Subscribe();
        gameObject.SetActive(false);
    }

    private void BuildHierarchy()
    {
        var root = (RectTransform)transform;
        CultivationUIFactory.Stretch(root);

        var dim = CultivationUIFactory.CreateImage("Dim", root, new Color(0.02f, 0.02f, 0.03f, 0.25f));
        CultivationUIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = false;

        var vignette = CultivationUIFactory.CreateImage("Vignette", root, new Color(0.01f, 0.01f, 0.015f, 0.95f),
            CultivationUIFactory.VignetteSprite, false);
        CultivationUIFactory.Stretch(vignette.rectTransform);
        vignette.raycastTarget = false;

        glowImage = CultivationUIFactory.CreateImage("Glow", root, new Color(1f, 1f, 1f, 0.16f),
            CultivationUIFactory.RadialSprite, false);
        CultivationUIFactory.Place(glowImage.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 90f), new Vector2(1100f, 1100f));
        glowImage.raycastTarget = false;

        var title = CultivationUIFactory.CreateText("Title", root, "МЕДИТАЦИЯ", 44f, CultivationUIFactory.TextMain,
            TextAlignmentOptions.Top);
        CultivationUIFactory.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -88f), new Vector2(900f, 60f));
        title.characterSpacing = 18f;

        multiplierLabel = CultivationUIFactory.CreateText("Multiplier", root, "×1.0", 26f, CultivationUIFactory.Gold,
            TextAlignmentOptions.Top);
        CultivationUIFactory.Place(multiplierLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -152f), new Vector2(400f, 36f));

        zoneLabel = CultivationUIFactory.CreateText("Zone", root, string.Empty, 16f, CultivationUIFactory.Success,
            TextAlignmentOptions.Top);
        CultivationUIFactory.Place(zoneLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -192f), new Vector2(900f, 26f));

        experienceLabel = CultivationUIFactory.CreateText("Experience", root, string.Empty, 20f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(experienceLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 172f), new Vector2(940f, 30f));

        xpBar = CultivationUIFactory.CreateBar("XpBar", root, CultivationUIFactory.Gold,
            out Image xpBackground, out Image xpFill);
        CultivationUIFactory.Place((RectTransform)xpBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 138f), new Vector2(680f, 18f));
        ConfigurePassiveBar(xpBar, xpBackground, xpFill);

        daoLabel = CultivationUIFactory.CreateText("Dao", root, string.Empty, 17f, CultivationUIFactory.TextMain,
            TextAlignmentOptions.Center);
        CultivationUIFactory.Place(daoLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 98f), new Vector2(1040f, 28f));

        daoBar = CultivationUIFactory.CreateBar("DaoBar", root, CultivationUIFactory.Gold,
            out Image daoBackground, out daoBarFill);
        CultivationUIFactory.Place((RectTransform)daoBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 66f), new Vector2(680f, 16f));
        ConfigurePassiveBar(daoBar, daoBackground, daoBarFill);

        Color readable = new Color(0.88f, 0.86f, 0.8f, 1f);
        comprehensionLabel = CultivationUIFactory.CreateText("Comprehension", root, string.Empty, 17f,
            CultivationUIFactory.TextMain, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(comprehensionLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, 26f), new Vector2(1000f, 26f));

        rateLabel = CultivationUIFactory.CreateText("Rates", root, string.Empty, 15f,
            readable, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(rateLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -12f), new Vector2(1100f, 24f));

        sessionLabel = CultivationUIFactory.CreateText("Session", root, string.Empty, 15f,
            readable, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(sessionLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -48f), new Vector2(1100f, 24f));

        pointsHintLabel = CultivationUIFactory.CreateText("PointsHint", root, string.Empty, 15f,
            CultivationUIFactory.Gold, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(pointsHintLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -84f), new Vector2(1100f, 24f));

        nextStepLabel = CultivationUIFactory.CreateText("NextStep", root, string.Empty, 19f,
            CultivationUIFactory.Gold, TextAlignmentOptions.Center);
        CultivationUIFactory.Place(nextStepLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(0f, -136f), new Vector2(1100f, 34f));

        var stopButton = CultivationUIFactory.CreateButton("Stop", root, "ПРЕРВАТЬ", new Vector2(260f, 58f),
            StopMeditation, CultivationUIFactory.Danger, 20f);
        CultivationUIFactory.Place((RectTransform)stopButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 112f), new Vector2(260f, 58f));

        var hint = CultivationUIFactory.CreateText("Hint", root,
            "B — прервать · удерживайте Alt, чтобы нажать кнопку · у Алтаря ×2 и безопасная зона: без штрафа", 14f,
            new Color(0.78f, 0.76f, 0.7f, 0.9f), TextAlignmentOptions.Bottom);
        CultivationUIFactory.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 78f), new Vector2(960f, 24f));
    }

    private static void ConfigurePassiveBar(Slider bar, Image background, Image fill)
    {
        if (bar != null)
        {
            bar.interactable = false;
            bar.transition = Selectable.Transition.None;
        }
        if (background != null) background.raycastTarget = false;
        if (fill != null) fill.raycastTarget = false;
    }

    private void Subscribe()
    {
        if (meditation == null) return;
        meditation.OnMeditationStarted += HandleStarted;
        meditation.OnMeditationStopped += HandleStopped;
        meditation.OnMeditationTick += HandleTick;
        meditation.OnMeditationInterrupted += HandleInterrupted;
    }

    private void OnDestroy()
    {
        if (meditation == null) return;
        meditation.OnMeditationStarted -= HandleStarted;
        meditation.OnMeditationStopped -= HandleStopped;
        meditation.OnMeditationTick -= HandleTick;
        meditation.OnMeditationInterrupted -= HandleInterrupted;
    }

    private void HandleStarted()
    {
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Refresh();
    }

    private void HandleStopped()
    {
        gameObject.SetActive(false);
    }

    private void HandleInterrupted()
    {
        gameObject.SetActive(false);
        if (CultivationUIRoot.Instance != null && !string.IsNullOrEmpty(meditation.LastInterruptionMessage))
            CultivationUIRoot.Instance.ShowToast(meditation.LastInterruptionMessage, 8f);
    }

    private void HandleTick(int experience, int points, float multiplier)
    {
        Refresh();
    }

    private void StopMeditation()
    {
        if (meditation != null) meditation.RequestManualStop();
    }

    private void Update()
    {
        refreshTimer -= Time.unscaledDeltaTime;
        if (refreshTimer > 0f) return;

        refreshTimer = 0.25f;
        Refresh();
    }

    private void Refresh()
    {
        if (meditation == null || cultivation == null) return;

        MeditationProgressSnapshot snapshot = meditation.GetProgressSnapshot();
        float multiplier = meditation.CurrentMultiplier;
        if (multiplierLabel != null) multiplierLabel.text = "×" + multiplier.ToString("0.0");

        if (zoneLabel != null)
        {
            zoneLabel.text = snapshot.ZoneLine;
            zoneLabel.color = meditation.IsInSafeZone ? CultivationUIFactory.Success : CultivationUIFactory.Danger;
        }

        if (experienceLabel != null) experienceLabel.text = snapshot.ExperienceLine;
        if (xpBar != null) xpBar.value = snapshot.Experience01;

        if (daoLabel != null) daoLabel.text = snapshot.DaoLine;
        if (daoBar != null) daoBar.value = snapshot.Dao01;

        if (comprehensionLabel != null) comprehensionLabel.text = snapshot.ComprehensionLine;
        if (rateLabel != null) rateLabel.text = snapshot.RateLine;
        if (sessionLabel != null) sessionLabel.text = snapshot.SessionLine;
        if (pointsHintLabel != null) pointsHintLabel.text = snapshot.PointsHintLine;
        if (nextStepLabel != null)
        {
            nextStepLabel.text = snapshot.NextStepLine;
            nextStepLabel.color = snapshot.ExperienceCapped
                ? CultivationUIFactory.Success
                : CultivationUIFactory.Gold;
        }

        Color color = CultivationUIFactory.Gold;
        if (dao != null && dao.ActiveDao.HasValue)
        {
            DaoType active = dao.ActiveDao.Value;
            var path = dao.GetDaoPath(active);
            color = path != null ? path.Color : DaoTypeInfo.GetColor(active);
        }
        if (glowImage != null) glowImage.color = new Color(color.r, color.g, color.b, 0.16f);
        if (daoBarFill != null) daoBarFill.color = color;
    }
}
