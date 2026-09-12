using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class AssignmentsDialog : Window
{
    private readonly TimetableData _data;
    private Teacher? _selectedTeacher = null;
    private bool _hasChanges = false;
    private List<TeacherItemViewModel> _allTeacherItems = [];

    // Matris Güvenlik, Staging ve Undo Yığını
    private readonly Dictionary<string, (string? TeacherId, string? TeacherName)> _stagedMatrixChanges = new();
    private class MatrixUndoAction
    {
        public string AssignmentId { get; set; } = "";
        public string? PreviousTeacherId { get; set; }
        public string? PreviousTeacherName { get; set; }
        public string? CurrentTeacherId { get; set; }
        public string? CurrentTeacherName { get; set; }
        public string Description { get; set; } = "";
    }
    private readonly Stack<MatrixUndoAction> _matrixUndoStack = new();
    private int _lastSelectedTabIndex = 0;
    private bool _isSwitchingTabInternally = false;

    public bool HasChanges => _hasChanges;

    public class TeacherItemViewModel
    {
        public Teacher Teacher { get; set; } = null!;
        public string Id => Teacher.Id;
        public string Name => Teacher.Name;
        public string Branch => Teacher.Branch;
        public string BranchDisplay => string.IsNullOrWhiteSpace(Teacher.Branch) ? "Branş Belirtilmemiş" : Teacher.Branch;
        public int TotalHours { get; set; }
        public string TotalHoursText => $"{TotalHours} saat";
        public string HoursBadgeBackground => TotalHours > 0 ? "#EFF6FF" : "#F1F5F9";
        public string HoursBadgeForeground => TotalHours > 0 ? "#1D4ED8" : "#64748B";
    }

    public class LessonAssignmentViewModel
    {
        public LessonAssignment Assignment { get; set; } = null!;
        public string ClassName => Assignment.ClassName;
        public string SubjectName => Assignment.SubjectName;
        public string SubjectColor => Assignment.SubjectColor;
        public int TotalHours => Assignment.TotalHours;
        public string BlockDistribution => Assignment.BlockDistribution;
        public string ClassroomDisplay => string.IsNullOrEmpty(Assignment.ClassroomName) ? "— Normal —" : Assignment.ClassroomName;
        public bool HasTeacher => Assignment.HasTeacher;
        public string TeacherDisplayName => Assignment.HasTeacher ? $"👨‍🏫 {Assignment.TeacherName}" : "⚠️ Henüz Atanmadı (Havuzda)";
        public Visibility UnassignVisibility => Assignment.HasTeacher ? Visibility.Visible : Visibility.Collapsed;
    }

    public AssignmentsDialog(TimetableData data, string? initialClass = null, string? initialTeacher = null)
    {
        InitializeComponent();
        _data = data;

        EnsureDefaultClassrooms();
        PopulateDropdowns(initialClass, initialTeacher);
        RefreshAllViews(initialTeacher);
    }

    private void EnsureDefaultClassrooms()
    {
        if (_data.Classrooms.Count == 0)
        {
            _data.Classrooms.Add(new Classroom { Name = "Fen Laboratuvarı", ShortCode = "LAB", ColorHex = "#0284c7" });
            _data.Classrooms.Add(new Classroom { Name = "Bilişim Sınıfı", ShortCode = "BİL", ColorHex = "#7c3aed" });
            _data.Classrooms.Add(new Classroom { Name = "Spor Salonu", ShortCode = "SPOR", ColorHex = "#16a34a" });
            _data.Classrooms.Add(new Classroom { Name = "Görsel Sanatlar Atölyesi", ShortCode = "GÖR", ColorHex = "#ea580c" });
            _data.Classrooms.Add(new Classroom { Name = "Müzik Odası", ShortCode = "MÜZ", ColorHex = "#db2777" });
        }
    }

    private void PopulateDropdowns(string? initialClass = null, string? initialTeacher = null)
    {
        // Öğretmen Branş Filtresi
        CmbTeacherBranchFilter.Items.Clear();
        CmbTeacherBranchFilter.Items.Add("Tüm Branşlar");
        var branches = _data.Teachers
            .Where(t => !string.IsNullOrWhiteSpace(t.Branch))
            .Select(t => t.Branch.Trim())
            .Distinct()
            .OrderBy(b => b)
            .ToList();
        foreach (var b in branches)
        {
            CmbTeacherBranchFilter.Items.Add(b);
        }
        CmbTeacherBranchFilter.SelectedIndex = 0;

        // Havuz Sınıf Filtresi
        CmbPoolClassFilter.Items.Clear();
        CmbPoolClassFilter.Items.Add("Tüm Sınıflar");
        foreach (var c in _data.Classes.OrderBy(c => c.GradeLevel).ThenBy(c => c.Name))
        {
            CmbPoolClassFilter.Items.Add(c.Name);
        }
        CmbPoolClassFilter.SelectedIndex = 0;

        // Havuz Ders Filtresi
        CmbPoolSubjectFilter.Items.Clear();
        CmbPoolSubjectFilter.Items.Add("Tüm Dersler");
        foreach (var s in _data.Subjects.OrderBy(s => s.Name))
        {
            CmbPoolSubjectFilter.Items.Add(s.Name);
        }
        CmbPoolSubjectFilter.SelectedIndex = 0;

        // Genel Liste Filtreleri
        CmbAllFilterClass.Items.Clear();
        CmbAllFilterClass.Items.Add("Tüm Sınıflar");
        foreach (var c in _data.Classes.OrderBy(c => c.GradeLevel).ThenBy(c => c.Name))
        {
            CmbAllFilterClass.Items.Add(c.Name);
        }
        CmbAllFilterClass.SelectedIndex = 0;

        CmbAllFilterTeacher.Items.Clear();
        CmbAllFilterTeacher.Items.Add("Tüm Öğretmenler");
        foreach (var t in _data.Teachers.OrderBy(t => t.Name))
        {
            CmbAllFilterTeacher.Items.Add(t.Name);
        }
        CmbAllFilterTeacher.SelectedIndex = 0;

        CmbAllFilterStatus.Items.Clear();
        CmbAllFilterStatus.Items.Add("Tüm Atamalar");
        CmbAllFilterStatus.Items.Add("✅ Öğretmeni Atanmışlar");
        CmbAllFilterStatus.Items.Add("⚠️ Öğretmensiz (Havuzdaki) Dersler");
        CmbAllFilterStatus.SelectedIndex = 0;
    }

    private void RefreshAllViews(string? selectTeacherName = null)
    {
        RefreshTeacherList(selectTeacherName);
        RefreshTeacherAssignedLessons();
        RefreshUnassignedPool();
        RefreshAllAssignmentsTab();
        BuildCurriculumMatrix();
        UpdateSchoolSummary();
    }

    private void RefreshTeacherList(string? selectTeacherName = null)
    {
        _allTeacherItems.Clear();
        foreach (var t in _data.Teachers.OrderBy(t => t.Name))
        {
            int hours = _data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
            _allTeacherItems.Add(new TeacherItemViewModel
            {
                Teacher = t,
                TotalHours = hours
            });
        }

        ApplyTeacherFilter(selectTeacherName);
    }

    private void ApplyTeacherFilter(string? selectTeacherName = null)
    {
        string search = TxtSearchTeacher.Text.Trim().ToLowerInvariant();
        string selectedBranch = CmbTeacherBranchFilter.SelectedItem?.ToString() ?? "Tüm Branşlar";

        var filtered = _allTeacherItems.AsEnumerable();

        if (!string.IsNullOrEmpty(search))
        {
            filtered = filtered.Where(i => i.Name.ToLowerInvariant().Contains(search) || i.Branch.ToLowerInvariant().Contains(search));
        }

        if (selectedBranch != "Tüm Branşlar")
        {
            filtered = filtered.Where(i => i.Branch.Trim().Equals(selectedBranch, StringComparison.OrdinalIgnoreCase));
        }

        var list = filtered.ToList();
        LstTeachers.ItemsSource = list;

        if (!string.IsNullOrEmpty(selectTeacherName))
        {
            var matched = list.FirstOrDefault(i => i.Name == selectTeacherName);
            if (matched != null)
            {
                LstTeachers.SelectedItem = matched;
                return;
            }
        }

        if (LstTeachers.SelectedItem == null && list.Count > 0)
        {
            LstTeachers.SelectedIndex = 0;
        }
        else if (list.Count == 0)
        {
            _selectedTeacher = null;
            TxtSelectedTeacherName.Text = "Öğretmen Bulunamadı";
            TxtSelectedTeacherSummary.Text = "Arama kriterlerine uygun öğretmen yok.";
            RefreshTeacherAssignedLessons();
            RefreshUnassignedPool();
        }
    }

    private void LstTeachers_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstTeachers.SelectedItem is TeacherItemViewModel item)
        {
            _selectedTeacher = item.Teacher;
            TxtSelectedTeacherName.Text = $"👨‍🏫 {_selectedTeacher.Name}";
            TxtSelectedTeacherSummary.Text = $"Branş: {item.BranchDisplay} | Toplam Atanan: {item.TotalHours} saat";
            RefreshTeacherAssignedLessons();
            RefreshUnassignedPool();
        }
    }

    private void RefreshTeacherAssignedLessons()
    {
        if (_selectedTeacher == null)
        {
            TxtTeacherLessonsHeader.Text = "👨‍🏫 ÖĞRETMENİN ÜZERİNDEKİ DERSLER (0 Saat)";
            DgTeacherLessons.ItemsSource = null;
            return;
        }

        var assigned = _data.Assignments
            .Where(a => a.TeacherId == _selectedTeacher.Id)
            .OrderBy(a => a.ClassName)
            .ThenBy(a => a.SubjectName)
            .Select(a => new LessonAssignmentViewModel { Assignment = a })
            .ToList();

        int totalHours = assigned.Sum(a => a.TotalHours);
        TxtTeacherLessonsHeader.Text = $"👨‍🏫 {_selectedTeacher.Name} - ÜZERİNDEKİ DERSLER ({assigned.Count} Ders, {totalHours} Saat)";
        DgTeacherLessons.ItemsSource = assigned;
    }

    private void RefreshUnassignedPool()
    {
        var pool = _data.Assignments.Where(a => !a.HasTeacher).AsEnumerable();

        string classFilter = CmbPoolClassFilter?.SelectedItem?.ToString() ?? "Tüm Sınıflar";
        string subjectFilter = CmbPoolSubjectFilter?.SelectedItem?.ToString() ?? "Tüm Dersler";
        bool onlyMatchingBranch = ChkFilterMatchingBranch?.IsChecked == true && _selectedTeacher != null && !string.IsNullOrWhiteSpace(_selectedTeacher.Branch);

        if (classFilter != "Tüm Sınıflar")
        {
            pool = pool.Where(a => a.ClassName == classFilter);
        }

        if (subjectFilter != "Tüm Dersler")
        {
            pool = pool.Where(a => a.SubjectName == subjectFilter);
        }

        if (onlyMatchingBranch && _selectedTeacher != null)
        {
            string branch = _selectedTeacher.Branch.Trim().ToLowerInvariant();
            pool = pool.Where(a => a.SubjectName.ToLowerInvariant().Contains(branch) || branch.Contains(a.SubjectName.ToLowerInvariant()));
        }

        var list = pool.OrderBy(a => a.ClassName).ThenBy(a => a.SubjectName).Select(a => new LessonAssignmentViewModel { Assignment = a }).ToList();
        int totalHours = list.Sum(a => a.TotalHours);

        TxtPoolHeader.Text = $"📥 DAĞITILMAYI BEKLEYEN DERSLER HAVUZU ({list.Count} Ders, {totalHours} Saat Açıkta)";
        DgUnassignedPool.ItemsSource = list;
    }

    private void BtnAssignLessonToTeacher_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTeacher == null)
        {
            ModernMessageBox.ShowWarning("Lütfen önce sol panelden ders atamak istediğiniz öğretmeni seçin.", "Öğretmen Seçilmedi", this);
            return;
        }

        if (sender is Button btn && btn.DataContext is LessonAssignmentViewModel vm)
        {
            var asgn = vm.Assignment;
            asgn.TeacherId = _selectedTeacher.Id;
            asgn.TeacherName = _selectedTeacher.Name;

            // Eğer çözüm tablosunda bu atamaya ait hücreler varsa öğretmeni güncelle
            if (_data.Solution != null)
            {
                foreach (var cell in _data.Solution.Where(c => c.AssignmentId == asgn.Id))
                {
                    cell.TeacherId = _selectedTeacher.Id;
                    cell.TeacherName = _selectedTeacher.Name;
                }
            }

            _hasChanges = true;

            // Görünümleri anında tazele
            RefreshTeacherList(_selectedTeacher.Name);
            RefreshTeacherAssignedLessons();
            RefreshUnassignedPool();
            RefreshAllAssignmentsTab();
            BuildCurriculumMatrix();
            UpdateSchoolSummary();
        }
    }

    private void BtnUnassignLesson_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is LessonAssignmentViewModel vm)
        {
            var asgn = vm.Assignment;
            string teacherName = asgn.TeacherName;

            asgn.TeacherId = "";
            asgn.TeacherName = "";

            if (_data.Solution != null)
            {
                foreach (var cell in _data.Solution.Where(c => c.AssignmentId == asgn.Id))
                {
                    cell.TeacherId = "";
                    cell.TeacherName = "";
                }
            }

            _hasChanges = true;

            RefreshTeacherList(teacherName);
            RefreshTeacherAssignedLessons();
            RefreshUnassignedPool();
            RefreshAllAssignmentsTab();
            BuildCurriculumMatrix();
            UpdateSchoolSummary();
        }
    }

    private void RefreshAllAssignmentsTab()
    {
        string filterClass = CmbAllFilterClass?.SelectedItem?.ToString() ?? "Tüm Sınıflar";
        string filterTeacher = CmbAllFilterTeacher?.SelectedItem?.ToString() ?? "Tüm Öğretmenler";
        int filterStatusIndex = CmbAllFilterStatus?.SelectedIndex ?? 0;

        var query = _data.Assignments.AsEnumerable();

        if (filterClass != "Tüm Sınıflar")
        {
            query = query.Where(a => a.ClassName == filterClass);
        }

        if (filterTeacher != "Tüm Öğretmenler")
        {
            query = query.Where(a => a.TeacherName == filterTeacher);
        }

        if (filterStatusIndex == 1) // Sadece Atanmışlar
        {
            query = query.Where(a => a.HasTeacher);
        }
        else if (filterStatusIndex == 2) // Sadece Öğretmensiz Havuzdakiler
        {
            query = query.Where(a => !a.HasTeacher);
        }

        var list = query
            .OrderBy(a => a.ClassName)
            .ThenBy(a => a.SubjectName)
            .Select(a => new LessonAssignmentViewModel { Assignment = a })
            .ToList();

        DgAllAssignments.ItemsSource = list;
    }

    private void BtnAllUnassign_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.DataContext is LessonAssignmentViewModel vm)
        {
            var asgn = vm.Assignment;
            string prevTeacher = asgn.TeacherName;
            asgn.TeacherId = "";
            asgn.TeacherName = "";

            if (_data.Solution != null)
            {
                foreach (var cell in _data.Solution.Where(c => c.AssignmentId == asgn.Id))
                {
                    cell.TeacherId = "";
                    cell.TeacherName = "";
                }
            }

            _hasChanges = true;
            RefreshAllViews(prevTeacher);
        }
    }

    private void UpdateSchoolSummary()
    {
        int totalHours = _data.Assignments.Sum(a => a.TotalHours);
        int assignedHours = _data.Assignments.Where(a => a.HasTeacher).Sum(a => a.TotalHours);
        int unassignedHours = Math.Max(0, totalHours - assignedHours);
        int totalLessons = _data.Assignments.Count;
        int unassignedLessons = _data.Assignments.Count(a => !a.HasTeacher);

        TxtSummaryInfo.Text = $"Okul Genelinde: Toplam {totalHours} Saat ({totalLessons} Ders) | Atanan: {assignedHours} Saat | Dağıtılacak Açıkta: {unassignedHours} Saat ({unassignedLessons} Ders)";
    }

    private void TxtSearchTeacher_TextChanged(object sender, TextChangedEventArgs e)
    {
        ApplyTeacherFilter(_selectedTeacher?.Name);
    }

    private void CmbTeacherBranchFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ApplyTeacherFilter(_selectedTeacher?.Name);
    }

    private void CmbPoolFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshUnassignedPool();
    }

    private void ChkFilterMatchingBranch_Click(object sender, RoutedEventArgs e)
    {
        RefreshUnassignedPool();
    }

    private void CmbAllFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshAllAssignmentsTab();
    }

    // ==========================================
    // MATRİS STAGING, GERİ AL VE GÜVENLİK YÖNETİMİ
    // ==========================================

    private bool HasUnsavedMatrixChanges() => _stagedMatrixChanges.Count > 0;
    private int UnsavedMatrixChangesCount() => _stagedMatrixChanges.Count;

    private (string? TeacherId, string? TeacherName) GetWorkingTeacherForAssignment(LessonAssignment asgn)
    {
        if (_stagedMatrixChanges.TryGetValue(asgn.Id, out var staged))
        {
            return (staged.TeacherId, staged.TeacherName);
        }
        return (asgn.TeacherId, asgn.TeacherName);
    }

    private bool IsAssignmentModifiedInMatrix(LessonAssignment asgn)
    {
        if (_stagedMatrixChanges.TryGetValue(asgn.Id, out var staged))
        {
            return (staged.TeacherId ?? "") != (asgn.TeacherId ?? "");
        }
        return false;
    }

    private void UpdateMatrixToolbar()
    {
        if (TxtMatrixStatus == null || BtnSaveMatrix == null || BtnUndoMatrix == null || BtnResetMatrix == null) return;

        bool hasUnsaved = HasUnsavedMatrixChanges();
        BtnSaveMatrix.IsEnabled = hasUnsaved;
        BtnResetMatrix.IsEnabled = hasUnsaved;
        BtnUndoMatrix.IsEnabled = _matrixUndoStack.Count > 0;

        if (hasUnsaved)
        {
            int count = UnsavedMatrixChangesCount();
            TxtMatrixStatus.Text = $"⚠️ Matriste {count} adet kaydedilmemiş değişiklik var! Kalıcı yapmak için 'Kaydet' butonuna basın.";
            TxtMatrixStatus.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
        }
        else
        {
            TxtMatrixStatus.Text = "✅ Tüm matris atamaları kayıtlı durumda.";
            TxtMatrixStatus.Foreground = new SolidColorBrush(Color.FromRgb(22, 163, 74));
        }
    }

    private void CommitMatrixChanges()
    {
        if (_stagedMatrixChanges.Count == 0) return;

        foreach (var kvp in _stagedMatrixChanges)
        {
            var asgn = _data.Assignments.FirstOrDefault(a => a.Id == kvp.Key);
            if (asgn != null)
            {
                asgn.TeacherId = kvp.Value.TeacherId ?? "";
                asgn.TeacherName = kvp.Value.TeacherName ?? "";

                if (_data.Solution != null)
                {
                    foreach (var cell in _data.Solution.Where(c => c.AssignmentId == asgn.Id))
                    {
                        cell.TeacherId = asgn.TeacherId;
                        cell.TeacherName = asgn.TeacherName;
                    }
                }
            }
        }

        _stagedMatrixChanges.Clear();
        _matrixUndoStack.Clear();
        _hasChanges = true;

        UpdateMatrixToolbar();
        RefreshAllViews(_selectedTeacher?.Name);
    }

    private void BtnUndoMatrix_Click(object sender, RoutedEventArgs e)
    {
        if (_matrixUndoStack.Count == 0) return;

        var action = _matrixUndoStack.Pop();
        var asgn = _data.Assignments.FirstOrDefault(a => a.Id == action.AssignmentId);
        if (asgn != null)
        {
            string prevId = action.PreviousTeacherId ?? "";
            string origId = asgn.TeacherId ?? "";

            if (prevId == origId)
            {
                _stagedMatrixChanges.Remove(action.AssignmentId);
            }
            else
            {
                _stagedMatrixChanges[action.AssignmentId] = (action.PreviousTeacherId, action.PreviousTeacherName);
            }
        }

        UpdateMatrixToolbar();
        BuildCurriculumMatrix();
    }

    private void BtnResetMatrix_Click(object sender, RoutedEventArgs e)
    {
        if (!HasUnsavedMatrixChanges()) return;

        var res = MessageBox.Show(
            "Henüz kaydedilmemiş tüm matris değişiklikleri iptal edilecek ve orijinal haline döndürülecektir.\n\nEmin misiniz?",
            "Değişiklikleri İptal Et",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (res == MessageBoxResult.Yes)
        {
            _stagedMatrixChanges.Clear();
            _matrixUndoStack.Clear();
            UpdateMatrixToolbar();
            BuildCurriculumMatrix();
        }
    }

    private void BtnSaveMatrix_Click(object sender, RoutedEventArgs e)
    {
        CommitMatrixChanges();
        ModernMessageBox.ShowSuccess("Matris üzerinden yaptığınız tüm ders-öğretmen atamaları başarıyla kaydedildi.", "Kaydedildi", this);
    }

    private void TabMain_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != TabMain) return;
        if (_isSwitchingTabInternally) return;

        // Eğer kullanıcı matris sekmesinden (index 2) başka bir sekmeye geçmeye çalışıyorsa ve kaydedilmemiş değişiklik varsa uyar!
        if (_lastSelectedTabIndex == 2 && TabMain.SelectedIndex != 2 && HasUnsavedMatrixChanges())
        {
            var res = MessageBox.Show(
                $"Matriste henüz kaydetmediğiniz {UnsavedMatrixChangesCount()} adet öğretmen ataması var!\n\nDeğişiklikleri kaydedip diğer sekmeye geçmek istiyor musunuz?\n\n[Evet] = Değişiklikleri Kaydet\n[Hayır] = Değişiklikleri İptal Et\n[İptal] = Matriste Kal",
                "Kaydedilmemiş Değişiklikler",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (res == MessageBoxResult.Yes)
            {
                CommitMatrixChanges();
            }
            else if (res == MessageBoxResult.No)
            {
                _stagedMatrixChanges.Clear();
                _matrixUndoStack.Clear();
                UpdateMatrixToolbar();
                BuildCurriculumMatrix();
            }
            else // Cancel
            {
                _isSwitchingTabInternally = true;
                TabMain.SelectedIndex = 2;
                _isSwitchingTabInternally = false;
                return;
            }
        }

        _lastSelectedTabIndex = TabMain.SelectedIndex;

        if (TabMain.SelectedIndex == 1)
        {
            RefreshAllAssignmentsTab();
        }
        else if (TabMain.SelectedIndex == 2)
        {
            UpdateMatrixToolbar();
            BuildCurriculumMatrix();
        }
    }

    // ==========================================
    // aSc MÜFREDAT VE DAĞITIM MATRİSİ TABLOSUNU OLUŞTUR
    // ==========================================
    private void BuildCurriculumMatrix()
    {
        if (GridCurriculumMatrix == null) return;
        GridCurriculumMatrix.Children.Clear();
        GridCurriculumMatrix.RowDefinitions.Clear();
        GridCurriculumMatrix.ColumnDefinitions.Clear();

        if (_data.Classes.Count == 0 || _data.Subjects.Count == 0) return;

        // Sütunlar: 0: Ders Adı, 1..N: Sınıflar
        GridCurriculumMatrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        foreach (var c in _data.Classes.OrderBy(c => c.GradeLevel).ThenBy(c => c.Name))
        {
            GridCurriculumMatrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(135) });
        }

        // Satırlar: 0: Başlık, 1..M: Dersler, M+1: Toplam Saat
        GridCurriculumMatrix.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) }); // Header
        foreach (var s in _data.Subjects.OrderBy(s => s.Name))
        {
            GridCurriculumMatrix.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        GridCurriculumMatrix.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) }); // Footer Toplam

        // Başlık Hücresi (0, 0)
        var cornerBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = "DERS \\ SINIF",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetRow(cornerBorder, 0);
        Grid.SetColumn(cornerBorder, 0);
        GridCurriculumMatrix.Children.Add(cornerBorder);

        // Sınıf Başlıkları (0, 1..N)
        var orderedClasses = _data.Classes.OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ToList();
        for (int col = 0; col < orderedClasses.Count; col++)
        {
            var cls = orderedClasses[col];
            var colBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = cls.Name,
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(colBorder, 0);
            Grid.SetColumn(colBorder, col + 1);
            GridCurriculumMatrix.Children.Add(colBorder);
        }

        // Satır Başlıkları ve Hücreler
        var orderedSubjects = _data.Subjects.OrderBy(s => s.Name).ToList();
        for (int row = 0; row < orderedSubjects.Count; row++)
        {
            var subj = orderedSubjects[row];

            // Ders Başlığı (Row, 0)
            var rowBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4)
            };
            var rowPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var colorSquare = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(2),
                Background = (Brush)new BrushConverter().ConvertFromString(subj.ColorHex ?? "#2563eb")!,
                Margin = new Thickness(0, 0, 6, 0)
            };
            var txtSubj = new TextBlock
            {
                Text = subj.Name,
                FontWeight = FontWeights.SemiBold,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = subj.Name
            };
            rowPanel.Children.Add(colorSquare);
            rowPanel.Children.Add(txtSubj);
            rowBorder.Child = rowPanel;

            Grid.SetRow(rowBorder, row + 1);
            Grid.SetColumn(rowBorder, 0);
            GridCurriculumMatrix.Children.Add(rowBorder);

            // Hücreler (Row, Col)
            for (int col = 0; col < orderedClasses.Count; col++)
            {
                var cls = orderedClasses[col];
                var asgn = _data.Assignments.FirstOrDefault(a => a.ClassId == cls.Id && a.SubjectId == subj.Id);

                var cellBorder = new Border
                {
                    BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4),
                    Cursor = asgn != null ? Cursors.Hand : Cursors.Arrow
                };

                var cellPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                if (asgn != null)
                {
                    // Çalışma/staged öğretmeni oku
                    var (workingTeacherId, workingTeacherName) = GetWorkingTeacherForAssignment(asgn);
                    bool isModified = IsAssignmentModifiedInMatrix(asgn);
                    bool hasTeacher = !string.IsNullOrWhiteSpace(workingTeacherId);

                    // Hücre arka plan ve çerçeve rengi
                    if (isModified)
                    {
                        cellBorder.Background = new SolidColorBrush(Color.FromRgb(254, 249, 195)); // Soft sarı
                        cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));  // Turuncu/Amber kalın çerçeve
                        cellBorder.BorderThickness = new Thickness(2);
                    }
                    else if (hasTeacher)
                    {
                        cellBorder.Background = new SolidColorBrush(Color.FromRgb(240, 253, 244)); // Yeşil
                    }
                    else
                    {
                        cellBorder.Background = new SolidColorBrush(Color.FromRgb(254, 243, 199)); // Açık turuncu (Atanmadı)
                    }

                    var txtHours = new TextBlock
                    {
                        Text = $"{asgn.TotalHours}s ({asgn.BlockDistribution})",
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = hasTeacher ? new SolidColorBrush(Color.FromRgb(21, 128, 61)) : new SolidColorBrush(Color.FromRgb(180, 83, 9)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    };

                    string teacherText;
                    if (hasTeacher)
                    {
                        teacherText = isModified ? $"★ {workingTeacherName} *" : workingTeacherName!;
                    }
                    else
                    {
                        teacherText = isModified ? "⚠️ Atanmadı *" : "⚠️ Atanmadı";
                    }

                    var txtTeacher = new TextBlock
                    {
                        Text = teacherText,
                        FontSize = 10,
                        FontWeight = isModified ? FontWeights.Bold : FontWeights.Normal,
                        Foreground = isModified ? new SolidColorBrush(Color.FromRgb(180, 83, 9)) : (hasTeacher ? new SolidColorBrush(Color.FromRgb(51, 65, 85)) : new SolidColorBrush(Color.FromRgb(217, 119, 6))),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 125
                    };

                    cellPanel.Children.Add(txtHours);
                    cellPanel.Children.Add(txtTeacher);

                    // İpuçları (ToolTip)
                    if (isModified)
                    {
                        cellBorder.ToolTip = $"⚠️ DEĞİŞTİRİLDİ (Henüz Kaydedilmedi)\nSınıf: {asgn.ClassName} | Ders: {asgn.SubjectName}\nAtanan Öğretmen: {(hasTeacher ? workingTeacherName : "Atanmadı")}\nOrijinal Öğretmen: {(asgn.HasTeacher ? asgn.TeacherName : "Atanmadı")}\n\nÖğretmeni değiştirmek veya boşa çıkarmak için tıklayın.";
                    }
                    else
                    {
                        cellBorder.ToolTip = $"Sınıf: {asgn.ClassName} | Ders: {asgn.SubjectName} ({asgn.TotalHours} Saat)\nÖğretmen: {(hasTeacher ? workingTeacherName : "Atanmadı")}\n\nÖğretmen atamak veya değiştirmek için tıklayın.";
                    }

                    // TIKLAMA: Artık doğrudan ezmez! Güvenli seçim penceresini açar.
                    cellBorder.MouseLeftButtonUp += (s, e) =>
                    {
                        var dlg = new MatrixAssignDialog(_data, asgn, workingTeacherId, workingTeacherName, _selectedTeacher?.Id) { Owner = this };
                        if (dlg.ShowDialog() == true)
                        {
                            string? newTeacherId = dlg.ResultTeacherId;
                            string? newTeacherName = dlg.ResultTeacherName;

                            // Eğer hiçbir şey değişmediyse işlem yapma
                            if ((newTeacherId ?? "") == (workingTeacherId ?? "")) return;

                            // Geri alma yığınına kaydet
                            _matrixUndoStack.Push(new MatrixUndoAction
                            {
                                AssignmentId = asgn.Id,
                                PreviousTeacherId = workingTeacherId,
                                PreviousTeacherName = workingTeacherName,
                                CurrentTeacherId = newTeacherId,
                                CurrentTeacherName = newTeacherName,
                                Description = $"{asgn.ClassName} - {asgn.SubjectName}"
                            });

                            // Orijinal durumla aynı hale döndüyse staged listesinden çıkar
                            if ((newTeacherId ?? "") == (asgn.TeacherId ?? ""))
                            {
                                _stagedMatrixChanges.Remove(asgn.Id);
                            }
                            else
                            {
                                _stagedMatrixChanges[asgn.Id] = (newTeacherId, newTeacherName);
                            }

                            UpdateMatrixToolbar();
                            BuildCurriculumMatrix();
                        }
                    };
                }
                else
                {
                    cellBorder.Background = Brushes.White;
                    var txtEmpty = new TextBlock { Text = "-", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)), HorizontalAlignment = HorizontalAlignment.Center };
                    cellPanel.Children.Add(txtEmpty);
                }

                cellBorder.Child = cellPanel;

                Grid.SetRow(cellBorder, row + 1);
                Grid.SetColumn(cellBorder, col + 1);
                GridCurriculumMatrix.Children.Add(cellBorder);
            }
        }

        // Alt Toplam Satırı (M+1)
        int footerRow = orderedSubjects.Count + 1;
        var footerHeader = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = "TOPLAM SAAT",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetRow(footerHeader, footerRow);
        Grid.SetColumn(footerHeader, 0);
        GridCurriculumMatrix.Children.Add(footerHeader);

        for (int col = 0; col < orderedClasses.Count; col++)
        {
            var cls = orderedClasses[col];
            int totalHours = _data.Assignments.Where(a => a.ClassId == cls.Id).Sum(a => a.TotalHours);
            int target = cls.WeeklyTargetHours;

            var totalBorder = new Border
            {
                Background = totalHours == target ? new SolidColorBrush(Color.FromRgb(220, 252, 231)) : new SolidColorBrush(Color.FromRgb(254, 242, 242)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1)
            };
            var txtTotal = new TextBlock
            {
                Text = totalHours == target ? $"✓ {totalHours}/{target}s" : $"{totalHours}/{target}s",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = totalHours == target ? new SolidColorBrush(Color.FromRgb(22, 101, 52)) : new SolidColorBrush(Color.FromRgb(185, 28, 28)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            totalBorder.Child = txtTotal;

            Grid.SetRow(totalBorder, footerRow);
            Grid.SetColumn(totalBorder, col + 1);
            GridCurriculumMatrix.Children.Add(totalBorder);
        }
    }

    private void BtnOpenCurriculum_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ClassCurriculumDialog(_data) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.HasChanges)
        {
            _hasChanges = true;
            RefreshAllViews(_selectedTeacher?.Name);
        }
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (HasUnsavedMatrixChanges())
        {
            var res = MessageBox.Show(
                $"Matriste henüz kaydetmediğiniz {UnsavedMatrixChangesCount()} adet öğretmen ataması var!\n\nKapatmadan önce bu değişiklikleri kaydetmek istiyor musunuz?\n\n[Evet] = Değişiklikleri Kaydet ve Kapat\n[Hayır] = Değişiklikleri Yok Say ve Kapat\n[İptal] = Kapatmayı İptal Et",
                "Kaydedilmemiş Değişiklikler",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (res == MessageBoxResult.Yes)
            {
                CommitMatrixChanges();
            }
            else if (res == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                return;
            }
            else
            {
                _stagedMatrixChanges.Clear();
                _matrixUndoStack.Clear();
            }
        }

        DialogResult = _hasChanges;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
