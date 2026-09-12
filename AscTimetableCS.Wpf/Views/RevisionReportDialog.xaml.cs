using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Core.Services;

namespace AscTimetableCS.Wpf.Views;

public partial class RevisionReportDialog : Window
{
    private readonly TimetableData _data;
    private TimetableDiffReport? _currentReport;

    public RevisionReportDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        Loaded += RevisionReportDialog_Loaded;
    }

    private void RevisionReportDialog_Loaded(object sender, RoutedEventArgs e)
    {
        PopulateBaselineCombo();
    }

    private void PopulateBaselineCombo()
    {
        CmbBaselineSnapshot.Items.Clear();

        if (_data.Snapshots.Count > 0)
        {
            foreach (var s in _data.Snapshots.OrderByDescending(s => s.CreatedAt))
            {
                CmbBaselineSnapshot.Items.Add(new ComboBoxItem
                {
                    Content = $"📸 {s.Name} ({s.CreatedAt:dd.MM.yyyy HH:mm})",
                    Tag = s
                });
            }
        }
        else
        {
            // Eğer hiç snapshot yoksa otomatik bir başlangıç snapshot'ı oluştur
            var snap = SnapshotService.CreateSnapshot(_data, "Orijinal Dağıtım");
            CmbBaselineSnapshot.Items.Add(new ComboBoxItem
            {
                Content = $"📸 {snap.Name} ({snap.CreatedAt:dd.MM.yyyy HH:mm})",
                Tag = snap
            });
        }

        if (CmbBaselineSnapshot.Items.Count > 0)
        {
            CmbBaselineSnapshot.SelectedIndex = 0;
        }
    }

    private void CmbBaselineSnapshot_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbBaselineSnapshot.SelectedItem is not ComboBoxItem item || item.Tag is not TimetableSnapshot baselineSnap)
        {
            return;
        }

        _currentReport = TimetableDiffService.Compare(
            _data,
            baselineSnap.Solution,
            _data.Solution,
            baselineSnap.Name,
            "Güncel Dağıtım");

        UpdateUI();
    }

    private void UpdateUI()
    {
        if (_currentReport == null) return;

        TxtAffectedTeachers.Text = _currentReport.AffectedTeachersCount.ToString();
        TxtUnchangedTeachers.Text = _currentReport.UnchangedTeachersCount.ToString();
        TxtAffectedClasses.Text = _currentReport.AffectedClassesCount.ToString();
        TxtTotalMovedHours.Text = _currentReport.TotalMovedHours.ToString();

        // 1. Öğretmenler
        var teacherVms = _currentReport.TeacherDiffs
            .Where(t => t.HasChanges)
            .Select(t => new TeacherChangeViewModel(t))
            .ToList();
        LstTeacherChanges.ItemsSource = teacherVms;

        // 2. Sınıflar
        var classVms = _currentReport.ClassDiffs
            .Where(c => c.HasChanges)
            .Select(c => new ClassChangeViewModel(c))
            .ToList();
        LstClassChanges.ItemsSource = classVms;

        // 3. WhatsApp Metni
        string schoolName = string.IsNullOrWhiteSpace(_data.SchoolInfo?.Name) ? _data.SchoolName : _data.SchoolInfo.Name;
        TxtWhatsAppMessage.Text = _currentReport.GenerateWhatsAppBroadcastMessage(schoolName);
    }

    private void BtnCopyWhatsAppMessage_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtWhatsAppMessage.Text)) return;

        try
        {
            Clipboard.SetText(TxtWhatsAppMessage.Text);
            ModernMessageBox.ShowSuccess(
                "WhatsApp duyuru metni panoya kopyalandı!\n\nŞimdi öğretmen veya okul WhatsApp grubuna doğrudan yapıştırabilirsiniz (Ctrl+V).",
                "Panoya Kopyalandı",
                this);
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Kopyalama başarısız: {ex.Message}", "Hata", this);
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}

public class TeacherChangeViewModel
{
    public string TeacherName { get; }
    public string Branch { get; }
    public string ChangeCountText { get; }
    public List<MovedLessonItem> MovedLessons { get; }

    public TeacherChangeViewModel(TeacherScheduleDiff diff)
    {
        TeacherName = diff.TeacherName;
        Branch = diff.Branch;
        ChangeCountText = $"{diff.MovedLessons.Count} Ders Saati Değişti";
        MovedLessons = diff.MovedLessons;
    }
}

public class ClassChangeViewModel
{
    public string ClassName { get; }
    public string ChangeCountText { get; }
    public List<MovedLessonItem> MovedLessons { get; }

    public ClassChangeViewModel(ClassScheduleDiff diff)
    {
        ClassName = diff.ClassName;
        ChangeCountText = $"{diff.MovedLessons.Count} Ders Saati Değişti";
        MovedLessons = diff.MovedLessons;
    }
}
