using System;
using System.Collections.Generic;
using System.Linq;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

public class SnapshotComparisonResult
{
    public TimetableSnapshot BaseSnapshot { get; set; } = null!;
    public TimetableSnapshot TargetSnapshot { get; set; } = null!;
    public int ScoreDiff => TargetSnapshot.QualityScore - BaseSnapshot.QualityScore;
    public int GapDiff => TargetSnapshot.TotalGaps - BaseSnapshot.TotalGaps;
    public int PlacedHoursDiff => TargetSnapshot.TotalPlacedHours - BaseSnapshot.TotalPlacedHours;
    public double FreeDayRateDiff => TargetSnapshot.FreeDaySatisfactionRate - BaseSnapshot.FreeDaySatisfactionRate;
    public double MorningHardRateDiff => TargetSnapshot.MorningHardSubjectRate - BaseSnapshot.MorningHardSubjectRate;
}

public static class SnapshotService
{
    public static TimetableSnapshot CreateSnapshot(TimetableData data, string? name = null, string note = "")
    {
        var quality = TimetableQualityService.Analyze(data);

        string autoName = string.IsNullOrWhiteSpace(name)
            ? $"Dağıtım #{data.Snapshots.Count + 1} ({quality.OverallScore} Puan)"
            : name.Trim();

        var snapshot = new TimetableSnapshot
        {
            Id = Guid.NewGuid().ToString(),
            Name = autoName,
            CreatedAt = DateTime.Now,
            Note = note?.Trim() ?? string.Empty,
            QualityScore = quality.OverallScore,
            TotalPlacedHours = data.Solution.Count,
            TotalGaps = quality.TotalTeacherGaps,
            FreeDaySatisfactionRate = quality.FreeDaySuccessRate,
            MorningHardSubjectRate = quality.HardLessonsMorningRate,
            Solution = CloneSolution(data.Solution),
            Courses = CloneCourses(data.Courses)
        };

        data.Snapshots.Add(snapshot);
        return snapshot;
    }

    public static bool RestoreSnapshot(TimetableData data, string snapshotId)
    {
        var snapshot = data.Snapshots.FirstOrDefault(s => s.Id == snapshotId);
        if (snapshot == null) return false;

        return RestoreSnapshot(data, snapshot);
    }

    public static bool RestoreSnapshot(TimetableData data, TimetableSnapshot snapshot)
    {
        if (snapshot == null) return false;

        data.Solution = CloneSolution(snapshot.Solution);
        data.Courses = CloneCourses(snapshot.Courses);
        return true;
    }

    public static bool DeleteSnapshot(TimetableData data, string snapshotId)
    {
        var snapshot = data.Snapshots.FirstOrDefault(s => s.Id == snapshotId);
        if (snapshot == null) return false;

        return data.Snapshots.Remove(snapshot);
    }

    public static SnapshotComparisonResult Compare(TimetableSnapshot baseSnapshot, TimetableSnapshot targetSnapshot)
    {
        return new SnapshotComparisonResult
        {
            BaseSnapshot = baseSnapshot,
            TargetSnapshot = targetSnapshot
        };
    }

    public static List<ScheduleCell> CloneSolution(IEnumerable<ScheduleCell> source)
    {
        return source.Select(c => new ScheduleCell
        {
            Day = c.Day,
            Hour = c.Hour,
            AssignmentId = c.AssignmentId,
            ClassId = c.ClassId,
            ClassName = c.ClassName,
            TeacherId = c.TeacherId,
            TeacherName = c.TeacherName,
            SubjectName = c.SubjectName,
            SubjectColor = c.SubjectColor,
            ClassroomName = c.ClassroomName,
            GroupName = c.GroupName,
            IsLocked = c.IsLocked
        }).ToList();
    }

    public static List<CourseSession> CloneCourses(IEnumerable<CourseSession> source)
    {
        return source.Select(cs => new CourseSession
        {
            Id = cs.Id,
            Day = cs.Day,
            CourseHourIndex = cs.CourseHourIndex,
            TeacherId = cs.TeacherId,
            TeacherName = cs.TeacherName,
            SubjectId = cs.SubjectId,
            SubjectName = cs.SubjectName,
            SubjectColor = cs.SubjectColor,
            ClassOrGroupName = cs.ClassOrGroupName,
            ClassroomName = cs.ClassroomName
        }).ToList();
    }
}
