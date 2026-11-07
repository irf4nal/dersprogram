using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class TeachersDialog : Window
{
    private readonly TimetableData _data;
    private Teacher? _currentTeacher;
    private readonly IReadOnlyList<string> _freeDayOptions = new List<string>
    {
        "Yok",
        "Mümkün Olan 1 Gün",
        "Mümkün Olan 2 Gün",
        "Mümkün Olan 3 Gün",
        "Pazartesi",
        "Salı",
        "Çarşamba",
        "Perşembe",
        "Cuma"
    };

    public TeachersDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        CmbTeacherFreeDay.ItemsSource = _freeDayOptions;
        RefreshTeachersList();
    }

    private void RefreshTeachersList()
    {
        LstTeachers.ItemsSource = null;
        LstTeachers.ItemsSource = _data.Teachers;
        if (_data.Teachers.Count > 0)
        {
            LstTeachers.SelectedIndex = 0;
        }
    }

    private void LstTeachers_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _currentTeacher = LstTeachers.SelectedItem as Teacher;
        if (_currentTeacher != null)
        {
            TxtTeacherName.Text = _currentTeacher.Name;
            TxtTeacherBranch.Text = _currentTeacher.Branch;
            TxtMaxDailyHours.Text = _currentTeacher.MaxHoursPerDay.ToString();
            CmbTeacherFreeDay.SelectedItem = _currentTeacher.PreferredFreeDayName;
            BuildAvailabilityGrid();
        }
    }

    private void LstTeachers_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstTeachers.SelectedItem is not Teacher teacher || _data == null)
            return;

        var dialog = new TeacherScheduleDialog(_data, teacher)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void BtnOpenSchedule_Click(object sender, RoutedEventArgs e)
    {
        if (_currentTeacher == null || _data == null)
        {
            MessageBox.Show("Lütfen önce listeden bir öğretmen seçin.", "Öğretmen Seçilmedi", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new TeacherScheduleDialog(_data, _currentTeacher)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void CmbTeacherFreeDay_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_currentTeacher != null && CmbTeacherFreeDay.SelectedItem is string selected)
        {
            if (_currentTeacher.PreferredFreeDayName != selected)
            {
                if (selected.StartsWith("Mümkün Olan"))
                {
                    var digits = new string(selected.Where(char.IsDigit).ToArray());
                    int flexCount = int.TryParse(digits, out int fc) ? fc : 1;
                    int nDays = _data.Constraints.DaysPerWeek > 0 ? _data.Constraints.DaysPerWeek : 5;
                    int nHours = _data.Constraints.HoursPerDay > 0 ? _data.Constraints.HoursPerDay : 7;
                    int totalHours = _data.Assignments.Where(a => a.TeacherId == _currentTeacher.Id).Sum(a => a.TotalHours);
                    int allowedDays = nDays - flexCount;
                    int maxCap = allowedDays * nHours;

                    if (totalHours > maxCap)
                    {
                        ModernMessageBox.ShowWarning(
                            $"{_currentTeacher.Name} öğretmeninin haftalık {totalHours} saat dersi bulunmaktadır.\n\n" +
                            $"{flexCount} gün boş gün verildiğinde kalan {allowedDays} günde (günde maksimum {nHours} saatten) en fazla {maxCap} saat ders verilebilir.\n\n" +
                            $"{totalHours} saat ders {allowedDays} güne sığmayacağı için bu öğretmene {flexCount} gün boş gün verilemez!",
                            "Fiziksel Kapasite Yetersiz", this);
                        CmbTeacherFreeDay.SelectedItem = _currentTeacher.PreferredFreeDayName;
                        return;
                    }
                }

                _currentTeacher.PreferredFreeDayName = selected;
                LstTeachers.Items.Refresh();
            }
        }
    }

    private void TxtTeacherInfo_Changed(object sender, RoutedEventArgs e)
    {
        if (_currentTeacher == null) return;
        string oldName = _currentTeacher.Name;
        string newName = TxtTeacherName.Text.Trim();
        string newBranch = TxtTeacherBranch.Text.Trim();

        _currentTeacher.Name = newName;
        _currentTeacher.Branch = newBranch;
        if (int.TryParse(TxtMaxDailyHours.Text, out int maxDaily))
            _currentTeacher.MaxHoursPerDay = maxDaily;

        if (!string.IsNullOrEmpty(newName) && !string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.RenameTeacher(_data, _currentTeacher.Id, oldName, newName, newBranch);
        }

        LstTeachers.Items.Refresh();
    }

    private void BuildAvailabilityGrid()
    {
        GridAvailability.Children.Clear();
        GridAvailability.ColumnDefinitions.Clear();
        GridAvailability.RowDefinitions.Clear();

        if (_currentTeacher == null) return;

        // Başlık sütunu (Saatler) + Günler
        GridAvailability.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        for (int d = 0; d < _data.Constraints.DaysPerWeek; d++)
        {
            GridAvailability.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        // Gün Başlıkları Satırı + Ders Saatleri
        GridAvailability.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
        {
            GridAvailability.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        // Gün Başlıkları
        for (int d = 0; d < _data.Constraints.DaysPerWeek; d++)
        {
            var txt = new TextBlock
            {
                Text = TimeSlot.DayNames[d],
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(txt, 0);
            Grid.SetColumn(txt, d + 1);
            GridAvailability.Children.Add(txt);
        }

        // Saatler ve Tıklanabilir Kutucuklar
        for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
        {
            var txtH = new TextBlock
            {
                Text = $"{h + 1}. Ders",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(txtH, h + 1);
            Grid.SetColumn(txtH, 0);
            GridAvailability.Children.Add(txtH);

            for (int d = 0; d < _data.Constraints.DaysPerWeek; d++)
            {
                int day = d;
                int hour = h;
                bool isUnavailable = _currentTeacher.UnavailableSlots.Any(s => s.Day == day && s.Hour == hour);

                var btn = new Button
                {
                    Margin = new Thickness(2),
                    BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    FontSize = 11,
                    FontWeight = FontWeights.Bold
                };

                UpdateSlotButton(btn, isUnavailable);

                btn.Click += (s, ev) =>
                {
                    var existing = _currentTeacher.UnavailableSlots.FirstOrDefault(slot => slot.Day == day && slot.Hour == hour);
                    if (existing != null)
                    {
                        _currentTeacher.UnavailableSlots.Remove(existing);
                        UpdateSlotButton(btn, false);
                    }
                    else
                    {
                        _currentTeacher.UnavailableSlots.Add(new TimeSlot(day, hour));
                        UpdateSlotButton(btn, true);
                    }
                };

                Grid.SetRow(btn, h + 1);
                Grid.SetColumn(btn, d + 1);
                GridAvailability.Children.Add(btn);
            }
        }
    }

    private static void UpdateSlotButton(Button btn, bool isUnavailable)
    {
        if (isUnavailable)
        {
            btn.Background = new SolidColorBrush(Color.FromRgb(254, 226, 226));
            btn.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            btn.Content = "❌ Kapalı";
        }
        else
        {
            btn.Background = new SolidColorBrush(Color.FromRgb(220, 252, 231));
            btn.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
            btn.Content = "✓ Müsait";
        }
    }

    private void BtnAddTeacher_Click(object sender, RoutedEventArgs e)
    {
        var newT = new Teacher
        {
            Name = "Yeni Öğretmen",
            Branch = "Genel",
            ColorHex = "#3498db"
        };
        _data.Teachers.Add(newT);
        RefreshTeachersList();
        LstTeachers.SelectedItem = newT;
        TxtTeacherName.Focus();
        TxtTeacherName.SelectAll();
    }

    private void BtnDeleteTeacher_Click(object sender, RoutedEventArgs e)
    {
        if (_currentTeacher != null)
        {
            if (ModernMessageBox.AskYesNo($"'{_currentTeacher.Name}' öğretmeni silinsin mi?\n(Bu öğretmene atanan dersler silinmez, açıkta kalan dersler havuzuna aktarılır)", "Öğretmen Sil", this))
            {
                string deletedId = _currentTeacher.Id;
                _data.Teachers.Remove(_currentTeacher);

                // DERSLER SİLİNMEZ! Yalnızca öğretmeni boşa çıkarılır (havuza döner)
                foreach (var a in _data.Assignments.Where(a => a.TeacherId == deletedId))
                {
                    a.TeacherId = string.Empty;
                    a.TeacherName = string.Empty;
                }

                // Çözüm tablosundaki bu öğretmenin ders hücreleri temizlenir
                if (_data.Solution != null)
                {
                    _data.Solution.RemoveAll(c => c.TeacherId == deletedId);
                }

                if (_data.DutyAssignments != null)
                {
                    _data.DutyAssignments.RemoveAll(d => d.TeacherId == deletedId);
                }

                RefreshTeachersList();
            }
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
