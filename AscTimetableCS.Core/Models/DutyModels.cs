namespace AscTimetableCS.Core.Models;

public class DutyPlace
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty; // Örn: Bahçe, 1. Kat, 2. Kat, Zemin Kat
    public string Description { get; set; } = string.Empty;
}

public class DutyAssignment
{
    public int Day { get; set; } // 0: Pazartesi .. 4: Cuma
    public string DutyPlaceId { get; set; } = string.Empty;
    public string DutyPlaceName { get; set; } = string.Empty;
    public string TeacherId { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string Branch { get; set; } = string.Empty;

    public override string ToString() => $"{TimeSlot.DayNames[Day]} - {DutyPlaceName}: {TeacherName}";
}
