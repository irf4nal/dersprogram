namespace AscTimetableCS.Core.Models;

public class SchoolClass
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty; // Örn: 9-A, 10-B
    public string ShortCode { get; set; } = string.Empty;
    public int GradeLevel { get; set; } = 9;
    public string ColorHex { get; set; } = "#e67e22";
    public int MaxHoursPerDay { get; set; } = 7;
    public bool AllowGaps { get; set; } = false; // Sınıflarda boş ders yasağı
    public bool PreferHardLessonsEarly { get; set; } = true; // Matematik/Fen gibi zor dersler sabah saatlerine
    public string? ClassTeacherId { get; set; }
    public string? ClassTeacherName { get; set; }

    private int _weeklyTargetHours = 0;
    public int WeeklyTargetHours
    {
        get => _weeklyTargetHours > 0 ? _weeklyTargetHours : (MaxHoursPerDay > 0 ? MaxHoursPerDay * 5 : 35);
        set => _weeklyTargetHours = value;
    }

    public override string ToString() => Name;
}
