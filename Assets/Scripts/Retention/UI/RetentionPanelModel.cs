using System;
using System.Collections.Generic;
using UnityEngine;

public enum RetentionTaskRowState
{
    InProgress,
    Ready,
    Claimed
}

public sealed class RetentionTaskRowModel
{
    public int Index;
    public string Id;
    public string Title;
    public int Progress;
    public int Target;
    public int Reward;
    public float Progress01;
    public string ProgressText;
    public string RewardText;
    public string ButtonLabel;
    public string Hint;
    public bool CanClaim;
    public RetentionTaskRowState State;
}

public sealed class RetentionShopRowModel
{
    public RetentionShopEntryConfig Entry;
    public string Id;
    public string Title;
    public string PriceText;
    public string QuantityText;
    public string LimitText;
    public int Remaining;
    public bool CanBuy;
    public string Reason;
    public string ButtonLabel;
    public string Hint;
}

/// <summary>«Сводка странствий» при возврате: разрыв, серия, отсрочка и новое знамение.</summary>
public sealed class RetentionReturnSummary
{
    public int GapDays;
    public int OldStreak;
    public int Streak;
    public int ShieldChargesLeft;
    public bool ShieldUsed;
    public bool StreakBroken;
    public string OmenName;
    public string Line1;
    public string Line2;
    public string FullText;
}

public sealed class RetentionMilestoneRowModel
{
    public string Id;
    public string Title;
    public int Progress;
    public int Target;
    public int Reward;
    public string ProgressText;
    public string ButtonLabel;
    public bool CanClaim;
    public bool Claimed;
    public bool Complete;
}

public sealed class RetentionWeeklyRowModel
{
    public int Index;
    public string Title;
    public int Progress;
    public int Target;
    public int Reward;
    public float Progress01;
    public string ProgressText;
    public string RewardText;
    public string ButtonLabel;
    public bool CanClaim;
    public bool Claimed;
}

public enum RetentionShopStatusKind
{
    None,
    Success,
    Error
}

/// <summary>
/// Статус последнего действия в лавке. Хранит результат покупки до следующего
/// действия/смены вкладки/закрытия и не даёт общему Refresh затереть его причиной
/// первой заблокированной строки.
/// </summary>
public sealed class RetentionShopStatusModel
{
    public const string PurchaseSuccessMessage = "Покупка совершена";

    public RetentionShopStatusKind Kind { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public bool HasMessage => Kind != RetentionShopStatusKind.None && !string.IsNullOrEmpty(Message);

    public void Reset()
    {
        Kind = RetentionShopStatusKind.None;
        Message = string.Empty;
    }

    public void SetPurchaseResult(bool success, string failureReason, string successMessage = null)
    {
        if (success)
        {
            Kind = RetentionShopStatusKind.Success;
            Message = string.IsNullOrEmpty(successMessage) ? PurchaseSuccessMessage : successMessage;
            return;
        }

        Kind = RetentionShopStatusKind.Error;
        Message = string.IsNullOrEmpty(failureReason) ? "Не удалось совершить покупку" : failureReason;
    }
}

/// <summary>
/// Чистая логика форматирования UI «Знамение Небес»: строки HUD-чипа, карточка омена,
/// задания, печать дня, серия, товары лавки и причины недоступности покупки.
/// UI-классы только отображают эти модели.
/// </summary>
public static class RetentionPanelModel
{
    public const string TabToday = "Сегодня";
    public const string TabShop = "Лавка";
    public const string TabPath = "Путь";
    public const string TabChronicle = "Летопись";
    public const string SeedUsageHint = "Открывает новый путь Дао навсегда; после покупки используйте в инвентаре";
    public const string SeedPurchaseMessage =
        "Покупка совершена · Семя в инвентаре — используйте его, чтобы открыть путь Дао";

    public static bool IsSeedEntry(RetentionShopEntryConfig entry)
    {
        return entry != null && entry.seedIndex >= 0;
    }

    public static string FormatSeedPurchaseMessage(RetentionShopEntryConfig entry, bool bought)
    {
        return bought && IsSeedEntry(entry) ? SeedPurchaseMessage : null;
    }

    public static string GetWeeklyTitle(int index)
    {
        switch (index)
        {
            case 0: return "Дыхание Луны";
            case 1: return "Танец техник";
            case 2: return "Алхимический долг";
            default: return "Испытание Луны";
        }
    }

    public static string FormatWeeklyLegend()
    {
        return "Испытания Луны сбрасываются в понедельник в 00:00. Редкий товар недели ждёт в лавке.";
    }

    /// <summary>Короткая подсказка действия в строке ежедневного испытания.</summary>
    public static string GetTaskHint(string taskId, int target)
    {
        int safeTarget = Mathf.Max(1, target);
        switch (taskId)
        {
            case RetentionDailyTasks.Meditate:
                return "Медитируйте " + safeTarget + " с (B)";
            case RetentionDailyTasks.Cast:
                return "Примените способности " + safeTarget + " раз (1–5)";
            case RetentionDailyTasks.Xp:
                return "Получите " + safeTarget + " опыта Ци";
            case RetentionDailyTasks.Brew:
                return "Сварите пилюлю у печи (E) или в походном крафте (мясо — с манекенов/охоты)";
            case RetentionDailyTasks.Gather:
                return "Соберите " + safeTarget + " травы в мире";
            case RetentionDailyTasks.Hunt:
                return "Добудьте " + safeTarget + " материалов зверя (охота/манекены)";
            default:
                return string.Empty;
        }
    }

    public static string FormatTaskCompletedToast(RetentionState state, int index)
    {
        if (state == null || index < 0 || index >= state.TaskCount) return string.Empty;
        return "Испытание выполнено: «" + state.GetTaskTitle(index) + "» — награда +" +
               state.GetTaskReward(index) + " камней ждёт в «Знамениях»";
    }

    public static string FormatAllTasksToast(RetentionState state)
    {
        if (state == null) return "Все испытания выполнены — Печать дня доступна в «Знамениях»";
        return "Все испытания выполнены — Печать дня (+" + state.DaySealRewardNow +
               ") доступна в «Знамениях»";
    }

    public static RetentionMilestoneRowModel[] BuildMilestoneRows(RetentionState state)
    {
        IReadOnlyList<RetentionMilestoneDefinition> definitions = RetentionMilestones.Definitions;
        var rows = new RetentionMilestoneRowModel[definitions.Count];
        for (int i = 0; i < definitions.Count; i++)
        {
            RetentionMilestoneDefinition definition = definitions[i];
            int rawProgress = state != null ? RetentionMilestones.GetProgress(state, definition.Id) : 0;
            int progress = Mathf.Clamp(rawProgress, 0, definition.Target);
            bool complete = rawProgress >= definition.Target;
            bool claimed = RetentionMilestones.IsClaimed(state, definition.Id);
            bool canClaim = complete && !claimed;
            rows[i] = new RetentionMilestoneRowModel
            {
                Id = definition.Id,
                Title = definition.Title,
                Progress = progress,
                Target = definition.Target,
                Reward = definition.Reward,
                ProgressText = "Прогресс: " + progress + " / " + definition.Target +
                               " · Награда: +" + definition.Reward + " камней",
                CanClaim = canClaim,
                Claimed = claimed,
                Complete = complete,
                ButtonLabel = claimed ? "Получено" : canClaim ? "Забрать" : "В пути"
            };
        }
        return rows;
    }

    public static RetentionWeeklyRowModel[] BuildWeeklyRows(RetentionState state)
    {
        if (state == null || state.Config == null || state.Config.WeeklyTargets == null)
            return Array.Empty<RetentionWeeklyRowModel>();

        int count = state.Config.WeeklyTargets.Count;
        var rows = new RetentionWeeklyRowModel[count];
        for (int i = 0; i < count; i++)
        {
            int target = state.Config.GetWeeklyTarget(i);
            int progress = state.GetWeeklyProgress(i);
            bool claimed = state.IsWeeklyClaimed(i);
            int reward = state.Config.GetWeeklyReward(i);

            var row = new RetentionWeeklyRowModel
            {
                Index = i,
                Title = GetWeeklyTitle(i),
                Progress = progress,
                Target = target,
                Reward = reward,
                Progress01 = target > 0 ? Mathf.Clamp01((float)progress / target) : 0f,
                ProgressText = progress + " / " + target,
                RewardText = "+" + reward + " камней",
                CanClaim = state.CanClaimWeekly(i),
                Claimed = claimed
            };
            row.ButtonLabel = claimed ? "Получено" : row.CanClaim ? "Забрать" : "В процессе";
            rows[i] = row;
        }
        return rows;
    }

    public static string FormatOmenName(RetentionState state)
    {
        return state != null ? state.Omen.Name : "—";
    }

    public static string FormatOmenCardTitle(RetentionState state)
    {
        return "Знамение дня: " + FormatOmenName(state);
    }

    public static string FormatOmenDescription(RetentionState state)
    {
        return state != null ? state.Omen.Description : string.Empty;
    }

    public static string FormatOmenEffect(RetentionState state)
    {
        return state != null ? state.Omen.EffectText : string.Empty;
    }

    /// <summary>Оставшееся время до полуночи в формате «до HH:mm».</summary>
    public static string FormatResetCountdown(DateTime now)
    {
        DateTime nextMidnight = now.Date.AddDays(1);
        double minutes = Math.Floor((nextMidnight - now).TotalMinutes);
        if (minutes < 0) minutes = 0;
        if (minutes > 1439) minutes = 1439;

        int total = (int)minutes;
        int hours = total / 60;
        int mins = total % 60;
        return "до " + hours.ToString("00") + ":" + mins.ToString("00");
    }

    /// <summary>Двухстрочная сводка возврата для баннера в шапке панели (null, если сводки нет).</summary>
    public static RetentionReturnSummary BuildReturnSummary(RetentionState state)
    {
        if (state == null || !state.HasReturnSummary) return null;

        int gapDays = Math.Max(1, state.Data.returnGapDays);
        int oldStreak = Math.Max(1, state.Data.returnOldStreak);
        int streak = state.Streak;
        string omenName = state.HasActiveOmen ? state.Omen.Name : "—";

        var summary = new RetentionReturnSummary
        {
            GapDays = gapDays,
            OldStreak = oldStreak,
            Streak = streak,
            ShieldChargesLeft = state.StreakShield,
            ShieldUsed = state.Data.returnShieldUsed,
            OmenName = omenName
        };

        if (gapDays == 1)
        {
            summary.Line1 = "Прошёл 1 день · Серия: " + streak + " дн. продолжается";
            summary.Line2 = "Новое Знамение дня: " + omenName;
            summary.FullText = summary.Line1 + " · " + summary.Line2;
        }
        else if (summary.ShieldUsed)
        {
            summary.Line1 = "Прошло " + gapDays + " дн. · Пропущен 1 день — сработала Небесная отсрочка (осталось " +
                            summary.ShieldChargesLeft + ")";
            summary.Line2 = "Серия: " + streak + " дн. · Новое Знамение: " + omenName;
            summary.FullText = summary.Line1 + " · " + summary.Line2;
        }
        else
        {
            summary.StreakBroken = true;
            summary.Line1 = "Прошло " + gapDays + " дн. · Серия прервана (была " + oldStreak + ")";
            summary.Line2 = "Новое Знамение: " + omenName;
            summary.FullText = summary.Line1 + " · " + summary.Line2;
        }
        return summary;
    }

    public static string FormatReturnSummary(RetentionState state)
    {
        RetentionReturnSummary summary = BuildReturnSummary(state);
        return summary != null ? summary.FullText : string.Empty;
    }

    public static string FormatHudOmenLine(RetentionState state, DateTime now)
    {
        string name = "—";
        if (state != null && state.HasActiveOmen)
        {
            name = state.Omen.Id == RetentionOmens.Grand ? "Великое Знамение" : state.Omen.Name;
        }
        return "Знамение: " + name + " · " + FormatResetCountdown(now);
    }

    public static string FormatHudStonesLine(RetentionState state)
    {
        if (state == null) return "Духовные камни: 0 · Серия: 0 дн.";
        return "Духовные камни: " + state.Stones + " · Серия: " + state.Streak + " дн.";
    }

    /// <summary>Сумма наград готовых к получению заданий и доступной печати дня.</summary>
    public static int GetClaimableRewardTotal(RetentionState state)
    {
        if (state == null) return 0;
        int total = 0;
        for (int i = 0; i < state.TaskCount; i++)
        {
            if (state.CanClaimTask(i)) total += state.GetTaskReward(i);
        }
        if (state.CanClaimSeal) total += state.DaySealRewardNow;
        return total;
    }

    public static bool HasClaimableRewards(RetentionState state)
    {
        return GetClaimableRewardTotal(state) > 0;
    }

    /// <summary>Вторая строка HUD-чипа: прогресс заданий или готовность наград/печати.</summary>
    public static string FormatHudTasksLine(RetentionState state)
    {
        if (state == null) return "Испытания: 0 / " + RetentionState.DailyTaskCount;
        if (state.DaySealClaimed)
            return "Испытания: " + state.TaskCount + " / " + state.TaskCount + " · Печать забрана";
        int claimable = GetClaimableRewardTotal(state);
        if (claimable > 0) return "Забрать награды: +" + claimable + " камней";
        return "Испытания: " + CountCompletedTasks(state) + " / " + state.TaskCount;
    }

    public static string FormatStonesLine(RetentionState state)
    {
        return "Духовные камни: " + (state != null ? state.Stones : 0);
    }

    public static string FormatStreakLine(RetentionState state)
    {
        if (state == null) return "Серия: 0 дн.";
        return "Серия: " + state.Streak + " дн. · награда сегодня +" + state.TodayStreakReward;
    }

    /// <summary>Позиция в 7-дневном цикле серии (1..7).</summary>
    public static int GetStreakCycleDay(RetentionState state)
    {
        if (state == null) return 0;
        int streak = Math.Max(1, state.Streak);
        return ((streak - 1) % 7) + 1;
    }

    public static bool IsStreakDayMarked(RetentionState state, int dayNumber)
    {
        if (state == null || dayNumber < 1 || dayNumber > 7) return false;
        int cycleDay = GetStreakCycleDay(state);
        return dayNumber < cycleDay || (dayNumber == cycleDay && state.StreakClaimedToday);
    }

    public static string FormatClockWarning(RetentionState state)
    {
        return state != null && state.IsClockRollbackDetected
            ? "Часы мира сбиты — награды за сегодня не начисляются повторно"
            : string.Empty;
    }

    public static RetentionTaskRowModel[] BuildTaskRows(RetentionState state)
    {
        if (state == null) return Array.Empty<RetentionTaskRowModel>();

        int count = state.TaskCount;
        var rows = new RetentionTaskRowModel[count];
        for (int i = 0; i < count; i++)
        {
            var task = state.GetTask(i);
            string taskId = task != null ? task.id : string.Empty;
            int target = state.GetTaskTarget(i);
            int progress = state.GetTaskProgress(i);
            bool complete = state.IsTaskComplete(i);
            bool claimed = state.IsTaskClaimed(i);

            var row = new RetentionTaskRowModel
            {
                Index = i,
                Id = taskId,
                Title = state.GetTaskTitle(i),
                Progress = progress,
                Target = target,
                Reward = state.GetTaskReward(i),
                Progress01 = target > 0 ? Mathf.Clamp01((float)progress / target) : 0f,
                ProgressText = progress + " / " + target,
                RewardText = "+" + state.GetTaskReward(i) + " камней",
                Hint = GetTaskHint(taskId, target),
                State = claimed ? RetentionTaskRowState.Claimed
                    : complete ? RetentionTaskRowState.Ready
                    : RetentionTaskRowState.InProgress
            };
            row.CanClaim = state.CanClaimTask(i);
            row.ButtonLabel = row.State == RetentionTaskRowState.Claimed ? "Забрано"
                : row.State == RetentionTaskRowState.Ready ? "Забрать"
                : "В процессе";
            rows[i] = row;
        }
        return rows;
    }

    public static int CountCompletedTasks(RetentionState state)
    {
        if (state == null) return 0;
        int completed = 0;
        for (int i = 0; i < state.TaskCount; i++)
        {
            if (state.IsTaskComplete(i)) completed++;
        }
        return completed;
    }

    public static string FormatSealProgress(RetentionState state)
    {
        if (state == null) return "Выполнено: 0 / 4";
        return "Выполнено заданий: " + CountCompletedTasks(state) + " / " + state.TaskCount;
    }

    public static string FormatSealButtonLabel(RetentionState state)
    {
        if (state == null) return "Печать дня";
        if (state.DaySealClaimed) return "Печать забрана";
        if (state.CanClaimSeal) return "Забрать печать (+" + state.DaySealRewardNow + ")";
        return "Печать дня (+" + state.DaySealRewardNow + ")";
    }

    public static string FormatSealReason(RetentionState state)
    {
        if (state == null) return "Нет данных";
        if (state.DaySealClaimed) return "Печать дня уже получена";
        if (state.CanClaimSeal) return "Все испытания выполнены — заберите награду";
        return "Выполните все 4 испытания, чтобы открыть печать дня";
    }

    public static bool IsClaimAllEnabled(RetentionState state)
    {
        if (state == null) return false;
        for (int i = 0; i < state.TaskCount; i++)
        {
            if (state.CanClaimTask(i)) return true;
        }
        return state.CanClaimSeal;
    }

    public static string FormatRerollButton(RetentionState state)
    {
        int cost = state != null && state.Config != null ? state.Config.RerollCost : 0;
        return "Перековать знамение (" + cost + " камней)";
    }

    public static string FormatRerollReason(RetentionState state)
    {
        if (state == null) return "Нет данных";
        string reason;
        return state.CanRerollOmen(out reason) ? "Новое знамение выпадет детерминированно, 1 раз в день" : reason;
    }

    public static string FormatShopStatusMessage(RetentionShopStatusModel status, RetentionShopRowModel[] rows)
    {
        if (status != null && status.HasMessage) return status.Message;
        if (rows != null)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] != null && !string.IsNullOrEmpty(rows[i].Reason)) return rows[i].Reason;
            }
        }
        return string.Empty;
    }

    public static bool IsShopStatusSuccess(RetentionShopStatusModel status)
    {
        return status != null && status.Kind == RetentionShopStatusKind.Success;
    }

    public static RetentionShopRowModel[] BuildShopRows(RetentionState state, Inventory inventory,
        Func<RetentionShopEntryConfig, ItemData> resolver = null)
    {
        if (state == null || state.Config == null || state.Config.ShopEntries == null)
            return Array.Empty<RetentionShopRowModel>();

        IReadOnlyList<RetentionShopEntryConfig> entries = state.Config.ShopEntries;
        var rows = new List<RetentionShopRowModel>(entries.Count);

        for (int i = 0; i < entries.Count; i++)
        {
            RetentionShopEntryConfig entry = entries[i];
            if (entry == null) continue;

            ItemData item = state.ResolveEntryItem(entry, resolver);
            string reason = state.GetBuyBlockReason(entry, inventory, resolver);
            string title = item != null ? item.DisplayName : entry.DisplayName;

            rows.Add(new RetentionShopRowModel
            {
                Entry = entry,
                Id = entry.id,
                Title = title,
                PriceText = entry.Price + " камней",
                QuantityText = entry.Quantity > 1 ? "×" + entry.Quantity : string.Empty,
                LimitText = "Осталось: " + state.GetRemainingLimit(entry) + " / " + entry.Limit,
                Remaining = state.GetRemainingLimit(entry),
                CanBuy = string.IsNullOrEmpty(reason),
                Reason = reason,
                ButtonLabel = "Купить",
                Hint = IsSeedEntry(entry) ? SeedUsageHint : string.Empty
            });
        }

        return rows.ToArray();
    }
}
