using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

public class ExcelImportResult
{
    public bool Success { get; set; }
    public int TeachersImported { get; set; }
    public int ClassesImported { get; set; }
    public int SubjectsImported { get; set; }
    public int LessonsImported { get; set; }
    public List<string> Warnings { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public string SummaryMessage { get; set; } = string.Empty;
}

public static class ExcelImportService
{
    private static readonly string[] PastelColors =
    [
        "#3B82F6", "#10B981", "#F59E0B", "#EF4444", "#8B5CF6",
        "#EC4899", "#14B8A6", "#F97316", "#06B6D4", "#6366F1",
        "#84CC16", "#D946EF", "#0EA5E9", "#A855F7", "#22C55E"
    ];

    /// <summary>
    /// Kullanıcının doldurması için profesyonelce biçimlendirilmiş bir Excel şablonu üretir.
    /// </summary>
    public static void GenerateTemplate(string filePath)
    {
        using var workbook = new XLWorkbook();

        // 1. Sayfa: Öğretmenler
        var wsTeachers = workbook.Worksheets.Add("Öğretmenler");
        wsTeachers.Cell(1, 1).Value = "Öğretmen Adı Soyadı";
        wsTeachers.Cell(1, 2).Value = "Branş";
        wsTeachers.Cell(1, 3).Value = "Günlük Max Saat (Opsiyonel)";
        wsTeachers.Cell(1, 4).Value = "Kısa Kod (Opsiyonel)";

        wsTeachers.Cell(2, 1).Value = "Ahmet Yılmaz";
        wsTeachers.Cell(2, 2).Value = "Matematik";
        wsTeachers.Cell(2, 3).Value = 7;
        wsTeachers.Cell(2, 4).Value = "AY";

        wsTeachers.Cell(3, 1).Value = "Fatma Demir";
        wsTeachers.Cell(3, 2).Value = "Türkçe";
        wsTeachers.Cell(3, 3).Value = 7;
        wsTeachers.Cell(3, 4).Value = "FD";

        wsTeachers.Cell(4, 1).Value = "Mehmet Kaya";
        wsTeachers.Cell(4, 2).Value = "Fen Bilimleri";
        wsTeachers.Cell(4, 3).Value = 6;
        wsTeachers.Cell(4, 4).Value = "MK";

        wsTeachers.Cell(5, 1).Value = "Ayşe Çelik";
        wsTeachers.Cell(5, 2).Value = "İngilizce";
        wsTeachers.Cell(5, 3).Value = 7;
        wsTeachers.Cell(5, 4).Value = "AÇ";

        wsTeachers.Cell(6, 1).Value = "Mustafa Şahin";
        wsTeachers.Cell(6, 2).Value = "Beden Eğitimi";
        wsTeachers.Cell(6, 3).Value = 7;
        wsTeachers.Cell(6, 4).Value = "MŞ";

        FormatHeader(wsTeachers.Range(1, 1, 1, 4));
        wsTeachers.Columns().AdjustToContents();

        // 2. Sayfa: Sınıflar
        var wsClasses = workbook.Worksheets.Add("Sınıflar");
        wsClasses.Cell(1, 1).Value = "Sınıf Adı";
        wsClasses.Cell(1, 2).Value = "Kademe (1-12)";
        wsClasses.Cell(1, 3).Value = "Günlük Ders Saati (Örn: 6 veya 7)";
        wsClasses.Cell(1, 4).Value = "Kısa Kod (Opsiyonel)";

        wsClasses.Cell(2, 1).Value = "5-A";
        wsClasses.Cell(2, 2).Value = 5;
        wsClasses.Cell(2, 3).Value = 7;
        wsClasses.Cell(2, 4).Value = "5A";

        wsClasses.Cell(3, 1).Value = "5-B";
        wsClasses.Cell(3, 2).Value = 5;
        wsClasses.Cell(3, 3).Value = 7;
        wsClasses.Cell(3, 4).Value = "5B";

        wsClasses.Cell(4, 1).Value = "6-A";
        wsClasses.Cell(4, 2).Value = 6;
        wsClasses.Cell(4, 3).Value = 7;
        wsClasses.Cell(4, 4).Value = "6A";

        wsClasses.Cell(5, 1).Value = "1-A";
        wsClasses.Cell(5, 2).Value = 1;
        wsClasses.Cell(5, 3).Value = 6;
        wsClasses.Cell(5, 4).Value = "1A";

        FormatHeader(wsClasses.Range(1, 1, 1, 4));
        wsClasses.Columns().AdjustToContents();

        // 3. Sayfa: Dersler
        var wsSubjects = workbook.Worksheets.Add("Dersler");
        wsSubjects.Cell(1, 1).Value = "Ders Adı";
        wsSubjects.Cell(1, 2).Value = "Kısa Kod";
        wsSubjects.Cell(1, 3).Value = "Zorluk (1:Hafif - 5:Ağır)";
        wsSubjects.Cell(1, 4).Value = "Renk Kodu (Opsiyonel Hex)";

        wsSubjects.Cell(2, 1).Value = "Matematik";
        wsSubjects.Cell(2, 2).Value = "MAT";
        wsSubjects.Cell(2, 3).Value = 5;
        wsSubjects.Cell(2, 4).Value = "#3B82F6";

        wsSubjects.Cell(3, 1).Value = "Türkçe";
        wsSubjects.Cell(3, 2).Value = "TÜR";
        wsSubjects.Cell(3, 3).Value = 4;
        wsSubjects.Cell(3, 4).Value = "#F97316";

        wsSubjects.Cell(4, 1).Value = "Fen Bilimleri";
        wsSubjects.Cell(4, 2).Value = "FEN";
        wsSubjects.Cell(4, 3).Value = 4;
        wsSubjects.Cell(4, 4).Value = "#10B981";

        wsSubjects.Cell(5, 1).Value = "İngilizce";
        wsSubjects.Cell(5, 2).Value = "İNG";
        wsSubjects.Cell(5, 3).Value = 3;
        wsSubjects.Cell(5, 4).Value = "#8B5CF6";

        wsSubjects.Cell(6, 1).Value = "Beden Eğitimi";
        wsSubjects.Cell(6, 2).Value = "BED";
        wsSubjects.Cell(6, 3).Value = 1;
        wsSubjects.Cell(6, 4).Value = "#EF4444";

        wsSubjects.Cell(7, 1).Value = "Rehberlik";
        wsSubjects.Cell(7, 2).Value = "REH";
        wsSubjects.Cell(7, 3).Value = 1;
        wsSubjects.Cell(7, 4).Value = "#EC4899";

        FormatHeader(wsSubjects.Range(1, 1, 1, 4));
        wsSubjects.Columns().AdjustToContents();

        // 4. Sayfa: Ders Dağıtımı (Atamalar)
        var wsLessons = workbook.Worksheets.Add("Ders Dağıtımı");
        wsLessons.Cell(1, 1).Value = "Sınıf Adı";
        wsLessons.Cell(1, 2).Value = "Ders Adı";
        wsLessons.Cell(1, 3).Value = "Öğretmen Adı";
        wsLessons.Cell(1, 4).Value = "Toplam Saat";
        wsLessons.Cell(1, 5).Value = "Dağılım (Örn: 2+2+1)";

        wsLessons.Cell(2, 1).Value = "5-A";
        wsLessons.Cell(2, 2).Value = "Matematik";
        wsLessons.Cell(2, 3).Value = "Ahmet Yılmaz";
        wsLessons.Cell(2, 4).Value = 5;
        wsLessons.Cell(2, 5).Value = "2+2+1";

        wsLessons.Cell(3, 1).Value = "5-A";
        wsLessons.Cell(3, 2).Value = "Türkçe";
        wsLessons.Cell(3, 3).Value = "Fatma Demir";
        wsLessons.Cell(3, 4).Value = 6;
        wsLessons.Cell(3, 5).Value = "2+2+2";

        wsLessons.Cell(4, 1).Value = "5-A";
        wsLessons.Cell(4, 2).Value = "Fen Bilimleri";
        wsLessons.Cell(4, 3).Value = "Mehmet Kaya";
        wsLessons.Cell(4, 4).Value = 4;
        wsLessons.Cell(4, 5).Value = "2+2";

        wsLessons.Cell(5, 1).Value = "5-A";
        wsLessons.Cell(5, 2).Value = "İngilizce";
        wsLessons.Cell(5, 3).Value = "Ayşe Çelik";
        wsLessons.Cell(5, 4).Value = 3;
        wsLessons.Cell(5, 5).Value = "2+1";

        wsLessons.Cell(6, 1).Value = "5-A";
        wsLessons.Cell(6, 2).Value = "Beden Eğitimi";
        wsLessons.Cell(6, 3).Value = "Mustafa Şahin";
        wsLessons.Cell(6, 4).Value = 2;
        wsLessons.Cell(6, 5).Value = "2";

        wsLessons.Cell(7, 1).Value = "5-A";
        wsLessons.Cell(7, 2).Value = "Rehberlik";
        wsLessons.Cell(7, 3).Value = "Ahmet Yılmaz";
        wsLessons.Cell(7, 4).Value = 1;
        wsLessons.Cell(7, 5).Value = "1";

        FormatHeader(wsLessons.Range(1, 1, 1, 5));
        wsLessons.Columns().AdjustToContents();

        workbook.SaveAs(filePath);
    }

    private static void FormatHeader(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 58, 138); // #1E3A8A Navy
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
    }

    /// <summary>
    /// Excel dosyasındaki öğretmen, sınıf, ders ve atamaları hedef veri modeline aktarır.
    /// </summary>
    public static ExcelImportResult ImportFromExcel(string filePath, TimetableData targetData, bool appendMode = false)
    {
        var result = new ExcelImportResult();

        if (!File.Exists(filePath))
        {
            result.Success = false;
            result.Errors.Add($"Dosya bulunamadı: {filePath}");
            return result;
        }

        try
        {
            using var workbook = new XLWorkbook(filePath);

            if (!appendMode)
            {
                targetData.Teachers.Clear();
                targetData.Classes.Clear();
                targetData.Subjects.Clear();
                targetData.Assignments.Clear();
                targetData.Solution.Clear();
            }

            int colorIndex = 0;

            // 1. ÖĞRETMENLER SAYFASI
            var wsTeachers = FindWorksheet(workbook, "Öğretmenler", "Ogretmenler", "Teachers", "Öğretmen", "Ogretmen");
            if (wsTeachers != null)
            {
                int row = 2;
                while (!wsTeachers.Cell(row, 1).IsEmpty())
                {
                    string name = wsTeachers.Cell(row, 1).GetString().Trim();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        var existing = targetData.Teachers.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                        if (existing == null)
                        {
                            string branch = wsTeachers.Cell(row, 2).GetString().Trim();
                            int maxDaily = 7;
                            if (int.TryParse(wsTeachers.Cell(row, 3).GetString().Trim(), out int parsedDaily) && parsedDaily > 0)
                                maxDaily = parsedDaily;

                            string shortCode = wsTeachers.Cell(row, 4).GetString().Trim();
                            if (string.IsNullOrWhiteSpace(shortCode))
                            {
                                var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                                shortCode = string.Concat(parts.Select(p => p[0])).ToUpperInvariant();
                            }

                            string color = PastelColors[colorIndex % PastelColors.Length];
                            colorIndex++;

                            targetData.Teachers.Add(new Teacher
                            {
                                Name = name,
                                Branch = branch,
                                MaxHoursPerDay = maxDaily,
                                ShortCode = shortCode,
                                ColorHex = color
                            });
                            result.TeachersImported++;
                        }
                    }
                    row++;
                }
            }

            // 2. SINIFLAR SAYFASI
            var wsClasses = FindWorksheet(workbook, "Sınıflar", "Siniflar", "Classes", "Sınıf", "Sinif");
            if (wsClasses != null)
            {
                int row = 2;
                while (!wsClasses.Cell(row, 1).IsEmpty())
                {
                    string className = wsClasses.Cell(row, 1).GetString().Trim();
                    if (!string.IsNullOrWhiteSpace(className))
                    {
                        var existing = targetData.Classes.FirstOrDefault(c => c.Name.Equals(className, StringComparison.OrdinalIgnoreCase));
                        if (existing == null)
                        {
                            int grade = 5;
                            if (int.TryParse(wsClasses.Cell(row, 2).GetString().Trim(), out int parsedGrade))
                                grade = parsedGrade;

                            int maxDaily = 7;
                            if (int.TryParse(wsClasses.Cell(row, 3).GetString().Trim(), out int parsedDaily) && parsedDaily > 0)
                                maxDaily = parsedDaily;

                            string shortCode = wsClasses.Cell(row, 4).GetString().Trim();
                            if (string.IsNullOrWhiteSpace(shortCode))
                                shortCode = className.Replace("-", "").Replace("/", "");

                            string color = PastelColors[colorIndex % PastelColors.Length];
                            colorIndex++;

                            targetData.Classes.Add(new SchoolClass
                            {
                                Name = className,
                                GradeLevel = grade,
                                MaxHoursPerDay = maxDaily,
                                ShortCode = shortCode,
                                ColorHex = color
                            });
                            result.ClassesImported++;
                        }
                    }
                    row++;
                }
            }

            // 3. DERSLER SAYFASI
            var wsSubjects = FindWorksheet(workbook, "Dersler", "Subjects", "Ders", "Subject");
            if (wsSubjects != null)
            {
                int row = 2;
                while (!wsSubjects.Cell(row, 1).IsEmpty())
                {
                    string subjectName = wsSubjects.Cell(row, 1).GetString().Trim();
                    if (!string.IsNullOrWhiteSpace(subjectName))
                    {
                        var existing = targetData.Subjects.FirstOrDefault(s => s.Name.Equals(subjectName, StringComparison.OrdinalIgnoreCase));
                        if (existing == null)
                        {
                            string shortCode = wsSubjects.Cell(row, 2).GetString().Trim();
                            if (string.IsNullOrWhiteSpace(shortCode))
                            {
                                shortCode = subjectName.Length >= 3 ? subjectName[..3].ToUpperInvariant() : subjectName.ToUpperInvariant();
                            }

                            int demand = 3;
                            string demandStr = wsSubjects.Cell(row, 3).GetString().Trim();
                            if (int.TryParse(demandStr, out int parsedDemand))
                                demand = Math.Clamp(parsedDemand, 1, 5);
                            else if (demandStr.Contains("Zor", StringComparison.OrdinalIgnoreCase) || demandStr.Contains("Ağır", StringComparison.OrdinalIgnoreCase))
                                demand = 5;
                            else if (demandStr.Contains("Hafif", StringComparison.OrdinalIgnoreCase) || demandStr.Contains("Kolay", StringComparison.OrdinalIgnoreCase))
                                demand = 1;

                            string color = wsSubjects.Cell(row, 4).GetString().Trim();
                            if (string.IsNullOrWhiteSpace(color) || !color.StartsWith('#'))
                            {
                                color = PastelColors[colorIndex % PastelColors.Length];
                                colorIndex++;
                            }

                            targetData.Subjects.Add(new Subject
                            {
                                Name = subjectName,
                                ShortCode = shortCode,
                                MentalDemand = demand,
                                ColorHex = color
                            });
                            result.SubjectsImported++;
                        }
                    }
                    row++;
                }
            }

            // 4. DERS DAĞITIMI / ATAMALAR SAYFASI
            var wsLessons = FindWorksheet(workbook, "Ders Dağıtımı", "Ders Dagıtımı", "Ders Dağıtım", "Ders Atamaları", "Atamalar", "Lessons", "Assignments");
            if (wsLessons != null)
            {
                int row = 2;
                while (!wsLessons.Cell(row, 1).IsEmpty())
                {
                    string className = wsLessons.Cell(row, 1).GetString().Trim();
                    string subjectName = wsLessons.Cell(row, 2).GetString().Trim();
                    string teacherName = wsLessons.Cell(row, 3).GetString().Trim();

                    if (!string.IsNullOrWhiteSpace(className) && !string.IsNullOrWhiteSpace(subjectName))
                    {
                        // 1. Sınıf eşle / oluştur
                        var cls = targetData.Classes.FirstOrDefault(c => c.Name.Equals(className, StringComparison.OrdinalIgnoreCase));
                        if (cls == null)
                        {
                            cls = new SchoolClass
                            {
                                Name = className,
                                ShortCode = className.Replace("-", "").Replace("/", ""),
                                ColorHex = PastelColors[colorIndex % PastelColors.Length]
                            };
                            colorIndex++;
                            targetData.Classes.Add(cls);
                            result.ClassesImported++;
                            result.Warnings.Add($"'{className}' sınıfı listede olmadığından otomatik oluşturuldu.");
                        }

                        // 2. Ders eşle / oluştur
                        var subj = targetData.Subjects.FirstOrDefault(s => s.Name.Equals(subjectName, StringComparison.OrdinalIgnoreCase));
                        if (subj == null)
                        {
                            subj = new Subject
                            {
                                Name = subjectName,
                                ShortCode = subjectName.Length >= 3 ? subjectName[..3].ToUpperInvariant() : subjectName.ToUpperInvariant(),
                                ColorHex = PastelColors[colorIndex % PastelColors.Length]
                            };
                            colorIndex++;
                            targetData.Subjects.Add(subj);
                            result.SubjectsImported++;
                            result.Warnings.Add($"'{subjectName}' dersi listede olmadığından otomatik oluşturuldu.");
                        }

                        // 3. Öğretmen eşle / oluştur
                        Teacher? teacher = null;
                        if (!string.IsNullOrWhiteSpace(teacherName))
                        {
                            teacher = targetData.Teachers.FirstOrDefault(t => t.Name.Equals(teacherName, StringComparison.OrdinalIgnoreCase));
                            if (teacher == null)
                            {
                                teacher = new Teacher
                                {
                                    Name = teacherName,
                                    Branch = subj.Name,
                                    ColorHex = PastelColors[colorIndex % PastelColors.Length]
                                };
                                colorIndex++;
                                targetData.Teachers.Add(teacher);
                                result.TeachersImported++;
                                result.Warnings.Add($"'{teacherName}' öğretmeni listede olmadığından otomatik oluşturuldu.");
                            }
                        }

                        // 4. Saat ve Dağılım
                        int totalHours = 2;
                        if (int.TryParse(wsLessons.Cell(row, 4).GetString().Trim(), out int parsedHours) && parsedHours > 0)
                            totalHours = parsedHours;

                        string distribution = wsLessons.Cell(row, 5).GetString().Trim();
                        if (string.IsNullOrWhiteSpace(distribution))
                        {
                            // Otomatik blok önerisi
                            distribution = GenerateDefaultDistribution(totalHours);
                        }

                        var assignment = new LessonAssignment
                        {
                            ClassId = cls.Id,
                            ClassName = cls.Name,
                            SubjectId = subj.Id,
                            SubjectName = subj.Name,
                            SubjectColor = subj.ColorHex,
                            TeacherId = teacher?.Id ?? string.Empty,
                            TeacherName = teacher?.Name ?? string.Empty,
                            TotalHours = totalHours,
                            BlockDistribution = distribution
                        };

                        targetData.Assignments.Add(assignment);
                        result.LessonsImported++;
                    }
                    row++;
                }
            }

            result.Success = true;
            result.SummaryMessage = $"Başarıyla içe aktarıldı:\n" +
                                    $"• {result.TeachersImported} Öğretmen\n" +
                                    $"• {result.ClassesImported} Sınıf\n" +
                                    $"• {result.SubjectsImported} Ders\n" +
                                    $"• {result.LessonsImported} Ders Ataması";
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.Errors.Add($"Excel okuma hatası: {ex.Message}");
        }

        return result;
    }

    private static IXLWorksheet? FindWorksheet(XLWorkbook workbook, params string[] candidateNames)
    {
        foreach (var name in candidateNames)
        {
            var ws = workbook.Worksheets.FirstOrDefault(w => w.Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));
            if (ws != null) return ws;
        }

        // Bulunamazsa içerenleri dene
        foreach (var name in candidateNames)
        {
            var ws = workbook.Worksheets.FirstOrDefault(w => w.Name.Contains(name, StringComparison.OrdinalIgnoreCase));
            if (ws != null) return ws;
        }

        return null;
    }

    private static string GenerateDefaultDistribution(int totalHours)
    {
        return totalHours switch
        {
            1 => "1",
            2 => "2",
            3 => "2+1",
            4 => "2+2",
            5 => "2+2+1",
            6 => "2+2+2",
            7 => "2+2+2+1",
            8 => "2+2+2+2",
            _ => totalHours.ToString()
        };
    }
}
