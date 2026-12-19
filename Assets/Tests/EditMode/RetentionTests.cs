using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using DateTime = System.DateTime;

/// <summary>
/// Проверки чистой логики удержания «Знамение Небес»: дни/серия, омены, задания,
/// магазин, недельные поля и сохранение с резервной копией.
/// </summary>
public class RetentionTests
{
    private readonly List<Object> created = new List<Object>();
    private string tempDir;

    [SetUp]
    public void SetUp()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "dcd_retention_" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }
        created.Clear();

        if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private RetentionConfig MakeConfig()
    {
        RetentionConfig config = Track(RetentionConfig.CreateDefault());
        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/Items/ItemCatalog.asset");
        Assert.That(catalog, Is.Not.Null);
        config.ResolveMissingItems(catalog);
        return config;
    }

    private RetentionState MakeState(string dayKey, int seed = 4242)
    {
        return RetentionState.CreateNew(MakeConfig(), seed, dayKey);
    }

    private static void ForceActiveTasks(RetentionState state, params string[] ids)
    {
        state.Data.activeTaskIds = ids;
        state.Data.activeTasksDayKey = state.DayKey;
    }

    private static List<string> PoolIds(RetentionConfig config)
    {
        var ids = new List<string>();
        for (int i = 0; i < config.Tasks.Count; i++) ids.Add(config.Tasks[i].id);
        return ids;
    }

    private static void CompleteActiveTask(RetentionState state, string id)
    {
        int index = state.FindTaskIndex(id);
        if (index < 0) return;
        int target = state.GetTaskTarget(index);
        switch (id)
        {
            case RetentionDailyTasks.Meditate:
                state.RegisterMeditationSeconds(target);
                break;
            case RetentionDailyTasks.Cast:
                for (int i = 0; i < target; i++) state.RegisterAbilityCast();
                break;
            case RetentionDailyTasks.Xp:
                state.RegisterXpDelta(target);
                break;
            case RetentionDailyTasks.Brew:
                for (int i = 0; i < target; i++) state.RegisterCraft();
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

    private static void CompleteAllActiveTasks(RetentionState state)
    {
        for (int i = 0; i < state.TaskCount; i++)
            CompleteActiveTask(state, state.GetTaskId(i));
    }

    private static int SumActiveTaskRewards(RetentionState state)
    {
        int sum = 0;
        for (int i = 0; i < state.TaskCount; i++) sum += state.GetTaskReward(i);
        return sum;
    }

    private static bool SameSetForTest(string[] a, string[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            bool found = false;
            for (int j = 0; j < b.Length; j++)
            {
                if (a[i] == b[j]) { found = true; break; }
            }
            if (!found) return false;
        }
        return true;
    }

    [Test]
    public void SameDay_DoesNotResetTasksOrGrantStreakTwice()
    {
        var state = MakeState("2026-01-10");
        ForceActiveTasks(state, RetentionDailyTasks.Meditate, RetentionDailyTasks.Cast,
            RetentionDailyTasks.Xp, RetentionDailyTasks.Brew);
        Assert.That(state.Streak, Is.EqualTo(1));
        Assert.That(state.Stones, Is.EqualTo(5), "Первый день серии даёт +5 камней один раз.");
        Assert.That(state.Data.streakClaimedToday, Is.True);

        state.RegisterMeditationSeconds(30f);
        state.RegisterAbilityCast();
        state.RegisterXpDelta(50);
        int stonesBefore = state.Stones;

        Assert.That(state.Refresh("2026-01-10"), Is.False);
        Assert.That(state.Streak, Is.EqualTo(1));
        Assert.That(state.Stones, Is.EqualTo(stonesBefore), "Повторный вход в тот же день не даёт награду серии.");
        Assert.That(state.GetTaskProgress(state.FindTaskIndex(RetentionDailyTasks.Meditate)), Is.EqualTo(30));
        Assert.That(state.GetTaskProgress(state.FindTaskIndex(RetentionDailyTasks.Cast)), Is.EqualTo(1));
        Assert.That(state.GetTaskProgress(state.FindTaskIndex(RetentionDailyTasks.Xp)), Is.EqualTo(50));
    }

    [Test]
    public void NextDay_ResetsTasks_AndIncrementsStreak_WhenConsecutive()
    {
        var state = MakeState("2026-01-10");
        state.RegisterMeditationSeconds(60f);
        state.RegisterAbilityCast();
        state.RegisterXpDelta(120);
        state.RegisterCraft();
        Assert.That(state.TryClaimTask(RetentionDailyTasks.Meditate), Is.True);
        int stonesAfterClaim = state.Stones;
        Assert.That(state.DaySealClaimed, Is.False);

        Assert.That(state.Refresh("2026-01-11"), Is.True);
        Assert.That(state.Streak, Is.EqualTo(2), "Следующий день подряд увеличивает серию.");
        Assert.That(state.Stones, Is.EqualTo(stonesAfterClaim + 5), "Награда 2-го дня серии = 5.");
        Assert.That(state.Data.streakClaimedToday, Is.True);

        for (int i = 0; i < state.TaskCount; i++)
        {
            Assert.That(state.GetTaskProgress(i), Is.EqualTo(0), "Задания сбрасываются в новый день.");
            Assert.That(state.IsTaskClaimed(i), Is.False);
        }
        Assert.That(state.DaySealClaimed, Is.False);
        Assert.That(state.OmenRerolledToday, Is.False);
        Assert.That(state.Omen.Id, Is.EqualTo(RetentionOmens.ComputeOmenId("2026-01-11", 4242)));
    }

    [Test]
    public void GapTwoDays_ResetsStreakToOne()
    {
        var state = MakeState("2026-01-10");
        state.Refresh("2026-01-11");
        Assert.That(state.Streak, Is.EqualTo(2));
        int stonesBefore = state.Stones;

        state.Refresh("2026-01-13");
        Assert.That(state.Streak, Is.EqualTo(1), "Пропуск дня сбрасывает серию до 1.");
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 5), "Серия 1 даёт награду 5 камней.");
    }

    [Test]
    public void StreakShield_EarnedOnSeventhConsecutiveDay_CapsAtTwo()
    {
        var state = MakeState("2026-01-01");
        DateTime start = new DateTime(2026, 1, 1);
        Assert.That(state.Streak, Is.EqualTo(1));
        Assert.That(state.StreakShield, Is.EqualTo(0), "В первый день заряды отсрочки не выдаются.");

        for (int i = 1; i <= 5; i++)
        {
            Assert.That(state.Refresh(RetentionState.GetDayKey(start.AddDays(i))), Is.True);
            Assert.That(state.Streak, Is.EqualTo(i + 1));
            Assert.That(state.StreakShield, Is.EqualTo(0));
        }

        Assert.That(state.Refresh(RetentionState.GetDayKey(start.AddDays(6))), Is.True); // день 7
        Assert.That(state.Streak, Is.EqualTo(7));
        Assert.That(state.StreakShield, Is.EqualTo(1), "На каждом 7-м дне непрерывной серии +1 заряд.");

        for (int i = 7; i <= 12; i++) state.Refresh(RetentionState.GetDayKey(start.AddDays(i)));
        Assert.That(state.Streak, Is.EqualTo(13));
        Assert.That(state.StreakShield, Is.EqualTo(1));

        Assert.That(state.Refresh(RetentionState.GetDayKey(start.AddDays(13))), Is.True); // день 14
        Assert.That(state.Streak, Is.EqualTo(14));
        Assert.That(state.StreakShield, Is.EqualTo(2));

        for (int i = 14; i <= 20; i++) state.Refresh(RetentionState.GetDayKey(start.AddDays(i))); // день 21
        Assert.That(state.Streak, Is.EqualTo(21));
        Assert.That(state.StreakShield, Is.EqualTo(2), "Заряды «Небесной отсрочки» не превышают 2.");
        Assert.That(state.LongestStreak, Is.EqualTo(21));
        Assert.That(state.TotalDaysVisited, Is.EqualTo(21));
    }

    [Test]
    public void StreakShield_MissedOneDay_KeepsStreakAndConsumesCharge()
    {
        var state = MakeState("2026-01-01");
        DateTime start = new DateTime(2026, 1, 1);
        for (int i = 1; i <= 6; i++) state.Refresh(RetentionState.GetDayKey(start.AddDays(i))); // день 7
        Assert.That(state.Streak, Is.EqualTo(7));
        Assert.That(state.StreakShield, Is.EqualTo(1));
        int stonesBefore = state.Stones;

        // Пропущен 1 день (8-е число): gapDays = 2, заряда «Небесной отсрочки» хватает.
        Assert.That(state.Refresh("2026-01-09"), Is.True);
        Assert.That(state.Streak, Is.EqualTo(8), "Отсрочка сохраняет серию при одном пропущенном дне.");
        Assert.That(state.StreakShield, Is.EqualTo(0), "Отсрочка тратит ровно один заряд.");
        Assert.That(state.Data.returnShieldUsed, Is.True);
        Assert.That(state.Data.returnGapDays, Is.EqualTo(2));
        Assert.That(state.Data.returnOldStreak, Is.EqualTo(7));
        Assert.That(state.Data.lastVisitDayKey, Is.EqualTo("2026-01-07"));
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 5), "Награда 8-го дня серии = 5 камней.");
    }

    [Test]
    public void StreakShield_MissedTwoDays_BreaksStreak()
    {
        var state = MakeState("2026-01-01");
        DateTime start = new DateTime(2026, 1, 1);
        for (int i = 1; i <= 6; i++) state.Refresh(RetentionState.GetDayKey(start.AddDays(i))); // день 7
        Assert.That(state.StreakShield, Is.EqualTo(1));

        // Пропущены 2 дня (8 и 9): gapDays = 3, отсрочка не спасает серию и не тратится.
        Assert.That(state.Refresh("2026-01-10"), Is.True);
        Assert.That(state.Streak, Is.EqualTo(1));
        Assert.That(state.StreakShield, Is.EqualTo(1), "Отсрочка закрывает ровно один пропущенный день.");
        Assert.That(state.Data.returnShieldUsed, Is.False);
        Assert.That(state.Data.returnGapDays, Is.EqualTo(3));
        Assert.That(state.Data.returnOldStreak, Is.EqualTo(7));
    }

    [Test]
    public void ReturnSummary_ReportsGapStreakAndOmen()
    {
        var consecutive = MakeState("2026-01-10");
        Assert.That(consecutive.HasReturnSummary, Is.False);
        Assert.That(RetentionPanelModel.FormatReturnSummary(consecutive), Is.Empty);
        consecutive.Refresh("2026-01-11");
        Assert.That(consecutive.HasReturnSummary, Is.True);
        string text = RetentionPanelModel.FormatReturnSummary(consecutive);
        Assert.That(text, Does.Contain("Прошёл 1 день"));
        Assert.That(text, Does.Contain("Серия: 2 дн. продолжается"));
        Assert.That(text, Does.Contain("Новое Знамение дня: " + consecutive.Omen.Name));
        RetentionReturnSummary summary = RetentionPanelModel.BuildReturnSummary(consecutive);
        Assert.That(summary, Is.Not.Null);
        Assert.That(summary.GapDays, Is.EqualTo(1));
        Assert.That(summary.Streak, Is.EqualTo(2));
        Assert.That(summary.ShieldUsed, Is.False);
        Assert.That(summary.StreakBroken, Is.False);
        Assert.That(summary.Line1, Is.Not.Empty);
        Assert.That(summary.Line2, Does.Contain("Новое Знамение дня: " + consecutive.Omen.Name));
        Assert.That(summary.FullText, Is.EqualTo(text));

        var shield = MakeState("2026-01-01");
        DateTime start = new DateTime(2026, 1, 1);
        for (int i = 1; i <= 6; i++) shield.Refresh(RetentionState.GetDayKey(start.AddDays(i))); // день 7
        shield.Refresh("2026-01-09");
        string shieldText = RetentionPanelModel.FormatReturnSummary(shield);
        Assert.That(shieldText, Does.Contain("Прошло 2 дн."));
        Assert.That(shieldText, Does.Contain("Пропущен 1 день — сработала Небесная отсрочка (осталось 0)"));
        Assert.That(shieldText, Does.Contain("Серия: 8 дн."));
        Assert.That(shieldText, Does.Contain("Новое Знамение: " + shield.Omen.Name));
        RetentionReturnSummary shieldSummary = RetentionPanelModel.BuildReturnSummary(shield);
        Assert.That(shieldSummary.ShieldUsed, Is.True);
        Assert.That(shieldSummary.ShieldChargesLeft, Is.EqualTo(0));

        var broken = MakeState("2026-01-10");
        broken.Refresh("2026-01-13");
        string brokenText = RetentionPanelModel.FormatReturnSummary(broken);
        Assert.That(brokenText, Does.Contain("Прошло 3 дн."));
        Assert.That(brokenText, Does.Contain("Серия прервана (была 1)"));
        Assert.That(brokenText, Does.Contain("Новое Знамение: " + broken.Omen.Name));
        RetentionReturnSummary brokenSummary = RetentionPanelModel.BuildReturnSummary(broken);
        Assert.That(brokenSummary.StreakBroken, Is.True);
        Assert.That(brokenSummary.Streak, Is.EqualTo(1));
    }

    [Test]
    public void DismissReturnSummary_ShowsOncePerDay()
    {
        var state = MakeState("2026-01-10");
        Assert.That(state.DismissReturnSummary(), Is.False, "Без сводки скрывать нечего.");
        state.Refresh("2026-01-11");
        Assert.That(state.HasReturnSummary, Is.True);
        Assert.That(state.DismissReturnSummary(), Is.True);
        Assert.That(state.HasReturnSummary, Is.False);
        Assert.That(RetentionPanelModel.FormatReturnSummary(state), Is.Empty);
        Assert.That(state.DismissReturnSummary(), Is.False, "Повторное нажатие «Понятно» безопасно.");

        Assert.That(state.Refresh("2026-01-11"), Is.False);
        Assert.That(state.HasReturnSummary, Is.False, "В тот же день сводка не возвращается.");

        Assert.That(state.Refresh("2026-01-12"), Is.True);
        Assert.That(state.HasReturnSummary, Is.True, "На следующий день показывается новая сводка.");
        Assert.That(RetentionPanelModel.FormatReturnSummary(state), Does.Contain("Прошёл 1 день"));
    }

    [Test]
    public void Migration_V1Save_UpgradesToV2_KeepsProgressAndGrantsNothing()
    {
        RetentionConfig config = MakeConfig();
        var data = new RetentionSaveData
        {
            version = 1,
            seed = 99,
            dayKey = "2026-01-10",
            lastSeenDayKey = "2026-01-10",
            stones = 77,
            streak = 4,
            omenDayKey = "2026-01-10",
            omenId = 2,
            omenRerolledToday = true,
            daySealClaimed = true,
            streakClaimedToday = true
        };
        data.taskProgress[0] = 30;
        data.taskProgress[1] = 8;
        data.taskClaimed[1] = true;
        data.shopDailyBought.Add("qi_return:2");
        data.daoSeedBought[0] = 1;
        data.weeklyProgress[1] = 10;

        var state = new RetentionState(config, data);
        Assert.That(data.version, Is.EqualTo(2));
        Assert.That(state.Stones, Is.EqualTo(77), "Миграция не начисляет и не списывает камни.");
        Assert.That(state.Streak, Is.EqualTo(4));
        Assert.That(state.GetTaskProgress(0), Is.EqualTo(30));
        Assert.That(state.GetTaskProgress(1), Is.EqualTo(8));
        Assert.That(state.IsTaskClaimed(1), Is.True);
        Assert.That(state.DaySealClaimed, Is.True);
        Assert.That(state.OmenRerolledToday, Is.True);
        Assert.That(state.Data.lastSeenDayKey, Is.EqualTo("2026-01-10"));
        Assert.That(state.Data.shopDailyBought, Does.Contain("qi_return:2"));
        Assert.That(state.Data.daoSeedBought[0], Is.EqualTo(1));
        Assert.That(state.Data.weeklyProgress[1], Is.EqualTo(10));

        Assert.That(state.StreakShield, Is.EqualTo(0), "Заряды отсрочки задним числом не выдаются.");
        Assert.That(state.LongestStreak, Is.EqualTo(4));
        Assert.That(state.TotalDaysVisited, Is.EqualTo(1));
        Assert.That(state.Data.totalSeals, Is.EqualTo(0));
        Assert.That(state.Data.totalCrafts, Is.EqualTo(0));
        Assert.That(state.Data.totalMeditationSeconds, Is.EqualTo(0));
        Assert.That(state.Data.totalCasts, Is.EqualTo(0));
        Assert.That(state.Data.breakthroughs, Is.EqualTo(0));
        Assert.That(state.Data.milestonesClaimed, Is.Empty);
        Assert.That(state.Data.onceBought, Is.Empty);
        Assert.That(state.Data.activeTaskIds, Is.EqualTo(new[]
        {
            RetentionDailyTasks.Meditate,
            RetentionDailyTasks.Cast,
            RetentionDailyTasks.Xp,
            RetentionDailyTasks.Brew
        }), "Текущий день v1-сейва остаётся привязан к legacy-четвёрке заданий.");
        Assert.That(state.Data.activeTasksDayKey, Is.EqualTo("2026-01-10"));
        Assert.That(state.HasReturnSummary, Is.False);
        Assert.That(state.Refresh("2026-01-10"), Is.False, "Тот же день после миграции ничего не меняет.");
        Assert.That(state.Stones, Is.EqualTo(77));
    }

    [Test]
    public void ClockRollback_DoesNotGrantRewardsOrDuplicateStreak()
    {
        var state = MakeState("2026-01-10");
        state.RegisterMeditationSeconds(45f);
        state.Refresh("2026-01-11");
        int stones = state.Stones;
        int streak = state.Streak;
        int meditationProgress = state.GetTaskProgress(0);

        Assert.That(state.Refresh("2026-01-09"), Is.True);
        Assert.That(state.IsClockRollbackDetected, Is.True, "Откат часов выставляет предупреждение.");
        Assert.That(state.Stones, Is.EqualTo(stones));
        Assert.That(state.Streak, Is.EqualTo(streak));
        Assert.That(state.GetTaskProgress(0), Is.EqualTo(meditationProgress),
            "Откат часов не должен сбрасывать прогресс дня.");
        Assert.That(state.DayKey, Is.EqualTo("2026-01-11"));

        Assert.That(state.Refresh("2026-01-11"), Is.True);
        Assert.That(state.IsClockRollbackDetected, Is.False);
        Assert.That(state.Stones, Is.EqualTo(stones));
        Assert.That(state.Streak, Is.EqualTo(streak));
    }

    [Test]
    public void Omen_IsDeterministicForDateAndSeed()
    {
        Assert.That(RetentionOmens.Fnv1a32(string.Empty), Is.EqualTo(2166136261u));
        Assert.That(RetentionOmens.Fnv1a32("a"), Is.EqualTo(0xE40C292Cu));

        int a = RetentionOmens.ComputeOmenId("2026-01-10", 1234);
        int b = RetentionOmens.ComputeOmenId("2026-01-10", 1234);
        Assert.That(a, Is.EqualTo(b), "Омен детерминирован для даты и seed.");
        Assert.That(a, Is.InRange(0, RetentionOmens.Count - 1));

        var state = MakeState("2026-01-10", 1234);
        Assert.That(state.Omen.Id, Is.EqualTo(a));
        Assert.That(state.HasActiveOmen, Is.True);
        Assert.That(state.Refresh("2026-01-10"), Is.False);
        Assert.That(state.Omen.Id, Is.EqualTo(a), "Повторный вызов в тот же день даёт тот же омен.");
    }

    [Test]
    public void GrandOmen_OnSunday_ForAnySeed_AndAllMultipliers()
    {
        Assert.That(RetentionOmens.Count, Is.EqualTo(5));
        Assert.That(RetentionOmens.NormalCount, Is.EqualTo(4));
        Assert.That(RetentionOmens.Grand, Is.EqualTo(4));
        Assert.That(RetentionOmens.IsGrandOmenDay("2026-01-11"), Is.True, "2026-01-11 — воскресенье.");
        Assert.That(RetentionOmens.IsGrandOmenDay("2026-01-12"), Is.False);
        Assert.That(RetentionOmens.IsGrandOmenDay("not-a-date"), Is.False);
        Assert.That(RetentionOmens.IsGrandOmenDay(null), Is.False);

        int[] seeds = { 1, 1234, 4242, 20261218 };
        for (int i = 0; i < seeds.Length; i++)
        {
            Assert.That(RetentionOmens.ComputeOmenId("2026-01-11", seeds[i]), Is.EqualTo(RetentionOmens.Grand));
            var state = MakeState("2026-01-11", seeds[i]);
            Assert.That(state.ActiveOmenId, Is.EqualTo(RetentionOmens.Grand), "Воскресенье — всегда Великое Знамение.");
            Assert.That(state.Omen.Id, Is.EqualTo(RetentionOmens.Grand));
            Assert.That(state.Omen.Name, Is.EqualTo("Великое Знамение Небес"));
            Assert.That(state.Omen.EffectText, Does.Contain("×1.20"));
            Assert.That(state.XpMultiplier, Is.EqualTo(1.20f).Within(0.0001f));
            Assert.That(state.DaoMultiplier, Is.EqualTo(1.20f).Within(0.0001f));
            Assert.That(state.ComprehensionMultiplier, Is.EqualTo(1.25f).Within(0.0001f));
            Assert.That(state.AlchemyBonus, Is.EqualTo(0.10f).Within(0.0001f));
        }

        var sunday = MakeState("2026-01-11", 4242);
        string hudLine = RetentionPanelModel.FormatHudOmenLine(sunday, new DateTime(2026, 1, 11, 12, 0, 60));
        Assert.That(hudLine, Is.EqualTo("Знамение: Великое Знамение · до 11:59"),
            "В HUD используется короткое имя, чтобы строка не обрезалась в 360 px.");
    }

    [Test]
    public void GrandOmen_RerollBlocked()
    {
        var state = MakeState("2026-01-11", 1234);
        state.Data.stones = 100;
        Assert.That(state.CanRerollOmen(out string reason), Is.False);
        Assert.That(reason, Does.Contain("Великое Знамение не перекуют"));
        Assert.That(state.TryRerollOmen(), Is.False);
        Assert.That(state.Stones, Is.EqualTo(100), "Заблокированная перековка не списывает камни.");
        Assert.That(state.ActiveOmenId, Is.EqualTo(RetentionOmens.Grand));
        Assert.That(state.OmenRerolledToday, Is.False);
        Assert.That(RetentionPanelModel.FormatRerollReason(state), Does.Contain("не перекуют"));
    }

    [Test]
    public void GrandOmen_NormalDaysKeepHash()
    {
        string[] normalDays = { "2026-01-05", "2026-01-10", "2026-01-12", "2026-06-17", "2026-12-31" };
        int[] seeds = { 1, 1234, 4242, 20261218 };
        for (int d = 0; d < normalDays.Length; d++)
        {
            Assert.That(RetentionOmens.IsGrandOmenDay(normalDays[d]), Is.False);
            for (int s = 0; s < seeds.Length; s++)
            {
                uint expectedHash = RetentionOmens.Fnv1a32(normalDays[d] + ":" + seeds[s]);
                int expected = (int)(expectedHash % 4u);
                int actual = RetentionOmens.ComputeOmenId(normalDays[d], seeds[s]);
                Assert.That(actual, Is.EqualTo(expected), "Хеши обычных дней не изменились: " + normalDays[d]);
                Assert.That(actual, Is.InRange(0, RetentionOmens.NormalCount - 1));
                Assert.That(actual, Is.Not.EqualTo(RetentionOmens.Grand));
            }
        }

        var state = MakeState("2026-01-12", 4242); // понедельник
        Assert.That(state.ActiveOmenId, Is.Not.EqualTo(RetentionOmens.Grand));
        Assert.That(state.ActiveOmenId, Is.InRange(0, 3));
    }

    [Test]
    public void Reroll_ChangesOmen_Spends20_AndLimitedOncePerDay()
    {
        var state = MakeState("2026-01-10", 1234);
        state.Data.stones = 25;
        int oldOmen = state.ActiveOmenId;

        Assert.That(state.TryRerollOmen(out string reason), Is.True, reason);
        Assert.That(state.ActiveOmenId, Is.Not.EqualTo(oldOmen));
        Assert.That(state.ActiveOmenId, Is.EqualTo(RetentionOmens.ComputeRerolledOmenId(oldOmen, 1234)));
        Assert.That(state.Stones, Is.EqualTo(5), "Перековка стоит 20 камней.");
        Assert.That(state.OmenRerolledToday, Is.True);

        Assert.That(state.TryRerollOmen(out reason), Is.False, "Перековка доступна 1 раз в день.");
        Assert.That(state.Stones, Is.EqualTo(5));
        Assert.That(state.ActiveOmenId, Is.Not.EqualTo(oldOmen));

        var poor = MakeState("2026-01-10", 1234);
        poor.Data.stones = 19;
        int poorOmen = poor.ActiveOmenId;
        Assert.That(poor.TryRerollOmen(), Is.False, "Недостаточно камней для перековки.");
        Assert.That(poor.Stones, Is.EqualTo(19));
        Assert.That(poor.ActiveOmenId, Is.EqualTo(poorOmen));
    }

    [Test]
    public void TaskProgress_CapsAtTarget_AndClaimGrantsOnce()
    {
        var state = MakeState("2026-01-10");
        ForceActiveTasks(state, RetentionDailyTasks.Meditate, RetentionDailyTasks.Cast,
            RetentionDailyTasks.Xp, RetentionDailyTasks.Brew);
        int stonesBefore = state.Stones;
        int castIndex = state.FindTaskIndex(RetentionDailyTasks.Cast);
        int xpIndex = state.FindTaskIndex(RetentionDailyTasks.Xp);
        int meditateIndex = state.FindTaskIndex(RetentionDailyTasks.Meditate);
        int brewIndex = state.FindTaskIndex(RetentionDailyTasks.Brew);

        for (int i = 0; i < 20; i++) state.RegisterAbilityCast();
        Assert.That(state.GetTaskProgress(castIndex), Is.EqualTo(8), "Прогресс капается целью.");

        state.RegisterXpDelta(-50);
        Assert.That(state.GetTaskProgress(xpIndex), Is.EqualTo(0), "Отрицательная дельта опыта игнорируется.");
        state.RegisterXpDelta(100);
        state.RegisterXpDelta(100);
        Assert.That(state.GetTaskProgress(xpIndex), Is.EqualTo(120));

        state.RegisterMeditationSeconds(100f);
        Assert.That(state.GetTaskProgress(meditateIndex), Is.EqualTo(60));

        state.RegisterCraft();
        state.RegisterCraft();
        Assert.That(state.GetTaskProgress(brewIndex), Is.EqualTo(1));

        Assert.That(state.CanClaimTask(castIndex), Is.True);
        Assert.That(state.TryClaimTask(RetentionDailyTasks.Cast), Is.True);
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 8));
        Assert.That(state.TryClaimTask(RetentionDailyTasks.Cast), Is.False, "Награда за задание выдаётся один раз.");
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 8));
        Assert.That(state.TryClaimTask("does_not_exist"), Is.False);
    }

    [Test]
    public void AllFourTasks_GrantsSealBonusOnce()
    {
        var state = MakeState("2026-01-10");
        Assert.That(state.TaskCount, Is.EqualTo(4));
        Assert.That(state.GetTaskId(0), Is.EqualTo(RetentionDailyTasks.Meditate), "«Дыхание Небес» есть каждый день.");
        CompleteAllActiveTasks(state);

        Assert.That(state.AreAllTasksComplete(), Is.True);
        Assert.That(state.CanClaimSeal, Is.True);
        Assert.That(state.DaySealRewardNow + SumActiveTaskRewards(state), Is.EqualTo(50),
            "Награды 4 активных заданий + печать дня = ровно 50 камней.");
        int gained = state.TryClaimAllReady();
        Assert.That(gained, Is.EqualTo(50), "4 активных задания + печать дня = 50 камней.");
        Assert.That(state.Stones, Is.EqualTo(5 + 50));
        Assert.That(state.DaySealClaimed, Is.True);
        Assert.That(state.TryClaimSeal(), Is.False, "Печать дня выдаётся один раз.");
        Assert.That(state.TryClaimAllReady(), Is.EqualTo(0));

        var state2 = MakeState("2026-01-10");
        CompleteAllActiveTasks(state2);
        Assert.That(state2.AreAllTasksComplete(), Is.True);
        int sealReward = state2.DaySealRewardNow;
        Assert.That(sealReward, Is.GreaterThan(0));
        Assert.That(state2.TryClaimSeal(), Is.True);
        Assert.That(state2.Stones, Is.EqualTo(5 + sealReward));
        Assert.That(state2.TryClaimSeal(), Is.False, "Печать дня не выдаётся повторно.");
    }

    [Test]
    public void GatherAndHunt_Tasks_CountAndCap()
    {
        var state = MakeState("2026-01-10");
        ForceActiveTasks(state, RetentionDailyTasks.Meditate, RetentionDailyTasks.Gather,
            RetentionDailyTasks.Hunt, RetentionDailyTasks.Cast);
        Assert.That(state.FindTaskIndex(RetentionDailyTasks.Gather), Is.EqualTo(1));
        Assert.That(state.GetTask(1).id, Is.EqualTo(RetentionDailyTasks.Gather));
        Assert.That(state.GetTaskTitle(1), Is.EqualTo("Дар земли"));
        Assert.That(state.GetTaskTarget(1), Is.EqualTo(3));
        Assert.That(state.GetTaskReward(1), Is.EqualTo(10));
        Assert.That(state.FindTaskIndex(RetentionDailyTasks.Hunt), Is.EqualTo(2));
        Assert.That(state.GetTaskTitle(2), Is.EqualTo("След зверя"));
        Assert.That(state.GetTaskTarget(2), Is.EqualTo(2));
        Assert.That(state.GetTaskReward(2), Is.EqualTo(10));

        Assert.That(state.RegisterGather(2), Is.True);
        Assert.That(state.GetTaskProgress(1), Is.EqualTo(2));
        Assert.That(state.AddGather(5), Is.True);
        Assert.That(state.GetTaskProgress(1), Is.EqualTo(3), "Прогресс сбора капается целью.");
        Assert.That(state.AddGather(1), Is.False, "После капа прогресс не растёт.");
        Assert.That(state.AddGather(0), Is.False);

        Assert.That(state.RegisterHunt(1), Is.True);
        Assert.That(state.GetTaskProgress(2), Is.EqualTo(1));
        Assert.That(state.AddHunt(1), Is.True);
        Assert.That(state.GetTaskProgress(2), Is.EqualTo(2), "Прогресс охоты капается целью.");
        Assert.That(state.AddHunt(3), Is.False);

        Assert.That(state.AddTaskProgress(RetentionDailyTasks.Cast, 2), Is.True);
        Assert.That(state.GetTaskProgress(3), Is.EqualTo(2));
        Assert.That(state.CanClaimTask(state.FindTaskIndex(RetentionDailyTasks.Gather)), Is.True);
        Assert.That(state.CanClaimTask(state.FindTaskIndex(RetentionDailyTasks.Hunt)), Is.True);
        int stones = state.Stones;
        Assert.That(state.TryClaimTask(RetentionDailyTasks.Gather), Is.True);
        Assert.That(state.TryClaimTask(RetentionDailyTasks.Hunt), Is.True);
        Assert.That(state.Stones, Is.EqualTo(stones + 20));

        var other = MakeState("2026-01-10");
        ForceActiveTasks(other, RetentionDailyTasks.Meditate, RetentionDailyTasks.Cast,
            RetentionDailyTasks.Xp, RetentionDailyTasks.Brew);
        Assert.That(other.FindTaskIndex(RetentionDailyTasks.Gather), Is.EqualTo(-1));
        Assert.That(other.RegisterGather(3), Is.False, "Неактивное задание не копит прогресс.");
        Assert.That(other.RegisterHunt(2), Is.False);
        Assert.That(other.TryClaimTask(RetentionDailyTasks.Gather), Is.False);
    }

    [Test]
    public void ShopHerbs_PurchaseCountsForGather_AndIsNotProfitable()
    {
        RetentionConfig config = MakeConfig();
        RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
        ForceActiveTasks(state, RetentionDailyTasks.Meditate, RetentionDailyTasks.Cast,
            RetentionDailyTasks.Gather, RetentionDailyTasks.Hunt);
        var host = Track(new GameObject("RetentionGatherPurchaseInventory"));
        Inventory inventory = host.AddComponent<Inventory>();
        state.Data.stones = 12;

        Assert.That(RetentionService.IsGatherItemId("res.herb.mortal"), Is.True);
        Assert.That(RetentionService.IsGatherItemId("res.herb.spirit"), Is.True);
        Assert.That(RetentionService.IsGatherItemId("res.herb.blood"), Is.True);
        Assert.That(RetentionService.IsGatherItemId("res.meat.raw"), Is.False);
        Assert.That(RetentionService.IsHuntItemId("res.meat.raw"), Is.True);
        Assert.That(RetentionService.IsHuntItemId("res.pelt"), Is.True);
        Assert.That(RetentionService.IsHuntItemId("res.core.beast"), Is.True);
        Assert.That(RetentionService.IsHuntItemId("res.herb.mortal"), Is.False);

        Assert.That(state.TryBuy("herb_mortal", inventory, out string reason), Is.True, reason);
        Assert.That(state.TryBuy("herb_mortal", inventory, out reason), Is.True, reason);
        Assert.That(state.Stones, Is.EqualTo(0), "2 покупки herb_mortal по 6 камней = 12 камней.");
        ItemData herb = config.FindShopEntry("herb_mortal").item;
        Assert.That(inventory.GetItemCount(herb), Is.EqualTo(4));
        Assert.That(state.RegisterGather(inventory.GetItemCount(herb)), Is.True,
            "Покупка трав в лавке тоже засчитывается в «Дар земли».");
        Assert.That(state.GetTaskProgress(state.FindTaskIndex(RetentionDailyTasks.Gather)), Is.EqualTo(3));
        Assert.That(state.TryClaimTask(RetentionDailyTasks.Gather), Is.True);
        Assert.That(state.Stones, Is.EqualTo(10), "Награда 10 камней: 12 потрачено → 10 получено, net −2 (невыгодно).");
    }

    [Test]
    public void DailyRotation_AlwaysFourWithMeditate_AndTotalFifty()
    {
        RetentionConfig config = MakeConfig();
        List<string> pool = PoolIds(config);
        int[] seeds = { 1, 4242, 20261218 };
        DateTime start = new DateTime(2026, 1, 1);

        for (int s = 0; s < seeds.Length; s++)
        {
            for (int day = 0; day < 365; day++)
            {
                string dayKey = RetentionState.GetDayKey(start.AddDays(day));
                string[] ids = RetentionDailyTasks.BuildActiveTaskIds(dayKey, seeds[s], pool);
                Assert.That(ids, Has.Length.EqualTo(4));
                Assert.That(ids[0], Is.EqualTo(RetentionDailyTasks.Meditate), "Медитация всегда первая.");
                var unique = new HashSet<string>(ids);
                Assert.That(unique.Count, Is.EqualTo(4), "Активные задания уникальны: " + dayKey);
                int lastPoolIndex = -1;
                int rewardSum = 0;
                for (int i = 0; i < ids.Length; i++)
                {
                    int poolIndex = pool.IndexOf(ids[i]);
                    Assert.That(poolIndex, Is.GreaterThanOrEqualTo(0), "ID из пула: " + ids[i]);
                    Assert.That(poolIndex, Is.GreaterThan(lastPoolIndex), "Порядок строк как в пуле.");
                    lastPoolIndex = poolIndex;
                    rewardSum += config.Tasks[poolIndex].reward;
                }
                int sealReward = config.TotalDailyStones - rewardSum;
                Assert.That(sealReward, Is.GreaterThan(0));
                Assert.That(rewardSum + sealReward, Is.EqualTo(50), "Награды заданий + печать = 50 камней в день.");
            }
        }

        for (int day = 0; day < 10; day++)
        {
            string dayKey = RetentionState.GetDayKey(start.AddDays(day));
            RetentionState state = RetentionState.CreateNew(config, 4242, dayKey);
            Assert.That(state.TaskCount, Is.EqualTo(4));
            Assert.That(state.GetTaskId(0), Is.EqualTo(RetentionDailyTasks.Meditate));
            Assert.That(state.DaySealRewardNow + SumActiveTaskRewards(state), Is.EqualTo(50));
            Assert.That(RetentionPanelModel.FormatSealButtonLabel(state), Does.Contain(state.DaySealRewardNow.ToString()));
        }
    }

    [Test]
    public void DailyRotation_DoesNotRepeatPreviousDay()
    {
        RetentionConfig config = MakeConfig();
        List<string> pool = PoolIds(config);
        int[] seeds = { 1, 4242, 20261218 };
        DateTime start = new DateTime(2026, 1, 1);

        for (int s = 0; s < seeds.Length; s++)
        {
            for (int day = 0; day < 365; day++)
            {
                string dayKey = RetentionState.GetDayKey(start.AddDays(day));
                string previousKey = RetentionState.GetDayKey(start.AddDays(day - 1));
                string[] today = RetentionDailyTasks.BuildActiveTaskIds(dayKey, seeds[s], pool);
                string[] previous = RetentionDailyTasks.BuildActiveTaskIds(previousKey, seeds[s], pool);
                Assert.That(SameSetForTest(today, previous), Is.False,
                    "Набор заданий не повторяет вчерашний: " + previousKey + " → " + dayKey);
            }
        }

        var state = RetentionState.CreateNew(config, 4242, "2026-01-10");
        string[] previousSet = (string[])state.Data.activeTaskIds.Clone();
        DateTime chainStart = new DateTime(2026, 1, 10);
        for (int day = 1; day <= 40; day++)
        {
            string nextKey = RetentionState.GetDayKey(chainStart.AddDays(day));
            state.Refresh(nextKey);
            Assert.That(SameSetForTest(state.Data.activeTaskIds, previousSet), Is.False,
                "После смены дня набор меняется: " + nextKey);
            previousSet = (string[])state.Data.activeTaskIds.Clone();
        }
    }

    [Test]
    public void DailyRotation_CoversAllRotatingTasks()
    {
        RetentionConfig config = MakeConfig();
        List<string> pool = PoolIds(config);
        var seen = new HashSet<string>();
        DateTime start = new DateTime(2026, 1, 1);
        for (int day = 0; day < 365; day++)
        {
            string dayKey = RetentionState.GetDayKey(start.AddDays(day));
            string[] ids = RetentionDailyTasks.BuildActiveTaskIds(dayKey, 4242, pool);
            for (int i = 0; i < ids.Length; i++) seen.Add(ids[i]);
        }
        Assert.That(seen.SetEquals(pool), Is.True, "За 365 дней встречаются все 6 заданий пула.");
        Assert.That(seen, Does.Contain(RetentionDailyTasks.Gather));
        Assert.That(seen, Does.Contain(RetentionDailyTasks.Hunt));
    }

    [Test]
    public void Migration_V1_KeepsLegacyFourTasksForCurrentDay()
    {
        RetentionConfig config = MakeConfig();
        var data = new RetentionSaveData
        {
            version = 1,
            seed = 4242,
            dayKey = "2026-01-10",
            lastSeenDayKey = "2026-01-10",
            stones = 10,
            streak = 2,
            omenDayKey = "2026-01-10",
            omenId = 0,
            streakClaimedToday = true
        };
        data.taskProgress[0] = 45;
        data.taskProgress[1] = 3;
        data.taskProgress[2] = 70;

        var state = new RetentionState(config, data);
        string[] legacy = { RetentionDailyTasks.Meditate, RetentionDailyTasks.Cast, RetentionDailyTasks.Xp, RetentionDailyTasks.Brew };
        Assert.That(state.Data.activeTaskIds, Is.EqualTo(legacy));
        Assert.That(state.TaskCount, Is.EqualTo(4));
        for (int i = 0; i < legacy.Length; i++)
            Assert.That(state.GetTaskId(i), Is.EqualTo(legacy[i]));
        Assert.That(state.GetTaskProgress(state.FindTaskIndex(RetentionDailyTasks.Meditate)), Is.EqualTo(45));
        Assert.That(state.GetTaskProgress(state.FindTaskIndex(RetentionDailyTasks.Cast)), Is.EqualTo(3));
        Assert.That(state.GetTaskProgress(state.FindTaskIndex(RetentionDailyTasks.Xp)), Is.EqualTo(70));
        Assert.That(state.Stones, Is.EqualTo(10), "Миграция ничего не начисляет задним числом.");

        Assert.That(state.Refresh("2026-01-11"), Is.True);
        Assert.That(state.Data.activeTasksDayKey, Is.EqualTo("2026-01-11"));
        Assert.That(state.Data.activeTaskIds,
            Is.EqualTo(RetentionDailyTasks.BuildActiveTaskIds("2026-01-11", 4242, PoolIds(config))),
            "На следующий день включается обычная ротация пула.");
        Assert.That(state.GetTaskProgress(0), Is.EqualTo(0));
    }

    [Test]
    public void Shop_InsufficientStonesOrSpace_DoesNotDeductOrAddItem()
    {
        RetentionConfig config = MakeConfig();
        var state = MakeState("2026-01-10");
        state.Data.stones = 0;

        var host = Track(new GameObject("RetentionInventory"));
        Inventory inventory = host.AddComponent<Inventory>();
        RetentionShopEntryConfig qi = config.FindShopEntry("qi_return");
        Assert.That(qi, Is.Not.Null);
        Assert.That(qi.item, Is.Not.Null);

        Assert.That(state.TryBuy("qi_return", inventory, out string reason), Is.False);
        Assert.That(reason, Is.Not.Empty);
        Assert.That(state.Stones, Is.EqualTo(0));
        Assert.That(inventory.GetItemCount(qi.item), Is.EqualTo(0));

        // Нет места в инвентаре: камни не списываются, предмет не выдаётся.
        state.Data.stones = 100;
        var fillerData = Track(ScriptableObject.CreateInstance<ItemData>());
        fillerData.itemId = "test_filler";
        fillerData.itemName = "Filler";
        fillerData.stackable = false;
        fillerData.maxStackSize = 1;
        fillerData.type = ItemType.Misc;
        int capacity = inventory.GetSlotCount();
        Assert.That(inventory.AddItem(fillerData, capacity), Is.True);
        Assert.That(inventory.GetFreeSpace(qi.item), Is.EqualTo(0));

        Assert.That(state.TryBuy("qi_return", inventory, out reason), Is.False);
        Assert.That(reason, Does.Contain("места"));
        Assert.That(state.Stones, Is.EqualTo(100));
        Assert.That(inventory.GetItemCount(qi.item), Is.EqualTo(0));
    }

    [Test]
    public void Shop_RespectsDailyWeeklyAndOncePerSaveLimits_AndAddsItem()
    {
        RetentionConfig config = MakeConfig();
        var state = MakeState("2026-01-05", 77);
        state.Data.stones = 2000;

        var host = Track(new GameObject("RetentionInventory2"));
        Inventory inventory = host.AddComponent<Inventory>();

        RetentionShopEntryConfig qi = config.FindShopEntry("qi_return");
        Assert.That(qi, Is.Not.Null);
        for (int i = 0; i < 3; i++)
            Assert.That(state.TryBuy("qi_return", inventory, out _), Is.True, "Покупка #" + (i + 1));
        Assert.That(inventory.GetItemCount(qi.item), Is.EqualTo(3));
        Assert.That(state.Stones, Is.EqualTo(2000 - 30));
        Assert.That(state.GetRemainingLimit(qi), Is.EqualTo(0));
        Assert.That(state.TryBuy("qi_return", inventory, out string reason), Is.False);
        Assert.That(reason, Does.Contain("Лимит"));
        Assert.That(state.Stones, Is.EqualTo(2000 - 30));
        Assert.That(inventory.GetItemCount(qi.item), Is.EqualTo(3));

        // Новый день — дневной лимит сбрасывается.
        state.Refresh("2026-01-06");
        Assert.That(state.GetRemainingLimit(qi), Is.EqualTo(3));
        Assert.That(state.TryBuy("qi_return", inventory, out _), Is.True);

        // Семя Дао — 1 раз на сохранение, не сбрасывается днями/неделями.
        int stonesBeforeSeed = state.Stones;
        Assert.That(state.TryBuy("seed_fire", inventory, out _), Is.True);
        Assert.That(state.Stones, Is.EqualTo(stonesBeforeSeed - 60));
        Assert.That(state.GetRemainingLimit(config.FindShopEntry("seed_fire")), Is.EqualTo(0));
        Assert.That(state.TryBuy("seed_fire", inventory, out reason), Is.False);
        Assert.That(reason, Does.Contain("куплено"));
        state.Refresh("2026-01-12");
        Assert.That(state.GetRemainingLimit(config.FindShopEntry("seed_fire")), Is.EqualTo(0));
        Assert.That(state.TryBuy("seed_fire", inventory, out _), Is.False);

        // Недельный редкий товар — 1 раз в неделю.
        RetentionShopEntryConfig weekly = config.FindShopEntry("breakthrough_veins");
        Assert.That(weekly, Is.Not.Null);
        state.Data.stones = 500;
        Assert.That(state.GetRemainingLimit(weekly), Is.EqualTo(1));
        Assert.That(state.TryBuy("breakthrough_veins", inventory, out _), Is.True);
        Assert.That(state.Stones, Is.EqualTo(410));
        Assert.That(state.TryBuy("breakthrough_veins", inventory, out reason), Is.False);
        state.Refresh("2026-01-13");
        Assert.That(state.TryBuy("breakthrough_veins", inventory, out _), Is.False,
            "Внутри той же недели редкий товар недоступен повторно.");
        state.Refresh("2026-01-19");
        Assert.That(state.GetRemainingLimit(weekly), Is.EqualTo(1),
            "В новую неделю лимит редкого товара сбрасывается.");
    }

    [Test]
    public void WeeklyKey_AndFields_ResetOnMonday_KeepWithinWeek()
    {
        Assert.That(RetentionState.GetIsoWeekKey(new System.DateTime(2025, 12, 29)), Is.EqualTo("2026-W01"));
        Assert.That(RetentionState.GetIsoWeekKey(new System.DateTime(2026, 1, 4)), Is.EqualTo("2026-W01"));
        Assert.That(RetentionState.GetIsoWeekKey(new System.DateTime(2026, 1, 5)), Is.EqualTo("2026-W02"));

        var state = MakeState("2026-01-05");
        Assert.That(state.Data.weekKey, Is.EqualTo("2026-W02"));
        state.Data.weeklyProgress[0] = 100;
        state.Data.weeklyClaimed[1] = true;

        state.Refresh("2026-01-08");
        Assert.That(state.Data.weekKey, Is.EqualTo("2026-W02"));
        Assert.That(state.GetWeeklyProgress(0), Is.EqualTo(100), "Внутри недели прогресс сохраняется.");
        Assert.That(state.IsWeeklyClaimed(1), Is.True);

        state.Refresh("2026-01-12");
        Assert.That(state.Data.weekKey, Is.EqualTo("2026-W03"));
        Assert.That(state.GetWeeklyProgress(0), Is.EqualTo(0), "В понедельник недельный прогресс сбрасывается.");
        Assert.That(state.IsWeeklyClaimed(1), Is.False);
        Assert.That(state.Data.weeklyRareBought, Is.False);
    }

    [Test]
    public void WeeklyProgress_UpdatesByActions_CapsAndClaimsOnce()
    {
        var state = MakeState("2026-01-05"); // понедельник, 2026-W02
        state.RegisterMeditationSeconds(650f);
        Assert.That(state.GetWeeklyProgress(0), Is.EqualTo(600), "Недельная цель капается целью.");
        for (int i = 0; i < 45; i++) state.RegisterAbilityCast();
        Assert.That(state.GetWeeklyProgress(1), Is.EqualTo(40));
        for (int i = 0; i < 4; i++) state.RegisterCraft();
        Assert.That(state.GetWeeklyProgress(2), Is.EqualTo(3));

        Assert.That(state.CanClaimWeekly(0), Is.True);
        int stonesBefore = state.Stones;
        Assert.That(state.TryClaimWeekly(0), Is.True);
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 25));
        Assert.That(state.TryClaimWeekly(0), Is.False, "Недельная награда выдаётся один раз.");
        Assert.That(state.TryClaimWeekly(1), Is.True);
        Assert.That(state.TryClaimWeekly(2), Is.True);
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 80), "25 + 25 + 30 камней за неделю.");

        state.Refresh("2026-01-12"); // следующий понедельник
        Assert.That(state.GetWeeklyProgress(0), Is.EqualTo(0));
        Assert.That(state.GetWeeklyProgress(1), Is.EqualTo(0));
        Assert.That(state.GetWeeklyProgress(2), Is.EqualTo(0));
        Assert.That(state.IsWeeklyClaimed(0), Is.False);
        Assert.That(state.CanClaimWeekly(0), Is.False);
    }

    [Test]
    public void OmenMultipliers_MatchActiveOmen_AndResetWhenInactive()
    {
        var state = MakeState("2026-01-10", 99);

        state.Data.omenDayKey = state.Data.dayKey;
        state.Data.omenId = RetentionOmens.ClearSky;
        Assert.That(state.XpMultiplier, Is.EqualTo(1.20f).Within(0.0001f));
        Assert.That(state.DaoMultiplier, Is.EqualTo(1f));
        Assert.That(state.ComprehensionMultiplier, Is.EqualTo(1f));
        Assert.That(state.AlchemyBonus, Is.EqualTo(0f));

        state.Data.omenId = RetentionOmens.QuietDao;
        Assert.That(state.XpMultiplier, Is.EqualTo(1f));
        Assert.That(state.DaoMultiplier, Is.EqualTo(1.20f).Within(0.0001f));

        state.Data.omenId = RetentionOmens.Insight;
        Assert.That(state.ComprehensionMultiplier, Is.EqualTo(1.25f).Within(0.0001f));

        state.Data.omenId = RetentionOmens.HeavenlyFurnace;
        Assert.That(state.AlchemyBonus, Is.EqualTo(0.10f).Within(0.0001f));

        state.Data.omenDayKey = "2000-01-01";
        Assert.That(state.HasActiveOmen, Is.False);
        Assert.That(state.XpMultiplier, Is.EqualTo(1f));
        Assert.That(state.DaoMultiplier, Is.EqualTo(1f));
        Assert.That(state.ComprehensionMultiplier, Is.EqualTo(1f));
        Assert.That(state.AlchemyBonus, Is.EqualTo(0f));

        var host = Track(new GameObject("MeditationMultiplierTest"));
        MeditationController meditation = host.AddComponent<MeditationController>();
        meditation.ExternalXpMultiplier = 1.2f;
        meditation.ExternalDaoMultiplier = 1.2f;
        meditation.ExternalComprehensionMultiplier = 1.25f;
        Assert.That(meditation.ExternalXpMultiplier, Is.EqualTo(1.2f).Within(0.0001f));
        Assert.That(meditation.ExternalDaoMultiplier, Is.EqualTo(1.2f).Within(0.0001f));
        Assert.That(meditation.ExternalComprehensionMultiplier, Is.EqualTo(1.25f).Within(0.0001f));
    }

    [Test]
    public void OncePerSaveWithoutSeedIndex_SurvivesNextDay()
    {
        RetentionConfig config = MakeConfig();
        RetentionShopEntryConfig entry = config.FindShopEntry("seed_fire");
        Assert.That(entry, Is.Not.Null);
        entry.seedIndex = -1; // разовая покупка без seedIndex (латентный случай F8-14)
        RetentionState state = RetentionState.CreateNew(config, 4242, "2026-01-10");
        state.Data.stones = 100;
        var host = Track(new GameObject("RetentionOncePerSaveInventory"));
        Inventory inventory = host.AddComponent<Inventory>();

        Assert.That(state.TryBuy("seed_fire", inventory, out string reason), Is.True, reason);
        Assert.That(state.Stones, Is.EqualTo(40));
        Assert.That(state.GetRemainingLimit(entry), Is.EqualTo(0));
        Assert.That(state.Data.onceBought, Does.Contain("seed_fire"), "Разовая покупка хранится в onceBought (v2).");
        Assert.That(state.Data.shopDailyBought, Does.Not.Contain("once:seed_fire"));
        Assert.That(state.TryBuy("seed_fire", inventory, out reason), Is.False);

        state.Refresh("2026-01-11");
        Assert.That(state.GetRemainingLimit(entry), Is.EqualTo(0),
            "OncePerSave без seedIndex не должен сбрасываться новым днём.");
        Assert.That(state.TryBuy("seed_fire", inventory, out reason), Is.False);
        Assert.That(reason, Does.Contain("куплено"));
        Assert.That(state.Stones, Is.EqualTo(40));
    }

    [Test]
    public void SavePolicy_ThrottlesProgressOnly()
    {
        Assert.That(RetentionSavePolicy.ProgressSaveIntervalSeconds, Is.EqualTo(5f));
        Assert.That(RetentionSavePolicy.ShouldSaveProgress(10f, 15f), Is.False);
        Assert.That(RetentionSavePolicy.ShouldSaveProgress(14.99f, 15f), Is.False);
        Assert.That(RetentionSavePolicy.ShouldSaveProgress(15f, 15f), Is.True);
        Assert.That(RetentionSavePolicy.ShouldSaveProgress(20f, 15f), Is.True);
    }

    [Test]
    public void RegisterWithTodayKey_AfterClockRollback_DoesNotAccrueProgress()
    {
        var state = MakeState("2026-01-11");
        int stonesBefore = state.Stones;
        int meditationBefore = state.GetTaskProgress(0);
        int castsBefore = state.Data.totalCasts;

        Assert.That(state.RegisterMeditationSeconds(10f, "2026-01-10"), Is.False);
        Assert.That(state.RegisterAbilityCast("2026-01-10"), Is.False);
        Assert.That(state.IsClockRollbackDetected, Is.True);
        Assert.That(state.GetTaskProgress(0), Is.EqualTo(meditationBefore));
        Assert.That(state.Data.totalCasts, Is.EqualTo(castsBefore));
        Assert.That(state.Stones, Is.EqualTo(stonesBefore));
    }

    [Test]
    public void Store_SaveLoad_RoundTrips_AndFallsBackToBackup()
    {
        string path = Path.Combine(tempDir, "retention_save.json");
        var first = new RetentionSaveData
        {
            version = 1,
            seed = 123,
            dayKey = "2026-01-10",
            lastSeenDayKey = "2026-01-10",
            stones = 42,
            streak = 3,
            omenDayKey = "2026-01-10",
            omenId = 2,
            omenRerolledToday = true,
            daySealClaimed = true,
            streakClaimedToday = true
        };
        first.taskProgress[0] = 30;
        first.taskProgress[1] = 8;
        first.taskClaimed[1] = true;
        first.shopDailyBought.Add("qi_return:2");
        first.daoSeedBought[0] = 1;
        first.weeklyProgress[1] = 10;
        first.streakShield = 1;
        first.longestStreak = 5;
        first.totalDaysVisited = 7;
        first.totalSeals = 2;
        first.totalCrafts = 3;
        first.totalMeditationSeconds = 120;
        first.totalCasts = 9;
        first.breakthroughs = 1;
        first.activeTaskIds = new[] { RetentionDailyTasks.Meditate, RetentionDailyTasks.Cast, "gather_3", "hunt_2" };
        first.activeTasksDayKey = "2026-01-10";
        first.milestonesClaimed.Add("first_seal");
        first.onceBought.Add("manual_once");

        Assert.That(RetentionStore.Save(first, path), Is.True);
        RetentionSaveData loaded;
        bool fromBackup;
        Assert.That(RetentionStore.Load(path, out loaded, out fromBackup), Is.True);
        Assert.That(fromBackup, Is.False);
        Assert.That(loaded.stones, Is.EqualTo(42));
        Assert.That(loaded.seed, Is.EqualTo(123));
        Assert.That(loaded.streak, Is.EqualTo(3));
        Assert.That(loaded.omenId, Is.EqualTo(2));
        Assert.That(loaded.taskProgress[0], Is.EqualTo(30));
        Assert.That(loaded.taskClaimed[1], Is.True);
        Assert.That(loaded.shopDailyBought, Does.Contain("qi_return:2"));
        Assert.That(loaded.daoSeedBought[0], Is.EqualTo(1));
        Assert.That(loaded.weeklyProgress[1], Is.EqualTo(10));
        Assert.That(loaded.version, Is.EqualTo(RetentionSaveData.CurrentVersion), "Сохранение пишется в актуальной версии v2.");
        Assert.That(RetentionSaveData.CurrentVersion, Is.EqualTo(2));
        Assert.That(loaded.streakShield, Is.EqualTo(1));
        Assert.That(loaded.longestStreak, Is.EqualTo(5));
        Assert.That(loaded.totalDaysVisited, Is.EqualTo(7));
        Assert.That(loaded.totalSeals, Is.EqualTo(2));
        Assert.That(loaded.totalCrafts, Is.EqualTo(3));
        Assert.That(loaded.totalMeditationSeconds, Is.EqualTo(120));
        Assert.That(loaded.totalCasts, Is.EqualTo(9));
        Assert.That(loaded.breakthroughs, Is.EqualTo(1));
        Assert.That(loaded.activeTaskIds, Is.EqualTo(new[] { RetentionDailyTasks.Meditate, RetentionDailyTasks.Cast, "gather_3", "hunt_2" }));
        Assert.That(loaded.activeTasksDayKey, Is.EqualTo("2026-01-10"));
        Assert.That(loaded.milestonesClaimed, Does.Contain("first_seal"));
        Assert.That(loaded.onceBought, Does.Contain("manual_once"));

        // Вторая запись формирует .bak; при повреждении основного читается .bak.
        var second = new RetentionSaveData { seed = 123, dayKey = "2026-01-11", stones = 99, streak = 4 };
        Assert.That(RetentionStore.Save(second, path), Is.True);
        Assert.That(File.Exists(path + InventorySaveStorage.BackupSuffix), Is.True);
        File.WriteAllText(path, "{ broken json");

        Assert.That(RetentionStore.Load(path, out loaded, out fromBackup), Is.True);
        Assert.That(fromBackup, Is.True);
        Assert.That(loaded.stones, Is.EqualTo(42));
        Assert.That(loaded.dayKey, Is.EqualTo("2026-01-10"));

        // Повреждение обоих файлов не роняет игру.
        File.WriteAllText(path, "{ broken");
        File.WriteAllText(path + InventorySaveStorage.BackupSuffix, "also broken");
        Assert.That(RetentionStore.Load(path, out loaded, out fromBackup), Is.False);
        Assert.That(loaded, Is.Null);
    }
}
