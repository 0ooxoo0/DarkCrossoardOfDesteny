using UnityEngine;

/// <summary>Тон статуса техники в списке/дереве: цвет и смысл строки.</summary>
public enum DaoTechniqueTone
{
    Learned,
    Available,
    Locked
}

/// <summary>Готовая строка статуса техники для UI (чистая, покрывается тестами).</summary>
public sealed class DaoTechniqueStatus
{
    public string Text = string.Empty;
    public DaoTechniqueTone Tone;
    public bool Learned;
    public bool CanLearn;
    public int Cost;
}

/// <summary>
/// Чистая текстовая/статусная логика прогрессии Дао: статусы техник, подсказки
/// про очки и семена, фильтр экспериментальных эффектов. Без UI-зависимостей.
/// </summary>
public static class DaoProgressionModel
{
    public const string ExperimentalPrefix = "Tree_";
    public const int SeedShopPrice = 60;

    /// <summary>Служебные узлы-эффекты из префабов (51 штука) не мусорят основной список.</summary>
    public static bool IsExperimentalTechnique(TechniqueData technique)
    {
        return technique != null && !string.IsNullOrEmpty(technique.TechniqueId) &&
               technique.TechniqueId.StartsWith(ExperimentalPrefix);
    }

    /// <summary>Статус активной техники: «Изучено» / «Доступно — N очк.» / причина блокировки.</summary>
    public static DaoTechniqueStatus DescribeTechnique(DaoSystem dao, TechniqueData technique)
    {
        var status = new DaoTechniqueStatus();
        if (technique == null)
        {
            status.Text = "Нет техники";
            status.Tone = DaoTechniqueTone.Locked;
            return status;
        }

        int cost = technique.UnlockCost;
        status.Cost = cost;

        if (dao == null)
        {
            status.Text = "Нет DaoSystem";
            status.Tone = DaoTechniqueTone.Locked;
            return status;
        }

        if (dao.HasLearnedTechnique(technique))
        {
            status.Text = "Изучено";
            status.Tone = DaoTechniqueTone.Learned;
            status.Learned = true;
            return status;
        }

        string reason = dao.GetUnlockBlockReason(technique);
        if (string.IsNullOrEmpty(reason))
        {
            status.Text = "Доступно — " + (cost <= 0 ? "бесплатно" : cost + " очк.");
            status.Tone = DaoTechniqueTone.Available;
            status.CanLearn = true;
            return status;
        }

        status.Text = reason;
        status.Tone = DaoTechniqueTone.Locked;
        return status;
    }

    public static string GetPathName(DaoSystem dao, DaoType type)
    {
        DaoPath path = dao != null ? dao.GetDaoPath(type) : null;
        return path != null ? path.DisplayName : DaoTypeInfo.GetDisplayName(type);
    }

    public static string GetSeedName(DaoType type)
    {
        switch (type)
        {
            case DaoType.Fire: return "Семя Дао Огня";
            case DaoType.Body: return "Семя Дао Тела";
            case DaoType.Thunder: return "Семя Дао Грома";
            default: return "Семя Дао";
        }
    }

    /// <summary>Понятная подсказка, как открыть закрытый путь.</summary>
    public static string GetSeedUnlockHint(DaoType type)
    {
        return "Путь закрыт. Открыть: " + GetSeedName(type) + " (Лавка Знамений, " +
               SeedShopPrice + " камней; использовать в инвентаре)";
    }

    public const string PointsHint = "Медитация (B) даёт +2 очка/с активному пути, у Алтаря ×2";

    /// <summary>Заголовок дерева Дао: очки, способ получить их и подсказка для закрытого пути.</summary>
    public static string DescribeTreeHeader(DaoSystem dao, DaoType type, int nodeCount)
    {
        string pathName = GetPathName(dao, type);
        if (dao == null) return pathName;

        if (!dao.IsDaoUnlocked(type))
            return pathName + " · " + GetSeedUnlockHint(type);

        return pathName + " · узлов: " + nodeCount + " · свободно очков: " + dao.GetFreePoints(type) +
               " · " + PointsHint;
    }

    /// <summary>Что делать с выбранным путём: активен / можно сделать активным / только у Алтаря / закрыт.</summary>
    public static string DescribeActiveDaoHint(DaoSystem dao, DaoType type)
    {
        if (dao == null) return string.Empty;
        if (!dao.IsDaoUnlocked(type)) return GetSeedUnlockHint(type);
        if (dao.ActiveDao.HasValue && dao.ActiveDao.Value == type) return "Активный путь";
        if (!dao.CanSwitchDao) return "Смена активного Дао — у Алтаря (E).";
        return "Сделать активным";
    }
}
