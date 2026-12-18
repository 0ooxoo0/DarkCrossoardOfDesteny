using UnityEngine;

/// <summary>Вкладки объединённой панели «Настройки Дао» (техники + древо + крафт).</summary>
public enum DaoSettingsTab
{
    Techniques = 0,
    DaoTree = 1,
    Craft = 2
}

/// <summary>Чистая модель вкладок «Настроек Дао»: порядок, подписи и нормализация индексов.</summary>
public static class DaoSettingsPanelModel
{
    public const int TabCount = 3;
    public const int Techniques = 0;
    public const int DaoTree = 1;
    public const int Craft = 2;

    public static readonly string[] TabLabels = { "Техники", "Древо Дао", "Крафт" };
    public static readonly string[] TabIds = { "techniques", "dao-tree", "craft" };

    public static int ClampTab(int index)
    {
        return Mathf.Clamp(index, 0, TabCount - 1);
    }

    public static string GetTabLabel(int index)
    {
        return TabLabels[ClampTab(index)];
    }

    public static string GetTabId(int index)
    {
        return TabIds[ClampTab(index)];
    }

    public static bool IsTabActive(int activeTab, int tabIndex)
    {
        return ClampTab(activeTab) == ClampTab(tabIndex);
    }

    public static int ResolveTabIndex(string id)
    {
        if (string.IsNullOrEmpty(id)) return Techniques;
        for (int i = 0; i < TabIds.Length; i++)
        {
            if (string.Equals(TabIds[i], id, System.StringComparison.OrdinalIgnoreCase)) return i;
        }

        return ClampTab(-1);
    }
}
