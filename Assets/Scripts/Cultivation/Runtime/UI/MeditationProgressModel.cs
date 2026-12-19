using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>Входные данные для чистой модели прогресса медитации.</summary>
public sealed class MeditationProgressInput
{
    public int ExperienceQi;
    public int ExperienceToNext;
    public bool AtMaxStage;
    public bool CanBreakthrough;

    public bool HasActiveDao;
    public string DaoName = string.Empty;
    public int DaoTotalPoints;
    public int DaoFreePoints;
    public int DaoLevel;
    public int DaoIntoLevel;
    public int DaoPointsPerLevel;
    public bool DaoMaxLevel;
    public bool AnyFreeDaoPoints;

    public int Comprehension;
    public float ComprehensionFraction;

    public float XpPerSecond;
    public float DaoPerSecond;
    public float QiPerSecond;
    public float ComprehensionPerMinute;

    public int SessionExperience;
    public int SessionDaoPoints;
    public int SessionComprehension;
    public int SessionQi;

    public bool IsMeditating;
    public bool IsSafeZone;
    public float Multiplier = 1f;
}

/// <summary>Готовые строки/шкалы оверлея и экрана медитации.</summary>
public sealed class MeditationProgressSnapshot
{
    public string ExperienceLine = string.Empty;
    public string DaoLine = string.Empty;
    public string ComprehensionLine = string.Empty;
    public string RateLine = string.Empty;
    public string SessionLine = string.Empty;
    public string NextStepLine = string.Empty;
    public string PointsHintLine = string.Empty;
    public string ZoneLine = string.Empty;

    public float Experience01;
    public float Dao01;
    public bool ExperienceCapped;
    public bool ShowOpenCultivationButton;
}

/// <summary>
/// Чистое форматирование прогресса медитации: опыт/до следующей ступени,
/// очки Дао/до следующего уровня, Прозрение, скорости, накопления сессии,
/// подсказка «что дальше» и текст последствий прерывания. Покрывается тестами.
/// </summary>
public static class MeditationProgressModel
{
    public static MeditationProgressSnapshot Build(MeditationProgressInput input)
    {
        var snapshot = new MeditationProgressSnapshot();
        if (input == null) return snapshot;

        int xp = Mathf.Max(0, input.ExperienceQi);
        int cap = Mathf.Max(1, input.ExperienceToNext);
        float xpRate = Mathf.Max(0f, input.XpPerSecond);
        float daoRate = Mathf.Max(0f, input.DaoPerSecond);
        float qiRate = Mathf.Max(0f, input.QiPerSecond);
        float compPerMinute = Mathf.Max(0f, input.ComprehensionPerMinute);
        float compPerSecond = compPerMinute / 60f;
        float multiplier = Mathf.Max(0f, input.Multiplier);
        if (multiplier <= 0f) multiplier = 1f;

        snapshot.Experience01 = input.AtMaxStage ? 1f : Mathf.Clamp01((float)xp / cap);
        snapshot.ExperienceCapped = !input.AtMaxStage && xp >= cap;
        snapshot.ShowOpenCultivationButton = snapshot.ExperienceCapped;

        if (input.AtMaxStage)
        {
            snapshot.ExperienceLine = "Опыт Ци: " + xp + " (предел культивации)";
        }
        else if (snapshot.ExperienceCapped)
        {
            snapshot.ExperienceLine = "Опыт Ци: " + xp + " / " + cap + " — ступень заполнена";
        }
        else
        {
            int remaining = Mathf.Max(0, cap - xp);
            snapshot.ExperienceLine = "Опыт Ци: " + xp + " / " + cap + " (+" + FormatRate(xpRate) +
                                     "/с, до следующей ступени " + FormatEta(remaining, xpRate) + ")";
        }

        if (!input.HasActiveDao)
        {
            snapshot.DaoLine = "Очки Дао: активный путь не выбран";
            snapshot.Dao01 = 0f;
        }
        else
        {
            string daoName = string.IsNullOrEmpty(input.DaoName) ? "Дао" : input.DaoName;
            string levelText = "уровень " + Mathf.Max(0, input.DaoLevel);
            string vsNext;
            if (input.DaoMaxLevel)
            {
                snapshot.Dao01 = 1f;
                vsNext = "уровень максимальный";
            }
            else
            {
                int perLevel = Mathf.Max(1, input.DaoPointsPerLevel);
                int into = Mathf.Clamp(input.DaoIntoLevel, 0, perLevel);
                snapshot.Dao01 = Mathf.Clamp01((float)into / perLevel);
                int remaining = Mathf.Max(0, perLevel - into);
                vsNext = "до следующего уровня " + FormatEta(remaining, daoRate);
            }

            snapshot.DaoLine = "Очки Дао · " + daoName + ": всего " + Mathf.Max(0, input.DaoTotalPoints) +
                               " (" + levelText + ") · свободно " + Mathf.Max(0, input.DaoFreePoints) +
                               " (+" + FormatRate(daoRate) + "/с, " + vsNext + ")";
        }
        snapshot.Dao01 = input.HasActiveDao ? snapshot.Dao01 : 0f;

        float fraction = Mathf.Clamp01(input.ComprehensionFraction);
        snapshot.ComprehensionLine = "Прозрение: " + Mathf.Max(0, input.Comprehension) +
                                     " (+" + FormatRate(compPerSecond) + "/с, до +1 " +
                                     FormatEta(Mathf.Max(0f, 1f - fraction), compPerSecond) + ")";

        snapshot.RateLine = "Сейчас: +" + FormatRate(xpRate) + " XP/с, +" + FormatRate(daoRate) +
                            " Дао/с, Прозрение +" + FormatRate(compPerMinute) + "/мин, Ци +" +
                            FormatRate(qiRate) + "/с";

        snapshot.SessionLine = "За сессию: опыт +" + Mathf.Max(0, input.SessionExperience) +
                               " · Дао +" + Mathf.Max(0, input.SessionDaoPoints) +
                               " · Прозрение +" + Mathf.Max(0, input.SessionComprehension) +
                               " · Ци +" + Mathf.Max(0, input.SessionQi);

        if (input.AtMaxStage)
            snapshot.NextStepLine = "Достигнут предел культивации";
        else if (snapshot.ExperienceCapped)
            snapshot.NextStepLine = "Опыт ступени заполнен! Откройте культивацию (Tab) → Прорыв";

        bool hasPoints = input.AnyFreeDaoPoints || (input.HasActiveDao && input.DaoFreePoints > 0);
        snapshot.PointsHintLine = hasPoints
            ? "Доступны очки Дао — откройте Древо Дао/Скиллы (Tab)"
            : string.Empty;

        snapshot.ZoneLine = input.IsSafeZone
            ? "У Алтаря: ×" + multiplier.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) +
              ", безопасная зона — без штрафа за остановку и урон"
            : "Вне зоны Алтаря: прерывание (урон/остановка) — «Срыв Ци»";

        return snapshot;
    }

    /// <summary>ETA в секундах/минутах; «—», если скорость нулевая.</summary>
    public static string FormatEta(float remainingUnits, float ratePerSecond)
    {
        if (ratePerSecond <= 0.0001f || remainingUnits <= 0f) return "—";
        float seconds = remainingUnits / ratePerSecond;
        if (float.IsNaN(seconds) || float.IsInfinity(seconds)) return "—";
        if (seconds >= 3600f)
        {
            int totalMinutes = Mathf.CeilToInt(seconds / 60f);
            return "~" + (totalMinutes / 60) + " ч " + (totalMinutes % 60) + " мин";
        }
        if (seconds >= 60f)
        {
            int totalSeconds = Mathf.CeilToInt(seconds);
            return "~" + (totalSeconds / 60) + " мин " + (totalSeconds % 60) + " с";
        }
        return "~" + Mathf.Max(1, Mathf.CeilToInt(seconds)) + " с";
    }

    public static string FormatRate(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return "0";
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        float abs = Mathf.Abs(value);
        if (abs > 0f && abs < 1f)
            return value.ToString("0.00", culture).TrimEnd('0').TrimEnd('.');
        if (Mathf.Abs(value - Mathf.Round(value)) < 0.05f)
            return Mathf.RoundToInt(value).ToString(culture);
        return value.ToString("0.#", culture);
    }

    /// <summary>
    /// Понятный текст последствий прерывания с цифрами стадии и советом про Алтарь.
    /// </summary>
    public static string FormatInterruptionMessage(CultivationFailureStage stage, int lostExperience)
    {
        if (stage == null) return "Медитация прервана.";

        int sessionPercent = Mathf.RoundToInt(stage.SessionExperienceLossPercent * 100f);
        int stagePercent = Mathf.RoundToInt(stage.StageExperienceLossPercent * 100f);
        var builder = new StringBuilder(256);
        builder.Append("Медитация прервана: −").Append(sessionPercent).Append("% опыта сессии");
        if (stagePercent > 0)
            builder.Append(", −").Append(stagePercent).Append("% опыта ступени");
        if (lostExperience > 0)
            builder.Append(" (потеряно ").Append(lostExperience).Append(" опыта)");

        builder.Append("; ").Append(stage.DisplayName).Append(' ')
            .Append(Mathf.RoundToInt(stage.DurationSeconds)).Append(" с: ");

        var parts = new List<string>(4);
        int regen = Mathf.RoundToInt((1f - stage.QiRegenMultiplier) * 100f);
        if (regen > 0) parts.Add("реген Ци −" + regen + "%");
        int damage = Mathf.RoundToInt((1f - stage.DamageDealtMultiplier) * 100f);
        if (damage > 0) parts.Add("урон −" + damage + "%");
        int taken = Mathf.RoundToInt((stage.DamageTakenMultiplier - 1f) * 100f);
        if (taken > 0) parts.Add("получаемый урон +" + taken + "%");
        int hp = Mathf.RoundToInt((1f - stage.MaxHealthMultiplier) * 100f);
        if (hp > 0) parts.Add("HP −" + hp + "%");
        builder.Append(parts.Count > 0 ? string.Join(", ", parts) : "без штрафов");

        if (stage.MeditationBlockSeconds > 0f)
            builder.Append("; медитация недоступна ").Append(Mathf.RoundToInt(stage.MeditationBlockSeconds)).Append(" с");
        builder.Append(". Совет: медитируйте у Алтаря — там ×2 и безопасная зона без штрафа за остановку и урон.");
        return builder.ToString();
    }
}
