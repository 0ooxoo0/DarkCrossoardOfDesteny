using System;
using DarkCrossroad.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Проверки чистой модели UI «Знамение Небес»: строки HUD, таймер, задания,
/// печать дня, серия, товары лавки и причины недоступности.
/// </summary>
public class RetentionUiTests
{
    private ItemCatalog catalog;

    [SetUp]
    public void SetUp()
    {
        catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/Items/ItemCatalog.asset");
        Assert.That(catalog, Is.Not.Null);
    }

    private RetentionConfig MakeConfig()
    {
        RetentionConfig config = RetentionConfig.CreateDefault();
        config.ResolveMissingItems(catalog);
        return config;
    }

    private RetentionState MakeState(string dayKey = "2026-01-10", int seed = 4242)
    {
        return RetentionState.CreateNew(MakeConfig(), seed, dayKey);
    }

    private static void DestroyConfig(RetentionConfig config)
    {
        if (config != null) UnityEngine.Object.DestroyImmediate(config);
    }

    [Test]
    public void HudModel_FormatsOmenTimerStonesAndStreak()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");

            Assert.That(RetentionPanelModel.FormatResetCountdown(new DateTime(2026, 1, 10, 23, 0, 0)),
                Is.EqualTo("до 01:00"));
            Assert.That(RetentionPanelModel.FormatResetCountdown(new DateTime(2026, 1, 10, 0, 0, 0)),
                Is.EqualTo("до 23:59"));

            var now = new DateTime(2026, 1, 10, 23, 0, 0);
            string omenLine = RetentionPanelModel.FormatHudOmenLine(state, now);
            Assert.That(omenLine, Is.EqualTo("Знамение: " + state.Omen.Name + " · до 01:00"));
            Assert.That(omenLine, Does.Contain("Час "));

            Assert.That(RetentionPanelModel.FormatHudStonesLine(state),
                Is.EqualTo("Духовные камни: 5 · Серия: 1 дн."));
            Assert.That(RetentionPanelModel.FormatHudTasksLine(state), Is.EqualTo("Испытания: 0 / 4"));
            Assert.That(RetentionPanelModel.FormatStreakLine(state),
                Is.EqualTo("Серия: 1 дн. · награда сегодня +5"));

            state.Refresh("2026-01-11");
            Assert.That(RetentionPanelModel.FormatStreakLine(state),
                Is.EqualTo("Серия: 2 дн. · награда сегодня +5"));
            Assert.That(RetentionPanelModel.GetStreakCycleDay(state), Is.EqualTo(2));
            Assert.That(RetentionPanelModel.IsStreakDayMarked(state, 1), Is.True);
            Assert.That(RetentionPanelModel.IsStreakDayMarked(state, 2), Is.True);
            Assert.That(RetentionPanelModel.IsStreakDayMarked(state, 3), Is.False);

            state.Refresh("2026-01-13"); // разрыв → streak=1
            Assert.That(RetentionPanelModel.GetStreakCycleDay(state), Is.EqualTo(1));

            var card = RetentionState.CreateNew(config, 4242, "2026-01-10");
            Assert.That(RetentionPanelModel.FormatOmenCardTitle(card), Does.StartWith("Знамение дня: "));
            Assert.That(RetentionPanelModel.FormatOmenDescription(card), Is.Not.Empty);
            Assert.That(RetentionPanelModel.FormatOmenEffect(card), Is.Not.Empty);
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void HudLayout_DoesNotOverlapMinimap_AtResolutions()
    {
        float[] widths = { 1280f, 1366f, 1600f, 1920f, 1920f, 2560f, 2560f, 3840f };
        float[] heights = { 720f, 768f, 900f, 1080f, 1200f, 1440f, 1080f, 2160f };
        float minimapBottom = MapOverlayModel.MinimapMargin + MapOverlayModel.MinimapSize;

        for (int i = 0; i < widths.Length; i++)
        {
            float scale = RetentionHudLayout.CanvasScaleFor(widths[i], heights[i]);
            Vector2 position = RetentionHudLayout.ComputeAnchoredPosition(scale);
            float chipTopPixels = -position.y * scale;
            float gapPixels = chipTopPixels - minimapBottom;
            Assert.That(gapPixels, Is.GreaterThanOrEqualTo(RetentionHudLayout.ChipGapPixels - 0.01f),
                "Чип на " + widths[i] + "×" + heights[i] + " перекрывается миникартой (зазор " + gapPixels + " px).");
            Assert.That(gapPixels, Is.EqualTo(RetentionHudLayout.ChipGapPixels).Within(0.01f),
                "Зазор под миникартой должен быть одинаковым в пикселях на " + widths[i] + "×" + heights[i] + ".");
            Assert.That(chipTopPixels, Is.EqualTo(220f).Within(0.01f));
        }

        // Чип целиком под миникартой: высота 92 px в единицах канваса.
        Assert.That(RetentionHudLayout.ChipHeight, Is.EqualTo(92f));
        Assert.That(RetentionHudLayout.ComputeAnchoredPosition(0f), Is.EqualTo(RetentionHudLayout.ComputeAnchoredPosition(1f)),
            "Некорректный масштаб страхуется значением 1.");
        Assert.That(RetentionHudLayout.CanvasScaleFor(0f, 0f), Is.GreaterThan(0.01f));
    }

    [Test]
    public void HudLayout_AlignsRightMargin()
    {
        float[] widths = { 1280f, 1366f, 1600f, 1920f, 1920f, 2560f, 2560f, 3840f };
        float[] heights = { 720f, 768f, 900f, 1080f, 1200f, 1440f, 1080f, 2160f };

        for (int i = 0; i < widths.Length; i++)
        {
            float scale = RetentionHudLayout.CanvasScaleFor(widths[i], heights[i]);
            Vector2 position = RetentionHudLayout.ComputeAnchoredPosition(scale);
            float rightMarginPixels = -position.x * scale;
            Assert.That(rightMarginPixels, Is.EqualTo(MapOverlayModel.MinimapMargin).Within(1f),
                "Правый край чипа должен совпадать с отступом миникарты на " + widths[i] + "×" + heights[i] + ".");
        }

        // 1920×1080: scale = 1, отступ справа 12, верх 220 (низ миникарты 212 + зазор 8).
        Assert.That(RetentionHudLayout.CanvasScaleFor(1920f, 1080f), Is.EqualTo(1f).Within(0.001f));
        Vector2 fullHd = RetentionHudLayout.ComputeAnchoredPosition(1f);
        Assert.That(fullHd, Is.EqualTo(new Vector2(-12f, -220f)));
    }

    [Test]
    public void HudModel_FormatsTasksLine_ForProgressReadyAndClaimed()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            Assert.That(RetentionPanelModel.FormatHudTasksLine(state), Is.EqualTo("Испытания: 0 / 4"));
            Assert.That(RetentionPanelModel.HasClaimableRewards(state), Is.False);

            state.RegisterMeditationSeconds(60f);
            Assert.That(RetentionPanelModel.FormatHudTasksLine(state), Is.EqualTo("Забрать награды: +8 камней"));
            Assert.That(RetentionPanelModel.HasClaimableRewards(state), Is.True);

            Assert.That(state.TryClaimTask(RetentionDailyTasks.Meditate), Is.True);
            Assert.That(RetentionPanelModel.FormatHudTasksLine(state), Is.EqualTo("Испытания: 1 / 4"));
            Assert.That(RetentionPanelModel.HasClaimableRewards(state), Is.False);

            CompleteAllActiveTasksForUi(state);
            int pending = 0;
            for (int i = 0; i < state.TaskCount; i++)
            {
                if (!state.IsTaskClaimed(i)) pending += state.GetTaskReward(i);
            }
            pending += state.DaySealRewardNow;
            Assert.That(RetentionPanelModel.FormatHudTasksLine(state),
                Is.EqualTo("Забрать награды: +" + pending + " камней"),
                "Готовые задания + печать дня = добор до 50 камней в день.");
            Assert.That(state.TryClaimAllReady(), Is.EqualTo(pending));
            Assert.That(RetentionPanelModel.FormatHudTasksLine(state), Is.EqualTo("Испытания: 4 / 4 · Печать забрана"));
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void ReturnSummary_FormatsTwoLineBanner()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            Assert.That(RetentionPanelModel.BuildReturnSummary(state), Is.Null);
            Assert.That(RetentionPanelModel.FormatReturnSummary(state), Is.Empty);

            state.Refresh("2026-01-11");
            RetentionReturnSummary summary = RetentionPanelModel.BuildReturnSummary(state);
            Assert.That(summary, Is.Not.Null);
            Assert.That(summary.Line1, Does.Contain("Прошёл 1 день"));
            Assert.That(summary.Line1, Does.Contain("Серия: 2 дн. продолжается"));
            Assert.That(summary.Line2, Does.Contain("Новое Знамение дня: " + state.Omen.Name));
            Assert.That(RetentionPanelModel.FormatReturnSummary(state),
                Is.EqualTo("Прошёл 1 день · Серия: 2 дн. продолжается · Новое Знамение дня: " + state.Omen.Name));

            state.Refresh("2026-01-14");
            RetentionReturnSummary broken = RetentionPanelModel.BuildReturnSummary(state);
            Assert.That(broken, Is.Not.Null);
            Assert.That(broken.Line1, Does.Contain("Серия прервана (была 2)"));
            Assert.That(broken.Line2, Does.Contain("Новое Знамение: " + state.Omen.Name));
            Assert.That(state.DismissReturnSummary(), Is.True);
            Assert.That(RetentionPanelModel.BuildReturnSummary(state), Is.Null);
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void TaskHints_CoverAllSixPoolTasks()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            Assert.That(RetentionPanelModel.GetTaskHint(RetentionDailyTasks.Meditate, 60),
                Is.EqualTo("Медитируйте 60 с (B)"));
            Assert.That(RetentionPanelModel.GetTaskHint(RetentionDailyTasks.Cast, 8),
                Is.EqualTo("Примените способности 8 раз (1–5)"));
            Assert.That(RetentionPanelModel.GetTaskHint(RetentionDailyTasks.Xp, 120),
                Is.EqualTo("Получите 120 опыта Ци"));
            string brewHint = RetentionPanelModel.GetTaskHint(RetentionDailyTasks.Brew, 1);
            Assert.That(brewHint, Does.Contain("Сварите пилюлю у печи (E) или в походном крафте"));
            Assert.That(brewHint, Does.Contain("мясо"), "Подсказка закрывает скрытую зависимость лечебной пилюли от мяса.");
            Assert.That(RetentionPanelModel.GetTaskHint(RetentionDailyTasks.Gather, 3),
                Is.EqualTo("Соберите 3 травы в мире"));
            Assert.That(RetentionPanelModel.GetTaskHint(RetentionDailyTasks.Hunt, 2),
                Is.EqualTo("Добудьте 2 материалов зверя (охота/манекены)"));
            Assert.That(RetentionPanelModel.GetTaskHint("unknown", 1), Is.Empty);

            for (int i = 0; i < config.Tasks.Count; i++)
            {
                RetentionTaskConfig task = config.Tasks[i];
                string hint = RetentionPanelModel.GetTaskHint(task.id, task.target);
                Assert.That(hint, Is.Not.Null.And.Not.Empty, "Нет подсказки для " + task.id);
            }
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void FormatTaskCompletedToast_AndAllTasksToast()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            Assert.That(RetentionPanelModel.FormatTaskCompletedToast(state, 0),
                Is.EqualTo("Испытание выполнено: «Дыхание Небес» — награда +8 камней ждёт в «Знамениях»"));
            Assert.That(RetentionPanelModel.FormatTaskCompletedToast(state, -1), Is.Empty);
            Assert.That(RetentionPanelModel.FormatTaskCompletedToast(state, 99), Is.Empty);
            Assert.That(RetentionPanelModel.FormatTaskCompletedToast(null, 0), Is.Empty);

            CompleteAllActiveTasksForUi(state);
            string allToast = RetentionPanelModel.FormatAllTasksToast(state);
            Assert.That(allToast, Is.EqualTo("Все испытания выполнены — Печать дня (+" + state.DaySealRewardNow +
                                             ") доступна в «Знамениях»"));
            Assert.That(allToast, Does.Contain("Печать дня (+" + state.DaySealRewardNow + ")"));
            Assert.That(RetentionPanelModel.FormatAllTasksToast(null), Does.Contain("Печать дня"));
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void RowModel_IncludesHint()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            RetentionTaskRowModel[] rows = RetentionPanelModel.BuildTaskRows(state);
            Assert.That(rows, Has.Length.EqualTo(4));
            for (int i = 0; i < rows.Length; i++)
            {
                Assert.That(rows[i].Hint, Is.Not.Null.And.Not.Empty, "Строка задания должна содержать подсказку: " + rows[i].Id);
                Assert.That(rows[i].Hint, Is.EqualTo(RetentionPanelModel.GetTaskHint(rows[i].Id, rows[i].Target)));
            }
            RetentionTaskRowModel meditate = FindTaskRow(rows, RetentionDailyTasks.Meditate);
            Assert.That(meditate, Is.Not.Null);
            Assert.That(meditate.Hint, Does.Contain("Медитируйте 60 с (B)"));
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void TaskRows_ShowProgressReadyAndClaimedStates()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            RetentionTaskRowModel[] rows = RetentionPanelModel.BuildTaskRows(state);
            Assert.That(rows, Has.Length.EqualTo(4));
            Assert.That(rows[0].Id, Is.EqualTo(RetentionDailyTasks.Meditate));
            Assert.That(FindTaskRow(rows, RetentionDailyTasks.Meditate), Is.Not.Null);

            RetentionTaskRowModel meditate = FindTaskRow(rows, RetentionDailyTasks.Meditate);
            Assert.That(meditate.Title, Is.EqualTo("Дыхание Небес"));
            Assert.That(meditate.ProgressText, Is.EqualTo("0 / 60"));
            Assert.That(meditate.State, Is.EqualTo(RetentionTaskRowState.InProgress));
            Assert.That(meditate.ButtonLabel, Is.EqualTo("В процессе"));
            Assert.That(meditate.CanClaim, Is.False);
            Assert.That(meditate.Progress01, Is.EqualTo(0f).Within(0.001f));

            state.RegisterMeditationSeconds(30f);
            rows = RetentionPanelModel.BuildTaskRows(state);
            meditate = FindTaskRow(rows, RetentionDailyTasks.Meditate);
            Assert.That(meditate.ProgressText, Is.EqualTo("30 / 60"));
            Assert.That(meditate.Progress01, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(meditate.State, Is.EqualTo(RetentionTaskRowState.InProgress));

            state.RegisterMeditationSeconds(30f);
            rows = RetentionPanelModel.BuildTaskRows(state);
            meditate = FindTaskRow(rows, RetentionDailyTasks.Meditate);
            Assert.That(meditate.ProgressText, Is.EqualTo("60 / 60"));
            Assert.That(meditate.RewardText, Is.EqualTo("+8 камней"));
            Assert.That(meditate.Progress01, Is.EqualTo(1f).Within(0.001f));
            Assert.That(meditate.State, Is.EqualTo(RetentionTaskRowState.Ready));
            Assert.That(meditate.ButtonLabel, Is.EqualTo("Забрать"));
            Assert.That(meditate.CanClaim, Is.True);

            Assert.That(state.TryClaimTask(RetentionDailyTasks.Meditate), Is.True);
            rows = RetentionPanelModel.BuildTaskRows(state);
            meditate = FindTaskRow(rows, RetentionDailyTasks.Meditate);
            Assert.That(meditate.State, Is.EqualTo(RetentionTaskRowState.Claimed));
            Assert.That(meditate.ButtonLabel, Is.EqualTo("Забрано"));
            Assert.That(meditate.CanClaim, Is.False);
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void SealAndClaimAll_ReflectCompletionStates()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            Assert.That(RetentionPanelModel.FormatSealProgress(state), Is.EqualTo("Выполнено заданий: 0 / 4"));
            Assert.That(RetentionPanelModel.FormatSealButtonLabel(state), Does.Contain("Печать дня"));
            Assert.That(RetentionPanelModel.FormatSealReason(state), Does.Contain("Выполните все 4"));
            Assert.That(RetentionPanelModel.IsClaimAllEnabled(state), Is.False);

            CompleteAllActiveTasksForUi(state);

            Assert.That(RetentionPanelModel.FormatSealProgress(state), Is.EqualTo("Выполнено заданий: 4 / 4"));
            int sealReward = state.DaySealRewardNow;
            int taskRewards = SumActiveTaskRewardsForUi(state);
            Assert.That(sealReward + taskRewards, Is.EqualTo(50));
            Assert.That(RetentionPanelModel.FormatSealButtonLabel(state),
                Is.EqualTo("Забрать печать (+" + sealReward + ")"));
            Assert.That(RetentionPanelModel.FormatSealReason(state), Does.Contain("Все испытания выполнены"));
            Assert.That(RetentionPanelModel.IsClaimAllEnabled(state), Is.True);

            Assert.That(state.TryClaimSeal(), Is.True);
            Assert.That(RetentionPanelModel.FormatSealButtonLabel(state), Is.EqualTo("Печать забрана"));
            Assert.That(RetentionPanelModel.FormatSealReason(state), Does.Contain("уже получена"));
            Assert.That(RetentionPanelModel.IsClaimAllEnabled(state), Is.True, "Задания ещё можно забрать.");

            Assert.That(state.TryClaimAllReady(), Is.EqualTo(taskRewards));
            Assert.That(RetentionPanelModel.IsClaimAllEnabled(state), Is.False);
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void ShopRows_ShowReasonsForStonesLimitAndInventorySpace()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            var invHost = new GameObject("RetentionUiInventory");
            Inventory inventory = invHost.AddComponent<Inventory>();

            try
            {
                state.Data.stones = 0;
                RetentionShopRowModel[] rows = RetentionPanelModel.BuildShopRows(state, inventory);
                Assert.That(rows, Has.Length.EqualTo(12));

                RetentionShopRowModel qi = FindRow(rows, "qi_return");
                Assert.That(qi, Is.Not.Null);
                Assert.That(qi.PriceText, Is.EqualTo("10 камней"));
                Assert.That(qi.LimitText, Is.EqualTo("Осталось: 3 / 3"));
                Assert.That(qi.CanBuy, Is.False);
                Assert.That(qi.Reason, Does.Contain("Не хватает духовных камней"));
                Assert.That(qi.ButtonLabel, Is.EqualTo("Купить"));

                RetentionShopRowModel herb = FindRow(rows, "herb_mortal");
                Assert.That(herb, Is.Not.Null);
                Assert.That(herb.QuantityText, Is.EqualTo("×2"));
                Assert.That(herb.PriceText, Is.EqualTo("6 камней"));

                // Лимит исчерпан.
                state.Data.stones = 100;
                for (int i = 0; i < 3; i++)
                    Assert.That(state.TryBuy("qi_return", inventory, out _), Is.True);
                rows = RetentionPanelModel.BuildShopRows(state, inventory);
                qi = FindRow(rows, "qi_return");
                Assert.That(qi.Remaining, Is.EqualTo(0));
                Assert.That(qi.LimitText, Is.EqualTo("Осталось: 0 / 3"));
                Assert.That(qi.CanBuy, Is.False);
                Assert.That(qi.Reason, Does.Contain("Лимит"));

                // Нет места в инвентаре.
                var filler = ScriptableObject.CreateInstance<ItemData>();
                filler.itemId = "ui_filler";
                filler.itemName = "Filler";
                filler.stackable = false;
                filler.maxStackSize = 1;
                filler.type = ItemType.Misc;
                int freeSpace = inventory.GetFreeSpace(filler);
                Assert.That(freeSpace, Is.GreaterThan(0));
                Assert.That(inventory.AddItem(filler, freeSpace), Is.True);

                RetentionState state2 = RetentionState.CreateNew(config, 4242, "2026-01-10");
                state2.Data.stones = 100;
                rows = RetentionPanelModel.BuildShopRows(state2, inventory);
                RetentionShopRowModel healing = FindRow(rows, "healing");
                Assert.That(healing, Is.Not.Null);
                Assert.That(healing.CanBuy, Is.False);
                Assert.That(healing.Reason, Does.Contain("места"));

                UnityEngine.Object.DestroyImmediate(filler);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(invHost);
            }
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void WeeklyRows_ReflectProgressAndClaimedState()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-05");
            Assert.That(RetentionPanelModel.TabPath, Is.EqualTo("Путь"));
            Assert.That(RetentionPanelModel.FormatWeeklyLegend(), Does.Contain("понедельник"));

            RetentionWeeklyRowModel[] rows = RetentionPanelModel.BuildWeeklyRows(state);
            Assert.That(rows, Has.Length.EqualTo(3));
            Assert.That(rows[0].Title, Is.EqualTo("Дыхание Луны"));
            Assert.That(rows[0].ProgressText, Is.EqualTo("0 / 600"));
            Assert.That(rows[0].RewardText, Is.EqualTo("+25 камней"));
            Assert.That(rows[0].ButtonLabel, Is.EqualTo("В процессе"));
            Assert.That(rows[0].CanClaim, Is.False);
            Assert.That(rows[2].Title, Is.EqualTo("Алхимический долг"));

            state.RegisterMeditationSeconds(600f);
            for (int i = 0; i < 40; i++) state.RegisterAbilityCast();
            for (int i = 0; i < 3; i++) state.RegisterCraft();

            rows = RetentionPanelModel.BuildWeeklyRows(state);
            Assert.That(rows[0].ProgressText, Is.EqualTo("600 / 600"));
            Assert.That(rows[0].Progress01, Is.EqualTo(1f).Within(0.001f));
            Assert.That(rows[0].CanClaim, Is.True);
            Assert.That(rows[0].ButtonLabel, Is.EqualTo("Забрать"));
            Assert.That(rows[1].ProgressText, Is.EqualTo("40 / 40"));
            Assert.That(rows[1].CanClaim, Is.True);
            Assert.That(rows[2].ProgressText, Is.EqualTo("3 / 3"));
            Assert.That(rows[2].RewardText, Is.EqualTo("+30 камней"));

            Assert.That(state.TryClaimWeekly(0), Is.True);
            rows = RetentionPanelModel.BuildWeeklyRows(state);
            Assert.That(rows[0].Claimed, Is.True);
            Assert.That(rows[0].ButtonLabel, Is.EqualTo("Получено"));
            Assert.That(rows[0].CanClaim, Is.False);
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    [Test]
    public void PauseMenuLayout_ExtraButtons_AreSeparate_AndInsideBackground()
    {
        Rect tutorial = PauseMenuButtonLayout.GetTutorialRect();
        Rect retention = PauseMenuButtonLayout.GetRetentionRect();

        Assert.That(tutorial.Overlaps(retention), Is.False, "Кнопки «Обучение» и «Знамения» не должны пересекаться.");
        Assert.That(PauseMenuButtonLayout.IsInsideBackground(tutorial), Is.True,
            "«Обучение» должно помещаться внутри фона 1820×980.");
        Assert.That(PauseMenuButtonLayout.IsInsideBackground(retention), Is.True,
            "«Знамения» должно помещаться внутри фона 1820×980.");

        // Основная сетка кнопок 200×200: x = -450,-150,150,450; y = ±150.
        float[] columns = { -450f, -150f, 150f, 450f };
        float[] rows = { -150f, 150f };
        for (int i = 0; i < columns.Length; i++)
        {
            for (int j = 0; j < rows.Length; j++)
            {
                var main = new Rect(columns[i] - 100f, rows[j] - 100f, 200f, 200f);
                Assert.That(tutorial.Overlaps(main), Is.False, "«Обучение» перекрывает основную кнопку.");
                Assert.That(retention.Overlaps(main), Is.False, "«Знамения» перекрывают основную кнопку.");
            }
        }

        var rectHost = new GameObject("PauseLayoutRect", typeof(RectTransform));
        try
        {
            var rect = (RectTransform)rectHost.transform;
            PauseMenuButtonLayout.Apply(rect, PauseMenuButtonLayout.RetentionCenter);
            Assert.That(rect.anchoredPosition, Is.EqualTo(PauseMenuButtonLayout.RetentionCenter));
            Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(PauseMenuButtonLayout.ButtonSize, PauseMenuButtonLayout.ButtonSize)));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(rectHost);
        }
    }

    [Test]
    public void ShopStatus_KeepsActionResult_AndResetsOnReopenOrTabSwitch()
    {
        RetentionConfig config = MakeConfig();
        var invHost = new GameObject("RetentionUiStatusInventory");
        Inventory inventory = invHost.AddComponent<Inventory>();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            state.Data.stones = 0;
            RetentionShopRowModel[] rows = RetentionPanelModel.BuildShopRows(state, inventory);
            Assert.That(rows, Is.Not.Empty);
            string firstBlockedReason = RetentionPanelModel.FormatShopStatusMessage(null, rows);
            Assert.That(firstBlockedReason, Does.Contain("Не хватает духовных камней"));

            var status = new RetentionShopStatusModel();
            Assert.That(status.HasMessage, Is.False);

            status.SetPurchaseResult(true, null);
            Assert.That(status.Kind, Is.EqualTo(RetentionShopStatusKind.Success));
            Assert.That(RetentionPanelModel.FormatShopStatusMessage(status, rows),
                Is.EqualTo(RetentionShopStatusModel.PurchaseSuccessMessage));
            Assert.That(RetentionPanelModel.IsShopStatusSuccess(status), Is.True);

            // Повторный Refresh сохраняет результат действия, пока статус не сброшен.
            Assert.That(RetentionPanelModel.FormatShopStatusMessage(status, rows),
                Is.EqualTo("Покупка совершена"));
            status.Reset();
            Assert.That(status.HasMessage, Is.False);
            Assert.That(RetentionPanelModel.IsShopStatusSuccess(status), Is.False);
            Assert.That(RetentionPanelModel.FormatShopStatusMessage(status, rows),
                Is.EqualTo(firstBlockedReason));
            Assert.That(RetentionPanelModel.FormatShopStatusMessage(status, rows),
                Is.Not.EqualTo("Покупка совершена"),
                "После открытия/смены вкладки/закрытия ложное «Покупка совершена» не остаётся.");

            // Ошибка выбранного товара не подменяется причиной первой заблокированной строки.
            status.SetPurchaseResult(false, "Лимит исчерпан");
            Assert.That(status.Kind, Is.EqualTo(RetentionShopStatusKind.Error));
            Assert.That(RetentionPanelModel.IsShopStatusSuccess(status), Is.False);
            Assert.That(RetentionPanelModel.FormatShopStatusMessage(status, rows), Is.EqualTo("Лимит исчерпан"));
            Assert.That(RetentionPanelModel.FormatShopStatusMessage(status, rows), Is.Not.EqualTo(firstBlockedReason));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(invHost);
            DestroyConfig(config);
        }
    }

    [Test]
    public void ResetCountdown_TicksByMinute_AndCapsAtMidnight()
    {
        Assert.That(RetentionPanelModel.FormatResetCountdown(new DateTime(2026, 1, 10, 12, 34, 0)),
            Is.EqualTo("до 11:26"));
        Assert.That(RetentionPanelModel.FormatResetCountdown(new DateTime(2026, 1, 10, 12, 34, 30)),
            Is.EqualTo("до 11:25"));
        Assert.That(RetentionPanelModel.FormatResetCountdown(new DateTime(2026, 1, 10, 23, 59, 59)),
            Is.EqualTo("до 00:00"));
        Assert.That(RetentionPanelModel.FormatResetCountdown(new DateTime(2026, 1, 11, 0, 0, 0)),
            Is.EqualTo("до 23:59"));
    }

    [Test]
    public void RerollLabelsAndClockWarning_AreFormatted()
    {
        RetentionConfig config = MakeConfig();
        try
        {
            RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
            state.Data.stones = 30;
            Assert.That(RetentionPanelModel.FormatRerollButton(state), Is.EqualTo("Перековать знамение (20 камней)"));
            Assert.That(RetentionPanelModel.FormatRerollReason(state), Does.Contain("1 раз в день"));
            Assert.That(RetentionPanelModel.FormatClockWarning(state), Is.Empty);

            Assert.That(state.TryRerollOmen(), Is.True);
            Assert.That(RetentionPanelModel.FormatRerollReason(state), Does.Contain("уже перековано"));

            state.Refresh("2026-01-09");
            Assert.That(RetentionPanelModel.FormatClockWarning(state), Does.Contain("Часы мира сбиты"));
        }
        finally
        {
            DestroyConfig(config);
        }
    }

    private static RetentionShopRowModel FindRow(RetentionShopRowModel[] rows, string id)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i] != null && rows[i].Id == id) return rows[i];
        }
        return null;
    }

    private static RetentionTaskRowModel FindTaskRow(RetentionTaskRowModel[] rows, string id)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i] != null && rows[i].Id == id) return rows[i];
        }
        return null;
    }

    private static void CompleteAllActiveTasksForUi(RetentionState state)
    {
        for (int i = 0; i < state.TaskCount; i++)
        {
            string id = state.GetTaskId(i);
            int target = state.GetTaskTarget(i);
            switch (id)
            {
                case RetentionDailyTasks.Meditate:
                    state.RegisterMeditationSeconds(target);
                    break;
                case RetentionDailyTasks.Cast:
                    for (int n = 0; n < target; n++) state.RegisterAbilityCast();
                    break;
                case RetentionDailyTasks.Xp:
                    state.RegisterXpDelta(target);
                    break;
                case RetentionDailyTasks.Brew:
                    for (int n = 0; n < target; n++) state.RegisterCraft();
                    break;
                case RetentionDailyTasks.Gather:
                    state.AddGather(target);
                    break;
                case RetentionDailyTasks.Hunt:
                    state.AddHunt(target);
                    break;
                default:
                    state.AddTaskProgress(id, target);
                    break;
            }
        }
    }

    private static int SumActiveTaskRewardsForUi(RetentionState state)
    {
        int sum = 0;
        for (int i = 0; i < state.TaskCount; i++) sum += state.GetTaskReward(i);
        return sum;
    }
}
