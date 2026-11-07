using System.Text;
using System.Text.Json;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Engine;

public enum AdvisorActionType
{
    None,
    RelaxConsecutiveGaps,
    RelaxFullDaySpread,
    RelaxClassDailyBalance,
    ChangeTeacherFreeDay,
    ClearUnavailableSlots,
    RelaxTeacherMinDaily
}

public class AdvisorGuidance
{
    public string Title { get; set; } = "Dağıtım Engeli ve Çözüm Rehberi";
    public string ConflictReason { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public AdvisorActionType ActionType { get; set; } = AdvisorActionType.None;
    public string ActionButtonText { get; set; } = "🪄 Önerilen Ayarları Uygula ve Dağıt";
    public string TargetTeacherName { get; set; } = string.Empty;
    public int RecommendedValue { get; set; }

    public void ApplyFix(TimetableData data)
    {
        switch (ActionType)
        {
            case AdvisorActionType.RelaxConsecutiveGaps:
                data.Constraints.MaxConsecutiveGaps = RecommendedValue > 0 ? RecommendedValue : 2;
                data.Constraints.MaxConsecutiveGapsWeight = 80;
                break;
            case AdvisorActionType.RelaxFullDaySpread:
                data.Constraints.SpreadFullDayWeight = RecommendedValue;
                if (RecommendedValue == 0)
                {
                    data.Constraints.KeepTeachersAtSchoolFullDay = false;
                    foreach (var tch in data.Teachers) tch.KeepAtSchoolFullDay = false;
                }
                break;
            case AdvisorActionType.RelaxClassDailyBalance:
                data.Constraints.ClassDailyBalanceWeight = 80;
                break;
            case AdvisorActionType.ChangeTeacherFreeDay:
                var targetTeacher = data.Teachers.FirstOrDefault(x => x.Name == TargetTeacherName);
                if (targetTeacher != null) targetTeacher.PreferredFreeDay = -1;
                break;
            case AdvisorActionType.ClearUnavailableSlots:
                foreach (var tch in data.Teachers) tch.UnavailableSlots.Clear();
                break;
            case AdvisorActionType.RelaxTeacherMinDaily:
                data.Constraints.TeacherMinDailyLessonsWeight = 50;
                break;
        }
    }
}

public class DiagnosticIssue
{
    public string Severity { get; set; } = "HATA"; // "HATA" veya "UYARI"
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
}

public class DiagnosticReport
{
    public bool HasIssues => Issues.Count > 0;
    public List<DiagnosticIssue> Issues { get; set; } = [];
    public string KeyBottleneck { get; set; } = string.Empty;
    public string FullReportText { get; set; } = string.Empty;
    public AdvisorGuidance? Guidance { get; set; }
}

public static class TimetableDiagnosticAnalyzer
{
    public static DiagnosticReport Analyze(TimetableData data, TimetableSolver? solver = null, CancellationToken cancellationToken = default)
    {
        var report = new DiagnosticReport();
        int nDays = data.Constraints.DaysPerWeek;
        int nHours = data.Constraints.HoursPerDay;
        int totalWeekSlots = nDays * nHours;

        // 1. KONTROL: ÖĞRETMENLERİN TOPLAM DERS VE AÇIK SAAT KAPASİTESİ
        foreach (var t in data.Teachers)
        {
            int totalHours = data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
            if (totalHours == 0) continue;

            // Öğretmenin kapalı saatlerini hesapla
            int freeDayHours = (t.PreferredFreeDay >= 0 && t.PreferredFreeDay < nDays) 
                ? nHours 
                : (t.FlexibleFreeDaysCount > 0 ? t.FlexibleFreeDaysCount * nHours : 0);
            int otherClosedHours = t.UnavailableSlots.Count(s => s.Day >= 0 && s.Day < nDays && s.Hour >= 0 && s.Hour < nHours && s.Day != t.PreferredFreeDay);
            int totalClosed = freeDayHours + otherClosedHours;
            int openHours = totalWeekSlots - totalClosed;

            if (totalHours > openHours)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Severity = "HATA",
                    Title = $"Kapasite Aşımı: {t.Name} ({totalHours} Saat Ders > {openHours} Açık Saat)",
                    Description = $"{t.Name} öğretmeninin haftalık {totalHours} saat dersi var. Ancak seçilen boş gün ({t.PreferredFreeDayName}) ve kapatılan ders saatleri ({totalClosed} saat kapalı) nedeniyle geriye sadece {openHours} açık saat kalıyor! {totalHours - openHours} saatlik dersi yerleştirecek boş saat fiziksel olarak yoktur.",
                    Recommendation = $"1) {t.Name} öğretmeninin kısıtlamalarındaki kapalı saatleri açın veya boş gün tercihini 'Yok' yapın.\n2) Ya da ders atamalarından {totalHours - openHours} saatini başka bir öğretmene aktarın."
                });
            }

            // Açık gün sayısı ve Günlük Max Ders uyumu
            int openDays = nDays - ((t.PreferredFreeDay >= 0 && t.PreferredFreeDay < nDays) 
                ? 1 
                : (t.FlexibleFreeDaysCount > 0 ? t.FlexibleFreeDaysCount : 0));
            for (int d = 0; d < nDays; d++)
            {
                if (d != t.PreferredFreeDay && t.UnavailableSlots.Count(s => s.Day == d && s.Hour < nHours) >= nHours)
                    openDays--;
            }

            if (openDays > 0)
            {
                int maxDailyAllowed = Math.Min(nHours, t.MaxHoursPerDay > 0 ? t.MaxHoursPerDay : nHours);
                int maxPossibleWeekly = openDays * maxDailyAllowed;
                if (totalHours > maxPossibleWeekly)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "HATA",
                        Title = $"Günlük Ders Sınırı Çıkmazı: {t.Name}",
                        Description = $"{t.Name} öğretmeninin {totalHours} saat dersi var. Açık olan {openDays} gününde günde en fazla {maxDailyAllowed} saat derse girmesine izin verilmiş (Verebileceği max ders: {maxPossibleWeekly} saat). {totalHours - maxPossibleWeekly} saat açıkta kalmaktadır.",
                        Recommendation = $"Kısıtlamalarda {t.Name} için 'Günlük Max Ders' değerini en az {Math.Ceiling((double)totalHours / openDays)} yapın veya boş gününü kaldırarak gün sayısını artırın."
                    });
                }
            }
            else
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Severity = "HATA",
                    Title = $"Açık Günü Kalmadı: {t.Name}",
                    Description = $"{t.Name} öğretmeninin tüm günleri boş gün veya kapalı saatlerle kapatılmış, ders verilecek hiçbir günü kalmamıştır.",
                    Recommendation = $"Öğretmenin kapalı saatlerini açın veya boş gün tercihini kaldırın."
                });
            }
        }

        // 2. KONTROL: SINIF DERS SAATİ VE TOPLAM SAAT UYUMU (SINIF GÜNLÜK LİMİTİ DAHİL)
        foreach (var c in data.Classes)
        {
            int maxDailyForClass = c.MaxHoursPerDay > 0 ? Math.Min(nHours, c.MaxHoursPerDay) : nHours;
            int classMaxWeekSlots = nDays * maxDailyForClass;
            int totalClassHours = data.Assignments.Where(a => a.ClassId == c.Id).Sum(a => a.TotalHours);
            if (totalClassHours > classMaxWeekSlots)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Severity = "HATA",
                    Title = $"Sınıf Fazla Ders Saati: {c.Name} ({totalClassHours} Saat > {classMaxWeekSlots} Saat)",
                    Description = $"{c.Name} sınıfına haftalık {totalClassHours} saat ders tanımlanmış. Fakat bu sınıf için günlük limit {maxDailyForClass} saattir (Haftalık kapasite: {nDays} gün x {maxDailyForClass} saat = {classMaxWeekSlots} saat).",
                    Recommendation = $"Ders Atamaları ekranından {c.Name} sınıfının ders saatlerini toplam {classMaxWeekSlots} saate düşürün veya sınıfın günlük ders saatini artırın."
                });
            }

            // 3. KONTROL: SINIFIN BELİRLİ BİR SAATİNDE HİÇBİR ÖĞRETMENİN OLMAMASI (DARBOĞAZ)
            if (totalClassHours == totalWeekSlots && !data.Constraints.AllowClassGaps)
            {
                var classTeacherIds = data.Assignments.Where(a => a.ClassId == c.Id).Select(a => a.TeacherId).Distinct().ToList();

                for (int d = 0; d < nDays; d++)
                {
                    for (int h = 0; h < nHours; h++)
                    {
                        bool anyTeacherAvailable = false;
                        foreach (var tId in classTeacherIds)
                        {
                            var t = data.Teachers.FirstOrDefault(x => x.Id == tId);
                            if (t == null) continue;
                            if (t.PreferredFreeDay == d) continue;
                            if (t.UnavailableSlots.Any(s => s.Day == d && s.Hour == h)) continue;
                            anyTeacherAvailable = true;
                            break;
                        }

                        if (!anyTeacherAvailable)
                        {
                            report.Issues.Add(new DiagnosticIssue
                            {
                                Severity = "HATA",
                                Title = $"Öğretmen Yokluğu Darboğazı: {c.Name} - {TimeSlot.DayNames[d]} {h + 1}. Ders",
                                Description = $"{c.Name} sınıfının her saati dolmak zorundadır. Ancak {TimeSlot.DayNames[d]} günü {h + 1}. derste bu sınıfa dersi olan TÜM öğretmenlerin kapalı veya izinli olduğu tespit edildi! Bu saatte sınıfa girecek tek bir öğretmen dahi yoktur.",
                                Recommendation = $"Bu sınıfa giren öğretmenlerden en az birinin {TimeSlot.DayNames[d]} {h + 1}. ders saatini 'Müsait' (yeşil) yapın."
                            });
                        }
                    }
                }
            }

            // 4. KONTROL: GÜNLÜK SINIF DERS KAPASİTESİ (Bir günde o sınıfa dersi olan öğretmenlerin toplam yükü)
            if (totalClassHours == totalWeekSlots && !data.Constraints.AllowClassGaps)
            {
                for (int d = 0; d < nDays; d++)
                {
                    // O gün açık olan öğretmenlerin bu sınıftaki haftalık toplam dersi
                    int availableLessonsTotal = data.Assignments
                        .Where(a => a.ClassId == c.Id && IsTeacherAvailableOnDay(data, a.TeacherId, d))
                        .Sum(a => a.TotalHours);

                    if (availableLessonsTotal < nHours)
                    {
                        report.Issues.Add(new DiagnosticIssue
                        {
                            Severity = "HATA",
                            Title = $"Günlük Müfredat Yetersizliği: {c.Name} - {TimeSlot.DayNames[d]}",
                            Description = $"{c.Name} sınıfının {TimeSlot.DayNames[d]} gününü doldurabilmek için en az {nHours} ders saati gerekmektedir. Ancak o gün boş günü olmayan öğretmenlerin bu sınıftaki toplam dersleri yalnızca {availableLessonsTotal} saattir. Kalan {nHours - availableLessonsTotal} saat doldurulamaz.",
                            Recommendation = $"{c.Name} sınıfında dersi olan diğer öğretmenlerin {TimeSlot.DayNames[d]} günündeki boş gün kısıtlamasını kaldırın."
                        });
                    }
                }
            }
        }

        // 5. İLERİ DÜZEY TEST: KURAL GEVŞETME SİMÜLASYONU (Constraint Relaxation)
        if (solver != null && report.Issues.Count == 0 && !cancellationToken.IsCancellationRequested)
        {
            // Eğer doğrudan matematiksel aşım yoksa, arka planda tek tek kural simülasyonu yap
            RunRelaxationSimulation(data, solver, report, cancellationToken);
        }

        // Rapor Metnini Oluştur
        BuildReportText(report, data);
        return report;
    }

    private static bool IsTeacherAvailableOnDay(TimetableData data, string teacherId, int day)
    {
        var t = data.Teachers.FirstOrDefault(x => x.Id == teacherId);
        if (t == null) return false;
        if (t.PreferredFreeDay == day) return false;
        int nHours = data.Constraints.HoursPerDay;
        if (t.UnavailableSlots.Count(s => s.Day == day && s.Hour < nHours) >= nHours) return false;
        return true;
    }

    private static void RunRelaxationSimulation(TimetableData data, TimetableSolver solver, DiagnosticReport report, CancellationToken cancellationToken = default)
    {
        try
        {
            if (cancellationToken.IsCancellationRequested) return;

            // 1. Simülasyon: Öğretmen Boş Gün Tercihleri Tek Tek Esnetilirse (Öncelikli Darboğaz Kontrolü)
            for (int i = 0; i < data.Teachers.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested) return;
                var teacher = data.Teachers[i];
                if (teacher.PreferredFreeDay < 0 && teacher.FlexibleFreeDaysCount <= 0) continue;

                var clone = CloneData(data);
                clone.Constraints.SolverTimeoutSeconds = 4;
                clone.Teachers[i].PreferredFreeDay = -1;
                clone.Teachers[i].FlexibleFreeDaysCount = 0;
                var res = solver.Solve(clone, enableDiagnostic: false, cancellationToken: cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (res.Success)
                {
                    string freeDayDesc = teacher.PreferredFreeDay >= 0 ? $"{teacher.PreferredFreeDayName} Boş Günü" : "Esnek Boş Gün";
                    report.KeyBottleneck = $"{teacher.Name} öğretmeninin {freeDayDesc} tercihi";
                    report.Guidance = new AdvisorGuidance
                    {
                        Title = $"Kritik Düğüm Noktası: {teacher.Name} ({freeDayDesc})",
                        ConflictReason = $"Yalnızca {teacher.Name} öğretmeninin {freeDayDesc} tercihi kaldırıldığında programın derhal çözüldüğü ve sıfır çakışmayla dağıtıldığı tespit edildi. Bu öğretmenin haftalık ders yükü veya branşındaki diğer sınıflarla olan bağı mevcut boş günle çelişmektedir.",
                        Recommendation = $"Öğretmen kısıtlamalarında {teacher.Name} öğretmeninin boş gününü başka bir günle değiştirin veya 'Yok' yapın.",
                        ActionType = AdvisorActionType.ChangeTeacherFreeDay,
                        TargetTeacherName = teacher.Name,
                        ActionButtonText = $"🪄 {teacher.Name} Boş Gününü Kaldır ve Dağıt"
                    };
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "HATA",
                        Title = report.Guidance.Title,
                        Description = report.Guidance.ConflictReason,
                        Recommendation = report.Guidance.Recommendation
                    });
                    return;
                }
            }

            // 2. Simülasyon: Ardışık Boşluk Sınırı (Peş Peşe Boşluk) Esnetilirse (Yalnızca mevcut kural 2 saatten sıkıysa veya öncelik > %80 ise)
            if (cancellationToken.IsCancellationRequested) return;
            int curGaps = data.Constraints.MaxConsecutiveGaps;
            int curGapWeight = data.Constraints.MaxConsecutiveGapsWeight;
            if (curGaps < 2 || curGapWeight > 80)
            {
                var clone = CloneData(data);
                clone.Constraints.SolverTimeoutSeconds = 4;
                clone.Constraints.MaxConsecutiveGaps = 2;
                clone.Constraints.MaxConsecutiveGapsWeight = 80;
                var res = solver.Solve(clone, enableDiagnostic: false, cancellationToken: cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (res.Success)
                {
                    string weightStr = curGapWeight >= 100 ? "%100 (Zorunlu)" : $"%{curGapWeight}";
                    report.KeyBottleneck = "Ardışık Boşluk Sınırı (Peş Peşe Boşluk Kısıtı)";
                    report.Guidance = new AdvisorGuidance
                    {
                        Title = $"Ardışık Boşluk Sınırı ({weightStr}) Darboğazı",
                        ConflictReason = $"Öğretmenler için belirlenen 'En fazla {curGaps} saat peş peşe boşluk' kuralı ({weightStr}) mevcut haftalık ders yükü ve kadroyla birlikte dağıtımı zorlaştırmaktadır.",
                        Recommendation = "Genel kurallarda 'Ardışık Boşluk Sınırı' kuralını 'En fazla 2 saat' yapıp önceliğini '%80' seviyesine getirirseniz dağıtım başarıyla yapılacaktır.",
                        ActionType = AdvisorActionType.RelaxConsecutiveGaps,
                        RecommendedValue = 2,
                        ActionButtonText = "🪄 Boşluk Sınırını 2 Saat / %80 Yap ve Dağıt"
                    };
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "UYARI",
                        Title = report.Guidance.Title,
                        Description = report.Guidance.ConflictReason,
                        Recommendation = report.Guidance.Recommendation
                    });
                    return;
                }
            }

            // 3. Simülasyon: İlk ve Son Saate Yayma (Geniş Gün) Kuralı Esnetilirse
            if (cancellationToken.IsCancellationRequested) return;
            bool hasFullDaySpread = data.Constraints.KeepTeachersAtSchoolFullDay || data.Teachers.Any(t => t.KeepAtSchoolFullDay);
            if (hasFullDaySpread && data.Constraints.SpreadFullDayWeight >= 80)
            {
                var clone = CloneData(data);
                clone.Constraints.SolverTimeoutSeconds = 4;
                clone.Constraints.SpreadFullDayWeight = 50;
                var res = solver.Solve(clone, enableDiagnostic: false, cancellationToken: cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (res.Success)
                {
                    report.KeyBottleneck = "İlk ve Son Saate Yayma (Geniş Gün) Kuralı";
                    report.Guidance = new AdvisorGuidance
                    {
                        Title = "Geniş Gün (İlk ve Son Saate Yayma) Çakışması",
                        ConflictReason = "Öğretmenleri ilk ve son saate yayarak gün boyu okulda tutma kuralı yüksek öncelikle uygulandığı için sınıf dersleri sıkışmakta ve dağıtım kilitlenmektedir.",
                        Recommendation = "İlk ve son saate yayma kuralını '%50 Esnek' düzeyine çekerek ders dağıtımının tamamlanmasını sağlayabilirsiniz. Sistem yine de mümkün olan her günde öğretmenleri ilk ve son saatlere yerleştirmeye öncelik verecektir.",
                        ActionType = AdvisorActionType.RelaxFullDaySpread,
                        RecommendedValue = 50,
                        ActionButtonText = "🪄 İlk/Son Saate Yaymayı %50 Esnet ve Dağıt"
                    };
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "UYARI",
                        Title = report.Guidance.Title,
                        Description = report.Guidance.ConflictReason,
                        Recommendation = report.Guidance.Recommendation
                    });
                    return;
                }
            }

            // 4. Simülasyon: Sınıfların Günlük Ders Dağılım Dengesi Esnetilirse
            if (cancellationToken.IsCancellationRequested) return;
            if (data.Constraints.EnforceClassDailyBalance && data.Constraints.ClassDailyBalanceWeight == 100)
            {
                var clone = CloneData(data);
                clone.Constraints.SolverTimeoutSeconds = 4;
                clone.Constraints.ClassDailyBalanceWeight = 80;
                var res = solver.Solve(clone, enableDiagnostic: false, cancellationToken: cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (res.Success)
                {
                    report.KeyBottleneck = "Sınıf Günlük Ders Dengesi";
                    report.Guidance = new AdvisorGuidance
                    {
                        Title = "Sınıf Günlük Ders Dengesi Katılığı",
                        ConflictReason = "Sınıfların her gün tam eşit saat ders alması kuralı (%100 Zorunlu) öğretmenlerin boş günleri ve blok derslerle kilitlenmeye yol açmaktadır.",
                        Recommendation = "Sınıf günlük ders dengesini '%80 Yüksek Öncelik' seviyesine esnettiğinizde dağıtım sorunsuz tamamlanacaktır.",
                        ActionType = AdvisorActionType.RelaxClassDailyBalance,
                        RecommendedValue = 80,
                        ActionButtonText = "🪄 Sınıf Günlük Dengesini %80 Esnet ve Dağıt"
                    };
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "UYARI",
                        Title = report.Guidance.Title,
                        Description = report.Guidance.ConflictReason,
                        Recommendation = report.Guidance.Recommendation
                    });
                    return;
                }
            }

            // 4.1. Simülasyon: Esnek Boş Gün Talepleri (FlexibleFreeDays) Toplu Olarak Esnetilirse
            if (cancellationToken.IsCancellationRequested) return;
            var flexibleTeachers = data.Teachers.Where(t => t.FlexibleFreeDaysCount > 0).ToList();
            if (flexibleTeachers.Count > 1)
            {
                var clone = CloneData(data);
                clone.Constraints.SolverTimeoutSeconds = 8;
                foreach (var t in clone.Teachers) t.FlexibleFreeDaysCount = 0;
                var res = solver.Solve(clone, enableDiagnostic: false, cancellationToken: cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (res.Success)
                {
                    report.KeyBottleneck = "Esnek Boş Gün Talepleri Yoğunluğu";
                    report.Guidance = new AdvisorGuidance
                    {
                        Title = "Esnek Boş Gün Talepleri Yoğunluğu",
                        ConflictReason = $"{flexibleTeachers.Count} öğretmenin aynı anda haftada 1 veya daha fazla gün boş talep etmesi ders programını sıkıştırmaktadır.",
                        Recommendation = "Bazı öğretmenlerin esnek boş gün taleplerini esnettiğinizde veya dağıtım süresini artırdığınızda program başarıyla çözülecektir.",
                        ActionType = AdvisorActionType.None,
                        ActionButtonText = "Kısıtlamalar Penceresini Aç"
                    };
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "UYARI",
                        Title = report.Guidance.Title,
                        Description = report.Guidance.ConflictReason,
                        Recommendation = report.Guidance.Recommendation
                    });
                    return;
                }
            }

            // 5. Simülasyon: Kapalı saatler (UnavailableSlots) gevşetilirse
            if (cancellationToken.IsCancellationRequested) return;
            var hasUnavailableSlots = data.Teachers.Any(t => t.UnavailableSlots.Count > 0);
            if (hasUnavailableSlots)
            {
                var clone = CloneData(data);
                clone.Constraints.SolverTimeoutSeconds = 8;
                foreach (var t in clone.Teachers) t.UnavailableSlots.Clear();
                var res = solver.Solve(clone, enableDiagnostic: false, cancellationToken: cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (res.Success)
                {
                    report.KeyBottleneck = "Kapatılan Saat Kutucukları (UnavailableSlots)";
                    report.Guidance = new AdvisorGuidance
                    {
                        Title = "Kapatılan Saat Kutucukları Darboğazı",
                        ConflictReason = "Öğretmen şablonunda kırmızı ile kapatılan ders saatleri sınıflara ders koyacak açık saat bırakmamaktadır. Saat kutucukları açıldığında dağıtım başarıyla çözülmektedir.",
                        Recommendation = "Kısıtlamalar penceresindeki öğretmen saat şablonunda kapatılan saatleri açarak (yeşil) tekrar deneyin.",
                        ActionType = AdvisorActionType.ClearUnavailableSlots,
                        ActionButtonText = "🪄 Kapalı Saatleri Aç ve Dağıt"
                    };
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "HATA",
                        Title = report.Guidance.Title,
                        Description = report.Guidance.ConflictReason,
                        Recommendation = report.Guidance.Recommendation
                    });
                    return;
                }
            }

            // 6. Simülasyon: Sınıf boş saat yasağı
            if (cancellationToken.IsCancellationRequested) return;
            if (!data.Constraints.AllowClassGaps)
            {
                var clone = CloneData(data);
                clone.Constraints.SolverTimeoutSeconds = 4;
                clone.Constraints.AllowClassGaps = true;
                var res = solver.Solve(clone, enableDiagnostic: false, cancellationToken: cancellationToken);
                if (cancellationToken.IsCancellationRequested) return;
                if (res.Success)
                {
                    report.Guidance = new AdvisorGuidance
                    {
                        Title = "Sınıf Kesintisiz Ders Kuralı",
                        ConflictReason = "Sınıfların hiçbir ara boşluğu olmaması kuralı mevcut öğretmen kısıtlamalarıyla uyuşmamaktadır.",
                        Recommendation = "Genel Kurallar sekmesinde 'Sınıflarda boş saat yasağı' işaretini kaldırıp deneyebilirsiniz.",
                        ActionType = AdvisorActionType.None,
                        ActionButtonText = "Kısıtlamalar Penceresini Aç"
                    };
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Severity = "UYARI",
                        Title = report.Guidance.Title,
                        Description = report.Guidance.ConflictReason,
                        Recommendation = report.Guidance.Recommendation
                    });
                    return;
                }
            }

            // Varsayılan Rehberlik (Tüm simülasyonlar tek başına yetmediyse)
            report.Guidance = new AdvisorGuidance
            {
                Title = "Genel Kısıtlama Yoğunluğu",
                ConflictReason = "Girdiğiniz birden fazla kural ve kısıtlama aynı anda sağlandığında çözüm kümesi boş kalmaktadır.",
                Recommendation = "Ardışık boşluk sınırını 2 saat yaparak ve kısıtlama önem oranlarını %80 düzeyine esneterek tekrar dağıtmayı deneyebilirsiniz.",
                ActionType = AdvisorActionType.RelaxConsecutiveGaps,
                RecommendedValue = 2,
                ActionButtonText = "🪄 Boşluk Sınırını 2 Saat Yap ve Dağıt"
            };
        }
        catch { }
    }

    private static TimetableData CloneData(TimetableData data)
    {
        string json = JsonSerializer.Serialize(data);
        return JsonSerializer.Deserialize<TimetableData>(json)!;
    }

    private static void BuildReportText(DiagnosticReport report, TimetableData data)
    {
        var sb = new StringBuilder();
        if (report.Issues.Count == 0)
        {
            sb.AppendLine("✓ Yapılan matematiksel analizde belirgin bir çakışma veya kapasite aşımı tespit edilmedi.");
            sb.AppendLine("Öneri: Çözücü zaman aşımını (Timeout) biraz artırarak '⚡ Otomatik Dağıt' butonunu tekrar çalıştırabilirsiniz.");
            report.FullReportText = sb.ToString();
            return;
        }

        sb.AppendLine("📋 AKILLI KISITLAMA VE ÇAKIŞMA TEŞHİS RAPORU");
        sb.AppendLine("==================================================================");
        sb.AppendLine($"Tespit edilen çakışma sayısı: {report.Issues.Count}\n");

        for (int i = 0; i < report.Issues.Count; i++)
        {
            var issue = report.Issues[i];
            sb.AppendLine($"[HATA {i + 1}] {issue.Title}");
            sb.AppendLine($"• Neden: {issue.Description}");
            sb.AppendLine($"• Çözüm Önerisi:\n  {issue.Recommendation}\n");
        }

        report.FullReportText = sb.ToString();
    }
}
