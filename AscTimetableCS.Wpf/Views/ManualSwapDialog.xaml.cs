using System.Windows;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class ManualSwapDialog : Window
{
    private readonly TimetableData _data;
    private readonly ScheduleCell _sourceCell;
    private readonly bool _isClassView;
    private bool _isInitialized = false;

    public ManualSwapDialog(TimetableData data, ScheduleCell sourceCell, bool isClassView)
    {
        InitializeComponent();
        _data = data;
        _sourceCell = sourceCell;
        _isClassView = isClassView;

        InitializeUI();
    }

    private void InitializeUI()
    {
        // 1. Kaynak Ders Bilgileri
        TxtSourceLesson.Text = $"{_sourceCell.ClassName} - {_sourceCell.SubjectName} ({_sourceCell.TeacherName})";
        TxtSourceSlot.Text = $"{TimeSlot.DayNames[_sourceCell.Day]} {_sourceCell.Hour + 1}. Saat";

        try
        {
            var color = (Color)ColorConverter.ConvertFromString(_sourceCell.SubjectColor);
            ColorBadge.Background = new SolidColorBrush(color);
        }
        catch { }

        // 2. Günler ve Saatler ComboBox
        CmbTargetDay.Items.Clear();
        for (int d = 0; d < _data.Constraints.DaysPerWeek; d++)
        {
            CmbTargetDay.Items.Add(TimeSlot.DayNames[d]);
        }

        CmbTargetHour.Items.Clear();
        for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
        {
            CmbTargetHour.Items.Add($"{h + 1}. Saat");
        }

        // Başlangıçta aynı gün bir sonraki saat veya Salı seçilsin
        CmbTargetDay.SelectedIndex = _sourceCell.Day;
        CmbTargetHour.SelectedIndex = (_sourceCell.Hour + 1) % _data.Constraints.HoursPerDay;

        _isInitialized = true;
        ValidateTargetSlot();
    }

    private void TargetSlot_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        ValidateTargetSlot();
    }

    private void ValidateTargetSlot()
    {
        int targetDay = CmbTargetDay.SelectedIndex;
        int targetHour = CmbTargetHour.SelectedIndex;

        if (targetDay < 0 || targetHour < 0) return;

        if (targetDay == _sourceCell.Day && targetHour == _sourceCell.Hour)
        {
            SetConflictStatus(true, "Aynı Saat Seçildi", "Lütfen kaynak saatten farklı bir gün veya saat seçin.");
            BtnApply.IsEnabled = false;
            return;
        }

        BtnApply.IsEnabled = true;

        // Hedef saatteki mevcut ders (aynı sınıf veya aynı öğretmen için)
        ScheduleCell? targetCell = null;
        if (_isClassView)
        {
            targetCell = _data.Solution.FirstOrDefault(c => c.ClassId == _sourceCell.ClassId && c.Day == targetDay && c.Hour == targetHour);
        }
        else
        {
            targetCell = _data.Solution.FirstOrDefault(c => c.TeacherId == _sourceCell.TeacherId && c.Day == targetDay && c.Hour == targetHour);
        }

        // Çakışma kontrolleri
        var conflicts = new List<string>();

        // 1. Kaynak öğretmenin hedef saatte başka sınıfta dersi var mı?
        var teacherClashAtTarget = _data.Solution.FirstOrDefault(c => c.TeacherId == _sourceCell.TeacherId && c.Day == targetDay && c.Hour == targetHour && c != targetCell);
        if (teacherClashAtTarget != null)
        {
            conflicts.Add($"Öğretmen {_sourceCell.TeacherName} hedef saatte ({TimeSlot.DayNames[targetDay]} {targetHour + 1}. Saat) {teacherClashAtTarget.ClassName} sınıfında derstedir!");
        }

        // 2. Kaynak öğretmenin hedef saatte kapalı saat veya boş gün durumu var mı?
        var sourceTeacher = _data.Teachers.FirstOrDefault(t => t.Id == _sourceCell.TeacherId);
        if (sourceTeacher != null)
        {
            if (sourceTeacher.PreferredFreeDay == targetDay)
                conflicts.Add($"Öğretmen {sourceTeacher.Name} için {TimeSlot.DayNames[targetDay]} günü BOŞ GÜN olarak tanımlanmıştır.");
            if (sourceTeacher.UnavailableSlots.Any(s => s.Day == targetDay && s.Hour == targetHour))
                conflicts.Add($"Öğretmen {sourceTeacher.Name} hedef saatte ({TimeSlot.DayNames[targetDay]} {targetHour + 1}. Saat) 'Müsait Değil' (kapalı) olarak işaretlenmiştir.");
        }

        // 3. Hedefte başka bir ders varsa (Takas durumu):
        if (targetCell != null)
        {
            // Hedefteki öğretmenin kaynak saatte çakışması var mı?
            var targetTeacherClashAtSource = _data.Solution.FirstOrDefault(c => c.TeacherId == targetCell.TeacherId && c.Day == _sourceCell.Day && c.Hour == _sourceCell.Hour && c != _sourceCell);
            if (targetTeacherClashAtSource != null)
            {
                conflicts.Add($"Takas edilecek öğretmen {targetCell.TeacherName} kaynak saatte ({TimeSlot.DayNames[_sourceCell.Day]} {_sourceCell.Hour + 1}. Saat) {targetTeacherClashAtSource.ClassName} sınıfında derstedir!");
            }
        }

        if (conflicts.Count > 0)
        {
            string details = string.Join("\n• ", conflicts);
            SetConflictStatus(true, "⚠️ ÇAKIŞMA UYARISI!", $"Bu taşıma/takas yapıldığında şu çakışmalar oluşacaktır:\n• {details}");
        }
        else
        {
            if (targetCell == null)
            {
                SetConflictStatus(false, "✅ Çakışma Yok (Boş Saate Taşıma)", $"Hedef saat şu an BOŞTUR. '{_sourceCell.SubjectName}' dersi doğrudan {TimeSlot.DayNames[targetDay]} {targetHour + 1}. saate taşınacaktır.");
            }
            else
            {
                SetConflictStatus(false, "✅ Çakışma Yok (Karşılıklı Takas)", $"Hedef saatte '{targetCell.SubjectName} ({targetCell.TeacherName})' dersi bulunmaktadır. İki ders çakışmasız olarak karşılıklı yer değiştirecektir.");
            }
        }
    }

    private void SetConflictStatus(bool isConflict, string title, string message)
    {
        if (isConflict)
        {
            ConflictPanel.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
            ConflictPanel.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 202, 202));
            TxtTargetStatusTitle.Text = title;
            TxtTargetStatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(153, 27, 27));
            TxtTargetStatusDetails.Text = message;
            TxtTargetStatusDetails.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
        }
        else
        {
            ConflictPanel.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
            ConflictPanel.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
            TxtTargetStatusTitle.Text = title;
            TxtTargetStatusTitle.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
            TxtTargetStatusDetails.Text = message;
            TxtTargetStatusDetails.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
        }
    }

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        int targetDay = CmbTargetDay.SelectedIndex;
        int targetHour = CmbTargetHour.SelectedIndex;

        ScheduleCell? targetCell = null;
        if (_isClassView)
        {
            targetCell = _data.Solution.FirstOrDefault(c => c.ClassId == _sourceCell.ClassId && c.Day == targetDay && c.Hour == targetHour);
        }
        else
        {
            targetCell = _data.Solution.FirstOrDefault(c => c.TeacherId == _sourceCell.TeacherId && c.Day == targetDay && c.Hour == targetHour);
        }

        if (targetCell != null)
        {
            // Takas
            targetCell.Day = _sourceCell.Day;
            targetCell.Hour = _sourceCell.Hour;
        }

        _sourceCell.Day = targetDay;
        _sourceCell.Hour = targetHour;

        DialogResult = true;
        Close();
    }

    private void BtnRemoveLesson_Click(object sender, RoutedEventArgs e)
    {
        if (ModernMessageBox.AskYesNo($"'{_sourceCell.SubjectName}' dersi haftalık çizelgeden kaldırılsın mı?\n(Ders ataması silinmez, atanan dersler çekmecesine geri alınır)", "Dersi Çizelgeden Kaldır", this))
        {
            _data.Solution.Remove(_sourceCell);
            DialogResult = true;
            Close();
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
