using UnityEngine;

/// <summary>Снимок настроек графики на момент открытия панели — для отмены изменений.</summary>
public readonly struct GraphicsSettingsSnapshot
{
    public readonly int QualityIndex;
    public readonly int ResolutionWidth;
    public readonly int ResolutionHeight;
    public readonly FullScreenMode FullscreenMode;
    public readonly bool VSync;
    public readonly int FpsLimit;

    public GraphicsSettingsSnapshot(int qualityIndex, int resolutionWidth, int resolutionHeight,
        FullScreenMode fullscreenMode, bool vsync, int fpsLimit)
    {
        QualityIndex = qualityIndex;
        ResolutionWidth = resolutionWidth;
        ResolutionHeight = resolutionHeight;
        FullscreenMode = fullscreenMode;
        VSync = vsync;
        FpsLimit = fpsLimit;
    }
}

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

    public static void Save()
    {
        PlayerPrefs.Save();
    }

    public static GraphicsSettingsSnapshot CaptureSnapshot()
    {
        int width = Mathf.Max(1, PlayerPrefs.GetInt(ResolutionWidthKey, Screen.width));
        int height = Mathf.Max(1, PlayerPrefs.GetInt(ResolutionHeightKey, Screen.height));
        return new GraphicsSettingsSnapshot(GetQualityIndex(), width, height, GetFullscreenMode(),
            GetVSyncEnabled(), GetFpsLimit());
    }

    public static bool MatchesSnapshot(GraphicsSettingsSnapshot snapshot)
    {
        int width = PlayerPrefs.GetInt(ResolutionWidthKey, snapshot.ResolutionWidth);
        int height = PlayerPrefs.GetInt(ResolutionHeightKey, snapshot.ResolutionHeight);
        return GetQualityIndex() == snapshot.QualityIndex &&
               width == snapshot.ResolutionWidth &&
               height == snapshot.ResolutionHeight &&
               GetFullscreenMode() == snapshot.FullscreenMode &&
               GetVSyncEnabled() == snapshot.VSync &&
               GetFpsLimit() == snapshot.FpsLimit;
    }

    public static void RestoreSnapshot(GraphicsSettingsSnapshot snapshot)
    {
        int qualityCount = QualitySettings.names.Length;
        int quality = qualityCount > 0 ? Mathf.Clamp(snapshot.QualityIndex, 0, qualityCount - 1) : 0;

        PlayerPrefs.SetInt(QualityKey, quality);
        PlayerPrefs.SetInt(ResolutionWidthKey, Mathf.Max(1, snapshot.ResolutionWidth));
        PlayerPrefs.SetInt(ResolutionHeightKey, Mathf.Max(1, snapshot.ResolutionHeight));
        PlayerPrefs.SetInt(FullscreenKey, (int)snapshot.FullscreenMode);
        PlayerPrefs.SetInt(VSyncKey, snapshot.VSync ? 1 : 0);
        PlayerPrefs.SetInt(FpsLimitKey, Mathf.Max(0, snapshot.FpsLimit));

        ApplyAll();
        Save();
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
