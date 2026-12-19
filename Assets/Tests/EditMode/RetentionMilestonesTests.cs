using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Проверки «Летописи странника»: 9 долгосрочных целей на 330 камней, прогресс
/// из счётчиков сейва, однократная награда, хук прорыва и строки вкладки.
/// </summary>
public class RetentionMilestonesTests
{
    private readonly List<Object> created = new List<Object>();
    private RetentionConfig config;

    [SetUp]
    public void SetUp()
    {
        config = Track(RetentionConfig.CreateDefault());
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }
        created.Clear();
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private RetentionState MakeState(string dayKey = "2026-01-10", int seed = 4242)
    {
        return RetentionState.CreateNew(config, seed, dayKey);
    }

    private static void CompleteActiveTasks(RetentionState state)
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

    [Test]
    public void Definitions_AreValid_TotalReward330()
    {
        IReadOnlyList<RetentionMilestoneDefinition> definitions = RetentionMilestones.Definitions;
        Assert.That(definitions, Is.Not.Null.And.Count.EqualTo(9));

        var ids = new HashSet<string>();
        int totalReward = 0;
        for (int i = 0; i < definitions.Count; i++)
        {
            RetentionMilestoneDefinition definition = definitions[i];
            Assert.That(definition, Is.Not.Null);
            Assert.That(string.IsNullOrWhiteSpace(definition.Id), Is.False);
            Assert.That(ids.Add(definition.Id), Is.True, "ID целей уникальны: " + definition.Id);
            Assert.That(string.IsNullOrWhiteSpace(definition.Title), Is.False);
            Assert.That(definition.Target, Is.GreaterThan(0));
            Assert.That(definition.Reward, Is.GreaterThan(0));
            totalReward += definition.Reward;
        }

        Assert.That(ids.SetEquals(new[]
        {
            RetentionMilestones.FirstSeal,
            RetentionMilestones.Streak7,
            RetentionMilestones.Streak30,
            RetentionMilestones.Alchemist10,
            RetentionMilestones.Meditation600,
            RetentionMilestones.Casts100,
            RetentionMilestones.Days7,
            RetentionMilestones.Days30,
            RetentionMilestones.FirstBreakthrough
        }), Is.True);
        Assert.That(totalReward, Is.EqualTo(330), "Суммарная награда «Летописи» — 330 камней.");

        Assert.That(RetentionMilestones.Find(RetentionMilestones.FirstSeal).Title, Is.EqualTo("Первая печать"));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.FirstSeal).Reward, Is.EqualTo(10));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Streak7).Target, Is.EqualTo(7));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Streak7).Reward, Is.EqualTo(30));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Streak30).Target, Is.EqualTo(30));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Streak30).Reward, Is.EqualTo(100));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Alchemist10).Title, Is.EqualTo("Алхимик-практик"));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Alchemist10).Reward, Is.EqualTo(25));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Meditation600).Target, Is.EqualTo(600));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Meditation600).Reward, Is.EqualTo(20));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Casts100).Target, Is.EqualTo(100));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Casts100).Reward, Is.EqualTo(20));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Days7).Target, Is.EqualTo(7));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Days7).Reward, Is.EqualTo(20));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Days30).Target, Is.EqualTo(30));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.Days30).Reward, Is.EqualTo(80));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.FirstBreakthrough).Title, Is.EqualTo("Первый прорыв"));
        Assert.That(RetentionMilestones.Find(RetentionMilestones.FirstBreakthrough).Reward, Is.EqualTo(25));
    }

    [Test]
    public void Progress_And_ClaimOnce_AddsStones()
    {
        RetentionState state = MakeState();
        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.FirstSeal), Is.EqualTo(0));
        Assert.That(RetentionMilestones.GetProgress(state, "unknown"), Is.EqualTo(0));
        Assert.That(RetentionMilestones.IsComplete(state, RetentionMilestones.FirstSeal), Is.False);
        Assert.That(RetentionMilestones.CanClaim(state, RetentionMilestones.FirstSeal), Is.False);
        Assert.That(RetentionMilestones.TryClaim(state, RetentionMilestones.FirstSeal), Is.False);
        Assert.That(RetentionMilestones.IsClaimed(state, RetentionMilestones.FirstSeal), Is.False);

        state.Data.totalSeals = 1;
        state.Data.longestStreak = 7;
        state.Data.totalCrafts = 4;
        state.Data.totalMeditationSeconds = 600;
        state.Data.totalCasts = 100;
        state.Data.totalDaysVisited = 7;
        state.Data.breakthroughs = 1;

        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.FirstSeal), Is.EqualTo(1));
        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.Streak7), Is.EqualTo(7));
        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.Alchemist10), Is.EqualTo(4));
        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.Meditation600), Is.EqualTo(600));
        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.Casts100), Is.EqualTo(100));
        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.Days7), Is.EqualTo(7));
        Assert.That(RetentionMilestones.GetProgress(state, RetentionMilestones.FirstBreakthrough), Is.EqualTo(1));

        Assert.That(RetentionMilestones.IsComplete(state, RetentionMilestones.Alchemist10), Is.False);
        Assert.That(RetentionMilestones.IsComplete(state, RetentionMilestones.Streak30), Is.False);
        Assert.That(RetentionMilestones.IsComplete(state, RetentionMilestones.Days30), Is.False);
        Assert.That(RetentionMilestones.IsComplete(state, RetentionMilestones.FirstSeal), Is.True);
        Assert.That(RetentionMilestones.CanClaim(state, RetentionMilestones.FirstSeal), Is.True);

        int stonesBefore = state.Stones;
        Assert.That(RetentionMilestones.TryClaim(state, RetentionMilestones.FirstSeal), Is.True);
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 10), "Награда «Первой печати» = 10 камней.");
        Assert.That(state.Data.milestonesClaimed, Does.Contain(RetentionMilestones.FirstSeal));
        Assert.That(RetentionMilestones.IsClaimed(state, RetentionMilestones.FirstSeal), Is.True);
        Assert.That(RetentionMilestones.CanClaim(state, RetentionMilestones.FirstSeal), Is.False);
        Assert.That(RetentionMilestones.TryClaim(state, RetentionMilestones.FirstSeal), Is.False,
            "Повторно награда «Летописи» не выдаётся.");
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 10));

        Assert.That(RetentionMilestones.TryClaim(state, RetentionMilestones.Streak7), Is.True);
        Assert.That(state.Stones, Is.EqualTo(stonesBefore + 10 + 30));
    }

    [Test]
    public void Counters_IncrementBeforeTaskCap_AndSurviveSave()
    {
        RetentionState state = MakeState();
        for (int i = 140; i > 0; i--) state.RegisterAbilityCast();
        Assert.That(state.Data.totalCasts, Is.EqualTo(140), "Счётчик кастов растёт сверх дневного капа.");
        state.RegisterMeditationSeconds(700f);
        Assert.That(state.Data.totalMeditationSeconds, Is.EqualTo(700));
        for (int i = 0; i < 12; i++) state.RegisterCraft();
        Assert.That(state.Data.totalCrafts, Is.EqualTo(12), "Счётчик варок растёт сверх дневного капа.");
        Assert.That(RetentionMilestones.IsComplete(state, RetentionMilestones.Alchemist10), Is.True);
        Assert.That(RetentionMilestones.IsComplete(state, RetentionMilestones.Meditation600), Is.True);

        CompleteActiveTasks(state);
        Assert.That(state.TryClaimSeal(), Is.True);
        Assert.That(state.Data.totalSeals, Is.EqualTo(1), "Забранная печать увеличивает счётчик «Летописи».");
    }

    [Test]
    public void BreakthroughCounter_FromEventHook()
    {
        const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        var cultivationHost = Track(new GameObject("RetentionBreakthroughCultivation"));
        CultivationSystem cultivation = cultivationHost.AddComponent<CultivationSystem>();
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);
        cultivation.SetExperienceQi(cultivation.ExperienceQiToNextStageInt);

        var serviceHost = Track(new GameObject("RetentionBreakthroughService"));
        RetentionService service = serviceHost.AddComponent<RetentionService>();
        RetentionState state = MakeState();
        try
        {
            FieldInfo stateField = typeof(RetentionService).GetField("<State>k__BackingField", privateInstance);
            FieldInfo cultivationField = typeof(RetentionService).GetField("cultivation", privateInstance);
            FieldInfo nextSaveField = typeof(RetentionService).GetField("nextSaveTime", privateInstance);
            Assert.That(stateField, Is.Not.Null);
            Assert.That(cultivationField, Is.Not.Null);
            Assert.That(nextSaveField, Is.Not.Null);
            stateField.SetValue(service, state);
            cultivationField.SetValue(service, cultivation);
            nextSaveField.SetValue(service, float.MaxValue);

            MethodInfo subscribe = typeof(RetentionService).GetMethod("Subscribe", privateInstance);
            MethodInfo unsubscribe = typeof(RetentionService).GetMethod("Unsubscribe", privateInstance);
            Assert.That(subscribe, Is.Not.Null);
            Assert.That(unsubscribe, Is.Not.Null);
            subscribe.Invoke(service, null);

            BreakthroughResult result = cultivation.TryBreakthrough(0f);
            Assert.That(result, Is.EqualTo(BreakthroughResult.Success));
            Assert.That(state.Data.breakthroughs, Is.EqualTo(1),
                "Успешный прорыв через OnBreakthroughSucceeded увеличивает счётчик.");
            Assert.That(RetentionMilestones.CanClaim(state, RetentionMilestones.FirstBreakthrough), Is.True);
            int stonesBefore = state.Stones;
            Assert.That(RetentionMilestones.TryClaim(state, RetentionMilestones.FirstBreakthrough), Is.True);
            Assert.That(state.Stones, Is.EqualTo(stonesBefore + 25));

            unsubscribe.Invoke(service, null);
            stateField.SetValue(service, null);
        }
        finally
        {
            if (service != null)
            {
                FieldInfo stateField = typeof(RetentionService).GetField("<State>k__BackingField", privateInstance);
                if (stateField != null) stateField.SetValue(service, null);
            }
        }
    }

    [Test]
    public void Rows_ReflectStates()
    {
        Assert.That(RetentionPanelModel.TabChronicle, Is.EqualTo("Летопись"));
        Assert.That(RetentionPanelModel.TabChronicle, Does.Not.EqualTo(RetentionPanelModel.TabToday));
        RetentionState state = MakeState();
        RetentionMilestoneRowModel[] rows = RetentionPanelModel.BuildMilestoneRows(state);
        Assert.That(rows, Has.Length.EqualTo(9));

        RetentionMilestoneRowModel first = FindRow(rows, RetentionMilestones.FirstSeal);
        Assert.That(first, Is.Not.Null);
        Assert.That(first.Title, Is.EqualTo("Первая печать"));
        Assert.That(first.ProgressText, Is.EqualTo("Прогресс: 0 / 1 · Награда: +10 камней"));
        Assert.That(first.ButtonLabel, Is.EqualTo("В пути"));
        Assert.That(first.CanClaim, Is.False);
        Assert.That(first.Claimed, Is.False);
        Assert.That(first.Complete, Is.False);

        state.Data.totalSeals = 1;
        rows = RetentionPanelModel.BuildMilestoneRows(state);
        first = FindRow(rows, RetentionMilestones.FirstSeal);
        Assert.That(first.Complete, Is.True);
        Assert.That(first.CanClaim, Is.True);
        Assert.That(first.ButtonLabel, Is.EqualTo("Забрать"));
        Assert.That(RetentionMilestones.TryClaim(state, RetentionMilestones.FirstSeal), Is.True);

        rows = RetentionPanelModel.BuildMilestoneRows(state);
        first = FindRow(rows, RetentionMilestones.FirstSeal);
        Assert.That(first.Claimed, Is.True);
        Assert.That(first.CanClaim, Is.False);
        Assert.That(first.ButtonLabel, Is.EqualTo("Получено"));
        Assert.That(first.ProgressText, Is.EqualTo("Прогресс: 1 / 1 · Награда: +10 камней"));

        // Прогресс сверх цели отображается с клампом, а статус остаётся выполненным.
        var casts = FindRow(rows, RetentionMilestones.Casts100);
        state.Data.totalCasts = 150;
        rows = RetentionPanelModel.BuildMilestoneRows(state);
        casts = FindRow(rows, RetentionMilestones.Casts100);
        Assert.That(casts.ProgressText, Is.EqualTo("Прогресс: 100 / 100 · Награда: +20 камней"));
        Assert.That(casts.CanClaim, Is.True);

        for (int i = 0; i < rows.Length; i++)
        {
            Assert.That(rows[i].Title, Is.Not.Null.And.Not.Empty);
            Assert.That(rows[i].ProgressText, Does.Contain("· Награда: +"));
            string label = rows[i].ButtonLabel;
            Assert.That(label == "Забрать" || label == "Получено" || label == "В пути", Is.True);
        }
    }

    private static RetentionMilestoneRowModel FindRow(RetentionMilestoneRowModel[] rows, string id)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i] != null && rows[i].Id == id) return rows[i];
        }
        return null;
    }
}
