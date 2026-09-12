using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Services;

public static class FileManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Yönetici uygulaması entegrasyonu için özel proje/dağıtım klasörü sağlayıcısı (örn: Okul_Arsiv\{AktifYil}\Ders_Dagitimi).
    /// </summary>
    public static Func<string>? CustomDocumentsDirectoryProvider { get; set; }

    /// <summary>
    /// Aktif ders dağıtım klasör yolunu döner.
    /// Özel sağlayıcı atanmışsa onu kullanır, aksi halde C:\Users\<Kullanıcı>\Documents\DagitPro klasörünü kullanır.
    /// Klasör yoksa otomatik olarak oluşturur.
    /// </summary>
    public static string GetDefaultDocumentsDirectory()
    {
        if (CustomDocumentsDirectoryProvider != null)
        {
            try
            {
                string customDir = CustomDocumentsDirectoryProvider.Invoke();
                if (!string.IsNullOrWhiteSpace(customDir))
                {
                    if (!Directory.Exists(customDir))
                    {
                        Directory.CreateDirectory(customDir);
                    }
                    return customDir;
                }
            }
            catch { }
        }

        string myDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string folder = Path.Combine(myDocs, "DagitPro");
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }
        return folder;
    }

    /// <summary>
    /// Okul adına veya varsayılan ada göre Belgelerim\DagitPro altındaki dosya yolunu döner.
    /// </summary>
    public static string GetDefaultProjectFilePath(string? schoolName = null)
    {
        string folder = GetDefaultDocumentsDirectory();
        string safeName;

        if (!string.IsNullOrWhiteSpace(schoolName))
        {
            char[] invalidChars = Path.GetInvalidFileNameChars();
            safeName = string.Join("_", schoolName.Split(invalidChars, StringSplitOptions.RemoveEmptyEntries)).Trim();
            if (string.IsNullOrWhiteSpace(safeName)) safeName = "Okul_Ders_Programi";
        }
        else
        {
            safeName = "Yanikagil_Ortaokulu";
        }

        return Path.Combine(folder, $"{safeName}.json");
    }

    /// <summary>
    /// Belgelerim\DagitPro altındaki appsettings.json yolunu döner.
    /// </summary>
    public static string GetSettingsFilePath()
    {
        return Path.Combine(GetDefaultDocumentsDirectory(), "appsettings.json");
    }

    /// <summary>
    /// Belgelerim\DagitPro klasörünü Windows Dosya Gezgini'nde açar.
    /// </summary>
    public static void OpenDocumentsDirectoryInExplorer()
    {
        try
        {
            string folder = GetDefaultDocumentsDirectory();
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
        catch { }
    }

    public static void SaveProject(string filePath, TimetableData? data)
    {
        if (data == null) return;
        AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(data);
        string dir = Path.GetDirectoryName(filePath) ?? "";
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        string json = JsonSerializer.Serialize(data, JsonOptions);
        File.WriteAllText(filePath, json);
    }

    public static TimetableData? LoadProject(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        string json = File.ReadAllText(filePath);
        var data = JsonSerializer.Deserialize<TimetableData>(json, JsonOptions);
        if (data != null)
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(data);
        }
        return data;
    }
}
