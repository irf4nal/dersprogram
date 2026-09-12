using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class MatrixAssignDialog : Window
{
    private readonly TimetableData _data;
    private readonly LessonAssignment _assignment;

    public string? ResultTeacherId { get; private set; }
    public string? ResultTeacherName { get; private set; }
    public bool IsUnassigned { get; private set; }

    public class TeacherComboItem
    {
        public Teacher? Teacher { get; set; }
        public string DisplayText { get; set; } = "";
        public bool IsUnassignOption => Teacher == null;

        public override string ToString() => DisplayText;
    }

    public MatrixAssignDialog(TimetableData data, LessonAssignment assignment, string? currentWorkingTeacherId, string? currentWorkingTeacherName, string? preselectedTeacherId = null)
    {
        InitializeComponent();
        _data = data;
        _assignment = assignment;

        // Ders Başlık ve Detayları
        TxtLessonHeader.Text = $"{assignment.ClassName} • {assignment.SubjectName}";
        string roomText = string.IsNullOrEmpty(assignment.ClassroomName) ? "Normal Sınıf Dersliği" : assignment.ClassroomName;
        TxtLessonDetail.Text = $"Haftalık {assignment.TotalHours} Saat ({assignment.BlockDistribution} Blok) • {roomText}";

        try
        {
            if (!string.IsNullOrEmpty(assignment.SubjectColor))
            {
                BorderSubjectColor.Background = (Brush)new BrushConverter().ConvertFromString(assignment.SubjectColor)!;
            }
        }
        catch
        {
            BorderSubjectColor.Background = new SolidColorBrush(Color.FromRgb(37, 99, 235));
        }

        // Mevcut Durum Rozeti
        bool hasCurrentTeacher = !string.IsNullOrWhiteSpace(currentWorkingTeacherId);
        if (hasCurrentTeacher)
        {
            TxtCurrentTeacher.Text = $"👨‍🏫 {currentWorkingTeacherName}";
            TxtCurrentTeacher.Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61));
            BadgeCurrentStatus.Background = new SolidColorBrush(Color.FromRgb(220, 252, 231));
            BtnQuickUnassign.Visibility = Visibility.Visible;
        }
        else
        {
            TxtCurrentTeacher.Text = "⚠️ Henüz Atanmadı (Havuzda)";
            TxtCurrentTeacher.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
            BadgeCurrentStatus.Background = new SolidColorBrush(Color.FromRgb(254, 243, 199));
            BtnQuickUnassign.Visibility = Visibility.Collapsed;
        }

        // Öğretmen Listesini Doldur
        PopulateTeacherDropdown(currentWorkingTeacherId, preselectedTeacherId);
    }

    private void PopulateTeacherDropdown(string? currentTeacherId, string? preselectedTeacherId)
    {
        CmbTeachers.Items.Clear();

        // 1. Seçenek: Öğretmensiz bırak / boşa çıkar
        CmbTeachers.Items.Add(new TeacherComboItem
        {
            Teacher = null,
            DisplayText = "— ❌ Öğretmensiz Bırak (Dersi Boşa Çıkar / Havuz) —"
        });

        string subjName = _assignment.SubjectName.Trim().ToLowerInvariant();
        TeacherComboItem? itemToSelect = null;

        var teachers = _data.Teachers.OrderBy(t => t.Name).ToList();
        foreach (var t in teachers)
        {
            int hours = _data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours);
            string branch = string.IsNullOrWhiteSpace(t.Branch) ? "Genel" : t.Branch.Trim();
            bool isBranchMatch = !string.IsNullOrWhiteSpace(t.Branch) && (subjName.Contains(branch.ToLowerInvariant()) || branch.ToLowerInvariant().Contains(subjName));

            string prefix = isBranchMatch ? "★ " : "   ";
            string displayText = $"{prefix}{t.Name} ({branch} - {hours}s)";

            var item = new TeacherComboItem
            {
                Teacher = t,
                DisplayText = displayText
            };

            CmbTeachers.Items.Add(item);

            // Seçim önceliği: Preselected (tıklanmadan önce seçilen) > Current > İlk uyan
            if (itemToSelect == null)
            {
                if (!string.IsNullOrEmpty(preselectedTeacherId) && t.Id == preselectedTeacherId)
                {
                    itemToSelect = item;
                }
                else if (!string.IsNullOrEmpty(currentTeacherId) && t.Id == currentTeacherId)
                {
                    itemToSelect = item;
                }
            }
        }

        if (itemToSelect != null)
        {
            CmbTeachers.SelectedItem = itemToSelect;
        }
        else if (CmbTeachers.Items.Count > 1)
        {
            CmbTeachers.SelectedIndex = 1; // İlk öğretmeni seç
        }
        else
        {
            CmbTeachers.SelectedIndex = 0;
        }
    }

    private void BtnConfirm_Click(object sender, RoutedEventArgs e)
    {
        if (CmbTeachers.SelectedItem is TeacherComboItem item)
        {
            if (item.IsUnassignOption || item.Teacher == null)
            {
                ResultTeacherId = "";
                ResultTeacherName = "";
                IsUnassigned = true;
            }
            else
            {
                ResultTeacherId = item.Teacher.Id;
                ResultTeacherName = item.Teacher.Name;
                IsUnassigned = false;
            }

            DialogResult = true;
            Close();
        }
        else
        {
            DialogResult = false;
            Close();
        }
    }

    private void BtnQuickUnassign_Click(object sender, RoutedEventArgs e)
    {
        ResultTeacherId = "";
        ResultTeacherName = "";
        IsUnassigned = true;
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void CmbTeachers_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            BtnConfirm_Click(sender, e);
        }
    }
}
