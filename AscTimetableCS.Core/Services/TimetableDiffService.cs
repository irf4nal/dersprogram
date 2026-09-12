using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

public class MovedLessonItem
{
    public string SubjectName { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public int FromDay { get; set; }
    public int FromHour { get; set; }
    public int ToDay { get; set; }
    public int ToHour { get; set; }

    public string FromTimeStr => $"{GetDayName(FromDay)} {FromHour + 1}. Ders";
    public string ToTimeStr => $"{GetDayName(ToDay)} {ToHour + 1}. Ders";
    public string Description => $"{SubjectName} ({ClassName}): {FromTimeStr} ➡️ {ToTimeStr}";

    private static string GetDayName(int day) =>
        day >= 0 && day < TimeSlot.DayNames.Length ? TimeSlot.DayNames[day] : $"Gün {day + 1}";
}

public class TeacherScheduleDiff
{
    public string TeacherId { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string Branch { get; set; } = string.Empty;
    public List<MovedLessonItem> MovedLessons { get; set; } = [];
    public bool HasChanges => MovedLessons.Count > 0;
}

public class ClassScheduleDiff
{
    public string ClassId { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public List<MovedLessonItem> MovedLessons { get; set; } = [];
    public bool HasChanges => MovedLessons.Count > 0;
}

public class TimetableDiffReport
{
    public string BaseTitle { get; set; } = "Önceki Program";
    public string TargetTitle { get; set; } = "Güncel Program";
    public DateTime GeneratedAt { get; set; } = DateTime.Now;

    public int TotalTeachersCount { get; set; }
    public int AffectedTeachersCount => TeacherDiffs.Count(t => t.HasChanges);
    public int UnchangedTeachersCount => TotalTeachersCount - AffectedTeachersCount;

    public int TotalClassesCount { get; set; }
    public int AffectedClassesCount => ClassDiffs.Count(c => c.HasChanges);

    public int TotalMovedHours => TeacherDiffs.Sum(t => t.MovedLessons.Count);

    public List<TeacherScheduleDiff> TeacherDiffs { get; set; } = [];
    public List<ClassScheduleDiff> ClassDiffs { get; set; } = [];

    public string GenerateWhatsAppBroadcastMessage(string schoolName = "Okulumuz")
    {
        var sb = new StringBuilder();
        sb.AppendLine($"📢 *{schoolName.ToUpper()} — HAFTALIK DERS PROGRAMI GÜNCELLEME DUYURUSU*");
        sb.AppendLine($"📅 Tarih: {GeneratedAt:dd.MM.yyyy HH:mm}");
        sb.AppendLine();
        sb.AppendLine("Sayın Öğretmenlerimiz,");
        sb.AppendLine("Ders dağıtımında yapılan son revizyon doğrultusunda programlar güncellenmiştir:");
        sb.AppendLine();

        if (AffectedTeachersCount == 0)
        {
            sb.AppendLine("✅ Yapılan incelemede öğretmenlerimizin ders saatlerinde herhangi bir değişiklik bulunmamaktadır.");
            return sb.ToString();
        }

        sb.AppendLine($"✅ *{UnchangedTeachersCount} öğretmenimizin* ders programında *hiçbir değişiklik OLMAMIŞTIR* (Aynı program geçerlidir).");
        sb.AppendLine($"🔄 Yalnızca *{AffectedTeachersCount} öğretmenimizin* ders saatlerinde düzenleme yapılmıştır:");
        sb.AppendLine();

        foreach (var t in TeacherDiffs.Where(t => t.HasChanges))
        {
            sb.AppendLine($"👨‍🏫 *{t.TeacherName}* ({t.Branch}):");
            foreach (var m in t.MovedLessons)
            {
                sb.AppendLine($"   • {m.ClassName} {m.SubjectName}: {m.FromTimeStr} ➡️ *{m.ToTimeStr}*");
            }
            sb.AppendLine();
        }

        sb.AppendLine("⚠️ Programı değişen öğretmenlerimizin yeni ders el programlarını idareden veya DagitPro sisteminden temin etmeleri rica olunur.");
        sb.AppendLine("İyi dersler ve başarılı çalışmalar dileriz.");
        return sb.ToString();
    }
}

public static class TimetableDiffService
{
    public static TimetableDiffReport Compare(TimetableData data, IEnumerable<ScheduleCell> baseCells, IEnumerable<ScheduleCell> targetCells, string baseTitle = "Önceki Program", string targetTitle = "Güncel Program")
    {
        var report = new TimetableDiffReport
        {
            BaseTitle = baseTitle,
            TargetTitle = targetTitle,
            GeneratedAt = DateTime.Now,
            TotalTeachersCount = data.Teachers.Count,
            TotalClassesCount = data.Classes.Count
        };

        var baseList = baseCells.ToList();
        var targetList = targetCells.ToList();

        // 1. Öğretmen Bazlı Fark Analizi
        foreach (var teacher in data.Teachers)
        {
            var tDiff = new TeacherScheduleDiff
            {
                TeacherId = teacher.Id,
                TeacherName = teacher.Name,
                Branch = teacher.Branch
            };

            var bTeacherCells = baseList.Where(c => c.TeacherId == teacher.Id || c.TeacherName == teacher.Name).ToList();
            var tTeacherCells = targetList.Where(c => c.TeacherId == teacher.Id || c.TeacherName == teacher.Name).ToList();

            // Aynı saatte kalan hücreleri eşleştir
            var unmatchedBase = new List<ScheduleCell>();
            var unmatchedTarget = tTeacherCells.ToList();

            foreach (var b in bTeacherCells)
            {
                var matched = unmatchedTarget.FirstOrDefault(t => t.Day == b.Day && t.Hour == b.Hour && t.ClassName == b.ClassName && t.SubjectName == b.SubjectName);
                if (matched != null)
                {
                    unmatchedTarget.Remove(matched);
                }
                else
                {
                    unmatchedBase.Add(b);
                }
            }

            // Kalanlar taşınmış derslerdir
            foreach (var b in unmatchedBase)
            {
                var t = unmatchedTarget.FirstOrDefault(x => x.ClassName == b.ClassName && x.SubjectName == b.SubjectName);
                if (t != null)
                {
                    tDiff.MovedLessons.Add(new MovedLessonItem
                    {
                        SubjectName = b.SubjectName,
                        ClassName = b.ClassName,
                        TeacherName = teacher.Name,
                        FromDay = b.Day,
                        FromHour = b.Hour,
                        ToDay = t.Day,
                        ToHour = t.Hour
                    });
                    unmatchedTarget.Remove(t);
                }
                else
                {
                    // Saati veya günü değişmiş ama sınıf/ders bazında eşleşme yoksa (tamamen yeni veya kaldırılmış)
                    tDiff.MovedLessons.Add(new MovedLessonItem
                    {
                        SubjectName = b.SubjectName,
                        ClassName = b.ClassName,
                        TeacherName = teacher.Name,
                        FromDay = b.Day,
                        FromHour = b.Hour,
                        ToDay = -1,
                        ToHour = -1
                    });
                }
            }

            report.TeacherDiffs.Add(tDiff);
        }

        // 2. Sınıf Bazlı Fark Analizi
        foreach (var cls in data.Classes)
        {
            var cDiff = new ClassScheduleDiff
            {
                ClassId = cls.Id,
                ClassName = cls.Name
            };

            var bClassCells = baseList.Where(c => c.ClassId == cls.Id || c.ClassName == cls.Name).ToList();
            var tClassCells = targetList.Where(c => c.ClassId == cls.Id || c.ClassName == cls.Name).ToList();

            var unmatchedBase = new List<ScheduleCell>();
            var unmatchedTarget = tClassCells.ToList();

            foreach (var b in bClassCells)
            {
                var matched = unmatchedTarget.FirstOrDefault(t => t.Day == b.Day && t.Hour == b.Hour && t.SubjectName == b.SubjectName && t.TeacherName == b.TeacherName);
                if (matched != null)
                {
                    unmatchedTarget.Remove(matched);
                }
                else
                {
                    unmatchedBase.Add(b);
                }
            }

            foreach (var b in unmatchedBase)
            {
                var t = unmatchedTarget.FirstOrDefault(x => x.SubjectName == b.SubjectName);
                if (t != null)
                {
                    cDiff.MovedLessons.Add(new MovedLessonItem
                    {
                        SubjectName = b.SubjectName,
                        ClassName = cls.Name,
                        TeacherName = b.TeacherName,
                        FromDay = b.Day,
                        FromHour = b.Hour,
                        ToDay = t.Day,
                        ToHour = t.Hour
                    });
                    unmatchedTarget.Remove(t);
                }
            }

            report.ClassDiffs.Add(cDiff);
        }

        return report;
    }
}
