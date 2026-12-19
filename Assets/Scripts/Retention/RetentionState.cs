using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>Сериализуемое состояние удержания (JSON в retention_save.json).</summary>
[Serializable]
public class RetentionSaveData
{
    public const int CurrentVersion = 2;

    public int version = CurrentVersion;
    public int seed;
    public string dayKey = string.Empty;
    public string lastSeenDayKey = string.Empty;
    public int stones;
    public int streak;
    public string omenDayKey = string.Empty;
    public int omenId;
    public bool omenRerolledToday;
    public int[] taskProgress = new int[4];
    public bool[] taskClaimed = new bool[4];
    public bool daySealClaimed;
    public bool streakClaimedToday;
    public string weekKey = string.Empty;
    public int[] weeklyProgress = new int[3];
    public bool[] weeklyClaimed = new bool[3];
    public List<string> shopDailyBought = new List<string>();
    public bool weeklyRareBought;
    public int[] daoSeedBought = new int[3];
    public bool clockRollbackDetected;

    // v2: сводка возврата, «Небесная отсрочка», счётчики «Летописи», активные задания и разовые покупки.
    public string lastVisitDayKey = string.Empty;
    public string returnNoticeDayKey = string.Empty;
    public int returnGapDays;
    public int returnOldStreak;
    public bool returnShieldUsed;
    public int streakShield;
    public int longestStreak;
    public int totalDaysVisited;
    public int totalSeals;
    public int totalCrafts;
    public int totalMeditationSeconds;
    public int totalCasts;
    public int breakthroughs;
    public string[] activeTaskIds = new string[0];
    public string activeTasksDayKey = string.Empty;
    public List<string> milestonesClaimed = new List<string>();
    public List<string> onceBought = new List<string>();
}

/// <summary>
/// Чистая модель ежедневной петли «Знамение Небес»: дата/день, омен, задания,
/// серия, покупки и перековка. Не зависит от сцены, MonoBehaviour и Time;
/// дата передаётся аргументом dayKey (yyyy-MM-dd) для детерминированных тестов.
/// </summary>
public sealed class RetentionState
{
    public const string DateFormat = "yyyy-MM-dd";
    public const int DailyTaskCount = 4;

    public RetentionConfig Config { get; private set; }
    public RetentionSaveData Data { get; private set; }

    public RetentionState(RetentionConfig config, RetentionSaveData data)
    {
        Config = config != null ? config : RetentionConfig.CreateDefault();
        Data = data ?? new RetentionSaveData();
        Normalize();
    }

    public static RetentionState CreateNew(RetentionConfig config, int seed, string todayKey)
    {
        RetentionConfig resolvedConfig = config != null ? config : RetentionConfig.CreateDefault();
        int safeSeed = seed > 0 ? seed : resolvedConfig.DefaultSeed;
        var data = new RetentionSaveData { version = RetentionSaveData.CurrentVersion, seed = safeSeed };
        var state = new RetentionState(resolvedConfig, data);
        state.Refresh(todayKey);
        return state;
    }

    private void Normalize()
    {
        int loadedVersion = Data.version <= 0 ? RetentionSaveData.CurrentVersion : Data.version;
        bool migrateV1 = loadedVersion < RetentionSaveData.CurrentVersion;
        Data.version = RetentionSaveData.CurrentVersion;
        if (Data.seed <= 0) Data.seed = Config.DefaultSeed;

        if (Data.dayKey == null) Data.dayKey = string.Empty;
        if (Data.lastSeenDayKey == null) Data.lastSeenDayKey = string.Empty;
        if (Data.lastVisitDayKey == null) Data.lastVisitDayKey = string.Empty;
        if (Data.returnNoticeDayKey == null) Data.returnNoticeDayKey = string.Empty;
        if (Data.omenDayKey == null) Data.omenDayKey = string.Empty;
        if (Data.weekKey == null) Data.weekKey = string.Empty;
        if (Data.activeTasksDayKey == null) Data.activeTasksDayKey = string.Empty;
        if (Data.milestonesClaimed == null) Data.milestonesClaimed = new List<string>();
        if (Data.onceBought == null) Data.onceBought = new List<string>();
        if (Data.activeTaskIds == null) Data.activeTaskIds = new string[0];

        Data.taskProgress = ResizeInt(Data.taskProgress, DailyTaskCount);
        Data.taskClaimed = ResizeBool(Data.taskClaimed, DailyTaskCount);
        Data.weeklyProgress = ResizeInt(Data.weeklyProgress, 3);
        Data.weeklyClaimed = ResizeBool(Data.weeklyClaimed, 3);
        Data.daoSeedBought = ResizeInt(Data.daoSeedBought, 3);
        if (Data.shopDailyBought == null) Data.shopDailyBought = new List<string>();

        if (migrateV1)
        {
            // v1→v2: меняем только структуру. Камни, прогресс заданий, серия и омен
            // сохраняются как есть; награды задним числом не начисляются.
            Data.milestonesClaimed.Clear();
            Data.onceBought.Clear();
            Data.longestStreak = Math.Max(1, Data.streak);
            Data.totalDaysVisited = string.IsNullOrEmpty(Data.dayKey) ? 0 : 1;
            Data.streakShield = 0;
            Data.returnGapDays = 0;
            Data.returnOldStreak = 0;
            Data.returnShieldUsed = false;
            Data.returnNoticeDayKey = string.Empty;
            Data.lastVisitDayKey = string.Empty;
            Data.totalSeals = 0;
            Data.totalCrafts = 0;
            Data.totalMeditationSeconds = 0;
            Data.totalCasts = 0;
            Data.breakthroughs = 0;
            if (!string.IsNullOrEmpty(Data.dayKey))
            {
                Data.activeTaskIds = LegacyTaskIds();
                Data.activeTasksDayKey = Data.dayKey;
            }
            else
            {
                Data.activeTaskIds = new string[0];
                Data.activeTasksDayKey = string.Empty;
            }
        }
        else
        {
            Data.streakShield = Math.Max(0, Data.streakShield);
            Data.longestStreak = Math.Max(0, Data.longestStreak);
            Data.totalDaysVisited = Math.Max(0, Data.totalDaysVisited);
            Data.returnGapDays = Math.Max(0, Data.returnGapDays);
            Data.returnOldStreak = Math.Max(0, Data.returnOldStreak);
            Data.totalSeals = Math.Max(0, Data.totalSeals);
            Data.totalCrafts = Math.Max(0, Data.totalCrafts);
            Data.totalMeditationSeconds = Math.Max(0, Data.totalMeditationSeconds);
            Data.totalCasts = Math.Max(0, Data.totalCasts);
            Data.breakthroughs = Math.Max(0, Data.breakthroughs);
        }

        EnsureActiveTasks();
    }

    private static string[] LegacyTaskIds()
    {
        return new[]
        {
            RetentionDailyTasks.Meditate,
            RetentionDailyTasks.Cast,
            RetentionDailyTasks.Xp,
            RetentionDailyTasks.Brew
        };
    }

    private void EnsureActiveTasks()
    {
        if (Data.activeTaskIds == null) Data.activeTaskIds = new string[0];
        if (string.IsNullOrEmpty(Data.dayKey)) return;

        bool valid = Data.activeTaskIds.Length == DailyTaskCount && Data.activeTasksDayKey == Data.dayKey;
        if (valid)
        {
            for (int i = 0; i < Data.activeTaskIds.Length; i++)
            {
                string id = Data.activeTaskIds[i];
                if (string.IsNullOrEmpty(id) || FindPoolTask(id) == null)
                {
                    valid = false;
                    break;
                }
            }
        }
        if (valid) return;

        var poolIds = new List<string>();
        if (Config.Tasks != null)
        {
            for (int i = 0; i < Config.Tasks.Count; i++)
            {
                RetentionTaskConfig task = Config.Tasks[i];
                if (task != null && !string.IsNullOrEmpty(task.id)) poolIds.Add(task.id);
            }
        }
        if (poolIds.Count == 0) poolIds.AddRange(LegacyTaskIds());

        Data.activeTaskIds = RetentionDailyTasks.BuildActiveTaskIds(Data.dayKey, Data.seed, poolIds);
        Data.activeTasksDayKey = Data.dayKey;
    }

    private RetentionTaskConfig FindPoolTask(string taskId)
    {
        if (Config.Tasks == null || string.IsNullOrEmpty(taskId)) return null;
        for (int i = 0; i < Config.Tasks.Count; i++)
        {
            RetentionTaskConfig task = Config.Tasks[i];
            if (task != null && task.id == taskId) return task;
        }
        return null;
    }

    private static int[] ResizeInt(int[] source, int length)
    {
        var result = new int[length];
        if (source != null)
        {
            int count = Math.Min(source.Length, length);
            for (int i = 0; i < count; i++) result[i] = Math.Max(0, source[i]);
        }
        return result;
    }

    private static bool[] ResizeBool(bool[] source, int length)
    {
        var result = new bool[length];
        if (source != null)
        {
            int count = Math.Min(source.Length, length);
            for (int i = 0; i < count; i++) result[i] = source[i];
        }
        return result;
    }

    // ----------------------------------------------------------------- Даты

    public static string TodayKey()
    {
        return DateTime.Now.ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    public static string GetDayKey(DateTime date)
    {
        return date.ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    public static bool TryParseDayKey(string dayKey, out DateTime date)
    {
        return DateTime.TryParseExact(dayKey, DateFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out date);
    }

    /// <summary>ISO-неделя (понедельник — начало недели), например 2026-W51.</summary>
    public static string GetIsoWeekKey(DateTime date)
    {
        DateTime day = date.Date;
        int offsetFromMonday = ((int)day.DayOfWeek + 6) % 7;
        DateTime monday = day.AddDays(-offsetFromMonday);
        DateTime thursday = monday.AddDays(3);
        int week = ((thursday.DayOfYear - 1) / 7) + 1;
        return thursday.Year.ToString("0000", CultureInfo.InvariantCulture) + "-W" +
               week.ToString("00", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------- День/серия

    /// <summary>Скрывает «Сводку странствий» до следующего дня (кнопка «Понятно»).</summary>
    public bool DismissReturnSummary()
    {
        if (!HasReturnSummary) return false;
        Data.returnNoticeDayKey = Data.dayKey;
        return true;
    }

    public bool IsClockRollbackDetected => Data.clockRollbackDetected;
    public string DayKey => Data.dayKey;
    public int Streak => Data.streak;
    public int StreakShield => Data.streakShield;
    public int LongestStreak => Data.longestStreak;
    public int TotalDaysVisited => Data.totalDaysVisited;
    public bool StreakClaimedToday => Data.streakClaimedToday;
    public int TodayStreakReward => Config.GetStreakReward(Data.streak);
    public bool HasReturnSummary => Data.returnGapDays >= 1 && Data.returnNoticeDayKey != Data.dayKey;

    /// <summary>
    /// Сверяет день с todayKey: сбрасывает задания на новый день, обновляет серию и омен,
    /// начисляет награду серии 1 раз/день; при откате часов ничего не сбрасывает и не начисляет.
    /// </summary>
    public bool Refresh(string todayKey)
    {
        string today = string.IsNullOrWhiteSpace(todayKey) ? Data.dayKey : todayKey.Trim();
        if (string.IsNullOrEmpty(today)) return false;

        if (string.IsNullOrEmpty(Data.dayKey))
        {
            StartFirstDay(today);
            return true;
        }

        int comparison = string.CompareOrdinal(today, Data.dayKey);
        if (comparison < 0)
        {
            if (!Data.clockRollbackDetected)
            {
                Data.clockRollbackDetected = true;
                return true;
            }
            return false;
        }

        if (comparison == 0)
        {
            bool changed = false;
            if (Data.clockRollbackDetected)
            {
                Data.clockRollbackDetected = false;
                changed = true;
            }
            if (Data.omenDayKey != today)
            {
                Data.omenDayKey = today;
                Data.omenId = RetentionOmens.ComputeOmenId(today, Data.seed);
                Data.omenRerolledToday = false;
                changed = true;
            }
            return changed;
        }

        // Новый день.
        string previousDay = Data.dayKey;
        DateTime previousDate;
        DateTime todayDate;
        int gapDays;
        if (TryParseDayKey(previousDay, out previousDate) && TryParseDayKey(today, out todayDate))
            gapDays = (todayDate.Date - previousDate.Date).Days;
        else
            gapDays = 99;

        int oldStreak = Data.streak;
        bool shieldUsed = false;
        if (gapDays == 1)
        {
            Data.streak = Math.Max(1, Data.streak + 1);
        }
        else if (gapDays == 2 && Data.streakShield > 0)
        {
            // «Небесная отсрочка» закрывает ровно один пропущенный день.
            Data.streakShield--;
            Data.streak = Math.Max(1, Data.streak + 1);
            shieldUsed = true;
        }
        else
        {
            Data.streak = 1;
        }

        Data.lastVisitDayKey = Data.dayKey;
        Data.dayKey = today;
        Data.lastSeenDayKey = today;
        Data.clockRollbackDetected = false;
        Data.returnGapDays = gapDays;
        Data.returnOldStreak = oldStreak;
        Data.returnShieldUsed = shieldUsed;
        Data.totalDaysVisited = Math.Max(0, Data.totalDaysVisited) + 1;
        Data.longestStreak = Math.Max(Data.longestStreak, Data.streak);

        if (!shieldUsed && gapDays == 1 && Data.streak % Config.StreakShieldEveryDays == 0)
            Data.streakShield = Math.Min(Config.StreakShieldMax, Data.streakShield + 1);

        Data.omenDayKey = today;
        Data.omenId = RetentionOmens.ComputeOmenId(today, Data.seed);
        Data.omenRerolledToday = false;

        EnsureActiveTasks();
        ResetDailyProgress();
        Data.daySealClaimed = false;
        Data.shopDailyBought.Clear();
        Data.streakClaimedToday = false;

        DateTime parsedDay;
        string weekKey = TryParseDayKey(today, out parsedDay) ? GetIsoWeekKey(parsedDay) : string.Empty;
        if (Data.weekKey != weekKey)
        {
            Data.weekKey = weekKey;
            Data.weeklyProgress = new int[3];
            Data.weeklyClaimed = new bool[3];
            Data.weeklyRareBought = false;
        }

        GrantStreakReward();
        return true;
    }

    private void StartFirstDay(string todayKey)
    {
        Data.dayKey = todayKey;
        Data.lastSeenDayKey = todayKey;
        Data.lastVisitDayKey = string.Empty;
        Data.clockRollbackDetected = false;
        Data.streak = 1;
        Data.streakShield = 0;
        Data.longestStreak = 1;
        Data.totalDaysVisited = 1;
        Data.returnGapDays = 0;
        Data.returnOldStreak = 0;
        Data.returnShieldUsed = false;
        Data.returnNoticeDayKey = string.Empty;
        Data.totalSeals = 0;
        Data.totalCrafts = 0;
        Data.totalMeditationSeconds = 0;
        Data.totalCasts = 0;
        Data.breakthroughs = 0;
        Data.omenDayKey = todayKey;
        Data.omenId = RetentionOmens.ComputeOmenId(todayKey, Data.seed);
        Data.omenRerolledToday = false;
        Data.activeTaskIds = new string[0];
        Data.activeTasksDayKey = string.Empty;
        EnsureActiveTasks();
        ResetDailyProgress();
        Data.daySealClaimed = false;
        Data.shopDailyBought.Clear();
        Data.streakClaimedToday = false;

        DateTime date;
        Data.weekKey = TryParseDayKey(todayKey, out date) ? GetIsoWeekKey(date) : string.Empty;
        Data.weeklyProgress = new int[3];
        Data.weeklyClaimed = new bool[3];
        Data.weeklyRareBought = false;

        GrantStreakReward();
    }

    private void ResetDailyProgress()
    {
        Data.taskProgress = new int[DailyTaskCount];
        Data.taskClaimed = new bool[DailyTaskCount];
    }

    private void GrantStreakReward()
    {
        if (Data.streakClaimedToday) return;
        int reward = TodayStreakReward;
        if (reward > 0) Data.stones += reward;
        Data.streakClaimedToday = true;
    }

    // ---------------------------------------------------------------- Знамение

    public bool HasActiveOmen => !string.IsNullOrEmpty(Data.dayKey) && Data.omenDayKey == Data.dayKey;

    public int ActiveOmenId => HasActiveOmen ? Math.Max(0, Math.Min(RetentionOmens.Count - 1, Data.omenId)) : -1;

    public RetentionOmenDefinition Omen => RetentionOmens.Get(ActiveOmenId >= 0 ? ActiveOmenId : 0);

    public float XpMultiplier => HasActiveOmen ? RetentionOmens.XpMultiplier(ActiveOmenId) : 1f;
    public float DaoMultiplier => HasActiveOmen ? RetentionOmens.DaoMultiplier(ActiveOmenId) : 1f;
    public float ComprehensionMultiplier => HasActiveOmen ? RetentionOmens.ComprehensionMultiplier(ActiveOmenId) : 1f;
    public float AlchemyBonus => HasActiveOmen ? RetentionOmens.AlchemyBonus(ActiveOmenId) : 0f;

    public int Stones => Data.stones;
    public bool OmenRerolledToday => Data.omenRerolledToday;

    public bool CanRerollOmen(out string reason)
    {
        reason = string.Empty;
        if (!HasActiveOmen)
        {
            reason = "Знамение дня не определено";
            return false;
        }
        if (ActiveOmenId == RetentionOmens.Grand)
        {
            reason = "Великое Знамение не перекуют";
            return false;
        }
        if (Data.omenRerolledToday)
        {
            reason = "Знамение уже перековано сегодня";
            return false;
        }
        if (Data.stones < Config.RerollCost)
        {
            reason = "Не хватает духовных камней";
            return false;
        }
        return true;
    }

    public bool TryRerollOmen()
    {
        string reason;
        return TryRerollOmen(out reason);
    }

    public bool TryRerollOmen(out string reason)
    {
        if (!CanRerollOmen(out reason)) return false;

        Data.stones -= Config.RerollCost;
        Data.omenId = RetentionOmens.ComputeRerolledOmenId(Data.omenId, Data.seed);
        Data.omenDayKey = Data.dayKey;
        Data.omenRerolledToday = true;
        return true;
    }

    // ---------------------------------------------------------------- Задания

    public int TaskCount => Data.activeTaskIds != null ? Math.Min(DailyTaskCount, Data.activeTaskIds.Length) : 0;

    public RetentionTaskConfig GetTask(int index)
    {
        if (index < 0 || index >= TaskCount) return null;
        return FindPoolTask(Data.activeTaskIds[index]);
    }

    public string GetTaskId(int index)
    {
        return index >= 0 && index < TaskCount && Data.activeTaskIds != null ? Data.activeTaskIds[index] : string.Empty;
    }

    /// <summary>Индекс задания среди 4 активных на сегодня (или -1, если оно не активно).</summary>
    public int FindTaskIndex(string taskId)
    {
        if (string.IsNullOrEmpty(taskId) || Data.activeTaskIds == null) return -1;
        int count = Math.Min(DailyTaskCount, Data.activeTaskIds.Length);
        for (int i = 0; i < count; i++)
        {
            if (Data.activeTaskIds[i] == taskId) return i;
        }
        return -1;
    }

    public string GetTaskTitle(int index)
    {
        RetentionTaskConfig task = GetTask(index);
        return task != null ? RetentionDailyTasks.GetTitle(task.id) : string.Empty;
    }

    public int GetTaskTarget(int index)
    {
        RetentionTaskConfig task = GetTask(index);
        return task != null ? Math.Max(1, task.target) : 1;
    }

    public int GetTaskReward(int index)
    {
        RetentionTaskConfig task = GetTask(index);
        return task != null ? Math.Max(0, task.reward) : 0;
    }

    public int GetTaskProgress(int index)
    {
        return index >= 0 && index < Data.taskProgress.Length ? Data.taskProgress[index] : 0;
    }

    public bool IsTaskComplete(int index)
    {
        if (index < 0 || index >= TaskCount) return false;
        return GetTaskProgress(index) >= GetTaskTarget(index);
    }

    public bool IsTaskClaimed(int index)
    {
        return index >= 0 && index < Data.taskClaimed.Length && Data.taskClaimed[index];
    }

    public bool CanClaimTask(int index)
    {
        return index >= 0 && index < TaskCount && IsTaskComplete(index) && !IsTaskClaimed(index);
    }

    public bool AreAllTasksComplete()
    {
        if (TaskCount <= 0) return false;
        for (int i = 0; i < TaskCount; i++)
        {
            if (!IsTaskComplete(i)) return false;
        }
        return true;
    }

    public bool CanClaimSeal => !Data.daySealClaimed && AreAllTasksComplete();
    public bool DaySealClaimed => Data.daySealClaimed;

    /// <summary>Добор печати дня: 50 камней в день минус награды 4 активных заданий.</summary>
    public int DaySealRewardNow
    {
        get
        {
            int taskRewards = 0;
            for (int i = 0; i < TaskCount; i++) taskRewards += GetTaskReward(i);
            return Math.Max(0, Config.TotalDailyStones - taskRewards);
        }
    }

    private bool AddTaskProgress(int index, int amount)
    {
        if (amount <= 0 || index < 0 || index >= TaskCount) return false;
        int target = GetTaskTarget(index);
        int before = Data.taskProgress[index];
        int after = Math.Min(target, before + amount);
        if (after == before) return false;
        Data.taskProgress[index] = after;
        return true;
    }

    public bool AddTaskProgress(string taskId, int amount)
    {
        return AddTaskProgress(FindTaskIndex(taskId), amount);
    }

    private bool PrepareRegistration(string todayKey)
    {
        if (string.IsNullOrEmpty(todayKey)) return true;
        Refresh(todayKey);
        return !IsClockRollbackDetected;
    }

    /// <summary>Учитывает секунды медитации (целые секунды копятся в цель meditate_60 и недельную цель).</summary>
    public bool RegisterMeditationSeconds(float seconds, string todayKey = null)
    {
        if (!PrepareRegistration(todayKey)) return false;
        int whole = (int)Math.Floor(seconds + 0.0001f);
        if (whole <= 0) return false;
        Data.totalMeditationSeconds = Math.Max(0, Data.totalMeditationSeconds) + whole;
        AddTaskProgress(RetentionDailyTasks.Meditate, whole);
        AddWeeklyProgress(0, whole);
        return true;
    }

    public bool RegisterAbilityCast(string todayKey = null)
    {
        if (!PrepareRegistration(todayKey)) return false;
        Data.totalCasts = Math.Max(0, Data.totalCasts) + 1;
        AddTaskProgress(RetentionDailyTasks.Cast, 1);
        AddWeeklyProgress(1, 1);
        return true;
    }

    /// <summary>Прибавка опыта Ци: отрицательные дельты (сброс ступени/прорыв) игнорируются.</summary>
    public bool RegisterXpDelta(int delta, string todayKey = null)
    {
        if (!PrepareRegistration(todayKey)) return false;
        if (delta <= 0) return false;
        return AddTaskProgress(RetentionDailyTasks.Xp, delta);
    }

    public bool RegisterCraft(string todayKey = null)
    {
        if (!PrepareRegistration(todayKey)) return false;
        Data.totalCrafts = Math.Max(0, Data.totalCrafts) + 1;
        AddTaskProgress(RetentionDailyTasks.Brew, 1);
        AddWeeklyProgress(2, 1);
        return true;
    }

    /// <summary>Успешный прорыв (хук CultivationSystem.OnBreakthroughSucceeded) для «Летописи».</summary>
    public bool RegisterBreakthrough()
    {
        Data.breakthroughs = Math.Max(0, Data.breakthroughs) + 1;
        return true;
    }

    /// <summary>Сбор трав («Дар земли»): учитывает добавленные в инвентарь травы.</summary>
    public bool AddGather(int count)
    {
        return AddTaskProgress(RetentionDailyTasks.Gather, count);
    }

    public bool RegisterGather(int count, string todayKey = null)
    {
        if (!PrepareRegistration(todayKey)) return false;
        return AddGather(count);
    }

    /// <summary>Добыча материалов зверя («След зверя»): учитывает мясо/шкуры/ядра.</summary>
    public bool AddHunt(int count)
    {
        return AddTaskProgress(RetentionDailyTasks.Hunt, count);
    }

    public bool RegisterHunt(int count, string todayKey = null)
    {
        if (!PrepareRegistration(todayKey)) return false;
        return AddHunt(count);
    }

    public bool TryClaimTask(int index)
    {
        if (!CanClaimTask(index)) return false;
        Data.taskClaimed[index] = true;
        Data.stones += GetTaskReward(index);
        return true;
    }

    public bool TryClaimTask(string taskId)
    {
        return TryClaimTask(FindTaskIndex(taskId));
    }

    public bool TryClaimSeal()
    {
        if (!CanClaimSeal) return false;
        Data.daySealClaimed = true;
        Data.totalSeals = Math.Max(0, Data.totalSeals) + 1;
        Data.stones += DaySealRewardNow;
        return true;
    }

    /// <summary>Забирает все готовые задания и печать дня; возвращает полученные камни.</summary>
    public int TryClaimAllReady()
    {
        int gained = 0;
        for (int i = 0; i < TaskCount; i++)
        {
            if (!TryClaimTask(i)) continue;
            gained += GetTaskReward(i);
        }
        int sealReward = DaySealRewardNow;
        if (TryClaimSeal()) gained += sealReward;
        return gained;
    }

    // ------------------------------------------------------------ Недельные поля

    private bool AddWeeklyProgress(int index, int amount)
    {
        if (amount <= 0 || index < 0 || index >= Data.weeklyProgress.Length) return false;
        int target = Config.GetWeeklyTarget(index);
        int before = Data.weeklyProgress[index];
        int after = Math.Min(target, before + amount);
        if (after == before) return false;
        Data.weeklyProgress[index] = after;
        return true;
    }

    public int GetWeeklyProgress(int index)
    {
        return index >= 0 && index < Data.weeklyProgress.Length ? Data.weeklyProgress[index] : 0;
    }

    public bool IsWeeklyClaimed(int index)
    {
        return index >= 0 && index < Data.weeklyClaimed.Length && Data.weeklyClaimed[index];
    }

    public bool IsWeeklyComplete(int index)
    {
        return GetWeeklyProgress(index) >= Config.GetWeeklyTarget(index);
    }

    public bool CanClaimWeekly(int index)
    {
        return index >= 0 && index < Data.weeklyClaimed.Length && IsWeeklyComplete(index) && !Data.weeklyClaimed[index];
    }

    public bool TryClaimWeekly(int index)
    {
        if (!CanClaimWeekly(index)) return false;
        Data.weeklyClaimed[index] = true;
        Data.stones += Config.GetWeeklyReward(index);
        return true;
    }

    // ----------------------------------------------------------------- Лавка

    public RetentionShopEntryConfig FindShopEntry(string entryId)
    {
        return Config.FindShopEntry(entryId);
    }

    public int GetRemainingLimit(RetentionShopEntryConfig entry)
    {
        if (entry == null) return 0;
        int limit = entry.Limit;

        switch (entry.LimitKind)
        {
            case RetentionShopLimitKind.Daily:
                return Math.Max(0, limit - GetBoughtCount(entry.id));
            case RetentionShopLimitKind.Weekly:
                return Data.weeklyRareBought ? 0 : limit;
            case RetentionShopLimitKind.OncePerSave:
                if (entry.seedIndex >= 0 && entry.seedIndex < Data.daoSeedBought.Length)
                    return Data.daoSeedBought[entry.seedIndex] == 0 ? limit : 0;
                return Math.Max(0, limit - GetOnceBoughtCount(entry.id));
            default:
                return 0;
        }
    }

    public int GetBoughtCount(string entryId)
    {
        if (string.IsNullOrEmpty(entryId) || Data.shopDailyBought == null) return 0;

        for (int i = 0; i < Data.shopDailyBought.Count; i++)
        {
            string record = Data.shopDailyBought[i];
            if (string.IsNullOrEmpty(record)) continue;
            int separator = record.IndexOf(':');
            if (separator <= 0) continue;
            string id = record.Substring(0, separator);
            if (id != entryId) continue;

            int count;
            if (int.TryParse(record.Substring(separator + 1), out count)) return count;
        }
        return 0;
    }

    private void AddBoughtCount(string entryId, int delta)
    {
        if (string.IsNullOrEmpty(entryId)) return;

        for (int i = 0; i < Data.shopDailyBought.Count; i++)
        {
            string record = Data.shopDailyBought[i];
            if (string.IsNullOrEmpty(record)) continue;
            int separator = record.IndexOf(':');
            if (separator <= 0) continue;
            if (record.Substring(0, separator) != entryId) continue;

            int count;
            if (!int.TryParse(record.Substring(separator + 1), out count)) count = 0;
            count = Math.Max(0, count + delta);
            if (count == 0) Data.shopDailyBought.RemoveAt(i);
            else Data.shopDailyBought[i] = entryId + ":" + count;
            return;
        }

        if (delta > 0) Data.shopDailyBought.Add(entryId + ":" + delta);
    }

    public ItemData ResolveEntryItem(RetentionShopEntryConfig entry, Func<RetentionShopEntryConfig, ItemData> resolver)
    {
        if (entry == null) return null;
        if (entry.item != null) return entry.item;
        return resolver != null ? resolver(entry) : null;
    }

    public string GetBuyBlockReason(RetentionShopEntryConfig entry, Inventory inventory,
        Func<RetentionShopEntryConfig, ItemData> resolver = null)
    {
        if (entry == null) return "Товар не найден";

        ItemData item = ResolveEntryItem(entry, resolver);
        if (item == null) return "Предмет недоступен";

        if (GetRemainingLimit(entry) <= 0)
            return entry.LimitKind == RetentionShopLimitKind.OncePerSave ? "Уже куплено" : "Лимит исчерпан";

        if (Data.stones < entry.Price) return "Не хватает духовных камней";

        if (inventory == null) return "Нет инвентаря";
        if (inventory.GetFreeSpace(item) < entry.Quantity) return "Нет места в инвентаре";

        return string.Empty;
    }

    public bool CanBuy(RetentionShopEntryConfig entry, Inventory inventory,
        Func<RetentionShopEntryConfig, ItemData> resolver = null)
    {
        return string.IsNullOrEmpty(GetBuyBlockReason(entry, inventory, resolver));
    }

    public bool TryBuy(string entryId, Inventory inventory, out string reason,
        Func<RetentionShopEntryConfig, ItemData> resolver = null)
    {
        reason = string.Empty;
        RetentionShopEntryConfig entry = FindShopEntry(entryId);
        if (entry == null)
        {
            reason = "Товар не найден";
            return false;
        }
        return TryBuy(entry, inventory, out reason, resolver);
    }

    public bool TryBuy(RetentionShopEntryConfig entry, Inventory inventory, out string reason,
        Func<RetentionShopEntryConfig, ItemData> resolver = null)
    {
        reason = GetBuyBlockReason(entry, inventory, resolver);
        if (!string.IsNullOrEmpty(reason)) return false;

        ItemData item = ResolveEntryItem(entry, resolver);
        if (!inventory.AddItem(item, entry.Quantity))
        {
            reason = "Не удалось добавить предмет";
            return false;
        }

        Data.stones = Math.Max(0, Data.stones - entry.Price);
        MarkBought(entry);
        return true;
    }

    private void MarkBought(RetentionShopEntryConfig entry)
    {
        switch (entry.LimitKind)
        {
            case RetentionShopLimitKind.Daily:
                AddBoughtCount(entry.id, 1);
                break;
            case RetentionShopLimitKind.Weekly:
                Data.weeklyRareBought = true;
                break;
            case RetentionShopLimitKind.OncePerSave:
                if (entry.seedIndex >= 0 && entry.seedIndex < Data.daoSeedBought.Length)
                    Data.daoSeedBought[entry.seedIndex] = 1;
                else
                {
                    if (Data.onceBought == null) Data.onceBought = new List<string>();
                    Data.onceBought.Add(entry.id);
                }
                break;
        }
    }

    private int GetOnceBoughtCount(string entryId)
    {
        if (string.IsNullOrEmpty(entryId) || Data.onceBought == null) return 0;
        int count = 0;
        for (int i = 0; i < Data.onceBought.Count; i++)
        {
            if (Data.onceBought[i] == entryId) count++;
        }
        return count;
    }
}
