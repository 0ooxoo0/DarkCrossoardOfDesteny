using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Дао-пути: уровни, активный путь, разблокировка и список доступных техник.
/// Применением техник занимается AbilitySystem (Промт B).
/// </summary>
[DisallowMultipleComponent]
public class DaoSystem : MonoBehaviour
{
    [Header("Пути")]
    [SerializeField] private List<DaoPath> daoPaths = new List<DaoPath>();
    [SerializeField] private List<DaoType> startingUnlocked = new List<DaoType> { DaoType.Sword, DaoType.Fist };

    [Header("Развитие")]
    [SerializeField, Min(1)] private int pointsPerLevel = 10;
    [SerializeField, Min(0)] private int startingLevel = 1;

    [Header("Смена активного Дао")]
    [Tooltip("false = менять Дао можно только у алтаря (Altar вызывает SetNearAltar(true)).")]
    [SerializeField] private bool canSwitchAnywhere = false;

    [Header("Ссылки")]
    [SerializeField] private CultivationSystem cultivation;

    [SerializeField] private bool hasActiveDao;
    [SerializeField] private DaoType activeDaoType = DaoType.Sword;

    private readonly Dictionary<DaoType, int> levels = new Dictionary<DaoType, int>();
    private readonly Dictionary<DaoType, int> points = new Dictionary<DaoType, int>();
    /// <summary>Очки, потраченные на узлы дерева: уровень считается от остатка.</summary>
    private readonly Dictionary<DaoType, int> spentPoints = new Dictionary<DaoType, int>();
    private readonly HashSet<DaoType> unlocked = new HashSet<DaoType>();
    private readonly List<DaoType> starterPaths = new List<DaoType>();
    private readonly Dictionary<string, TechniqueData> learnedTechniques = new Dictionary<string, TechniqueData>();
    private bool nearAltar;

    public event Action<DaoType, int> OnDaoLevelChanged;
    public event Action<DaoType> OnActiveDaoChanged;
    public event Action<DaoType> OnDaoUnlocked;
    /// <summary>(dao, points, pointsPerLevel)</summary>
    public event Action<DaoType, int, int> OnDaoPointsChanged;
    /// <summary>Свиток или иной источник добавил технику в изученные.</summary>
    public event Action<TechniqueData> OnTechniqueLearned;

    public DaoType? ActiveDao => hasActiveDao ? activeDaoType : (DaoType?)null;
    public bool CanSwitchAnywhere { get => canSwitchAnywhere; set => canSwitchAnywhere = value; }
    public bool IsNearAltar => nearAltar;
    public bool CanSwitchDao => canSwitchAnywhere || nearAltar;
    public int PointsPerLevel => Mathf.Max(1, pointsPerLevel);
    public IReadOnlyList<DaoPath> DaoPaths => daoPaths;

    private void Awake()
    {
        EnsureDictionaries();
    }

    private void EnsureDictionaries()
    {
        foreach (var type in DaoTypeInfo.All)
        {
            if (!levels.ContainsKey(type)) levels[type] = 0;
            if (!points.ContainsKey(type)) points[type] = 0;
            if (!spentPoints.ContainsKey(type)) spentPoints[type] = 0;
        }
    }

    public void Initialize(List<DaoPath> paths, CultivationSystem cultivationSystem, bool switchAnywhere,
        List<DaoType> unlockedAtStart, int levelCost, int startLevel)
    {
        daoPaths = paths ?? new List<DaoPath>();
        cultivation = cultivationSystem;
        canSwitchAnywhere = switchAnywhere;
        pointsPerLevel = Mathf.Max(1, levelCost);
        startingLevel = Mathf.Max(0, startLevel);

        levels.Clear();
        points.Clear();
        spentPoints.Clear();
        unlocked.Clear();
        learnedTechniques.Clear();
        EnsureDictionaries();

        starterPaths.Clear();
        if (unlockedAtStart != null && unlockedAtStart.Count > 0)
        {
            foreach (var type in unlockedAtStart)
                if (!starterPaths.Contains(type)) starterPaths.Add(type);
        }
        else if (startingUnlocked != null)
        {
            foreach (var type in startingUnlocked)
                if (!starterPaths.Contains(type)) starterPaths.Add(type);
        }
        if (starterPaths.Count == 0)
        {
            starterPaths.Add(DaoType.Sword);
            starterPaths.Add(DaoType.Fist);
        }

        if (unlockedAtStart != null)
        {
            foreach (var type in unlockedAtStart)
                Unlock(type, false);
        }

        if (!hasActiveDao)
        {
            foreach (var type in DaoTypeInfo.All)
            {
                if (unlocked.Contains(type))
                {
                    SetActiveDaoForced(type);
                    break;
                }
            }
        }
    }

    public CultivationSystem Cultivation => cultivation;

    public void SetCultivation(CultivationSystem system) => cultivation = system;

    public DaoPath GetDaoPath(DaoType type)
    {
        if (daoPaths == null) return null;
        for (int i = 0; i < daoPaths.Count; i++)
        {
            if (daoPaths[i] != null && daoPaths[i].DaoType == type)
                return daoPaths[i];
        }
        return null;
    }

    public int GetMaxLevel(DaoType type)
    {
        var path = GetDaoPath(type);
        return path != null ? path.MaxLevel : 10;
    }

    public int GetLevel(DaoType type)
    {
        return levels.TryGetValue(type, out int level) ? level : 0;
    }

    public int GetPoints(DaoType type)
    {
        return points.TryGetValue(type, out int value) ? value : 0;
    }

    /// <summary>Очки, потраченные на узлы дерева этого Дао.</summary>
    public int GetSpentPoints(DaoType type)
    {
        return spentPoints.TryGetValue(type, out int value) ? value : 0;
    }

    /// <summary>Свободные очки: начисленные минус потраченные на узлы дерева.</summary>
    public int GetFreePoints(DaoType type)
    {
        return Mathf.Max(0, GetPoints(type) - GetSpentPoints(type));
    }

    public int GetPointsForNextLevel()
    {
        return PointsPerLevel;
    }

    public int GetPointsIntoLevel(DaoType type)
    {
        return GetFreePoints(type) % PointsPerLevel;
    }

    public bool IsDaoUnlocked(DaoType type) => unlocked.Contains(type);

    public bool IsMaxLevel(DaoType type) => GetLevel(type) >= GetMaxLevel(type);

    public void UnlockDao(DaoType type)
    {
        Unlock(type, true);
    }

    /// <summary>Добавить технику в изученные (свиток). Уровень/реалм при этом могут быть ещё не достигнуты.</summary>
    public bool AddLearnedTechnique(TechniqueData technique)
    {
        if (technique == null || string.IsNullOrEmpty(technique.TechniqueId)) return false;

        if (!IsDaoUnlocked(technique.DaoType))
        {
            Debug.LogWarning("[DaoSystem] Нельзя изучить технику закрытого Дао: " + technique.DaoType);
            return false;
        }

        if (learnedTechniques.ContainsKey(technique.TechniqueId))
        {
            learnedTechniques[technique.TechniqueId] = technique;
            return false;
        }

        learnedTechniques[technique.TechniqueId] = technique;
        OnTechniqueLearned?.Invoke(technique);
        return true;
    }

    public bool HasLearnedTechnique(TechniqueData technique)
    {
        return technique != null && !string.IsNullOrEmpty(technique.TechniqueId) &&
               learnedTechniques.ContainsKey(technique.TechniqueId);
    }

    public bool HasLearnedTechnique(string techniqueId)
    {
        return !string.IsNullOrEmpty(techniqueId) && learnedTechniques.ContainsKey(techniqueId);
    }

    public List<TechniqueData> GetLearnedTechniques()
    {
        return new List<TechniqueData>(learnedTechniques.Values);
    }

    public string[] GetLearnedTechniqueIds()
    {
        return new List<string>(learnedTechniques.Keys).ToArray();
    }

    public TechniqueData GetTechniqueById(string techniqueId)
    {
        if (string.IsNullOrEmpty(techniqueId)) return null;
        if (learnedTechniques.TryGetValue(techniqueId, out TechniqueData learned) && learned != null)
            return learned;

        if (daoPaths == null) return null;
        for (int i = 0; i < daoPaths.Count; i++)
        {
            var path = daoPaths[i];
            if (path == null) continue;
            var techniques = path.Techniques;
            for (int j = 0; j < techniques.Count; j++)
            {
                if (techniques[j] != null && techniques[j].TechniqueId == techniqueId)
                    return techniques[j];
            }
        }
        return null;
    }

    private void Unlock(DaoType type, bool notify)
    {
        if (!unlocked.Add(type)) return;

        if (!levels.ContainsKey(type)) levels[type] = 0;
        if (!points.ContainsKey(type)) points[type] = 0;

        int level = Mathf.Clamp(startingLevel, 0, GetMaxLevel(type));
        if (level > levels[type])
        {
            levels[type] = level;
            OnDaoLevelChanged?.Invoke(type, level);
        }

        if (notify) OnDaoUnlocked?.Invoke(type);

        if (!hasActiveDao) SetActiveDaoForced(type);
    }

    /// <summary>Добавить очки Дао. Уровень пересчитывается автоматически (1 уровень = pointsPerLevel очков).</summary>
    public void AddPoints(DaoType type, int amount)
    {
        if (amount <= 0) return;
        if (!IsDaoUnlocked(type))
        {
            Debug.LogWarning("[DaoSystem] Путь " + type + " не разблокирован — очки не начислены.");
            return;
        }

        EnsureDictionaries();
        int maxLevel = GetMaxLevel(type);
        int cap = maxLevel * PointsPerLevel;
        int newPoints = Mathf.Min(cap, GetPoints(type) + amount);
        points[type] = newPoints;

        // Уровень считается от заработанных очков: трата на дерево его не снижает.
        ApplyLevelFromPoints(type, newLevel: Mathf.Clamp(
            startingLevel + GetPoints(type) / PointsPerLevel, 0, maxLevel));

        OnDaoPointsChanged?.Invoke(type, newPoints, PointsPerLevel);
    }

    /// <summary>
    /// Изучение узла дерева за очки Дао. Проверяет открытость Дао, требования
    /// уровня/реалма и предпосылки, списывает цену и сохраняет изученную технику.
    /// </summary>
    public bool TryUnlockTechnique(TechniqueData technique)
    {
        if (technique == null) return false;

        EnsureDictionaries();

        if (!IsDaoUnlocked(technique.DaoType)) return false;
        if (HasLearnedTechnique(technique)) return false;
        if (!MeetsTreeRequirements(technique)) return false;
        if (!ArePrerequisitesMet(technique)) return false;

        int cost = technique.UnlockCost;
        if (cost > GetFreePoints(technique.DaoType)) return false;

        if (cost > 0)
        {
            spentPoints[technique.DaoType] = GetSpentPoints(technique.DaoType) + cost;
            // Уровень не пересчитывается от свободных очков и не снижается.
            OnDaoPointsChanged?.Invoke(technique.DaoType, GetPoints(technique.DaoType), PointsPerLevel);
        }

        if (AddLearnedTechnique(technique)) return true;

        if (cost > 0)
        {
            spentPoints[technique.DaoType] = Mathf.Max(0, GetSpentPoints(technique.DaoType) - cost);
            OnDaoPointsChanged?.Invoke(technique.DaoType, GetPoints(technique.DaoType), PointsPerLevel);
        }
        return false;
    }

    /// <summary>Достигнуты ли требования узла по уровню Дао и индексу реалма.</summary>
    public bool MeetsTreeRequirements(TechniqueData technique)
    {
        if (technique == null) return false;

        if (GetLevel(technique.DaoType) < technique.RequiredDaoLevel) return false;
        int realmIndex = cultivation != null ? cultivation.CurrentRealmIndex : 0;
        return realmIndex >= technique.RequiredRealmIndex;
    }

    /// <summary>Все предпосылки узла уже изучены. Нет предпосылок — узел доступен.</summary>
    public bool ArePrerequisitesMet(TechniqueData technique)
    {
        if (technique == null) return false;
        return string.IsNullOrEmpty(FindMissingPrerequisiteId(technique));
    }

    /// <summary>
    /// ID недостающей предпосылки или пустая строка. Если явных предпосылок нет,
    /// для рангов 2–3 требуется хотя бы одна техника предыдущего яруса того же Дао.
    /// </summary>
    internal string FindMissingPrerequisiteId(TechniqueData technique)
    {
        if (technique == null) return string.Empty;

        string[] prerequisites = technique.PrerequisiteIds;
        if (prerequisites != null && prerequisites.Length > 0)
        {
            for (int i = 0; i < prerequisites.Length; i++)
            {
                string id = prerequisites[i];
                if (!string.IsNullOrEmpty(id) && !HasLearnedTechnique(id))
                    return id;
            }
            return string.Empty;
        }

        if (technique.Rank <= 1) return string.Empty;

        DaoPath path = GetDaoPath(technique.DaoType);
        if (path == null) return string.Empty;

        var techniques = path.Techniques;
        TechniqueData fallback = null;
        for (int i = 0; i < techniques.Count; i++)
        {
            TechniqueData candidate = techniques[i];
            if (candidate == null || candidate == technique) continue;
            if (candidate.Rank != technique.Rank - 1) continue;
            if (HasLearnedTechnique(candidate)) return string.Empty;
            if (fallback == null) fallback = candidate;
        }

        return fallback != null ? fallback.TechniqueId : string.Empty;
    }

    /// <summary>Свободных очков хватает на узел.</summary>
    public bool CanAfford(TechniqueData technique)
    {
        return technique != null && GetFreePoints(technique.DaoType) >= technique.UnlockCost;
    }

    /// <summary>Потраченные на узлы очки по всем Дао — для сохранения (порядок DaoTypeInfo.All).</summary>
    public int[] GetSpentPointsSnapshot()
    {
        EnsureDictionaries();
        var result = new int[DaoTypeInfo.All.Length];
        for (int i = 0; i < DaoTypeInfo.All.Length; i++)
            result[i] = GetSpentPoints(DaoTypeInfo.All[i]);
        return result;
    }

    /// <summary>Причина, по которой узел нельзя изучить. Пусто — можно.</summary>
    public string GetUnlockBlockReason(TechniqueData technique)
    {
        if (technique == null) return "Нет техники";
        if (!IsDaoUnlocked(technique.DaoType)) return "Дао " + DaoTypeInfo.GetDisplayName(technique.DaoType) + " не открыт";
        if (HasLearnedTechnique(technique)) return "Изучено";

        if (!MeetsTreeRequirements(technique))
        {
            if (GetLevel(technique.DaoType) < technique.RequiredDaoLevel)
                return "Нужен уровень Дао " + technique.RequiredDaoLevel + " (есть " + GetLevel(technique.DaoType) + ")";

            return "Нужен реалм " + (technique.RequiredRealmIndex + 1);
        }

        string missingId = FindMissingPrerequisiteId(technique);
        if (!string.IsNullOrEmpty(missingId))
        {
            TechniqueData required = GetTechniqueById(missingId);
            return "Нужно: " + (required != null ? required.DisplayName : missingId);
        }

        if (!CanAfford(technique))
            return "Нужно очков: " + technique.UnlockCost + " (есть " + GetFreePoints(technique.DaoType) + ")";

        return string.Empty;
    }

    /// <summary>Пересчёт уровня и события при изменении свободных очков.</summary>
    private void ApplyLevelFromPoints(DaoType type, int newLevel)
    {
        if (newLevel == GetLevel(type)) return;

        levels[type] = newLevel;
        OnDaoLevelChanged?.Invoke(type, newLevel);
    }

    /// <summary>Смена активного Дао. Возвращает false, если путь закрыт или игрок не у алтаря.</summary>
    public bool SetActiveDao(DaoType type)
    {
        if (!IsDaoUnlocked(type))
        {
            Debug.LogWarning("[DaoSystem] Путь " + type + " не разблокирован.");
            return false;
        }

        if (!canSwitchAnywhere && !nearAltar)
        {
            Debug.Log("[DaoSystem] Смена Дао доступна только у алтаря.");
            return false;
        }

        if (hasActiveDao && activeDaoType == type) return true;

        activeDaoType = type;
        hasActiveDao = true;
        OnActiveDaoChanged?.Invoke(type);
        return true;
    }

    /// <summary>Принудительная смена (bootstrap, загрузка сохранения, алтарь).</summary>
    public void SetActiveDaoForced(DaoType type)
    {
        if (!IsDaoUnlocked(type)) Unlock(type, true);

        activeDaoType = type;
        hasActiveDao = true;
        OnActiveDaoChanged?.Invoke(type);
    }

    public int GetUnlockedMask()
    {
        int mask = 0;
        for (int i = 0; i < DaoTypeInfo.All.Length; i++)
        {
            if (unlocked.Contains(DaoTypeInfo.All[i])) mask |= 1 << i;
        }
        return mask;
    }

    public int GetActiveIndex()
    {
        if (!hasActiveDao) return -1;
        return Array.IndexOf(DaoTypeInfo.All, activeDaoType);
    }

    /// <summary>Восстановление уровней/очков/разблокировки из сохранения.</summary>
    public void RestoreState(int[] levelsIn, int[] pointsIn, int unlockedMask, int activeIndex)
    {
        RestoreState(levelsIn, pointsIn, unlockedMask, activeIndex, null, null);
    }

    public void RestoreState(int[] levelsIn, int[] pointsIn, int unlockedMask, int activeIndex, string[] learnedIds)
    {
        RestoreState(levelsIn, pointsIn, unlockedMask, activeIndex, learnedIds, null);
    }

    public void RestoreState(int[] levelsIn, int[] pointsIn, int unlockedMask, int activeIndex,
        string[] learnedIds, int[] spentIn)
    {
        EnsureDictionaries();

        for (int i = 0; i < DaoTypeInfo.All.Length; i++)
        {
            DaoType type = DaoTypeInfo.All[i];
            bool isUnlocked = (unlockedMask & (1 << i)) != 0;

            if (isUnlocked)
            {
                unlocked.Add(type);
                int level = levelsIn != null && i < levelsIn.Length ? levelsIn[i] : startingLevel;
                int value = pointsIn != null && i < pointsIn.Length ? pointsIn[i] : 0;
                int spent = spentIn != null && i < spentIn.Length ? spentIn[i] : 0;
                int restoredLevel = Mathf.Clamp(level, 0, GetMaxLevel(type));
                points[type] = Mathf.Max(0, value);
                // Старый сейв без spentPoints: считаем, что очков на узлы не тратили.
                spentPoints[type] = Mathf.Clamp(spent, 0, points[type]);

                // Миграция старого бага: после траты очков уровень мог сохраниться заниженным.
                if (spent > 0)
                {
                    int earnedLevel = Mathf.Clamp(startingLevel + points[type] / PointsPerLevel, 0, GetMaxLevel(type));
                    if (earnedLevel > restoredLevel) restoredLevel = earnedLevel;
                }
                levels[type] = restoredLevel;
            }
            else
            {
                unlocked.Remove(type);
                levels[type] = 0;
                points[type] = 0;
                spentPoints[type] = 0;
            }
        }

        // Очень старый сейв без unlockedMask (0): все пути оказывались закрыты,
        // а активный путь оставался «висящим» и медитация не начисляла очки Дао.
        // Мигрируем такой сейв к стартовым путям, сохранив накопленные значения из массивов.
        if (unlockedMask == 0)
        {
            for (int i = 0; i < starterPaths.Count; i++)
            {
                DaoType starter = starterPaths[i];
                int index = (int)starter;
                int restoredPoints = pointsIn != null && index < pointsIn.Length
                    ? Mathf.Max(0, pointsIn[index])
                    : 0;
                int restoredLevel = levelsIn != null && index < levelsIn.Length && levelsIn[index] > 0
                    ? levelsIn[index]
                    : startingLevel;
                int restoredSpent = spentIn != null && index < spentIn.Length
                    ? Mathf.Clamp(spentIn[index], 0, restoredPoints)
                    : 0;

                unlocked.Add(starter);
                levels[starter] = Mathf.Clamp(restoredLevel, 0, GetMaxLevel(starter));
                points[starter] = restoredPoints;
                spentPoints[starter] = restoredSpent;
            }
        }

        learnedTechniques.Clear();
        if (learnedIds != null)
        {
            for (int i = 0; i < learnedIds.Length; i++)
            {
                string id = learnedIds[i];
                if (string.IsNullOrEmpty(id)) continue;
                TechniqueData technique = GetTechniqueById(id);
                if (technique != null)
                    learnedTechniques[id] = technique;
            }
        }

        if (activeIndex >= 0 && activeIndex < DaoTypeInfo.All.Length)
        {
            DaoType active = DaoTypeInfo.All[activeIndex];
            if (unlocked.Contains(active))
            {
                activeDaoType = active;
                hasActiveDao = true;
                OnActiveDaoChanged?.Invoke(active);
                return;
            }
        }

        // Сейв мог указывать активный путь, который теперь закрыт (или не иметь валидного
        // activeIndex): не оставляем активным закрытый путь, иначе медитация не даёт очки Дао.
        if (hasActiveDao && unlocked.Contains(activeDaoType)) return;

        hasActiveDao = false;
        for (int i = 0; i < DaoTypeInfo.All.Length; i++)
        {
            DaoType candidate = DaoTypeInfo.All[i];
            if (!unlocked.Contains(candidate)) continue;
            activeDaoType = candidate;
            hasActiveDao = true;
            OnActiveDaoChanged?.Invoke(candidate);
            return;
        }
    }

    /// <summary>Алтарь вызывает true на входе и false на выходе (Промт B).</summary>
    public void SetNearAltar(bool value)
    {
        nearAltar = value;
    }

    /// <summary>
    /// Техники всех открытых путей, доступные по уровню Дао и текущему реалму.
    /// Активный путь больше не ограничивает список: обе стартовые школы видны сразу.
    /// </summary>
    public List<TechniqueData> GetAvailableTechniques()
    {
        var result = new List<TechniqueData>();
        int realmIndex = cultivation != null ? cultivation.CurrentRealmIndex : 0;

        if (daoPaths != null)
        {
            for (int p = 0; p < daoPaths.Count; p++)
            {
                DaoPath path = daoPaths[p];
                if (path == null || !IsDaoUnlocked(path.DaoType)) continue;

                int level = GetLevel(path.DaoType);
                var techniques = path.Techniques;
                for (int i = 0; i < techniques.Count; i++)
                {
                    var technique = techniques[i];
                    if (technique == null || result.Contains(technique)) continue;
                    if (!IsTechniqueAvailable(technique, level, realmIndex)) continue;
                    result.Add(technique);
                }
            }
        }

        // Свиток мог открыть технику раньше уровня/реалма — она всё равно доступна.
        foreach (var learned in learnedTechniques.Values)
        {
            if (learned == null || !IsDaoUnlocked(learned.DaoType)) continue;
            if (!result.Contains(learned)) result.Add(learned);
        }
        return result;
    }

    public bool IsTechniqueAvailable(TechniqueData technique)
    {
        if (technique == null) return false;
        if (!IsDaoUnlocked(technique.DaoType)) return false;
        if (HasLearnedTechnique(technique)) return true;
        int realmIndex = cultivation != null ? cultivation.CurrentRealmIndex : 0;
        return IsTechniqueAvailable(technique, GetLevel(technique.DaoType), realmIndex);
    }

    public bool IsTechniqueAvailable(TechniqueData technique, int level, int realmIndex)
    {
        if (technique == null) return false;
        if (!IsDaoUnlocked(technique.DaoType)) return false;
        return technique.RequiredDaoLevel <= level && technique.RequiredRealmIndex <= realmIndex;
    }

    /// <summary>Все техники всех путей (для витрины TechniqueListUI).</summary>
    public List<TechniqueData> GetAllTechniques()
    {
        var result = new List<TechniqueData>();
        if (daoPaths == null) return result;

        for (int i = 0; i < daoPaths.Count; i++)
        {
            var path = daoPaths[i];
            if (path == null) continue;
            var techniques = path.Techniques;
            for (int j = 0; j < techniques.Count; j++)
            {
                if (techniques[j] != null && !result.Contains(techniques[j]))
                    result.Add(techniques[j]);
            }
        }

        foreach (var learned in learnedTechniques.Values)
        {
            if (learned != null && !result.Contains(learned)) result.Add(learned);
        }
        return result;
    }

    public List<TechniqueData> GetTechniquesForDao(DaoType type)
    {
        var result = new List<TechniqueData>();
        var path = GetDaoPath(type);
        if (path == null) return result;

        var techniques = path.Techniques;
        for (int i = 0; i < techniques.Count; i++)
        {
            if (techniques[i] != null) result.Add(techniques[i]);
        }

        foreach (var learned in learnedTechniques.Values)
        {
            if (learned != null && learned.DaoType == type && !result.Contains(learned)) result.Add(learned);
        }
        return result;
    }
}
