using System;
using System.Text;
using System.Windows;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Core.Services;

namespace AscTimetableCS.Wpf.Views;

public partial class QualityReportDialog : Window
{
    private readonly TimetableData _data;
    private readonly TimetableQualityReport _report;

    public QualityReportDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        _report = TimetableQualityService.Analyze(_data);
        PopulateUI();
    }

    private void PopulateUI()
    {
        TxtOverallScore.Text = _report.OverallScore.ToString();
        TxtGradeBadge.Text = $"{_report.RatingGrade} DERECESİ";
        TxtGradeTitle.Text = _report.RatingDescription;

        string schoolName = string.IsNullOrWhiteSpace(_data.SchoolInfo?.Name) ? _data.SchoolName : _data.SchoolInfo.Name;
        string termStr = string.IsNullOrWhiteSpace(_data.SchoolInfo?.Term) ? "1. Dönem" : _data.SchoolInfo.Term;
        string yearStr = string.IsNullOrWhiteSpace(_data.SchoolInfo?.AcademicYear) ? _data.AcademicYear : _data.SchoolInfo.AcademicYear;
        TxtSchoolSummary.Text = $"{schoolName} • {yearStr} • {termStr}";

        TxtLessonCount.Text = $"{_report.TotalAssignedLessons} / {_report.TotalTargetLessons} Ders";
        TxtCompletionRate.Text = $"%{_report.CompletionRate:F0} Tamamlandı";

        TxtTotalGaps.Text = $"{_report.TotalTeacherGaps} Saat";
        TxtAvgGaps.Text = $"Öğretmen Ort: {_report.AvgTeacherGaps:F1} sa";

        TxtFreeDayRate.Text = $"%{_report.FreeDaySuccessRate:F0}";
        TxtFreeDayDetail.Text = _report.TeachersWithPreferredFreeDay > 0 
            ? $"{_report.TeachersWithPreferredFreeDaySatisfied} / {_report.TeachersWithPreferredFreeDay} öğretmen sağlandı" 
            : "Boş gün talebi yok";

        TxtHardLessonRate.Text = $"%{_report.HardLessonsMorningRate:F0}";
        TxtHardLessonDetail.Text = $"{_report.HardLessonsInMorningHours} / {_report.TotalHardLessonHours} saat ilk 4 saatte";

        TxtBalanceRate.Text = $"%{_report.TeacherDailyBalanceRate:F0}";
        TxtBalanceDetail.Text = $"{_report.TeachersWithBalancedDailyLoad} öğretmen dengeli";

        IcPositives.ItemsSource = _report.PositivePoints;
        IcSuggestions.ItemsSource = _report.ImprovementSuggestions;
    }

    private void BtnCopyReport_Click(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"📊 *DagitPro - Ders Programı Dağıtım Kalite Karnesi*");
        sb.AppendLine($"🏛️ *Okul:* {_data.SchoolName} ({_data.AcademicYear})");
        sb.AppendLine($"⭐ *Genel Dağıtım Skoru:* {_report.OverallScore} / 100 ({_report.RatingGrade} - {_report.RatingDescription})");
        sb.AppendLine($"📈 *Tamamlanma Oranı:* %{_report.CompletionRate:F0} ({_report.TotalAssignedLessons}/{_report.TotalTargetLessons} Ders)");
        sb.AppendLine("──────────────────────────────────────────");
        sb.AppendLine($"• Toplam Öğretmen Boşluğu (Pencere): {_report.TotalTeacherGaps} saat (Öğretmen Ort: {_report.AvgTeacherGaps:F1} saat)");
        sb.AppendLine($"• Boş Gün Memnuniyet Başarısı: %{_report.FreeDaySuccessRate:F0} ({_report.TeachersWithPreferredFreeDaySatisfied}/{_report.TeachersWithPreferredFreeDay})");
        sb.AppendLine($"• Zor Derslerin Sabah Saatlerine Yerleşimi: %{_report.HardLessonsMorningRate:F0}");
        sb.AppendLine($"• Öğretmen Günlük Yük Dengesi: %{_report.TeacherDailyBalanceRate:F0}");
        sb.AppendLine("──────────────────────────────────────────");

        if (_report.PositivePoints.Count > 0)
        {
            sb.AppendLine("🌟 *Öne Çıkan Başarılar:*");
            foreach (var p in _report.PositivePoints)
            {
                sb.AppendLine($"  ✓ {p}");
            }
        }

        if (_report.ImprovementSuggestions.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("💡 *Geliştirme Tavsiyeleri:*");
            foreach (var s in _report.ImprovementSuggestions)
            {
                sb.AppendLine($"  • {s}");
            }
        }

        Clipboard.SetText(sb.ToString());
        ModernMessageBox.ShowSuccess("Dağıtım Kalite Karnesi panoya kopyalandı!", "Başarılı", this);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
