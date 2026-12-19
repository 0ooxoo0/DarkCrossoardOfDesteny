using System;
using UnityEngine;

/// <summary>Итог применения последствий прерывания: для тоста и тестов.</summary>
public sealed class MeditationInterruptionResult
{
    public bool Applied;
    public int Severity;
    public int LostExperience;
    public CultivationFailureStage Stage;
    public string Message = string.Empty;
}

/// <summary>
/// Считает последствия прерванной медитации: выбирает стадию, отнимает опыт
/// и накладывает дебаф. Отдельный компонент, чтобы <see cref="MeditationController"/>
/// не разрастался правилами наказаний.
/// </summary>
[DisallowMultipleComponent]
public class MeditationConsequenceService : MonoBehaviour
{
    public const string SafeZoneMessage = "Медитация прервана — безопасная зона Алтаря, без штрафа";

    [Header("Ссылки")]
    [SerializeField] private CultivationDebuffController debuffs;
    [SerializeField] private CultivationSystem cultivation;
    [SerializeField] private MeditationRiskConfig config;

    /// <summary>Последний применённый результат (для тоста «Медитация прервана: …»).</summary>
    public MeditationInterruptionResult LastResult { get; private set; } = new MeditationInterruptionResult();
    public event Action<MeditationInterruptionResult> OnConsequencesApplied;

    /// <summary>Передаёт ссылки из bootstrap.</summary>
    public void Initialize(MeditationRiskConfig riskConfig, CultivationDebuffController debuffController,
        CultivationSystem cultivationSystem)
    {
        config = riskConfig;
        debuffs = debuffController;
        cultivation = cultivationSystem;
    }

    /// <summary>
    /// Применяет последствия прерывания. Смерть и любое прерывание в безопасной
    /// зоне Алтаря (урон, угроза, ручная остановка) ничего не стоят; остальные
    /// случаи эскалируют стадию.
    /// </summary>
    public void Apply(MeditationInterruptionReason reason, MeditationSession session, bool wasSafe)
    {
        LastResult = new MeditationInterruptionResult();

        if (reason == MeditationInterruptionReason.Death) return;
        if (config == null) return;

        int severity = ResolveSeverity(reason, wasSafe);
        if (severity <= 0)
        {
            if (wasSafe)
            {
                LastResult = new MeditationInterruptionResult
                {
                    Applied = false,
                    Severity = 0,
                    Message = SafeZoneMessage
                };
            }
            return;
        }

        CultivationFailureStage stage = config.GetStage(severity);
        if (stage == null) return;

        int lost = LoseExperience(session, stage);

        if (debuffs != null)
            debuffs.Apply(stage, severity);

        LastResult = new MeditationInterruptionResult
        {
            Applied = true,
            Severity = severity,
            LostExperience = lost,
            Stage = stage,
            Message = MeditationProgressModel.FormatInterruptionMessage(stage, lost)
        };
        OnConsequencesApplied?.Invoke(LastResult);
        Debug.Log($"[Meditation] {reason}: {stage.DisplayName} (стадия {severity}), потеряно {lost} опыта.");
    }

    private int ResolveSeverity(MeditationInterruptionReason reason, bool wasSafe)
    {
        int max = config.Stages != null && config.Stages.Count > 0 ? config.Stages.Count : 1;

        // Безопасная зона Алтаря: урон, угроза и ручная остановка не дают потери
        // опыта/дебафа/блока. Вне зоны сохраняется прежняя эскалация стадий.
        if (wasSafe) return 0;

        if (reason == MeditationInterruptionReason.Manual)
            return Mathf.Clamp(config.ManualPenaltyStageIndex + 1, 1, max);

        int current = debuffs != null ? debuffs.Severity : 0;
        return Mathf.Clamp(current + 1, 1, max);
    }

    private int LoseExperience(MeditationSession session, CultivationFailureStage stage)
    {
        if (cultivation == null || session == null) return 0;

        int current = cultivation.ExperienceQi;
        if (current <= 0) return 0;

        int fromSession = Mathf.CeilToInt(session.AccumulatedExperience * stage.SessionExperienceLossPercent);
        int fromStage = Mathf.CeilToInt(current * stage.StageExperienceLossPercent);
        int total = Mathf.Clamp(fromSession + fromStage, 0, current);
        if (total <= 0) return 0;

        // LoseExperiencePercent работает долей, поэтому переводим абсолютную потерю в долю.
        return cultivation.LoseExperiencePercent((float)total / current);
    }
}
