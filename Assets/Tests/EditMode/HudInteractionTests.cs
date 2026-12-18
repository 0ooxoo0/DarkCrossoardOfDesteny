using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using DarkCrossroad.World;

/// <summary>
/// Интерактивный HUD (5C-2): хит-тест миникарты и кнопки полной карты, обвязка карты,
/// объединённая панель «Настройки Дао» (3 вкладки и маршрутизация секций),
/// клик по HP → окно культивации без старта медитации, клик по чипу «Знамения».
/// </summary>
public class HudInteractionTests
{
    private const System.Reflection.BindingFlags Private =
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    private readonly List<Object> created = new List<Object>();
    private float savedTimeScale;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    [SetUp]
    public void SetUp()
    {
        savedTimeScale = Time.timeScale;
        HudAltModeController.ResetForTests();
        PauseCoordinator.ResetForTests();
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        created.Clear();
        HudAltModeController.ResetForTests();
        PauseCoordinator.ResetForTests();
        Time.timeScale = savedTimeScale;
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private RectTransform CreateRect(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        Track(go);
        return (RectTransform)go.transform;
    }

    [Test]
    public void MinimapHitTest_ConvertsBottomLeftMouseToImguiTopLeft()
    {
        Rect rect = MapOverlayModel.MinimapRect(1920f, 200f, 12f);
        Assert.That(rect.x, Is.EqualTo(1708f).Within(0.01f));
        Assert.That(rect.y, Is.EqualTo(12f).Within(0.01f));
        Assert.That(rect.width, Is.EqualTo(200f).Within(0.01f));
        Assert.That(rect.height, Is.EqualTo(200f).Within(0.01f));

        // Нижняя часть миникарты на экране — верхняя в IMGUI-координатах.
        Assert.That(MapOverlayModel.IsPointerOverMinimap(new Vector2(1800f, 880f), 1920f, 1080f), Is.True,
            "Точка в нижней части миникарты обязана попадать в неё после переворота Y.");
        Assert.That(MapOverlayModel.IsPointerOverMinimap(new Vector2(1800f, 1060f), 1920f, 1080f), Is.True,
            "Верхняя часть миникарты тоже попадает.");
        Assert.That(MapOverlayModel.IsPointerOverMinimap(new Vector2(1700f, 880f), 1920f, 1080f), Is.False,
            "Левее миникарты — промах.");
        Assert.That(MapOverlayModel.IsPointerOverMinimap(new Vector2(1910f, 880f), 1920f, 1080f), Is.False,
            "Правее миникарты — промах.");
        Assert.That(MapOverlayModel.IsPointerOverMinimap(new Vector2(1800f, 50f), 1920f, 1080f), Is.False,
            "Без переворота Y эта точка ошибочно считалась бы попаданием в миникарту.");
    }

    [Test]
    public void FullMapButtons_LabelsLayoutAndNoOverlap()
    {
        Rect mapRect = MapOverlayModel.FullMapRect(1920f, 1080f);
        MapOverlayButtonLayout[] layouts = MapOverlayModel.BuildFullMapButtons(1920f, 1080f, mapRect);

        Assert.That(layouts, Has.Length.EqualTo(3));
        Assert.That(layouts[0].Button, Is.EqualTo(MapOverlayButton.Inventory));
        Assert.That(layouts[0].Label, Is.EqualTo("Инвентарь"));
        Assert.That(layouts[1].Button, Is.EqualTo(MapOverlayButton.DaoSettings));
        Assert.That(layouts[1].Label, Is.EqualTo("Настройки Дао"));
        Assert.That(layouts[2].Button, Is.EqualTo(MapOverlayButton.Close));
        Assert.That(layouts[2].Label, Is.EqualTo("Закрыть"));

        for (int i = 0; i < layouts.Length; i++)
        {
            Rect r = layouts[i].Rect;
            Assert.That(r.xMin, Is.GreaterThanOrEqualTo(12f));
            Assert.That(r.xMax, Is.LessThanOrEqualTo(1920f - 12f));
            Assert.That(r.yMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(r.yMax, Is.LessThanOrEqualTo(1080f));
            Assert.That(mapRect.Overlaps(r), Is.False,
                "На 16:9 кнопки стоят столбцом справа от карты и не перекрывают её.");
        }

        // Узкий экран 4:3: кнопки всё равно внутри экрана (переносятся ближе к карте).
        Rect narrowMap = MapOverlayModel.FullMapRect(1024f, 768f);
        MapOverlayButtonLayout[] narrow = MapOverlayModel.BuildFullMapButtons(1024f, 768f, narrowMap);
        for (int i = 0; i < narrow.Length; i++)
        {
            Rect r = narrow[i].Rect;
            Assert.That(r.xMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(r.xMax, Is.LessThanOrEqualTo(1024f));
            Assert.That(r.yMax, Is.LessThanOrEqualTo(768f));
        }
    }

    [Test]
    public void WorldMapOverlay_OpenCloseToggle_HudHiddenAndCallbacks()
    {
        var host = Track(new GameObject("MapOverlayStateProbe"));
        WorldMapOverlay overlay = host.AddComponent<WorldMapOverlay>();

        Assert.That(overlay.IsFullMapOpen, Is.False);
        Assert.That(overlay.HudHidden, Is.False);

        overlay.OpenFullMap();
        Assert.That(overlay.IsFullMapOpen, Is.True);
        overlay.CloseFullMap();
        Assert.That(overlay.IsFullMapOpen, Is.False);
        overlay.ToggleFullMap();
        Assert.That(overlay.IsFullMapOpen, Is.True);
        overlay.ToggleFullMap();
        Assert.That(overlay.IsFullMapOpen, Is.False);

        overlay.SetHudHidden(true);
        Assert.That(overlay.HudHidden, Is.True);
        overlay.SetHudHidden(false);
        Assert.That(overlay.HudHidden, Is.False);

        int inventoryRequests = 0;
        int daoRequests = 0;
        overlay.InventoryRequested += () => inventoryRequests++;
        overlay.DaoSettingsRequested += () => daoRequests++;

        overlay.OpenFullMap();
        overlay.RequestInventoryFromMap();
        Assert.That(inventoryRequests, Is.EqualTo(1));
        Assert.That(overlay.IsFullMapOpen, Is.False, "Кнопка «Инвентарь» закрывает карту перед панелью.");
        Assert.That(daoRequests, Is.EqualTo(0));

        overlay.OpenFullMap();
        overlay.RequestDaoSettingsFromMap();
        Assert.That(daoRequests, Is.EqualTo(1));
        Assert.That(overlay.IsFullMapOpen, Is.False, "Кнопка «Настройки Дао» закрывает карту перед панелью.");
    }

    [Test]
    public void MapOverlayPanelUI_SyncsCursorFlag_AndClosesOverModal()
    {
        var overlayHost = Track(new GameObject("MapOverlayPanelOverlay"));
        WorldMapOverlay overlay = overlayHost.AddComponent<WorldMapOverlay>();
        var panelHost = Track(new GameObject("MapOverlayPanelProbe"));
        MapOverlayPanelUI panel = panelHost.AddComponent<MapOverlayPanelUI>();
        panel.Bind(overlay);
        Assert.That(panel.IsBound, Is.True);

        overlay.OpenFullMap();
        panel.TickForTests();
        Assert.That(HudPointerMode.IsMapOverlayActive, Is.True,
            "Открытая полная карта сама владеет свободным курсором.");
        Assert.That(HudPointerMode.BlocksCombatInput, Is.True);

        overlay.CloseFullMap();
        panel.TickForTests();
        Assert.That(HudPointerMode.IsMapOverlayActive, Is.False);
        Assert.That(HudPointerMode.BlocksCombatInput, Is.False);

        // Любое другое меню поверх карты закрывает карту (без наложений).
        var inventoryHost = Track(new GameObject("MapOverlayInventoryProbe"));
        InventoryPanelUI inventory = inventoryHost.AddComponent<InventoryPanelUI>();
        inventory.Open();
        overlay.OpenFullMap();
        panel.TickForTests();
        Assert.That(overlay.IsFullMapOpen, Is.False,
            "Если открыт инвентарь/другое меню, полная карта закрывается.");
        Assert.That(HudPointerMode.IsMapOverlayActive, Is.False);
        inventory.Close();
    }

    [Test]
    public void MapOverlayPanelUI_RequestsOpenInventoryAndDaoSettings()
    {
        var overlayHost = Track(new GameObject("MapOverlayRequestOverlay"));
        WorldMapOverlay overlay = overlayHost.AddComponent<WorldMapOverlay>();
        var panelHost = Track(new GameObject("MapOverlayRequestProbe"));
        MapOverlayPanelUI panel = panelHost.AddComponent<MapOverlayPanelUI>();
        panel.Bind(overlay);

        var inventoryHost = Track(new GameObject("MapOverlayRequestInventory"));
        InventoryPanelUI inventory = inventoryHost.AddComponent<InventoryPanelUI>();

        overlay.OpenFullMap();
        overlay.RequestInventoryFromMap();
        Assert.That(inventory.IsOpen, Is.True, "Кнопка «Инвентарь» открывает инвентарь.");
        inventory.Close();
        Assert.That(inventory.IsOpen, Is.False);

        var daoHost = Track(new GameObject("MapOverlayRequestDao"));
        DaoSettingsPanelUI dao = daoHost.AddComponent<DaoSettingsPanelUI>();

        overlay.OpenFullMap();
        overlay.RequestDaoSettingsFromMap();
        Assert.That(dao.IsOpen, Is.True, "Кнопка «Настройки Дао» открывает объединённую панель.");
        Assert.That(dao.ActiveTab, Is.EqualTo(DaoSettingsPanelModel.Techniques));
        dao.Close();
        Assert.That(dao.IsOpen, Is.False);
    }

    [Test]
    public void DaoSettingsModel_HasThreeTabs_AndRoutesSectionsToHost()
    {
        Assert.That(DaoSettingsPanelModel.TabCount, Is.EqualTo(3));
        Assert.That(DaoSettingsPanelModel.TabLabels, Is.EqualTo(new[] { "Техники", "Древо Дао", "Крафт" }));
        Assert.That(DaoSettingsPanelModel.ClampTab(-5), Is.EqualTo(DaoSettingsPanelModel.Techniques));
        Assert.That(DaoSettingsPanelModel.ClampTab(99), Is.EqualTo(DaoSettingsPanelModel.Craft));
        Assert.That(DaoSettingsPanelModel.GetTabLabel(1), Is.EqualTo("Древо Дао"));
        Assert.That(DaoSettingsPanelModel.ResolveTabIndex("craft"), Is.EqualTo(DaoSettingsPanelModel.Craft));
        Assert.That(DaoSettingsPanelModel.ResolveTabIndex(null), Is.EqualTo(DaoSettingsPanelModel.Techniques));
        Assert.That((int)DaoSettingsTab.DaoTree, Is.EqualTo(DaoSettingsPanelModel.DaoTree));

        RectTransform content = CreateRect("DaoSettingsHostContent");
        var host = Track(new GameObject("DaoSettingsHostProbe", typeof(RectTransform)));
        DaoSettingsPanelUI hostPanel = host.AddComponent<DaoSettingsPanelUI>();

        var skillsGo = Track(new GameObject("HostedSkillsProbe", typeof(RectTransform)));
        SkillListUI skills = skillsGo.AddComponent<SkillListUI>();
        skills.AttachToHost(content, hostPanel);

        var treeGo = Track(new GameObject("HostedTreeProbe", typeof(RectTransform)));
        DaoTreeUI tree = treeGo.AddComponent<DaoTreeUI>();
        tree.AttachToHost(content, hostPanel);

        var alchemyGo = Track(new GameObject("HostedAlchemyProbe", typeof(RectTransform)));
        AlchemyPanelUI alchemy = alchemyGo.AddComponent<AlchemyPanelUI>();
        alchemy.AttachToHost(content, hostPanel);

        skills.Open();
        Assert.That(hostPanel.IsOpen, Is.True);
        Assert.That(hostPanel.ActiveTab, Is.EqualTo(DaoSettingsPanelModel.Techniques));
        hostPanel.Close();
        Assert.That(hostPanel.IsOpen, Is.False);

        tree.OpenFromPanel();
        Assert.That(hostPanel.IsOpen, Is.True);
        Assert.That(hostPanel.ActiveTab, Is.EqualTo(DaoSettingsPanelModel.DaoTree));
        hostPanel.Close();

        alchemy.OpenPortable();
        Assert.That(hostPanel.IsOpen, Is.True);
        Assert.That(hostPanel.ActiveTab, Is.EqualTo(DaoSettingsPanelModel.Craft));
        hostPanel.Close();
        Assert.That(hostPanel.IsOpen, Is.False);
    }

    [Test]
    public void DaoSettingsPanelUI_SelectTabAndClose_ReleasesPause()
    {
        var host = Track(new GameObject("DaoSettingsProbe", typeof(RectTransform)));
        DaoSettingsPanelUI panel = host.AddComponent<DaoSettingsPanelUI>();
        Assert.That(panel.TabCount, Is.EqualTo(3));

        panel.SelectTab(2);
        Assert.That(panel.ActiveTab, Is.EqualTo(2));
        Assert.That(panel.ActiveTabLabel, Is.EqualTo("Крафт"));
        panel.SelectTab(-10);
        Assert.That(panel.ActiveTab, Is.EqualTo(0));

        panel.OpenTab(DaoSettingsTab.DaoTree);
        Assert.That(panel.IsOpen, Is.True);
        Assert.That(panel.ActiveTab, Is.EqualTo(DaoSettingsPanelModel.DaoTree));
        Assert.That(PauseCoordinator.Owners.Contains("DaoSettingsPanelUI"), Is.True,
            "Открытая панель держит паузу через PauseCoordinator.");

        panel.Close();
        Assert.That(panel.IsOpen, Is.False);
        Assert.That(PauseCoordinator.Owners.Contains("DaoSettingsPanelUI"), Is.False,
            "Закрытие панели освобождает её владельца паузы.");

        // Уничтожение открытой панели тоже не должно оставлять залипшую паузу.
        // В EditMode Unity не вызывает OnDestroy у обычных MonoBehaviour, поэтому
        // проверяем сам обработчик жизненного цикла явно (в Play Mode его вызовет Unity).
        var secondHost = Track(new GameObject("DaoSettingsDestroyProbe", typeof(RectTransform)));
        DaoSettingsPanelUI second = secondHost.AddComponent<DaoSettingsPanelUI>();
        second.OpenTab(DaoSettingsPanelModel.Techniques);
        Assert.That(PauseCoordinator.Owners.Contains("DaoSettingsPanelUI"), Is.True);
        var onDestroy = typeof(DaoSettingsPanelUI).GetMethod("OnDestroy", Private);
        Assert.That(onDestroy, Is.Not.Null);
        onDestroy.Invoke(second, null);
        Object.DestroyImmediate(secondHost);
        created.Remove(secondHost);
        Assert.That(PauseCoordinator.Owners.Contains("DaoSettingsPanelUI"), Is.False);
    }

    [Test]
    public void VitalsClick_OpensMeditationScreen_WithoutStartingMeditation()
    {
        var screenHost = Track(new GameObject("VitalsClickScreen", typeof(RectTransform)));
        MeditationScreenUI screen = screenHost.AddComponent<MeditationScreenUI>();
        var meditationHost = Track(new GameObject("VitalsClickMeditationProbe"));
        MeditationController meditation = meditationHost.AddComponent<MeditationController>();
        var vitalsHost = Track(new GameObject("VitalsClickProbe", typeof(RectTransform)));
        PlayerVitalsUI vitals = vitalsHost.AddComponent<PlayerVitalsUI>();

        Assert.That(vitals is UnityEngine.EventSystems.IPointerClickHandler, Is.True,
            "Панель HP должна обрабатывать клик мышью (IPointerClickHandler).");

        vitals.ConfigureMeditationScreen(screen);
        vitals.OpenCultivationWindow();

        Assert.That(screen.IsOpen, Is.True, "Клик по HP открывает окно культивации.");
        Assert.That(meditation.IsMeditating, Is.False,
            "Клик по HP не должен запускать медитацию — только окно с кнопкой «Медитировать».");

        screen.Close();
        Assert.That(screen.IsOpen, Is.False);
    }

    [Test]
    public void RetentionChip_ClickHandler_OpensRetentionPanelSafely()
    {
        Assert.That(typeof(RetentionHudChipUI).GetMethod("OpenPanel"), Is.Not.Null,
            "У HUD-чипа «Знамения» должен быть обработчик клика.");
        Assert.That(typeof(DaoHudBarUI).GetMethod("OpenCultivationWindow"), Is.Not.Null);

        var chipHost = Track(new GameObject("RetentionChipClickProbe", typeof(RectTransform)));
        RetentionHudChipUI chip = chipHost.AddComponent<RetentionHudChipUI>();
        Assert.DoesNotThrow(() => chip.OpenPanel(),
            "Без инициализированной службы удержания клик по чипу не должен падать.");

        // Проверяем, что клик реально зовёт RetentionService.OpenPanel через панель-приёмник.
        var serviceHost = Track(new GameObject("RetentionChipServiceProbe"));
        RetentionService service = serviceHost.AddComponent<RetentionService>();
        var panelHost = Track(new GameObject("RetentionChipPanelProbe", typeof(RectTransform)));
        RetentionPanelUI panel = panelHost.AddComponent<RetentionPanelUI>();
        SetProperty(service, "Panel", panel);
        SetStaticProperty(typeof(RetentionService), "Instance", service);

        chip.OpenPanel();
        Assert.That(panel.IsOpen, Is.True, "Клик по чипу открывает «Знамения Небес».");
        panel.Close();
        Assert.That(panel.IsOpen, Is.False);
    }

    private static void SetProperty(object target, string name, object value)
    {
        System.Reflection.PropertyInfo property = target.GetType().GetProperty(name,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        Assert.That(property, Is.Not.Null, "Не найдено свойство " + name);
        property.SetValue(target, value);
    }

    private static void SetStaticProperty(System.Type type, string name, object value)
    {
        System.Reflection.PropertyInfo property = type.GetProperty(name,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.That(property, Is.Not.Null, "Не найдено статическое свойство " + name);
        property.SetValue(null, value);
    }
}
