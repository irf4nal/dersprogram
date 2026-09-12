namespace AscTimetableCS.Core.Models;

public class CourseSettings
{
    public bool Enabled { get; set; } = true;
    
    // Günde kaç ders kurs olacak (Örn: 2 saat -> Kurs 1. Ders, Kurs 2. Ders)
    public int HoursPerDay { get; set; } = 2;

    // Hangi günlerde kurs var (0: Pazartesi ... 4: Cuma, 5: Cumartesi, 6: Pazar)
    public List<int> ActiveDays { get; set; } = [0, 1, 2, 3, 4];
}

public class CourseSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string TeacherId { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string SubjectId { get; set; } = string.Empty;
    public string SubjectName { get; set; } = string.Empty;
    public string SubjectColor { get; set; } = "#8B5CF6";
    
    // Sınıf veya Kurs Grup Adı (Örn: 8-A, DYK Sayısal, 12-B Kursu)
    public string ClassOrGroupName { get; set; } = string.Empty;

    // 0: Pazartesi, 1: Salı, 2: Çarşamba, 3: Perşembe, 4: Cuma, 5: Cumartesi, 6: Pazar
    public int Day { get; set; } = 0;

    // Kurs içindeki ders saati (0: Kurs 1. Ders, 1: Kurs 2. Ders, 2: Kurs 3. Ders...)
    public int CourseHourIndex { get; set; } = 0;

    // Opsiyonel Derslik / Laboratuvar
    public string ClassroomName { get; set; } = string.Empty;

    [System.Text.Json.Serialization.JsonIgnore]
    public string DayName => Day >= 0 && Day < TimeSlot.DayNames.Length ? TimeSlot.DayNames[Day] : $"Gün {Day + 1}";

    [System.Text.Json.Serialization.JsonIgnore]
    public string HourName => $"Kurs {CourseHourIndex + 1}. Ders";

    public override string ToString() => $"{DayName} {HourName}: {TeacherName} - {SubjectName} ({ClassOrGroupName})";
}
