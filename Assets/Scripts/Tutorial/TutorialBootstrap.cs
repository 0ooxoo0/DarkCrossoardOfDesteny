using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Сам находит меню паузы в сцене, добавляет туда кнопку «Обучение» и создаёт
/// контроллер обучения. В сценах без PauseMenu ничего не делает.
/// </summary>
public static class TutorialBootstrap
{
    public const string PauseMenuRootName = "PauseMenu";
    public const string PauseButtonsContainerName = "Кнопки";
    public const string TutorialButtonName = "Обучение";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Install(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Install(scene);
    }

    private static void Install(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;

        Transform pauseMenu = FindInScene(scene, PauseMenuRootName);
        if (pauseMenu == null) return;

        TutorialController controller = Object.FindFirstObjectByType<TutorialController>(FindObjectsInactive.Include);
        if (controller == null)
        {
            var go = new GameObject("[Tutorial]");
            controller = go.AddComponent<TutorialController>();
        }

        controller.BindPauseMenu(pauseMenu);

        TutorialPauseMenuHook hook = pauseMenu.GetComponent<TutorialPauseMenuHook>();
        if (hook == null) hook = pauseMenu.gameObject.AddComponent<TutorialPauseMenuHook>();
        hook.Install(controller);

        // Авто-старт только в игровой сцене AutoMap и только если обучение не закрыто игроком.
        if (scene.name == "AutoMap")
            controller.ScheduleAutoStart(0.75f);
    }

    private static Transform FindInScene(Scene scene, string objectName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] transforms = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < transforms.Length; j++)
            {
                if (transforms[j].name == objectName) return transforms[j];
            }
        }

        return null;
    }
}
