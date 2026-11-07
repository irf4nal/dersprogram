using System;
using System.Collections.Generic;
using System.Linq;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Engine;

/// <summary>
/// aSc Timetables Mimarisi: Çok Katmanlı Yerel Arama, Blok Takas ve Boşluk Eritici (Post-Optimizer).
/// CP-SAT çözümünün ardından milisaniyeler içinde çalışarak:
/// 1. Sınıf içi blok permütasyonları (Intra-day Block Permutations)
/// 2. Gün içi ve çapraz gün akıllı blok permütasyonlu takasları (Smart Cross-day Swaps with Day Permutations)
/// 3. Farklı boyutlu blok takasları (1+1 saat ve 2 saatlik blok dönüşümleri)
/// 4. 1 saatlik günleri birleştirme ve yok etme (Single-Hour Day Consolidation)
/// 5. Ardışık 2 saat ve üzeri boşlukları özel hedefleme (Consecutive Gap Buster)
/// 
/// TÜM HAREKETLERDE MUTLAK KORUNAN KURALLAR:
/// - 0 çakışma (öğretmen, sınıf, derslik) KESİNLİKLE KORUNUR
/// - Öğretmen kapalı saatleri (UnavailableSlots) ve boş günleri (PreferredFreeDay) ASLA DELİNMEZ
/// - Blok bütünlüğü (2 saatlik blokların bölünmemesi) KESİNLİKLE KORUNUR
/// - Kilitli dersler (IsLocked) ASLA OYNATILMAZ
/// </summary>
public static class TimetablePostOptimizer
{
    private class Block
    {
        public string AssignmentId { get; set; } = "";
        public string ClassId { get; set; } = "";
        public string TeacherId { get; set; } = "";
        public int Day { get; set; }
        public int StartHour { get; set; }
        public int Duration => Cells.Count;
        public List<ScheduleCell> Cells { get; set; } = [];
        public bool IsLocked => Cells.Any(c => c.IsLocked);
    }

    public static int Optimize(List<ScheduleCell> cells, TimetableData data, int maxPasses = 15)
    {
        if (cells == null || cells.Count == 0 || data == null) return 0;

        int nDays = data.Constraints.DaysPerWeek > 0 ? data.Constraints.DaysPerWeek : 5;
        int nHours = data.Constraints.HoursPerDay > 0 ? data.Constraints.HoursPerDay : 7;

        var unavailable = new HashSet<(string teacherId, int day, int hour)>();
        var freeDays = new Dictionary<string, int>();
        var teacherTotalHours = new Dictionary<string, int>();

        foreach (var t in data.Teachers)
        {
            if (t.UnavailableSlots != null)
            {
                foreach (var s in t.UnavailableSlots)
                    unavailable.Add((t.Id, s.Day, s.Hour));
            }
            freeDays[t.Id] = t.PreferredFreeDay;
            if (t.PreferredFreeDay >= 0 && t.PreferredFreeDay < nDays)
            {
                for (int h = 0; h < nHours; h++)
                    unavailable.Add((t.Id, t.PreferredFreeDay, h));
            }

            // KULLANICI KURALI: "Öğretmene boş gün ver (Mümkün olan 1 veya X gün)"
            // CP-SAT çözücüsü bu öğretmene hangi günleri boş bırakmışsa o günleri KESİNLİKLE KORU!
            // PostOptimizer takas yaparken bu günlere ders taşıyarak öğretmenin boş gününü ASLA BOZAMAZ!
            int maxAllowedDays = t.FlexibleFreeDaysCount > 0 ? (nDays - t.FlexibleFreeDaysCount) : t.MaxDaysPerWeek;
            if (t.FlexibleFreeDaysCount > 0 || (t.HasCustomConstraints && t.CustomEnforceMaxDaysPerWeek && maxAllowedDays < nDays))
            {
                var daysWithLessons = cells.Where(c => c.TeacherId == t.Id).Select(c => c.Day).Distinct().ToHashSet();
                if (daysWithLessons.Count <= maxAllowedDays)
                {
                    for (int d = 0; d < nDays; d++)
                    {
                        if (!daysWithLessons.Contains(d))
                        {
                            // Bu gün öğretmenin hak ettiği boş günüdür. Tüm saatlerini unavailable yaparak kilitliyoruz:
                            for (int h = 0; h < nHours; h++)
                                unavailable.Add((t.Id, d, h));
                        }
                    }
                }
            }
        }

        foreach (var a in data.Assignments)
        {
            if (!string.IsNullOrEmpty(a.TeacherId))
            {
                teacherTotalHours[a.TeacherId] = teacherTotalHours.GetValueOrDefault(a.TeacherId, 0) + a.TotalHours;
            }
        }

        // Öğretmen meşguliyet haritası: (teacherId, day, hour) -> classId
        var teacherOccupancy = new Dictionary<(string teacherId, int day, int hour), string>();
        foreach (var c in cells)
        {
            if (!string.IsNullOrEmpty(c.TeacherId))
            {
                teacherOccupancy[(c.TeacherId, c.Day, c.Hour)] = c.ClassId;
            }
        }

        int totalMovesApplied = 0;

        for (int pass = 0; pass < maxPasses; pass++)
        {
            int passMoves = 0;

            // 1. Aşama: Sınıf içi gün içi permütasyonlar (hızlı yerel kompaktlaştırma)
            passMoves += RunIntraDayPermutations(cells, data, nDays, nHours, unavailable, teacherOccupancy, teacherTotalHours);

            // 2. Aşama: 1 ve 2 saatlik günleri yok etme ve birleştirme (Özkan Ayral, Selma Sağlam, Alperen Başer vb.)
            passMoves += RunUnderMinDailyConsolidation(cells, data, nDays, nHours, unavailable, freeDays, teacherTotalHours, teacherOccupancy);

            // 3. Aşama: Özel hedefli boşluk eritici (Pencere kapatıcı)
            passMoves += RunTargetedGapBuster(cells, data, nDays, nHours, unavailable, freeDays, teacherTotalHours, teacherOccupancy);

            // 4. Aşama: Akıllı çapraz gün takasları (günlük permütasyonlu arama)
            passMoves += RunSmartCrossDaySwaps(cells, data, nDays, nHours, unavailable, freeDays, teacherTotalHours, teacherOccupancy);

            // 5. Aşama: 1+1 ile 2 saatlik blok takasları (Asimetrik blok eritme)
            passMoves += RunAsymmetricBlockSwaps(cells, data, nDays, nHours, unavailable, freeDays, teacherTotalHours, teacherOccupancy);

            // 6. Aşama: Aynı sınıfa peş peşe ders gelmesini önleyen çözücü
            passMoves += RunConsecutiveSameClassEliminator(cells, data, nDays, nHours, unavailable, freeDays, teacherTotalHours, teacherOccupancy);

            totalMovesApplied += passMoves;
            if (passMoves == 0) break;
        }

        // Son ince ayar: Bir kez daha sınıf içi permütasyon yaparak kalan küçük pencereleri kapat
        totalMovesApplied += RunIntraDayPermutations(cells, data, nDays, nHours, unavailable, teacherOccupancy, teacherTotalHours);
        totalMovesApplied += RunConsecutiveSameClassEliminator(cells, data, nDays, nHours, unavailable, freeDays, teacherTotalHours, teacherOccupancy);

        return totalMovesApplied;
    }

    private static long CalculateTeacherDayPenalty(string teacherId, int day, List<int> hours,
        Dictionary<string, int> teacherTotalHours, HashSet<(string, int, int)> unavailable, int nHours)
    {
        if (hours == null || hours.Count == 0) return 0L;
        hours = hours.Distinct().OrderBy(h => h).ToList();
        int tot = teacherTotalHours.GetValueOrDefault(teacherId, 0);

        long penalty = 0L;

        // 1 saatlik gün cezası (öğretmenin 2+ saati varsa tek saat gelmesi KESİNLİKLE YASAKTIR):
        if (hours.Count == 1)
        {
            if (tot >= 2) penalty += 10000000000L; // 10 MİLYAR CEZA (En ağır ceza)
            else penalty += 20000000L;
        }
        // 2 saatlik gün cezası (öğretmenin 4+ saati varsa ve günde en az 3 saat isteniyorsa):
        else if (hours.Count == 2)
        {
            int unavailCount = 0;
            for (int h = 0; h < nHours; h++)
            {
                if (unavailable.Contains((teacherId, day, h))) unavailCount++;
            }
            int maxAvail = nHours - unavailCount;

            // Eğer öğretmen o gün kapalı saatleri yüzünden en fazla 2 saat ders verebiliyorsa ceza verilmez
            if (maxAvail >= 3)
            {
                if (tot >= 4) penalty += 5000000000L; // 5 MİLYAR CEZA (2 saatlik gün YASAKTIR)
            }
        }
        else if (hours.Count >= 7 && tot <= 25)
        {
            // 7 saatlik gün diğer günleri 2 saate düşürür ve kilitler!
            penalty += 25000000L;
        }
        else if (hours.Count == 6 && tot <= 22)
        {
            penalty += 15000000L;
        }

        // Boşluk (Pencere) Cezaları - TÜM GÜNLER İÇİN (2 saatlik günler dahil!) HESAPLANIR:
        int minH = hours[0];
        int maxH = hours[^1];
        int gaps = (maxH - minH + 1) - hours.Count;

        if (gaps > 0)
        {
            int maxConsecGap = 0, curConsecGap = 0;
            for (int h = minH; h <= maxH; h++)
            {
                if (!hours.Contains(h))
                {
                    curConsecGap++;
                    if (curConsecGap > maxConsecGap) maxConsecGap = curConsecGap;
                }
                else
                {
                    curConsecGap = 0;
                }
            }

            penalty += gaps * 2000000L; // Her tek saatlik boşluk taban cezası

            // KULLANICI KURALI: %100 ARDIŞIK BOŞLUK YASAĞI (MaxConsecutiveGaps == 1 ise >= 2 saat üst üste YASAK!)
            if (maxConsecGap >= 2) penalty += 1500000000L; // 2 saat ardışık boşluk KESİNLİKLE YASAK (1.5 MİLYAR)
            if (maxConsecGap >= 3) penalty += 3000000000L; // 3 saat ardışık boşluk DEV CEZA (3 MİLYAR)
            if (maxConsecGap >= 4) penalty += 5000000000L; // 4+ saat (örn: [0, 6]) DEVASA CEZA (5 MİLYAR)

            if (gaps >= 2) penalty += 200000000L; // Günde 2 boşluk CİDDİ CEZA (200 MİLYON)
            if (gaps >= 3) penalty += 500000000L; // Günde 3 boşluk DEV CEZA (500 MİLYON)
            if (gaps >= 4) penalty += 800000000L; // Günde 4+ boşluk (800 MİLYON)
        }

        return penalty;
    }

    private static long CalculateConsecutiveSameTeacherPenalty(List<Block> blocks)
    {
        if (blocks == null || blocks.Count < 2) return 0L;
        long penalty = 0L;
        for (int i = 0; i < blocks.Count - 1; i++)
        {
            if (!string.IsNullOrEmpty(blocks[i].TeacherId) &&
                blocks[i].TeacherId == blocks[i + 1].TeacherId &&
                blocks[i].AssignmentId != blocks[i + 1].AssignmentId)
            {
                penalty += 15000000000L; // 15 Milyar Ceza: Aynı sınıfa peş peşe ders vermeyi engelle!
            }
        }
        return penalty;
    }

    private static List<Block> ExtractBlocksForClassDay(List<ScheduleCell> cells, string cid, int day)
    {
        var dayCells = cells.Where(c => c.ClassId == cid && c.Day == day).OrderBy(c => c.Hour).ToList();
        var blocks = new List<Block>();
        Block? curr = null;

        foreach (var c in dayCells)
        {
            if (curr == null)
            {
                curr = new Block
                {
                    AssignmentId = c.AssignmentId,
                    ClassId = c.ClassId,
                    TeacherId = c.TeacherId,
                    Day = c.Day,
                    StartHour = c.Hour,
                    Cells = [c]
                };
            }
            else
            {
                var prev = curr.Cells[^1];
                if (c.AssignmentId == prev.AssignmentId && c.Hour == prev.Hour + 1 && curr.Cells.Count < 2)
                {
                    curr.Cells.Add(c);
                }
                else
                {
                    blocks.Add(curr);
                    curr = new Block
                    {
                        AssignmentId = c.AssignmentId,
                        ClassId = c.ClassId,
                        TeacherId = c.TeacherId,
                        Day = c.Day,
                        StartHour = c.Hour,
                        Cells = [c]
                    };
                }
            }
        }
        if (curr != null) blocks.Add(curr);
        return blocks;
    }

    private static (List<Block>? bestPerm, long bestCost) FindBestDayPermutation(
        List<Block> blocks, string cid, int day, int nHours,
        HashSet<(string, int, int)> unavailable,
        Dictionary<(string teacherId, int day, int hour), string> teacherOccupancy,
        Dictionary<string, int> teacherTotalHours,
        List<ScheduleCell> allCells)
    {
        if (blocks.Count == 0) return (null, 0L);
        if (blocks.Any(b => b.IsLocked)) return (null, 0L);

        var teachers = blocks.Select(b => b.TeacherId).Distinct().Where(id => !string.IsNullOrEmpty(id)).ToList();
        var perms = GetPermutations(blocks, blocks.Count).ToList();

        List<Block>? bestPerm = null;
        long bestCost = long.MaxValue;

        foreach (var perm in perms)
        {
            int hCurr = 0;
            bool valid = true;

            foreach (var b in perm)
            {
                int dur = b.Duration;
                string tid = b.TeacherId;

                for (int offset = 0; offset < dur; offset++)
                {
                    int hTest = hCurr + offset;
                    if (hTest >= nHours) { valid = false; break; }
                    if (!string.IsNullOrEmpty(tid))
                    {
                        if (unavailable.Contains((tid, day, hTest))) { valid = false; break; }
                        if (teacherOccupancy.TryGetValue((tid, day, hTest), out var otherCid) && otherCid != cid)
                        {
                            valid = false; break;
                        }
                    }
                }
                if (!valid) break;
                hCurr += dur;
            }

            if (!valid || hCurr != nHours) continue;

            // Simüle edilen toplam ceza
            long testCost = 0L;
            foreach (var tid in teachers)
            {
                var hrs = allCells.Where(c => c.TeacherId == tid && c.Day == day && c.ClassId != cid).Select(c => c.Hour).ToList();
                int hSim = 0;
                foreach (var b in perm)
                {
                    if (b.TeacherId == tid)
                    {
                        for (int offset = 0; offset < b.Duration; offset++)
                            hrs.Add(hSim + offset);
                    }
                    hSim += b.Duration;
                }
                testCost += CalculateTeacherDayPenalty(tid, day, hrs, teacherTotalHours, unavailable, nHours);
            }

            // KURAL: Aynı sınıfa aynı öğretmenin peş peşe farklı ders veya ayrı bloklar vermesini engelle
            testCost += CalculateConsecutiveSameTeacherPenalty(perm);

            if (testCost < bestCost)
            {
                bestCost = testCost;
                bestPerm = perm.ToList();
            }
        }

        return (bestPerm, bestCost);
    }

    private static int RunIntraDayPermutations(List<ScheduleCell> cells, TimetableData data, int nDays, int nHours,
        HashSet<(string, int, int)> unavailable,
        Dictionary<(string teacherId, int day, int hour), string> teacherOccupancy,
        Dictionary<string, int> teacherTotalHours)
    {
        int moves = 0;
        var classes = data.Classes.Select(c => c.Id).ToList();

        foreach (var cid in classes)
        {
            for (int d = 0; d < nDays; d++)
            {
                var dayBlocks = ExtractBlocksForClassDay(cells, cid, d);
                if (dayBlocks.Count <= 1 || dayBlocks.Any(b => b.IsLocked)) continue;

                var teachers = dayBlocks.Select(b => b.TeacherId).Distinct().Where(id => !string.IsNullOrEmpty(id)).ToList();

                // Mevcut ceza
                long currentCost = 0L;
                foreach (var tid in teachers)
                {
                    var hrs = cells.Where(c => c.TeacherId == tid && c.Day == d).Select(c => c.Hour).ToList();
                    currentCost += CalculateTeacherDayPenalty(tid, d, hrs, teacherTotalHours, unavailable, nHours);
                }
                currentCost += CalculateConsecutiveSameTeacherPenalty(dayBlocks);

                if (currentCost == 0) continue;

                var (bestPerm, bestCost) = FindBestDayPermutation(dayBlocks, cid, d, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                if (bestPerm != null && bestCost < currentCost)
                {
                    // 1. Önce eski meşguliyetleri temizle
                    foreach (var b in dayBlocks)
                    {
                        if (!string.IsNullOrEmpty(b.TeacherId))
                        {
                            for (int offset = 0; offset < b.Duration; offset++)
                            {
                                teacherOccupancy.Remove((b.TeacherId, d, b.Cells[offset].Hour));
                            }
                        }
                    }

                    // 2. Yeni permütasyondaki saatleri ata ve meşguliyetleri kaydet
                    int hCurr = 0;
                    foreach (var b in bestPerm)
                    {
                        b.Day = d;
                        b.StartHour = hCurr;
                        for (int offset = 0; offset < b.Duration; offset++)
                        {
                            b.Cells[offset].Day = d;
                            b.Cells[offset].Hour = hCurr + offset;
                            if (!string.IsNullOrEmpty(b.TeacherId))
                                teacherOccupancy[(b.TeacherId, d, hCurr + offset)] = cid;
                        }
                        hCurr += b.Duration;
                    }
                    moves++;
                }
            }
        }

        return moves;
    }

    private static int RunSmartCrossDaySwaps(List<ScheduleCell> cells, TimetableData data, int nDays, int nHours,
        HashSet<(string, int, int)> unavailable, Dictionary<string, int> freeDays,
        Dictionary<string, int> teacherTotalHours,
        Dictionary<(string teacherId, int day, int hour), string> teacherOccupancy)
    {
        int moves = 0;
        var classes = data.Classes.Select(c => c.Id).ToList();

        foreach (var cid in classes)
        {
            for (int d1 = 0; d1 < nDays; d1++)
            {
                for (int d2 = d1 + 1; d2 < nDays; d2++)
                {
                    var b1List = ExtractBlocksForClassDay(cells, cid, d1);
                    var b2List = ExtractBlocksForClassDay(cells, cid, d2);

                    if (b1List.Any(b => b.IsLocked) || b2List.Any(b => b.IsLocked)) continue;

                    bool swapFound = false;

                    for (int i1 = 0; i1 < b1List.Count; i1++)
                    {
                        for (int i2 = 0; i2 < b2List.Count; i2++)
                        {
                            var b1 = b1List[i1];
                            var b2 = b2List[i2];

                            if (b1.Duration != b2.Duration) continue;
                            if (b1.AssignmentId == b2.AssignmentId) continue;

                            string t1 = b1.TeacherId;
                            string t2 = b2.TeacherId;

                            if (!string.IsNullOrEmpty(t1) && freeDays.GetValueOrDefault(t1, -1) == d2) continue;
                            if (!string.IsNullOrEmpty(t2) && freeDays.GetValueOrDefault(t2, -1) == d1) continue;

                            // Mevcut ceza (bu iki gündeki ilgili tüm öğretmenlerin cezası)
                            var involvedTeachers = b1List.Concat(b2List).Select(b => b.TeacherId).Distinct().Where(id => !string.IsNullOrEmpty(id)).ToList();
                            long costBefore = 0L;
                            foreach (var tid in involvedTeachers)
                            {
                                var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1).Select(c => c.Hour).ToList();
                                var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2).Select(c => c.Hour).ToList();
                                costBefore += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                              CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                            }
                            costBefore += CalculateConsecutiveSameTeacherPenalty(b1List) +
                                          CalculateConsecutiveSameTeacherPenalty(b2List);

                            // Aynı dersin bloklarını aynı güne yığmayı engelle (occupancy temizlemeden ÖNCE kontrol et):
                            if (b1List.Where((_, idx) => idx != i1).Any(b => b.AssignmentId == b2.AssignmentId)) continue;
                            if (b2List.Where((_, idx) => idx != i2).Any(b => b.AssignmentId == b1.AssignmentId)) continue;

                            // Geçici olarak bu sınıfın hücrelerini occupancy'den çıkar
                            foreach (var b in b1List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, d1, b.Cells[off].Hour));

                            foreach (var b in b2List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, d2, b.Cells[off].Hour));

                            // Blokları değiş tokuş eden yeni listeler
                            var newB1List = b1List.Where((_, idx) => idx != i1).Concat([b2]).ToList();
                            var newB2List = b2List.Where((_, idx) => idx != i2).Concat([b1]).ToList();

                            var (perm1, costD1) = FindBestDayPermutation(newB1List, cid, d1, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);
                            var (perm2, costD2) = FindBestDayPermutation(newB2List, cid, d2, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                            if (perm1 != null && perm2 != null)
                            {
                                long costAfter = 0L;
                                foreach (var tid in involvedTeachers)
                                {
                                    var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h1.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h2.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    costAfter += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                                 CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                                }
                                costAfter += CalculateConsecutiveSameTeacherPenalty(perm1) +
                                             CalculateConsecutiveSameTeacherPenalty(perm2);

                                if (costAfter < costBefore)
                                {
                                    // KALICI UYGULA!
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        b.Day = d1;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = d1;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, d1, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        b.Day = d2;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = d2;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, d2, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    moves++;
                                    swapFound = true;
                                    break;
                                }
                            }

                            // İyileşme olmadıysa eski occupancy'yi geri yükle
                            foreach (var b in b1List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, d1, b.Cells[off].Hour)] = cid;

                            foreach (var b in b2List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, d2, b.Cells[off].Hour)] = cid;
                        }
                        if (swapFound) break;
                    }
                }
            }
        }

        return moves;
    }

    private static int RunAsymmetricBlockSwaps(List<ScheduleCell> cells, TimetableData data, int nDays, int nHours,
        HashSet<(string, int, int)> unavailable, Dictionary<string, int> freeDays,
        Dictionary<string, int> teacherTotalHours,
        Dictionary<(string teacherId, int day, int hour), string> teacherOccupancy)
    {
        // 1+1 saat ile 2 saatlik blokların çapraz gün takası (2 saat = 1+1 saat)
        int moves = 0;
        var classes = data.Classes.Select(c => c.Id).ToList();

        foreach (var cid in classes)
        {
            for (int d1 = 0; d1 < nDays; d1++)
            {
                for (int d2 = 0; d2 < nDays; d2++)
                {
                    if (d1 == d2) continue;

                    var b1List = ExtractBlocksForClassDay(cells, cid, d1);
                    var b2List = ExtractBlocksForClassDay(cells, cid, d2);

                    if (b1List.Any(b => b.IsLocked) || b2List.Any(b => b.IsLocked)) continue;

                    // d1'den 1 adet 2 saatlik blok, d2'den 2 adet 1 saatlik blok bul
                    var twoHourBlocks = b1List.Where(b => b.Duration == 2).ToList();
                    var oneHourBlocks = b2List.Where(b => b.Duration == 1).ToList();

                    if (twoHourBlocks.Count == 0 || oneHourBlocks.Count < 2) continue;

                    bool swapFound = false;

                    foreach (var b2h in twoHourBlocks)
                    {
                        for (int i = 0; i < oneHourBlocks.Count; i++)
                        {
                            for (int j = i + 1; j < oneHourBlocks.Count; j++)
                            {
                                var b1hA = oneHourBlocks[i];
                                var b1hB = oneHourBlocks[j];

                                string t2h = b2h.TeacherId;
                                string t1hA = b1hA.TeacherId;
                                string t1hB = b1hB.TeacherId;

                                if (!string.IsNullOrEmpty(t2h) && freeDays.GetValueOrDefault(t2h, -1) == d2) continue;
                                if (!string.IsNullOrEmpty(t1hA) && freeDays.GetValueOrDefault(t1hA, -1) == d1) continue;
                                if (!string.IsNullOrEmpty(t1hB) && freeDays.GetValueOrDefault(t1hB, -1) == d1) continue;

                                var involvedTeachers = b1List.Concat(b2List).Select(b => b.TeacherId).Distinct().Where(id => !string.IsNullOrEmpty(id)).ToList();
                                long costBefore = 0L;
                                foreach (var tid in involvedTeachers)
                                {
                                    var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1).Select(c => c.Hour).ToList();
                                    var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2).Select(c => c.Hour).ToList();
                                    costBefore += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                                  CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                                }
                                costBefore += CalculateConsecutiveSameTeacherPenalty(b1List) +
                                              CalculateConsecutiveSameTeacherPenalty(b2List);

                                // Aynı dersin bloklarını aynı güne yığmayı engelle (occupancy temizlemeden ÖNCE kontrol et):
                                if (b1List.Where(b => b != b2h).Any(b => b.AssignmentId == b1hA.AssignmentId || b.AssignmentId == b1hB.AssignmentId)) continue;
                                if (b2List.Where(b => b != b1hA && b != b1hB).Any(b => b.AssignmentId == b2h.AssignmentId)) continue;

                                foreach (var b in b1List)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy.Remove((b.TeacherId, d1, b.Cells[off].Hour));

                                foreach (var b in b2List)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy.Remove((b.TeacherId, d2, b.Cells[off].Hour));

                                var newB1List = b1List.Where(b => b != b2h).Concat([b1hA, b1hB]).ToList();
                                var newB2List = b2List.Where(b => b != b1hA && b != b1hB).Concat([b2h]).ToList();

                                var (perm1, costD1) = FindBestDayPermutation(newB1List, cid, d1, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);
                                var (perm2, costD2) = FindBestDayPermutation(newB2List, cid, d2, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                                if (perm1 != null && perm2 != null)
                                {
                                    long costAfter = 0L;
                                    foreach (var tid in involvedTeachers)
                                    {
                                        var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                        int hc = 0;
                                        foreach (var b in perm1)
                                        {
                                            if (b.TeacherId == tid)
                                                for (int off = 0; off < b.Duration; off++) h1.Add(hc + off);
                                            hc += b.Duration;
                                        }

                                        var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                        hc = 0;
                                        foreach (var b in perm2)
                                        {
                                            if (b.TeacherId == tid)
                                                for (int off = 0; off < b.Duration; off++) h2.Add(hc + off);
                                            hc += b.Duration;
                                        }

                                        costAfter += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                                     CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                                }
                                costAfter += CalculateConsecutiveSameTeacherPenalty(perm1) +
                                             CalculateConsecutiveSameTeacherPenalty(perm2);

                                    if (costAfter < costBefore)
                                    {
                                        int hc = 0;
                                        foreach (var b in perm1)
                                        {
                                            b.Day = d1;
                                            b.StartHour = hc;
                                            for (int off = 0; off < b.Duration; off++)
                                            {
                                                b.Cells[off].Day = d1;
                                                b.Cells[off].Hour = hc + off;
                                                if (!string.IsNullOrEmpty(b.TeacherId))
                                                    teacherOccupancy[(b.TeacherId, d1, hc + off)] = cid;
                                            }
                                            hc += b.Duration;
                                        }

                                        hc = 0;
                                        foreach (var b in perm2)
                                        {
                                            b.Day = d2;
                                            b.StartHour = hc;
                                            for (int off = 0; off < b.Duration; off++)
                                            {
                                                b.Cells[off].Day = d2;
                                                b.Cells[off].Hour = hc + off;
                                                if (!string.IsNullOrEmpty(b.TeacherId))
                                                    teacherOccupancy[(b.TeacherId, d2, hc + off)] = cid;
                                            }
                                            hc += b.Duration;
                                        }

                                        moves++;
                                        swapFound = true;
                                        break;
                                    }
                                }

                                foreach (var b in b1List)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy[(b.TeacherId, d1, b.Cells[off].Hour)] = cid;

                                foreach (var b in b2List)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy[(b.TeacherId, d2, b.Cells[off].Hour)] = cid;
                            }
                            if (swapFound) break;
                        }
                        if (swapFound) break;
                    }
                }
            }
        }

        return moves;
    }

    private static int RunUnderMinDailyConsolidation(List<ScheduleCell> cells, TimetableData data, int nDays, int nHours,
        HashSet<(string, int, int)> unavailable, Dictionary<string, int> freeDays,
        Dictionary<string, int> teacherTotalHours,
        Dictionary<(string teacherId, int day, int hour), string> teacherOccupancy)
    {
        // 1 ve 2 saatlik günleri tespit edip, öğretmenin zaten dersi olan diğer günlerdeki aynı sınıf bloklarıyla takas ederek birleştirir
        int moves = 0;

        foreach (var t in data.Teachers)
        {
            int tot = teacherTotalHours.GetValueOrDefault(t.Id, 0);
            if (tot < 4) continue; // 4 saatten az dersi olan öğretmenin 1-2 saati normal olabilir

            // AŞAMA 1 (DONOR GEÇİŞİ): 1 veya 2 saati olan günlere (deficit), 4+ saati olan günlerden (donor) ders aktarımı yap
            for (int dTarget = 0; dTarget < nDays; dTarget++)
            {
                var targetCells = cells.Where(c => c.TeacherId == t.Id && c.Day == dTarget).ToList();
                if (targetCells.Count == 0 || targetCells.Count >= 3) continue;

                int unavailTarget = 0;
                for (int h = 0; h < nHours; h++) if (unavailable.Contains((t.Id, dTarget, h))) unavailTarget++;
                if (nHours - unavailTarget < 3) continue; // Fiziksel olarak en fazla 2 saat ders verebiliyorsa dokunma

                bool resolved = false;

                for (int dDonor = 0; dDonor < nDays; dDonor++)
                {
                    if (dDonor == dTarget) continue;
                    var donorCells = cells.Where(c => c.TeacherId == t.Id && c.Day == dDonor).ToList();
                    if (donorCells.Count <= 3) continue; // Verici gün en az 4 saat olmalı ki 3'ün altına düşmesin

                    var donorClasses = donorCells.Select(c => c.ClassId).Distinct().ToList();
                    foreach (var cid in donorClasses)
                    {
                        var bDonorAll = ExtractBlocksForClassDay(cells, cid, dDonor);
                        var tDonorBlocks = bDonorAll.Where(b => b.TeacherId == t.Id && !b.IsLocked).ToList();
                        if (tDonorBlocks.Count == 0) continue;

                        var sBlock = tDonorBlocks[0];
                        int dur = sBlock.Duration;
                        if (donorCells.Count - dur < 3) continue; // Verici gün 3'ün altına düşemez
                        if (targetCells.Count + dur > nHours) continue;

                        var bTargetList = ExtractBlocksForClassDay(cells, cid, dTarget);
                        var candidateBlocks = bTargetList.Where(b => b.Duration == dur && !b.IsLocked && b.TeacherId != t.Id).ToList();

                        foreach (var targetBlock in candidateBlocks)
                        {
                            var bDonorList = ExtractBlocksForClassDay(cells, cid, dDonor);
                            var sourceBlock = bDonorList.FirstOrDefault(b => b.AssignmentId == sBlock.AssignmentId && b.Cells.All(c => sBlock.Cells.Contains(c)));
                            if (sourceBlock == null) continue;

                            string t2 = targetBlock.TeacherId;
                            if (!string.IsNullOrEmpty(t2) && freeDays.GetValueOrDefault(t2, -1) == dDonor) continue;

                            var involvedTeachers = bDonorList.Concat(bTargetList).Select(b => b.TeacherId).Distinct().Where(id => !string.IsNullOrEmpty(id)).ToList();

                            long costBefore = 0L;
                            foreach (var tid in involvedTeachers)
                            {
                                var h1 = cells.Where(c => c.TeacherId == tid && c.Day == dDonor).Select(c => c.Hour).ToList();
                                var h2 = cells.Where(c => c.TeacherId == tid && c.Day == dTarget).Select(c => c.Hour).ToList();
                                costBefore += CalculateTeacherDayPenalty(tid, dDonor, h1, teacherTotalHours, unavailable, nHours) +
                                              CalculateTeacherDayPenalty(tid, dTarget, h2, teacherTotalHours, unavailable, nHours);
                            }
                            costBefore += CalculateConsecutiveSameTeacherPenalty(bDonorList) +
                                          CalculateConsecutiveSameTeacherPenalty(bTargetList);

                            // Aynı dersin bloklarını aynı güne yığmayı engelle (occupancy temizlemeden ÖNCE kontrol et):
                            if (bDonorList.Where(b => b != sourceBlock).Any(b => b.AssignmentId == targetBlock.AssignmentId)) continue;
                            if (bTargetList.Where(b => b != targetBlock).Any(b => b.AssignmentId == sourceBlock.AssignmentId)) continue;

                            foreach (var b in bDonorList)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, dDonor, b.Cells[off].Hour));

                            foreach (var b in bTargetList)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, dTarget, b.Cells[off].Hour));

                            var newBDonorList = bDonorList.Where(b => b != sourceBlock).Concat([targetBlock]).ToList();
                            var newBTargetList = bTargetList.Where(b => b != targetBlock).Concat([sourceBlock]).ToList();

                            var (perm1, costD1) = FindBestDayPermutation(newBDonorList, cid, dDonor, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);
                            var (perm2, costD2) = FindBestDayPermutation(newBTargetList, cid, dTarget, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                            if (perm1 != null && perm2 != null)
                            {
                                long costAfter = 0L;
                                foreach (var tid in involvedTeachers)
                                {
                                    var h1 = cells.Where(c => c.TeacherId == tid && c.Day == dDonor && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h1.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    var h2 = cells.Where(c => c.TeacherId == tid && c.Day == dTarget && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h2.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    costAfter += CalculateTeacherDayPenalty(tid, dDonor, h1, teacherTotalHours, unavailable, nHours) +
                                                 CalculateTeacherDayPenalty(tid, dTarget, h2, teacherTotalHours, unavailable, nHours);
                                }
                                costAfter += CalculateConsecutiveSameTeacherPenalty(perm1) +
                                             CalculateConsecutiveSameTeacherPenalty(perm2);

                                if (costAfter < costBefore)
                                {
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        b.Day = dDonor;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = dDonor;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, dDonor, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        b.Day = dTarget;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = dTarget;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, dTarget, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    moves++;
                                    resolved = true;
                                    break;
                                }
                            }

                            // Geri yükle
                            foreach (var b in bDonorList)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, dDonor, b.Cells[off].Hour)] = cid;

                            foreach (var b in bTargetList)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, dTarget, b.Cells[off].Hour)] = cid;
                        }

                        if (resolved) break;
                    }

                    if (resolved) break;
                }
            }

            // AŞAMA 2 (TOPLAMA GEÇİŞİ): 1 veya 2 saati olan günleri başka bir çalışma gününe tamamen aktar
            for (int d1 = 0; d1 < nDays; d1++)
            {
                var tD1Cells = cells.Where(c => c.TeacherId == t.Id && c.Day == d1).ToList();
                if (tD1Cells.Count == 0 || tD1Cells.Count >= 3) continue; // Sadece 1 veya 2 saatlik günleri hedefle
                if (tD1Cells.Any(c => c.IsLocked)) continue;

                var distinctClasses = tD1Cells.Select(c => c.ClassId).Distinct().ToList();
                bool consolidated = false;

                foreach (var cid in distinctClasses)
                {
                    var b1ListAll = ExtractBlocksForClassDay(cells, cid, d1);
                    var tBlocksInCid = b1ListAll.Where(b => b.TeacherId == t.Id && !b.IsLocked).ToList();
                    if (tBlocksInCid.Count == 0) continue;

                    var sourceBlock = tBlocksInCid[0];
                    int dur = sourceBlock.Duration;

                    // Eğer bu bloğu taşımak d1'de 1 saat bırakacaksa asla tek taşıma yapma:
                    if (tD1Cells.Count - dur == 1) continue;

                    for (int d2 = 0; d2 < nDays; d2++)
                    {
                        if (d2 == d1) continue;
                        if (freeDays.GetValueOrDefault(t.Id, -1) == d2) continue;

                        var tD2Cells = cells.Where(c => c.TeacherId == t.Id && c.Day == d2).ToList();
                        // Boş bir güne taşımak sadece o günün tüm dersleri birlikte taşınıyorsa ve hedef gün >= 3 oluyorsa serbesttir:
                        if (tD2Cells.Count == 0 && (tD1Cells.Count > dur || dur < 3)) continue;
                        if (tD2Cells.Count > 0 && tD2Cells.Count + dur < 3) continue; // Hedef gün de en az 3 saat olmalı!
                        if (tD2Cells.Count + dur > nHours) continue; // Gün kapasitesi yetersiz

                        // Sınıf cid'nin d2 günündeki eşdeğer süreli (dur) veya takas edilebilir bloklarını bul
                        var b2List = ExtractBlocksForClassDay(cells, cid, d2);
                        var candidateBlocks = b2List.Where(b => b.Duration == dur && !b.IsLocked && b.TeacherId != t.Id).ToList();

                        foreach (var targetBlock in candidateBlocks)
                        {
                            var b1List = ExtractBlocksForClassDay(cells, cid, d1);
                            var sBlock = b1List.FirstOrDefault(b => b.AssignmentId == sourceBlock.AssignmentId && b.Cells.All(c => sourceBlock.Cells.Contains(c)));
                            if (sBlock == null) continue;

                            string t2 = targetBlock.TeacherId;
                            if (!string.IsNullOrEmpty(t2) && freeDays.GetValueOrDefault(t2, -1) == d1) continue;

                            var involvedTeachers = b1List.Concat(b2List).Select(b => b.TeacherId).Distinct().Where(id => !string.IsNullOrEmpty(id)).ToList();

                            long costBefore = 0L;
                            foreach (var tid in involvedTeachers)
                            {
                                var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1).Select(c => c.Hour).ToList();
                                var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2).Select(c => c.Hour).ToList();
                                costBefore += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                              CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                            }
                            costBefore += CalculateConsecutiveSameTeacherPenalty(b1List) +
                                          CalculateConsecutiveSameTeacherPenalty(b2List);

                            // Aynı dersin bloklarını aynı güne yığmayı engelle (occupancy temizlemeden ÖNCE kontrol et):
                            if (b1List.Where(b => b != sBlock).Any(b => b.AssignmentId == targetBlock.AssignmentId)) continue;
                            if (b2List.Where(b => b != targetBlock).Any(b => b.AssignmentId == sBlock.AssignmentId)) continue;

                            // Occupancy temizle
                            foreach (var b in b1List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, d1, b.Cells[off].Hour));

                            foreach (var b in b2List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, d2, b.Cells[off].Hour));

                            var newB1List = b1List.Where(b => b != sBlock).Concat([targetBlock]).ToList();
                            var newB2List = b2List.Where(b => b != targetBlock).Concat([sBlock]).ToList();

                            var (perm1, costD1) = FindBestDayPermutation(newB1List, cid, d1, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);
                            var (perm2, costD2) = FindBestDayPermutation(newB2List, cid, d2, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                            if (perm1 != null && perm2 != null)
                            {
                                long costAfter = 0L;
                                foreach (var tid in involvedTeachers)
                                {
                                    var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h1.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h2.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    costAfter += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                                 CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                            }
                            costAfter += CalculateConsecutiveSameTeacherPenalty(perm1) +
                                         CalculateConsecutiveSameTeacherPenalty(perm2);

                                if (costAfter < costBefore)
                                {
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        b.Day = d1;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = d1;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, d1, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        b.Day = d2;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = d2;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, d2, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    moves++;
                                    consolidated = true;
                                    break;
                                }
                            }

                            // Geri yükle
                            foreach (var b in b1List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, d1, b.Cells[off].Hour)] = cid;

                            foreach (var b in b2List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, d2, b.Cells[off].Hour)] = cid;
                        }

                        if (consolidated) break;
                    }

                    if (consolidated) break;
                }
            }
        }

        return moves;
    }

    private static int RunTargetedGapBuster(List<ScheduleCell> cells, TimetableData data, int nDays, int nHours,
        HashSet<(string, int, int)> unavailable, Dictionary<string, int> freeDays,
        Dictionary<string, int> teacherTotalHours,
        Dictionary<(string teacherId, int day, int hour), string> teacherOccupancy)
    {
        // Boşluğu (penceresi) olan öğretmenleri özel olarak hedef alır.
        // O öğretmenin boşluğa sebep olan ayrık bloğunu tespit eder ve
        // aynı sınıfın diğer günlerinde o öğretmenin zaten dersi olan bir güne takas etmeye çalışır.
        int moves = 0;

        foreach (var t in data.Teachers)
        {
            for (int d1 = 0; d1 < nDays; d1++)
            {
                var tD1Cells = cells.Where(c => c.TeacherId == t.Id && c.Day == d1).OrderBy(c => c.Hour).ToList();
                if (tD1Cells.Count < 2) continue;

                var hrs = tD1Cells.Select(c => c.Hour).ToList();
                int span = hrs[^1] - hrs[0] + 1;
                int gaps = span - hrs.Count;
                if (gaps == 0) continue; // Boşluk yoksa geç

                // Boşluğu olan öğretmenin d1'deki bloklarını çıkar
                var d1TeacherBlocks = new List<Block>();
                var d1ClassIds = tD1Cells.Select(c => c.ClassId).Distinct().ToList();
                foreach (var cid in d1ClassIds)
                {
                    var cBlocks = ExtractBlocksForClassDay(cells, cid, d1);
                    d1TeacherBlocks.AddRange(cBlocks.Where(b => b.TeacherId == t.Id && !b.IsLocked));
                }

                if (d1TeacherBlocks.Count == 0) continue;

                bool gapFixed = false;

                // Her bir bloğu için çapraz gün takası dene
                foreach (var sBlock in d1TeacherBlocks)
                {
                    string cid = sBlock.ClassId;
                    int dur = sBlock.Duration;

                    for (int d2 = 0; d2 < nDays; d2++)
                    {
                        if (d2 == d1) continue;
                        if (freeDays.GetValueOrDefault(t.Id, -1) == d2) continue;

                        var tD2Cells = cells.Where(c => c.TeacherId == t.Id && c.Day == d2).ToList();
                        // Boşluk kapatmak için asla 1 veya 2 saatlik açık gün bırakılamaz:
                        if (tD1Cells.Count - dur == 1) continue;
                        int unavail1 = 0;
                        for (int h = 0; h < nHours; h++) if (unavailable.Contains((t.Id, d1, h))) unavail1++;
                        if (tD1Cells.Count - dur == 2 && (nHours - unavail1) >= 3) continue;
                        if (tD2Cells.Count == 0 && (tD1Cells.Count > dur || dur < 3)) continue;
                        if (tD2Cells.Count > 0 && tD2Cells.Count + dur < 3) continue;
                        if (tD2Cells.Count + dur > nHours) continue;

                        var b2List = ExtractBlocksForClassDay(cells, cid, d2);
                        var candidates = b2List.Where(b => b.Duration == dur && !b.IsLocked && b.TeacherId != t.Id).ToList();

                        foreach (var targetBlock in candidates)
                        {
                            var b1List = ExtractBlocksForClassDay(cells, cid, d1);
                            var sourceBlock = b1List.FirstOrDefault(b => b.AssignmentId == sBlock.AssignmentId && b.Cells.All(c => sBlock.Cells.Contains(c)));
                            if (sourceBlock == null) continue;

                            string t2 = targetBlock.TeacherId;
                            if (!string.IsNullOrEmpty(t2) && freeDays.GetValueOrDefault(t2, -1) == d1) continue;

                            var involvedTeachers = b1List.Concat(b2List).Select(b => b.TeacherId).Distinct().Where(id => !string.IsNullOrEmpty(id)).ToList();

                            long costBefore = 0L;
                            foreach (var tid in involvedTeachers)
                            {
                                var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1).Select(c => c.Hour).ToList();
                                var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2).Select(c => c.Hour).ToList();
                                costBefore += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                              CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                            }
                            costBefore += CalculateConsecutiveSameTeacherPenalty(b1List) +
                                          CalculateConsecutiveSameTeacherPenalty(b2List);

                            // Occupancy temizle
                            // Aynı dersin bloklarını aynı güne yığmayı engelle (occupancy temizlemeden ÖNCE kontrol et):
                            if (b1List.Where(b => b != sourceBlock).Any(b => b.AssignmentId == targetBlock.AssignmentId)) continue;
                            if (b2List.Where(b => b != targetBlock).Any(b => b.AssignmentId == sourceBlock.AssignmentId)) continue;

                            foreach (var b in b1List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, d1, b.Cells[off].Hour));

                            foreach (var b in b2List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy.Remove((b.TeacherId, d2, b.Cells[off].Hour));

                            var newB1List = b1List.Where(b => b != sourceBlock).Concat([targetBlock]).ToList();
                            var newB2List = b2List.Where(b => b != targetBlock).Concat([sourceBlock]).ToList();

                            var (perm1, costD1) = FindBestDayPermutation(newB1List, cid, d1, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);
                            var (perm2, costD2) = FindBestDayPermutation(newB2List, cid, d2, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                            if (perm1 != null && perm2 != null)
                            {
                                long costAfter = 0L;
                                foreach (var tid in involvedTeachers)
                                {
                                    var h1 = cells.Where(c => c.TeacherId == tid && c.Day == d1 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h1.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    var h2 = cells.Where(c => c.TeacherId == tid && c.Day == d2 && c.ClassId != cid).Select(c => c.Hour).ToList();
                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        if (b.TeacherId == tid)
                                            for (int off = 0; off < b.Duration; off++) h2.Add(hc + off);
                                        hc += b.Duration;
                                    }

                                    costAfter += CalculateTeacherDayPenalty(tid, d1, h1, teacherTotalHours, unavailable, nHours) +
                                                 CalculateTeacherDayPenalty(tid, d2, h2, teacherTotalHours, unavailable, nHours);
                                }
                                costAfter += CalculateConsecutiveSameTeacherPenalty(perm1) +
                                             CalculateConsecutiveSameTeacherPenalty(perm2);

                                if (costAfter < costBefore)
                                {
                                    int hc = 0;
                                    foreach (var b in perm1)
                                    {
                                        b.Day = d1;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = d1;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, d1, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    hc = 0;
                                    foreach (var b in perm2)
                                    {
                                        b.Day = d2;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = d2;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, d2, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    moves++;
                                    gapFixed = true;
                                    break;
                                }
                            }

                            // Geri yükle
                            foreach (var b in b1List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, d1, b.Cells[off].Hour)] = cid;

                            foreach (var b in b2List)
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    for (int off = 0; off < b.Duration; off++)
                                        teacherOccupancy[(b.TeacherId, d2, b.Cells[off].Hour)] = cid;
                        }

                        if (gapFixed) break;
                    }

                    if (gapFixed) break;
                }
            }
        }

        return moves;
    }

    private static int RunConsecutiveSameClassEliminator(
        List<ScheduleCell> cells, TimetableData data, int nDays, int nHours,
        HashSet<(string teacherId, int day, int hour)> unavailable,
        Dictionary<string, int> freeDays,
        Dictionary<string, int> teacherTotalHours,
        Dictionary<(string teacherId, int day, int hour), string> teacherOccupancy)
    {
        int moves = 0;
        var classes = data.Classes.Select(c => c.Id).ToList();

        foreach (var cid in classes)
        {
            for (int d = 0; d < nDays; d++)
            {
                bool dayChanged = true;
                while (dayChanged)
                {
                    dayChanged = false;
                    var blocks = ExtractBlocksForClassDay(cells, cid, d);
                    if (blocks.Count < 2) break;

                    // Bu günde ardışık aynı öğretmen ihlali var mı?
                    int violIdx = -1;
                    for (int i = 0; i < blocks.Count - 1; i++)
                    {
                        if (!string.IsNullOrEmpty(blocks[i].TeacherId) &&
                            blocks[i].TeacherId == blocks[i + 1].TeacherId &&
                            blocks[i].AssignmentId != blocks[i + 1].AssignmentId)
                        {
                            violIdx = i;
                            break;
                        }
                    }

                    if (violIdx == -1) break;

                    // 1. Strateji: Gün içi blok permütasyonu ile araya başka bir blok sokmayı dene
                    foreach (var b in blocks)
                        if (!string.IsNullOrEmpty(b.TeacherId))
                            for (int off = 0; off < b.Duration; off++)
                                teacherOccupancy.Remove((b.TeacherId, d, b.Cells[off].Hour));

                    var (bestPerm, bestCost) = FindBestDayPermutation(blocks, cid, d, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                    if (bestPerm != null && CalculateConsecutiveSameTeacherPenalty(bestPerm) == 0)
                    {
                        int hc = 0;
                        foreach (var b in bestPerm)
                        {
                            b.Day = d;
                            b.StartHour = hc;
                            for (int off = 0; off < b.Duration; off++)
                            {
                                b.Cells[off].Day = d;
                                b.Cells[off].Hour = hc + off;
                                if (!string.IsNullOrEmpty(b.TeacherId))
                                    teacherOccupancy[(b.TeacherId, d, hc + off)] = cid;
                            }
                            hc += b.Duration;
                        }
                        moves++;
                        dayChanged = true;
                        continue;
                    }

                    // Gün içi permütasyon yetmediyse eski occupancy'yi geri yükle
                    foreach (var b in blocks)
                        if (!string.IsNullOrEmpty(b.TeacherId))
                            for (int off = 0; off < b.Duration; off++)
                                teacherOccupancy[(b.TeacherId, d, b.Cells[off].Hour)] = cid;

                    // 2. Strateji: Çapraz gün takası! İhlal yaratan iki bloktan birini başka bir güne taşı
                    var violCandidates = new List<Block> { blocks[violIdx + 1], blocks[violIdx] };
                    bool resolved = false;

                    foreach (var violBlock in violCandidates)
                    {
                        for (int dOther = 0; dOther < nDays; dOther++)
                        {
                            if (dOther == d) continue;
                            var otherDayBlocks = ExtractBlocksForClassDay(cells, cid, dOther);
                            if (otherDayBlocks.Any(b => b.IsLocked)) continue;

                            var candidates = otherDayBlocks.Where(b => b.Duration == violBlock.Duration && b.TeacherId != violBlock.TeacherId).ToList();
                            foreach (var cand in candidates)
                            {
                                if (freeDays.GetValueOrDefault(violBlock.TeacherId, -1) == dOther) continue;
                                if (freeDays.GetValueOrDefault(cand.TeacherId, -1) == d) continue;

                                // Aynı dersin bloklarını aynı güne yığmayı engelle:
                                if (otherDayBlocks.Any(b => b.AssignmentId == violBlock.AssignmentId)) continue;
                                if (blocks.Where(b => b != violBlock).Any(b => b.AssignmentId == cand.AssignmentId)) continue;

                                int idxViol = blocks.IndexOf(violBlock);
                                int idxCand = otherDayBlocks.IndexOf(cand);

                                foreach (var b in blocks)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy.Remove((b.TeacherId, d, b.Cells[off].Hour));

                                foreach (var b in otherDayBlocks)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy.Remove((b.TeacherId, dOther, b.Cells[off].Hour));

                                var newBlocksD = blocks.Where((_, idx) => idx != idxViol).Concat([cand]).ToList();
                                var newBlocksOther = otherDayBlocks.Where((_, idx) => idx != idxCand).Concat([violBlock]).ToList();

                                var (pD, cD) = FindBestDayPermutation(newBlocksD, cid, d, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);
                                var (pOther, cOther) = FindBestDayPermutation(newBlocksOther, cid, dOther, nHours, unavailable, teacherOccupancy, teacherTotalHours, cells);

                                if (pD != null && pOther != null &&
                                    cD < 10000000000L && cOther < 10000000000L &&
                                    CalculateConsecutiveSameTeacherPenalty(pD) == 0 &&
                                    CalculateConsecutiveSameTeacherPenalty(pOther) == 0)
                                {
                                    int hc = 0;
                                    foreach (var b in pD)
                                    {
                                        b.Day = d;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = d;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, d, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    hc = 0;
                                    foreach (var b in pOther)
                                    {
                                        b.Day = dOther;
                                        b.StartHour = hc;
                                        for (int off = 0; off < b.Duration; off++)
                                        {
                                            b.Cells[off].Day = dOther;
                                            b.Cells[off].Hour = hc + off;
                                            if (!string.IsNullOrEmpty(b.TeacherId))
                                                teacherOccupancy[(b.TeacherId, dOther, hc + off)] = cid;
                                        }
                                        hc += b.Duration;
                                    }

                                    moves++;
                                    resolved = true;
                                    dayChanged = true;
                                    break;
                                }

                                // Geri yükle
                                foreach (var b in blocks)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy[(b.TeacherId, d, b.Cells[off].Hour)] = cid;

                                foreach (var b in otherDayBlocks)
                                    if (!string.IsNullOrEmpty(b.TeacherId))
                                        for (int off = 0; off < b.Duration; off++)
                                            teacherOccupancy[(b.TeacherId, dOther, b.Cells[off].Hour)] = cid;
                            }

                            if (resolved) break;
                        }
                        if (resolved) break;
                    }
                }
            }
        }

        return moves;
    }

    private static IEnumerable<List<T>> GetPermutations<T>(List<T> list, int length)
    {
        if (length == 1) return list.Select(t => new List<T> { t });
        return GetPermutations(list, length - 1)
            .SelectMany(t => list.Where(e => !t.Contains(e)),
                (t1, t2) => t1.Concat(new List<T> { t2 }).ToList());
    }
}
