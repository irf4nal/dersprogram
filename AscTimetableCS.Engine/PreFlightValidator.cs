using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Engine;

public enum PreFlightSeverity
{
    Success,
    Info,
    Warning,
    Error
}

public class PreFlightItem
{
    public PreFlightSeverity Severity { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Recommendation { get; set; }
}

public class PreFlightReport
{
    public bool CanSolve => !HasFatalErrors;
    public bool HasFatalErrors => Items.Any(i => i.Severity == PreFlightSeverity.Error);
    public int WarningCount => Items.Count(i => i.Severity == PreFlightSeverity.Warning);
    public int ErrorCount => Items.Count(i => i.Severity == PreFlightSeverity.Error);
    public List<PreFlightItem> Items { get; set; } = [];
}

public class PreFlightValidator
{
    public PreFlightReport Validate(TimetableData data)
    {
        var report = new PreFlightReport();
        if (data == null) return report;

        AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(data);

        int nDays = data.Constraints?.DaysPerWeek ?? 5;
        int nHours = data.Constraints?.HoursPerDay ?? 7;
        int maxWeekCapacity = nDays * nHours;

        // 1. SINIF DERS YÜKÜ DENETİMİ
        foreach (var c in data.Classes)
        {
            var classAssignments = data.Assignments.Where(a => a.ClassId == c.Id).ToList();
            int totalHours = classAssignments.Sum(a => a.TotalHours);

            if (totalHours == 0)
            {
                report.Items.Add(new PreFlightItem
                {
                    Severity = PreFlightSeverity.Warning,
                    Category = "Sınıflar",
                    Title = $"{c.Name} Sınıfına Ders Atanmamış",
                    Message = $"{c.Name} sınıfına ait hiçbir ders ataması bulunamadı. Bu sınıf haftalık programda tamamen boş kalacaktır.",
                    Recommendation = "Ders Atamaları menüsünden bu sınıfa ders ekleyin."
                });
            }
            else if (totalHours > maxWeekCapacity)
            {
                report.Items.Add(new PreFlightItem
                {
                    Severity = PreFlightSeverity.Error,
                    Category = "Sınıflar",
                    Title = $"Kapasite Aşımı: {c.Name} ({totalHours} Saat > {maxWeekCapacity} Saat)",
                    Message = $"{c.Name} sınıfına toplam {totalHours} saat ders atanmış. Ancak haftalık toplam okul saati {maxWeekCapacity} saattir. {totalHours - maxWeekCapacity} saatlik ders haftaya fiziksel olarak SIĞAMAZ!",
                    Recommendation = "Ders Atamaları menüsünden bu sınıftan ders saatini azaltın."
                });
            }
            else if (totalHours < maxWeekCapacity)
            {
                report.Items.Add(new PreFlightItem
                {
                    Severity = PreFlightSeverity.Info,
                    Category = "Sınıflar",
                    Title = $"{c.Name} Sınıfı Kısmi Yüklü ({totalHours}/{maxWeekCapacity} Saat)",
                    Message = $"{c.Name} sınıfının haftalık ders toplamı {totalHours} saattir. Haftada {maxWeekCapacity - totalHours} saat boşluk kalacaktır.",
                    Recommendation = null
                });
            }
        }

        // 2. ÖĞRETMEN MÜSAİTLİK VE SAAT KONTROLÜ
        foreach (var t in data.Teachers)
        {
            var teacherAssignments = data.Assignments.Where(a => a.TeacherId == t.Id).ToList();
            int totalHours = teacherAssignments.Sum(a => a.TotalHours);

            if (totalHours == 0) continue;

            int availableDays = nDays;
            int netOpenHours = 0;
            int maxDaily = t.MaxHoursPerDay > 0 ? Math.Min(nHours, t.MaxHoursPerDay) : nHours;

            if (t.PreferredFreeDay >= 0 && t.PreferredFreeDay < nDays)
            {
                availableDays = nDays - 1;
                for (int d = 0; d < nDays; d++)
                {
                    if (d == t.PreferredFreeDay) continue;
                    int closed = t.UnavailableSlots?.Count(s => s.Day == d && s.Hour < nHours) ?? 0;
                    int openOnDay = Math.Min(maxDaily, nHours - closed);
                    netOpenHours += Math.Max(0, openOnDay);
                }
            }
            else if (t.FlexibleFreeDaysCount > 0)
            {
                int flexDays = Math.Min(nDays - 1, t.FlexibleFreeDaysCount);
                availableDays = nDays - flexDays;
                // Esnek boş gün seçilmişse, öğretmenin en çok açık saati olan availableDays günü seçilir:
                var dayOpenHours = new List<int>();
                for (int d = 0; d < nDays; d++)
                {
                    int closed = t.UnavailableSlots?.Count(s => s.Day == d && s.Hour < nHours) ?? 0;
                    int openOnDay = Math.Min(maxDaily, nHours - closed);
                    dayOpenHours.Add(Math.Max(0, openOnDay));
                }
                netOpenHours = dayOpenHours.OrderByDescending(x => x).Take(availableDays).Sum();
            }
            else
            {
                for (int d = 0; d < nDays; d++)
                {
                    int closed = t.UnavailableSlots?.Count(s => s.Day == d && s.Hour < nHours) ?? 0;
                    int openOnDay = Math.Min(maxDaily, nHours - closed);
                    netOpenHours += Math.Max(0, openOnDay);
                }
            }

            int maxCapacityInDays = availableDays * nHours; // Okulun fiziksel gün tavanı

            if (totalHours > netOpenHours || totalHours > maxCapacityInDays)
            {
                int effectiveCapacity = Math.Min(netOpenHours, maxCapacityInDays);
                report.Items.Add(new PreFlightItem
                {
                    Severity = PreFlightSeverity.Error,
                    Category = "Öğretmenler",
                    Title = $"Fiziksel İmkansızlık: {t.Name} ({totalHours} Saat Ders > {effectiveCapacity} Kapasite)",
                    Message = $"{t.Name} öğretmenine haftalık {totalHours} saat ders atanmış. Ancak öğretmenin seçilen boş gün tercihi ({t.PreferredFreeDayName}) ve kapalı/günlük saat sınırları nedeniyle okula gelebileceği açık ders kapasitesi sadece {effectiveCapacity} saattir! {totalHours - effectiveCapacity} saat açıkta kalmaktadır ve dağıtım İMKANSIZDIR.",
                    Recommendation = $"1) {t.Name} öğretmeninin kısıtlamalarındaki kapalı saatleri açın veya boş gün sayısını azaltın / iptal edin.\n2) Veya ders atamalarından {totalHours - effectiveCapacity} saati başka bir öğretmene devredin."
                });
            }
            else if (totalHours == netOpenHours)
            {
                report.Items.Add(new PreFlightItem
                {
                    Severity = PreFlightSeverity.Warning,
                    Category = "Öğretmenler",
                    Title = $"Kritik Esneklik: {t.Name} (Ders Saati = Açık Saat)",
                    Message = $"{t.Name} öğretmeninin ders yükü ({totalHours} saat), açık olan tüm saatlerine tamı tamına eşittir. Öğretmenin açık olduğu her saatte kesinlikle dersi olmak zorundadır. Bu durum diğer öğretmen ve sınıflarla çakışma riskini çok artırır.",
                    Recommendation = "Mümkünse birkaç kapalı saati açarak çözücüye nefes payı bırakın."
                });
            }
        }

        // 3. EKSİK ATAMA TANIMLARI
        foreach (var a in data.Assignments)
        {
            if (string.IsNullOrWhiteSpace(a.TeacherId) || !data.Teachers.Any(t => t.Id == a.TeacherId))
            {
                report.Items.Add(new PreFlightItem
                {
                    Severity = PreFlightSeverity.Error,
                    Category = "Atamalar",
                    Title = $"Öğretmeni Olmayan Atama: {a.SubjectName} ({a.ClassName})",
                    Message = $"{a.ClassName} sınıfındaki {a.SubjectName} dersinin öğretmeni atanmamış veya silinmiş.",
                    Recommendation = "Ders Atamaları menüsünden bu derse bir öğretmen atayın."
                });
            }

            if (string.IsNullOrWhiteSpace(a.ClassId) || !data.Classes.Any(c => c.Id == a.ClassId))
            {
                report.Items.Add(new PreFlightItem
                {
                    Severity = PreFlightSeverity.Error,
                    Category = "Atamalar",
                    Title = $"Sınıfı Olmayan Atama: {a.SubjectName} ({a.TeacherName})",
                    Message = $"{a.TeacherName} öğretmeninin verdiği {a.SubjectName} dersinin sınıfı belirlenmemiş veya silinmiş.",
                    Recommendation = "Ders Atamaları menüsünden geçerli bir sınıf seçin."
                });
            }
        }

        // 4. BAŞARI DURUMU
        if (!report.Items.Any(i => i.Severity == PreFlightSeverity.Error))
        {
            report.Items.Insert(0, new PreFlightItem
            {
                Severity = PreFlightSeverity.Success,
                Category = "Genel",
                Title = "Tüm Veriler Dağıtıma Hazır ✓",
                Message = $"Toplam {data.Classes.Count} sınıf, {data.Teachers.Count} öğretmen ve {data.Assignments.Count} ders ataması başarıyla doğrulandı. Hiçbir matematiksel kapasite aşımı veya kritik hata bulunamadı.",
                Recommendation = "Güvenle 'Otomatik Dağıt' butonuna basabilirsiniz."
            });
        }

        return report;
    }
}
