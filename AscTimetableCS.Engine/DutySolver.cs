using Google.OrTools.Sat;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Engine;

public class DutySolveResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<DutyAssignment> Assignments { get; set; } = [];
}

public class DutySolver
{
    public DutySolveResult Solve(TimetableData data)
    {
        var result = new DutySolveResult();

        if (data.DutyPlaces.Count == 0)
        {
            result.Success = false;
            result.Message = "Lütfen önce en az 1 nöbet yeri (Bahçe, Katlar vb.) tanımlayın.";
            return result;
        }

        if (data.Teachers.Count == 0)
        {
            result.Success = false;
            result.Message = "Nöbet dağıtımı için öğretmen listesi boş olamaz.";
            return result;
        }

        int nDays = data.Constraints.DaysPerWeek;
        var places = data.DutyPlaces;
        var teachers = data.Teachers;

        int totalDutySlots = nDays * places.Count;
        int maxDutiesPerTeacher = Math.Max(1, (int)Math.Ceiling((double)totalDutySlots / teachers.Count));

        var model = new CpModel();

        // assign[t, d, p] = 1 if teacher t assigned to day d and place p
        var assign = new Dictionary<(string tId, int d, string pId), BoolVar>();

        foreach (var t in teachers)
        {
            for (int d = 0; d < nDays; d++)
            {
                // Öğretmenin o gün okulda olup olmadığı kontrol edilir
                bool isFreeDay = t.PreferredFreeDay == d;
                int lessonsCount = data.Solution.Count(c => c.TeacherId == t.Id && c.Day == d);
                bool hasNoLessons = data.Solution.Count > 0 && lessonsCount == 0;

                foreach (var p in places)
                {
                    var v = model.NewBoolVar($"duty_{t.Id}_d{d}_p{p.Id}");
                    assign[(t.Id, d, p.Id)] = v;

                    // KISIT 1: Boş gününde veya hiç dersi olmayan günde KESİNLİKLE nöbet verilemez!
                    if (isFreeDay || hasNoLessons)
                    {
                        model.Add(v == 0);
                    }
                }
            }
        }

        // KISIT 2: Her gün her nöbet yerine TAM 1 öğretmen atanmalıdır
        for (int d = 0; d < nDays; d++)
        {
            foreach (var p in places)
            {
                var candidates = teachers.Select(t => assign[(t.Id, d, p.Id)]).ToList();
                model.Add(LinearExpr.Sum(candidates) == 1);
            }
        }

        // KISIT 3: Bir öğretmen aynı gün içinde en fazla 1 nöbet yeri alabilir
        foreach (var t in teachers)
        {
            for (int d = 0; d < nDays; d++)
            {
                var dayDuties = places.Select(p => assign[(t.Id, d, p.Id)]).ToList();
                model.Add(LinearExpr.Sum(dayDuties) <= 1);
            }
        }

        // KISIT 4: Haftalık nöbet sayısı sınırı (eşit dağılım)
        foreach (var t in teachers)
        {
            var weekDuties = new List<BoolVar>();
            for (int d = 0; d < nDays; d++)
            {
                foreach (var p in places)
                {
                    weekDuties.Add(assign[(t.Id, d, p.Id)]);
                }
            }
            model.Add(LinearExpr.Sum(weekDuties) <= maxDutiesPerTeacher);
        }

        // OPTİMİZASYON: Nöbeti öğretmenin okulda en çok dersinin olduğu günlere ver
        var objectiveTerms = new List<LinearExpr>();
        foreach (var t in teachers)
        {
            for (int d = 0; d < nDays; d++)
            {
                int lessonsCount = data.Solution.Count(c => c.TeacherId == t.Id && c.Day == d);
                foreach (var p in places)
                {
                    var v = assign[(t.Id, d, p.Id)];
                    // Öğretmenin dersi ne kadar çoksa oraya nöbet yazılması o kadar teşvik edilir
                    objectiveTerms.Add(v * (lessonsCount * 10 + 1));
                }
            }
        }

        model.Maximize(LinearExpr.Sum(objectiveTerms));

        var solver = new CpSolver();
        solver.StringParameters = "max_time_in_seconds:10.0";
        var status = solver.Solve(model);

        if (status is CpSolverStatus.Optimal or CpSolverStatus.Feasible)
        {
            result.Success = true;
            result.Message = "MEB standartlarına uygun haftalık nöbet çizelgesi başarıyla oluşturuldu.";
            for (int d = 0; d < nDays; d++)
            {
                foreach (var p in places)
                {
                    foreach (var t in teachers)
                    {
                        if (solver.BooleanValue(assign[(t.Id, d, p.Id)]))
                        {
                            result.Assignments.Add(new DutyAssignment
                            {
                                Day = d,
                                DutyPlaceId = p.Id,
                                DutyPlaceName = p.Name,
                                TeacherId = t.Id,
                                TeacherName = t.Name,
                                Branch = t.Branch
                            });
                            break;
                        }
                    }
                }
            }
        }
        else
        {
            result.Success = false;
            result.Message = "Mevcut öğretmen sayısı veya boş gün kısıtlamaları nedeniyle nöbet yerleri doldurulamadı. Lütfen öğretmenlerin boş günlerini kontrol edin veya nöbet yeri sayısını azaltın.";
        }

        return result;
    }
}
