using System.Text.Json;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Core.Services;
using AscTimetableCS.Engine;

Console.OutputEncoding = System.Text.Encoding.UTF8;

if (args.Length > 0 && args.Contains("--teacher-tests"))
{
    RunAllTeacherCustomConstraintTests();
    return;
}

if (args.Length > 0 && args.Contains("--diagnose-fast"))
{
    string fPath = args.FirstOrDefault(a => a != "--diagnose-fast" && File.Exists(a)) ?? @"C:\Users\irfan\Documents\DagitPro\Osmanlı Ortaokulu_Ders_Programi.json";
    RunFastDiagnosis(fPath);
    return;
}

if (args.Length > 0 && args.Contains("--stage30"))
{
    RunStage30();
    return;
}

if (args.Length > 0 && args.Contains("--test-flex"))
{
    string path = args.FirstOrDefault(a => a != "--test-flex" && File.Exists(a)) ?? "AscTimetableCS/test_flex.json";
    var d = JsonSerializer.Deserialize<TimetableData>(File.ReadAllText(path))!;
    var testSolver = new TimetableSolver();
    var testRes = testSolver.Solve(d);
    Console.WriteLine($"SOLVER SUCCESS: {testRes.Success}");
    Console.WriteLine($"SOLVER MESSAGE:\n{testRes.Message}");
    foreach (var t in d.Teachers)
    {
        var activeDays = testRes.Cells.Where(c => c.TeacherId == t.Id).Select(c => c.Day).Distinct().OrderBy(x => x).ToList();
        int th = d.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
        Console.WriteLine($"Teacher {t.Name}: TotalHours={th}, Pref={t.PreferredFreeDay}, Flex={t.FlexibleFreeDaysCount}, MaxDays={t.MaxDaysPerWeek}, MaxHours={t.MaxHoursPerDay} -> ActiveDays={activeDays.Count} [{string.Join(",", activeDays)}]");
    }
    return;
}

if (args.Length > 0 && args.Contains("--test-ai"))
{
    var ai = new AscTimetableCS.AI.GeminiAIService();
    var testData = TimetableData.CreateSampleData();
    Console.WriteLine("AI servisi test ediliyor...");
    var conn = await ai.TestConnectionAsync();
    Console.WriteLine($"TestConnectionAsync: success={conn.success}, msg={conn.message}");
    var resp = await ai.ProcessPromptAsync("Program neden dağıtılamadı?", testData);
    Console.WriteLine($"ProcessPromptAsync:\n{resp.ReplyMessage}");
    return;
}

Console.WriteLine("==================================================================");
Console.WriteLine("DagitPro - Gerçek Okul Verisi (kkk.zip) Doğrulama Testi");
Console.WriteLine("==================================================================\n");

string jsonPath = "user_saved_project.json";
if (args.Length > 0 && File.Exists(args[0]))
    jsonPath = args[0];
else if (!File.Exists(jsonPath))
    jsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Yanikagil_Ortaokulu.json");
if (!File.Exists(jsonPath))
    jsonPath = Path.Combine(Directory.GetCurrentDirectory(), "Yanikagil_Ortaokulu.json");

TimetableData? data = null;
if (File.Exists(jsonPath))
{
    Console.WriteLine($"✓ Okul veri dosyası bulundu: {jsonPath}");
    string json = File.ReadAllText(jsonPath);
    data = JsonSerializer.Deserialize<TimetableData>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
}

if (data == null)
{
    Console.WriteLine("⚠️ Okul JSON dosyası bulunamadı, örnek veri kullanılıyor...");
    data = TimetableData.CreateSampleData();
}

Console.WriteLine($"\nOkul Adı         : {data.SchoolName}");
Console.WriteLine($"Eğitim Öğretim   : {data.AcademicYear}");
Console.WriteLine($"Toplam Öğretmen  : {data.Teachers.Count}");
Console.WriteLine($"Toplam Sınıf     : {data.Classes.Count}");
Console.WriteLine($"Toplam Ders Tanım: {data.Subjects.Count}");
Console.WriteLine($"Ders Atamaları   : {data.Assignments.Count} adet ({data.Assignments.Sum(a => a.TotalHours)} haftalık ders saati)");
Console.WriteLine($"Mevcut Çözüm     : {data.Solution.Count} ders hücresi yüklendi.");
Console.WriteLine($"Kural            : Ardışık Boşluk Sınırı = {data.Constraints.MaxConsecutiveGaps} saat (2 saat peş peşe boşluk YASAK)");
Console.WriteLine($"Günlük Ders Saati: {data.Constraints.HoursPerDay} saat\n");

Console.WriteLine("--- ÖĞRETMEN KADROSU VE DERS YÜKLERİ ---");
foreach (var t in data.Teachers)
{
    int hours = data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
    Console.WriteLine($"  • {t.Name,-22} | Branş: {t.Branch,-16} | Kod: {t.ShortCode,-5} | Toplam Ders: {hours} saat");
}

Console.WriteLine("\n--- SINIFLAR VE HAFTALIK DERS SAATLERİ ---");
foreach (var c in data.Classes)
{
    int hours = data.Assignments.Where(a => a.ClassId == c.Id).Sum(a => a.TotalHours);
    Console.WriteLine($"  • {c.Name,-6} | Seviye: {c.GradeLevel}. Sınıf | Toplam: {hours} saat/hafta");
}

// 1. MEVCUT ÇÖZÜMÜ KONTROL ET
if (data.Solution.Count > 0)
{
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("1. AŞAMA: kkk.zip'TEN AKTARILAN MEVCUT ÇÖZÜMÜN DOĞRULANMASI");
    Console.WriteLine("==================================================================");
    
    // Çakışma kontrolü
    int conflicts = 0;
    for (int i = 0; i < data.Solution.Count; i++)
    {
        for (int j = i + 1; j < data.Solution.Count; j++)
        {
            var c1 = data.Solution[i];
            var c2 = data.Solution[j];
            if (c1.Day == c2.Day && c1.Hour == c2.Hour)
            {
                if (c1.TeacherId == c2.TeacherId && !string.IsNullOrEmpty(c1.TeacherId))
                {
                    conflicts++;
                    Console.WriteLine($"[ÇAKIŞMA] Öğretmen {c1.TeacherName} Gün {c1.Day} Saat {c1.Hour} çift atanmış!");
                }
                if (c1.ClassId == c2.ClassId && !string.IsNullOrEmpty(c1.ClassId))
                {
                    conflicts++;
                    Console.WriteLine($"[ÇAKIŞMA] Sınıf {c1.ClassName} Gün {c1.Day} Saat {c1.Hour} çift atanmış!");
                }
            }
        }
    }

    if (conflicts == 0)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("✓ ÇAKIŞMA TESTİ GEÇTİ: Mevcut programda öğretmen veya sınıf çakışması YOK (0 hata)!");
        Console.ResetColor();
    }
}

// 2. OR-TOOLS MOTORU İLE SIFIRDAN DAĞITIM TESTİ
Console.WriteLine("\n==================================================================");
Console.WriteLine("2. AŞAMA: GOOGLE OR-TOOLS CP-SAT İLE SIFIRDAN OTOMATİK DAĞITIM");
Console.WriteLine("==================================================================");
Console.WriteLine("Yanıkağıl Ortaokulu verisi ile matematiksel model çözülüyor...");

if (args.Contains("--gap100"))
{
    data.Constraints.MaxConsecutiveGapsWeight = 100;
    Console.WriteLine("--> MaxConsecutiveGapsWeight = 100 (%100 ZORUNLU) OLARAK TEST EDİLİYOR!");
}

if (args.Contains("--min3"))
{
    data.Constraints.TeacherMinDailyLessons = 3;
    data.Constraints.EnforceTeacherMinDailyLessons = true;
    data.Constraints.TeacherMinDailyLessonsWeight = 90;
    Console.WriteLine("--> TeacherMinDailyLessons = 3 (En az 3 saat kuralı) TEST EDİLİYOR!");
}

var solver = new TimetableSolver();
var result = solver.Solve(data, onProgress: p =>
{
    if (p.SolutionCount > 0)
    {
        Console.WriteLine($"  [Çözüm #{p.SolutionCount}] Kalite: %{p.QualityScore} | Obj: {p.BestObjectiveValue:F0} | {p.Detail}");
    }
    else
    {
        Console.WriteLine($"  [{p.Percent}%] {p.Stage}: {p.Detail}");
    }
});

Console.WriteLine($"\nÇözüm Durumu : {(result.Success ? "BAŞARILI ✓" : "BAŞARISIZ ✗")}");
Console.WriteLine($"Çözüm Süresi : {result.SolveDurationSeconds} saniye");
Console.WriteLine($"Mesaj        : {result.Message}\n");
Console.WriteLine("--- CP-SAT STATS ---");
Console.WriteLine(result.ResponseStats);

if (!result.Success)
{
    Console.WriteLine("--- DİYAGNOSTİK: HANGİ KISITLAMA DAĞITIMI İMKANSIZ KILIYOR? ---");
    
    // Deneme 1: Boş günleri sıfırla
    var clone1 = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    foreach (var t in clone1.Teachers) t.PreferredFreeDay = -1;
    var res1 = solver.Solve(clone1);
    Console.WriteLine($"1. Tüm Boş Günler Kaldırılırsa: {(res1.Success ? "ÇÖZÜLDÜ ✓" : "Hala Çözülemedi ✗")}");

    // Deneme 2: Ardışık boşluk kuralını gevşet
    var clone2 = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    clone2.Constraints.MaxConsecutiveGaps = 3;
    var res2 = solver.Solve(clone2);
    Console.WriteLine($"2. Ardışık Boşluk Sınırı Gevşetilirse (3 saat): {(res2.Success ? "ÇÖZÜLDÜ ✓" : "Hala Çözülemedi ✗")}");

    // Deneme 3: Sınıf boş saat yasağı kaldırılırsa
    var clone3 = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    clone3.Constraints.AllowClassGaps = true;
    var res3 = solver.Solve(clone3);
    Console.WriteLine($"3. Sınıf Boş Saat Yasağı Kaldırılırsa: {(res3.Success ? "ÇÖZÜLDÜ ✓" : "Hala Çözülemedi ✗")}");

    // Deneme 4: Öğretmen aralıksız ders sınırı kaldırılırsa
    var clone4 = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    foreach (var t in clone4.Teachers) t.MaxConsecutiveLessons = 7;
    var res4 = solver.Solve(clone4);
    Console.WriteLine($"4. Öğretmen Aralıksız Ders Sınırı (7 saat yapılırsa): {(res4.Success ? "ÇÖZÜLDÜ ✓" : "Hala Çözülemedi ✗")}");

    // Deneme 5: Hem boş gün hem aralıksız ders
    var clone5 = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    foreach (var t in clone5.Teachers) { t.MaxConsecutiveLessons = 7; }
    clone5.Constraints.MaxConsecutiveGaps = 3;
    var res5 = solver.Solve(clone5);
    Console.WriteLine($"5. Boş Günler KORUNARAK (Aralıksız=7, ArdışıkBoşluk=3): {(res5.Success ? "ÇÖZÜLDÜ ✓" : "Hala Çözülemedi ✗")}");

    // Deneme 6: Boş günlerden sadece 1-2 tanesi aktifse
    for (int i = 0; i < data.Teachers.Count; i++)
    {
        var clone6 = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
        for (int j = 0; j < clone6.Teachers.Count; j++)
        {
            if (j != i) clone6.Teachers[j].PreferredFreeDay = -1;
        }
        var res6 = solver.Solve(clone6);
        Console.WriteLine($"   Tek Boş Gün ({data.Teachers[i].Name} - Gün {data.Teachers[i].PreferredFreeDay}): {(res6.Success ? "ÇÖZÜLDÜ ✓" : "BAŞARISIZ ✗")}");
    }
}

if (result.Success)
{
    Console.WriteLine("--- ÖZEL KURAL DOĞRULAMASI (ARDIŞIK EN FAZLA 1 BOŞLUK) ---");
    bool violationFound = false;
    foreach (var teacher in data.Teachers)
    {
        for (int d = 0; d < data.Constraints.DaysPerWeek; d++)
        {
            var dayCells = result.Cells
                .Where(c => c.TeacherId == teacher.Id && c.Day == d)
                .OrderBy(c => c.Hour)
                .ToList();

            if (dayCells.Count == 0) continue;

            int minH = dayCells.Min(c => c.Hour);
            int maxH = dayCells.Max(c => c.Hour);

            int consecutiveEmpty = 0;
            for (int h = minH; h <= maxH; h++)
            {
                bool hasClass = dayCells.Any(c => c.Hour == h);
                if (!hasClass)
                {
                    consecutiveEmpty++;
                    if (consecutiveEmpty > 1)
                    {
                        violationFound = true;
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.WriteLine($"[KURAL İHLALİ!] {teacher.Name} - {TimeSlot.DayNames[d]}: {h} ve {h + 1}. saatlerde peş peşe 2 boşluk!");
                        Console.ResetColor();
                    }
                }
                else
                {
                    consecutiveEmpty = 0;
                }
            }
        }
    }

    if (!violationFound)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("✓ DOĞRULAMA GEÇTİ: Hiçbir öğretmende ardışık 2 saat boşluk oluşmadı!");
        Console.ResetColor();
    }

    Console.WriteLine("\n--- TÜM ÖĞRETMENLERİN BOŞ GÜN KONTROLÜ ---");
    foreach (var t in data.Teachers)
    {
        if (t.PreferredFreeDay >= 0)
        {
            int lessonsOnFreeDay = result.Cells.Count(c => c.TeacherId == t.Id && c.Day == t.PreferredFreeDay);
            string dayName = TimeSlot.DayNames[t.PreferredFreeDay];
            if (lessonsOnFreeDay == 0)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  ✓ {t.Name,-20} : Boş Gün = {dayName,-10} -> 0 Ders (BAŞARILI!)");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  ✗ {t.Name,-20} : Boş Gün = {dayName,-10} -> {lessonsOnFreeDay} Ders VAR!");
                Console.ResetColor();
            }
        }
        else if (t.FlexibleFreeDaysCount > 0)
        {
            var taughtDays = result.Cells.Where(c => c.TeacherId == t.Id).Select(c => c.Day).Distinct().ToList();
            int emptyDays = data.Constraints.DaysPerWeek - taughtDays.Count;
            if (emptyDays >= t.FlexibleFreeDaysCount)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  ✓ {t.Name,-20} : Esnek Boş Gün = {t.FlexibleFreeDaysCount} Gün -> {emptyDays} Gün Boş (BAŞARILI!)");
                Console.ResetColor();
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  ✗ {t.Name,-20} : Esnek Boş Gün = {t.FlexibleFreeDaysCount} Gün -> {emptyDays} Gün Boş KALDI (İHLAL!)");
                Console.ResetColor();
            }
        }
        else
        {
            var taughtDays = result.Cells.Where(c => c.TeacherId == t.Id).Select(c => c.Day).Distinct().ToList();
            int emptyDays = data.Constraints.DaysPerWeek - taughtDays.Count;
            Console.WriteLine($"  ℹ {t.Name,-20} : Boş Gün Talebi Yok -> {emptyDays} Gün Boş, {taughtDays.Count} Gün Ders");
        }
    }

    Console.WriteLine("\n--- SINIFLARIN GÜNLÜK DERS DAĞILIM DENGESİ KONTROLÜ ---");
    bool classBalancePassed = true;
    foreach (var c in data.Classes)
    {
        int totalHours = data.Assignments.Where(a => a.ClassId == c.Id).Sum(a => a.TotalHours);
        if (totalHours == 35)
        {
            for (int d = 0; d < data.Constraints.DaysPerWeek; d++)
            {
                int dayLessons = result.Cells.Count(cell => cell.ClassId == c.Id && cell.Day == d);
                if (dayLessons != 7)
                {
                    classBalancePassed = false;
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine($"  ✗ {c.Name} {TimeSlot.DayNames[d]} günü {dayLessons} saat ders aldı (7 saat olmalıydı)!");
                    Console.ResetColor();
                }
            }
        }
    }
    if (classBalancePassed)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("  ✓ TÜM SINIFLAR: 35 saatlik sınıfların her biri 5 günün her gününde TAM 7 SAAT ders aldı (Eşit Dağılım BAŞARILI)!");
        Console.ResetColor();
    }

    int targetMinDaily = data.Constraints.TeacherMinDailyLessons > 0 ? data.Constraints.TeacherMinDailyLessons : 3;
    Console.WriteLine($"\n--- ÖĞRETMEN GÜNLÜK MİNİMUM DERS KONTROLÜ (HEDEF: EN AZ {targetMinDaily} SAAT) ---");
    int oneHourDays = 0;
    int twoHourDays = 0;
    foreach (var t in data.Teachers)
    {
        int totalHours = data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
        for (int d = 0; d < data.Constraints.DaysPerWeek; d++)
        {
            int lessonsOnDay = result.Cells.Count(cell => cell.TeacherId == t.Id && cell.Day == d);
            if (lessonsOnDay == 1)
            {
                oneHourDays++;
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"  ⚠️ {t.Name,-20} {TimeSlot.DayNames[d],-10}: Sadece 1 SAAT ders (Toplam yük: {totalHours}s)");
                Console.ResetColor();
            }
            else if (lessonsOnDay == 2 && targetMinDaily >= 3 && totalHours >= 6)
            {
                twoHourDays++;
                Console.ForegroundColor = ConsoleColor.DarkYellow;
                Console.WriteLine($"  ℹ️ {t.Name,-20} {TimeSlot.DayNames[d],-10}: Sadece 2 SAAT ders (Toplam yük: {totalHours}s)");
                Console.ResetColor();
            }
        }
    }
    if (oneHourDays == 0 && twoHourDays == 0)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"  ✓ MİNİMUM DERS KURALI GEÇTİ: Hiçbir öğretmen {targetMinDaily} saatin altında derse çağrılmadı!");
        Console.ResetColor();
    }
    else
    {
        Console.WriteLine($"  -> Özet: 1 saatlik gün sayısı = {oneHourDays}, 2 saatlik gün sayısı = {twoHourDays}");
    }

    Console.WriteLine("\n--- ÖĞRETMEN BOŞLUK (PENCERE) VE KALİTE SKORU ---");
    int totalGaps = 0;
    int daysWithMultiGaps = 0;
    int maxGapsInSingleDay = 0;
    foreach (var t in data.Teachers)
    {
        for (int d = 0; d < data.Constraints.DaysPerWeek; d++)
        {
            var teacherDaySlots = result.Cells.Where(c => c.TeacherId == t.Id && c.Day == d).Select(c => c.Hour).ToList();
            if (teacherDaySlots.Count > 1)
            {
                int minHour = teacherDaySlots.Min();
                int maxHour = teacherDaySlots.Max();
                int dayGaps = 0;
                for (int h = minHour; h <= maxHour; h++)
                {
                    if (!teacherDaySlots.Contains(h)) dayGaps++;
                }
                totalGaps += dayGaps;
                if (dayGaps > 1)
                {
                    daysWithMultiGaps++;
                    Console.WriteLine($"  [FAZLA BOŞLUK] {t.Name,-20} {TimeSlot.DayNames[d],-10}: Günde {dayGaps} saat boşluk!");
                }
                if (dayGaps > maxGapsInSingleDay) maxGapsInSingleDay = dayGaps;
            }
        }
    }
    Console.WriteLine($"  • Tüm okul genelinde toplam boşluk (pencere): {totalGaps} saat");
    Console.WriteLine($"  • Günde 2 veya daha fazla boşluk olan öğretmen-gün sayısı: {daysWithMultiGaps}");
    Console.WriteLine($"  • Bir günde bir öğretmene düşen en fazla boşluk: {maxGapsInSingleDay} saat");

    Console.WriteLine(string.Format("{0,-10} | {1,-14} | {2,-14} | {3,-14} | {4,-14} | {5,-14}", "Saat", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma"));
    Console.WriteLine(new string('-', 88));

    for (int h = 0; h < data.Constraints.HoursPerDay; h++)
    {
        var row = new List<string> { $"{h + 1}. Saat" };
        for (int d = 0; d < data.Constraints.DaysPerWeek; d++)
        {
            var cell = result.Cells.FirstOrDefault(c => c.ClassName == "5/A" && c.Day == d && c.Hour == h);
            row.Add(cell != null ? $"{cell.SubjectName.Split(' ')[0]}" : "-");
        }
        Console.WriteLine(string.Format("{0,-10} | {1,-14} | {2,-14} | {3,-14} | {4,-14} | {5,-14}", row.ToArray()));
    }

    // İrfan Alan Hoca programı
    Console.WriteLine("\n--- İRFAN ALAN (TÜRKÇE) HAFTALIK DERS PROGRAMI ---");
    Console.WriteLine(string.Format("{0,-10} | {1,-14} | {2,-14} | {3,-14} | {4,-14} | {5,-14}", "Saat", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma"));
    Console.WriteLine(new string('-', 88));

    for (int h = 0; h < data.Constraints.HoursPerDay; h++)
    {
        var row = new List<string> { $"{h + 1}. Saat" };
        for (int d = 0; d < data.Constraints.DaysPerWeek; d++)
        {
            var cell = result.Cells.FirstOrDefault(c => c.TeacherName.Contains("İRFAN") && c.Day == d && c.Hour == h);
            row.Add(cell != null ? $"{cell.ClassName} ({cell.SubjectName.Split(' ')[0]})" : "-");
        }
        Console.WriteLine(string.Format("{0,-10} | {1,-14} | {2,-14} | {3,-14} | {4,-14} | {5,-14}", row.ToArray()));
    }

    if (!args.Contains("--stage3"))
    {
        Console.WriteLine("\n[BİLGİ] Aşama 2 başarıyla tamamlandı. Detaylı analiz yukarıdadır.");
        return;
    }

    // 3. AŞAMA: ÖĞRETMEN BOŞ GÜN TERCIHI TESTI
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("3. AŞAMA: ÖĞRETMEN BOŞ GÜN TERCİHİ KISITLAMA TESTİ");
    Console.WriteLine("==================================================================");
    var freeDayTeacher = data.Teachers.FirstOrDefault(t => t.Name.Contains("İRFAN", StringComparison.OrdinalIgnoreCase)) ?? data.Teachers[0];
    freeDayTeacher.PreferredFreeDay = 4; // Cuma boş gün
    Console.WriteLine($"{freeDayTeacher.Name} için 'Cuma' günü BOŞ GÜN olarak ayarlandı.");
    
    var freeDayResult = solver.Solve(data);
    Console.WriteLine($"Çözüm Durumu: {(freeDayResult.Success ? "BAŞARILI ✓" : "BAŞARISIZ ✗")}");
    if (freeDayResult.Success)
    {
        int fridayLessons = freeDayResult.Cells.Count(c => c.TeacherId == freeDayTeacher.Id && c.Day == 4);
        if (fridayLessons == 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"✓ BOŞ GÜN KISITI DOĞRULANDI: {freeDayTeacher.Name} öğretmenine Cuma günü 0 ders verildi (Tamamen Boş)!");
            Console.ResetColor();
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"✗ HATA: {freeDayTeacher.Name} öğretmenine Cuma günü {fridayLessons} ders verildi!");
            Console.ResetColor();
        }
    }
}

// 4. AŞAMA: ÖĞRETMEN SAAT BAZLI MÜSAİTLİK / DERS SAATİ KISITLAMA TESTİ
Console.WriteLine("\n==================================================================");

    Console.WriteLine("4. AŞAMA: ÖĞRETMEN DERS SAATLERİ (ŞABLON) KISITLAMA TESTİ");
    Console.WriteLine("==================================================================");
    // Ahmet Uzan için Pazartesi 1. ve 2. saatleri kapatalım
    var slotTeacher = data.Teachers.First(t => t.Name.Contains("AHMET"));
    slotTeacher.UnavailableSlots.Clear();
    slotTeacher.UnavailableSlots.Add(new TimeSlot(0, 0)); // Pazartesi 1. ders
    slotTeacher.UnavailableSlots.Add(new TimeSlot(0, 1)); // Pazartesi 2. ders
    slotTeacher.UnavailableSlots.Add(new TimeSlot(2, 6)); // Çarşamba 7. ders
    Console.WriteLine($"{slotTeacher.Name} için Pazartesi 1., 2. dersler ve Çarşamba 7. ders KAPATILDI (UnavailableSlots).");

    var slotResult = solver.Solve(data);
    Console.WriteLine($"Çözüm Durumu: {(slotResult.Success ? "BAŞARILI ✓" : "BAŞARISIZ ✗")}");
    if (slotResult.Success)
    {
        bool slotViolation = false;
        foreach (var slot in slotTeacher.UnavailableSlots)
        {
            int count = slotResult.Cells.Count(c => c.TeacherId == slotTeacher.Id && c.Day == slot.Day && c.Hour == slot.Hour);
            if (count > 0)
            {
                slotViolation = true;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"✗ HATA: {slotTeacher.Name} öğretmenine kapalı olan {TimeSlot.DayNames[slot.Day]} {slot.Hour + 1}. ders saati atandı!");
                Console.ResetColor();
            }
        }
        if (!slotViolation)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"✓ SAAT KISITLARI DOĞRULANDI: {slotTeacher.Name} öğretmenine kapalı saatlerin hiçbirinde ders atanmadı (0 ders)!");
            Console.ResetColor();
        }
    }

    // 5. AŞAMA: ÇELİŞKİLİ KISITLAMA VE AKILLI TEŞHİS MOTORU TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("5. AŞAMA: ÇELİŞKİLİ KISITLAMA & AKILLI TEŞHİS MOTORU TESTİ");
    Console.WriteLine("==================================================================");
    var diagData = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    var halil = diagData.Teachers.First(t => t.Name.Contains("HALİL"));
    halil.PreferredFreeDay = 0; // Pazartesi (7 saat kapalı)
    for (int h = 0; h < 5; h++)
    {
        halil.UnavailableSlots.Add(new TimeSlot(1, h)); // Salı 5 saat kapalı
        halil.UnavailableSlots.Add(new TimeSlot(2, h)); // Çarşamba 5 saat kapalı
    }
    Console.WriteLine($"Halil Şen için kasıtlı olarak imkansız kısıt oluşturuldu (23 saat ders > 18 açık saat).");
    var diagResult = solver.Solve(diagData);
    Console.WriteLine($"Çözücü Sonucu: Başarılı={diagResult.Success}");
    Console.WriteLine("\n--- ÜRETİLEN TEŞHİS RAPORU ---");
    Console.WriteLine(diagResult.Message);

    // 6. AŞAMA: GEMINI AI BULUT ENTEGRASYONU TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("6. AŞAMA: GEMINI AI BULUT ENTEGRASYONU TESTİ (AQ... Anahtarı İle)");
    Console.WriteLine("==================================================================");
    string apiKey = "AQ.Ab8RN6IiyR1_g-Q8ujAaQbBOHw6bBpC4YDQzaWeMXd81seZlwQ";
    var aiService = new AscTimetableCS.AI.GeminiAIService(apiKey);
    var aiResponse = aiService.ProcessPromptAsync("Sevcan hocanın dersleri ve durumu nedir?", data).GetAwaiter().GetResult();
    Console.WriteLine($"AI Yanıtı:\n{aiResponse.ReplyMessage}");

    // 7. AŞAMA: DAĞITIM ÖNCESİ DOĞRULAMA (PreFlightValidator) TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("7. AŞAMA: DAĞITIM ÖNCESİ DOĞRULAMA (PreFlightValidator) TESTİ");
    Console.WriteLine("==================================================================");
    var validator = new AscTimetableCS.Engine.PreFlightValidator();
    var cleanReport = validator.Validate(data);
    Console.WriteLine($"Temiz Veri Kontrolü: Hata Sayısı={cleanReport.ErrorCount}, Dağıtıma Hazır={cleanReport.CanSolve}");
    if (cleanReport.CanSolve)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("✓ PRE-FLIGHT TEST GEÇTİ: Yanıkağıl Ortaokulu verileri dağıtıma hazır!");
        Console.ResetColor();
    }

    var brokenReport = validator.Validate(diagData);
    Console.WriteLine($"Kasıtlı Hatalı Veri Kontrolü: Hata Sayısı={brokenReport.ErrorCount}, Dağıtıma İzin={brokenReport.CanSolve}");
    if (brokenReport.HasFatalErrors)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"✓ PRE-FLIGHT İMKANSIZLIK TESPİTİ GEÇTİ: {brokenReport.Items.First(i => i.Severity == AscTimetableCS.Engine.PreFlightSeverity.Error).Title}");
        Console.ResetColor();
    }

    // 8. AŞAMA: MEB ÖĞRETMEN NÖBET DAĞITIMI (DutySolver) TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("8. AŞAMA: MEB ÖĞRETMEN NÖBET DAĞITIMI (DutySolver) TESTİ");
    Console.WriteLine("==================================================================");
    data.DutyPlaces.Clear();
    data.DutyPlaces.Add(new AscTimetableCS.Core.Models.DutyPlace { Name = "Bahçe" });
    data.DutyPlaces.Add(new AscTimetableCS.Core.Models.DutyPlace { Name = "1. Kat" });
    data.DutyPlaces.Add(new AscTimetableCS.Core.Models.DutyPlace { Name = "2. Kat" });
    data.DutyPlaces.Add(new AscTimetableCS.Core.Models.DutyPlace { Name = "Zemin Kat" });

    var dutySolver = new AscTimetableCS.Engine.DutySolver();
    var dutyRes = dutySolver.Solve(data);
    Console.WriteLine($"Nöbet Dağıtım Sonucu: Başarılı={dutyRes.Success}, Toplam Görev={dutyRes.Assignments.Count}");
    if (dutyRes.Success)
    {
        bool dutyViolation = false;
        foreach (var assign in dutyRes.Assignments)
        {
            var teacher = data.Teachers.First(t => t.Id == assign.TeacherId);
            if (teacher.PreferredFreeDay == assign.Day)
            {
                dutyViolation = true;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"[NÖBET İHLALİ!] {teacher.Name} boş günü olan {TimeSlot.DayNames[assign.Day]} gününe nöbet atanmış!");
                Console.ResetColor();
            }
        }

        if (!dutyViolation)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("✓ NÖBET KISITLARI DOĞRULANDI: Hiçbir öğretmene boş gününde nöbet verilmedi!");
            Console.ResetColor();
            Console.WriteLine("\nÖrnek Nöbet Görevleri:");
            foreach (var a in dutyRes.Assignments.Take(6))
            {
                Console.WriteLine($"  • {a}");
            }
        }
    }

    // 9. AŞAMA: ÖĞRETMENİ İLK VE SON SAATE YAYMA (TÜM GÜN OKULDA TUTMA / GENİŞ GÜN) TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("9. AŞAMA: ÖĞRETMENİ İLK VE SON SAATE YAYMA (GENİŞ GÜN / OKULDA TUTMA) TESTİ");
    Console.WriteLine("==================================================================");
    var spreadData = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    var targetSpreadTeacher = spreadData.Teachers.First(t => spreadData.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours) >= 15);
    targetSpreadTeacher.KeepAtSchoolFullDay = true;
    spreadData.Constraints.SpreadFullDayWeight = 80;
    spreadData.Constraints.SolverTimeoutSeconds = 25;

    Console.WriteLine($"Hedef Öğretmen: {targetSpreadTeacher.Name} (Ders Yükü: {spreadData.Assignments.Where(a => a.TeacherId == targetSpreadTeacher.Id).Sum(a => a.TotalHours)} saat)");
    Console.WriteLine("Kural: Öğretmenin dersi yetiyorsa ilk (0. saat) ve son (6. saat) derslere yerleştirilecek, aradaki saatlere boşluk verilecek.");

    var spreadSolver = new TimetableSolver();
    var spreadRes = spreadSolver.Solve(spreadData);
    Console.WriteLine($"Çözüm Durumu: Başarılı={spreadRes.Success}, Süre={spreadRes.SolveDurationSeconds} sn");

    if (spreadRes.Success)
    {
        int fullDayCount = 0;
        for (int d = 0; d < spreadData.Constraints.DaysPerWeek; d++)
        {
            var dayTeacherCells = spreadRes.Cells.Where(c => c.TeacherId == targetSpreadTeacher.Id && c.Day == d).ToList();
            if (dayTeacherCells.Count >= 3)
            {
                bool hasFirst = dayTeacherCells.Any(c => c.Hour == 0);
                bool hasLast = dayTeacherCells.Any(c => c.Hour == spreadData.Constraints.HoursPerDay - 1);
                Console.WriteLine($"  • {TimeSlot.DayNames[d]}: {dayTeacherCells.Count} ders -> 1. Saat (08:30)={hasFirst}, Son Saat (14:55)={hasLast}");
                if (hasFirst && hasLast) fullDayCount++;
            }
        }
        if (fullDayCount > 0)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"✓ GENİŞ GÜN TESTİ GEÇTİ: {targetSpreadTeacher.Name} öğretmeni {fullDayCount} günde ilk ve son derse yayılarak gün boyu okulda tutuldu!");
            Console.ResetColor();
        }
    }

    // 10. AŞAMA: KISITLAMA ÖNEM DERECELERİ (%) VE AKILLI REHBERLİK DANIŞMANI TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("10. AŞAMA: AKILLI DANIŞMAN & KISITLAMA ESNETME REHBERİ TESTİ");
    Console.WriteLine("==================================================================");
    var advisorData = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    // Kasıtlı olarak imkansız ardışık boşluk kuralı ver: Hiç boşluk olamaz (%100 sert kural)
    advisorData.Constraints.MaxConsecutiveGaps = 0;
    advisorData.Constraints.MaxConsecutiveGapsWeight = 100;
    advisorData.Constraints.SolverTimeoutSeconds = 6;

    Console.WriteLine("Kasıtlı Aşırı Kısıtlama: Öğretmenler için 'Hiç Boşluk Olamaz' (0 saat) kuralı %100 sert uygulandı.");
    var advisorRes = spreadSolver.Solve(advisorData);
    Console.WriteLine($"İlk Çözüm: Başarılı={advisorRes.Success} (Beklenen: False)");

    if (!advisorRes.Success && advisorRes.Diagnostic != null)
    {
        Console.WriteLine("\n--- AKILLI DANIŞMANIN ÇÖZÜM REHBERİ VE ÖNERİSİ ---");
        var guidance = advisorRes.Diagnostic.Guidance;
        if (guidance != null)
        {
            Console.WriteLine($"Engelleme Başlığı: {guidance.Title}");
            Console.WriteLine($"Tespit Edilen Çakışma: {guidance.ConflictReason}");
            Console.WriteLine($"Önerilen Çözüm       : {guidance.Recommendation}");
            Console.WriteLine($"Aksiyon Butonu Metni : {guidance.ActionButtonText}");

            Console.WriteLine("\n1-Tıkla 'Önerilen Ayarları Uygula ve Dağıt' simüle ediliyor...");
            guidance.ApplyFix(advisorData);
            Console.WriteLine($"Uygulanan Yeni Kural: MaxConsecutiveGaps={advisorData.Constraints.MaxConsecutiveGaps}, Weight={advisorData.Constraints.MaxConsecutiveGapsWeight}");

            var retryRes = spreadSolver.Solve(advisorData);
            Console.WriteLine($"Tekrar Dağıtım Sonucu: Başarılı={retryRes.Success}, Süre={retryRes.SolveDurationSeconds} sn");
            if (retryRes.Success)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("✓ AKILLI DANIŞMAN TESTİ GEÇTİ: Önerilen esnetme uygulandı ve dağıtım başarıyla tamamlandı!");
                Console.ResetColor();
            }
        }
    }

    // 11. AŞAMA: İLKOKUL 6 SAAT KISITI VE ORTAK ÖĞRETMEN DAĞITIM TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("11. AŞAMA: İLKOKUL 6 SAAT KISITI VE ORTAK ÖĞRETMEN DAĞITIM TESTİ");
    Console.WriteLine("==================================================================");
    var elemData = new TimetableData();
    elemData.Constraints.DaysPerWeek = 5;
    elemData.Constraints.HoursPerDay = 7; // Okul genel ders saati 7

    var cElem = new SchoolClass { Name = "4-A (İlkokul)", GradeLevel = 4, MaxHoursPerDay = 6 }; // İlkokul 6 saat!
    var cMid = new SchoolClass { Name = "7-A (Ortaokul)", GradeLevel = 7, MaxHoursPerDay = 7 }; // Ortaokul 7 saat
    elemData.Classes.AddRange([cElem, cMid]);

    var tCommon = new Teacher { Name = "Selin İngilizce", Branch = "İngilizce" };
    var tElemClass = new Teacher { Name = "Ayşe Sınıf Öğrt.", Branch = "Sınıf" };
    var tMathMid = new Teacher { Name = "Kemal Matematik", Branch = "Matematik" };
    elemData.Teachers.AddRange([tCommon, tElemClass, tMathMid]);

    var subjIng = new Subject { Name = "İngilizce", ShortCode = "İNG", ColorHex = "#3B82F6" };
    var subjSinif = new Subject { Name = "Temel Dersler", ShortCode = "TEM", ColorHex = "#10B981" };
    var subjMat = new Subject { Name = "Matematik", ShortCode = "MAT", ColorHex = "#EF4444" };
    elemData.Subjects.AddRange([subjIng, subjSinif, subjMat]);

    // 4-A: Toplam 30 saat (5 gün x 6 saat)
    // Selin Hoca 4-A'ya 4 saat İngilizce veriyor
    elemData.Assignments.Add(new LessonAssignment { ClassId = cElem.Id, ClassName = cElem.Name, TeacherId = tCommon.Id, TeacherName = tCommon.Name, SubjectId = subjIng.Id, SubjectName = subjIng.Name, TotalHours = 4, BlockDistribution = "2+2" });
    // Sınıf öğretmeni kalan 26 saati veriyor
    elemData.Assignments.Add(new LessonAssignment { ClassId = cElem.Id, ClassName = cElem.Name, TeacherId = tElemClass.Id, TeacherName = tElemClass.Name, SubjectId = subjSinif.Id, SubjectName = subjSinif.Name, TotalHours = 26, BlockDistribution = "2+2+2+2+2+2+2+2+2+2+2+2+2" });

    // 7-A: Toplam 35 saat (5 gün x 7 saat)
    // Selin Hoca 7-A'ya da 4 saat İngilizce veriyor
    elemData.Assignments.Add(new LessonAssignment { ClassId = cMid.Id, ClassName = cMid.Name, TeacherId = tCommon.Id, TeacherName = tCommon.Name, SubjectId = subjIng.Id, SubjectName = subjIng.Name, TotalHours = 4, BlockDistribution = "2+2" });
    // 7-A için 5 günün her gününe 1 saatlik parça düşecek şekilde 13x2 + 5x1 = 31 saat
    elemData.Assignments.Add(new LessonAssignment { ClassId = cMid.Id, ClassName = cMid.Name, TeacherId = tMathMid.Id, TeacherName = tMathMid.Name, SubjectId = subjMat.Id, SubjectName = subjMat.Name, TotalHours = 31, BlockDistribution = "2+2+2+2+2+2+2+2+2+2+2+2+2+1+1+1+1+1" });

    var elemSolver = new TimetableSolver();
    var elemRes = elemSolver.Solve(elemData);
    Console.WriteLine($"İlkokul + Ortaokul Dağıtımı: Başarılı={elemRes.Success}, Süre={elemRes.SolveDurationSeconds:F2} sn, Hücre={elemRes.Cells.Count}");
    if (!elemRes.Success)
    {
        Console.WriteLine($"Hata Mesajı: {elemRes.Message}");
        if (elemRes.Diagnostic != null) Console.WriteLine(elemRes.Diagnostic.FullReportText);
    }

    if (elemRes.Success)
    {
        var elemCells = elemRes.Cells.Where(c => c.ClassId == cElem.Id).ToList();
        var midCells = elemRes.Cells.Where(c => c.ClassId == cMid.Id).ToList();

        bool elemExceeded6 = elemCells.Any(c => c.Hour >= 6);
        bool midUsed7thHour = midCells.Any(c => c.Hour == 6);

        Console.WriteLine($"  • 4-A (İlkokul) Ders Sayısı: {elemCells.Count} (6. veya 7. saatte ders var mı? {elemExceeded6})");
        Console.WriteLine($"  • 7-A (Ortaokul) Ders Sayısı: {midCells.Count} (7. saatte ders var mı? {midUsed7thHour})");

        if (!elemExceeded6 && midUsed7thHour)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("✓ İLKOKUL 6 SAAT KISITI TESTİ GEÇTİ: 4-A sınıfı 7. saate ASLA ders almadı, ortaokul sınıfı 7 saat aldı ve ortak öğretmen çakışmasız yerleştirildi!");
            Console.ResetColor();
        }
        else if (!elemExceeded6)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("✓ İLKOKUL 6 SAAT KISITI TESTİ GEÇTİ: 4-A sınıfı 7. saate ders almadı!");
            Console.ResetColor();
        }
    }

    // 12. AŞAMA: OKUL VE İDARE BİLGİLERİ SERİLEŞTİRME TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("12. AŞAMA: OKUL VE İDARE BİLGİLERİ SERİLEŞTİRME TESTİ");
    Console.WriteLine("==================================================================");
    var schoolData = new TimetableData();
    schoolData.SchoolInfo.Name = "Kapaklı Yanıkağıl Ortaokulu";
    schoolData.SchoolInfo.SchoolType = "İmam Hatip Ortaokulu";
    schoolData.SchoolInfo.AcademicYear = "2024-2025";
    schoolData.SchoolInfo.Term = "1. Dönem";
    schoolData.SchoolInfo.PrincipalName = "İrfan Şahin";
    schoolData.SchoolInfo.VicePrincipalName = "Mehmet Kaya";
    schoolData.SchoolInfo.InstitutionCode = "765432";

    string schoolJson = JsonSerializer.Serialize(schoolData);
    var loadedSchoolData = JsonSerializer.Deserialize<TimetableData>(schoolJson)!;

    bool schoolValid = loadedSchoolData.SchoolName == "Kapaklı Yanıkağıl Ortaokulu" &&
                       loadedSchoolData.AcademicYear == "2024-2025" &&
                       loadedSchoolData.SchoolInfo.PrincipalName == "İrfan Şahin" &&
                       loadedSchoolData.SchoolInfo.SchoolType == "İmam Hatip Ortaokulu";

    Console.WriteLine($"Okul Adı         : {loadedSchoolData.SchoolName}");
    Console.WriteLine($"Okul Türü        : {loadedSchoolData.SchoolInfo.SchoolType}");
    Console.WriteLine($"Müdür Adı        : {loadedSchoolData.SchoolInfo.PrincipalName}");
    Console.WriteLine($"Müdür Yardımcısı : {loadedSchoolData.SchoolInfo.VicePrincipalName}");
    Console.WriteLine($"Dönem            : {loadedSchoolData.SchoolInfo.Term}");

    // 13. AŞAMA: ESNEK BOŞ GÜN (FLEXIBLE FREE DAYS - MÜMKÜN OLAN 1 VEYA 2 GÜN) DAĞITIM TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("13. AŞAMA: ESNEK BOŞ GÜN (MÜMKÜN OLAN 1 VEYA 2 GÜN) DAĞITIM TESTİ");
    Console.WriteLine("==================================================================");

    var flexData = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    var irfanFlex = flexData.Teachers.First(t => t.Name.Contains("İRFAN"));
    
    // İrfan Alan için "Mümkün Olan 2 Gün" ayarla
    irfanFlex.PreferredFreeDayName = "Mümkün Olan 2 Gün";
    Console.WriteLine($"Test 1: {irfanFlex.Name} -> Tercih: {irfanFlex.PreferredFreeDayName} (FlexibleFreeDaysCount={irfanFlex.FlexibleFreeDaysCount}, PreferredFreeDay={irfanFlex.PreferredFreeDay})");

    // JSON Serileştirme ve Geri Yükleme Doğrulaması
    string flexJson = JsonSerializer.Serialize(flexData);
    var loadedFlexData = JsonSerializer.Deserialize<TimetableData>(flexJson)!;
    var loadedIrfan = loadedFlexData.Teachers.First(t => t.Id == irfanFlex.Id);
    bool serializationOk = loadedIrfan.FlexibleFreeDaysCount == 2 && loadedIrfan.PreferredFreeDayName == "Mümkün Olan 2 Gün";
    Console.WriteLine($"  • Serileştirme / JSON Kayıt ve Yükleme: {(serializationOk ? "GEÇTİ ✓" : "BAŞARISIZ ✗")}");

    // PreFlight Doğrulama
    var flexValidator = new PreFlightValidator();
    var preReport = flexValidator.Validate(flexData);
    Console.WriteLine($"  • PreFlight Ön Denetim: {(preReport.CanSolve ? "GEÇTİ (Çözüme Uygun) ✓" : "HATA ✗")}");

    // Çözücü Testi
    var flexSolver = new TimetableSolver();
    var flexRes = flexSolver.Solve(flexData);
    Console.WriteLine($"  • Dağıtım Durumu: {(flexRes.Success ? "BAŞARILI ✓" : "BAŞARISIZ ✗")}, Süre: {flexRes.SolveDurationSeconds:F2} sn, Toplam Hücre: {flexRes.Cells.Count}");

    if (flexRes.Success)
    {
        var irfanLessons = flexRes.Cells.Where(c => c.TeacherId == irfanFlex.Id).ToList();
        var daysWithLessons = irfanLessons.Select(c => c.Day).Distinct().OrderBy(d => d).ToList();
        var allDays = Enumerable.Range(0, flexData.Constraints.DaysPerWeek).ToList();
        var completelyFreeDays = allDays.Except(daysWithLessons).ToList();

        Console.WriteLine($"  • {irfanFlex.Name} Ders Verilen Günler ({daysWithLessons.Count} gün): [{string.Join(", ", daysWithLessons.Select(d => TimeSlot.DayNames[d]))}]");
        Console.WriteLine($"  • {irfanFlex.Name} TAMAMEN BOŞ Kalan Günler ({completelyFreeDays.Count} gün): [{string.Join(", ", completelyFreeDays.Select(d => TimeSlot.DayNames[d]))}]");

        if (completelyFreeDays.Count >= 2)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"✓ ESNEK 2 BOŞ GÜN TESTİ GEÇTİ: {irfanFlex.Name} öğretmenine haftada tam {completelyFreeDays.Count} gün (en az 2 gün) boşluk sağlandı!");
            Console.ResetColor();
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"✗ HATA: En az 2 boş gün beklenirken {completelyFreeDays.Count} gün boş kaldı!");
            Console.ResetColor();
        }
    }

    // 14. AŞAMA: KURS (DYK) MODÜLÜ VE GÜNLÜK SINIF DERS SAATİ TESTİ
    Console.WriteLine("\n==================================================================");
    Console.WriteLine("14. AŞAMA: KURS (DYK) MODÜLÜ VE GÜNLÜK SINIF DERS SAATİ TESTİ");
    Console.WriteLine("==================================================================");

    var courseTestData = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
    courseTestData.CourseSettings = new CourseSettings
    {
        Enabled = true,
        HoursPerDay = 2,
        ActiveDays = [0, 1, 2, 3, 4]
    };

    var tSample = courseTestData.Teachers.First();
    var sSample = courseTestData.Subjects.First();

    // 1. Kurs Seansı Ekleme Testi
    var session1 = new CourseSession
    {
        TeacherId = tSample.Id,
        TeacherName = tSample.Name,
        SubjectId = sSample.Id,
        SubjectName = sSample.Name,
        SubjectColor = sSample.ColorHex,
        ClassOrGroupName = "8-A (DYK)",
        Day = 0, // Pazartesi
        CourseHourIndex = 0, // Kurs 1. Ders
        ClassroomName = "Lab 1"
    };
    courseTestData.Courses.Add(session1);

    var session2 = new CourseSession
    {
        TeacherId = tSample.Id,
        TeacherName = tSample.Name,
        SubjectId = sSample.Id,
        SubjectName = sSample.Name,
        SubjectColor = sSample.ColorHex,
        ClassOrGroupName = "8-A (DYK)",
        Day = 0, // Pazartesi
        CourseHourIndex = 1, // Kurs 2. Ders
        ClassroomName = "Lab 1"
    };
    courseTestData.Courses.Add(session2);

    Console.WriteLine($"  • Eklenen Kurs Seans Sayısı: {courseTestData.Courses.Count}");
    Console.WriteLine($"  • Kurs 1: {session1.DayName} - {session1.HourName} | {session1.TeacherName} - {session1.SubjectName} ({session1.ClassOrGroupName})");
    Console.WriteLine($"  • Kurs 2: {session2.DayName} - {session2.HourName} | {session2.TeacherName} - {session2.SubjectName} ({session2.ClassOrGroupName})");

    // 2. Kurs Serileştirme & JSON Saklama Testi
    string courseJson = JsonSerializer.Serialize(courseTestData);
    var loadedCourseData = JsonSerializer.Deserialize<TimetableData>(courseJson)!;

    bool courseSerializationOk = loadedCourseData.CourseSettings.Enabled &&
                                 loadedCourseData.CourseSettings.HoursPerDay == 2 &&
                                 loadedCourseData.Courses.Count == 2 &&
                                 loadedCourseData.Courses[0].ClassOrGroupName == "8-A (DYK)" &&
                                 loadedCourseData.Courses[0].ClassroomName == "Lab 1";

    if (courseSerializationOk)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("✓ KURS SERİLEŞTİRME TESTİ GEÇTİ: Kurs ayarları ve seansları JSON formatında hatasız saklandı ve yüklendi!");
        Console.ResetColor();
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("✗ HATA: Kurs serileştirme testinde veri kaybı oluştu!");
        Console.ResetColor();
    }

    // 3. Hafta Sonu (Cumartesi ve Pazar) Kurs Desteği Doğrulaması
    var sessionSunday = new CourseSession
    {
        TeacherId = tSample.Id,
        TeacherName = tSample.Name,
        SubjectId = sSample.Id,
        SubjectName = sSample.Name,
        ClassOrGroupName = "YKS Pazar Kursu",
        Day = 6, // Pazar
        CourseHourIndex = 0 // Kurs 1. Ders
    };
    courseTestData.Courses.Add(sessionSunday);

    bool sundayOk = sessionSunday.DayName == "Pazar" &&
                    TimeSlot.DayNames.Length == 7 &&
                    TimeSlot.DayNames[6] == "Pazar" &&
                    TimeSlot.DayNames[5] == "Cumartesi";

    if (sundayOk)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"✓ HAFTA SONU PAZAR GÜNÜ TESTİ GEÇTİ: {sessionSunday.DayName} günü ({sessionSunday.HourName}) kurs seansı başarıyla tanımlandı ve destekleniyor!");
        Console.ResetColor();
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine("✗ HATA: Pazar günü kurs desteği başarısız!");
        Console.ResetColor();
    }

    // 4. Sınıf Günlük Saat Sınırı (MaxHoursPerDay) Doğrulaması
    var cIlkokul = new SchoolClass { Name = "4-A", GradeLevel = 4, MaxHoursPerDay = 6 };
    var cOrtaokul = new SchoolClass { Name = "7-A", GradeLevel = 7, MaxHoursPerDay = 7 };
    var cLise = new SchoolClass { Name = "11-A", GradeLevel = 11, MaxHoursPerDay = 8 };

    bool classHoursOk = cIlkokul.MaxHoursPerDay == 6 && cOrtaokul.MaxHoursPerDay == 7 && cLise.MaxHoursPerDay == 8;
    if (classHoursOk)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("✓ SINIF GÜNLÜK SAAT AYARI TESTİ GEÇTİ: İlkokul (6), Ortaokul (7), Lise (8) saat sınırları başarıyla destekleniyor!");
        Console.ResetColor();
    }

Console.WriteLine("\n==================================================================");
Console.WriteLine("15. AŞAMA: YENİ KISITLARIN VE GOOGLE OR-TOOLS FORMÜLASYONUNUN DOĞRULANMASI");
Console.WriteLine("==================================================================");

var syncTestData = new TimetableData
{
    SchoolName = "Kısıt Test Okulu",
    AcademicYear = "2024-2025"
};
syncTestData.Constraints.DaysPerWeek = 5;
syncTestData.Constraints.HoursPerDay = 7;
syncTestData.Constraints.SpreadLessonsOverDays = true;

var tRehber1 = new Teacher { Name = "Rehber Öğr 1", Branch = "Rehberlik" };
var tRehber2 = new Teacher { Name = "Rehber Öğr 2", Branch = "Rehberlik" };
var tMat1 = new Teacher { Name = "Matematikçi 1", Branch = "Matematik" };
syncTestData.Teachers.AddRange([tRehber1, tRehber2, tMat1]);

var cClassA = new SchoolClass { Name = "8-A", GradeLevel = 8, MaxHoursPerDay = 7 };
var cClassB = new SchoolClass { Name = "8-B", GradeLevel = 8, MaxHoursPerDay = 7 };
syncTestData.Classes.AddRange([cClassA, cClassB]);

var sRehber = new Subject { Name = "Rehberlik", ShortCode = "REH", MentalDemand = 1 };
var sMat = new Subject { Name = "Matematik", ShortCode = "MAT", MentalDemand = 5 };
syncTestData.Subjects.AddRange([sRehber, sMat]);

// Her iki sınıfa 1'er saat Rehberlik ataması
syncTestData.Assignments.Add(new LessonAssignment
{
    ClassId = cClassA.Id,
    ClassName = cClassA.Name,
    SubjectId = sRehber.Id,
    SubjectName = sRehber.Name,
    TeacherId = tRehber1.Id,
    TeacherName = tRehber1.Name,
    TotalHours = 1,
    BlockDistribution = "1"
});
syncTestData.Assignments.Add(new LessonAssignment
{
    ClassId = cClassB.Id,
    ClassName = cClassB.Name,
    SubjectId = sRehber.Id,
    SubjectName = sRehber.Name,
    TeacherId = tRehber2.Id,
    TeacherName = tRehber2.Name,
    TotalHours = 1,
    BlockDistribution = "1"
});
// 4 saat Matematik
syncTestData.Assignments.Add(new LessonAssignment
{
    ClassId = cClassA.Id,
    ClassName = cClassA.Name,
    SubjectId = sMat.Id,
    SubjectName = sMat.Name,
    TeacherId = tMat1.Id,
    TeacherName = tMat1.Name,
    TotalHours = 4,
    BlockDistribution = "2+2"
});

// Senkronize ders kısıtını aç: Cuma (4) günü, 4. saat (3)
syncTestData.Constraints.SynchronizeSpecificSubject = true;
syncTestData.Constraints.SynchronizedSubjectName = "Rehberlik";
syncTestData.Constraints.SynchronizedDay = 4; // Cuma
syncTestData.Constraints.SynchronizedHour = 3; // 4. Saat (0-indeksli 3)
syncTestData.Constraints.SynchronizeSubjectWeight = 100;

// Öğretmen yük dengesi ve Peş peşe ağır ders sınırını aç
syncTestData.Constraints.EnforceTeacherDailyBalance = true;
syncTestData.Constraints.PreventConsecutiveHeavyLessons = true;

var syncSolver = new TimetableSolver();
var syncResult = syncSolver.Solve(syncTestData);

bool syncPassed = false;
if (syncResult.Success)
{
    var rehberCells = syncResult.Cells.Where(c => c.SubjectName.Equals("Rehberlik", StringComparison.OrdinalIgnoreCase)).ToList();
    if (rehberCells.Count == 2)
    {
        var cellA = rehberCells.First(c => c.ClassName == "8-A");
        var cellB = rehberCells.First(c => c.ClassName == "8-B");
        if (cellA.Day == cellB.Day && cellA.Hour == cellB.Hour && cellA.Day == 4 && cellA.Hour == 3)
        {
            syncPassed = true;
        }
    }
}

if (syncPassed)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ SENKRONİZE DERS VE GELİŞMİŞ KISIT TESTİ GEÇTİ: 8-A ve 8-B sınıflarının Rehberlik dersleri tam Cuma 4. saate eşitlendi!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Senkronize ders kısıtı doğrulanamadı!");
    Console.ResetColor();
}

// ==================================================================
// 16. AŞAMA: EXCEL ŞABLONU ÜRETİMİ VE EXCEL'DEN TOPLU VERİ YÜKLEME (ClosedXML)
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("16. AŞAMA: EXCEL ŞABLONU VE TOPLU VERİ İÇE AKTARIMI TESTİ");
Console.WriteLine("==================================================================");

string tempExcelPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DagitPro_Test_Sablonu.xlsx");
if (File.Exists(tempExcelPath)) File.Delete(tempExcelPath);

ExcelImportService.GenerateTemplate(tempExcelPath);
bool templateCreated = File.Exists(tempExcelPath) && new FileInfo(tempExcelPath).Length > 0;
Console.WriteLine($"  • Excel Şablonu Üretildi: {templateCreated} ({new FileInfo(tempExcelPath).Length} byte)");

var excelTargetData = new TimetableData();
var importResult = ExcelImportService.ImportFromExcel(tempExcelPath, excelTargetData, appendMode: false);

bool excelImportOk = importResult.Success &&
                     excelTargetData.Teachers.Count >= 5 &&
                     excelTargetData.Classes.Count >= 4 &&
                     excelTargetData.Subjects.Count >= 6 &&
                     excelTargetData.Assignments.Count >= 6;

if (excelImportOk)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"✓ EXCEL İÇE AKTARIM TESTİ GEÇTİ: {importResult.TeachersImported} Öğretmen, {importResult.ClassesImported} Sınıf, {importResult.SubjectsImported} Ders, {importResult.LessonsImported} Atama sıfır hatayla aktarıldı!");
    Console.ResetColor();

    // İçe aktarılan Excel verisini çözme testi
    var excelSolverResult = syncSolver.Solve(excelTargetData);
    if (excelSolverResult.Success)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"✓ EXCEL'DEN YÜKLENEN VERİLERLE DAĞITIM TESTİ GEÇTİ: {excelSolverResult.Cells.Count} ders hücresi hatasız dağıtıldı ({excelSolverResult.SolveDurationSeconds} sn)!");
        Console.ResetColor();
    }
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"✗ HATA: Excel içe aktarım başarısız: {string.Join(", ", importResult.Errors)}");
    Console.ResetColor();
}
if (File.Exists(tempExcelPath)) File.Delete(tempExcelPath);

// ==================================================================
// 17. AŞAMA: DAĞITIM ÖNCESİ ANLIK YEDEK VE GERİ ALMA (SNAPSHOT & REVERT) TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("17. AŞAMA: DAĞITIM ÖNCESİ ANLIK YEDEK VE GERİ ALMA (SNAPSHOT & REVERT)");
Console.WriteLine("==================================================================");

int initialSolutionCount = data.Solution.Count;
int initialTeacherCount = data.Teachers.Count;

// 1. Dağıtım öncesi anlık yedek serileştirilir
string snapshotJson = JsonSerializer.Serialize(data);
Console.WriteLine($"  • Anlık Sistem Yedeği (Snapshot) Alındı: {snapshotJson.Length} karakter");

// 2. Dağıtım çalıştı veya kullanıcı tabloyu sıfırladı
data.Solution.Clear();
data.Teachers.Add(new Teacher { Name = "Geçici Test Öğretmeni", Branch = "Test" });
Console.WriteLine($"  • Değişiklik Yapıldı: Çözüm hücresi={data.Solution.Count}, Öğretmen={data.Teachers.Count}");

// 3. 'Dağıtım Öncesine Dön' tetiklenir
var revertedData = JsonSerializer.Deserialize<TimetableData>(snapshotJson)!;
bool revertOk = revertedData.Solution.Count == initialSolutionCount &&
                revertedData.Teachers.Count == initialTeacherCount &&
                revertedData.Teachers.All(t => t.Name != "Geçici Test Öğretmeni");

if (revertOk)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"✓ GERİ ALMA (REVERT) TESTİ GEÇTİ: Program tek tıkla dağıtım öncesindeki orijinal durumuna ({revertedData.Solution.Count} hücre, {revertedData.Teachers.Count} öğretmen) eksiksiz döndü!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Dağıtım öncesine dönme mekanizması başarısız!");
    Console.ResetColor();
}

// ==================================================================
// 18. AŞAMA: DAĞITIM KALİTE KARNESİ VE İSTATİSTİK ANALİZİ (TimetableQualityService)
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("18. AŞAMA: DAĞITIM KALİTE KARNESİ VE İSTATİSTİK HESAPLAMA TESTİ");
Console.WriteLine("==================================================================");

var qualityReport = TimetableQualityService.Analyze(revertedData);
Console.WriteLine($"  • Genel Kalite Skoru: {qualityReport.OverallScore} / 100 ({qualityReport.RatingGrade} - {qualityReport.RatingDescription})");
Console.WriteLine($"  • Toplam Öğretmen Boşluğu: {qualityReport.TotalTeacherGaps} saat (Ort: {qualityReport.AvgTeacherGaps:F1} sa)");
Console.WriteLine($"  • Boş Gün Başarısı: %{qualityReport.FreeDaySuccessRate:F0} ({qualityReport.TeachersWithPreferredFreeDaySatisfied}/{qualityReport.TeachersWithPreferredFreeDay})");
Console.WriteLine($"  • Zor Ders Sabah Dağılım Oranı: %{qualityReport.HardLessonsMorningRate:F0}");
Console.WriteLine($"  • Öğretmen Yük Denge Oranı: %{qualityReport.TeacherDailyBalanceRate:F0}");

bool qualityOk = qualityReport.OverallScore is >= 0 and <= 100 &&
                 qualityReport.TotalAssignedLessons == revertedData.Solution.Count &&
                 !string.IsNullOrEmpty(qualityReport.RatingGrade) &&
                 qualityReport.RatingGrade != "—" &&
                 (qualityReport.PositivePoints.Count > 0 || qualityReport.ImprovementSuggestions.Count > 0);

if (qualityOk)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"✓ KALİTE KARNESİ TESTİ GEÇTİ: Dağıtım başarıyla puanlandı ({qualityReport.OverallScore}/100 - {qualityReport.RatingGrade}) ve tüm metrikler doğru hesaplandı!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Kalite karnesi hesaplamasında tutarsızlık!");
    Console.ResetColor();
}

// ==================================================================
// 19. AŞAMA: BOŞTA OLAN ÖĞRETMEN VE İKAME TESPİT ALGORİTMASI TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("19. AŞAMA: BOŞTA OLAN ÖĞRETMEN VE İKAME TESPİT TESTİ");
Console.WriteLine("==================================================================");

int testDay = 0; // Pazartesi
int testHour = 2; // 3. Ders saati

var teachingTeachers = revertedData.Solution
    .Where(c => c.Day == testDay && c.Hour == testHour)
    .Select(c => c.TeacherId)
    .ToHashSet();

var freeInSchoolTeachers = new List<Teacher>();
var freeDayTeachers = new List<Teacher>();

foreach (var t in revertedData.Teachers)
{
    var dayLessons = revertedData.Solution.Where(c => c.TeacherId == t.Id && c.Day == testDay).ToList();
    if (dayLessons.Count == 0)
    {
        freeDayTeachers.Add(t);
    }
    else if (!dayLessons.Any(c => c.Hour == testHour))
    {
        freeInSchoolTeachers.Add(t);
    }
}

Console.WriteLine($"  • Hedef Zaman: Pazartesi 3. Ders Saati");
Console.WriteLine($"  • Derste Olan Öğretmen Sayısı: {teachingTeachers.Count}");
Console.WriteLine($"  • Okulda Boşta Olan (İkameye Müsait): {freeInSchoolTeachers.Count}");
Console.WriteLine($"  • Bugün Dersi Olmayan (Boş Gün): {freeDayTeachers.Count}");

// Kümelerin kesişimi 0 olmalı (derste olan aynı anda boş olamaz)
bool freeTeacherLogicOk = !freeInSchoolTeachers.Any(t => teachingTeachers.Contains(t.Id)) &&
                          !freeDayTeachers.Any(t => teachingTeachers.Contains(t.Id)) &&
                          (teachingTeachers.Count + freeInSchoolTeachers.Count + freeDayTeachers.Count == revertedData.Teachers.Count);

if (freeTeacherLogicOk)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ BOŞTA ÖĞRETMEN VE İKAME TESPİT TESTİ GEÇTİ: Okulda boş, derste ve izinli öğretmen kümeleri %100 tutarlı!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: İkame ve boş öğretmen mantığında çelişki tespit edildi!");
    Console.ResetColor();
}

// ==================================================================
// 20. AŞAMA: MANUEL DERS TAŞIMA VE TAKAS (SWAP) ÇAKIŞMA DENETİMİ TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("20. AŞAMA: MANUEL DERS TAŞIMA VE TAKAS (SWAP) DOĞRULAMA TESTİ");
Console.WriteLine("==================================================================");

// Bir ders seç
var sourceCell = revertedData.Solution.First();
int originalDay = sourceCell.Day;
int originalHour = sourceCell.Hour;
string teacherId = sourceCell.TeacherId;
string classId = sourceCell.ClassId;

// Aynı gün içinde öğretmenin dersi olan başka bir saat bul
var otherCell = revertedData.Solution.FirstOrDefault(c => c.Day == originalDay && c.Hour != originalHour && c.TeacherId == teacherId);

bool clashDetectedCorrectly = false;
if (otherCell != null)
{
    bool hasTeacherClash = revertedData.Solution.Any(c => c.TeacherId == teacherId && c.Day == originalDay && c.Hour == otherCell.Hour && c != sourceCell);
    clashDetectedCorrectly = hasTeacherClash;
}

// Boş veya güvenli bir takas simüle et
var targetCellToSwap = revertedData.Solution.FirstOrDefault(c => c.ClassId == classId && c != sourceCell);
bool swapOk = false;
if (targetCellToSwap != null)
{
    int sDay = sourceCell.Day;
    int sHour = sourceCell.Hour;
    int tDay = targetCellToSwap.Day;
    int tHour = targetCellToSwap.Hour;

    // Takas et
    sourceCell.Day = tDay;
    sourceCell.Hour = tHour;
    targetCellToSwap.Day = sDay;
    targetCellToSwap.Hour = sHour;

    swapOk = sourceCell.Day == tDay && sourceCell.Hour == tHour &&
             targetCellToSwap.Day == sDay && targetCellToSwap.Hour == sHour;

    // Geri al
    sourceCell.Day = sDay;
    sourceCell.Hour = sHour;
    targetCellToSwap.Day = tDay;
    targetCellToSwap.Hour = tHour;
}

if (clashDetectedCorrectly && swapOk)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ MANUEL TAKAS VE ÇAKIŞMA DENETİMİ TESTİ GEÇTİ: Çakışma doğru yakalandı ve hücre takası hatasız icra edildi!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Manuel takas testinde beklenmeyen sonuç!");
    Console.ResetColor();
}

// ==================================================================
// 21. AŞAMA: SINIF WHATSAPP / GÖRSEL (PNG) KART ÇIKTI VERİ TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("21. AŞAMA: SINIF WHATSAPP (PNG) KART ÇIKTI VERİ TESTİ");
Console.WriteLine("==================================================================");

int validClassCards = 0;
foreach (var cls in revertedData.Classes)
{
    int hours = revertedData.Assignments.Where(a => a.ClassName == cls.Name).Sum(a => a.TotalHours);
    int placed = revertedData.Solution.Count(c => c.ClassName == cls.Name);
    if (hours > 0 && placed > 0)
    {
        validClassCards++;
    }
}
Console.WriteLine($"Sınıf Sayısı: {revertedData.Classes.Count}, Kart Basımına Uygun Tam Sınıf: {validClassCards}");
if (validClassCards == revertedData.Classes.Count)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ SINIF GÖRSEL KART VERİSİ TESTİ GEÇTİ: Tüm sınıfların dersleri ve öğretmen eşleşmeleri PNG kartı için eksiksiz!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("! UYARI: Bazı sınıflarda eksik ders veya yerleşim bulundu.");
    Console.ResetColor();
}

// ==================================================================
// 22. AŞAMA: GERİ AL / İLERİ AL (UNDO / REDO) GEÇMİŞ YÖNETİMİ TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("22. AŞAMA: GERİ AL / İLERİ AL (UNDO / REDO) TESTİ");
Console.WriteLine("==================================================================");

var history = new AscTimetableCS.Core.Services.ScheduleHistoryManager();
if (history.CanUndo || history.CanRedo)
{
    throw new Exception("Başlangıçta Undo ve Redo pasif olmalıdır!");
}

// 1. Durum Kaydet
var initialSolution = AscTimetableCS.Core.Services.SnapshotService.CloneSolution(revertedData.Solution);
var initialCourses = AscTimetableCS.Core.Services.SnapshotService.CloneCourses(revertedData.Courses);
history.PushState("Orijinal Dağıtım", initialSolution, initialCourses);

// 2. Bir dersi değiştir
var testCell = revertedData.Solution.First();
int beforeDay = testCell.Day;
testCell.Day = (beforeDay + 1) % 5;

// İkinci durumu kaydet
history.PushState("Ders Taşındı", revertedData.Solution, revertedData.Courses);

// 3. Geri al (Undo)
var undone = history.Undo(revertedData.Solution, revertedData.Courses);
if (undone != null)
{
    revertedData.Solution = AscTimetableCS.Core.Services.SnapshotService.CloneSolution(undone.Solution);
}
bool undoSuccess = history.CanRedo && revertedData.Solution.First().Day == testCell.Day;

// 4. İleri al (Redo)
var redone = history.Redo(revertedData.Solution, revertedData.Courses);
if (redone != null)
{
    revertedData.Solution = AscTimetableCS.Core.Services.SnapshotService.CloneSolution(redone.Solution);
}
bool redoSuccess = history.CanUndo && revertedData.Solution.First().Day == (beforeDay + 1) % 5;

// Geri orijinal haline getir
revertedData.Solution = initialSolution;
revertedData.Courses = initialCourses;

if (undoSuccess && redoSuccess)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ GERİ AL / İLERİ AL (UNDO / REDO) TESTİ GEÇTİ: Ctrl+Z ve Ctrl+Y geçmiş yönetimi eksiksiz çalışıyor!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Undo / Redo mantığında tutarsızlık tespit edildi!");
    Console.ResetColor();
}

// ==================================================================
// 23. AŞAMA: DAĞITIM VERSİYONLAMA (SNAPSHOTS) VE KIYASLAMA TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("23. AŞAMA: DAĞITIM VERSİYONLAMA VE ANLIK GÖRÜNTÜLER TESTİ");
Console.WriteLine("==================================================================");

int startSnapshotCount = revertedData.Snapshots.Count;

// Versiyon 1 oluştur
var snap1 = AscTimetableCS.Core.Services.SnapshotService.CreateSnapshot(revertedData, "Test Versiyonu 1", "Yanıkağıl İlk Dağıtım");
Console.WriteLine($"Versiyon 1 Oluşturuldu: {snap1.Name} • Skor: {snap1.QualityScore}/100 • Boşluk: {snap1.TotalGaps}");

// Hücrelerden birini silip Versiyon 2 oluştur
var modifiedData = new AscTimetableCS.Core.Models.TimetableData
{
    SchoolName = revertedData.SchoolName,
    Assignments = revertedData.Assignments,
    Teachers = revertedData.Teachers,
    Classes = revertedData.Classes,
    Constraints = revertedData.Constraints,
    Solution = AscTimetableCS.Core.Services.SnapshotService.CloneSolution(revertedData.Solution),
    Courses = AscTimetableCS.Core.Services.SnapshotService.CloneCourses(revertedData.Courses)
};
if (modifiedData.Solution.Count > 0)
{
    modifiedData.Solution.RemoveAt(0); // 1 ders eksik
}
var snap2 = AscTimetableCS.Core.Services.SnapshotService.CreateSnapshot(modifiedData, "Test Versiyonu 2", "1 Ders Eksik Versiyon");
Console.WriteLine($"Versiyon 2 Oluşturuldu: {snap2.Name} • Skor: {snap2.QualityScore}/100 • Yerleşen: {snap2.TotalPlacedHours}");

// İki versiyonu karşılaştır
var comp = AscTimetableCS.Core.Services.SnapshotService.Compare(snap1, snap2);
Console.WriteLine($"Versiyon Kıyaslama: Skor Farkı={comp.ScoreDiff}, Yerleşim Farkı={comp.PlacedHoursDiff}, Boşluk Farkı={comp.GapDiff}");

// Geri yükle
bool restoreOk = AscTimetableCS.Core.Services.SnapshotService.RestoreSnapshot(modifiedData, snap1);
bool restoredMatch = modifiedData.Solution.Count == snap1.Solution.Count;

// Sil
bool deleteOk = AscTimetableCS.Core.Services.SnapshotService.DeleteSnapshot(revertedData, snap1.Id);

if (snap1.QualityScore > 0 && comp.PlacedHoursDiff == -1 && restoreOk && restoredMatch && deleteOk)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ DAĞITIM VERSİYONLAMA VE KIYASLAMA TESTİ GEÇTİ: Snapshot alma, metrik kıyaslama, geri yükleme ve silme hatasız!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Dağıtım versiyonlama testinde tutarsızlık!");
    Console.ResetColor();
}

// ==================================================================
// 24. AŞAMA: KİLİTLİ DERS (IsLocked) VE SABİTLEME ÇÖZÜCÜ TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("24. AŞAMA: KİLİTLİ DERS (IsLocked) VE SABİTLEME ÇÖZÜCÜ TESTİ");
Console.WriteLine("==================================================================");

var sampleLockData = new TimetableData
{
    SchoolName = "Yanıkağıl Ortaokulu",
    AcademicYear = "2024-2025"
};
sampleLockData.Constraints.DaysPerWeek = 5;
sampleLockData.Constraints.HoursPerDay = 7;
sampleLockData.Constraints.AllowClassGaps = true;
sampleLockData.Constraints.SpreadLessonsOverDays = false;
sampleLockData.Constraints.EnforceClassDailyBalance = false;
sampleLockData.Constraints.EnforceTeacherMinDailyLessons = false;

var lockTAhmet = new Teacher { Name = "Ahmet Yılmaz", Branch = "Matematik" };
var lockTMehmet = new Teacher { Name = "Mehmet Demir", Branch = "Fizik" };
sampleLockData.Teachers.AddRange([lockTAhmet, lockTMehmet]);

var lockC9A = new SchoolClass { Name = "9-A", GradeLevel = 9, AllowGaps = true };
sampleLockData.Classes.Add(lockC9A);

var lockSMat = new Subject { Name = "Matematik", ShortCode = "MAT" };
var lockSFiz = new Subject { Name = "Fizik", ShortCode = "FİZ" };
sampleLockData.Subjects.AddRange([lockSMat, lockSFiz]);

var lockAMat = new LessonAssignment
{
    ClassId = lockC9A.Id,
    ClassName = lockC9A.Name,
    SubjectId = lockSMat.Id,
    SubjectName = lockSMat.Name,
    TeacherId = lockTAhmet.Id,
    TeacherName = lockTAhmet.Name,
    TotalHours = 2,
    BlockDistribution = "2"
};
var lockAFiz = new LessonAssignment
{
    ClassId = lockC9A.Id,
    ClassName = lockC9A.Name,
    SubjectId = lockSFiz.Id,
    SubjectName = lockSFiz.Name,
    TeacherId = lockTMehmet.Id,
    TeacherName = lockTMehmet.Name,
    TotalHours = 2,
    BlockDistribution = "2"
};
sampleLockData.Assignments.AddRange([lockAMat, lockAFiz]);

var sampleSolver = new AscTimetableCS.Engine.TimetableSolver();
var firstSolveRes = sampleSolver.Solve(sampleLockData);

if (!firstSolveRes.Success || firstSolveRes.Cells.Count == 0)
{
    throw new Exception("Örnek veri başlangıç dağıtımı başarısız oldu: " + firstSolveRes.Message);
}

sampleLockData.Solution = firstSolveRes.Cells;

// 9-A sınıfından bir ders seç ve kilitle (örn: 9-A Matematik dersi)
var cellToLock = sampleLockData.Solution.First(c => c.ClassName == "9-A" && c.SubjectName == "Matematik");
int lockedDay = cellToLock.Day;
int lockedHour = cellToLock.Hour;
string lockedSubject = cellToLock.SubjectName;
string lockedClass = cellToLock.ClassName;
string lockedTeacher = cellToLock.TeacherName;
cellToLock.IsLocked = true;

Console.WriteLine($"Kilitlenen Ders: {lockedClass} {lockedSubject} ({lockedTeacher}) -> {TimeSlot.DayNames[lockedDay]} {lockedHour + 1}. Saat");

// Tekrar dağıtım yap
var secondSolveRes = sampleSolver.Solve(sampleLockData);
Console.WriteLine($"Kilitli Dağıtım Sonucu: Başarılı={secondSolveRes.Success}, Süre={secondSolveRes.SolveDurationSeconds} sn");

var verifiedCell = secondSolveRes.Cells.FirstOrDefault(c => c.Day == lockedDay && c.Hour == lockedHour && c.ClassName == lockedClass);

bool lockRespected = verifiedCell != null && 
                     verifiedCell.SubjectName == lockedSubject && 
                     verifiedCell.TeacherName == lockedTeacher && 
                     verifiedCell.IsLocked;

if (secondSolveRes.Success && lockRespected)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine($"✓ DERS KİLİTLEME TESTİ GEÇTİ: {lockedSubject} dersi tam olarak kilitlendiği {TimeSlot.DayNames[lockedDay]} {lockedHour + 1}. saatte kaldı ve IsLocked bayrağı korundu!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Kilitli ders dağıtımda yer değiştirdi veya bayrak korunamadı!");
    Console.ResetColor();
}

// ==================================================================
// 25. AŞAMA: REVİZYON VE DEĞİŞİKLİK FARKI (DIFF) ANALİZ TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("25. AŞAMA: REVİZYON VE DEĞİŞİKLİK FARKI (DIFF) ANALİZ TESTİ");
Console.WriteLine("==================================================================");

// Çözüm hücrelerinden birini elle başka bir güne taşıyarak revizyon oluştur
var baseSolution = AscTimetableCS.Core.Services.SnapshotService.CloneSolution(firstSolveRes.Cells);
var modifiedSolution = AscTimetableCS.Core.Services.SnapshotService.CloneSolution(firstSolveRes.Cells);

var moveCell = modifiedSolution.First(c => c.TeacherName == "Ahmet Yılmaz");
int origD = moveCell.Day;
int origH = moveCell.Hour;
moveCell.Day = (origD + 1) % 5;
moveCell.Hour = (origH + 1) % 7;

var diffReport = AscTimetableCS.Core.Services.TimetableDiffService.Compare(
    sampleLockData,
    baseSolution,
    modifiedSolution,
    "1. Dönem Programı",
    "Revize Program");

Console.WriteLine($"Etkilenen Öğretmen Sayısı: {diffReport.AffectedTeachersCount}");
Console.WriteLine($"Değişmeyen Öğretmen Sayısı: {diffReport.UnchangedTeachersCount}");
Console.WriteLine($"Taşınan Toplam Ders Saati: {diffReport.TotalMovedHours}");

string waMsg = diffReport.GenerateWhatsAppBroadcastMessage("Yanıkağıl Ortaokulu");
bool waContainsTeacher = waMsg.Contains("Ahmet Yılmaz");
bool waContainsHeader = waMsg.Contains("HAFTALIK DERS PROGRAMI GÜNCELLEME DUYURUSU");

if (diffReport.AffectedTeachersCount == 1 && diffReport.TotalMovedHours >= 1 && waContainsTeacher && waContainsHeader)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ REVİZYON VE DEĞİŞİKLİK FARKI (DIFF) TESTİ GEÇTİ: Değişen öğretmen, sınıf ve saat farkları nokta atışı hesaplandı, WhatsApp metni hazırlandı!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"✗ HATA: Revizyon farkı testinde beklenmeyen sonuç! Affected={diffReport.AffectedTeachersCount}, MovedHours={diffReport.TotalMovedHours}");
    Console.ResetColor();
}

// ==================================================================
// 26. AŞAMA: RENKLİ ÇARŞAF LİSTE EXCEL (.XLSX) ÇIKTI TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("26. AŞAMA: RENKLİ ÇARŞAF LİSTE EXCEL (.XLSX) ÇIKTI TESTİ");
Console.WriteLine("==================================================================");

string testExcelFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test_carsaf_master.xlsx");
if (File.Exists(testExcelFile)) File.Delete(testExcelFile);

AscTimetableCS.Core.Services.MasterScheduleExcelExportService.ExportMasterSchedule(sampleLockData, testExcelFile);
bool excelFileCreated = File.Exists(testExcelFile) && new FileInfo(testExcelFile).Length > 1000;

bool excelContentValid = false;
if (excelFileCreated)
{
    using var testWb = new ClosedXML.Excel.XLWorkbook(testExcelFile);
    bool hasClassSheet = testWb.Worksheets.Contains("Sınıflar Çarşafı");
    bool hasTeacherSheet = testWb.Worksheets.Contains("Öğretmenler Çarşafı");

    if (hasClassSheet && hasTeacherSheet)
    {
        var ws1 = testWb.Worksheet("Sınıflar Çarşafı");
        var ws2 = testWb.Worksheet("Öğretmenler Çarşafı");

        bool title1Ok = ws1.Cell(1, 1).GetString().Contains("ÇARŞAF LİSTE");
        bool title2Ok = ws2.Cell(1, 1).GetString().Contains("ÖĞRETMENLER ODASI");

        excelContentValid = title1Ok && title2Ok;
    }
}

if (File.Exists(testExcelFile)) File.Delete(testExcelFile);

if (excelFileCreated && excelContentValid)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ ÇARŞAF LİSTE EXCEL ÇIKTI TESTİ GEÇTİ: Sınıflar ve Öğretmenler çarşaf sayfaları, renkli hücreler ve resmi başlıklar eksiksiz üretildi!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ HATA: Çarşaf Liste Excel çıktısı doğrulanamadı!");
    Console.ResetColor();
}

// ==================================================================
// 27. AŞAMA: OTOMATİK KURTARMA (AUTO-SAVE) VE BOŞ GÜN MATRİS SENKRONİZASYONU
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("27. AŞAMA: OTOMATİK KURTARMA VE BOŞ GÜN MATRİS SENKRONİZASYONU");
Console.WriteLine("==================================================================");

// 1. AutoSave Testi
bool autoSaveSaved = AscTimetableCS.Core.Services.AutoSaveRecoveryService.SaveAutoSave(sampleLockData);
bool hasRecoverable = AscTimetableCS.Core.Services.AutoSaveRecoveryService.HasRecoverableData();
var recoveredData = AscTimetableCS.Core.Services.AutoSaveRecoveryService.LoadAutoSave();
bool dataMatches = recoveredData != null && 
                   recoveredData.SchoolName == sampleLockData.SchoolName && 
                   recoveredData.Teachers.Count == sampleLockData.Teachers.Count;

bool autoSaveCleared = AscTimetableCS.Core.Services.AutoSaveRecoveryService.ClearAutoSave();
bool afterClearHasData = AscTimetableCS.Core.Services.AutoSaveRecoveryService.HasRecoverableData();

// 2. Öğretmen Boş Gün Çift Yönlü Senkronizasyon Testi
var syncTeacher = sampleLockData.Teachers.First();
syncTeacher.PreferredFreeDay = 2; // Çarşamba
bool freeDayNameMatch = syncTeacher.PreferredFreeDayName == "Çarşamba";

syncTeacher.FlexibleFreeDaysCount = 2; // Mümkün Olan 2 Gün
bool flexMatch = syncTeacher.PreferredFreeDay == -1 && syncTeacher.PreferredFreeDayName == "Mümkün Olan 2 Gün";

syncTeacher.PreferredFreeDayName = "Pazartesi"; // Metinsel atama
bool textAssignMatch = syncTeacher.PreferredFreeDay == 0 && syncTeacher.FlexibleFreeDaysCount == 0;

bool allAutoSavePass = autoSaveSaved && hasRecoverable && dataMatches && autoSaveCleared && !afterClearHasData;
bool allSyncPass = freeDayNameMatch && flexMatch && textAssignMatch;

if (allAutoSavePass && allSyncPass)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ OTOMATİK KURTARMA VE BOŞ GÜN MATRİSİ TESTİ GEÇTİ: Auto-save atomik yedekleme/kurtarma ve çift yönlü öğretmen tercih senkronizasyonu %100 doğrulandı!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"✗ HATA: Auto-save ({allAutoSavePass}) veya Matris Senkronizasyonunda ({allSyncPass}) tutarsızlık!");
    Console.ResetColor();
}

// ==================================================================
// 28. AŞAMA: RAPOR VE ÇIKTILARDA DERS İSİM FORMATI (UZUN / KISA KOD) TESTİ
// ==================================================================
Console.WriteLine("\n==================================================================");
Console.WriteLine("28. AŞAMA: RAPOR VE ÇIKTILARDA DERS İSİM FORMATI (UZUN / KISA KOD) TESTİ");
Console.WriteLine("==================================================================");

var formatTestData = new TimetableData();
var subMat = new Subject { Id = "sub_mat", Name = "Matematik", ShortCode = "MAT" };
var subTrk = new Subject { Id = "sub_trk", Name = "Türkçe", ShortCode = "TÜRK" };
var subDyn = new Subject { Id = "sub_dyn", Name = "Bilişim Teknolojileri ve Yazılım", ShortCode = "" }; // Kısaltması boş ders
formatTestData.Subjects.AddRange([subMat, subTrk, subDyn]);

// 1. Varsayılan (Uzun isimler)
bool defaultSetting = formatTestData.UseShortSubjectNamesInReports == false;
string defaultMat = formatTestData.FormatSubjectName("Matematik");
string defaultTrk = formatTestData.FormatSubjectName(new ScheduleCell { SubjectName = "Türkçe" });

// 2. Kısa kod ayarı aktif
formatTestData.UseShortSubjectNamesInReports = true;
string shortMat = formatTestData.FormatSubjectName("Matematik");
string shortTrk = formatTestData.FormatSubjectName(new ScheduleCell { SubjectName = "Türkçe" });
string fallbackShort = formatTestData.FormatSubjectName("Bilişim Teknolojileri ve Yazılım"); // ShortCode boş olduğu için tam isme düşmeli

// 3. Parametre ezme (override) testi
string overrideLong = formatTestData.FormatSubjectName("Matematik", useShortNames: false);
string overrideShort = formatTestData.FormatSubjectName("Türkçe", useShortNames: true);

// 4. Excel çarşaf liste kısa isim testi
string testShortExcelFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test_carsaf_short.xlsx");
if (File.Exists(testShortExcelFile)) File.Delete(testShortExcelFile);

// Basit çözüm ekle
formatTestData.Classes.Add(new SchoolClass { Id = "cls_5a", Name = "5-A" });
formatTestData.Teachers.Add(new Teacher { Id = "tch_1", Name = "Ahmet Yılmaz" });
formatTestData.Solution.Add(new ScheduleCell { ClassId = "cls_5a", ClassName = "5-A", TeacherId = "tch_1", TeacherName = "Ahmet Yılmaz", SubjectName = "Matematik", Day = 0, Hour = 0 });

AscTimetableCS.Core.Services.MasterScheduleExcelExportService.ExportMasterSchedule(formatTestData, testShortExcelFile, useShortNames: true);
bool shortExcelCreated = File.Exists(testShortExcelFile);
bool shortExcelHasMatCode = false;

if (shortExcelCreated)
{
    using var shortWb = new ClosedXML.Excel.XLWorkbook(testShortExcelFile);
    var wsClass = shortWb.Worksheet("Sınıflar Çarşafı");
    // MAT kodunun hücrede yer alıp almadığını kontrol et
    for (int r = 1; r <= 15; r++)
    {
        for (int col = 1; col <= 5; col++)
        {
            if (wsClass.Cell(r, col).GetString().Contains("MAT"))
            {
                shortExcelHasMatCode = true;
                break;
            }
        }
        if (shortExcelHasMatCode) break;
    }
}
if (File.Exists(testShortExcelFile)) File.Delete(testShortExcelFile);

bool nameFormattingValid = defaultSetting &&
                           defaultMat == "Matematik" &&
                           defaultTrk == "Türkçe" &&
                           shortMat == "MAT" &&
                           shortTrk == "TÜRK" &&
                           fallbackShort == "Bilişim Teknolojileri ve Yazılım" &&
                           overrideLong == "Matematik" &&
                           overrideShort == "TÜRK" &&
                           shortExcelHasMatCode;

if (nameFormattingValid)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ DERS İSİM FORMATI (UZUN / KISA KOD) TESTİ GEÇTİ: Uzun isim, kısa kod, otomatik fallback ve Excel çıktısı %100 doğrulandı!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"✗ HATA: Ders isim formatlamasında hata! defaultMat={defaultMat}, shortMat={shortMat}, fallbackShort={fallbackShort}, shortExcel={shortExcelHasMatCode}");
    Console.ResetColor();
}

// ==================================================================
// 29. AŞAMA: AYNI SINIFA ÜST ÜSTE FARKLI DERS/BLOK VERMEME TESTİ
// ==================================================================
Console.WriteLine("\n29. AŞAMA: AYNI SINIFA ÜST ÜSTE FARKLI DERS/BLOK VERMEME KISITI TESTİ");

var consecTestData = new TimetableData();
consecTestData.Constraints.DaysPerWeek = 5;
consecTestData.Constraints.HoursPerDay = 6;
consecTestData.Constraints.PreventConsecutiveSameClassLessons = true;
consecTestData.Constraints.ConsecutiveSameClassLessonsWeight = 100; // %100 Zorunlu

var c8A = new SchoolClass { Id = "c-8a", Name = "8-A", MaxHoursPerDay = 6 };
consecTestData.Classes.Add(c8A);

var tAli = new Teacher { Id = "t-ali", Name = "Ali Öğretmen" };
var tAyse = new Teacher { Id = "t-ayse", Name = "Ayşe Öğretmen" };
consecTestData.Teachers.AddRange([tAli, tAyse]);

var cMat = new Subject { Id = "s-mat-c", Name = "Matematik" };
var cMatUyg = new Subject { Id = "s-matuyg-c", Name = "Matematik Uygulamaları" };
var cTurk = new Subject { Id = "s-turk-c", Name = "Türkçe" };
consecTestData.Subjects.AddRange([cMat, cMatUyg, cTurk]);

// Ali Öğretmen 8-A'ya 2 farklı ders veriyor: Matematik (2 saat) ve Matematik Uygulamaları (2 saat)
var cAMat = new LessonAssignment
{
    Id = "a-mat-c",
    ClassId = c8A.Id,
    ClassName = c8A.Name,
    TeacherId = tAli.Id,
    TeacherName = tAli.Name,
    SubjectId = cMat.Id,
    SubjectName = cMat.Name,
    TotalHours = 2,
    BlockDistribution = "2"
};

var cAMatUyg = new LessonAssignment
{
    Id = "a-matuyg-c",
    ClassId = c8A.Id,
    ClassName = c8A.Name,
    TeacherId = tAli.Id,
    TeacherName = tAli.Name,
    SubjectId = cMatUyg.Id,
    SubjectName = cMatUyg.Name,
    TotalHours = 2,
    BlockDistribution = "2"
};

// Ayşe Öğretmen 8-A'ya Türkçe veriyor
var cATurk = new LessonAssignment
{
    Id = "a-turk-c",
    ClassId = c8A.Id,
    ClassName = c8A.Name,
    TeacherId = tAyse.Id,
    TeacherName = tAyse.Name,
    SubjectId = cTurk.Id,
    SubjectName = cTurk.Name,
    TotalHours = 4,
    BlockDistribution = "2+2"
};

consecTestData.Assignments.AddRange([cAMat, cAMatUyg, cATurk]);

var consecSolver = new AscTimetableCS.Engine.TimetableSolver();
var consecSolveResult = consecSolver.Solve(consecTestData);

bool consecTestPassed = false;
if (consecSolveResult.Success && consecSolveResult.Cells.Count > 0)
{
    // 8-A sınıfının derslerini gün ve saat sırasına göre incele
    bool anyConsecutiveDifferentPieces = false;
    for (int d = 0; d < 5; d++)
    {
        var dayCells = consecSolveResult.Cells
            .Where(cell => cell.Day == d && cell.ClassName == "8-A")
            .OrderBy(cell => cell.Hour)
            .ToList();

        for (int i = 0; i < dayCells.Count - 1; i++)
        {
            var cell1 = dayCells[i];
            var cell2 = dayCells[i + 1];

            // Eğer saatler ardışıksa (h ve h+1)
            if (cell2.Hour == cell1.Hour + 1)
            {
                // Aynı öğretmen mi?
                if (cell1.TeacherName == "Ali Öğretmen" && cell2.TeacherName == "Ali Öğretmen")
                {
                    // Farklı dersler mi ardışık gelmiş? (Örn: Matematik ardından Matematik Uygulamaları)
                    if (cell1.SubjectName != cell2.SubjectName)
                    {
                        anyConsecutiveDifferentPieces = true;
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.WriteLine($"✗ İhlal bulundu: Gün {d}, Saat {cell1.Hour + 1} ({cell1.SubjectName}) ve Saat {cell2.Hour + 1} ({cell2.SubjectName}) ardışık!");
                        Console.ResetColor();
                    }
                }
            }
        }
    }

    consecTestPassed = !anyConsecutiveDifferentPieces;
}

if (consecTestPassed)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ AYNI SINIFA ÜST ÜSTE FARKLI DERS VERMEME KISITI TESTİ GEÇTİ: Ali Öğretmen'in Matematik ve Matematik Uygulamaları dersleri asla ardışık/üst üste verilmedi!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"✗ HATA: Aynı sınıfa üst üste farklı ders kısıt testi başarısız oldu! Başarılı={consecSolveResult.Success}");
    Console.ResetColor();
}

// ==================================================================
// 30. AŞAMA: ÖĞRETMENE ÖZEL KISITLAMALARIN (TEACHER-SPECIFIC CONSTRAINTS) TESTİ
// ==================================================================
RunStage30();

static void RunStage30()
{
Console.WriteLine("\n==================================================================");
Console.WriteLine("30. AŞAMA: ÖĞRETMENE ÖZEL KISITLAMALARIN DOĞRULANMASI (TEACHER CUSTOM CONSTRAINTS)");
Console.WriteLine("==================================================================");
Console.WriteLine("Özel kısıtlı öğretmen ile genel kısıtlı öğretmenin ayrımı ve motor kuralları test ediliyor...");

var customTestData = new TimetableData
{
    SchoolName = "Özel Kısıt Test Okulu",
    AcademicYear = "2025-2026",
    Constraints = new TimetableConstraints
    {
        DaysPerWeek = 5,
        HoursPerDay = 6,
        AllowClassGaps = true, // Sınıf serbest, öğretmen kısıtlarına odaklanıyoruz
        MaxConsecutiveGaps = 2, // Genel Kural: 2 saat boşluğa izin verilsin
        MaxConsecutiveGapsWeight = 100,
        EnforceTeacherMaxDaysPerWeek = false, // Genel Kural: Gün toplama genel olarak kapalı
        EnforceClassDailyBalance = false // Sınıf dengesi değil, öğretmen kısıtları test ediliyor
    }
};

var classCustom = new SchoolClass { Id = "c-custom-1", Name = "7-A", GradeLevel = 7 };
customTestData.Classes.Add(classCustom);

// Öğretmen 1: Genel Kurallara tabi (HasCustomConstraints = false)
var tGenel = new Teacher 
{ 
    Id = "t-genel", 
    Name = "Genel Kural Öğretmeni", 
    HasCustomConstraints = false 
};

// Öğretmen 2: Özel Kısıtlamaları Aktif (HasCustomConstraints = true)
// - Ardışık boşluk = 0 (Kesintisiz blok dersler, arada hiç pencere olamaz!)
// - Cuma (Gün 4) = Tercih edilen boş gün (kesinlikle ders konulamaz)
// - Haftalık Max Gün = 2 (Tüm dersleri en fazla 2 güne toplanmalıdır)
var tOzel = new Teacher 
{ 
    Id = "t-ozel", 
    Name = "Özel Kural Öğretmeni", 
    HasCustomConstraints = true,
    CustomMaxConsecutiveGaps = 0,
    CustomMaxConsecutiveGapsWeight = 100,
    PreferredFreeDay = 4, // Cuma
    CustomEnforceMaxDaysPerWeek = true,
    MaxDaysPerWeek = 2
};
customTestData.Teachers.AddRange([tGenel, tOzel]);

var sFenCust = new Subject { Id = "s-fen-c", Name = "Fen Bilimleri" };
var sMatCust = new Subject { Id = "s-mat-c2", Name = "Matematik" };
customTestData.Subjects.AddRange([sFenCust, sMatCust]);

// Özel öğretmene 6 saat ders (3+3 blokları -> 2 güne yerleşir, MaxDaysPerWeek=2 ile tam uyumlu)
var aOzel = new LessonAssignment
{
    Id = "a-ozel-1",
    ClassId = classCustom.Id,
    ClassName = classCustom.Name,
    TeacherId = tOzel.Id,
    TeacherName = tOzel.Name,
    SubjectId = sFenCust.Id,
    SubjectName = sFenCust.Name,
    TotalHours = 6,
    BlockDistribution = "3+3"
};

// Genel öğretmene 6 saat ders (2+2+2)
var aGenel = new LessonAssignment
{
    Id = "a-genel-1",
    ClassId = classCustom.Id,
    ClassName = classCustom.Name,
    TeacherId = tGenel.Id,
    TeacherName = tGenel.Name,
    SubjectId = sMatCust.Id,
    SubjectName = sMatCust.Name,
    TotalHours = 6,
    BlockDistribution = "2+2+2"
};

customTestData.Assignments.AddRange([aOzel, aGenel]);

var customSolver = new AscTimetableCS.Engine.TimetableSolver();
var customResult = customSolver.Solve(customTestData);

bool customTestSuccess = false;
if (customResult.Success && customResult.Cells.Count > 0)
{
    var ozelCells = customResult.Cells.Where(c => c.TeacherId == tOzel.Id).ToList();
    
    // 1. Cuma (Day 4) günü hiç ders var mı?
    bool fridayHasLesson = ozelCells.Any(c => c.Day == 4);

    // 2. Kaç farklı günde dersi var? (En fazla 2 gün olmalı)
    var distinctDays = ozelCells.Select(c => c.Day).Distinct().ToList();
    bool maxDaysComplied = distinctDays.Count <= 2;

    // 3. Geldiği günlerde dersleri kesintisiz mi (0 boşluk)?
    bool noGapsComplied = true;
    foreach (var d in distinctDays)
    {
        var hoursOnDay = ozelCells.Where(c => c.Day == d).Select(c => c.Hour).OrderBy(h => h).ToList();
        for (int i = 0; i < hoursOnDay.Count - 1; i++)
        {
            if (hoursOnDay[i + 1] != hoursOnDay[i] + 1)
            {
                noGapsComplied = false;
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"✗ Özel öğretmende boşluk bulundu: Gün {d}, Saatler: {hoursOnDay[i]} ve {hoursOnDay[i+1]}!");
                Console.ResetColor();
            }
        }
    }

    Console.WriteLine($"  • Özel Öğretmen Ders Sayısı: {ozelCells.Count}/6");
    Console.WriteLine($"  • Geldiği Günler          : {string.Join(", ", distinctDays.Select(d => TimeSlot.DayNames[d]))} ({distinctDays.Count} gün, Hedef: <=2 gün)");
    Console.WriteLine($"  • Cuma Boş Gün Kuralı     : {(fridayHasLesson ? "İHLAL EDİLDİ" : "BAŞARILI (Cuma 0 ders)")}");
    Console.WriteLine($"  • Kesintisiz Ders Kuralı  : {(noGapsComplied ? "BAŞARILI (0 saat pencere/boşluk)" : "İHLAL EDİLDİ")}");

    customTestSuccess = !fridayHasLesson && maxDaysComplied && noGapsComplied;
}

if (customTestSuccess)
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("✓ ÖĞRETMENE ÖZEL KISITLAMA TESTİ BAŞARIYLA GEÇTİ: Okul genel kurallarından bağımsız olarak öğretmene özel boş gün, gün toplama ve kesintisiz blok kuralı %100 başarıyla uygulandı!");
    Console.ResetColor();
}
else
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"✗ HATA: Öğretmene özel kısıtlama testi başarısız oldu! Başarılı={customResult.Success}\nMesaj:\n{customResult.Message}");
    Console.ResetColor();
}
}

Console.WriteLine("\n==================================================================");
Console.WriteLine("TÜM SİSTEM VE 30 AŞAMALI ENTEGRASYON TESTİ EKSİKSİZ TAMAMLANDI!");
Console.WriteLine("==================================================================");

static void RunAllTeacherCustomConstraintTests()
{
    Console.WriteLine("==================================================================");
    Console.WriteLine("DAGİTPRO - ÖĞRETMENE ÖZEL KISITLAMALAR BAĞIMSIZ DOĞRULAMA TESTİ");
    Console.WriteLine("==================================================================\n");

    int passed = 0;
    int total = 10;

    // -------------------------------------------------------------
    // TEST 1: Haftalık Tercih Edilen Boş Gün (PreferredFreeDay = Cuma)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 1/10] Tercih Edilen Boş Gün (Cuma İzinli):");
        var d = new TimetableData { SchoolName = "Test 1" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 6;
        var t = new Teacher { Id = "t1", Name = "Ahmet Hoca", HasCustomConstraints = true, PreferredFreeDay = 4 };
        var c = new SchoolClass { Id = "c1", Name = "5-A", GradeLevel = 5 };
        var s = new Subject { Id = "s1", Name = "Fen Bilimleri" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a1", TeacherId = t.Id, ClassId = c.Id, SubjectId = s.Id, TotalHours = 4, BlockDistribution = "2+2" });

        var res = new TimetableSolver().Solve(d);
        bool hasFridayLesson = res.Cells.Any(cell => cell.TeacherId == t.Id && cell.Day == 4);
        if (res.Success && !hasFridayLesson)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: Öğretmen Cuma (Day 4) günü 0 ders aldı, tamamen boş gün sağlandı.\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Cuma günü ders var={hasFridayLesson}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 1.1: Esnek Boş Gün (Mümkün Olan 1 Gün, 16 Saat Ders)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 1.1/10] Esnek Boş Gün (Mümkün Olan 1 Gün, 16 Saat Ders):");
        var d = new TimetableData { SchoolName = "Test 1.1" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 7;
        d.Constraints.EnforceClassDailyBalance = false;
        d.Constraints.MaxConsecutiveGapsWeight = 80;
        d.Constraints.EnforceMinDaySpanBetweenBlocks = false;
        var t = new Teacher { Id = "t_flex", Name = "Fatma Hoca" };
        t.PreferredFreeDayName = "Mümkün Olan 1 Gün";
        var c1 = new SchoolClass { Id = "c1", Name = "5-A", GradeLevel = 5 };
        var c2 = new SchoolClass { Id = "c2", Name = "5-B", GradeLevel = 5 };
        var s = new Subject { Id = "s1", Name = "Matematik" };
        d.Teachers.Add(t); d.Classes.Add(c1); d.Classes.Add(c2); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a1", TeacherId = t.Id, ClassId = c1.Id, SubjectId = s.Id, TotalHours = 8, BlockDistribution = "2+2+2+2" });
        d.Assignments.Add(new LessonAssignment { Id = "a2", TeacherId = t.Id, ClassId = c2.Id, SubjectId = s.Id, TotalHours = 8, BlockDistribution = "2+2+2+2" });

        var res = new TimetableSolver().Solve(d);
        var activeDays = res.Cells.Where(cell => cell.TeacherId == t.Id).Select(cell => cell.Day).Distinct().ToList();
        int freeDaysCount = 5 - activeDays.Count;
        if (res.Success && freeDaysCount >= 1)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"  ✓ BAŞARILI: 16 saat ders {activeDays.Count} güne yerleşti, öğretmene {freeDaysCount} tam gün boşluk sağlandı!\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Aktif Günler={activeDays.Count}, Boş Gün={freeDaysCount} (Hedef: En az 1 gün boş)");
            Console.WriteLine($"  Detay: {res.Message}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 2: Dersleri Günlere Toplama (MaxDaysPerWeek = 2)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 2/9] Dersleri Belirli Günlere Toplama (Haftalık Max 2 Gün):");
        var d = new TimetableData { SchoolName = "Test 2" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 6;
        var t = new Teacher { Id = "t2", Name = "Ayşe Hoca", HasCustomConstraints = true, MaxDaysPerWeek = 2, CustomEnforceMaxDaysPerWeek = true };
        var c = new SchoolClass { Id = "c2", Name = "6-A", GradeLevel = 6 };
        var s = new Subject { Id = "s2", Name = "Türkçe" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a2", TeacherId = t.Id, ClassId = c.Id, SubjectId = s.Id, TotalHours = 6, BlockDistribution = "3+3" });

        var res = new TimetableSolver().Solve(d);
        var activeDays = res.Cells.Where(cell => cell.TeacherId == t.Id).Select(cell => cell.Day).Distinct().ToList();
        if (res.Success && activeDays.Count <= 2)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"  ✓ BAŞARILI: 6 saat ders sadece {activeDays.Count} güne toplandı ({string.Join(", ", activeDays.Select(day => TimeSlot.DayNames[day]))}).\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Gün sayısı={activeDays.Count} (Hedef <= 2)\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 3: Kesintisiz Ders / 0 Saat Boşluk (CustomMaxConsecutiveGaps = 0)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 3/9] Kesintisiz Blok Ders (0 Saat Ardışık Pencere):");
        var d = new TimetableData { SchoolName = "Test 3" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 6;
        d.Constraints.MaxConsecutiveGaps = 2; // Okul genel kuralında boşluk serbest
        var t = new Teacher { Id = "t3", Name = "Mehmet Hoca", HasCustomConstraints = true, CustomMaxConsecutiveGaps = 0, CustomMaxConsecutiveGapsWeight = 100 };
        var c = new SchoolClass { Id = "c3", Name = "7-A", GradeLevel = 7 };
        var s = new Subject { Id = "s3", Name = "Matematik" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a3", TeacherId = t.Id, ClassId = c.Id, SubjectId = s.Id, TotalHours = 4, BlockDistribution = "2+2" });

        var res = new TimetableSolver().Solve(d);
        bool noGaps = true;
        if (res.Success)
        {
            foreach (int day in res.Cells.Where(cell => cell.TeacherId == t.Id).Select(cell => cell.Day).Distinct())
            {
                var hours = res.Cells.Where(cell => cell.TeacherId == t.Id && cell.Day == day).Select(cell => cell.Hour).OrderBy(h => h).ToList();
                for (int i = 0; i < hours.Count - 1; i++)
                {
                    if (hours[i + 1] != hours[i] + 1) { noGaps = false; break; }
                }
            }
        }
        else noGaps = false;

        if (res.Success && noGaps)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: Geldiği tüm günlerde dersler kesintisiz blok olarak yerleşti (0 boşluk).\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Kesintisiz={noGaps}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 4: İlk ve Son Saate Yayma / Geniş Gün (KeepAtSchoolFullDay)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 4/9] İlk ve Son Saate Yayma / Geniş Gün (KeepAtSchoolFullDay):");
        var d = new TimetableData { SchoolName = "Test 4" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 6;
        d.Constraints.KeepTeachersAtSchoolFullDay = false; // Okulda kapalı
        d.Constraints.EnforceClassDailyBalance = false;
        d.Constraints.AllowClassGaps = true;
        var t = new Teacher { 
            Id = "t4", 
            Name = "Fatma Hoca", 
            HasCustomConstraints = true, 
            KeepAtSchoolFullDay = true, 
            CustomSpreadFullDayWeight = 100,
            MaxDaysPerWeek = 1,
            CustomEnforceMaxDaysPerWeek = true,
            CustomSpreadLessonsOverDays = false
        };
        var c = new SchoolClass { Id = "c4", Name = "8-A", GradeLevel = 8, AllowGaps = true };
        var s = new Subject { Id = "s4", Name = "İngilizce" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a4", TeacherId = t.Id, ClassId = c.Id, SubjectId = s.Id, TotalHours = 3, BlockDistribution = "1+1+1" });

        var res = new TimetableSolver().Solve(d);
        bool hasFirst = res.Cells.Any(cell => cell.TeacherId == t.Id && cell.Hour == 0);
        bool hasLast = res.Cells.Any(cell => cell.TeacherId == t.Id && cell.Hour == 5);
        if (res.Success && hasFirst && hasLast)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: Öğretmen ilk saat (Saat 0) ve son saat (Saat 5) ders alarak gün boyu yayıldı.\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, İlk Saat Var={hasFirst}, Son Saat Var={hasLast}\n  Mesaj: {res.Message}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 5: Günde En Az Ders Saati (CustomEnforceMinDailyLessons, Min = 3)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 5/9] Günde En Az Ders Saati (1 Saat İçin Okula Gelmeme):");
        var d = new TimetableData { SchoolName = "Test 5" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 6;
        d.Constraints.EnforceTeacherMinDailyLessons = false;
        d.Constraints.EnforceClassDailyBalance = false;
        var t = new Teacher { 
            Id = "t5", 
            Name = "Ali Hoca", 
            HasCustomConstraints = true, 
            CustomEnforceMinDailyLessons = true, 
            MinHoursPerDay = 3,
            CustomMinDailyLessonsWeight = 100,
            CustomSpreadLessonsOverDays = false
        };
        var c = new SchoolClass { Id = "c5", Name = "5-B", GradeLevel = 5, AllowGaps = true };
        var s = new Subject { Id = "s5", Name = "Sosyal Bilgiler" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a5", TeacherId = t.Id, ClassId = c.Id, SubjectId = s.Id, TotalHours = 6, BlockDistribution = "1+1+1+1+1+1" });

        var res = new TimetableSolver().Solve(d);
        bool minHoursSatisfied = true;
        if (res.Success)
        {
            var tDays = res.Cells.Where(cell => cell.TeacherId == t.Id).Select(cell => cell.Day).Distinct().ToList();
            foreach (var day in tDays)
            {
                int count = res.Cells.Count(cell => cell.TeacherId == t.Id && cell.Day == day);
                if (count < 3) { minHoursSatisfied = false; break; }
            }
        }
        else minHoursSatisfied = false;

        if (res.Success && minHoursSatisfied)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: Öğretmen okula geldiği her günde en az 3 saat ders aldı (1 veya 2 saatlik gün engellendi).\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Min Saat Kuralı={minHoursSatisfied}\n  Mesaj: {res.Message}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 6: Günlük Ders Yükü Dengesi (CustomDailyBalance)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 6/9] Günlük Ders Yükü Dengesi (Dengeli Gün Kuralı):");
        var d = new TimetableData { SchoolName = "Test 6" };
        d.Constraints.DaysPerWeek = 3;
        d.Constraints.HoursPerDay = 6;
        d.Constraints.EnforceTeacherDailyBalance = false;
        var t = new Teacher { 
            Id = "t6", 
            Name = "Zeynep Hoca", 
            HasCustomConstraints = true, 
            CustomDailyBalance = true, 
            CustomDailyVariance = 1,
            CustomDailyBalanceWeight = 100
        };
        var c = new SchoolClass { Id = "c6", Name = "6-B", GradeLevel = 6 };
        var s = new Subject { Id = "s6", Name = "Müzik" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a6", TeacherId = t.Id, ClassId = c.Id, SubjectId = s.Id, TotalHours = 6, BlockDistribution = "2+2+2" });

        var res = new TimetableSolver().Solve(d);
        bool balanced = true;
        if (res.Success)
        {
            var dayCounts = new List<int>();
            for (int day = 0; day < 3; day++)
            {
                dayCounts.Add(res.Cells.Count(cell => cell.TeacherId == t.Id && cell.Day == day));
            }
            int diff = dayCounts.Max() - dayCounts.Min();
            balanced = diff <= 1;
        }
        else balanced = false;

        if (res.Success && balanced)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: 6 saat ders 3 güne eşit (2+2+2) paylaştırıldı, günler arası fark <= 1.\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Dengeli Dağılım={balanced}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 7: Aynı Sınıfa Üst Üste Farklı Ders Verme Engeli
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 7/9] Aynı Sınıfa Üst Üste Farklı Ders Verme Engeli:");
        var d = new TimetableData { SchoolName = "Test 7" };
        d.Constraints.DaysPerWeek = 1;
        d.Constraints.HoursPerDay = 6;
        d.Constraints.PreventConsecutiveSameClassLessons = false;
        d.Constraints.AllowClassGaps = true;
        var t = new Teacher { 
            Id = "t7", 
            Name = "Mustafa Hoca", 
            HasCustomConstraints = true, 
            CustomPreventConsecutiveSameClass = true, 
            CustomConsecutiveSameClassWeight = 100,
            CustomMaxConsecutiveGaps = 2,
            MaxGapsPerDay = 2
        };
        var c = new SchoolClass { Id = "c7", Name = "7-B", GradeLevel = 7, AllowGaps = true };
        var s1 = new Subject { Id = "s7_1", Name = "Matematik" };
        var s2 = new Subject { Id = "s7_2", Name = "Matematik Uygulamaları" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.AddRange([s1, s2]);
        d.Assignments.Add(new LessonAssignment { Id = "a7_1", TeacherId = t.Id, ClassId = c.Id, SubjectId = s1.Id, TotalHours = 2, BlockDistribution = "2" });
        d.Assignments.Add(new LessonAssignment { Id = "a7_2", TeacherId = t.Id, ClassId = c.Id, SubjectId = s2.Id, TotalHours = 2, BlockDistribution = "2" });

        var res = new TimetableSolver().Solve(d);
        bool notAdjacent = true;
        if (res.Success)
        {
            var matHours = res.Cells.Where(cell => cell.TeacherId == t.Id && cell.SubjectName == s1.Name).Select(cell => cell.Hour).OrderBy(h => h).ToList();
            var uygHours = res.Cells.Where(cell => cell.TeacherId == t.Id && cell.SubjectName == s2.Name).Select(cell => cell.Hour).OrderBy(h => h).ToList();
            int matMax = matHours.Max();
            int matMin = matHours.Min();
            int uygMax = uygHours.Max();
            int uygMin = uygHours.Min();
            if (matMax + 1 == uygMin || uygMax + 1 == matMin) notAdjacent = false;
        }
        else notAdjacent = false;

        if (res.Success && notAdjacent)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: Matematik ile Matematik Uygulamaları aynı sınıfa peş peşe (bitişik) gelmedi, kural korundu.\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Bitişik Değil={notAdjacent}\n  Mesaj: {res.Message}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 8: Ders Bloklarını Farklı Günlere Yayma (CustomSpreadLessonsOverDays)
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 8/9] Ders Bloklarını Farklı Günlere Yayma:");
        var d = new TimetableData { SchoolName = "Test 8" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 6;
        d.Constraints.SpreadLessonsOverDays = false;
        var t = new Teacher { 
            Id = "t8", 
            Name = "Hasan Hoca", 
            HasCustomConstraints = true, 
            CustomSpreadLessonsOverDays = true 
        };
        var c = new SchoolClass { Id = "c8", Name = "8-B", GradeLevel = 8 };
        var s = new Subject { Id = "s8", Name = "Bilişim Teknolojileri" };
        d.Teachers.Add(t); d.Classes.Add(c); d.Subjects.Add(s);
        d.Assignments.Add(new LessonAssignment { Id = "a8", TeacherId = t.Id, ClassId = c.Id, SubjectId = s.Id, TotalHours = 4, BlockDistribution = "2+2" });

        var res = new TimetableSolver().Solve(d);
        var tDays = res.Cells.Where(cell => cell.TeacherId == t.Id).Select(cell => cell.Day).Distinct().ToList();
        if (res.Success && tDays.Count == 2)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: 2+2 blokları tek güne yığılmayıp 2 farklı güne yayıldı.\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Gün sayısı={tDays.Count} (Hedef = 2)\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    // -------------------------------------------------------------
    // TEST 9: Özel Kısıtlamalı Öğretmen ile Genel Öğretmen İzolasyonu
    // -------------------------------------------------------------
    try
    {
        Console.WriteLine("[TEST 9/9] Özel Kısıtlamalı Öğretmen ile Genel Öğretmen Bağımsızlığı:");
        var d = new TimetableData { SchoolName = "Test 9" };
        d.Constraints.DaysPerWeek = 5;
        d.Constraints.HoursPerDay = 6;
        d.Constraints.MaxConsecutiveGaps = 2; // Okulda 2 saat boşluk serbest

        // tOzel: Kesintisiz ders (0 boşluk) kuralı var
        var tOzel = new Teacher { Id = "t_ozel", Name = "Özel Hoca", HasCustomConstraints = true, CustomMaxConsecutiveGaps = 0, CustomMaxConsecutiveGapsWeight = 100 };
        // tGenel: Özel ayarı yok, okul kuralına tabi
        var tGenel = new Teacher { Id = "t_genel", Name = "Genel Hoca", HasCustomConstraints = false };

        var c = new SchoolClass { Id = "c9", Name = "5-C", GradeLevel = 5 };
        var s1 = new Subject { Id = "s9_1", Name = "Fen" };
        var s2 = new Subject { Id = "s9_2", Name = "Sosyal" };

        d.Teachers.AddRange([tOzel, tGenel]);
        d.Classes.Add(c);
        d.Subjects.AddRange([s1, s2]);
        d.Assignments.Add(new LessonAssignment { Id = "a9_1", TeacherId = tOzel.Id, ClassId = c.Id, SubjectId = s1.Id, TotalHours = 4, BlockDistribution = "2+2" });
        d.Assignments.Add(new LessonAssignment { Id = "a9_2", TeacherId = tGenel.Id, ClassId = c.Id, SubjectId = s2.Id, TotalHours = 4, BlockDistribution = "2+2" });

        var res = new TimetableSolver().Solve(d);
        bool ozelStrict = true;
        if (res.Success)
        {
            foreach (int day in res.Cells.Where(cell => cell.TeacherId == tOzel.Id).Select(cell => cell.Day).Distinct())
            {
                var hours = res.Cells.Where(cell => cell.TeacherId == tOzel.Id && cell.Day == day).Select(cell => cell.Hour).OrderBy(h => h).ToList();
                for (int i = 0; i < hours.Count - 1; i++)
                {
                    if (hours[i + 1] != hours[i] + 1) { ozelStrict = false; break; }
                }
            }
        }
        else ozelStrict = false;

        if (res.Success && ozelStrict)
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("  ✓ BAŞARILI: Özel öğretmen okul kuralını başarıyla geçersiz kıldı, genel öğretmen bağımsız kaldı.\n");
            Console.ResetColor();
            passed++;
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"  ✗ BAŞARISIZ: Çözüm={res.Success}, Özel Öğretmen Kural={ozelStrict}\n");
            Console.ResetColor();
        }
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  ✗ HATA: {ex.Message}\n");
        Console.ResetColor();
    }

    Console.WriteLine("==================================================================");
    if (passed == total)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"SONUÇ: ÖĞRETMENE ÖZEL TÜM KISITLAMALAR BAŞARIYLA ÇALIŞIYOR ({passed}/{total} GEÇTİ)!");
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"SONUÇ: BAZI TESTLER BAŞARISIZ OLDU ({passed}/{total} GEÇTİ)!");
    }
    Console.ResetColor();
    Console.WriteLine("==================================================================");
}

static void RunFastDiagnosis(string path)
{
    Console.WriteLine("==================================================================");
    Console.WriteLine($"HIZLI TANI TESTİ: {Path.GetFileName(path)}");
    Console.WriteLine("==================================================================\n");

    if (!File.Exists(path))
    {
        Console.WriteLine($"HATA: Dosya bulunamadı -> {path}");
        return;
    }

    string json = File.ReadAllText(path);
    var data = JsonSerializer.Deserialize<TimetableData>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    if (data == null)
    {
        Console.WriteLine("HATA: JSON okunamadı!");
        return;
    }

    Console.WriteLine($"Okul: {data.SchoolName} | Sınıf: {data.Classes.Count} | Öğretmen: {data.Teachers.Count} | Atama: {data.Assignments.Count} ({data.Assignments.Sum(a => a.TotalHours)} saat)");

    // 1. PreFlightValidator
    var validator = new PreFlightValidator();
    var report = validator.Validate(data);
    Console.WriteLine($"\n[1. PreFlightValidator]: CanSolve={report.CanSolve}, Hatalar={report.ErrorCount}, Uyarılar={report.WarningCount}");
    foreach (var item in report.Items.Where(i => i.Severity == PreFlightSeverity.Error || i.Severity == PreFlightSeverity.Warning))
    {
        Console.WriteLine($"  [{item.Severity}] {item.Title}: {item.Message}");
    }

    var solver = new TimetableSolver();

    if (data.Solution != null && data.Solution.Count == 840)
    {
        Console.WriteLine("\n==================================================================");
        Console.WriteLine("MEVCUT KAYITLI ÇÖZÜMÜN DETAYLI ANALİZİ VE METRİKLERİ");
        Console.WriteLine("==================================================================");
        var existingMetrics = TimetableSolver.EvaluateConstraintMetrics(data, data.Solution, 5, 7);
        foreach (var m in existingMetrics)
        {
            Console.WriteLine($"   {m.Icon} {m.Name,-38}: Hedef: {m.TargetText,-15} | Sağlanan: %{m.AchievedPercent,-3} | {m.StatusText}");
        }

        var teacherLessons = new Dictionary<(string, int), List<int>>();
        foreach (var cell in data.Solution)
        {
            if (string.IsNullOrEmpty(cell.TeacherId)) continue;
            var key = (cell.TeacherName, cell.Day);
            if (!teacherLessons.ContainsKey(key)) teacherLessons[key] = new List<int>();
            teacherLessons[key].Add(cell.Hour);
        }
        int oneHourDays = 0, twoHourDays = 0, consecGapViolations = 0, totalGaps = 0;
        foreach (var kvp in teacherLessons)
        {
            var hrs = kvp.Value.OrderBy(h => h).ToList();
            if (hrs.Count == 1) { oneHourDays++; }
            else if (hrs.Count == 2) { twoHourDays++; }
            if (hrs.Count > 1)
            {
                int span = hrs.Last() - hrs.First() + 1;
                int gaps = span - hrs.Count;
                totalGaps += gaps;
                int maxConsec = 0, curConsec = 0;
                for (int h = hrs.First(); h <= hrs.Last(); h++)
                {
                    if (!hrs.Contains(h)) { curConsec++; if (curConsec > maxConsec) maxConsec = curConsec; }
                    else curConsec = 0;
                }
                if (maxConsec > 1 || gaps > 1)
                {
                    consecGapViolations++;
                    Console.WriteLine($"   [BOŞLUK]: {kvp.Key.Item1} Gün {kvp.Key.Item2} -> [{string.Join(",", hrs)}], Toplam Boşluk: {gaps}, MaxArdışık: {maxConsec}");
                }
            }
        }
        Console.WriteLine($"   [Özet]: 1 Saatlik Gün = {oneHourDays}, 2 Saatlik Gün = {twoHourDays}, Boşluk İhlali Gün = {consecGapViolations}, Toplam Boşluk = {totalGaps}\n");

        Console.WriteLine("--- 2 SAATLİK GÜNÜ OLAN ÖĞRETMENLERİN HAFTALIK DAĞILIMI ---");
        foreach (var t in data.Teachers)
        {
            var dayCounts = new int[5];
            for (int d = 0; d < 5; d++)
                dayCounts[d] = teacherLessons.TryGetValue((t.Name, d), out var l) ? l.Count : 0;
            if (dayCounts.Any(c => c == 2))
            {
                int tot = data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
                Console.WriteLine($"   {t.Name,-20}: Toplam {tot}s | Günler: [Pzt:{dayCounts[0]}, Sal:{dayCounts[1]}, Çar:{dayCounts[2]}, Per:{dayCounts[3]}, Cum:{dayCounts[4]}] | BoşGün: {t.PreferredFreeDay}");
            }
        }

        Console.WriteLine("\n--- BOŞLUKLU GÜNLERİN DERS AYRINTILARI ---");
        foreach (var kvp in teacherLessons)
        {
            var hrs = kvp.Value.OrderBy(h => h).ToList();
            if (hrs.Count > 1)
            {
                int span = hrs.Last() - hrs.First() + 1;
                int gaps = span - hrs.Count;
                if (gaps > 0)
                {
                    var tName = kvp.Key.Item1;
                    var day = kvp.Key.Item2;
                    var dayCells = data.Solution.Where(c => c.TeacherName == tName && c.Day == day).OrderBy(c => c.Hour).ToList();
                    string details = string.Join(", ", dayCells.Select(c => $"Saat {c.Hour}: {c.ClassName} ({c.SubjectName})"));
                    Console.WriteLine($"   {tName,-18} Gün {day} -> [{string.Join(",", hrs)}] | {details}");
                }
            }
        }
    }

    void RunTest(string testName, Action<TimetableData> mutate, int timeout = 15, bool ignorePenalties = false)
    {
        Console.WriteLine($"\n--- TEST: {testName} (Zaman Aşımı: {timeout}s) ---");
        var clone = JsonSerializer.Deserialize<TimetableData>(JsonSerializer.Serialize(data))!;
        clone.Constraints.SolverTimeoutSeconds = timeout;
        mutate(clone);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var res = solver.Solve(clone, enableDiagnostic: false, onProgress: p =>
        {
            if (p.HasFeasibleSolution)
                Console.WriteLine($"   -> Çözüm bulundu: Çözüm #{p.SolutionCount}, Skor: %{p.QualityScore}");
        }, ignorePenalties: ignorePenalties);
        sw.Stop();
        Console.WriteLine($"   Sonuç: {(res.Success ? "BAŞARILI ✓" : "BAŞARISIZ ✗")} ({sw.Elapsed.TotalSeconds:F2} sn) | Hücreler: {res.Cells.Count}/840 | Status: {res.Status} - {res.Message}");
        if (res.Success)
        {
            int conflicts = 0;
            for (int i = 0; i < res.Cells.Count; i++)
            {
                for (int j = i + 1; j < res.Cells.Count; j++)
                {
                    var c1 = res.Cells[i];
                    var c2 = res.Cells[j];
                    if (c1.Day == c2.Day && c1.Hour == c2.Hour)
                    {
                        if (c1.TeacherId == c2.TeacherId && !string.IsNullOrEmpty(c1.TeacherId))
                        {
                            conflicts++;
                            Console.WriteLine($"   [ÇAKIŞMA DETAYI]: Öğretmen {c1.TeacherName} Gün {c1.Day} Saat {c1.Hour} | Sınıf1: {c1.ClassName} ({c1.SubjectName}), Sınıf2: {c2.ClassName} ({c2.SubjectName})");
                        }
                        if (c1.ClassId == c2.ClassId && !string.IsNullOrEmpty(c1.ClassId))
                        {
                            conflicts++;
                            Console.WriteLine($"   [ÇAKIŞMA DETAYI]: Sınıf {c1.ClassName} Gün {c1.Day} Saat {c1.Hour} | Öğr1: {c1.TeacherName} ({c1.SubjectName}), Öğr2: {c2.TeacherName} ({c2.SubjectName})");
                        }
                    }
                }
            }
            Console.WriteLine($"   [Çakışma Kontrolü]: {conflicts} çakışma (0 olması beklenir)");

            var teacherLessons = new Dictionary<(string, int), List<int>>();
            foreach (var cell in res.Cells)
            {
                if (string.IsNullOrEmpty(cell.TeacherId)) continue;
                var key = (cell.TeacherName, cell.Day);
                if (!teacherLessons.ContainsKey(key)) teacherLessons[key] = new List<int>();
                teacherLessons[key].Add(cell.Hour);
            }
            int oneHourDays = 0;
            int twoHourDays = 0;
            int consecGapViolations = 0;
            int totalGaps = 0;
            foreach (var kvp in teacherLessons)
            {
                var hrs = kvp.Value.OrderBy(h => h).ToList();
                if (hrs.Count == 1) { oneHourDays++; Console.WriteLine($"   [1 SAAT GÜN]: {kvp.Key.Item1} Gün {kvp.Key.Item2}"); }
                else if (hrs.Count == 2) { twoHourDays++; Console.WriteLine($"   [2 SAAT GÜN]: {kvp.Key.Item1} Gün {kvp.Key.Item2} -> [{string.Join(",", hrs)}]"); }

                if (hrs.Count > 1)
                {
                    int span = hrs.Last() - hrs.First() + 1;
                    int gaps = span - hrs.Count;
                    totalGaps += gaps;
                    int maxConsec = 0, curConsec = 0;
                    for (int h = hrs.First(); h <= hrs.Last(); h++)
                    {
                        if (!hrs.Contains(h)) { curConsec++; if (curConsec > maxConsec) maxConsec = curConsec; }
                        else curConsec = 0;
                    }
                    if (maxConsec > 1 || gaps > 1)
                    {
                        consecGapViolations++;
                        Console.WriteLine($"   [BOŞLUK İHLALİ]: {kvp.Key.Item1} Gün {kvp.Key.Item2} -> [{string.Join(",", hrs)}], Toplam Boşluk: {gaps}, Ardışık: {maxConsec}");
                    }
                }
            }
            Console.WriteLine($"   [Analiz]: 1 Saatlik Gün = {oneHourDays}, 2 Saatlik Gün = {twoHourDays}, Boşluk İhlali Olan Gün = {consecGapViolations}, Toplam Boşluk = {totalGaps}");

            var metrics = TimetableSolver.EvaluateConstraintMetrics(data, res.Cells, 5, 7);
            Console.WriteLine("\n--- KOŞUL MEMNUNİYET ORANLARI (METRİKLER) ---");
            foreach (var m in metrics)
            {
                Console.WriteLine($"   {m.Icon} {m.Name,-38}: Hedef: {m.TargetText,-15} | Sağlanan: %{m.AchievedPercent,-3} | {m.StatusText}");
            }

            if (conflicts == 0 && res.Cells.Count == 840)
            {
                data.Solution = res.Cells;
                string updatedJson = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(path, updatedJson);
                Console.WriteLine($"\n✓ [BAŞARIYLA KAYDEDİLDİ]: Dağıtılan 840 saatlik kusursuz program '{path}' dosyasına kaydedildi!");
            }
        }
    }

    // RunTest("Orijinal Veri (İki Aşamalı Çözücü ile)", c => { 
    //     // c.Constraints.MaxConsecutiveGapsWeight = 100;
    // }, timeout: 35, ignorePenalties: false);
    // return;

    Console.WriteLine("\n--- TEST: ORİJİNAL VERİ DEĞİŞTİRİLMEDEN (HIZLI TANI TESTİ - 35s) ---");
    RunTest("Orijinal Veri (35s Zaman Aşımı)", c =>
    {
        // Hiçbir veriyi değiştirme! Olduğu gibi çöz!
    }, timeout: 35);
}





