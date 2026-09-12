using System;
using System.Collections.Generic;
using System.Linq;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

public class TimetableQualityReport
{
    public int OverallScore { get; set; } = 100;
    public string RatingGrade { get; set; } = "A+";
    public string RatingDescription { get; set; } = "Mükemmel";

    // Boşluk (Pencere) Analizi
    public int TotalTeacherGaps { get; set; }
    public double AvgTeacherGaps { get; set; }
    public int MaxTeacherGaps { get; set; }

    // Boş Gün Memnuniyeti
    public int TeachersWithPreferredFreeDay { get; set; }
    public int TeachersWithPreferredFreeDaySatisfied { get; set; }
    public double FreeDaySuccessRate { get; set; }

    // Zor Derslerin Sabah Saatlerine Yerleşimi
    public int TotalHardLessonHours { get; set; }
    public int HardLessonsInMorningHours { get; set; }
    public double HardLessonsMorningRate { get; set; }

    // Öğretmen Günlük Yük Dengesi
    public int TeachersWithBalancedDailyLoad { get; set; }
    public double TeacherDailyBalanceRate { get; set; }

    // Dağıtım Tamamlanma Durumu
    public int TotalAssignedLessons { get; set; }
    public int TotalTargetLessons { get; set; }
    public double CompletionRate { get; set; }

    public List<string> PositivePoints { get; set; } = [];
    public List<string> ImprovementSuggestions { get; set; } = [];
}

public static class TimetableQualityService
{
    public static TimetableQualityReport Analyze(TimetableData data)
    {
        var report = new TimetableQualityReport();

        report.TotalTargetLessons = data.Assignments.Sum(a => a.TotalHours);
        report.TotalAssignedLessons = data.Solution.Count;
        report.CompletionRate = report.TotalTargetLessons > 0 
            ? Math.Round((double)report.TotalAssignedLessons / report.TotalTargetLessons * 100.0, 1) 
            : 100.0;

        if (data.Solution.Count == 0)
        {
            report.OverallScore = 0;
            report.RatingGrade = "—";
            report.RatingDescription = "Program Dağıtılmamış";
            report.ImprovementSuggestions.Add("Henüz otomatik dağıtım yapılmamış. Lütfen '⚡ Otomatik Dağıt' butonuna basınız.");
            return report;
        }

        int nDays = data.Constraints.DaysPerWeek;
        int nHours = data.Constraints.HoursPerDay;

        // 1. ÖĞRETMEN BOŞLUK (PENCERE) ANALİZİ
        int totalGaps = 0;
        int maxTeacherGaps = 0;
        int activeTeachersCount = 0;

        foreach (var teacher in data.Teachers)
        {
            var teacherCells = data.Solution.Where(c => c.TeacherId == teacher.Id).ToList();
            if (teacherCells.Count == 0) continue;
            activeTeachersCount++;

            int teacherGaps = 0;
            for (int d = 0; d < nDays; d++)
            {
                var dayHours = teacherCells.Where(c => c.Day == d).Select(c => c.Hour).OrderBy(h => h).ToList();
                if (dayHours.Count >= 2)
                {
                    int span = dayHours.Last() - dayHours.First() + 1;
                    int gapsInDay = span - dayHours.Count;
                    teacherGaps += Math.Max(0, gapsInDay);
                }
            }

            totalGaps += teacherGaps;
            if (teacherGaps > maxTeacherGaps) maxTeacherGaps = teacherGaps;
        }

        report.TotalTeacherGaps = totalGaps;
        report.MaxTeacherGaps = maxTeacherGaps;
        report.AvgTeacherGaps = activeTeachersCount > 0 
            ? Math.Round((double)totalGaps / activeTeachersCount, 1) 
            : 0;

        // 2. BOŞ GÜN TALEPLERİ ANALİZİ
        int freeDayRequested = 0;
        int freeDaySatisfied = 0;

        foreach (var teacher in data.Teachers)
        {
            var teacherCells = data.Solution.Where(c => c.TeacherId == teacher.Id).ToList();
            if (teacherCells.Count == 0) continue;

            if (teacher.PreferredFreeDay >= 0 && teacher.PreferredFreeDay < nDays)
            {
                freeDayRequested++;
                bool hasLessonsOnFreeDay = teacherCells.Any(c => c.Day == teacher.PreferredFreeDay);
                if (!hasLessonsOnFreeDay) freeDaySatisfied++;
            }
            else if (teacher.FlexibleFreeDaysCount > 0)
            {
                freeDayRequested++;
                int activeDays = teacherCells.Select(c => c.Day).Distinct().Count();
                int emptyDays = nDays - activeDays;
                if (emptyDays >= teacher.FlexibleFreeDaysCount) freeDaySatisfied++;
            }
        }

        report.TeachersWithPreferredFreeDay = freeDayRequested;
        report.TeachersWithPreferredFreeDaySatisfied = freeDaySatisfied;
        report.FreeDaySuccessRate = freeDayRequested > 0 
            ? Math.Round((double)freeDaySatisfied / freeDayRequested * 100.0, 1) 
            : 100.0;

        // 3. ZOR DERSLERİN SABAH SAATLERİNE DAĞILIMI (PEDAGOJİK VERİM)
        int totalHardHours = 0;
        int hardInMorning = 0;

        var hardSubjectNames = data.Subjects
            .Where(s => s.MentalDemand >= 4)
            .Select(s => s.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var cell in data.Solution)
        {
            if (hardSubjectNames.Contains(cell.SubjectName))
            {
                totalHardHours++;
                if (cell.Hour < 4) // İlk 4 saat
                {
                    hardInMorning++;
                }
            }
        }

        report.TotalHardLessonHours = totalHardHours;
        report.HardLessonsInMorningHours = hardInMorning;
        report.HardLessonsMorningRate = totalHardHours > 0 
            ? Math.Round((double)hardInMorning / totalHardHours * 100.0, 1) 
            : 100.0;

        // 4. ÖĞRETMEN GÜNLÜK YÜK DENGESİ (VARYANS KONTROLÜ)
        int balancedTeachers = 0;
        foreach (var teacher in data.Teachers)
        {
            var teacherCells = data.Solution.Where(c => c.TeacherId == teacher.Id).ToList();
            if (teacherCells.Count == 0) continue;

            var dailyLoads = new List<int>();
            for (int d = 0; d < nDays; d++)
            {
                int count = teacherCells.Count(c => c.Day == d);
                if (count > 0) dailyLoads.Add(count);
            }

            if (dailyLoads.Count <= 1)
            {
                balancedTeachers++;
            }
            else
            {
                int maxLoad = dailyLoads.Max();
                int minLoad = dailyLoads.Min();
                if (maxLoad - minLoad <= 2) // En fazla 2 saat fark -> dengeli
                {
                    balancedTeachers++;
                }
            }
        }

        report.TeachersWithBalancedDailyLoad = balancedTeachers;
        report.TeacherDailyBalanceRate = activeTeachersCount > 0 
            ? Math.Round((double)balancedTeachers / activeTeachersCount * 100.0, 1) 
            : 100.0;

        // 5. GENEL DAĞITIM PUANI HESAPLAMA (100 ÜZERİNDEN)
        // Ağırlıklar:
        // %35 Boşluk Cezası (Öğretmen başına boşluk azaldıkça puan artar)
        // %25 Boş Gün Başarısı
        // %20 Zor Derslerin Sabah Dağılımı
        // %20 Öğretmen Günlük Yük Dengesi
        double gapScore = Math.Clamp(100.0 - (report.AvgTeacherGaps * 15.0), 0.0, 100.0);
        double freeDayScore = report.FreeDaySuccessRate;
        double hardLessonScore = report.HardLessonsMorningRate;
        double balanceScore = report.TeacherDailyBalanceRate;

        double calculatedScore = (gapScore * 0.35) + (freeDayScore * 0.25) + (hardLessonScore * 0.20) + (balanceScore * 0.20);
        int finalScore = (int)Math.Round(Math.Clamp(calculatedScore, 0.0, 100.0));

        report.OverallScore = finalScore;

        if (finalScore >= 95)
        {
            report.RatingGrade = "A+";
            report.RatingDescription = "Kusursuz / Mükemmel Dağıtım";
        }
        else if (finalScore >= 85)
        {
            report.RatingGrade = "A";
            report.RatingDescription = "Çok İyi ve Dengeli";
        }
        else if (finalScore >= 75)
        {
            report.RatingGrade = "B";
            report.RatingDescription = "İyi Seviye (Uygulanabilir)";
        }
        else if (finalScore >= 60)
        {
            report.RatingGrade = "C";
            report.RatingDescription = "Orta (Geliştirilebilir)";
        }
        else
        {
            report.RatingGrade = "D";
            report.RatingDescription = "Düşük (Kısıtlar İyileştirilmeli)";
        }

        // Öne Çıkan Başarılar (Pozitif Noktalar)
        if (report.CompletionRate >= 100.0)
            report.PositivePoints.Add("Haftalık tüm ders atamaları (%100) eksiksiz yerleştirildi; açıkta ders kalmadı.");
        if (report.TotalTeacherGaps == 0)
            report.PositivePoints.Add("Sıfır Boşluk! Hiçbir öğretmenin gün içinde boş ders saati (pencere) bulunmuyor.");
        else if (report.AvgTeacherGaps <= 1.5)
            report.PositivePoints.Add($"Öğretmen başına düşen pencere (boşluk) ortalaması {report.AvgTeacherGaps:F1} saat ile mükemmel seviyede.");

        if (report.FreeDaySuccessRate >= 100.0 && report.TeachersWithPreferredFreeDay > 0)
            report.PositivePoints.Add($"Boş gün talebinde bulunan tüm öğretmenlerin ({report.TeachersWithPreferredFreeDaySatisfied} öğretmen) boş günleri eksiksiz sağlandı.");

        if (report.HardLessonsMorningRate >= 70.0)
            report.PositivePoints.Add($"Zor ve zihinsel odaklanma gerektiren derslerin %{report.HardLessonsMorningRate:F0}'i günün ilk 4 saatine yerleşti (Yüksek pedagojik verim).");

        if (report.TeacherDailyBalanceRate >= 85.0)
            report.PositivePoints.Add("Öğretmenlerin günlük ders yükleri günlere homojen ve adil dağıtıldı.");

        // İyileştirme Önerileri
        if (report.AvgTeacherGaps > 2.0)
            report.ImprovementSuggestions.Add("Öğretmen boşluklarını azaltmak için 'Kısıtlamalar' menüsünden 'Ardışık Boşluk Sınırı' kuralını sıkılaştırabilirsiniz.");

        if (report.FreeDaySuccessRate < 90.0)
            report.ImprovementSuggestions.Add("Boş günü sağlanamayan öğretmenler için 'Öğretmen Kısıtlamaları' sekmesinden alternatif veya esnek boş gün seçeneğini değerlendirebilirsiniz.");

        if (report.HardLessonsMorningRate < 60.0)
            report.ImprovementSuggestions.Add("Zor derslerin sabah saatlerine toplanması için 'Zor Dersleri Sabah Saatlerine Dağıt' kuralının ağırlığını artırabilirsiniz.");

        return report;
    }
}
