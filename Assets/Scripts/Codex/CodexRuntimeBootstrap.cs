using UnityEngine;

/// <summary>
/// Прогревает базу Codex после загрузки сцены, чтобы первое наведение на ссылку
/// не вызывало задержку сборки реестра. Панель и тултип создаются лениво.
/// </summary>
public static class CodexRuntimeBootstrap
{
    private static bool warmedUp;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        if (warmedUp) return;
        warmedUp = true;

        CodexDatabase database = CodexDatabase.Load();
        if (database != null) database.EnsureBuilt();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOnLoad()
    {
        warmedUp = false;
    }
}
