using System.Windows;
using System.Windows.Controls;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class CoursesDialog : Window
{
    private readonly TimetableData _data;
    private bool _isInitializing = true;
    private CourseSession? _editingSession = null;

    public CoursesDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        
        _data.CourseSettings ??= new CourseSettings();
        _data.Courses ??= [];

        LoadSettings();
        PopulateDropdowns();
        RefreshCourseList();

        _isInitializing = false;
        UpdateSettingsSummary();
    }

    private void LoadSettings()
    {
        ChkCourseEnabled.IsChecked = _data.CourseSettings.Enabled;

        int hours = _data.CourseSettings.HoursPerDay;
        foreach (ComboBoxItem item in CmbHoursPerDay.Items)
        {
            if (item.Tag is string s && int.TryParse(s, out int val) && val == hours)
            {
                CmbHoursPerDay.SelectedItem = item;
                break;
            }
        }

        var days = _data.CourseSettings.ActiveDays ?? [0, 1, 2, 3, 4];
        ChkDay0.IsChecked = days.Contains(0);
        ChkDay1.IsChecked = days.Contains(1);
        ChkDay2.IsChecked = days.Contains(2);
        ChkDay3.IsChecked = days.Contains(3);
        ChkDay4.IsChecked = days.Contains(4);
        ChkDay5.IsChecked = days.Contains(5);
        ChkDay6.IsChecked = days.Contains(6);
    }

    private void PopulateDropdowns()
    {
        // Öğretmenler
        CmbTeacher.ItemsSource = _data.Teachers;
        CmbTeacher.DisplayMemberPath = "Name";
        CmbTeacher.SelectedValuePath = "Id";
        if (_data.Teachers.Count > 0) CmbTeacher.SelectedIndex = 0;

        // Dersler
        CmbSubject.ItemsSource = _data.Subjects;
        CmbSubject.DisplayMemberPath = "Name";
        CmbSubject.SelectedValuePath = "Id";
        if (_data.Subjects.Count > 0) CmbSubject.SelectedIndex = 0;

        // Sınıf veya Kurs Grubu
        var groups = new List<string>();
        foreach (var c in _data.Classes)
        {
            groups.Add(c.Name);
        }
        groups.AddRange(["DYK Kursu - 1", "DYK Kursu - 2", "LGS Hazırlık", "YKS Sayısal", "YKS Eşit Ağırlık", "Hafta Sonu Kursu"]);
        CmbClassOrGroup.ItemsSource = groups;
        if (groups.Count > 0) CmbClassOrGroup.SelectedIndex = 0;

        // Derslikler
        var rooms = new List<string> { "" };
        rooms.AddRange(_data.Classrooms.Select(r => r.Name));
        rooms.AddRange(["Konferans Salonu", "Fen Laboratuvarı", "Bilişim Sınıfı", "Kütüphane"]);
        CmbClassroom.ItemsSource = rooms;
        CmbClassroom.SelectedIndex = 0;

        // Kurs Saatleri
        RebuildCourseHoursCombo();
    }

    private void RebuildCourseHoursCombo()
    {
        CmbCourseHour.Items.Clear();
        int count = _data.CourseSettings.HoursPerDay > 0 ? _data.CourseSettings.HoursPerDay : 2;
        for (int i = 0; i < count; i++)
        {
            CmbCourseHour.Items.Add(new ComboBoxItem
            {
                Content = $"Kurs {i + 1}. Ders",
                Tag = i
            });
        }
        if (CmbCourseHour.Items.Count > 0)
        {
            CmbCourseHour.SelectedIndex = 0;
        }
    }

    private void SettingChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;

        _data.CourseSettings.Enabled = ChkCourseEnabled.IsChecked == true;

        var activeDays = new List<int>();
        if (ChkDay0.IsChecked == true) activeDays.Add(0);
        if (ChkDay1.IsChecked == true) activeDays.Add(1);
        if (ChkDay2.IsChecked == true) activeDays.Add(2);
        if (ChkDay3.IsChecked == true) activeDays.Add(3);
        if (ChkDay4.IsChecked == true) activeDays.Add(4);
        if (ChkDay5.IsChecked == true) activeDays.Add(5);
        if (ChkDay6.IsChecked == true) activeDays.Add(6);

        _data.CourseSettings.ActiveDays = activeDays;
        UpdateSettingsSummary();
    }

    private void CmbHoursPerDay_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;

        if (CmbHoursPerDay.SelectedItem is ComboBoxItem item && item.Tag is string s && int.TryParse(s, out int hours))
        {
            _data.CourseSettings.HoursPerDay = hours;
            RebuildCourseHoursCombo();
            UpdateSettingsSummary();
        }
    }

    private void UpdateSettingsSummary()
    {
        int hours = _data.CourseSettings.HoursPerDay;
        int dayCount = _data.CourseSettings.ActiveDays.Count;
        bool isEnabled = _data.CourseSettings.Enabled;

        if (!isEnabled)
        {
            TxtSettingsSummary.Text = "Kurs modülü devre dışı";
        }
        else
        {
            TxtSettingsSummary.Text = $"Haftada {dayCount} gün, günde {hours} saat ({dayCount * hours} saat/hafta)";
        }
    }

    private void RefreshCourseList()
    {
        var sorted = _data.Courses.OrderBy(c => c.Day).ThenBy(c => c.CourseHourIndex).ToList();
        DgCourses.ItemsSource = null;
        DgCourses.ItemsSource = sorted;
        TxtCourseCountBadge.Text = $"({sorted.Count} Kurs Seansı)";
        TxtStatus.Text = $"Toplam {sorted.Count} adet kurs seansı tanımlandı. Kurslar ders çizelgelerinde ve çıktılarda yer alır.";
    }

    private void PopulateFormForEdit(CourseSession session)
    {
        _editingSession = session;
        TxtFormTitle.Text = "✏️ Kurs Seansını Düzenle";
        BtnAddSession.Content = "💾 Değişiklikleri Güncelle";
        BtnCancelEdit.Visibility = Visibility.Visible;

        // Öğretmen seçimi
        CmbTeacher.SelectedValue = session.TeacherId;
        if (CmbTeacher.SelectedItem == null && !string.IsNullOrEmpty(session.TeacherId))
        {
            CmbTeacher.SelectedItem = _data.Teachers.FirstOrDefault(t => t.Id == session.TeacherId);
        }

        // Ders seçimi
        CmbSubject.SelectedValue = session.SubjectId;
        if (CmbSubject.SelectedItem == null && !string.IsNullOrEmpty(session.SubjectId))
        {
            CmbSubject.SelectedItem = _data.Subjects.FirstOrDefault(s => s.Id == session.SubjectId);
        }

        // Sınıf veya Kurs Grubu
        CmbClassOrGroup.Text = session.ClassOrGroupName;

        // Gün seçimi
        foreach (ComboBoxItem item in CmbDay.Items)
        {
            if (item.Tag is string s && int.TryParse(s, out int d) && d == session.Day)
            {
                CmbDay.SelectedItem = item;
                break;
            }
        }

        // Kurs saati seçimi
        foreach (ComboBoxItem item in CmbCourseHour.Items)
        {
            if (item.Tag is int h && h == session.CourseHourIndex)
            {
                CmbCourseHour.SelectedItem = item;
                break;
            }
        }

        // Derslik
        CmbClassroom.Text = session.ClassroomName ?? string.Empty;
    }

    private void ResetFormToNew()
    {
        _editingSession = null;
        TxtFormTitle.Text = "➕ Yeni Kurs Seansı Ekle";
        BtnAddSession.Content = "➕ Kurs Seansını Kaydet";
        BtnCancelEdit.Visibility = Visibility.Collapsed;
        CmbClassOrGroup.Text = string.Empty;
        if (CmbClassOrGroup.Items.Count > 0) CmbClassOrGroup.SelectedIndex = 0;
        CmbClassroom.Text = string.Empty;
    }

    private void BtnEditCourse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            var session = _data.Courses.FirstOrDefault(c => c.Id == id);
            if (session != null)
            {
                PopulateFormForEdit(session);
            }
        }
    }

    private void DgCourses_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DgCourses.SelectedItem is CourseSession session)
        {
            PopulateFormForEdit(session);
        }
    }

    private void BtnCancelEdit_Click(object sender, RoutedEventArgs e)
    {
        ResetFormToNew();
    }

    private void BtnAddSession_Click(object sender, RoutedEventArgs e)
    {
        if (CmbTeacher.SelectedItem is not Teacher teacher)
        {
            ModernMessageBox.ShowWarning("Lütfen kursu verecek bir öğretmen seçiniz.", "Eksik Bilgi", this);
            return;
        }

        if (CmbSubject.SelectedItem is not Subject subject)
        {
            ModernMessageBox.ShowWarning("Lütfen bir ders seçiniz.", "Eksik Bilgi", this);
            return;
        }

        string classOrGroup = CmbClassOrGroup.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(classOrGroup))
        {
            ModernMessageBox.ShowWarning("Lütfen bir sınıf veya kurs grubu adı belirtiniz.", "Eksik Bilgi", this);
            return;
        }

        int day = 0;
        if (CmbDay.SelectedItem is ComboBoxItem dayItem && dayItem.Tag is string dStr && int.TryParse(dStr, out int dVal))
        {
            day = dVal;
        }

        int hourIndex = 0;
        if (CmbCourseHour.SelectedItem is ComboBoxItem hourItem && hourItem.Tag is int hVal)
        {
            hourIndex = hVal;
        }

        // Çakışma kontrolü: Aynı gün ve saatte öğretmenin başka kursu var mı? (düzenlenen seans hariç)
        bool hasClash = _data.Courses.Any(c => c.TeacherId == teacher.Id && c.Day == day && c.CourseHourIndex == hourIndex && (_editingSession == null || c.Id != _editingSession.Id));
        if (hasClash)
        {
            ModernMessageBox.ShowWarning($"{teacher.Name} adlı öğretmenin {TimeSlot.DayNames[day]} günü Kurs {hourIndex + 1}. Ders saatinde zaten bir kurs seansı var!\n\nLütfen farklı bir gün veya saat seçiniz.", "Çakışma Uyarısı", this);
            return;
        }

        // Aynı gün ve saatte aynı grup için başka kurs var mı? (düzenlenen seans hariç)
        bool classClash = _data.Courses.Any(c => string.Equals(c.ClassOrGroupName, classOrGroup, StringComparison.OrdinalIgnoreCase) && c.Day == day && c.CourseHourIndex == hourIndex && (_editingSession == null || c.Id != _editingSession.Id));
        if (classClash)
        {
            if (!ModernMessageBox.AskYesNo($"'{classOrGroup}' grubu için {TimeSlot.DayNames[day]} günü Kurs {hourIndex + 1}. Ders saatinde başka bir kurs tanımlı görünüyor.\nYine de kaydetmek istiyor musunuz?", "Grup Çakışması", this))
            {
                return;
            }
        }

        string classroom = CmbClassroom.Text?.Trim() ?? string.Empty;

        if (_editingSession != null)
        {
            _editingSession.TeacherId = teacher.Id;
            _editingSession.TeacherName = teacher.Name;
            _editingSession.SubjectId = subject.Id;
            _editingSession.SubjectName = subject.Name;
            _editingSession.SubjectColor = subject.ColorHex;
            _editingSession.ClassOrGroupName = classOrGroup;
            _editingSession.Day = day;
            _editingSession.CourseHourIndex = hourIndex;
            _editingSession.ClassroomName = classroom;

            ResetFormToNew();
        }
        else
        {
            var session = new CourseSession
            {
                TeacherId = teacher.Id,
                TeacherName = teacher.Name,
                SubjectId = subject.Id,
                SubjectName = subject.Name,
                SubjectColor = subject.ColorHex,
                ClassOrGroupName = classOrGroup,
                Day = day,
                CourseHourIndex = hourIndex,
                ClassroomName = classroom
            };
            _data.Courses.Add(session);
            ResetFormToNew();
        }

        RefreshCourseList();
    }

    private void BtnDeleteCourse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            var found = _data.Courses.FirstOrDefault(c => c.Id == id);
            if (found != null)
            {
                if (_editingSession != null && _editingSession.Id == id)
                {
                    ResetFormToNew();
                }
                _data.Courses.Remove(found);
                RefreshCourseList();
            }
        }
    }

    private void BtnClearAllCourses_Click(object sender, RoutedEventArgs e)
    {
        if (_data.Courses.Count == 0) return;

        if (ModernMessageBox.AskYesNo("Tanımlanmış tüm kurs seansları silinecektir. Emin misiniz?", "Tüm Kursları Temizle", this))
        {
            ResetFormToNew();
            _data.Courses.Clear();
            RefreshCourseList();
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
