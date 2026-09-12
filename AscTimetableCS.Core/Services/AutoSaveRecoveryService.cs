using System;
using System.IO;
using System.Text.Json;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

public static class AutoSaveRecoveryService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string GetAutoSaveDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string folder = Path.Combine(localAppData, "DagitPro", "AutoSave");
        Directory.CreateDirectory(folder);
        return folder;
    }

    public static string GetAutoSaveFilePath()
    {
        return Path.Combine(GetAutoSaveDirectory(), "autosave_recovery.json");
    }

    public static bool SaveAutoSave(TimetableData data)
    {
        if (data == null) return false;

        try
        {
            string filePath = GetAutoSaveFilePath();
            string tempPath = filePath + ".tmp";

            string json = JsonSerializer.Serialize(data, JsonOptions);
            File.WriteAllText(tempPath, json);

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
            File.Move(tempPath, filePath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool HasRecoverableData(DateTime? referenceFileTime = null)
    {
        try
        {
            string filePath = GetAutoSaveFilePath();
            if (!File.Exists(filePath)) return false;

            var fi = new FileInfo(filePath);
            if (fi.Length < 100) return false;

            if (referenceFileTime.HasValue)
            {
                // Eğer autosave dosyası referans dosyasından en az 10 saniye daha yeniyse
                return fi.LastWriteTime > referenceFileTime.Value.AddSeconds(10);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static DateTime? GetAutoSaveTimestamp()
    {
        try
        {
            string filePath = GetAutoSaveFilePath();
            if (File.Exists(filePath))
            {
                return File.GetLastWriteTime(filePath);
            }
        }
        catch { }
        return null;
    }

    public static TimetableData? LoadAutoSave()
    {
        try
        {
            string filePath = GetAutoSaveFilePath();
            if (!File.Exists(filePath)) return null;

            string json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<TimetableData>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static bool ClearAutoSave()
    {
        try
        {
            string filePath = GetAutoSaveFilePath();
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
