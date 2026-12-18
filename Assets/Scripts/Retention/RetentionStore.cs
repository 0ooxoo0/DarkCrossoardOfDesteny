using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Хранение состояния удержания: retention_save.json с атомарной записью
/// (.tmp → File.Replace/.bak) и чтением резервной копии при повреждении.
/// </summary>
public static class RetentionStore
{
    public const string FileName = "retention_save.json";

    public static string DefaultPath => Path.Combine(Application.persistentDataPath, FileName);

    public static bool Save(RetentionSaveData data, string path = null)
    {
        if (data == null) return false;
        if (string.IsNullOrEmpty(path)) path = DefaultPath;

        data.version = RetentionSaveData.CurrentVersion;
        string json = JsonUtility.ToJson(data, true);
        return InventorySaveStorage.Write(path, json);
    }

    public static bool Load(string path, out RetentionSaveData data, out bool fromBackup)
    {
        data = null;
        fromBackup = false;
        if (string.IsNullOrEmpty(path)) path = DefaultPath;

        if (TryReadData(path, out data)) return true;

        if (File.Exists(path))
        {
            Debug.LogWarning("[Retention] Основной файл сохранения повреждён: " + path);
            InventorySaveStorage.QuarantineCorrupt(path);
        }

        string backup = path + InventorySaveStorage.BackupSuffix;
        if (TryReadData(backup, out data))
        {
            fromBackup = true;
            Debug.LogWarning("[Retention] Загружена резервная копия: " + backup);
            try { File.Copy(backup, path, true); }
            catch (Exception exception)
            {
                Debug.LogWarning("[Retention] Не удалось восстановить основной файл: " + exception.Message);
            }
            return true;
        }

        data = null;
        return false;
    }

    public static bool TryReadData(string path, out RetentionSaveData data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) return false;

            RetentionSaveData parsed = JsonUtility.FromJson<RetentionSaveData>(json);
            if (parsed == null) return false;

            data = parsed;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Загружает состояние или создаёт новое (с безопасными дефолтами).</summary>
    public static RetentionState LoadOrCreate(RetentionConfig config, string todayKey, string path = null)
    {
        RetentionConfig resolvedConfig = config != null ? config : RetentionConfig.CreateDefault();

        if (string.IsNullOrEmpty(path)) path = DefaultPath;
        RetentionSaveData data;
        bool fromBackup;
        if (Load(path, out data, out fromBackup))
        {
            if (data.seed <= 0) data.seed = resolvedConfig.DefaultSeed;
            var loaded = new RetentionState(resolvedConfig, data);
            loaded.Refresh(todayKey);
            return loaded;
        }

        return RetentionState.CreateNew(resolvedConfig, resolvedConfig.DefaultSeed, todayKey);
    }

    public static bool DeleteSave(string path = null)
    {
        if (string.IsNullOrEmpty(path)) path = DefaultPath;

        bool removed = false;
        try
        {
            if (File.Exists(path)) { File.Delete(path); removed = true; }
            string backup = path + InventorySaveStorage.BackupSuffix;
            if (File.Exists(backup)) { File.Delete(backup); removed = true; }
            string corrupt = path + InventorySaveStorage.CorruptSuffix;
            if (File.Exists(corrupt)) File.Delete(corrupt);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[Retention] Не удалось удалить сохранение: " + exception.Message);
        }
        return removed;
    }
}
