using System;
using UnityEngine;

/// <summary>Сохраняемое состояние обучения: шаг, отметки, завершение и отказ от авто-старта.</summary>
[Serializable]
public sealed class TutorialSaveState
{
    public int version = TutorialPersistence.CurrentVersion;
    public int currentIndex;
    public bool finished;
    public bool dismissed;
    public bool[] completed = new bool[0];
}

/// <summary>
/// Чистая логика сохранения обучения (PlayerPrefs): захват состояния из TutorialProgress,
/// разбор JSON с обратной совместимостью и правило авто-запуска. Покрывается EditMode-тестами.
/// </summary>
public static class TutorialPersistence
{
    public const int CurrentVersion = 1;
    public const string DoneKey = "dcod.tutorial.v1.done";
    public const string ProgressKey = "dcod.tutorial.v1.progress";

    public static TutorialSaveState CreateDefault()
    {
        return new TutorialSaveState();
    }

    /// <summary>Снимает текущее состояние обучения для сохранения.</summary>
    public static TutorialSaveState Capture(TutorialProgress progress, bool dismissed)
    {
        var state = new TutorialSaveState { version = CurrentVersion };
        if (progress == null) return state;

        state.currentIndex = Math.Max(0, progress.CurrentIndex);
        state.finished = progress.IsFinished;
        state.dismissed = dismissed || progress.IsFinished;
        state.completed = progress.CopyCompleted();
        return state;
    }

    public static string Serialize(TutorialSaveState state)
    {
        if (state == null) return string.Empty;
        state.version = CurrentVersion;
        return JsonUtility.ToJson(state);
    }

    /// <summary>Разбирает JSON обучения; старые записи без полей получают безопасные дефолты.</summary>
    public static bool TryParse(string json, out TutorialSaveState state)
    {
        state = null;
        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            TutorialSaveState loaded = JsonUtility.FromJson<TutorialSaveState>(json);
            if (loaded == null) return false;

            if (loaded.version <= 0) loaded.version = CurrentVersion;
            if (loaded.completed == null) loaded.completed = new bool[0];
            state = loaded;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Авто-старт нужен только тем, кто ещё не завершил и не закрывал обучение.</summary>
    public static bool ShouldAutoStart(TutorialSaveState state)
    {
        if (state == null) return true;
        return !state.dismissed && !state.finished;
    }

    /// <summary>Есть ли реальный прогресс (шаг или выполненные отметки) для продолжения.</summary>
    public static bool HasProgress(TutorialSaveState state)
    {
        if (state == null) return false;
        if (state.currentIndex > 0) return true;
        if (state.completed == null) return false;

        for (int i = 0; i < state.completed.Length; i++)
        {
            if (state.completed[i]) return true;
        }
        return false;
    }

    /// <summary>
    /// Восстанавливает прогресс в TutorialProgress: незавершённое обучение продолжается
    /// с сохранённого шага, завершённое — начинается заново по явному открытию.
    /// Возвращает true, если прогресс был продолжен (а не начат с нуля).
    /// </summary>
    public static bool RestoreProgress(TutorialProgress progress, TutorialSaveState state)
    {
        if (progress == null) return false;

        if (state != null && !state.finished && HasProgress(state))
        {
            progress.OpenAt(state.currentIndex, state.completed);
            return true;
        }

        progress.Open();
        return false;
    }

    /// <summary>Загружает состояние из PlayerPrefs.</summary>
    public static TutorialSaveState LoadState()
    {
        TutorialSaveState state;
        string json = PlayerPrefs.GetString(ProgressKey, string.Empty);
        if (!TryParse(json, out state))
            state = CreateDefault();

        if (PlayerPrefs.GetInt(DoneKey, 0) == 1)
            state.dismissed = true;

        return state;
    }

    /// <summary>Пишет состояние в PlayerPrefs; закрытие/завершение выставляют флаг отказа от авто-старта.</summary>
    public static void SaveState(TutorialSaveState state)
    {
        if (state == null) return;

        state.version = CurrentVersion;
        PlayerPrefs.SetString(ProgressKey, Serialize(state));
        if (state.dismissed || state.finished)
            PlayerPrefs.SetInt(DoneKey, 1);
        PlayerPrefs.Save();
    }

    /// <summary>Полный сброс обучения (для явного «пройти заново»).</summary>
    public static void ClearSavedState()
    {
        PlayerPrefs.DeleteKey(ProgressKey);
        PlayerPrefs.DeleteKey(DoneKey);
        PlayerPrefs.Save();
    }
}
