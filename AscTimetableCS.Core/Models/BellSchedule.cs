using System;
using System.Collections.Generic;

namespace AscTimetableCS.Core.Models;

/// <summary>
/// Okul zil / ders saatleri (Zaman Tablosu) yapılandırması
/// </summary>
public class BellScheduleSetting
{
    public string StartTime { get; set; } = "08:30";
    public int LessonDurationMinutes { get; set; } = 40;
    public int RecessDurationMinutes { get; set; } = 10;
    public bool HasLunchBreak { get; set; } = true;
    public int LunchBreakAfterLesson { get; set; } = 4;
    public int LunchBreakDurationMinutes { get; set; } = 45;

    public List<LessonTimeSlotItem> CustomSlots { get; set; } = new();

    public void RecalculateDefaultSlots(int totalHours = 8)
    {
        CustomSlots.Clear();

        TimeSpan currentStart;
        if (!TimeSpan.TryParse(StartTime, out currentStart))
        {
            currentStart = new TimeSpan(8, 30, 0);
        }

        for (int h = 1; h <= totalHours; h++)
        {
            var end = currentStart.Add(TimeSpan.FromMinutes(LessonDurationMinutes));
            bool isLunchBeforeNext = HasLunchBreak && h == LunchBreakAfterLesson;

            CustomSlots.Add(new LessonTimeSlotItem
            {
                HourNumber = h,
                StartTime = $"{currentStart.Hours:D2}:{currentStart.Minutes:D2}",
                EndTime = $"{end.Hours:D2}:{end.Minutes:D2}",
                Description = isLunchBeforeNext ? "Öğle Arası Öncesi" : (h == 1 ? "İlk Ders" : "Normal Ders")
            });

            if (isLunchBeforeNext)
            {
                currentStart = end.Add(TimeSpan.FromMinutes(LunchBreakDurationMinutes));
            }
            else
            {
                currentStart = end.Add(TimeSpan.FromMinutes(RecessDurationMinutes));
            }
        }
    }
}

public class LessonTimeSlotItem
{
    public int HourNumber { get; set; }
    public string StartTime { get; set; } = "";
    public string EndTime { get; set; } = "";
    public string Description { get; set; } = "";

    public string DisplayRange => !string.IsNullOrWhiteSpace(StartTime) && !string.IsNullOrWhiteSpace(EndTime)
        ? $"{StartTime}-{EndTime}"
        : "";

    public string HeaderText => $"{HourNumber}. Ders";
}
