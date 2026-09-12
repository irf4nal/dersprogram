using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class CopyCurriculumDialog : Window
{
    private readonly TimetableData _data;
    private readonly SchoolClass _sourceClass;
    private readonly List<TargetClassItem> _targetItems = [];
    private bool _hasChanges = false;

    public bool HasChanges => _hasChanges;
    public int CopiedTargetCount { get; private set; } = 0;

    public class TargetClassItem
    {
        public SchoolClass SchoolClass { get; set; } = null!;
        public bool IsSelected { get; set; }
        public string Name => SchoolClass.Name;
        public int GradeLevel => SchoolClass.GradeLevel;
        public string GradeSummary => $"{GradeLevel}. Kademe/Sınıf";
        public int ExistingLessonCount { get; set; }
        public int ExistingTotalHours { get; set; }
        public string CurrentStatusText => ExistingTotalHours > 0
            ? $"Mevcut: {ExistingTotalHours} saat ({ExistingLessonCount} ders)"
            : "Henüz ders tanımlanmamış";
    }

    public CopyCurriculumDialog(TimetableData data, SchoolClass sourceClass)
    {
        InitializeComponent();
        _data = data;
        _sourceClass = sourceClass;

        LoadData();
    }

    private void LoadData()
    {
        var sourceAssignments = _data.Assignments.Where(a => a.ClassId == _sourceClass.Id).ToList();
        int totalHours = sourceAssignments.Sum(a => a.TotalHours);

        TxtSourceHeader.Text = $"Kaynak Sınıf: {_sourceClass.Name} ({_sourceClass.GradeLevel}. Kademe)";
        TxtSourceDetails.Text = $"Toplam {sourceAssignments.Count} ders, {totalHours} haftalık ders saati ve blok şablonları kopyalanmaya hazır.";

        _targetItems.Clear();
        foreach (var cls in _data.Classes.Where(c => c.Id != _sourceClass.Id).OrderBy(c => c.GradeLevel).ThenBy(c => c.Name))
        {
            var existingAsgns = _data.Assignments.Where(a => a.ClassId == cls.Id).ToList();
            _targetItems.Add(new TargetClassItem
            {
                SchoolClass = cls,
                IsSelected = cls.GradeLevel == _sourceClass.GradeLevel, // Varsayılan olarak aynı kademedekileri seçili getir
                ExistingLessonCount = existingAsgns.Count,
                ExistingTotalHours = existingAsgns.Sum(a => a.TotalHours)
            });
        }

        IcTargetClasses.ItemsSource = _targetItems;
        UpdateSelectionCount();
    }

    private void UpdateSelectionCount()
    {
        int count = _targetItems.Count(i => i.IsSelected);
        TxtSelectedCountInfo.Text = $"{count} şube seçildi";
        BtnStartCopy.IsEnabled = count > 0;
    }

    private void TargetCheckBox_Click(object sender, RoutedEventArgs e)
    {
        UpdateSelectionCount();
    }

    private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _targetItems) item.IsSelected = true;
        IcTargetClasses.Items.Refresh();
        UpdateSelectionCount();
    }

    private void BtnDeselectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _targetItems) item.IsSelected = false;
        IcTargetClasses.Items.Refresh();
        UpdateSelectionCount();
    }

    private void BtnSelectSameGrade_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _targetItems)
        {
            item.IsSelected = item.SchoolClass.GradeLevel == _sourceClass.GradeLevel;
        }
        IcTargetClasses.Items.Refresh();
        UpdateSelectionCount();
    }

    private void BtnStartCopy_Click(object sender, RoutedEventArgs e)
    {
        var selectedTargets = _targetItems.Where(i => i.IsSelected).ToList();
        if (selectedTargets.Count == 0)
        {
            ModernMessageBox.ShowWarning("Lütfen derslerin kopyalanacağı en az bir hedef şube seçin.", "Şube Seçilmedi", this);
            return;
        }

        var sourceAssignments = _data.Assignments.Where(a => a.ClassId == _sourceClass.Id).ToList();
        if (sourceAssignments.Count == 0)
        {
            ModernMessageBox.ShowWarning($"'{_sourceClass.Name}' sınıfında kopyalanacak hiçbir ders bulunmuyor. Önce bu sınıfa ders ekleyin.", "Kopya Kaynağı Boş", this);
            return;
        }

        bool overwrite = RbOverwrite.IsChecked == true;

        foreach (var target in selectedTargets)
        {
            if (overwrite)
            {
                // Hedef sınıfın mevcut atamalarını ve çözüm hücrelerini temizle
                _data.Assignments.RemoveAll(a => a.ClassId == target.SchoolClass.Id);
                _data.Solution?.RemoveAll(c => c.ClassId == target.SchoolClass.Id);
            }

            var existingSubjectIds = _data.Assignments
                .Where(a => a.ClassId == target.SchoolClass.Id)
                .Select(a => a.SubjectId)
                .ToHashSet();

            foreach (var sa in sourceAssignments)
            {
                // Eğer append modundaysa ve hedef sınıfta bu ders zaten tanımlıysa mükerrer ekleme
                if (!overwrite && existingSubjectIds.Contains(sa.SubjectId))
                    continue;

                var newAsgn = new LessonAssignment
                {
                    ClassId = target.SchoolClass.Id,
                    ClassName = target.SchoolClass.Name,
                    SubjectId = sa.SubjectId,
                    SubjectName = sa.SubjectName,
                    SubjectColor = sa.SubjectColor,
                    TotalHours = sa.TotalHours,
                    BlockDistribution = sa.BlockDistribution,
                    ClassroomId = sa.ClassroomId,
                    ClassroomName = sa.ClassroomName,
                    GroupName = sa.GroupName,
                    TeacherId = string.Empty,
                    TeacherName = string.Empty
                };

                _data.Assignments.Add(newAsgn);
            }
        }

        _hasChanges = true;
        CopiedTargetCount = selectedTargets.Count;
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
