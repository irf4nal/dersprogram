using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Services;

public class SchoolProfileInfo
{
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string SchoolName { get; set; } = string.Empty;
    public string AcademicYear { get; set; } = string.Empty;
    public int TeacherCount { get; set; }
    public int ClassCount { get; set; }
    public int AssignmentCount { get; set; }
    public DateTime LastModified { get; set; }
    public bool IsActive { get; set; }

    public string DisplayName => $"{SchoolName} ({FileName})";
    public string SummaryText => $"({TeacherCount} Öğrt, {ClassCount} Sınıf, {AssignmentCount} Ders)";
}

public static class ProfileManager
{
    private const string ActiveProfileSettingKey = "ActiveProfile";

    public static string GetActiveProfileFileName()
    {
        string docsDir = FileManager.GetDefaultDocumentsDirectory();
        string settingsPath = FileManager.GetSettingsFilePath();

        // 1. appsettings.json dosyasından kayıtlı aktif profili oku
        if (File.Exists(settingsPath))
        {
            try
            {
                string json = File.ReadAllText(settingsPath);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty(ActiveProfileSettingKey, out var prop))
                {
                    string? savedName = prop.GetString();
                    if (!string.IsNullOrWhiteSpace(savedName))
                    {
                        if (File.Exists(Path.Combine(docsDir, savedName)))
                        {
                            return savedName;
                        }
                        string desktopPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), savedName);
                        if (File.Exists(desktopPath))
                        {
                            return savedName;
                        }
                    }
                }
            }
            catch { }
        }

        // 2. Mevcut json dosyalarından ilkini bul (Yanikagil_Ortaokulu.json öncelikli)
        if (Directory.Exists(docsDir))
        {
            var jsonFiles = Directory.GetFiles(docsDir, "*.json")
                .Where(f => !Path.GetFileName(f).Equals("appsettings.json", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName)
                .Where(f => !string.IsNullOrEmpty(f))
                .Cast<string>()
                .ToList();

            if (jsonFiles.Contains("Yanikagil_Ortaokulu.json", StringComparer.OrdinalIgnoreCase))
            {
                return "Yanikagil_Ortaokulu.json";
            }

            if (jsonFiles.Count > 0)
            {
                return jsonFiles[0];
            }
        }

        return "Yanikagil_Ortaokulu.json";
    }

    public static string GetActiveProfileFilePath()
    {
        string docsDir = FileManager.GetDefaultDocumentsDirectory();
        return Path.Combine(docsDir, GetActiveProfileFileName());
    }

    public static void SetActiveProfile(string fileName)
    {
        try
        {
            string settingsPath = FileManager.GetSettingsFilePath();
            JsonObject root;

            if (File.Exists(settingsPath))
            {
                string json = File.ReadAllText(settingsPath);
                root = JsonNode.Parse(json)?.AsObject() ?? new JsonObject();
            }
            else
            {
                root = new JsonObject();
            }

            root[ActiveProfileSettingKey] = Path.GetFileName(fileName);

            string? dir = Path.GetDirectoryName(settingsPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(settingsPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static List<SchoolProfileInfo> GetProfiles()
    {
        string docsDir = FileManager.GetDefaultDocumentsDirectory();
        var profiles = new List<SchoolProfileInfo>();
        string activeFileName = GetActiveProfileFileName();

        if (!Directory.Exists(docsDir))
        {
            Directory.CreateDirectory(docsDir);
        }

        var files = Directory.GetFiles(docsDir, "*.json")
            .Where(f => !Path.GetFileName(f).Equals("appsettings.json", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var file in files)
        {
            try
            {
                var fi = new FileInfo(file);
                string fName = fi.Name;
                bool isActive = string.Equals(fName, activeFileName, StringComparison.OrdinalIgnoreCase);

                var profile = new SchoolProfileInfo
                {
                    FileName = fName,
                    FilePath = file,
                    LastModified = fi.LastWriteTime,
                    IsActive = isActive,
                    SchoolName = Path.GetFileNameWithoutExtension(fName).Replace('_', ' ')
                };

                // JSON'dan okul adı ve sayıları çek
                try
                {
                    string content = File.ReadAllText(file);
                    using var doc = JsonDocument.Parse(content);
                    var root = doc.RootElement;

                    if (root.TryGetProperty("SchoolName", out var snProp) && !string.IsNullOrWhiteSpace(snProp.GetString()))
                    {
                        profile.SchoolName = snProp.GetString()!;
                    }
                    else if (root.TryGetProperty("SchoolInfo", out var sInfoProp) && sInfoProp.TryGetProperty("Name", out var siName) && !string.IsNullOrWhiteSpace(siName.GetString()))
                    {
                        profile.SchoolName = siName.GetString()!;
                    }

                    if (root.TryGetProperty("AcademicYear", out var ayProp))
                    {
                        profile.AcademicYear = ayProp.GetString() ?? "";
                    }

                    if (root.TryGetProperty("Teachers", out var tProp) && tProp.ValueKind == JsonValueKind.Array)
                    {
                        profile.TeacherCount = tProp.GetArrayLength();
                    }

                    if (root.TryGetProperty("Classes", out var cProp) && cProp.ValueKind == JsonValueKind.Array)
                    {
                        profile.ClassCount = cProp.GetArrayLength();
                    }

                    if (root.TryGetProperty("Assignments", out var aProp) && aProp.ValueKind == JsonValueKind.Array)
                    {
                        profile.AssignmentCount = aProp.GetArrayLength();
                    }
                }
                catch { }

                profiles.Add(profile);
            }
            catch { }
        }

        return profiles.OrderByDescending(p => p.IsActive).ThenBy(p => p.SchoolName).ToList();
    }

    public static string CreateSafeFileName(string schoolName)
    {
        char[] invalidChars = Path.GetInvalidFileNameChars();
        string safe = string.Join("_", schoolName.Split(invalidChars, StringSplitOptions.RemoveEmptyEntries)).Trim();
        safe = safe.Replace(' ', '_');
        if (string.IsNullOrWhiteSpace(safe)) safe = "Okul_Ders_Programi";

        string docsDir = FileManager.GetDefaultDocumentsDirectory();
        string candidate = $"{safe}.json";
        int counter = 2;
        while (File.Exists(Path.Combine(docsDir, candidate)))
        {
            candidate = $"{safe}_{counter}.json";
            counter++;
        }
        return candidate;
    }

    public static TimetableData CreateNewProfile(string schoolName, bool copyTeachersAndRooms, TimetableData? currentData, out string createdFilePath)
    {
        string docsDir = FileManager.GetDefaultDocumentsDirectory();
        string fileName = CreateSafeFileName(schoolName);
        createdFilePath = Path.Combine(docsDir, fileName);

        TimetableData newData;
        if (copyTeachersAndRooms && currentData != null)
        {
            newData = new TimetableData
            {
                SchoolName = schoolName,
                AcademicYear = currentData.AcademicYear,
                SchoolInfo = new SchoolInfo
                {
                    Name = schoolName,
                    AcademicYear = currentData.SchoolInfo?.AcademicYear ?? currentData.AcademicYear,
                    Term = currentData.SchoolInfo?.Term ?? "1. Dönem",
                    PrincipalName = currentData.SchoolInfo?.PrincipalName ?? "",
                    VicePrincipalName = currentData.SchoolInfo?.VicePrincipalName ?? "",
                    District = currentData.SchoolInfo?.District ?? "",
                    City = currentData.SchoolInfo?.City ?? "",
                    SchoolType = currentData.SchoolInfo?.SchoolType ?? "Ortaokul",
                    InstitutionCode = ""
                },
                Teachers = currentData.Teachers.Select(t => new Teacher
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = t.Name,
                    ShortCode = t.ShortCode,
                    ColorHex = t.ColorHex,
                    Branch = t.Branch,
                    MaxHoursPerDay = t.MaxHoursPerDay,
                    PreferredFreeDayName = t.PreferredFreeDayName
                }).ToList(),
                Subjects = currentData.Subjects.Select(s => new Subject
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = s.Name,
                    ShortCode = s.ShortCode,
                    ColorHex = s.ColorHex
                }).ToList(),
                Classrooms = currentData.Classrooms.Select(r => new Classroom
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = r.Name,
                    ShortCode = r.ShortCode,
                    ColorHex = r.ColorHex
                }).ToList(),
                Constraints = currentData.Constraints ?? new TimetableConstraints()
            };
        }
        else
        {
            // Sıfırdan temiz okul profili
            newData = new TimetableData
            {
                SchoolName = schoolName,
                AcademicYear = currentData?.AcademicYear ?? "2024-2025",
                SchoolInfo = new SchoolInfo
                {
                    Name = schoolName,
                    AcademicYear = currentData?.SchoolInfo?.AcademicYear ?? "2024-2025",
                    Term = currentData?.SchoolInfo?.Term ?? "1. Dönem"
                }
            };
            // Standart derslikler
            newData.Classrooms.Add(new Classroom { Name = "Fen Laboratuvarı", ShortCode = "LAB", ColorHex = "#0284c7" });
            newData.Classrooms.Add(new Classroom { Name = "Bilişim Sınıfı", ShortCode = "BİL", ColorHex = "#7c3aed" });
            newData.Classrooms.Add(new Classroom { Name = "Spor Salonu", ShortCode = "SPOR", ColorHex = "#16a34a" });
            newData.Classrooms.Add(new Classroom { Name = "Görsel Sanatlar Atölyesi", ShortCode = "GÖR", ColorHex = "#ea580c" });
            newData.Classrooms.Add(new Classroom { Name = "Müzik Odası", ShortCode = "MÜZ", ColorHex = "#db2777" });
        }

        FileManager.SaveProject(createdFilePath, newData);
        SetActiveProfile(fileName);
        return newData;
    }

    public static bool DeleteProfile(string fileName)
    {
        try
        {
            string docsDir = FileManager.GetDefaultDocumentsDirectory();
            string filePath = Path.Combine(docsDir, fileName);

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            string currentActive = GetActiveProfileFileName();
            if (string.Equals(fileName, currentActive, StringComparison.OrdinalIgnoreCase))
            {
                var remaining = Directory.GetFiles(docsDir, "*.json")
                    .Where(f => !Path.GetFileName(f).Equals("appsettings.json", StringComparison.OrdinalIgnoreCase))
                    .Select(Path.GetFileName)
                    .Where(f => !string.IsNullOrEmpty(f))
                    .Cast<string>()
                    .ToList();

                if (remaining.Count > 0)
                {
                    SetActiveProfile(remaining[0]);
                }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }
}
