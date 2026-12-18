using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Объединённая модальная панель «Настройки Дао»: секции «Техники» (SkillListUI),
/// «Древо Дао» (DaoTreeUI) и «Крафт» (AlchemyPanelUI) как вкладки одного окна.
/// Панели-секции переиспользуются без дублирования логики и в гостевом режиме
/// не открывают собственных окон и не держат отдельную паузу.
/// </summary>
[DisallowMultipleComponent]
public class DaoSettingsPanelUI : MonoBehaviour
{
    private const string PauseOwner = "DaoSettingsPanelUI";
    private const float WindowWidth = 1220f;
    private const float WindowHeight = 800f;

    private SkillListUI skills;
    private DaoTreeUI tree;
    private AlchemyPanelUI alchemy;
    private RectTransform content;
    private Button[] tabButtons;
    private Image[] tabBackgrounds;
    private bool built;

    public bool IsOpen { get; private set; }
    public int ActiveTab { get; private set; }
    public int TabCount => DaoSettingsPanelModel.TabCount;
    public string ActiveTabLabel => DaoSettingsPanelModel.GetTabLabel(ActiveTab);

    /// <summary>Собирает окно и встраивает в него существующие панели-секции.</summary>
    public void Build(SkillListUI skillList, DaoTreeUI daoTree, AlchemyPanelUI alchemyPanel, Transform parent)
    {
        if (built) return;
        built = true;
        skills = skillList;
        tree = daoTree;
        alchemy = alchemyPanel;

        var root = (RectTransform)transform;
        root.SetParent(parent, false);
        CultivationUIFactory.Stretch(root);

        Image dim = CultivationUIFactory.CreateImage("Dim", root, new Color(0.02f, 0.02f, 0.03f, 0.82f));
        CultivationUIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        Image windowImage = CultivationUIFactory.CreatePanel("Window", root, new Color(0.05f, 0.055f, 0.07f, 0.98f));
        CultivationUIFactory.Place(windowImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            Vector2.zero, new Vector2(WindowWidth, WindowHeight));
        RectTransform window = windowImage.rectTransform;

        TextMeshProUGUI title = CultivationUIFactory.CreateText("Title", window, "Настройки Дао", 30f,
            CultivationUIFactory.Gold, TextAlignmentOptions.TopLeft);
        CultivationUIFactory.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(28f, -20f), new Vector2(460f, 40f));

        Button close = CultivationUIFactory.CreateButton("Close", window, "×", new Vector2(38f, 38f),
            Close, CultivationUIFactory.Danger, 22f);
        CultivationUIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-18f, -16f), new Vector2(38f, 38f));

        BuildTabs(window);

        RectTransform contentRect = CultivationUIFactory.CreateRect("Content", window);
        CultivationUIFactory.Place(contentRect, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(24f, -116f), new Vector2(WindowWidth - 48f, WindowHeight - 140f));
        content = contentRect;

        if (skills != null) skills.AttachToHost(content, this);
        if (tree != null) tree.AttachToHost(content, this);
        if (alchemy != null) alchemy.AttachToHost(content, this);

        for (int i = 0; i < tabButtons.Length; i++)
        {
            if (tabButtons[i] == null) continue;
            if (DaoSettingsPanelModel.ClampTab(i) == DaoSettingsPanelModel.Craft && alchemy == null)
                tabButtons[i].interactable = false;
        }

        ActiveTab = DaoSettingsPanelModel.Techniques;
        RefreshTabColors();
        gameObject.SetActive(false);
    }

    private void BuildTabs(RectTransform window)
    {
        tabButtons = new Button[DaoSettingsPanelModel.TabCount];
        tabBackgrounds = new Image[DaoSettingsPanelModel.TabCount];

        for (int i = 0; i < DaoSettingsPanelModel.TabCount; i++)
        {
            int captured = i;
            string label = DaoSettingsPanelModel.TabLabels[i];
            Button button = CultivationUIFactory.CreateButton("Tab " + label, window, label,
                new Vector2(180f, 40f), () => SelectTab(captured), CultivationUIFactory.Gold, 17f);
            CultivationUIFactory.Place((RectTransform)button.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(28f + i * 190f, -72f), new Vector2(180f, 40f));
            tabButtons[i] = button;
            tabBackgrounds[i] = button.targetGraphic as Image;
        }
    }

    /// <summary>Открывает панель на текущей (по умолчанию «Техники») вкладке.</summary>
    public void Open()
    {
        OpenTab(ActiveTab);
    }

    /// <summary>Открывает панель и сразу переключает на нужную вкладку.</summary>
    public void OpenTab(DaoSettingsTab tab)
    {
        OpenTab((int)tab);
    }

    public void OpenTab(int index)
    {
        index = DaoSettingsPanelModel.ClampTab(index);
        if (!IsOpen)
        {
            IsOpen = true;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            GameMenuController.Instance?.OpenPanel(gameObject);
            PauseCoordinator.Acquire(PauseOwner);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        SelectTab(index);
    }

    public void Close()
    {
        if (!IsOpen) return;

        if (skills != null) skills.CloseHosted();
        if (tree != null) tree.CloseHosted();
        if (alchemy != null) alchemy.CloseHosted();

        IsOpen = false;
        gameObject.SetActive(false);
        GameMenuController.Instance?.NotifyClosed(gameObject);
        PauseCoordinator.Release(PauseOwner);
    }

    public void SelectTab(int index)
    {
        index = DaoSettingsPanelModel.ClampTab(index);
        ActiveTab = index;
        RefreshTabColors();

        if (!built) return;

        if (skills != null) skills.CloseHosted();
        if (tree != null) tree.CloseHosted();
        if (alchemy != null) alchemy.CloseHosted();

        switch (index)
        {
            case DaoSettingsPanelModel.Techniques:
                if (skills != null) skills.OpenHosted();
                break;
            case DaoSettingsPanelModel.DaoTree:
                if (tree != null) tree.OpenHosted();
                break;
            case DaoSettingsPanelModel.Craft:
                if (alchemy != null) alchemy.OpenHosted();
                break;
        }
    }

    private void RefreshTabColors()
    {
        if (tabBackgrounds == null) return;
        for (int i = 0; i < tabBackgrounds.Length; i++)
        {
            if (tabBackgrounds[i] == null) continue;
            tabBackgrounds[i].color = i == ActiveTab
                ? new Color(0.28f, 0.23f, 0.14f, 1f)
                : CultivationUIFactory.PanelLight;
        }
    }

    private void OnDestroy()
    {
        if (IsOpen)
        {
            if (skills != null) skills.CloseHosted();
            if (tree != null) tree.CloseHosted();
            if (alchemy != null) alchemy.CloseHosted();
            GameMenuController.Instance?.NotifyClosed(gameObject);
            IsOpen = false;
        }

        PauseCoordinator.Release(PauseOwner);
    }
}
