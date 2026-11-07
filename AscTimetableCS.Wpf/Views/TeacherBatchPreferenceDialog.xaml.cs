using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class TeacherBatchPreferenceDialog : Window
{
    private readonly TimetableData _data;
    private readonly List<TeacherBatchItem> _allItems = [];
    private readonly ObservableCollection<TeacherBatchItem> _displayedItems = [];

    public List<string> FlexibleOptions { get; } = ["Yok", "Mümkün Olan 1 Gün", "Mümkün Olan 2 Gün", "Mümkün Olan 3 Gün"];
    public List<int> MaxDaysOptions { get; } = [1, 2, 3, 4, 5];

    public TeacherBatchPreferenceDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        DataContext = this;

        LoadItems();
        DgTeacherMatrix.ItemsSource = _displayedItems;
        UpdateStats();
    }

    private void LoadItems()
    {
        _allItems.Clear();
        _displayedItems.Clear();

        foreach (var t in _data.Teachers)
        {
            int hours = _data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
            var item = new TeacherBatchItem(t, hours);
            _allItems.Add(item);
            _displayedItems.Add(item);
        }
    }

    private void UpdateStats()
    {
        int total = _data.Teachers.Count;
        int withFreeDay = _data.Teachers.Count(t => t.PreferredFreeDay >= 0 || t.FlexibleFreeDaysCount > 0);
        int fullDayCount = _data.Teachers.Count(t => t.KeepAtSchoolFullDay);

        TxtStatsInfo.Text = $"📊 Toplam: {total} Öğretmen | {withFreeDay} Öğretmenin Boş Günü Tanımlı | {fullDayCount} Öğretmen Tüm Güne Yayılı";
    }

    private void DayBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is TeacherBatchItem item && btn.Tag != null)
        {
            if (int.TryParse(btn.Tag.ToString(), out int dayIndex))
            {
                if (item.Teacher.PreferredFreeDay == dayIndex)
                {
                    // Zaten seçiliyse kaldır
                    item.Teacher.PreferredFreeDay = -1;
                }
                else
                {
                    // Yeni boş gün olarak ata
                    item.Teacher.PreferredFreeDay = dayIndex;
                    item.Teacher.FlexibleFreeDaysCount = 0;
                }

                item.NotifyChanges();
                UpdateStats();
            }
        }
    }

    private void CmbFlexible_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox cb && cb.DataContext is TeacherBatchItem item)
        {
            item.NotifyChanges();
            UpdateStats();
        }
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        string query = TxtSearch.Text?.Trim().ToLowerInvariant() ?? string.Empty;

        _displayedItems.Clear();
        foreach (var item in _allItems)
        {
            bool match = string.IsNullOrEmpty(query) ||
                         item.Teacher.Name.ToLowerInvariant().Contains(query) ||
                         item.Teacher.Branch.ToLowerInvariant().Contains(query);

            if (match)
            {
                _displayedItems.Add(item);
            }
        }
    }

    private void BtnResetAllFreeDays_Click(object sender, RoutedEventArgs e)
    {
        if (ModernMessageBox.AskYesNo(
            "Tüm öğretmenlerin tanımlı boş gün tercihlerini sıfırlamak istediğinize emin misiniz?",
            "Boş Günleri Sıfırla",
            this))
        {
            foreach (var item in _allItems)
            {
                item.Teacher.PreferredFreeDay = -1;
                item.Teacher.FlexibleFreeDaysCount = 0;
                item.NotifyChanges();
            }
            UpdateStats();
        }
    }

    private void BtnSuggestFreeDays_Click(object sender, RoutedEventArgs e)
    {
        int nDays = _data.Constraints.DaysPerWeek > 0 ? _data.Constraints.DaysPerWeek : 5;
        int nHours = _data.Constraints.HoursPerDay > 0 ? _data.Constraints.HoursPerDay : 7;
        int maxCapacityFor1FreeDay = (nDays - 1) * nHours;

        int applied = 0;
        foreach (var item in _allItems)
        {
            // Haftalık ders saati fiziksel olarak 1 gün boş kalmaya yeten ve henüz boş günü olmayanlara "Mümkün Olan 1 Gün" öner
            if (item.TotalHours <= maxCapacityFor1FreeDay && item.Teacher.PreferredFreeDay == -1 && item.Teacher.FlexibleFreeDaysCount == 0)
            {
                item.Teacher.FlexibleFreeDaysCount = 1;
                item.Teacher.MaxDaysPerWeek = nDays - 1;
                item.NotifyChanges();
                applied++;
            }
        }

        UpdateStats();
        ModernMessageBox.ShowSuccess(
            $"{applied} öğretmen için haftada 'Mümkün Olan 1 Gün' esnek boş gün kuralı otomatik tanımlandı!",
            "Akıllı Boş Gün Önerisi",
            this);
    }

    private void BtnSaveAndClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}

public class TeacherBatchItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public Teacher Teacher { get; }
    public int TotalHours { get; }
    public string TotalHoursStr => $"{TotalHours} sa";

    public TeacherBatchItem(Teacher teacher, int totalHours)
    {
        Teacher = teacher;
        TotalHours = totalHours;
    }

    public void NotifyChanges()
    {
        OnPropertyChanged(nameof(MondayBtnText));
        OnPropertyChanged(nameof(MondayBtnBg));
        OnPropertyChanged(nameof(MondayBtnFg));
        OnPropertyChanged(nameof(MondayBtnWeight));

        OnPropertyChanged(nameof(TuesdayBtnText));
        OnPropertyChanged(nameof(TuesdayBtnBg));
        OnPropertyChanged(nameof(TuesdayBtnFg));
        OnPropertyChanged(nameof(TuesdayBtnWeight));

        OnPropertyChanged(nameof(WednesdayBtnText));
        OnPropertyChanged(nameof(WednesdayBtnBg));
        OnPropertyChanged(nameof(WednesdayBtnFg));
        OnPropertyChanged(nameof(WednesdayBtnWeight));

        OnPropertyChanged(nameof(ThursdayBtnText));
        OnPropertyChanged(nameof(ThursdayBtnBg));
        OnPropertyChanged(nameof(ThursdayBtnFg));
        OnPropertyChanged(nameof(ThursdayBtnWeight));

        OnPropertyChanged(nameof(FridayBtnText));
        OnPropertyChanged(nameof(FridayBtnBg));
        OnPropertyChanged(nameof(FridayBtnFg));
        OnPropertyChanged(nameof(FridayBtnWeight));

        OnPropertyChanged(nameof(FlexibleChoice));
    }

    public string FlexibleChoice
    {
        get
        {
            if (Teacher.FlexibleFreeDaysCount > 0)
                return $"Mümkün Olan {Teacher.FlexibleFreeDaysCount} Gün";
            return "Yok";
        }
        set
        {
            if (string.IsNullOrEmpty(value) || value == "Yok")
            {
                Teacher.FlexibleFreeDaysCount = 0;
                Teacher.MaxDaysPerWeek = 5;
            }
            else
            {
                var digits = new string(value.Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out int c) && c > 0)
                {
                    int allowedDays = 5 - c;
                    int maxCap = allowedDays * 7;

                    if (TotalHours > maxCap)
                    {
                        ModernMessageBox.ShowWarning(
                            $"{Teacher.Name} öğretmeninin haftalık {TotalHours} saat dersi bulunmaktadır.\n\n" +
                            $"{c} gün boş gün verildiğinde kalan {allowedDays} günde (günde maksimum 7 saatten) en fazla {maxCap} saat ders verilebilir.\n\n" +
                            $"{TotalHours} saat ders {allowedDays} güne sığamayacağı için bu öğretmene {c} gün boş gün verilemez!",
                            "Fiziksel Kapasite Yetersiz");
                        NotifyChanges();
                        return;
                    }

                    Teacher.FlexibleFreeDaysCount = c;
                    Teacher.PreferredFreeDay = -1;
                    Teacher.MaxDaysPerWeek = Math.Max(1, 5 - c);
                }
            }
            NotifyChanges();
        }
    }

    // --- PAZARTESİ ---
    public string MondayBtnText => Teacher.PreferredFreeDay == 0 ? "🏖️ BOŞ" : "Pazartesi";
    public Brush MondayBtnBg => Teacher.PreferredFreeDay == 0 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(241, 245, 249));
    public Brush MondayBtnFg => Teacher.PreferredFreeDay == 0 ? Brushes.White : new SolidColorBrush(Color.FromRgb(51, 65, 85));
    public FontWeight MondayBtnWeight => Teacher.PreferredFreeDay == 0 ? FontWeights.Bold : FontWeights.Normal;

    // --- SALI ---
    public string TuesdayBtnText => Teacher.PreferredFreeDay == 1 ? "🏖️ BOŞ" : "Salı";
    public Brush TuesdayBtnBg => Teacher.PreferredFreeDay == 1 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(241, 245, 249));
    public Brush TuesdayBtnFg => Teacher.PreferredFreeDay == 1 ? Brushes.White : new SolidColorBrush(Color.FromRgb(51, 65, 85));
    public FontWeight TuesdayBtnWeight => Teacher.PreferredFreeDay == 1 ? FontWeights.Bold : FontWeights.Normal;

    // --- ÇARŞAMBA ---
    public string WednesdayBtnText => Teacher.PreferredFreeDay == 2 ? "🏖️ BOŞ" : "Çarşamba";
    public Brush WednesdayBtnBg => Teacher.PreferredFreeDay == 2 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(241, 245, 249));
    public Brush WednesdayBtnFg => Teacher.PreferredFreeDay == 2 ? Brushes.White : new SolidColorBrush(Color.FromRgb(51, 65, 85));
    public FontWeight WednesdayBtnWeight => Teacher.PreferredFreeDay == 2 ? FontWeights.Bold : FontWeights.Normal;

    // --- PERŞEMBE ---
    public string ThursdayBtnText => Teacher.PreferredFreeDay == 3 ? "🏖️ BOŞ" : "Perşembe";
    public Brush ThursdayBtnBg => Teacher.PreferredFreeDay == 3 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(241, 245, 249));
    public Brush ThursdayBtnFg => Teacher.PreferredFreeDay == 3 ? Brushes.White : new SolidColorBrush(Color.FromRgb(51, 65, 85));
    public FontWeight ThursdayBtnWeight => Teacher.PreferredFreeDay == 3 ? FontWeights.Bold : FontWeights.Normal;

    // --- CUMA ---
    public string FridayBtnText => Teacher.PreferredFreeDay == 4 ? "🏖️ BOŞ" : "Cuma";
    public Brush FridayBtnBg => Teacher.PreferredFreeDay == 4 ? new SolidColorBrush(Color.FromRgb(16, 185, 129)) : new SolidColorBrush(Color.FromRgb(241, 245, 249));
    public Brush FridayBtnFg => Teacher.PreferredFreeDay == 4 ? Brushes.White : new SolidColorBrush(Color.FromRgb(51, 65, 85));
    public FontWeight FridayBtnWeight => Teacher.PreferredFreeDay == 4 ? FontWeights.Bold : FontWeights.Normal;
}
