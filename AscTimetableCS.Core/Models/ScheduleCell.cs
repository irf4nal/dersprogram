namespace AscTimetableCS.Core.Models;

public class ScheduleCell
{
    public int Day { get; set; }
    public int Hour { get; set; }
    public string AssignmentId { get; set; } = string.Empty;
    public string TeacherId { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string ClassId { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public string SubjectName { get; set; } = string.Empty;
    public string SubjectColor { get; set; } = "#3498db";
    public string? ClassroomName { get; set; }
    public string GroupName { get; set; } = "Tümü";
    public bool IsLocked { get; set; } = false; // İdareci elle sabitlediyse

    public override string ToString() => $"[D{Day}, H{Hour}] {ClassName} - {SubjectName} ({TeacherName})";
}
