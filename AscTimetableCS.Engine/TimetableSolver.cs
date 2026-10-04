using Google.OrTools.Sat;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Engine;

public class SolverResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public double SolveDurationSeconds { get; set; }
    public List<ScheduleCell> Cells { get; set; } = [];
    public List<string> ConflictWarnings { get; set; } = [];
    public DiagnosticReport? Diagnostic { get; set; }
}

public class SolverProgressInfo
{
    public string Stage { get; set; } = string.Empty;
    public int Percent { get; set; }
    public string Detail { get; set; } = string.Empty;
    public bool HasFeasibleSolution { get; set; }
    public double? BestObjectiveValue { get; set; }
    public long SolutionCount { get; set; }
    public int QualityScore { get; set; }
    public List<ConstraintSatisfactionItem> ConstraintMetrics { get; set; } = [];
}

public class TimetableSolver
{
    private record BlockPiece(LessonAssignment Assignment, int BlockIndex, int Duration, string PieceId);

    private class InternalSolutionCallback : CpSolverSolutionCallback
    {
        private readonly Action<long, double, List<ConstraintSatisfactionItem>> _onSolution;
        private readonly Dictionary<(int PieceIndex, int Day, int StartH), BoolVar> _xVars;
        private readonly List<BlockPiece> _pieces;
        private readonly TimetableData _data;
        private readonly int _nDays;
        private readonly int _nHours;

        public long Count { get; private set; }
        public double BestObj { get; private set; } = double.MaxValue;

        public InternalSolutionCallback(
            Action<long, double, List<ConstraintSatisfactionItem>> onSolution,
            Dictionary<(int PieceIndex, int Day, int StartH), BoolVar> xVars,
            List<BlockPiece> pieces,
            TimetableData data,
            int nDays,
            int nHours)
        {
            _onSolution = onSolution;
            _xVars = xVars;
            _pieces = pieces;
            _data = data;
            _nDays = nDays;
            _nHours = nHours;
        }

        private long _lastCallbackTimestamp = 0;

        public override void OnSolutionCallback()
        {
            Count++;
            double obj = ObjectiveValue();
            if (obj < BestObj) BestObj = obj;

            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double msSinceLast = System.Diagnostics.Stopwatch.GetElapsedTime(_lastCallbackTimestamp, now).TotalMilliseconds;

            // İlk çözümde veya son değerlendirmeden beri en az 350ms geçmişse UI'a karne raporu üret
            // (Böylece motor arama gücünü interop/LINQ ile harcamaz, arayüz sıfır kasma ile akıcı kalır)
            if (Count == 1 || msSinceLast >= 350)
            {
                _lastCallbackTimestamp = now;

                var placements = new List<(BlockPiece Piece, int Day, int StartH)>();
                for (int p = 0; p < _pieces.Count; p++)
                {
                    var piece = _pieces[p];
                    bool found = false;
                    for (int d = 0; d < _nDays; d++)
                    {
                        for (int startH = 0; startH <= _nHours - piece.Duration; startH++)
                        {
                            if (_xVars.TryGetValue((p, d, startH), out var bv) && BooleanValue(bv))
                            {
                                placements.Add((piece, d, startH));
                                found = true;
                                break;
                            }
                        }
                        if (found) break;
                    }
                }

                var metrics = EvaluateConstraintMetrics(_data, placements, _nDays, _nHours);
                _onSolution(Count, obj, metrics);
            }
        }
    }

    /// <summary>
    /// Okul verilerini ve kısıtların katılığını analiz ederek ideal arama süresi aralığını (sn) tahmin eder.
    /// </summary>
    public static (int minSeconds, int maxSeconds) EstimateSolveDurationRange(TimetableData data)
    {
        if (data == null) return (5, 20);

        int classCount = data.Classes.Count;
        int teacherCount = data.Teachers.Count;

        double baseSec = 4.0 + (classCount * 0.4) + (teacherCount * 0.25);

        var c = data.Constraints;
        if (c != null)
        {
            if (c.MaxConsecutiveGaps == 0 && c.MaxConsecutiveGapsWeight >= 100) baseSec += 8.0;
            if (c.PreventConsecutiveSameClassLessons && c.ConsecutiveSameClassLessonsWeight >= 100) baseSec += 4.0;
            if (c.ProtectPostPhysicalEducation && c.ProtectPostPEWeight >= 100) baseSec += 3.0;
            if (c.EnforceTeacherMinDailyLessons && c.TeacherMinDailyLessonsWeight >= 100) baseSec += 3.0;
            if (c.SpreadFullDayWeight >= 100) baseSec += 4.0;
        }

        int closedSlots = data.Teachers.Sum(t => t.UnavailableSlots?.Count ?? 0);
        int freeDayRequests = data.Teachers.Count(t => t.PreferredFreeDay >= 0 && t.PreferredFreeDay <= 4);
        baseSec += closedSlots * 0.1;
        baseSec += freeDayRequests * 0.4;

        int minSec = Math.Max(3, (int)Math.Round(baseSec * 0.6));
        int maxSec = Math.Max(minSec + 10, (int)Math.Round(baseSec * 2.2));

        return (minSec, Math.Min(120, maxSec));
    }

    /// <summary>
    /// Geriye dönük uyumluluk için tekil saniye tahmini
    /// </summary>
    public static int EstimateSolveDurationSeconds(TimetableData data)
    {
        var (minSec, maxSec) = EstimateSolveDurationRange(data);
        return (minSec + maxSec) / 2;
    }

    public SolverResult Solve(
        TimetableData data, 
        bool enableDiagnostic = true, 
        Action<SolverProgressInfo>? onProgress = null, 
        CancellationToken cancellationToken = default,
        bool isAlternative = false,
        int? randomSeed = null,
        Func<bool>? acceptBestRequested = null)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        
        // Dağıtım öncesi tüm öğretmen, sınıf, ders ID ve isim ilişkilerini tam senkronize et
        AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(data);

        var model = new CpModel();

        int seed = randomSeed ?? (isAlternative ? Random.Shared.Next(1, 1000000) : 0);

        int nDays = data.Constraints.DaysPerWeek;
        int nHours = data.Constraints.HoursPerDay;

        // 1. Ders Bloklarını Parçalara Ayır (Örn: 2+2 -> 2 saatlik 2 ayrı blok)
        int totalAssignedHours = data.Assignments.Sum(a => a.TotalHours);
        onProgress?.Invoke(new SolverProgressInfo
        {
            Stage = isAlternative ? "1. Alternatif Atamalar Analiz Ediliyor" : "1. Ders Atamaları Analiz Ediliyor",
            Percent = 15,
            Detail = $"{data.Assignments.Count} ders ataması ({totalAssignedHours} saat) inceleniyor..."
        });

        var pieces = new List<BlockPiece>();
        foreach (var assignment in data.Assignments)
        {
            var blocks = assignment.GetBlocks();
            for (int b = 0; b < blocks.Count; b++)
            {
                pieces.Add(new BlockPiece(assignment, b, blocks[b], $"{assignment.Id}_b{b}"));
            }
        }

        if (isAlternative)
        {
            // Alternatif modda karar değişkeni sırasını değiştirerek farklı arama dallarını keşfet
            var rnd = new Random(seed);
            pieces = pieces.OrderBy(_ => rnd.Next()).ToList();
        }

        // 2. Karar Değişkenleri: X[pieceIndex, day, startHour]
        onProgress?.Invoke(new SolverProgressInfo
        {
            Stage = "2. Matematiksel Çözüm Modeli Kuruluyor",
            Percent = 35,
            Detail = $"{data.Teachers.Count} öğretmen ve {data.Classes.Count} sınıf için karar değişkenleri oluşturuluyor..."
        });
        // X[p, d, h] == 1 -> p bloğu d gününün h saatinde başlıyor.
        var xVars = new Dictionary<(int pieceIdx, int day, int hour), BoolVar>();

        for (int p = 0; p < pieces.Count; p++)
        {
            var piece = pieces[p];
            for (int d = 0; d < nDays; d++)
            {
                // Bloğun gün içine sığması gerekir (h + duration <= nHours)
                for (int h = 0; h <= nHours - piece.Duration; h++)
                {
                    xVars[(p, d, h)] = model.NewBoolVar($"x_{p}_{d}_{h}");
                }
            }
        }

        // KURAL 1: Her ders parçası tam olarak bir gün ve başlangıç saatine yerleştirilmelidir.
        for (int p = 0; p < pieces.Count; p++)
        {
            var piece = pieces[p];
            var possibleSlots = new List<BoolVar>();
            for (int d = 0; d < nDays; d++)
            {
                for (int h = 0; h <= nHours - piece.Duration; h++)
                {
                    possibleSlots.Add(xVars[(p, d, h)]);
                }
            }
            model.Add(LinearExpr.Sum(possibleSlots) == 1);
        }

        // Yardımcı Tablolar: Bir saat diliminde (d, h) bir sınıfın, öğretmenin veya özel dersliğin dersi var mı?
        var classOccupancy = new Dictionary<(string classId, int day, int hour), List<BoolVar>>();
        var teacherOccupancy = new Dictionary<(string teacherId, int day, int hour), List<BoolVar>>();
        var roomOccupancy = new Dictionary<(string roomId, int day, int hour), List<BoolVar>>();

        for (int d = 0; d < nDays; d++)
        {
            for (int h = 0; h < nHours; h++)
            {
                foreach (var c in data.Classes)
                    classOccupancy[(c.Id, d, h)] = [];

                foreach (var t in data.Teachers)
                    teacherOccupancy[(t.Id, d, h)] = [];

                foreach (var r in data.Classrooms)
                    roomOccupancy[(r.Id, d, h)] = [];
            }
        }

        for (int p = 0; p < pieces.Count; p++)
        {
            var piece = pieces[p];
            for (int d = 0; d < nDays; d++)
            {
                for (int startH = 0; startH <= nHours - piece.Duration; startH++)
                {
                    var varX = xVars[(p, d, startH)];
                    // Bu blok startH'den startH + Duration'a kadar kaplar
                    for (int offset = 0; offset < piece.Duration; offset++)
                    {
                        int currentH = startH + offset;
                        if (!string.IsNullOrEmpty(piece.Assignment.ClassId) && classOccupancy.ContainsKey((piece.Assignment.ClassId, d, currentH)))
                        {
                            classOccupancy[(piece.Assignment.ClassId, d, currentH)].Add(varX);
                        }
                        if (!string.IsNullOrEmpty(piece.Assignment.TeacherId) && teacherOccupancy.ContainsKey((piece.Assignment.TeacherId, d, currentH)))
                        {
                            teacherOccupancy[(piece.Assignment.TeacherId, d, currentH)].Add(varX);
                        }

                        // Birleştirilmiş sınıflar varsa onlar da bu saatte dolu sayılır
                        if (piece.Assignment.CombinedClassNames != null && piece.Assignment.CombinedClassNames.Count > 0)
                        {
                            foreach (var extraClass in piece.Assignment.CombinedClassNames)
                            {
                                var extraClsObj = data.Classes.FirstOrDefault(c => c.Name == extraClass);
                                if (extraClsObj != null && extraClsObj.Id != piece.Assignment.ClassId)
                                {
                                    classOccupancy[(extraClsObj.Id, d, currentH)].Add(varX);
                                }
                            }
                        }

                        // Özel derslik / kabin atanmışsa derslik doluluğuna ekle
                        if (!string.IsNullOrEmpty(piece.Assignment.ClassroomId) && roomOccupancy.ContainsKey((piece.Assignment.ClassroomId, d, currentH)))
                        {
                            roomOccupancy[(piece.Assignment.ClassroomId, d, currentH)].Add(varX);
                        }
                    }
                }
            }
        }

        // KURAL 1.1: İdareci Tarafından Kilitlenen / Sabitlenen Dersler (IsLocked)
        // Eğer önceki çözümde kilitlenmiş hücreler varsa, bu dersler tam olarak kilitli gün ve saatlerine sabitlenir.
        if (data.Solution != null && data.Solution.Count > 0)
        {
            var lockedCells = data.Solution.Where(c => c.IsLocked).ToList();
            foreach (var lc in lockedCells)
            {
                if (lc.Day < 0 || lc.Day >= nDays || lc.Hour < 0 || lc.Hour >= nHours) continue;

                var candidatePieceIndices = new List<int>();
                for (int p = 0; p < pieces.Count; p++)
                {
                    var pAssign = pieces[p].Assignment;
                    bool match = (!string.IsNullOrEmpty(lc.AssignmentId) && pAssign.Id == lc.AssignmentId) ||
                                 (pAssign.ClassId == lc.ClassId && pAssign.TeacherId == lc.TeacherId && pAssign.SubjectName == lc.SubjectName);
                    if (match)
                    {
                        candidatePieceIndices.Add(p);
                    }
                }

                if (candidatePieceIndices.Count > 0)
                {
                    var coveringVars = new List<BoolVar>();
                    foreach (int p in candidatePieceIndices)
                    {
                        var piece = pieces[p];
                        int minStart = Math.Max(0, lc.Hour - piece.Duration + 1);
                        int maxStart = Math.Min(lc.Hour, nHours - piece.Duration);
                        for (int sH = minStart; sH <= maxStart; sH++)
                        {
                            if (xVars.TryGetValue((p, lc.Day, sH), out var v))
                            {
                                coveringVars.Add(v);
                            }
                        }
                    }

                    if (coveringVars.Count > 0)
                    {
                        model.Add(LinearExpr.Sum(coveringVars) >= 1);
                    }
                }
            }
        }

        // KURAL 2: Sınıf Çakışması Engelleme & Sınıf Günlük Maksimum Ders Saati Sınırı
        // (Örn: İlkokul sınıfları günde en fazla 6 saat ders alır, 7. saatte ders alamaz; Ortaokul 7 saat, İmam Hatip/Lise 8 saat)
        foreach (var c in data.Classes)
        {
            int maxDailyForClass = c.MaxHoursPerDay > 0 ? Math.Min(nHours, c.MaxHoursPerDay) : nHours;
            for (int d = 0; d < nDays; d++)
            {
                for (int h = 0; h < nHours; h++)
                {
                    var list = classOccupancy[(c.Id, d, h)];
                    if (list.Count > 0)
                    {
                        if (h >= maxDailyForClass)
                        {
                            // Sınıfın günlük saat sınırını aşan saatlere ders verilmesi KESİNLİKLE YASAKTIR.
                            foreach (var v in list)
                            {
                                model.Add(v == 0);
                            }
                        }
                        else
                        {
                            model.AddAtMostOne(list);
                        }
                    }
                }
            }
        }

        // KURAL 3: Öğretmen Çakışması Engelleme (Bir öğretmen aynı saatte en fazla 1 sınıfta olabilir)
        foreach (var t in data.Teachers)
        {
            for (int d = 0; d < nDays; d++)
            {
                for (int h = 0; h < nHours; h++)
                {
                    var list = teacherOccupancy[(t.Id, d, h)];
                    if (list.Count > 0)
                    {
                        model.AddAtMostOne(list);
                    }
                }
            }
        }

        // KURAL 3.1: Özel Derslik / Kabin Kapasite Kısıtı (Fen Lab, Bilişim Sınıfı, Spor Salonu vb.)
        foreach (var r in data.Classrooms)
        {
            for (int d = 0; d < nDays; d++)
            {
                for (int h = 0; h < nHours; h++)
                {
                    var list = roomOccupancy[(r.Id, d, h)];
                    if (list.Count > 0)
                    {
                        if (r.Capacity <= 1)
                        {
                            model.AddAtMostOne(list);
                        }
                        else
                        {
                            model.Add(LinearExpr.Sum(list) <= r.Capacity);
                        }
                    }
                }
            }
        }

        // KURAL 4: Öğretmenin Okulda Olamayacağı Saatler (Unavailable Times)
        foreach (var t in data.Teachers)
        {
            foreach (var slot in t.UnavailableSlots)
            {
                if (slot.Day >= 0 && slot.Day < nDays && slot.Hour >= 0 && slot.Hour < nHours)
                {
                    var list = teacherOccupancy[(t.Id, slot.Day, slot.Hour)];
                    foreach (var v in list)
                    {
                        model.Add(v == 0);
                    }
                }
            }
        }

        // KURAL 5: Aynı dersin bloklarını farklı günlere yayma
        // (Örn: Matematik 2+2 ise iki blok farklı günlerde olsun)
        var assignmentPieces = pieces.GroupBy(p => p.Assignment.Id);
        foreach (var group in assignmentPieces)
        {
            var groupList = group.ToList();
            if (groupList.Count > 1)
            {
                var teacher = data.Teachers.FirstOrDefault(t => t.Id == groupList[0].Assignment.TeacherId);
                bool enforceSpread = teacher != null && teacher.HasCustomConstraints 
                    ? teacher.CustomSpreadLessonsOverDays 
                    : data.Constraints.SpreadLessonsOverDays;

                if (!enforceSpread) continue;

                int maxPiecesPerDay = Math.Max(1, (int)Math.Ceiling((double)groupList.Count / nDays));
                for (int d = 0; d < nDays; d++)
                {
                    var dayVars = new List<BoolVar>();
                    foreach (var piece in groupList)
                    {
                        int pIdx = pieces.IndexOf(piece);
                        for (int h = 0; h <= nHours - piece.Duration; h++)
                        {
                            dayVars.Add(xVars[(pIdx, d, h)]);
                        }
                    }
                    // Aynı dersin blokları günlere dengeli yayılsın (varsayılan 1, parça sayısı gün sayısını aşıyorsa eşit tavan)
                    model.Add(LinearExpr.Sum(dayVars) <= maxPiecesPerDay);
                }
            }
        }

        // CEZA PUANLARI LİSTESİ (Soft Constraints / aSc TimeTables Kalite Optimizasyonu)
        var penalties = new List<LinearExpr>();

        // KURAL 6 (aSc Standardı - ARDIŞIK BOŞLUK SINIRI VE TÜM GÜN OKULDA TUTMA):
        // "Öğretmenlerin gün içindeki dersleri arasında peş peşe boşluk sınırı"
        // 0: Hiç boşluk olamaz (kesintisiz blok)
        // 1: En fazla 1 saat tek boşluk serbest (2 saat üst üste boşluk YASAK)
        // 2: En fazla 2 saat peş peşe boşluk serbest (3 saat üst üste boşluk YASAK)
        // >= 3: Boşluk sınırı yok (Sınırsız serbest)
        foreach (var t in data.Teachers)
        {
            // Öğretmen için özel kısıtlama açık mı, yoksa genel kuralları mı miras alıyor?
            bool keepFullDay = t.HasCustomConstraints
                ? t.KeepAtSchoolFullDay
                : (t.KeepAtSchoolFullDay || (data.Constraints.KeepTeachersAtSchoolFullDay && data.Constraints.SpreadFullDayWeight > 0));

            int gapWeight = t.HasCustomConstraints
                ? t.CustomMaxConsecutiveGapsWeight
                : data.Constraints.MaxConsecutiveGapsWeight;
            int effectiveConsecutiveGaps = t.HasCustomConstraints
                ? t.CustomMaxConsecutiveGaps
                : data.Constraints.MaxConsecutiveGaps;

            int effectiveDailyGapsLimit = t.HasCustomConstraints
                ? t.MaxGapsPerDay
                : data.Constraints.MaxTotalGapsPerDay;

            int effectiveWeeklyGapsLimit = t.HasCustomConstraints
                ? t.CustomMaxGapsPerWeek
                : data.Constraints.MaxGapsPerWeek;

            var weeklyGaps = new List<BoolVar>();

            for (int d = 0; d < nDays; d++)
            {
                var hasClass = new BoolVar[nHours];
                for (int h = 0; h < nHours; h++)
                {
                    var activeList = teacherOccupancy[(t.Id, d, h)];
                    if (activeList.Count > 0)
                    {
                        var b = model.NewBoolVar($"tch_{t.Id}_d{d}_h{h}");
                        // hasClass == 1 ancak ve ancak activeList'ten biri 1 ise
                        model.Add(LinearExpr.Sum(activeList) == b);
                        hasClass[h] = b;
                    }
                    else
                    {
                        var b = model.NewBoolVar($"tch_{t.Id}_d{d}_h{h}_zero");
                        model.Add(b == 0);
                        hasClass[h] = b;
                    }
                }

                // hasBefore[h]: saat 0..(h-1) arasında ders var mı?
                var hasBefore = new BoolVar[nHours];
                // hasAfter[h]: saat (h+1)..(nHours-1) arasında ders var mı?
                var hasAfter = new BoolVar[nHours];

                for (int h = 0; h < nHours; h++)
                {
                    hasBefore[h] = model.NewBoolVar($"before_{t.Id}_d{d}_h{h}");
                    hasAfter[h] = model.NewBoolVar($"after_{t.Id}_d{d}_h{h}");

                    var beforeVars = hasClass.Take(h).ToList();
                    if (beforeVars.Count > 0)
                    {
                        model.AddMaxEquality(hasBefore[h], beforeVars);
                    }
                    else
                    {
                        model.Add(hasBefore[h] == 0);
                    }

                    var afterVars = hasClass.Skip(h + 1).ToList();
                    if (afterVars.Count > 0)
                    {
                        model.AddMaxEquality(hasAfter[h], afterVars);
                    }
                    else
                    {
                        model.Add(hasAfter[h] == 0);
                    }
                }

                // Sert Kısıtlar (Hard Constraints) or Soft Constraints based on MaxConsecutiveGapsWeight:
                if (!keepFullDay && gapWeight > 0)
                {
                    var dailyGaps = new List<BoolVar>();
                    for (int h = 0; h < nHours; h++)
                    {
                        var isGap = model.NewBoolVar($"gap_{t.Id}_d{d}_h{h}");
                        model.Add(hasBefore[h] + hasAfter[h] + (1 - hasClass[h]) <= 2 + isGap);
                        dailyGaps.Add(isGap);
                        penalties.Add(isGap * Math.Max(15, gapWeight * 8));
                    }
                    weeklyGaps.AddRange(dailyGaps);

                    // 1. Ardışık Boşluk Sınırı (0, 1, 2 Saat)
                    if (effectiveConsecutiveGaps == 0)
                    {
                        for (int h = 0; h < nHours; h++)
                        {
                            if (gapWeight >= 100)
                            {
                                model.Add(hasBefore[h] + hasAfter[h] + (1 - hasClass[h]) <= 2);
                            }
                            else
                            {
                                var v = model.NewBoolVar($"viol_gap0_{t.Id}_d{d}_h{h}");
                                model.Add(hasBefore[h] + hasAfter[h] + (1 - hasClass[h]) <= 2 + v);
                                penalties.Add(v * (gapWeight * 12));
                            }
                        }
                    }
                    else if (effectiveConsecutiveGaps == 1)
                    {
                        for (int h = 0; h < nHours - 1; h++)
                        {
                            if (gapWeight >= 100)
                            {
                                model.Add(hasBefore[h] + hasAfter[h + 1] + (1 - hasClass[h]) + (1 - hasClass[h + 1]) <= 3);
                            }
                            else
                            {
                                var v = model.NewBoolVar($"viol_gap1_{t.Id}_d{d}_h{h}");
                                model.Add(hasBefore[h] + hasAfter[h + 1] + (1 - hasClass[h]) + (1 - hasClass[h + 1]) <= 3 + v);
                                penalties.Add(v * (gapWeight * 12));
                            }
                        }
                    }
                    else if (effectiveConsecutiveGaps == 2)
                    {
                        for (int h = 0; h < nHours - 2; h++)
                        {
                            if (gapWeight >= 100)
                            {
                                model.Add(hasBefore[h] + hasAfter[h + 2] + (1 - hasClass[h]) + (1 - hasClass[h + 1]) + (1 - hasClass[h + 2]) <= 4);
                            }
                            else
                            {
                                var v = model.NewBoolVar($"viol_gap2_{t.Id}_d{d}_h{h}");
                                model.Add(hasBefore[h] + hasAfter[h + 2] + (1 - hasClass[h]) + (1 - hasClass[h + 1]) + (1 - hasClass[h + 2]) <= 4 + v);
                                penalties.Add(v * (gapWeight * 12));
                            }
                        }
                    }

                    // 2. Günlük Toplam Boşluk Sınırı (MaxTotalGapsPerDay)
                    int allowedDailyGaps = effectiveDailyGapsLimit;
                    if (t.MaxGapsPerDay > 0 && !t.HasCustomConstraints) allowedDailyGaps = Math.Min(allowedDailyGaps, t.MaxGapsPerDay);
                    if (effectiveConsecutiveGaps == 0) allowedDailyGaps = 0;
                    else if (effectiveConsecutiveGaps == 1 && allowedDailyGaps < 1) allowedDailyGaps = 1;

                    if (allowedDailyGaps >= 0)
                    {
                        if (gapWeight >= 100)
                        {
                            // %100 ZORUNLU (SERT KISIT): Günlük toplam boşluk sayısı izin verilen limiti ASLA geçemez!
                            model.Add(LinearExpr.Sum(dailyGaps) <= allowedDailyGaps);
                        }
                        else
                        {
                            var excessDaily = model.NewIntVar(0, nHours, $"excess_dgap_{t.Id}_d{d}");
                            model.Add(LinearExpr.Sum(dailyGaps) - allowedDailyGaps <= excessDaily);
                            penalties.Add(excessDaily * (gapWeight * 20));
                        }
                    }
                }

                // ÖZEL TALEP KURALI: İLK VE SON DERS SAATİNE YAYMA (TÜM GÜN OKULDA TUTMA)
                if (keepFullDay && t.PreferredFreeDay != d)
                {
                    int spreadWeight = t.HasCustomConstraints ? t.CustomSpreadFullDayWeight : data.Constraints.SpreadFullDayWeight;
                    if (spreadWeight > 0)
                    {
                        var dayLessonsList = new List<BoolVar>();
                        for (int h = 0; h < nHours; h++) dayLessonsList.Add(hasClass[h]);
                        var sumDayLessons = LinearExpr.Sum(dayLessonsList);

                        // Öğretmenin o gün en az 3 dersi varsa (veya en az 2) ilk ve son saate yay
                        var eligible = model.NewBoolVar($"elg_fullday_{t.Id}_d{d}");
                        model.Add(sumDayLessons >= 3).OnlyEnforceIf(eligible);
                        model.Add(sumDayLessons < 3).OnlyEnforceIf(eligible.Not());

                        if (spreadWeight >= 100)
                        {
                            model.Add(hasClass[0] == 1).OnlyEnforceIf(eligible);
                            model.Add(hasClass[nHours - 1] == 1).OnlyEnforceIf(eligible);
                        }
                        else
                        {
                            int penaltyVal = spreadWeight * 10;
                            var missFirst = model.NewBoolVar($"miss_first_{t.Id}_d{d}");
                            model.Add(hasClass[0] == 1).OnlyEnforceIf(missFirst.Not());
                            penalties.Add(missFirst * penaltyVal);

                            var missLast = model.NewBoolVar($"miss_last_{t.Id}_d{d}");
                            model.Add(hasClass[nHours - 1] == 1).OnlyEnforceIf(missLast.Not());
                            penalties.Add(missLast * penaltyVal);
                        }
                    }
                }
            }

            // 3. Haftalık Toplam Boşluk Sınırı (MaxGapsPerWeek)
            if (effectiveWeeklyGapsLimit > 0 && gapWeight > 0 && !keepFullDay && weeklyGaps.Count > 0)
            {
                if (gapWeight >= 100)
                {
                    model.Add(LinearExpr.Sum(weeklyGaps) <= effectiveWeeklyGapsLimit);
                }
                else
                {
                    var excessWeek = model.NewIntVar(0, nDays * nHours, $"excess_wgap_{t.Id}");
                    model.Add(LinearExpr.Sum(weeklyGaps) - effectiveWeeklyGapsLimit <= excessWeek);
                    penalties.Add(excessWeek * (gapWeight * 12));
                }
            }
        }

        // KURAL 7: Öğretmen Günlük Maksimum Ders Saati Kısıtı (Soft Constraint)
        onProgress?.Invoke(new SolverProgressInfo
        {
            Stage = "3. Dağıtım Kısıtlamaları ve Kurallar Yükleniyor",
            Percent = 55,
            Detail = "Öğretmen boş günleri, ardışık ders limitleri ve sınıf kuralları işleniyor..."
        });
        foreach (var t in data.Teachers)
        {
            if (t.MaxHoursPerDay > 0 && t.MaxHoursPerDay < nHours)
            {
                for (int d = 0; d < nDays; d++)
                {
                    if (t.PreferredFreeDay == d) continue;

                    var dayHours = new List<LinearExpr>();
                    for (int h = 0; h < nHours; h++)
                    {
                        var list = teacherOccupancy[(t.Id, d, h)];
                        if (list.Count > 0) dayHours.Add(LinearExpr.Sum(list));
                    }
                    if (dayHours.Count > 0)
                    {
                        var excessDaily = model.NewIntVar(0, nHours, $"excess_day_{t.Id}_d{d}");
                        model.Add(LinearExpr.Sum(dayHours) - t.MaxHoursPerDay <= excessDaily);
                        penalties.Add(excessDaily * 20);
                    }
                }
            }
        }

        // KURAL 8: Öğretmen Aralıksız (Peş Peşe) En Fazla Ders Saati Kısıtı (Soft Constraint)
        // Haftalık ders yükü fazla ve boş günü olan öğretmenlerde matematiksel çözümsüzlüğü önler
        foreach (var t in data.Teachers)
        {
            if (t.MaxConsecutiveLessons > 0 && t.MaxConsecutiveLessons < nHours)
            {
                int windowSize = t.MaxConsecutiveLessons + 1;
                for (int d = 0; d < nDays; d++)
                {
                    if (t.PreferredFreeDay == d) continue;

                    for (int startH = 0; startH <= nHours - windowSize; startH++)
                    {
                        var windowVars = new List<LinearExpr>();
                        for (int offset = 0; offset < windowSize; offset++)
                        {
                            var list = teacherOccupancy[(t.Id, d, startH + offset)];
                            if (list.Count > 0) windowVars.Add(LinearExpr.Sum(list));
                        }
                        if (windowVars.Count == windowSize)
                        {
                            var excess = model.NewIntVar(0, windowSize, $"excess_consec_{t.Id}_d{d}_h{startH}");
                            model.Add(LinearExpr.Sum(windowVars) - t.MaxConsecutiveLessons <= excess);
                            penalties.Add(excess * 15);
                        }
                    }
                }
            }
        }

        // KURAL 9: Öğretmen Boş Gün Tercihi (Free Day)
        foreach (var t in data.Teachers)
        {
            if (t.PreferredFreeDay >= 0 && t.PreferredFreeDay < nDays)
            {
                for (int h = 0; h < nHours; h++)
                {
                    var list = teacherOccupancy[(t.Id, t.PreferredFreeDay, h)];
                    foreach (var v in list) model.Add(v == 0);
                }
            }
        }

        // KURAL 10: Sınıflarda Boş Ders (Pencere) Kesinlikle Yasak Kuralı
        if (!data.Constraints.AllowClassGaps)
        {
            foreach (var c in data.Classes)
            {
                if (c.AllowGaps) continue;

                for (int d = 0; d < nDays; d++)
                {
                    var hasClass = new BoolVar[nHours];
                    for (int h = 0; h < nHours; h++)
                    {
                        var list = classOccupancy[(c.Id, d, h)];
                        if (list.Count > 0)
                        {
                            var b = model.NewBoolVar($"cls_{c.Id}_d{d}_h{h}");
                            model.Add(LinearExpr.Sum(list) == b);
                            hasClass[h] = b;
                        }
                        else
                        {
                            var b = model.NewBoolVar($"cls_{c.Id}_d{d}_h{h}_0");
                            model.Add(b == 0);
                            hasClass[h] = b;
                        }
                    }

                    var hasBefore = new BoolVar[nHours];
                    var hasAfter = new BoolVar[nHours];

                    for (int h = 0; h < nHours; h++)
                    {
                        hasBefore[h] = model.NewBoolVar($"c_before_{c.Id}_d{d}_h{h}");
                        hasAfter[h] = model.NewBoolVar($"c_after_{c.Id}_d{d}_h{h}");

                        var bVars = hasClass.Take(h).ToList();
                        if (bVars.Count > 0) model.AddMaxEquality(hasBefore[h], bVars);
                        else model.Add(hasBefore[h] == 0);

                        var aVars = hasClass.Skip(h + 1).ToList();
                        if (aVars.Count > 0) model.AddMaxEquality(hasAfter[h], aVars);
                        else model.Add(hasAfter[h] == 0);
                    }

                    // Sınıfta ara ders boş olamaz: hasBefore[h] + hasAfter[h] + (1 - hasClass[h]) <= 2
                    for (int h = 0; h < nHours; h++)
                    {
                        model.Add(hasBefore[h] + hasAfter[h] + (1 - hasClass[h]) <= 2);
                    }
                }
            }
        }

        // KURAL 11: Zor Derslerin (Zorluk Seviyesi >= 4) Sabah Saatlerine Yerleştirilmesi
        if (data.Constraints.PreferHardLessonsInMorning && data.Constraints.PreferHardLessonsWeight > 0)
        {
            int weight = data.Constraints.PreferHardLessonsWeight;
            var hardAssignments = data.Assignments
                .Where(a => data.Subjects.FirstOrDefault(s => s.Id == a.SubjectId)?.MentalDemand >= 4)
                .Select(a => a.Id)
                .ToHashSet();

            for (int p = 0; p < pieces.Count; p++)
            {
                var piece = pieces[p];
                if (hardAssignments.Contains(piece.Assignment.Id))
                {
                    for (int d = 0; d < nDays; d++)
                    {
                        for (int startH = 0; startH <= nHours - piece.Duration; startH++)
                        {
                            // Son 2 saatte başlarsa ceza puanı ver (öğleden sonra son saate kalmasın)
                            if (startH >= nHours - 2)
                            {
                                if (weight >= 100)
                                {
                                    model.Add(xVars[(p, d, startH)] == 0);
                                }
                                else
                                {
                                    penalties.Add(xVars[(p, d, startH)] * (int)Math.Max(1, Math.Round(weight * 2.5)));
                                }
                            }
                        }
                    }
                }
            }
        }

        // KURAL 12: Öğretmen Günlük Minimum Ders ve Haftalık Maksimum Gün Sayısı (aSc Kuralı)
        var teacherDayTaught = new Dictionary<(string teacherId, int day), BoolVar>();
        foreach (var t in data.Teachers)
        {
            int totalTeacherHours = data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);

            for (int d = 0; d < nDays; d++)
            {
                var dayLessons = new List<LinearExpr>();
                for (int h = 0; h < nHours; h++)
                {
                    var list = teacherOccupancy[(t.Id, d, h)];
                    if (list.Count > 0) dayLessons.Add(LinearExpr.Sum(list));
                }

                var dayTaughtVar = model.NewBoolVar($"day_taught_{t.Id}_d{d}");
                teacherDayTaught[(t.Id, d)] = dayTaughtVar;

                if (dayLessons.Count > 0)
                {
                    var sumDay = LinearExpr.Sum(dayLessons);
                    model.Add(sumDay <= nHours * dayTaughtVar);
                    model.Add(sumDay >= dayTaughtVar);

                    // Eğer öğretmen o gün derse giriyorsa en az MinHoursPerDay ders alsın (1 saat için okula gelmeme tercihi)
                    bool enforceMinDaily = t.HasCustomConstraints 
                        ? t.CustomEnforceMinDailyLessons 
                        : data.Constraints.EnforceTeacherMinDailyLessons;
                    int minDailyWeight = t.HasCustomConstraints 
                        ? t.CustomMinDailyLessonsWeight 
                        : data.Constraints.TeacherMinDailyLessonsWeight;
                    int minSetting = t.HasCustomConstraints 
                        ? t.MinHoursPerDay 
                        : (t.MinHoursPerDay > 0 ? t.MinHoursPerDay : data.Constraints.TeacherMinDailyLessons);

                    if (enforceMinDaily && minDailyWeight > 0 && totalTeacherHours >= minSetting)
                    {
                        int minH = Math.Min(minSetting > 0 ? minSetting : 2, totalTeacherHours);
                        if (minDailyWeight >= 100)
                        {
                            model.Add(sumDay >= minH * dayTaughtVar);
                        }
                        else
                        {
                            var deficit = model.NewIntVar(0, minH, $"min_h_deficit_{t.Id}_d{d}");
                            model.Add(minH * dayTaughtVar - sumDay <= deficit);
                            penalties.Add(deficit * (minDailyWeight * 6));
                        }
                    }
                }
                else
                {
                    model.Add(dayTaughtVar == 0);
                }
            }

            // Öğretmen Esnek Boş Gün Kısıtı (Mümkün Olan 1, 2 veya 3 Gün Boş) ve Haftalık Maksimum Gün Kuralı
            int targetMaxDays = nDays;
            if (t.FlexibleFreeDaysCount > 0 && t.FlexibleFreeDaysCount < nDays)
            {
                targetMaxDays = Math.Min(targetMaxDays, nDays - t.FlexibleFreeDaysCount);
            }
            bool enforceMaxDays = t.HasCustomConstraints 
                ? t.CustomEnforceMaxDaysPerWeek 
                : data.Constraints.EnforceTeacherMaxDaysPerWeek;
            if (enforceMaxDays && t.MaxDaysPerWeek > 0 && t.MaxDaysPerWeek < nDays)
            {
                targetMaxDays = Math.Min(targetMaxDays, t.MaxDaysPerWeek);
            }

            if (targetMaxDays < nDays)
            {
                int maxAllowedDays = targetMaxDays;
                var weekDays = new List<BoolVar>();
                for (int d = 0; d < nDays; d++) weekDays.Add(teacherDayTaught[(t.Id, d)]);

                int effectiveMaxDaily = t.MaxHoursPerDay > 0 ? Math.Min(nHours, t.MaxHoursPerDay) : nHours;
                if (totalTeacherHours <= maxAllowedDays * effectiveMaxDaily)
                {
                    // Kesin Kural: Öğretmenin ders yükü açık günlere sığıyorsa sert kısıt olarak en fazla maxAllowedDays güne topla
                    // Böylece en az (nDays - maxAllowedDays) gün tamamen BOŞ (0 ders) kalır!
                    model.Add(LinearExpr.Sum(weekDays) <= maxAllowedDays);
                }
                else
                {
                    var excessDays = model.NewIntVar(0, nDays, $"excess_days_{t.Id}");
                    model.Add(LinearExpr.Sum(weekDays) - maxAllowedDays <= excessDays);
                    penalties.Add(excessDays * 100);
                }
            }
        }

        // KURAL 13: Sınıfların Günlük Ders Dağılım Dengesi (aSc Eşit Gün Dağılımı)
        if (data.Constraints.EnforceClassDailyBalance && data.Constraints.ClassDailyBalanceWeight > 0)
        {
            int weight = data.Constraints.ClassDailyBalanceWeight;
            foreach (var c in data.Classes)
            {
                int totalClassHours = data.Assignments.Where(a => a.ClassId == c.Id).Sum(a => a.TotalHours);
                if (totalClassHours <= 0) continue;

                int maxDailyForClass = c.MaxHoursPerDay > 0 ? Math.Min(nHours, c.MaxHoursPerDay) : nHours;
                int maxBlockSize = pieces.Where(p => p.Assignment.ClassId == c.Id).Select(p => p.Duration).DefaultIfEmpty(1).Max();
                int baseDaily = totalClassHours / nDays;
                int remainder = totalClassHours % nDays;
                int targetMaxDaily = Math.Min(maxDailyForClass, Math.Max(remainder > 0 ? baseDaily + 1 : baseDaily, maxBlockSize));
                int targetMinDaily = Math.Min(baseDaily, maxDailyForClass);

                for (int d = 0; d < nDays; d++)
                {
                    var dayClassHours = new List<LinearExpr>();
                    for (int h = 0; h < nHours; h++)
                    {
                        var list = classOccupancy[(c.Id, d, h)];
                        if (list.Count > 0) dayClassHours.Add(LinearExpr.Sum(list));
                    }

                    if (dayClassHours.Count > 0)
                    {
                        var sumHours = LinearExpr.Sum(dayClassHours);
                        // Tam haftalık ana sınıflar (örn: 30 veya 35 saatlik sınıflar için her gün tam kapasite)
                        if (totalClassHours >= nDays * (maxDailyForClass - 1))
                        {
                            if (weight >= 100)
                            {
                                model.Add(sumHours >= targetMinDaily);
                                model.Add(sumHours <= targetMaxDaily);
                            }
                            else
                            {
                                var under = model.NewIntVar(0, nHours, $"cls_under_{c.Id}_d{d}");
                                var over = model.NewIntVar(0, nHours, $"cls_over_{c.Id}_d{d}");
                                model.Add(targetMinDaily - sumHours <= under);
                                model.Add(sumHours - targetMaxDaily <= over);
                                int pen = weight * 12;
                                penalties.Add(under * pen);
                                penalties.Add(over * pen);
                            }
                        }
                        else
                        {
                            if (weight >= 100)
                            {
                                model.Add(sumHours <= targetMaxDaily);
                            }
                            else
                            {
                                var over = model.NewIntVar(0, nHours, $"cls_over_sub_{c.Id}_d{d}");
                                model.Add(sumHours - targetMaxDaily <= over);
                                penalties.Add(over * (weight * 12));
                            }
                        }
                    }
                }
            }
        }

        // KURAL 14: Sınıflarda Aynı Güne Aşırı Zor Ders Yığılmasını Engelleme (Pedagojik Koruma)
        if (data.Constraints.PreventHeavyDaysForClasses)
        {
            var heavyAssignmentIds = data.Assignments
                .Where(a =>
                {
                    var s = data.Subjects.FirstOrDefault(sub => sub.Id == a.SubjectId);
                    if (s == null) return false;
                    return s.MentalDemand >= 4 || 
                           s.Name.Contains("Matematik", StringComparison.OrdinalIgnoreCase) ||
                           s.Name.Contains("Fen", StringComparison.OrdinalIgnoreCase);
                })
                .Select(a => a.Id)
                .ToHashSet();

            foreach (var c in data.Classes)
            {
                var classHeavyPieces = pieces.Where(p => p.Assignment.ClassId == c.Id && heavyAssignmentIds.Contains(p.Assignment.Id)).ToList();
                if (classHeavyPieces.Count == 0) continue;

                for (int d = 0; d < nDays; d++)
                {
                    var heavyDayVars = new List<LinearExpr>();
                    foreach (var p in classHeavyPieces)
                    {
                        int pIdx = pieces.IndexOf(p);
                        for (int startH = 0; startH <= nHours - p.Duration; startH++)
                        {
                            if (xVars.ContainsKey((pIdx, d, startH)))
                            {
                                heavyDayVars.Add(xVars[(pIdx, d, startH)] * p.Duration);
                            }
                        }
                    }

                    if (heavyDayVars.Count > 0)
                    {
                        int limit = data.Constraints.MaxHeavyHoursPerDay > 0 ? data.Constraints.MaxHeavyHoursPerDay : 4;
                        var excessHeavy = model.NewIntVar(0, nHours, $"excess_heavy_{c.Id}_d{d}");
                        model.Add(LinearExpr.Sum(heavyDayVars) - limit <= excessHeavy);
                        penalties.Add(excessHeavy * 25);
                    }
                }
            }
        }

        // KURAL 15: Ders Blokları Arasında Gün Aralığı (aSc 2+2 Bloklarını Farklı Günlere Yayma)
        var spanAssignmentPieces = pieces.GroupBy(p => p.Assignment.Id);
        foreach (var group in spanAssignmentPieces)
        {
            var groupList = group.ToList();
            if (groupList.Count >= 2)
            {
                var teacher = data.Teachers.FirstOrDefault(t => t.Id == groupList[0].Assignment.TeacherId);
                bool enforceMinSpan = teacher != null && teacher.HasCustomConstraints 
                    ? teacher.CustomMinDaySpanBetweenBlocks 
                    : data.Constraints.EnforceMinDaySpanBetweenBlocks;

                if (!enforceMinSpan) continue;
                    for (int i = 0; i < groupList.Count - 1; i++)
                    {
                        var p1 = groupList[i];
                        var p2 = groupList[i + 1];
                        int idx1 = pieces.IndexOf(p1);
                        int idx2 = pieces.IndexOf(p2);

                        for (int d = 0; d < nDays - 1; d++)
                        {
                            var p1DayVars = new List<BoolVar>();
                            var p2NextDayVars = new List<BoolVar>();

                            for (int h = 0; h <= nHours - p1.Duration; h++) p1DayVars.Add(xVars[(idx1, d, h)]);
                            for (int h = 0; h <= nHours - p2.Duration; h++) p2NextDayVars.Add(xVars[(idx2, d + 1, h)]);

                            if (p1DayVars.Count > 0 && p2NextDayVars.Count > 0)
                            {
                                var bothConsecutive = model.NewBoolVar($"consec_blk_{idx1}_{idx2}_d{d}");
                                model.Add(LinearExpr.Sum(p1DayVars) + LinearExpr.Sum(p2NextDayVars) <= 1 + bothConsecutive);
                                penalties.Add(bothConsecutive * 15);
                            }
                        }
                    }
                }
            }

        // KURAL 16: Beden Eğitimi Sonrası Pedagojik Koruma (Ağır Ders Gelmesin)
        if (data.Constraints.ProtectPostPhysicalEducation && data.Constraints.ProtectPostPEWeight > 0)
        {
            int weight = data.Constraints.ProtectPostPEWeight;
            var peAssignmentIds = data.Assignments
                .Where(a =>
                {
                    var s = data.Subjects.FirstOrDefault(sub => sub.Id == a.SubjectId);
                    return s != null && (s.Name.Contains("Beden", StringComparison.OrdinalIgnoreCase) || s.Name.Contains("Spor", StringComparison.OrdinalIgnoreCase));
                })
                .Select(a => a.Id)
                .ToHashSet();

            var hardAssignmentIds = data.Assignments
                .Where(a =>
                {
                    var s = data.Subjects.FirstOrDefault(sub => sub.Id == a.SubjectId);
                    return s != null && (s.MentalDemand >= 4 || s.Name.Contains("Matematik", StringComparison.OrdinalIgnoreCase) || s.Name.Contains("Fen", StringComparison.OrdinalIgnoreCase));
                })
                .Select(a => a.Id)
                .ToHashSet();

            if (peAssignmentIds.Count > 0 && hardAssignmentIds.Count > 0)
            {
                foreach (var c in data.Classes)
                {
                    var classPePieces = pieces.Where(p => p.Assignment.ClassId == c.Id && peAssignmentIds.Contains(p.Assignment.Id)).ToList();
                    var classHardPieces = pieces.Where(p => p.Assignment.ClassId == c.Id && hardAssignmentIds.Contains(p.Assignment.Id)).ToList();

                    if (classPePieces.Count > 0 && classHardPieces.Count > 0)
                    {
                        foreach (var pePiece in classPePieces)
                        {
                            int peIdx = pieces.IndexOf(pePiece);
                            foreach (var hardPiece in classHardPieces)
                            {
                                int hardIdx = pieces.IndexOf(hardPiece);
                                for (int d = 0; d < nDays; d++)
                                {
                                    for (int startPe = 0; startPe <= nHours - pePiece.Duration; startPe++)
                                    {
                                        int endPe = startPe + pePiece.Duration;
                                        if (endPe <= nHours - hardPiece.Duration)
                                        {
                                            if (xVars.ContainsKey((peIdx, d, startPe)) && xVars.ContainsKey((hardIdx, d, endPe)))
                                            {
                                                if (weight >= 100)
                                                {
                                                    model.Add(xVars[(peIdx, d, startPe)] + xVars[(hardIdx, d, endPe)] <= 1);
                                                }
                                                else
                                                {
                                                    var peAfterVar = model.NewBoolVar($"pe_aft_{c.Id}_d{d}_h{startPe}");
                                                    model.Add(xVars[(peIdx, d, startPe)] + xVars[(hardIdx, d, endPe)] <= 1 + peAfterVar);
                                                    penalties.Add(peAfterVar * (weight * 3));
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        // KURAL 17: Sabit / Senkronize Ders Kısıtı (Rehberlik, Sosyal Etkinlik vb.)
        if (data.Constraints.SynchronizeSpecificSubject && !string.IsNullOrWhiteSpace(data.Constraints.SynchronizedSubjectName))
        {
            string targetSubName = data.Constraints.SynchronizedSubjectName.Trim();
            int weight = data.Constraints.SynchronizeSubjectWeight > 0 ? data.Constraints.SynchronizeSubjectWeight : 100;
            int syncDay = data.Constraints.SynchronizedDay;
            int syncHour = data.Constraints.SynchronizedHour;

            var syncPieces = pieces.Where(p => p.Assignment.SubjectName.Contains(targetSubName, StringComparison.OrdinalIgnoreCase)).ToList();

            if (syncPieces.Count > 0)
            {
                if (syncDay >= 0 && syncHour >= 0 && syncDay < nDays && syncHour < nHours)
                {
                    // Sabit belirli bir gün ve saat verilmiş (örn: Cuma son saat veya Çarşamba 5. saat)
                    foreach (var piece in syncPieces)
                    {
                        int pIdx = pieces.IndexOf(piece);
                        if (xVars.ContainsKey((pIdx, syncDay, syncHour)))
                        {
                            if (weight >= 100)
                            {
                                model.Add(xVars[(pIdx, syncDay, syncHour)] == 1);
                            }
                            else
                            {
                                var notAtSlot = model.NewBoolVar($"sync_not_{pIdx}_d{syncDay}_h{syncHour}");
                                model.Add(xVars[(pIdx, syncDay, syncHour)] + notAtSlot == 1);
                                penalties.Add(notAtSlot * (weight * 10));
                            }
                        }
                    }
                }
                else
                {
                    // Gün/saat belirtilmemiş (-1): Tüm sınıfların bu dersi AYNI gün ve saatte olsun
                    var refPiece = syncPieces[0];
                    int refIdx = pieces.IndexOf(refPiece);

                    for (int i = 1; i < syncPieces.Count; i++)
                    {
                        var otherPiece = syncPieces[i];
                        int otherIdx = pieces.IndexOf(otherPiece);

                        for (int d = 0; d < nDays; d++)
                        {
                            for (int h = 0; h <= nHours - 1; h++)
                            {
                                if (xVars.ContainsKey((refIdx, d, h)) && xVars.ContainsKey((otherIdx, d, h)))
                                {
                                    if (weight >= 100)
                                    {
                                        model.Add(xVars[(refIdx, d, h)] == xVars[(otherIdx, d, h)]);
                                    }
                                    else
                                    {
                                        var diffVar = model.NewBoolVar($"sync_diff_{refIdx}_{otherIdx}_d{d}_h{h}");
                                        model.Add(xVars[(refIdx, d, h)] - xVars[(otherIdx, d, h)] <= diffVar);
                                        model.Add(xVars[(otherIdx, d, h)] - xVars[(refIdx, d, h)] <= diffVar);
                                        penalties.Add(diffVar * (weight * 5));
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        // KURAL 18: Öğretmen Günlük Ders Yükü Adaleti (Dengeli Gün Kuralı)
        bool anyTeacherBalance = data.Constraints.EnforceTeacherDailyBalance || data.Teachers.Any(t => t.HasCustomConstraints && t.CustomDailyBalance);
        if (anyTeacherBalance)
        {
            foreach (var t in data.Teachers)
            {
                bool teacherBalanceEnabled = t.HasCustomConstraints ? t.CustomDailyBalance : data.Constraints.EnforceTeacherDailyBalance;
                if (!teacherBalanceEnabled) continue;

                int weight = t.HasCustomConstraints 
                    ? (t.CustomDailyBalanceWeight > 0 ? t.CustomDailyBalanceWeight : 80)
                    : (data.Constraints.TeacherDailyBalanceWeight > 0 ? data.Constraints.TeacherDailyBalanceWeight : 80);

                int maxVariance = t.HasCustomConstraints 
                    ? (t.CustomDailyVariance > 0 ? t.CustomDailyVariance : 2)
                    : (data.Constraints.MaxTeacherDailyVariance > 0 ? data.Constraints.MaxTeacherDailyVariance : 2);

                var tPieces = pieces.Where(p => p.Assignment.TeacherId == t.Id).ToList();
                int totalHours = tPieces.Sum(p => p.Duration);
                if (totalHours <= 4) continue;

                var dayHours = new List<LinearExpr>();
                for (int d = 0; d < nDays; d++)
                {
                    var dSlots = new List<LinearExpr>();
                    foreach (var p in tPieces)
                    {
                        int pIdx = pieces.IndexOf(p);
                        for (int h = 0; h <= nHours - p.Duration; h++)
                        {
                            if (xVars.ContainsKey((pIdx, d, h)))
                            {
                                dSlots.Add(xVars[(pIdx, d, h)] * p.Duration);
                            }
                        }
                    }
                    dayHours.Add(dSlots.Count > 0 ? LinearExpr.Sum(dSlots) : LinearExpr.Constant(0));
                }

                for (int d1 = 0; d1 < nDays; d1++)
                {
                    for (int d2 = d1 + 1; d2 < nDays; d2++)
                    {
                        var devVar = model.NewIntVar(0, nHours, $"t_bal_dev_{t.Id}_d{d1}_d{d2}");
                        model.Add(dayHours[d1] - dayHours[d2] - maxVariance <= devVar);
                        model.Add(dayHours[d2] - dayHours[d1] - maxVariance <= devVar);
                        penalties.Add(devVar * (weight * 2));
                    }
                }
            }
        }

        // KURAL 19: Sınıflarda Peş Peşe Ağır Ders Sınırı (Zihinsel Yorgunluk Koruması)
        if (data.Constraints.PreventConsecutiveHeavyLessons && data.Constraints.ConsecutiveHeavyLessonsWeight > 0)
        {
            int weight = data.Constraints.ConsecutiveHeavyLessonsWeight;
            int maxConsec = data.Constraints.MaxConsecutiveHeavyLessons > 0 ? data.Constraints.MaxConsecutiveHeavyLessons : 2;

            var heavyAssignmentIds = data.Assignments
                .Where(a =>
                {
                    var s = data.Subjects.FirstOrDefault(sub => sub.Id == a.SubjectId);
                    return s != null && (s.MentalDemand >= 4 ||
                                         s.Name.Contains("Matematik", StringComparison.OrdinalIgnoreCase) ||
                                         s.Name.Contains("Fen", StringComparison.OrdinalIgnoreCase) ||
                                         s.Name.Contains("Fizik", StringComparison.OrdinalIgnoreCase) ||
                                         s.Name.Contains("Kimya", StringComparison.OrdinalIgnoreCase) ||
                                         s.Name.Contains("Biyoloji", StringComparison.OrdinalIgnoreCase));
                })
                .Select(a => a.Id)
                .ToHashSet();

            if (heavyAssignmentIds.Count > 0)
            {
                foreach (var c in data.Classes)
                {
                    var classHeavyPieces = pieces.Where(p => p.Assignment.ClassId == c.Id && heavyAssignmentIds.Contains(p.Assignment.Id)).ToList();
                    if (classHeavyPieces.Count == 0) continue;

                    for (int d = 0; d < nDays; d++)
                    {
                        var isHeavyAtHour = new List<LinearExpr>();
                        for (int h = 0; h < nHours; h++)
                        {
                            var atH = new List<LinearExpr>();
                            foreach (var p in classHeavyPieces)
                            {
                                int pIdx = pieces.IndexOf(p);
                                for (int startH = Math.Max(0, h - p.Duration + 1); startH <= h; startH++)
                                {
                                    if (xVars.ContainsKey((pIdx, d, startH)))
                                    {
                                        atH.Add(xVars[(pIdx, d, startH)]);
                                    }
                                }
                            }
                            isHeavyAtHour.Add(atH.Count > 0 ? LinearExpr.Sum(atH) : LinearExpr.Constant(0));
                        }

                        for (int h = 0; h <= nHours - (maxConsec + 1); h++)
                        {
                            var windowHeavy = new List<LinearExpr>();
                            for (int k = 0; k <= maxConsec; k++)
                            {
                                windowHeavy.Add(isHeavyAtHour[h + k]);
                            }

                            if (weight >= 100)
                            {
                                model.Add(LinearExpr.Sum(windowHeavy) <= maxConsec);
                            }
                            else
                            {
                                var consecExcess = model.NewIntVar(0, maxConsec + 1, $"consec_heavy_{c.Id}_d{d}_h{h}");
                                model.Add(LinearExpr.Sum(windowHeavy) <= maxConsec + consecExcess);
                                penalties.Add(consecExcess * (weight * 4));
                            }
                        }
                    }
                }
            }
        }

        // KURAL 20: Aynı Öğretmenin Aynı Sınıfa Üst Üste Farklı Ders/Blok Vermesini Engelleme
        bool anyPreventConsecSameClass = data.Constraints.PreventConsecutiveSameClassLessons || 
                                         data.Teachers.Any(t => t.HasCustomConstraints && t.CustomPreventConsecutiveSameClass);
        if (anyPreventConsecSameClass)
        {
            foreach (var t in data.Teachers)
            {
                bool isEnabled = t.HasCustomConstraints ? t.CustomPreventConsecutiveSameClass : data.Constraints.PreventConsecutiveSameClassLessons;
                int weight = t.HasCustomConstraints ? t.CustomConsecutiveSameClassWeight : data.Constraints.ConsecutiveSameClassLessonsWeight;
                if (!isEnabled || weight <= 0) continue;
                foreach (var c in data.Classes)
                {
                    // Bu öğretmenin bu sınıfa verdiği TÜM parçaları (pieces) topla
                    var tcPieceIndices = new List<int>();
                    for (int p = 0; p < pieces.Count; p++)
                    {
                        var piece = pieces[p];
                        bool isClass = piece.Assignment.ClassId == c.Id ||
                                       (piece.Assignment.CombinedClassNames != null && piece.Assignment.CombinedClassNames.Contains(c.Name));
                        bool isTeacher = piece.Assignment.TeacherId == t.Id;
                        if (isClass && isTeacher)
                        {
                            tcPieceIndices.Add(p);
                        }
                    }

                    // Bu öğretmenin bu sınıfa en az 2 parçası varsa (farklı dersler veya bloklar)
                    if (tcPieceIndices.Count < 2) continue;

                    for (int d = 0; d < nDays; d++)
                    {
                        for (int h = 1; h < nHours; h++)
                        {
                            var endsAtH = new List<BoolVar>();
                            foreach (int pIdx in tcPieceIndices)
                            {
                                int duration = pieces[pIdx].Duration;
                                int startH = h - duration;
                                if (startH >= 0 && xVars.ContainsKey((pIdx, d, startH)))
                                {
                                    endsAtH.Add(xVars[(pIdx, d, startH)]);
                                }
                            }

                            var startsAtH = new List<BoolVar>();
                            foreach (int pIdx in tcPieceIndices)
                            {
                                int duration = pieces[pIdx].Duration;
                                if (h <= nHours - duration && xVars.ContainsKey((pIdx, d, h)))
                                {
                                    startsAtH.Add(xVars[(pIdx, d, h)]);
                                }
                            }

                            if (endsAtH.Count > 0 && startsAtH.Count > 0)
                            {
                                if (weight >= 100)
                                {
                                    // %100: Sert kural, kesinlikle üst üste ders verilemez
                                    model.Add(LinearExpr.Sum(endsAtH) + LinearExpr.Sum(startsAtH) <= 1);
                                }
                                else
                                {
                                    // Yüzdelik esnek kural: Ceza puanı ile caydır
                                    var consecVar = model.NewBoolVar($"consec_same_cls_{t.Id}_{c.Id}_d{d}_h{h}");
                                    model.Add(LinearExpr.Sum(endsAtH) + LinearExpr.Sum(startsAtH) <= 1 + consecVar);
                                    penalties.Add(consecVar * (weight * 8));
                                }
                            }
                        }
                    }
                }
            }
        }

        if (penalties.Count > 0)
        {
            model.Minimize(LinearExpr.Sum(penalties));
        }

        // 4. ÇÖZÜCÜYÜ BAŞLAT
        onProgress?.Invoke(new SolverProgressInfo
        {
            Stage = isAlternative ? "4. DagitPro Alternatif Optimizasyon Motoru Çalışıyor" : "4. DagitPro Akıllı Optimizasyon Motoru Çalışıyor",
            Percent = 75,
            Detail = isAlternative ? "Farklı bir ders dağıtım kombinasyonu hesaplanıyor..." : "Milyonlarca permütasyon taranıyor, çakışmasız en ideal ders çizelgesi aranıyor..."
        });

        int cpuCount = Environment.ProcessorCount;
        int workers = Math.Max(2, cpuCount >= 6 ? cpuCount - 2 : (cpuCount > 2 ? cpuCount - 1 : cpuCount));
        if (workers > 8) workers = 8;

        var solver = new CpSolver();
        int timeoutSec = data.Constraints.SolverTimeoutSeconds;
        string timeLimitParam = timeoutSec > 0 ? $"max_time_in_seconds:{timeoutSec};" : "";
        solver.StringParameters = isAlternative
            ? $"{timeLimitParam}num_search_workers:{workers};random_seed:{seed};randomize_search:true;search_branching:PORTFOLIO_SEARCH"
            : $"{timeLimitParam}num_search_workers:{workers}";

        using var cancelReg = cancellationToken.Register(() =>
        {
            try { solver.StopSearch(); } catch { }
        });

        if (cancellationToken.IsCancellationRequested)
        {
            stopwatch.Stop();
            return new SolverResult
            {
                Success = false,
                Message = "Ders dağıtımı kullanıcı tarafından iptal edildi.",
                SolveDurationSeconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 2)
            };
        }

        double initialObj = -1;
        var cb = new InternalSolutionCallback((count, obj, metrics) =>
        {
            if (initialObj < 0) initialObj = Math.Max(1.0, obj);

            int score = 70;
            if (obj <= 0)
            {
                score = 100;
            }
            else if (initialObj > 0)
            {
                double ratio = (initialObj - obj) / initialObj;
                score = (int)Math.Clamp(70 + (ratio * 28), 70, 99);
            }
            // Çözüm sayısı arttıkça taban puanı da hafifçe artır
            score = Math.Max(score, Math.Min(98, 70 + (int)((count - 1) * 4)));

            onProgress?.Invoke(new SolverProgressInfo
            {
                Stage = isAlternative ? "4. DagitPro Alternatif Motoru Optimize Ediyor" : "4. DagitPro Akıllı Motoru Optimize Ediyor",
                Percent = score,
                Detail = $"✓ Çakışmasız çözüm bulundu (#{count} • Kalite Skoru: %{score}). Kısıtlar ve boşluklar mükemmelleştiriliyor...",
                HasFeasibleSolution = true,
                BestObjectiveValue = obj,
                SolutionCount = count,
                QualityScore = score,
                ConstraintMetrics = metrics
            });
        }, xVars, pieces, data, nDays, nHours);

        var status = solver.Solve(model, cb);
        stopwatch.Stop();

        bool acceptBest = acceptBestRequested != null && acceptBestRequested();

        if (cancellationToken.IsCancellationRequested && !acceptBest)
        {
            return new SolverResult
            {
                Success = false,
                Message = "Ders dağıtımı kullanıcı tarafından iptal edildi.",
                SolveDurationSeconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 2)
            };
        }

        var result = new SolverResult
        {
            SolveDurationSeconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 2)
        };

        if (status == CpSolverStatus.Optimal || status == CpSolverStatus.Feasible)
        {
            result.Success = true;
            string solveType = isAlternative ? "Alternatif ders dağıtımı" : "Ders dağıtımı";
            string acceptNote = acceptBest ? " (Kullanıcı isteğiyle o anki en iyi çözüm uygulandı)" : "";
            result.Message = $"{solveType} başarıyla tamamlandı ({result.SolveDurationSeconds} sn){acceptNote}.";

            onProgress?.Invoke(new SolverProgressInfo
            {
                Stage = "5. Çözüm Çizelgeye Yerleştiriliyor",
                Percent = 95,
                Detail = "Atanan ders hücreleri haftalık ders programı tablosuna aktarılıyor..."
            });

            // Sonuç Hücrelerini Doldur
            for (int p = 0; p < pieces.Count; p++)
            {
                var piece = pieces[p];
                for (int d = 0; d < nDays; d++)
                {
                    for (int startH = 0; startH <= nHours - piece.Duration; startH++)
                    {
                        if (solver.Value(xVars[(p, d, startH)]) == 1)
                        {
                            for (int offset = 0; offset < piece.Duration; offset++)
                            {
                                int currentHour = startH + offset;
                                bool isLockedCell = data.Solution != null && data.Solution.Any(sc => sc.IsLocked && sc.Day == d && sc.Hour == currentHour && sc.ClassId == piece.Assignment.ClassId);

                                var teacher = data.Teachers.FirstOrDefault(t => t.Id == piece.Assignment.TeacherId);
                                string teacherName = teacher?.Name ?? piece.Assignment.TeacherName;

                                var cls = data.Classes.FirstOrDefault(c => c.Id == piece.Assignment.ClassId);
                                string className = cls?.Name ?? piece.Assignment.ClassName;

                                var subj = data.Subjects.FirstOrDefault(s => s.Id == piece.Assignment.SubjectId || s.Name == piece.Assignment.SubjectName);
                                string subjectName = subj?.Name ?? piece.Assignment.SubjectName;
                                string subjectColor = subj?.ColorHex ?? piece.Assignment.SubjectColor;

                                result.Cells.Add(new ScheduleCell
                                {
                                    Day = d,
                                    Hour = currentHour,
                                    AssignmentId = piece.Assignment.Id,
                                    TeacherId = piece.Assignment.TeacherId,
                                    TeacherName = teacherName,
                                    ClassId = piece.Assignment.ClassId,
                                    ClassName = className,
                                    SubjectName = subjectName,
                                    SubjectColor = subjectColor,
                                    ClassroomName = piece.Assignment.ClassroomName,
                                    GroupName = piece.Assignment.GroupName,
                                    IsLocked = isLockedCell
                                });

                                // Birleştirilmiş sınıflar varsa onlar için de paralel hücreler oluştur
                                if (piece.Assignment.CombinedClassNames != null && piece.Assignment.CombinedClassNames.Count > 0)
                                {
                                    foreach (var extraClass in piece.Assignment.CombinedClassNames)
                                    {
                                        if (extraClass != piece.Assignment.ClassName)
                                        {
                                            var clsObj = data.Classes.FirstOrDefault(c => c.Name == extraClass);
                                            result.Cells.Add(new ScheduleCell
                                            {
                                                Day = d,
                                                Hour = startH + offset,
                                                AssignmentId = piece.Assignment.Id,
                                                TeacherId = piece.Assignment.TeacherId,
                                                TeacherName = teacherName,
                                                ClassId = clsObj?.Id ?? extraClass,
                                                ClassName = extraClass,
                                                SubjectName = subjectName,
                                                SubjectColor = subjectColor,
                                                ClassroomName = piece.Assignment.ClassroomName,
                                                GroupName = piece.Assignment.GroupName
                                            });
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        else
        {
            result.Success = false;

            if (enableDiagnostic)
            {
                // AKILLI TEŞHİS MOTORUNU ÇALIŞTIR (Simülasyon testlerinde sonsuz özyinelemeyi önler)
                var diagnostic = TimetableDiagnosticAnalyzer.Analyze(data, this);
                result.Diagnostic = diagnostic;

                if (diagnostic.HasIssues)
                {
                    var sb = new System.Text.StringBuilder();
                    sb.AppendLine("⚠️ DAĞITIM YAPILAMADI - ÇAKIŞAN KISITLAMALAR TESPİT EDİLDİ:\n");
                    for (int i = 0; i < diagnostic.Issues.Count; i++)
                    {
                        var issue = diagnostic.Issues[i];
                        sb.AppendLine($"🔴 [{i + 1}] {issue.Title}");
                        sb.AppendLine($"   • Neden: {issue.Description}");
                        sb.AppendLine($"   • Çözüm Önerisi: {issue.Recommendation}\n");
                    }
                    result.Message = sb.ToString().TrimEnd();
                }
                else
                {
                    result.Message = "Girilen kurallara ve kısıtlamalara uygun bir ders dağıtımı bulunamadı!\n\n" +
                                     "Olası Nedenler ve Çözüm Adımları:\n" +
                                     "1. Öğretmenlerin aynı güne denk gelen boş günleri sınıfları kilitliyor olabilir (Bazı öğretmenlerin boş günlerini değiştirin).\n" +
                                     "2. Kısıtlamalar sekmesinde kapatılan saat kutucukları (kırmızı hücreler) fazla olabilir (Bazı saatleri yeşil yapın).\n" +
                                     "3. '⚙️ Kısıtlar -> Genel Kurallar' sekmesinde 'Ardışık Boşluk Sınırı'nı 2 Saat yaparak tekrar deneyebilirsiniz.";
                }
            }
            else
            {
                result.Message = "Simülasyon dağıtımı başarısız.";
            }
        }

        onProgress?.Invoke(new SolverProgressInfo
        {
            Stage = "Tamamlandı",
            Percent = 100,
            Detail = result.Success ? "Ders dağıtımı başarıyla tamamlandı!" : "Ders dağıtımı tamamlanamadı."
        });

        return result;
    }

    /// <summary>
    /// Çözüm esnasında o anki yerleşimi analiz ederek aktif tüm kuralların yüzde ve ihlal karnesini hesaplar.
    /// </summary>
    private static List<ConstraintSatisfactionItem> EvaluateConstraintMetrics(
        TimetableData data,
        IReadOnlyList<(BlockPiece Piece, int Day, int StartH)> placements,
        int nDays,
        int nHours)
    {
        var list = new List<ConstraintSatisfactionItem>();
        var c = data.Constraints;
        if (c == null) return list;

        var teacherLessons = new Dictionary<(string TeacherId, int Day), List<(int Hour, string ClassId, string SubjectName, string AssignmentId)>>();
        var classLessons = new Dictionary<(string ClassId, int Day), List<(int Hour, string SubjectName, int MentalDemand)>>();

        foreach (var (piece, day, startH) in placements)
        {
            for (int offset = 0; offset < piece.Duration; offset++)
            {
                int h = startH + offset;
                if (!string.IsNullOrEmpty(piece.Assignment.TeacherId))
                {
                    var key = (piece.Assignment.TeacherId, day);
                    if (!teacherLessons.TryGetValue(key, out var tList))
                    {
                        tList = [];
                        teacherLessons[key] = tList;
                    }
                    tList.Add((h, piece.Assignment.ClassId, piece.Assignment.SubjectName, piece.Assignment.Id));
                }

                if (!string.IsNullOrEmpty(piece.Assignment.ClassId))
                {
                    var subj = data.Subjects.FirstOrDefault(s => s.Id == piece.Assignment.SubjectId || s.Name == piece.Assignment.SubjectName);
                    int mental = subj?.MentalDemand ?? 3;
                    var key = (piece.Assignment.ClassId, day);
                    if (!classLessons.TryGetValue(key, out var cList))
                    {
                        cList = [];
                        classLessons[key] = cList;
                    }
                    cList.Add((h, piece.Assignment.SubjectName, mental));
                }
            }
        }

        // 1. DERSLER ARASI BOŞLUK (Öğretmen Pencereleri)
        int gapWeight = c.MaxConsecutiveGapsWeight;
        int allowedDailyGaps = c.MaxTotalGapsPerDay > 0 ? c.MaxTotalGapsPerDay : (c.MaxConsecutiveGaps == 1 ? 1 : 2);
        if (c.MaxConsecutiveGaps == 0) allowedDailyGaps = 0;

        int totalWorkingDays = 0;
        int gapViolatingDays = 0;
        foreach (var t in data.Teachers)
        {
            for (int d = 0; d < nDays; d++)
            {
                if (teacherLessons.TryGetValue((t.Id, d), out var lessons) && lessons.Count > 1)
                {
                    totalWorkingDays++;
                    var hours = lessons.Select(x => x.Hour).OrderBy(x => x).ToList();
                    int minH = hours.First();
                    int maxH = hours.Last();
                    int dayGaps = 0;
                    int maxConsec = 0;
                    int curConsec = 0;
                    for (int h = minH; h <= maxH; h++)
                    {
                        if (!hours.Contains(h))
                        {
                            dayGaps++;
                            curConsec++;
                            if (curConsec > maxConsec) maxConsec = curConsec;
                        }
                        else
                        {
                            curConsec = 0;
                        }
                    }

                    bool isViol = false;
                    if (c.MaxConsecutiveGaps == 0 && dayGaps > 0) isViol = true;
                    else if (c.MaxConsecutiveGaps == 1 && maxConsec > 1) isViol = true;
                    else if (c.MaxConsecutiveGaps == 2 && maxConsec > 2) isViol = true;
                    if (dayGaps > allowedDailyGaps) isViol = true;

                    if (isViol) gapViolatingDays++;
                }
            }
        }

        int gapAchieved = totalWorkingDays == 0 ? 100 : Math.Max(0, (int)Math.Round((1.0 - (double)gapViolatingDays / totalWorkingDays) * 100));
        list.Add(new ConstraintSatisfactionItem
        {
            Name = "Dersler Arası Boşluk Sınırı",
            Icon = "🛡️",
            TargetText = gapWeight >= 100 ? "%100 (Zorunlu)" : $"%{gapWeight}",
            TargetPercent = gapWeight,
            AchievedPercent = gapAchieved,
            StatusText = gapViolatingDays == 0 ? "0 İhlal (Tüm öğretmenler uyumlu)" : $"{gapViolatingDays} öğretmen-gününde fazla boşluk var"
        });

        // 2. ÖĞRETMENLERİ İLK VE SON SAATE YAYMA (GENİŞ GÜN KISITI)
        bool hasAnyFullDay = c.KeepTeachersAtSchoolFullDay || data.Teachers.Any(t => t.KeepAtSchoolFullDay);
        if (hasAnyFullDay)
        {
            int eligibleDays = 0;
            int fullSpreadDays = 0;
            foreach (var t in data.Teachers)
            {
                bool keep = t.KeepAtSchoolFullDay || c.KeepTeachersAtSchoolFullDay;
                if (!keep) continue;

                for (int d = 0; d < nDays; d++)
                {
                    if (t.PreferredFreeDay == d) continue;
                    if (teacherLessons.TryGetValue((t.Id, d), out var lessons) && lessons.Count >= 3)
                    {
                        eligibleDays++;
                        bool hasFirst = lessons.Any(x => x.Hour == 0);
                        bool hasLast = lessons.Any(x => x.Hour == nHours - 1);
                        if (hasFirst && hasLast) fullSpreadDays++;
                    }
                }
            }

            int target = c.SpreadFullDayWeight;
            int achieved = eligibleDays == 0 ? 100 : (int)Math.Round(((double)fullSpreadDays / eligibleDays) * 100);
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "İlk ve Son Saate Yayma (Geniş Gün)",
                Icon = "⏰",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = eligibleDays == 0 ? "3+ dersi olan gün yok" : (fullSpreadDays == eligibleDays ? "0 İhlal (Tüm gün yayılım tam)" : $"{fullSpreadDays} / {eligibleDays} günde ilk ve son saat dolu (%{achieved})")
            });
        }

        // 3. AYNI SINIFA ÜST ÜSTE DERS VERMEME
        if (c.PreventConsecutiveSameClassLessons)
        {
            int consecSameClassViolations = 0;
            foreach (var t in data.Teachers)
            {
                for (int d = 0; d < nDays; d++)
                {
                    if (teacherLessons.TryGetValue((t.Id, d), out var lessons) && lessons.Count > 1)
                    {
                        var sorted = lessons.OrderBy(x => x.Hour).ToList();
                        for (int i = 0; i < sorted.Count - 1; i++)
                        {
                            if (sorted[i].Hour + 1 == sorted[i + 1].Hour &&
                                !string.IsNullOrEmpty(sorted[i].ClassId) &&
                                sorted[i].ClassId == sorted[i + 1].ClassId)
                            {
                                if (sorted[i].SubjectName != sorted[i + 1].SubjectName || sorted[i].AssignmentId != sorted[i + 1].AssignmentId)
                                {
                                    consecSameClassViolations++;
                                }
                            }
                        }
                    }
                }
            }

            int target = c.ConsecutiveSameClassLessonsWeight;
            int achieved = consecSameClassViolations == 0 ? 100 : Math.Max(0, 100 - (consecSameClassViolations * 15));
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Aynı Sınıfa Peş Peşe Ders Yasağı",
                Icon = "👥",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = consecSameClassViolations == 0 ? "0 İhlal (Hiçbir sınıfa üst üste verilmedi)" : $"{consecSameClassViolations} derste peş peşe aynı sınıf var"
            });
        }

        // 4. SINIF GÜNLÜK DERS DENGESİ
        if (c.EnforceClassDailyBalance)
        {
            int totalClassDays = 0;
            int unbalancedDays = 0;
            foreach (var cls in data.Classes)
            {
                int totalHours = data.Assignments.Where(a => a.ClassId == cls.Id).Sum(a => a.TotalHours);
                int idealHours = (int)Math.Ceiling((double)totalHours / nDays);
                for (int d = 0; d < nDays; d++)
                {
                    totalClassDays++;
                    int count = classLessons.TryGetValue((cls.Id, d), out var cl) ? cl.Count : 0;
                    if (Math.Abs(count - idealHours) > 1 && count > 0)
                    {
                        unbalancedDays++;
                    }
                }
            }

            int target = c.ClassDailyBalanceWeight;
            int achieved = totalClassDays == 0 ? 100 : Math.Max(0, (int)Math.Round((1.0 - (double)unbalancedDays / totalClassDays) * 100));
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Sınıf Günlük Ders Saati Dengesi",
                Icon = "⚖️",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = unbalancedDays == 0 ? "0 İhlal (Tüm sınıflar dengeli)" : $"{unbalancedDays} sınıf-gününde dengesizlik var"
            });
        }

        // 5. ZOR DERSLERİ SABAH SAATLERİNE DAĞITMA
        if (c.PreferHardLessonsInMorning)
        {
            int totalHard = 0;
            int morningHard = 0;
            foreach (var (_, listLessons) in classLessons)
            {
                foreach (var item in listLessons)
                {
                    if (item.MentalDemand >= 4)
                    {
                        totalHard++;
                        if (item.Hour < 4) morningHard++;
                    }
                }
            }

            int target = c.PreferHardLessonsWeight;
            int achieved = totalHard == 0 ? 100 : (int)Math.Round(((double)morningHard / totalHard) * 100);
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Zor Derslerin Sabah Dağıtımı",
                Icon = "🧠",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = totalHard == 0 ? "Zor ders tanımlanmamış" : $"{morningHard} / {totalHard} saat ilk 4 saatte (%{achieved})"
            });
        }

        // 6. BEDEN EĞİTİMİ SONRASI KORUMA
        if (c.ProtectPostPhysicalEducation)
        {
            int peViolations = 0;
            foreach (var cls in data.Classes)
            {
                for (int d = 0; d < nDays; d++)
                {
                    if (classLessons.TryGetValue((cls.Id, d), out var cl))
                    {
                        var sorted = cl.OrderBy(x => x.Hour).ToList();
                        for (int i = 0; i < sorted.Count - 1; i++)
                        {
                            if (sorted[i].SubjectName.Contains("Beden", StringComparison.OrdinalIgnoreCase) &&
                                sorted[i].Hour + 1 == sorted[i + 1].Hour &&
                                sorted[i + 1].MentalDemand >= 4)
                            {
                                peViolations++;
                            }
                        }
                    }
                }
            }

            int target = c.ProtectPostPEWeight;
            int achieved = peViolations == 0 ? 100 : Math.Max(0, 100 - (peViolations * 25));
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Beden Eğitimi Sonrası Koruma",
                Icon = "🏃",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = peViolations == 0 ? "0 İhlal (Beden arkası korundu)" : $"{peViolations} sınıfta beden arkası ağır ders var"
            });
        }

        // 7. ÖĞRETMEN GÜNLÜK MİNİMUM DERS SAATİ
        if (c.EnforceTeacherMinDailyLessons)
        {
            int singleHours = 0;
            int teacherDays = 0;
            foreach (var t in data.Teachers)
            {
                int totalH = data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
                if (totalH <= 1) continue;

                for (int d = 0; d < nDays; d++)
                {
                    if (teacherLessons.TryGetValue((t.Id, d), out var tl) && tl.Count > 0)
                    {
                        teacherDays++;
                        if (tl.Count == 1) singleHours++;
                    }
                }
            }

            int target = c.TeacherMinDailyLessonsWeight;
            int achieved = teacherDays == 0 ? 100 : Math.Max(0, (int)Math.Round((1.0 - (double)singleHours / teacherDays) * 100));
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Öğretmen Günlük Min. Ders Saati",
                Icon = "⏳",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = singleHours == 0 ? "0 İhlal (Tek saat ders alan yok)" : $"{singleHours} öğretmen-gününde tek saat ders var"
            });
        }

        // 8. ÖĞRETMEN GÜNLÜK DERS YÜKÜ ADALETİ (Dengeli Gün Kuralı)
        if (c.EnforceTeacherDailyBalance)
        {
            int totalTeachersEvaluated = 0;
            int balancedTeachers = 0;
            int maxAllowedVariance = c.MaxTeacherDailyVariance > 0 ? c.MaxTeacherDailyVariance : 2;

            foreach (var t in data.Teachers)
            {
                var dailyCounts = new List<int>();
                for (int d = 0; d < nDays; d++)
                {
                    if (teacherLessons.TryGetValue((t.Id, d), out var tl) && tl.Count > 0)
                    {
                        dailyCounts.Add(tl.Count);
                    }
                }

                if (dailyCounts.Count >= 2)
                {
                    totalTeachersEvaluated++;
                    int diff = dailyCounts.Max() - dailyCounts.Min();
                    if (diff <= maxAllowedVariance) balancedTeachers++;
                }
            }

            int target = c.TeacherDailyBalanceWeight;
            int achieved = totalTeachersEvaluated == 0 ? 100 : (int)Math.Round(((double)balancedTeachers / totalTeachersEvaluated) * 100);
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Öğretmen Günlük Ders Yükü Adaleti",
                Icon = "📊",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = totalTeachersEvaluated == 0 ? "Ders dağılımı yeterli değil" : (balancedTeachers == totalTeachersEvaluated ? "0 İhlal (Tüm öğretmenler dengeli)" : $"{balancedTeachers} / {totalTeachersEvaluated} öğretmen dengeli (%{achieved})")
            });
        }

        // 9. SINIFLARDA PEŞ PEŞE AĞIR DERS SINIRI
        if (c.PreventConsecutiveHeavyLessons)
        {
            int totalClassDays = 0;
            int violatingClassDays = 0;
            int maxConsecHeavy = c.MaxConsecutiveHeavyLessons > 0 ? c.MaxConsecutiveHeavyLessons : 2;

            foreach (var cls in data.Classes)
            {
                for (int d = 0; d < nDays; d++)
                {
                    if (classLessons.TryGetValue((cls.Id, d), out var cl) && cl.Count > 1)
                    {
                        totalClassDays++;
                        var sorted = cl.OrderBy(x => x.Hour).ToList();
                        int curConsec = 0;
                        int maxConsec = 0;
                        int lastHour = -99;
                        foreach (var l in sorted)
                        {
                            if (l.MentalDemand >= 4)
                            {
                                if (l.Hour == lastHour + 1) curConsec++;
                                else curConsec = 1;
                                if (curConsec > maxConsec) maxConsec = curConsec;
                            }
                            else
                            {
                                curConsec = 0;
                            }
                            lastHour = l.Hour;
                        }
                        if (maxConsec > maxConsecHeavy) violatingClassDays++;
                    }
                }
            }

            int target = c.ConsecutiveHeavyLessonsWeight;
            int achieved = totalClassDays == 0 ? 100 : Math.Max(0, (int)Math.Round((1.0 - (double)violatingClassDays / totalClassDays) * 100));
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Sınıflarda Peş Peşe Ağır Ders Sınırı",
                Icon = "🛑",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = violatingClassDays == 0 ? "0 İhlal (Ağır dersler dağıtıldı)" : $"{violatingClassDays} sınıf-gününde peş peşe ağır ders var"
            });
        }

        // 10. SENKRONİZE / SABİT DERS KISITI (Rehberlik, Kulüp vb.)
        if (c.SynchronizeSpecificSubject && !string.IsNullOrWhiteSpace(c.SynchronizedSubjectName))
        {
            var syncSlots = new List<(int Day, int Hour)>();
            int classesWithSyncSubject = 0;
            string targetSubj = c.SynchronizedSubjectName.Trim();

            foreach (var cls in data.Classes)
            {
                bool hasSubj = false;
                for (int d = 0; d < nDays && !hasSubj; d++)
                {
                    if (classLessons.TryGetValue((cls.Id, d), out var cl))
                    {
                        foreach (var l in cl)
                        {
                            if (l.SubjectName.Contains(targetSubj, StringComparison.OrdinalIgnoreCase))
                            {
                                syncSlots.Add((d, l.Hour));
                                hasSubj = true;
                                break;
                            }
                        }
                    }
                }
                if (hasSubj) classesWithSyncSubject++;
            }

            int target = c.SynchronizeSubjectWeight;
            int synchronizedClasses = 0;
            if (syncSlots.Count > 0)
            {
                var mostCommonSlot = syncSlots.GroupBy(x => x).OrderByDescending(g => g.Count()).First();
                synchronizedClasses = mostCommonSlot.Count();
            }
            int achieved = classesWithSyncSubject <= 1 ? 100 : (int)Math.Round(((double)synchronizedClasses / classesWithSyncSubject) * 100);
            list.Add(new ConstraintSatisfactionItem
            {
                Name = $"Senkronize Ders ({targetSubj})",
                Icon = "🔗",
                TargetText = target >= 100 ? "%100 (Zorunlu)" : $"%{target}",
                TargetPercent = target,
                AchievedPercent = achieved,
                StatusText = classesWithSyncSubject <= 1 ? "Tek sınıfta var" : (synchronizedClasses == classesWithSyncSubject ? "0 İhlal (Tüm sınıflar aynı saatte)" : $"{synchronizedClasses} / {classesWithSyncSubject} sınıf aynı saatte (%{achieved})")
            });
        }

        // 11. SINIFLARDA GÜNLÜK MAKSİMUM AĞIR DERS SINIRI
        if (c.PreventHeavyDaysForClasses)
        {
            int totalClassDays = 0;
            int heavyViolations = 0;
            int maxHeavy = c.MaxHeavyHoursPerDay > 0 ? c.MaxHeavyHoursPerDay : 4;

            foreach (var cls in data.Classes)
            {
                for (int d = 0; d < nDays; d++)
                {
                    if (classLessons.TryGetValue((cls.Id, d), out var cl))
                    {
                        totalClassDays++;
                        int heavyCount = cl.Count(x => x.MentalDemand >= 4);
                        if (heavyCount > maxHeavy) heavyViolations++;
                    }
                }
            }

            int achieved = totalClassDays == 0 ? 100 : Math.Max(0, (int)Math.Round((1.0 - (double)heavyViolations / totalClassDays) * 100));
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Sınıf Günlük Maks. Ağır Ders Sınırı",
                Icon = "📚",
                TargetText = $"%100 (Maks {maxHeavy}s)",
                TargetPercent = 100,
                AchievedPercent = achieved,
                StatusText = heavyViolations == 0 ? "0 İhlal (Günde maks ağır ders aşılmadı)" : $"{heavyViolations} sınıf-gününde {maxHeavy} saatten fazla ağır ders var"
            });
        }

        // 12. DERS BLOKLARI ARASI GÜN BOŞLUĞU
        if (c.EnforceMinDaySpanBetweenBlocks)
        {
            int multiBlockAssignments = 0;
            int spanSatisfied = 0;
            foreach (var a in data.Assignments.Where(a => a.TotalHours >= 4))
            {
                var daysAssigned = new HashSet<int>();
                foreach (var ((tId, d), listL) in teacherLessons)
                {
                    if (tId == a.TeacherId && listL.Any(x => x.AssignmentId == a.Id))
                    {
                        daysAssigned.Add(d);
                    }
                }
                if (daysAssigned.Count >= 2)
                {
                    multiBlockAssignments++;
                    var sortedDays = daysAssigned.OrderBy(x => x).ToList();
                    bool hasConsecutive = false;
                    for (int i = 0; i < sortedDays.Count - 1; i++)
                    {
                        if (sortedDays[i + 1] == sortedDays[i] + 1)
                        {
                            hasConsecutive = true;
                            break;
                        }
                    }
                    if (!hasConsecutive) spanSatisfied++;
                }
            }

            if (multiBlockAssignments > 0)
            {
                int achieved = (int)Math.Round(((double)spanSatisfied / multiBlockAssignments) * 100);
                list.Add(new ConstraintSatisfactionItem
                {
                    Name = "Ders Blokları Arası Gün Yayılımı",
                    Icon = "📆",
                    TargetText = "%100 (Yayılım)",
                    TargetPercent = 100,
                    AchievedPercent = achieved,
                    StatusText = spanSatisfied == multiBlockAssignments ? "0 İhlal (Dersler farklı günlere yayıldı)" : $"{spanSatisfied} / {multiBlockAssignments} ders günlere dengeli yayıldı (%{achieved})"
                });
            }
        }

        // 13. ÖĞRETMEN BOŞ GÜN TERCİHLERİ
        int reqFree = 0;
        int grantedFree = 0;
        foreach (var t in data.Teachers)
        {
            if (t.PreferredFreeDay >= 0 && t.PreferredFreeDay < nDays)
            {
                reqFree++;
                int count = teacherLessons.TryGetValue((t.Id, t.PreferredFreeDay), out var tl) ? tl.Count : 0;
                if (count == 0) grantedFree++;
            }
        }
        if (reqFree > 0)
        {
            int achieved = (int)Math.Round(((double)grantedFree / reqFree) * 100);
            list.Add(new ConstraintSatisfactionItem
            {
                Name = "Öğretmen Boş Gün Tercihleri",
                Icon = "📅",
                TargetText = "%100 (Zorunlu)",
                TargetPercent = 100,
                AchievedPercent = achieved,
                StatusText = $"{grantedFree} / {reqFree} Öğretmen İzinli (%{achieved})"
            });
        }

        return list;
    }
}

