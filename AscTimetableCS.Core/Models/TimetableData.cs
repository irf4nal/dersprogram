namespace AscTimetableCS.Core.Models;

public class TimetableData
{
    private SchoolInfo _schoolInfo = new();

    public SchoolInfo SchoolInfo
    {
        get => _schoolInfo;
        set
        {
            _schoolInfo = value ?? new();
            if (!string.IsNullOrWhiteSpace(_schoolInfo.Name)) _schoolName = _schoolInfo.Name;
            if (!string.IsNullOrWhiteSpace(_schoolInfo.AcademicYear)) _academicYear = _schoolInfo.AcademicYear;
        }
    }

    private string _schoolName = "Örnek Okul";
    public string SchoolName
    {
        get => !string.IsNullOrWhiteSpace(_schoolInfo.Name) ? _schoolInfo.Name : _schoolName;
        set
        {
            _schoolName = value;
            if (_schoolInfo != null) _schoolInfo.Name = value;
        }
    }

    private string _academicYear = "2024-2025";
    public string AcademicYear
    {
        get => !string.IsNullOrWhiteSpace(_schoolInfo.AcademicYear) ? _schoolInfo.AcademicYear : _academicYear;
        set
        {
            _academicYear = value;
            if (_schoolInfo != null) _schoolInfo.AcademicYear = value;
        }
    }
    public List<Teacher> Teachers { get; set; } = [];
    public List<SchoolClass> Classes { get; set; } = [];
    public List<Subject> Subjects { get; set; } = [];
    public List<Classroom> Classrooms { get; set; } = [];
    public List<LessonAssignment> Assignments { get; set; } = [];
    public TimetableConstraints Constraints { get; set; } = new();
    public List<ScheduleCell> Solution { get; set; } = [];
    public List<DutyPlace> DutyPlaces { get; set; } = [];
    public List<DutyAssignment> DutyAssignments { get; set; } = [];
    public CourseSettings CourseSettings { get; set; } = new();
    public List<CourseSession> Courses { get; set; } = [];
    public List<TimetableSnapshot> Snapshots { get; set; } = [];
    public bool UseShortSubjectNamesInReports { get; set; } = false;
    public BellScheduleSetting BellSchedule { get; set; } = new();

    /// <summary>
    /// Tanımlı zil/ders zaman tablosuna göre verilen ders saatinin (0-indeksli) saat aralığını döner.
    /// </summary>
    public string GetHourTime(int hourIndex)
    {
        if (BellSchedule?.CustomSlots != null && hourIndex >= 0 && hourIndex < BellSchedule.CustomSlots.Count)
        {
            var slot = BellSchedule.CustomSlots[hourIndex];
            if (!string.IsNullOrWhiteSpace(slot.DisplayRange)) return slot.DisplayRange;
        }

        return hourIndex switch
        {
            0 => "08:30-09:10",
            1 => "09:20-10:00",
            2 => "10:10-10:50",
            3 => "11:00-11:40",
            4 => "11:50-12:30",
            5 => "13:15-13:55",
            6 => "14:05-14:45",
            7 => "14:55-15:35",
            _ => ""
        };
    }

    /// <summary>
    /// Rapor ve çıktılarda dersin uzun veya kısa adını döndürür.
    /// </summary>
    public string FormatSubjectName(string subjectName, bool? useShortNames = null)
    {
        bool shortNames = useShortNames ?? UseShortSubjectNamesInReports;
        if (!shortNames || string.IsNullOrWhiteSpace(subjectName))
            return subjectName;

        var subj = Subjects.FirstOrDefault(s => string.Equals(s.Name, subjectName, StringComparison.OrdinalIgnoreCase));
        if (subj != null && !string.IsNullOrWhiteSpace(subj.ShortCode))
            return subj.ShortCode;

        return subjectName;
    }

    /// <summary>
    /// Ders programı hücresi (ScheduleCell) için uzun veya kısa ders adını döndürür.
    /// </summary>
    public string FormatSubjectName(ScheduleCell? cell, bool? useShortNames = null)
    {
        if (cell == null || string.IsNullOrWhiteSpace(cell.SubjectName))
            return cell?.SubjectName ?? string.Empty;

        bool shortNames = useShortNames ?? UseShortSubjectNamesInReports;
        if (!shortNames)
            return cell.SubjectName;

        if (!string.IsNullOrEmpty(cell.AssignmentId))
        {
            var asgn = Assignments.FirstOrDefault(a => a.Id == cell.AssignmentId);
            if (asgn != null && !string.IsNullOrEmpty(asgn.SubjectId))
            {
                var s = Subjects.FirstOrDefault(sub => sub.Id == asgn.SubjectId);
                if (s != null && !string.IsNullOrWhiteSpace(s.ShortCode))
                    return s.ShortCode;
            }
        }

        return FormatSubjectName(cell.SubjectName, shortNames);
    }

    /// <summary>
    /// Kurs seansı (CourseSession) için uzun veya kısa ders adını döndürür.
    /// </summary>
    public string FormatSubjectName(CourseSession? session, bool? useShortNames = null)
    {
        if (session == null || string.IsNullOrWhiteSpace(session.SubjectName))
            return session?.SubjectName ?? string.Empty;

        bool shortNames = useShortNames ?? UseShortSubjectNamesInReports;
        if (!shortNames)
            return session.SubjectName;

        if (!string.IsNullOrEmpty(session.SubjectId))
        {
            var s = Subjects.FirstOrDefault(sub => sub.Id == session.SubjectId);
            if (s != null && !string.IsNullOrWhiteSpace(s.ShortCode))
                return s.ShortCode;
        }

        return FormatSubjectName(session.SubjectName, shortNames);
    }

    // Örnek bir veri seti üreten yardımcı metot
    public static TimetableData CreateSampleData()
    {
        var data = new TimetableData();

        // Dersler ve renkleri
        var mat = new Subject { Name = "Matematik", ShortCode = "MAT", ColorHex = "#3498db" };
        var fiz = new Subject { Name = "Fizik", ShortCode = "FİZ", ColorHex = "#9b59b6" };
        var kim = new Subject { Name = "Kimya", ShortCode = "KİM", ColorHex = "#1abc9c" };
        var biy = new Subject { Name = "Biyoloji", ShortCode = "BİY", ColorHex = "#2ecc71" };
        var ede = new Subject { Name = "Türk Dili ve Edebiyatı", ShortCode = "TDE", ColorHex = "#e74c3c" };
        var tar = new Subject { Name = "Tarih", ShortCode = "TAR", ColorHex = "#e67e22" };
        var ing = new Subject { Name = "İngilizce", ShortCode = "İNG", ColorHex = "#f1c40f" };
        var bed = new Subject { Name = "Beden Eğitimi", ShortCode = "BED", ColorHex = "#34495e" };

        data.Subjects.AddRange([mat, fiz, kim, biy, ede, tar, ing, bed]);

        // Öğretmenler
        var tMat1 = new Teacher { Name = "Ahmet Yılmaz", Branch = "Matematik", ColorHex = mat.ColorHex };
        var tMat2 = new Teacher { Name = "Fatma Kaya", Branch = "Matematik", ColorHex = mat.ColorHex };
        var tFiz = new Teacher { Name = "Mehmet Demir", Branch = "Fizik", ColorHex = fiz.ColorHex };
        var tKim = new Teacher { Name = "Ayşe Şahin", Branch = "Kimya", ColorHex = kim.ColorHex };
        var tBiy = new Teacher { Name = "Mustafa Çelik", Branch = "Biyoloji", ColorHex = biy.ColorHex };
        var tEde = new Teacher { Name = "Zeynep Aydın", Branch = "Edebiyat", ColorHex = ede.ColorHex };
        var tTar = new Teacher { Name = "Ali Öztürk", Branch = "Tarih", ColorHex = tar.ColorHex };
        var tIng = new Teacher { Name = "Elif Yıldız", Branch = "İngilizce", ColorHex = ing.ColorHex };
        var tBed = new Teacher { Name = "Hakan Arslan", Branch = "Beden Eğitimi", ColorHex = bed.ColorHex };

        // Özel kısıt örneği: Ahmet Hoca Salı günleri 7 ve 8. saatlerde gelemiyor
        tMat1.UnavailableSlots.Add(new TimeSlot(1, 6)); // Salı 7. saat
        tMat1.UnavailableSlots.Add(new TimeSlot(1, 7)); // Salı 8. saat

        data.Teachers.AddRange([tMat1, tMat2, tFiz, tKim, tBiy, tEde, tTar, tIng, tBed]);

        // Sınıflar
        var c9A = new SchoolClass { Name = "9-A", GradeLevel = 9 };
        var c9B = new SchoolClass { Name = "9-B", GradeLevel = 9 };
        var c10A = new SchoolClass { Name = "10-A", GradeLevel = 10 };
        var c10B = new SchoolClass { Name = "10-B", GradeLevel = 10 };

        data.Classes.AddRange([c9A, c9B, c10A, c10B]);

        // Ders Atamaları (9-A için)
        data.Assignments.Add(new LessonAssignment { TeacherId = tMat1.Id, TeacherName = tMat1.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = mat.Id, SubjectName = mat.Name, SubjectColor = mat.ColorHex, TotalHours = 6, BlockDistribution = "2+2+2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tFiz.Id, TeacherName = tFiz.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = fiz.Id, SubjectName = fiz.Name, SubjectColor = fiz.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tKim.Id, TeacherName = tKim.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = kim.Id, SubjectName = kim.Name, SubjectColor = kim.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tBiy.Id, TeacherName = tBiy.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = biy.Id, SubjectName = biy.Name, SubjectColor = biy.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tEde.Id, TeacherName = tEde.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = ede.Id, SubjectName = ede.Name, SubjectColor = ede.ColorHex, TotalHours = 5, BlockDistribution = "2+2+1" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tTar.Id, TeacherName = tTar.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = tar.Id, SubjectName = tar.Name, SubjectColor = tar.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tIng.Id, TeacherName = tIng.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = ing.Id, SubjectName = ing.Name, SubjectColor = ing.ColorHex, TotalHours = 4, BlockDistribution = "2+2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tBed.Id, TeacherName = tBed.Name, ClassId = c9A.Id, ClassName = c9A.Name, SubjectId = bed.Id, SubjectName = bed.Name, SubjectColor = bed.ColorHex, TotalHours = 2, BlockDistribution = "2" });

        // Ders Atamaları (9-B için)
        data.Assignments.Add(new LessonAssignment { TeacherId = tMat2.Id, TeacherName = tMat2.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = mat.Id, SubjectName = mat.Name, SubjectColor = mat.ColorHex, TotalHours = 6, BlockDistribution = "2+2+2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tFiz.Id, TeacherName = tFiz.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = fiz.Id, SubjectName = fiz.Name, SubjectColor = fiz.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tKim.Id, TeacherName = tKim.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = kim.Id, SubjectName = kim.Name, SubjectColor = kim.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tBiy.Id, TeacherName = tBiy.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = biy.Id, SubjectName = biy.Name, SubjectColor = biy.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tEde.Id, TeacherName = tEde.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = ede.Id, SubjectName = ede.Name, SubjectColor = ede.ColorHex, TotalHours = 5, BlockDistribution = "2+2+1" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tTar.Id, TeacherName = tTar.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = tar.Id, SubjectName = tar.Name, SubjectColor = tar.ColorHex, TotalHours = 2, BlockDistribution = "2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tIng.Id, TeacherName = tIng.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = ing.Id, SubjectName = ing.Name, SubjectColor = ing.ColorHex, TotalHours = 4, BlockDistribution = "2+2" });
        data.Assignments.Add(new LessonAssignment { TeacherId = tBed.Id, TeacherName = tBed.Name, ClassId = c9B.Id, ClassName = c9B.Name, SubjectId = bed.Id, SubjectName = bed.Name, SubjectColor = bed.ColorHex, TotalHours = 2, BlockDistribution = "2" });

        return data;
    }
}
