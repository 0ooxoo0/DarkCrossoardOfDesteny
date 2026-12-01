using UnityEngine;

/// <summary>
/// Культивация: прорыв, Дао, техники, медитация, алхимия и сообщения об отказах.
/// Все подписки — только на существующие события, геймплей не меняется.
/// </summary>
[DisallowMultipleComponent]
public class CultivationAudio : MonoBehaviour
{
    [SerializeField] private BreakthroughSequence breakthrough;
    [SerializeField] private CultivationSystem cultivation;
    [SerializeField] private DaoSystem dao;
    [SerializeField] private MeditationController meditation;
    [SerializeField] private CultivationCastController castController;
    [SerializeField] private AlchemyService alchemy;

    private bool meditating;
    private float lastFail = -10f;

    private void Awake()
    {
        if (breakthrough == null) breakthrough = FindFirstObjectByType<BreakthroughSequence>(FindObjectsInactive.Include);
        if (cultivation == null) cultivation = FindFirstObjectByType<CultivationSystem>(FindObjectsInactive.Include);
        if (dao == null) dao = FindFirstObjectByType<DaoSystem>(FindObjectsInactive.Include);
        if (meditation == null) meditation = FindFirstObjectByType<MeditationController>(FindObjectsInactive.Include);
        if (castController == null) castController = FindFirstObjectByType<CultivationCastController>(FindObjectsInactive.Include);
    }

    private void OnEnable()
    {
        if (breakthrough != null)
        {
            breakthrough.OnBreakthroughStarted += HandleBreakthroughStarted;
            breakthrough.OnBreakthroughResult += HandleBreakthroughResult;
        }

        if (cultivation != null) cultivation.OnBreakthroughSucceeded += HandleBreakthroughSucceeded;
        if (dao != null)
        {
            dao.OnDaoUnlocked += HandleDaoUnlocked;
            dao.OnTechniqueLearned += HandleTechniqueLearned;
        }

        if (meditation != null)
        {
            meditation.OnMeditationStarted += HandleMeditationStarted;
            meditation.OnMeditationStopped += HandleMeditationStopped;
            meditation.OnMeditationInterrupted += HandleMeditationInterrupted;
        }

        if (castController != null)
        {
            castController.OnCast += HandleCast;
            castController.OnMessage += HandleMessage;
        }

        if (alchemy == null) alchemy = FindFirstObjectByType<AlchemyService>(FindObjectsInactive.Include);
        if (alchemy != null) alchemy.OnCrafted += HandleCrafted;
    }

    private void OnDisable()
    {
        if (breakthrough != null)
        {
            breakthrough.OnBreakthroughStarted -= HandleBreakthroughStarted;
            breakthrough.OnBreakthroughResult -= HandleBreakthroughResult;
        }

        if (cultivation != null) cultivation.OnBreakthroughSucceeded -= HandleBreakthroughSucceeded;
        if (dao != null)
        {
            dao.OnDaoUnlocked -= HandleDaoUnlocked;
            dao.OnTechniqueLearned -= HandleTechniqueLearned;
        }

        if (meditation != null)
        {
            meditation.OnMeditationStarted -= HandleMeditationStarted;
            meditation.OnMeditationStopped -= HandleMeditationStopped;
            meditation.OnMeditationInterrupted -= HandleMeditationInterrupted;
        }

        if (castController != null)
        {
            castController.OnCast -= HandleCast;
            castController.OnMessage -= HandleMessage;
        }

        if (alchemy != null) alchemy.OnCrafted -= HandleCrafted;

        if (meditating)
        {
            meditating = false;
            AudioService.Instance?.StopLoop("cultivation.meditate.loop", 0.4f);
        }
    }

    private void HandleBreakthroughStarted()
    {
        AudioService.EnsureExists().Play("cultivation.breakthrough.start");
    }

    private void HandleBreakthroughResult(BreakthroughResult result, string message)
    {
        bool success = result == BreakthroughResult.Success;
        AudioService.EnsureExists().Play(success ? "cultivation.breakthrough.success" : "cultivation.breakthrough.fail");
    }

    private void HandleBreakthroughSucceeded(CultivationRealm realm)
    {
        AudioService service = AudioService.EnsureExists();
        service.Play("cultivation.realm.up", 1f);
        if (MusicDirector.Instance != null) MusicDirector.Instance.PlayStinger("music.breakthrough");
    }

    private void HandleDaoUnlocked(DaoType type)
    {
        AudioService.EnsureExists().Play("cultivation.dao.unlock");
    }

    private void HandleTechniqueLearned(TechniqueData technique)
    {
        AudioService.EnsureExists().Play("cultivation.technique.learn");
    }

    private void HandleMeditationStarted()
    {
        if (meditating) return;
        meditating = true;

        AudioService service = AudioService.EnsureExists();
        service.Play("cultivation.meditate.start");
        service.PlayLoop("cultivation.meditate.loop", 1.2f, 0.6f);
    }

    private void HandleMeditationStopped()
    {
        if (!meditating) return;
        meditating = false;
        AudioService.EnsureExists().StopLoop("cultivation.meditate.loop", 0.8f);
    }

    private void HandleMeditationInterrupted()
    {
        HandleMeditationStopped();
    }

    private void HandleCast(int index, TechniqueData technique)
    {
        if (technique == null) return;
        AudioService.EnsureExists().Play(AbilityAudio.ResolveCastId(technique.DaoType));
    }

    private void HandleCrafted(AlchemyResult result)
    {
        AudioService.EnsureExists().Play(result.Success ? "cultivation.alchemy.success" : "cultivation.alchemy.fail");
    }

    private void HandleMessage(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        if (Time.unscaledTime - lastFail < 0.25f) return;

        bool isFailure = message.StartsWith("Перезарядка") ||
                         message.StartsWith("Не хватает Ци") ||
                         message.StartsWith("Недоступно") ||
                         message.StartsWith("Слот");

        if (!isFailure) return;

        lastFail = Time.unscaledTime;
        AudioService.EnsureExists().Play("combat.spell.fail");
    }
}