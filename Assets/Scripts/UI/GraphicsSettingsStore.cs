using UnityEngine;

/// <summary>
/// Хранит и применяет настройки графики. Вызывается при старте игры, чтобы
/// сохранённый выбор работал до открытия меню, и из панели «Настройки графики».
/// </summary>
public static class GraphicsSettingsStore
{
    public const string QualityKey = "graphics.quality";
    public const string ResolutionWidthKey = "graphics.resolution.width";
    public const string ResolutionHeightKey = "graphics.resolution.height";
    public const string FullscreenKey = "graphics.fullscreen";
    public const string VSyncKey = "graphics.vsync";
    public const string FpsLimitKey = "graphics.fps";

    public static readonly int[] FpsValues = { 30, 60, 120, 0 };
    public static readonly string[] FpsLabels = { "30", "60", "120", "Без ограничения" };
    public static readonly FullScreenMode[] FullscreenModes =
    {
        FullScreenMode.ExclusiveFullScreen,
        FullScreenMode.FullScreenWindow,
        FullScreenMode.Windowed
    };
    public static readonly string[] FullscreenLabels =
    {
        "Полный экран",
        "Окно без рамки",
        "Оконный"
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ApplyOnStartup()
    {
        ApplyAll();
    }

    public static void ApplyAll()
    {
        ApplyQuality(GetQualityIndex(), false);
        QualitySettings.vSyncCount = GetVSyncEnabled() ? 1 : 0;
        ApplyFps(GetFpsLimit(), false);

        int width = PlayerPrefs.GetInt(ResolutionWidthKey, 0);
        int height = PlayerPrefs.GetInt(ResolutionHeightKey, 0);
        if (width > 0 && height > 0)
        {
            FullScreenMode mode = GetFullscreenMode();
            Screen.SetResolution(width, height, mode);
        }
    }

    public static int GetQualityIndex()
    {
        int count = QualitySettings.names.Length;
        if (count <= 0) return 0;

        int saved = PlayerPrefs.GetInt(QualityKey, QualitySettings.GetQualityLevel());
        return Mathf.Clamp(saved, 0, count - 1);
    }

    public static void ApplyQuality(int index, bool save = true)
    {
        int count = QualitySettings.names.Length;
        if (count <= 0) return;

        index = Mathf.Clamp(index, 0, count - 1);
        QualitySettings.SetQualityLevel(index, true);
        if (!save) return;

        PlayerPrefs.SetInt(QualityKey, index);
        PlayerPrefs.Save();
    }

    public static string QualityDisplayName(int index)
    {
        if (index < 0 || index >= QualitySettings.names.Length) return "—";
        string name = QualitySettings.names[index];
        switch (name)
        {
            case "Mobile": return "Экономное";
            case "PC": return "Стандартное";
            default: return name;
        }
    }

    public static bool GetVSyncEnabled()
    {
        return PlayerPrefs.GetInt(VSyncKey, 1) == 1;
    }

    public static void ApplyVSync(bool enabled)
    {
        QualitySettings.vSyncCount = enabled ? 1 : 0;
        PlayerPrefs.SetInt(VSyncKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static int GetFpsLimit()
    {
        return Mathf.Max(0, PlayerPrefs.GetInt(FpsLimitKey, 0));
    }

    public static void ApplyFps(int fps, bool save = true)
    {
        fps = Mathf.Max(0, fps);
        Application.targetFrameRate = fps > 0 ? fps : -1;
        if (!save) return;

        PlayerPrefs.SetInt(FpsLimitKey, fps);
        PlayerPrefs.Save();
    }

    public static FullScreenMode GetFullscreenMode()
    {
        int saved = PlayerPrefs.GetInt(FullscreenKey, (int)FullScreenMode.FullScreenWindow);
        var mode = (FullScreenMode)saved;
        for (int i = 0; i < FullscreenModes.Length; i++)
            if (FullscreenModes[i] == mode) return mode;
        return FullScreenMode.FullScreenWindow;
    }

    public static void ApplyResolution(int width, int height, FullScreenMode mode)
    {
        if (width <= 0 || height <= 0) return;

        Screen.SetResolution(width, height, mode);
        PlayerPrefs.SetInt(ResolutionWidthKey, width);
        PlayerPrefs.SetInt(ResolutionHeightKey, height);
        PlayerPrefs.SetInt(FullscreenKey, (int)mode);
        PlayerPrefs.Save();
    }

    public static void ResetToDefaults()
    {
        int qualityCount = QualitySettings.names.Length;
        int defaultQuality = qualityCount > 0 ? qualityCount - 1 : 0;
        for (int i = 0; i < qualityCount; i++)
        {
            if (QualitySettings.names[i] == "PC")
            {
                defaultQuality = i;
                break;
            }
        }

        PlayerPrefs.SetInt(QualityKey, defaultQuality);
        PlayerPrefs.SetInt(VSyncKey, 1);
        PlayerPrefs.SetInt(FpsLimitKey, 0);
        PlayerPrefs.SetInt(FullscreenKey, (int)FullScreenMode.FullScreenWindow);
        Resolution native = Screen.currentResolution;
        PlayerPrefs.SetInt(ResolutionWidthKey, native.width);
        PlayerPrefs.SetInt(ResolutionHeightKey, native.height);
        PlayerPrefs.Save();

        ApplyAll();
    }
}
