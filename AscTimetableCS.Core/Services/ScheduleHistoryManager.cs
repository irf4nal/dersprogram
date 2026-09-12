using System;
using System.Collections.Generic;
using System.Linq;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

public class ScheduleHistoryItem
{
    public string Description { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public List<ScheduleCell> Solution { get; set; } = [];
    public List<CourseSession> Courses { get; set; } = [];
}

public class ScheduleHistoryManager
{
    private const int MaxHistoryCount = 50;
    private readonly Stack<ScheduleHistoryItem> _undoStack = new();
    private readonly Stack<ScheduleHistoryItem> _redoStack = new();

    public event EventHandler? HistoryChanged;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public string UndoDescription => CanUndo ? _undoStack.Peek().Description : string.Empty;
    public string RedoDescription => CanRedo ? _redoStack.Peek().Description : string.Empty;

    public void PushState(string description, IEnumerable<ScheduleCell> currentSolution, IEnumerable<CourseSession> currentCourses)
    {
        var item = new ScheduleHistoryItem
        {
            Description = description,
            Timestamp = DateTime.Now,
            Solution = SnapshotService.CloneSolution(currentSolution),
            Courses = SnapshotService.CloneCourses(currentCourses)
        };

        _undoStack.Push(item);
        if (_undoStack.Count > MaxHistoryCount)
        {
            var list = _undoStack.Reverse().Skip(1).ToList();
            _undoStack.Clear();
            foreach (var el in list) _undoStack.Push(el);
        }

        _redoStack.Clear();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public ScheduleHistoryItem? Undo(IEnumerable<ScheduleCell> currentSolution, IEnumerable<CourseSession> currentCourses)
    {
        if (!CanUndo) return null;

        var targetItem = _undoStack.Pop();

        _redoStack.Push(new ScheduleHistoryItem
        {
            Description = targetItem.Description,
            Timestamp = DateTime.Now,
            Solution = SnapshotService.CloneSolution(currentSolution),
            Courses = SnapshotService.CloneCourses(currentCourses)
        });

        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return targetItem;
    }

    public ScheduleHistoryItem? Redo(IEnumerable<ScheduleCell> currentSolution, IEnumerable<CourseSession> currentCourses)
    {
        if (!CanRedo) return null;

        var targetItem = _redoStack.Pop();

        _undoStack.Push(new ScheduleHistoryItem
        {
            Description = targetItem.Description,
            Timestamp = DateTime.Now,
            Solution = SnapshotService.CloneSolution(currentSolution),
            Courses = SnapshotService.CloneCourses(currentCourses)
        });

        HistoryChanged?.Invoke(this, EventArgs.Empty);
        return targetItem;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
}
