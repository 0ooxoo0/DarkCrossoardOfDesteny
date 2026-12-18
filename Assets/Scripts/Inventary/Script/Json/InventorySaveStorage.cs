using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Чистый слой хранения инвентаря: атомарная запись (.tmp → File.Replace с .bak)
/// и чтение с резервной копией. Не зависит от сцены и MonoBehaviour, поэтому
/// покрывается EditMode-тестами напрямую.
/// </summary>
public static class InventorySaveStorage
{
    public const string BackupSuffix = ".bak";
    public const string TempSuffix = ".tmp";
    public const string CorruptSuffix = ".corrupt";

    /// <summary>Атомарно пишет JSON: временный файл, затем замена основного с резервной копией.</summary>
    public static bool Write(string path, string json)
    {
        if (string.IsNullOrWhiteSpace(path) || json == null) return false;

        try
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string temp = path + TempSuffix;
            string backup = path + BackupSuffix;
            File.WriteAllText(temp, json);

            if (File.Exists(path))
            {
                try
                {
                    File.Replace(temp, path, backup);
                }
                catch (Exception)
                {
                    // На некоторых ФС File.Replace недоступен — сохраняем копию вручную.
                    try { File.Copy(path, backup, true); }
                    catch (Exception) { }
                    File.Copy(temp, path, true);
                    File.Delete(temp);
                }
            }
            else
            {
                File.Move(temp, path);
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("[InventorySave] Не удалось записать сохранение: " + exception);
            return false;
        }
    }

    /// <summary>
    /// Читает сохранение: сначала основной файл, при повреждении — .bak.
    /// Повреждённый основной файл не затирает резервную копию: он откладывается
    /// в .corrupt, а основной восстанавливается из .bak.
    /// </summary>
    public static bool Load(string path, out InventorySaveData data, out bool fromBackup)
    {
        data = null;
        fromBackup = false;
        if (string.IsNullOrWhiteSpace(path)) return false;

        if (TryReadData(path, out data)) return true;

        if (File.Exists(path))
        {
            Debug.LogWarning("[InventorySave] Основной файл сохранения повреждён: " + path);
            QuarantineCorrupt(path);
        }

        string backup = path + BackupSuffix;
        if (TryReadData(backup, out data))
        {
            fromBackup = true;
            Debug.LogWarning("[InventorySave] Загружена резервная копия: " + backup);

            // Восстанавливаем основной файл из бэкапа, сам .bak не трогаем.
            try { File.Copy(backup, path, true); }
            catch (Exception exception)
            {
                Debug.LogWarning("[InventorySave] Не удалось восстановить основной файл из копии: " + exception.Message);
            }
            return true;
        }

        data = null;
        return false;
    }

    /// <summary>Читает и разбирает один файл; false при отсутствии, пустом или битом JSON.</summary>
    public static bool TryReadData(string path, out InventorySaveData data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) return false;

            InventorySaveData parsed = JsonUtility.FromJson<InventorySaveData>(json);
            if (parsed == null) return false;

            data = parsed;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Откладывает повреждённый основной файл, чтобы не потерять его для диагностики.</summary>
    public static void QuarantineCorrupt(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

        try
        {
            string corrupt = path + CorruptSuffix;
            File.Copy(path, corrupt, true);
            File.Delete(path);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[InventorySave] Не удалось отложить повреждённый файл: " + exception.Message);
        }
    }

    public static string Serialize(InventorySaveData data)
    {
        return data != null ? JsonUtility.ToJson(data, true) : null;
    }

    public static bool Save(string path, InventorySaveData data)
    {
        if (data == null) return false;
        return Write(path, Serialize(data));
    }
}
