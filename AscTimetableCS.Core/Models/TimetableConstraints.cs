namespace AscTimetableCS.Core.Models;

public class TimetableConstraints
{
    public int DaysPerWeek { get; set; } = 5; // Pazartesi - Cuma
    public int HoursPerDay { get; set; } = 7; // Günde 7 ders saati (MEB standardı)

    // ÖZEL TALEP KURALI:
    // Öğretmenler için gün içindeki dersler arasında peş peşe en fazla kaç saat boşluk olabilir?
    // Varsayılan: 1 (Yani 1 saatlik tek boşluk serbest, ama 2 saat üst üste boşluk YASAK!)
    public int MaxConsecutiveGaps { get; set; } = 1;
    public int MaxTotalGapsPerDay { get; set; } = 1;
    public int MaxGapsPerWeek { get; set; } = 6;
    public bool AllowClassGaps { get; set; } = false; // Sınıflarda boşluk/pencere yasağı
    public bool PreferHardLessonsInMorning { get; set; } = true; // Matematik/Fen ilk 4 saatte
    public bool SpreadLessonsOverDays { get; set; } = true;
    public int SolverTimeoutSeconds { get; set; } = 30;

    // aSc GELİŞMİŞ KISITLAMA STANDARTLARI:
    // 1. Öğretmen okula geliyorsa en az 2 saat ders alsın (1 saat için okula gelmeme)
    public bool EnforceTeacherMinDailyLessons { get; set; } = true;
    public int TeacherMinDailyLessons { get; set; } = 3;

    // 2. Öğretmen haftalık maksimum gün sayısı (ders yükü az olanları 3-4 güne toplama)
    public bool EnforceTeacherMaxDaysPerWeek { get; set; } = true;

    // 3. Sınıfların günlük ders saatini dengeli tutma (Örn: 35 saat haftalık / 5 gün = her gün tam 7 saat)
    public bool EnforceClassDailyBalance { get; set; } = true;

    // 4. Sınıflarda aynı güne aşırı zor ders yığılmasını engelleme (Günde maks 4 saat ağır ders)
    public bool PreventHeavyDaysForClasses { get; set; } = true;
    public int MaxHeavyHoursPerDay { get; set; } = 4;

    // 5. Aynı dersin blokları arasına en az 1 gün boşluk koyma (Pazartesi ve Salı yerine Pazartesi ve Perşembe)
    public bool EnforceMinDaySpanBetweenBlocks { get; set; } = true;

    // 6. Beden Eğitimi dersinden hemen sonraki saate ağır odaklanma gerektiren derslerin konulmasını önleme
    public bool ProtectPostPhysicalEducation { get; set; } = true;

    // ÖZEL KURAL: ÖĞRETMENLERİ İLK VE SON DERS SAATİNE YAYARAK GÜN BOYU OKULDA TUTMA (GENİŞ GÜN)
    // Ders yükü yeten öğretmenlerde ilk ve son saat doldurulup araya boşluk verilir, okulda kalış süresi artırılır.
    public bool KeepTeachersAtSchoolFullDay { get; set; } = false;
    public int SpreadFullDayWeight { get; set; } = 80; // 100 (%100 Zorunlu), 80 (%80 Yüksek), 50 (%50 Esnek), 0 (Kapalı)
    public int FreeDayWeight { get; set; } = 100; // 100 (%100 Kesin Zorunlu), 90 (%90 Yüksek Öncelikli), 70 (%70 Esnek Tercih), 0 (Kapalı)

    // KISITLAMA UYGULANABİLİRLİK / ÖNEM DERECELERİ (%) (100: Sert kural, 80: Yüksek öncelik, 50: Esnek, 0: Devre dışı)
    public int MaxConsecutiveGapsWeight { get; set; } = 100;
    public int ClassDailyBalanceWeight { get; set; } = 100;
    public int TeacherMinDailyLessonsWeight { get; set; } = 80;
    public int PreferHardLessonsWeight { get; set; } = 80;
    public int ProtectPostPEWeight { get; set; } = 80;

    // 7. ÖĞRETMEN GÜNLÜK DERS YÜKÜ ADALETİ (Dengeli Gün Kısıtı - Varsayılan: Kapalı)
    public bool EnforceTeacherDailyBalance { get; set; } = false;
    public int MaxTeacherDailyVariance { get; set; } = 2; // Günler arası maksimum saat farkı
    public int TeacherDailyBalanceWeight { get; set; } = 80;

    // 8. SINIFLARDA PEŞ PEŞE AĞIR DERS SINIRI (Zihinsel Yorgunluk Koruması - Varsayılan: Kapalı)
    public bool PreventConsecutiveHeavyLessons { get; set; } = false;
    public int MaxConsecutiveHeavyLessons { get; set; } = 2; // Peş peşe en fazla 2 saat ağır ders
    public int ConsecutiveHeavyLessonsWeight { get; set; } = 80;

    // 9. SABİT / SENKRONİZE DERS KISITI (Rehberlik, Sosyal Etkinlik vb. - Varsayılan: Kapalı)
    public bool SynchronizeSpecificSubject { get; set; } = false;
    public string SynchronizedSubjectName { get; set; } = "Rehberlik";
    public int SynchronizedDay { get; set; } = -1; // -1: Otomatik ortak gün, 0: Pazartesi ... 4: Cuma
    public int SynchronizedHour { get; set; } = -1; // -1: Otomatik ortak saat, 0..6
    public int SynchronizeSubjectWeight { get; set; } = 100;

    // 10. AYNI SINIFA ÜST ÜSTE FARKLI DERS/BLOK VERME ENGELİ (Varsayılan: Açık, %80)
    // Bir öğretmenin aynı sınıfa art arda farklı dersler/bloklar vermesini engeller
    // (Örn: 2 saat Matematik dersinin hemen ardından aynı sınıfla 2 saat Matematik Uygulamaları olmasını önler)
    public bool PreventConsecutiveSameClassLessons { get; set; } = true;
    public int ConsecutiveSameClassLessonsWeight { get; set; } = 80;
}
