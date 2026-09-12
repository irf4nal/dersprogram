using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class LessonHoursDialog : Window
{
    private readonly TimetableData _data;
    private readonly ObservableCollection<LessonTimeSlotItem> _slots = new();

    public LessonHoursDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;

        LoadData();
    }

    private void LoadData()
    {
        var bell = _data.BellSchedule ?? new BellScheduleSetting();

        TxtStartTime.Text = string.IsNullOrWhiteSpace(bell.StartTime) ? "08:30" : bell.StartTime;
        TxtLessonDuration.Text = bell.LessonDurationMinutes > 0 ? bell.LessonDurationMinutes.ToString() : "40";
        TxtRecessDuration.Text = bell.RecessDurationMinutes > 0 ? bell.RecessDurationMinutes.ToString() : "10";
        ChkHasLunchBreak.IsChecked = bell.HasLunchBreak;
        TxtLunchAfterLesson.Text = bell.LunchBreakAfterLesson > 0 ? bell.LunchBreakAfterLesson.ToString() : "4";
        TxtLunchDuration.Text = bell.LunchBreakDurationMinutes > 0 ? bell.LunchBreakDurationMinutes.ToString() : "45";

        int maxHours = _data.Classes.Count > 0 ? _data.Classes.Max(c => c.MaxHoursPerDay) : (_data.Constraints?.HoursPerDay > 0 ? _data.Constraints.HoursPerDay : 8);
        if (maxHours < 1) maxHours = 8;
        TxtTotalHours.Text = maxHours.ToString();

        _slots.Clear();
        if (bell.CustomSlots != null && bell.CustomSlots.Count > 0)
        {
            foreach (var s in bell.CustomSlots)
            {
                _slots.Add(new LessonTimeSlotItem
                {
                    HourNumber = s.HourNumber,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    Description = s.Description
                });
            }
        }
        else
        {
            // İlk açılışta otomatik hesapla
            CalculateSlots(maxHours);
        }

        DgSlots.ItemsSource = _slots;
    }

    private void ChkHasLunchBreak_Changed(object sender, RoutedEventArgs e)
    {
        if (TxtLunchAfterLesson == null || TxtLunchDuration == null || ChkHasLunchBreak == null) return;
        bool hasLunch = ChkHasLunchBreak.IsChecked == true;
        TxtLunchAfterLesson.IsEnabled = hasLunch;
        TxtLunchDuration.IsEnabled = hasLunch;
    }

    private void BtnCalculateSlots_Click(object sender, RoutedEventArgs e)
    {
        int totalHours = 8;
        if (int.TryParse(TxtTotalHours.Text.Trim(), out int th) && th > 0 && th <= 16)
        {
            totalHours = th;
        }

        CalculateSlots(totalHours);
    }

    private void CalculateSlots(int totalHours)
    {
        string startTime = TxtStartTime.Text.Trim();
        if (string.IsNullOrWhiteSpace(startTime)) startTime = "08:30";

        int lessonDur = int.TryParse(TxtLessonDuration.Text.Trim(), out int ld) && ld > 0 ? ld : 40;
        int recessDur = int.TryParse(TxtRecessDuration.Text.Trim(), out int rd) && rd >= 0 ? rd : 10;
        bool hasLunch = ChkHasLunchBreak.IsChecked == true;
        int lunchAfter = int.TryParse(TxtLunchAfterLesson.Text.Trim(), out int la) && la > 0 ? la : 4;
        int lunchDur = int.TryParse(TxtLunchDuration.Text.Trim(), out int ldur) && ldur > 0 ? ldur : 45;

        var setting = new BellScheduleSetting
        {
            StartTime = startTime,
            LessonDurationMinutes = lessonDur,
            RecessDurationMinutes = recessDur,
            HasLunchBreak = hasLunch,
            LunchBreakAfterLesson = lunchAfter,
            LunchBreakDurationMinutes = lunchDur
        };

        setting.RecalculateDefaultSlots(totalHours);

        _slots.Clear();
        foreach (var slot in setting.CustomSlots)
        {
            _slots.Add(slot);
        }

        DgSlots.Items.Refresh();
    }

    private void BtnAddSlot_Click(object sender, RoutedEventArgs e)
    {
        int nextHour = _slots.Count + 1;
        string start = "08:30";
        string end = "09:10";

        if (_slots.Count > 0)
        {
            var last = _slots.Last();
            if (TimeSpan.TryParse(last.EndTime, out var lastEndTime))
            {
                int recess = int.TryParse(TxtRecessDuration.Text.Trim(), out int rd) ? rd : 10;
                int duration = int.TryParse(TxtLessonDuration.Text.Trim(), out int ld) ? ld : 40;

                var newStart = lastEndTime.Add(TimeSpan.FromMinutes(recess));
                var newEnd = newStart.Add(TimeSpan.FromMinutes(duration));

                start = $"{newStart.Hours:D2}:{newStart.Minutes:D2}";
                end = $"{newEnd.Hours:D2}:{newEnd.Minutes:D2}";
            }
        }

        _slots.Add(new LessonTimeSlotItem
        {
            HourNumber = nextHour,
            StartTime = start,
            EndTime = end,
            Description = "Ek Ders Saati"
        });

        TxtTotalHours.Text = _slots.Count.ToString();
    }

    private void BtnRemoveSlot_Click(object sender, RoutedEventArgs e)
    {
        if (_slots.Count > 0)
        {
            _slots.RemoveAt(_slots.Count - 1);
            TxtTotalHours.Text = _slots.Count.ToString();
        }
    }

    private void BtnResetToDefaults_Click(object sender, RoutedEventArgs e)
    {
        TxtStartTime.Text = "08:30";
        TxtLessonDuration.Text = "40";
        TxtRecessDuration.Text = "10";
        ChkHasLunchBreak.IsChecked = true;
        TxtLunchAfterLesson.Text = "4";
        TxtLunchDuration.Text = "45";
        TxtTotalHours.Text = "8";

        CalculateSlots(8);
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_slots.Count == 0)
        {
            ModernMessageBox.Show("Lütfen en az bir ders saati tanımlayınız.", "Eksik Bilgi", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        int hNum = 1;
        foreach (var slot in _slots)
        {
            slot.HourNumber = hNum++;
            if (string.IsNullOrWhiteSpace(slot.StartTime) || string.IsNullOrWhiteSpace(slot.EndTime))
            {
                ModernMessageBox.Show($"{slot.HourNumber}. dersin saat bilgisi eksik!", "Geçersiz Saat", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        if (_data.BellSchedule == null)
        {
            _data.BellSchedule = new BellScheduleSetting();
        }

        _data.BellSchedule.StartTime = TxtStartTime.Text.Trim();
        _data.BellSchedule.LessonDurationMinutes = int.TryParse(TxtLessonDuration.Text.Trim(), out int ld) ? ld : 40;
        _data.BellSchedule.RecessDurationMinutes = int.TryParse(TxtRecessDuration.Text.Trim(), out int rd) ? rd : 10;
        _data.BellSchedule.HasLunchBreak = ChkHasLunchBreak.IsChecked == true;
        _data.BellSchedule.LunchBreakAfterLesson = int.TryParse(TxtLunchAfterLesson.Text.Trim(), out int la) ? la : 4;
        _data.BellSchedule.LunchBreakDurationMinutes = int.TryParse(TxtLunchDuration.Text.Trim(), out int ldur) ? ldur : 45;

        _data.BellSchedule.CustomSlots = _slots.ToList();

        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
