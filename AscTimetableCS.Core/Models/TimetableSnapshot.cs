using System;
using System.Collections.Generic;

namespace AscTimetableCS.Core.Models;

public class TimetableSnapshot
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string Note { get; set; } = string.Empty;
    public int QualityScore { get; set; } = 0;
    public int TotalPlacedHours { get; set; } = 0;
    public int TotalGaps { get; set; } = 0;
    public double FreeDaySatisfactionRate { get; set; } = 0;
    public double MorningHardSubjectRate { get; set; } = 0;

    public List<ScheduleCell> Solution { get; set; } = [];
    public List<CourseSession> Courses { get; set; } = [];
}
