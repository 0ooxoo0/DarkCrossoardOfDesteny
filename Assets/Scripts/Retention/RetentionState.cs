using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>Сериализуемое состояние удержания (JSON в retention_save.json).</summary>
[Serializable]
public class RetentionSaveData
{
    public const int CurrentVersion = 1;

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
        if (Data.version <= 0) Data.version = RetentionSaveData.CurrentVersion;
        if (Data.seed <= 0) Data.seed = Config.DefaultSeed;

        Data.taskProgress = ResizeInt(Data.taskProgress, DailyTaskCount);
        Data.taskClaimed = ResizeBool(Data.taskClaimed, DailyTaskCount);
        Data.weeklyProgress = ResizeInt(Data.weeklyProgress, 3);
        Data.weeklyClaimed = ResizeBool(Data.weeklyClaimed, 3);
        Data.daoSeedBought = ResizeInt(Data.daoSeedBought, 3);
        if (Data.shopDailyBought == null) Data.shopDailyBought = new List<string>();
        if (Data.dayKey == null) Data.dayKey = string.Empty;
        if (Data.lastSeenDayKey == null) Data.lastSeenDayKey = string.Empty;
        if (Data.omenDayKey == null) Data.omenDayKey = string.Empty;
        if (Data.weekKey == null) Data.weekKey = string.Empty;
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

    public bool IsClockRollbackDetected => Data.clockRollbackDetected;
    public string DayKey => Data.dayKey;
    public int Streak => Data.streak;
    public bool StreakClaimedToday => Data.streakClaimedToday;
    public int TodayStreakReward => Config.GetStreakReward(Data.streak);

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
        string previousDay = !string.IsNullOrEmpty(Data.lastSeenDayKey) &&
                             string.CompareOrdinal(Data.lastSeenDayKey, Data.dayKey) > 0
            ? Data.lastSeenDayKey
            : Data.dayKey;

        DateTime previousDate;
        DateTime todayDate;
        bool consecutive = TryParseDayKey(previousDay, out previousDate) &&
                           TryParseDayKey(today, out todayDate) &&
                           previousDate.AddDays(1) == todayDate;

        Data.streak = consecutive ? Math.Max(1, Data.streak + 1) : 1;
        Data.dayKey = today;
        Data.lastSeenDayKey = today;
        Data.clockRollbackDetected = false;
        Data.omenDayKey = today;
        Data.omenId = RetentionOmens.ComputeOmenId(today, Data.seed);
        Data.omenRerolledToday = false;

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
        Data.clockRollbackDetected = false;
        Data.streak = 1;
        Data.omenDayKey = todayKey;
        Data.omenId = RetentionOmens.ComputeOmenId(todayKey, Data.seed);
        Data.omenRerolledToday = false;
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
        if (Data.omenRerolledToday)
        {
            reason = "Знамение уже перековано сегодня";
            return false;
        }
        if (!HasActiveOmen)
        {
            reason = "Знамение дня не определено";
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

    public int TaskCount => Math.Min(DailyTaskCount, Config.Tasks != null ? Config.Tasks.Count : 0);

    public RetentionTaskConfig GetTask(int index)
    {
        return index >= 0 && index < TaskCount ? Config.Tasks[index] : null;
    }

    public int FindTaskIndex(string taskId)
    {
        return Config.FindTaskIndex(taskId);
    }

    public string GetTaskTitle(int index)
    {
        return Config.GetTaskTitle(index);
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

    /// <summary>Учитывает секунды медитации (целые секунды копятся в цель meditate_60 и недельную цель).</summary>
    public bool RegisterMeditationSeconds(float seconds, string todayKey = null)
    {
        if (!string.IsNullOrEmpty(todayKey)) Refresh(todayKey);
        int whole = (int)Math.Floor(seconds + 0.0001f);
        if (whole <= 0) return false;
        bool changed = AddTaskProgress(FindTaskIndex(RetentionDailyTasks.Meditate), whole);
        if (AddWeeklyProgress(0, whole)) changed = true;
        return changed;
    }

    public bool RegisterAbilityCast(string todayKey = null)
    {
        if (!string.IsNullOrEmpty(todayKey)) Refresh(todayKey);
        bool changed = AddTaskProgress(FindTaskIndex(RetentionDailyTasks.Cast), 1);
        if (AddWeeklyProgress(1, 1)) changed = true;
        return changed;
    }

    /// <summary>Прибавка опыта Ци: отрицательные дельты (сброс ступени/прорыв) игнорируются.</summary>
    public bool RegisterXpDelta(int delta, string todayKey = null)
    {
        if (!string.IsNullOrEmpty(todayKey)) Refresh(todayKey);
        if (delta <= 0) return false;
        return AddTaskProgress(FindTaskIndex(RetentionDailyTasks.Xp), delta);
    }

    public bool RegisterCraft(string todayKey = null)
    {
        if (!string.IsNullOrEmpty(todayKey)) Refresh(todayKey);
        bool changed = AddTaskProgress(FindTaskIndex(RetentionDailyTasks.Brew), 1);
        if (AddWeeklyProgress(2, 1)) changed = true;
        return changed;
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
        Data.stones += Config.DaySealReward;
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
        if (TryClaimSeal()) gained += Config.DaySealReward;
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
                return Math.Max(0, limit - GetBoughtCount("once:" + entry.id));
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
                    AddBoughtCount("once:" + entry.id, 1);
                break;
        }
    }
}
