using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class ClassCurriculumDialog : Window
{
    private readonly TimetableData _data;
    private SchoolClass? _selectedClass = null;
    private LessonAssignment? _editingAssignment = null;
    private bool _hasChanges = false;
    private List<ClassItemViewModel> _allClassItems = [];

    public bool HasChanges => _hasChanges;

    public class ClassItemViewModel
    {
        public SchoolClass SchoolClass { get; set; } = null!;
        public string Name => SchoolClass.Name;
        public int GradeLevel => SchoolClass.GradeLevel;
        public string GradeSummary => $"{GradeLevel}. Kademe";
        public int TotalHours { get; set; }
        public int TargetHours => SchoolClass.WeeklyTargetHours;
        public int AssignedHours { get; set; }
        public int UnassignedHours => Math.Max(0, TotalHours - AssignedHours);
        public string HoursBadgeText => $"{TotalHours}/{TargetHours}s";
        public string BadgeBackground => TotalHours == TargetHours ? "#DCFCE7" : (TotalHours > TargetHours ? "#FEE2E2" : (TotalHours == 0 ? "#F1F5F9" : "#FEF3C7"));
        public string BadgeForeground => TotalHours == TargetHours ? "#15803D" : (TotalHours > TargetHours ? "#B91C1C" : (TotalHours == 0 ? "#64748B" : "#B45309"));
        public string TeacherStatusSummary => UnassignedHours == 0 && TotalHours > 0 ? "Öğretmenler: Tam ✅" : (TotalHours == 0 ? "Ders Tanımlanmadı" : $"{UnassignedHours}s Öğretmensiz ⚠️");
        public string TeacherStatusColor => UnassignedHours == 0 && TotalHours > 0 ? "#16A34A" : (TotalHours == 0 ? "#94A3B8" : "#D97706");
    }

    public class ClassLessonViewModel
    {
        public LessonAssignment Assignment { get; set; } = null!;
        public string SubjectName => Assignment.SubjectName;
        public string SubjectColor => Assignment.SubjectColor;
        public int TotalHours => Assignment.TotalHours;
        public string BlockDistribution => Assignment.BlockDistribution;
        public string ClassroomName => string.IsNullOrEmpty(Assignment.ClassroomName) ? "— Normal —" : Assignment.ClassroomName;
        public bool HasTeacher => Assignment.HasTeacher;
        public string TeacherDisplayName => Assignment.HasTeacher ? $"👨‍🏫 {Assignment.TeacherName}" : "⚠️ Henüz Atanmadı (Havuzda)";
    }

    public ClassCurriculumDialog(TimetableData data, string? initialClassId = null)
    {
        InitializeComponent();
        _data = data;

        PopulateDropdowns();
        RefreshClassList(initialClassId);
    }

    private void PopulateDropdowns()
    {
        // Kademe Filtresi
        CmbFilterGrade.Items.Clear();
        CmbFilterGrade.Items.Add("Tüm Kademeler");
        var grades = _data.Classes.Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToList();
        foreach (var g in grades)
        {
            CmbFilterGrade.Items.Add($"{g}. Kademeler");
        }
        CmbFilterGrade.SelectedIndex = 0;

        // Dersler
        CmbSubjects.ItemsSource = _data.Subjects;
        if (_data.Subjects.Count > 0) CmbSubjects.SelectedIndex = 0;

        // Özel Derslikler
        CmbClassrooms.Items.Clear();
        CmbClassrooms.Items.Add("— Normal Sınıf Dersliği —");
        foreach (var room in _data.Classrooms)
        {
            CmbClassrooms.Items.Add(room.Name);
        }
        CmbClassrooms.SelectedIndex = 0;
    }

    private void RefreshClassList(string? selectClassId = null)
    {
        _allClassItems.Clear();
        foreach (var c in _data.Classes.OrderBy(c => c.GradeLevel).ThenBy(c => c.Name))
        {
            var classAsgns = _data.Assignments.Where(a => a.ClassId == c.Id).ToList();
            int totalHours = classAsgns.Sum(a => a.TotalHours);
            int assignedHours = classAsgns.Where(a => a.HasTeacher).Sum(a => a.TotalHours);

            _allClassItems.Add(new ClassItemViewModel
            {
                SchoolClass = c,
                TotalHours = totalHours,
                AssignedHours = assignedHours
            });
        }

        ApplyClassFilter(selectClassId);
        UpdateSchoolSummary();
    }

    private void ApplyClassFilter(string? selectClassId = null)
    {
        string search = TxtSearchClass.Text.Trim().ToLowerInvariant();
        int selectedGradeIndex = CmbFilterGrade.SelectedIndex;

        var filtered = _allClassItems.AsEnumerable();

        if (!string.IsNullOrEmpty(search))
        {
            filtered = filtered.Where(i => i.Name.ToLowerInvariant().Contains(search));
        }

        if (selectedGradeIndex > 0 && selectedGradeIndex <= CmbFilterGrade.Items.Count)
        {
            string gradeStr = CmbFilterGrade.SelectedItem?.ToString() ?? "";
            if (int.TryParse(gradeStr.Split('.')[0], out int gradeVal))
            {
                filtered = filtered.Where(i => i.GradeLevel == gradeVal);
            }
        }

        var list = filtered.ToList();
        LstClasses.ItemsSource = list;

        if (!string.IsNullOrEmpty(selectClassId))
        {
            var matched = list.FirstOrDefault(i => i.SchoolClass.Id == selectClassId);
            if (matched != null)
            {
                LstClasses.SelectedItem = matched;
                return;
            }
        }

        if (LstClasses.SelectedItem == null && list.Count > 0)
        {
            LstClasses.SelectedIndex = 0;
        }
        else if (list.Count == 0)
        {
            _selectedClass = null;
            RefreshSelectedClassView();
        }
    }

    private void LstClasses_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstClasses.SelectedItem is ClassItemViewModel item)
        {
            _selectedClass = item.SchoolClass;
            SetEditingMode(null);
            RefreshSelectedClassView();
        }
    }

    private void RefreshSelectedClassView()
    {
        if (_selectedClass == null)
        {
            TxtSelectedClassTitle.Text = "Sınıf Seçilmedi";
            TxtSelectedClassSub.Text = "Lütfen sol panelden bir sınıf seçin.";
            DgClassLessons.ItemsSource = null;
            TxtWeeklyTargetHours.Text = "35";
            TxtClassProgressSummary.Text = "Ders yükü görüntülenemiyor.";
            TxtClassProgressStatus.Text = "";
            PbClassHours.Value = 0;
            return;
        }

        TxtSelectedClassTitle.Text = $"🏫 {_selectedClass.Name} Sınıfı Haftalık Ders Yükü";
        TxtSelectedClassSub.Text = $"{_selectedClass.GradeLevel}. Kademe — Bu sınıfın okuyacağı tüm dersleri ve blok şablonlarını belirleyin.";
        TxtWeeklyTargetHours.Text = _selectedClass.WeeklyTargetHours.ToString();

        var classAssignments = _data.Assignments.Where(a => a.ClassId == _selectedClass.Id).ToList();
        var vms = classAssignments.Select(a => new ClassLessonViewModel { Assignment = a }).ToList();
        DgClassLessons.ItemsSource = vms;

        int totalHours = classAssignments.Sum(a => a.TotalHours);
        int targetHours = _selectedClass.WeeklyTargetHours;
        int assignedHours = classAssignments.Where(a => a.HasTeacher).Sum(a => a.TotalHours);
        int unassignedHours = Math.Max(0, totalHours - assignedHours);

        PbClassHours.Maximum = Math.Max(targetHours, totalHours);
        PbClassHours.Value = totalHours;

        if (totalHours == targetHours)
        {
            TxtClassProgressStatus.Text = "HEDEF SAAT TAMAMLANDI ✅";
            TxtClassProgressStatus.Foreground = System.Windows.Media.Brushes.Green;
            PbClassHours.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
        }
        else if (totalHours < targetHours)
        {
            int diff = targetHours - totalHours;
            TxtClassProgressStatus.Text = $"{diff} SAAT EKSİK ⚠️";
            TxtClassProgressStatus.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(217, 119, 6));
            PbClassHours.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(245, 158, 11));
        }
        else
        {
            int diff = totalHours - targetHours;
            TxtClassProgressStatus.Text = $"{diff} SAAT FAZLA ❌";
            TxtClassProgressStatus.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
            PbClassHours.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));
        }

        TxtClassProgressSummary.Text = $"Toplam Ders: {totalHours} / {targetHours} Saat | Atanan Öğretmen: {assignedHours} Saat | Öğretmensiz: {unassignedHours} Saat";
    }

    private void UpdateSchoolSummary()
    {
        int totalClasses = _data.Classes.Count;
        int totalHours = _data.Assignments.Sum(a => a.TotalHours);
        int unassignedHours = _data.Assignments.Where(a => !a.HasTeacher).Sum(a => a.TotalHours);

        if (unassignedHours == 0 && totalHours > 0)
        {
            TxtTotalSchoolSummary.Text = $"Okul Genelinde: {totalClasses} Sınıf, {totalHours} Saat Ders Tanımlı. Tüm öğretmenler eksiksiz atandı ✅";
        }
        else if (unassignedHours > 0)
        {
            TxtTotalSchoolSummary.Text = $"Okul Genelinde: {totalClasses} Sınıf, {totalHours} Saat Ders Tanımlı. ({unassignedHours} Saat öğretmeni henüz atanmadı ⚠️)";
        }
        else
        {
            TxtTotalSchoolSummary.Text = $"Okul Genelinde: {totalClasses} Sınıf tanımlı. Henüz ders dağıtımı eklenmemiş.";
        }
    }

    private void QuickBlock_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn)
        {
            string content = btn.Content.ToString() ?? "";
            var parts = content.Split(' ');
            if (parts.Length > 0)
            {
                TxtBlockDistribution.Text = parts[0];
                if (parts.Length > 1)
                {
                    string hStr = parts[1].Replace("(", "").Replace("s)", "").Replace("s", "");
                    if (int.TryParse(hStr, out int h))
                    {
                        TxtTotalHours.Text = h.ToString();
                    }
                }
            }
        }
    }

    private void SetEditingMode(LessonAssignment? asgn)
    {
        _editingAssignment = asgn;
        if (asgn == null)
        {
            TxtFormTitle.Text = "➕ Sınıfa Ders Ekle";
            TxtFormTitle.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 99, 235));
            BtnAddLesson.Visibility = Visibility.Visible;
            BtnUpdateLesson.Visibility = Visibility.Collapsed;
            BtnCancelEdit.Visibility = Visibility.Collapsed;
            TxtTotalHours.Text = "4";
            TxtBlockDistribution.Text = "2+2";
            if (_data.Subjects.Count > 0) CmbSubjects.SelectedIndex = 0;
            CmbClassrooms.SelectedIndex = 0;
        }
        else
        {
            TxtFormTitle.Text = $"✏️ Dersi Düzenle: {asgn.SubjectName}";
            TxtFormTitle.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(217, 119, 6));
            BtnAddLesson.Visibility = Visibility.Collapsed;
            BtnUpdateLesson.Visibility = Visibility.Visible;
            BtnCancelEdit.Visibility = Visibility.Visible;

            var subj = _data.Subjects.FirstOrDefault(s => s.Id == asgn.SubjectId || s.Name == asgn.SubjectName);
            if (subj != null) CmbSubjects.SelectedItem = subj;

            TxtTotalHours.Text = asgn.TotalHours.ToString();
            TxtBlockDistribution.Text = asgn.BlockDistribution;

            if (!string.IsNullOrEmpty(asgn.ClassroomName))
            {
                CmbClassrooms.SelectedItem = asgn.ClassroomName;
            }
            else
            {
                CmbClassrooms.SelectedIndex = 0;
            }
        }
    }

    private void BtnAddLesson_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedClass == null)
        {
            ModernMessageBox.ShowWarning("Lütfen önce sol panelden ders eklemek istediğiniz sınıfı seçin.", "Sınıf Seçilmedi", this);
            return;
        }

        if (CmbSubjects.SelectedItem is not Subject subj)
        {
            ModernMessageBox.ShowWarning("Lütfen bir ders seçin.", "Ders Seçilmedi", this);
            return;
        }

        if (!int.TryParse(TxtTotalHours.Text.Trim(), out int hours) || hours <= 0)
        {
            ModernMessageBox.ShowWarning("Lütfen geçerli bir haftalık ders saati girin (örn: 2, 4, 6).", "Geçersiz Saat", this);
            return;
        }

        string block = TxtBlockDistribution.Text.Trim();
        if (string.IsNullOrWhiteSpace(block)) block = hours.ToString();

        // Aynı ders zaten bu sınıfta varsa mükerrerlik uyarısı
        var existing = _data.Assignments.FirstOrDefault(a => a.ClassId == _selectedClass.Id && a.SubjectId == subj.Id);
        if (existing != null)
        {
            var res = MessageBox.Show($"'{_selectedClass.Name}' sınıfında '{subj.Name}' dersi ({existing.TotalHours} saat) zaten tanımlı.\nYine de eklemek istiyor musunuz?", "Mükerrer Ders Uyarısı", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return;
        }

        string selectedRoom = CmbClassrooms.SelectedItem?.ToString() ?? "";
        string? roomName = (selectedRoom.StartsWith("—") || string.IsNullOrEmpty(selectedRoom)) ? null : selectedRoom;
        string? roomId = _data.Classrooms.FirstOrDefault(r => r.Name == roomName)?.Id;

        var asgn = new LessonAssignment
        {
            ClassId = _selectedClass.Id,
            ClassName = _selectedClass.Name,
            SubjectId = subj.Id,
            SubjectName = subj.Name,
            SubjectColor = subj.ColorHex,
            TeacherId = string.Empty,
            TeacherName = string.Empty,
            TotalHours = hours,
            BlockDistribution = block,
            ClassroomId = roomId,
            ClassroomName = roomName
        };

        _data.Assignments.Add(asgn);
        _hasChanges = true;

        SetEditingMode(null);
        RefreshClassList(_selectedClass.Id);
        RefreshSelectedClassView();
    }

    private void BtnUpdateLesson_Click(object sender, RoutedEventArgs e)
    {
        if (_editingAssignment == null || _selectedClass == null) return;

        if (CmbSubjects.SelectedItem is not Subject subj)
        {
            ModernMessageBox.ShowWarning("Lütfen bir ders seçin.", "Ders Seçilmedi", this);
            return;
        }

        if (!int.TryParse(TxtTotalHours.Text.Trim(), out int hours) || hours <= 0)
        {
            ModernMessageBox.ShowWarning("Lütfen geçerli bir haftalık ders saati girin.", "Geçersiz Saat", this);
            return;
        }

        string block = TxtBlockDistribution.Text.Trim();
        if (string.IsNullOrWhiteSpace(block)) block = hours.ToString();

        string selectedRoom = CmbClassrooms.SelectedItem?.ToString() ?? "";
        string? roomName = (selectedRoom.StartsWith("—") || string.IsNullOrEmpty(selectedRoom)) ? null : selectedRoom;
        string? roomId = _data.Classrooms.FirstOrDefault(r => r.Name == roomName)?.Id;

        _editingAssignment.SubjectId = subj.Id;
        _editingAssignment.SubjectName = subj.Name;
        _editingAssignment.SubjectColor = subj.ColorHex;
        _editingAssignment.TotalHours = hours;
        _editingAssignment.BlockDistribution = block;
        _editingAssignment.ClassroomId = roomId;
        _editingAssignment.ClassroomName = roomName;

        // Eğer çözüm tablosunda bu atamaya ait hücreler varsa güncelle
        if (_data.Solution != null)
        {
            var cells = _data.Solution.Where(c => c.AssignmentId == _editingAssignment.Id).ToList();
            if (cells.Count > hours)
            {
                int toRemove = cells.Count - hours;
                for (int i = 0; i < toRemove; i++)
                {
                    _data.Solution.Remove(cells[cells.Count - 1 - i]);
                }
            }
            foreach (var cell in _data.Solution.Where(c => c.AssignmentId == _editingAssignment.Id))
            {
                cell.TeacherId = _editingAssignment.TeacherId;
                cell.TeacherName = _editingAssignment.TeacherName;
                cell.SubjectName = subj.Name;
                cell.SubjectColor = subj.ColorHex;
            }
        }

        _hasChanges = true;
        SetEditingMode(null);
        RefreshClassList(_selectedClass.Id);
        RefreshSelectedClassView();
    }

    private void BtnCancelEdit_Click(object sender, RoutedEventArgs e)
    {
        SetEditingMode(null);
    }

    private void BtnEditLessonRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is ClassLessonViewModel vm)
        {
            SetEditingMode(vm.Assignment);
        }
    }

    private void DgClassLessons_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DgClassLessons.SelectedItem is ClassLessonViewModel vm)
        {
            SetEditingMode(vm.Assignment);
        }
    }

    private void BtnDeleteLessonRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is ClassLessonViewModel vm)
        {
            var res = MessageBox.Show($"'{vm.SubjectName}' ({vm.TotalHours} saat) dersini silmek istediğinize emin misiniz?", "Dersi Sil", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res == MessageBoxResult.Yes)
            {
                _data.Assignments.Remove(vm.Assignment);
                _data.Solution?.RemoveAll(c => c.AssignmentId == vm.Assignment.Id);
                _hasChanges = true;

                if (_editingAssignment == vm.Assignment)
                    SetEditingMode(null);

                RefreshClassList(_selectedClass?.Id);
                RefreshSelectedClassView();
            }
        }
    }

    private void BtnSaveWeeklyTarget_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedClass == null) return;

        if (int.TryParse(TxtWeeklyTargetHours.Text.Trim(), out int target) && target > 0)
        {
            _selectedClass.WeeklyTargetHours = target;
            _hasChanges = true;
            RefreshClassList(_selectedClass.Id);
            RefreshSelectedClassView();
            ModernMessageBox.ShowSuccess($"'{_selectedClass.Name}' sınıfının haftalık hedef ders saati {target} olarak güncellendi.", "Hedef Kaydedildi", this);
        }
        else
        {
            ModernMessageBox.ShowWarning("Lütfen geçerli bir hedef saat girin (örn: 35).", "Geçersiz Saat", this);
        }
    }

    private void BtnCopyCurriculum_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedClass == null)
        {
            ModernMessageBox.ShowWarning("Lütfen önce dersleri kopyalanacak kaynak sınıfı seçin.", "Sınıf Seçilmedi", this);
            return;
        }

        var dlg = new CopyCurriculumDialog(_data, _selectedClass) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.HasChanges)
        {
            _hasChanges = true;
            RefreshClassList(_selectedClass.Id);
            RefreshSelectedClassView();
            ModernMessageBox.ShowSuccess($"'{_selectedClass.Name}' sınıfının dersleri seçilen {dlg.CopiedTargetCount} şubeye başarıyla kopyalandı.", "Kopyalama Tamamlandı", this);
        }
    }

    private void BtnClearClassLessons_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedClass == null) return;

        var classAsgns = _data.Assignments.Where(a => a.ClassId == _selectedClass.Id).ToList();
        if (classAsgns.Count == 0)
        {
            ModernMessageBox.ShowWarning($"'{_selectedClass.Name}' sınıfında tanımlı ders bulunmuyor.", "Ders Yok", this);
            return;
        }

        var res = MessageBox.Show($"'{_selectedClass.Name}' sınıfına ait TÜM dersler ({classAsgns.Count} ders, {classAsgns.Sum(a => a.TotalHours)} saat) silinecektir!\nEmin misiniz?", "Tüm Dersleri Temizle", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (res == MessageBoxResult.Yes)
        {
            _data.Assignments.RemoveAll(a => a.ClassId == _selectedClass.Id);
            _data.Solution?.RemoveAll(c => c.ClassId == _selectedClass.Id);
            _hasChanges = true;
            SetEditingMode(null);
            RefreshClassList(_selectedClass.Id);
            RefreshSelectedClassView();
            ModernMessageBox.ShowSuccess($"'{_selectedClass.Name}' sınıfının tüm dersleri temizlendi.", "Temizlendi", this);
        }
    }

    private void TxtSearchClass_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyClassFilter(_selectedClass?.Id);
    }

    private void CmbFilterGrade_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyClassFilter(_selectedClass?.Id);
    }

    private void BtnGoToAssignments_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AssignmentsDialog(_data, _selectedClass?.Name) { Owner = this.Owner ?? this };
        this.Close();
        dlg.ShowDialog();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = _hasChanges;
        Close();
    }
}
