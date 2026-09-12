using System.Windows;
using System.Windows.Media;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Engine;

namespace AscTimetableCS.Wpf.Views;

public class PreFlightItemViewModel
{
    public PreFlightSeverity Severity { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Recommendation { get; set; }
    public bool HasRecommendation => !string.IsNullOrWhiteSpace(Recommendation);
    public Visibility RecommendationVisibility => string.IsNullOrWhiteSpace(Recommendation) ? Visibility.Collapsed : Visibility.Visible;

    public string SeverityIcon => Severity switch
    {
        PreFlightSeverity.Success => "✅",
        PreFlightSeverity.Info => "ℹ️",
        PreFlightSeverity.Warning => "⚠️",
        PreFlightSeverity.Error => "🔴",
        _ => "•"
    };
}

public partial class PreFlightDialog : Window
{
    public bool ShouldStartSolve { get; private set; } = false;
    private readonly PreFlightReport _report;

    public PreFlightDialog(TimetableData data)
    {
        InitializeComponent();
        var validator = new PreFlightValidator();
        _report = validator.Validate(data);
        PopulateView();
    }

    private void PopulateView()
    {
        var vmList = _report.Items.Select(i => new PreFlightItemViewModel
        {
            Severity = i.Severity,
            Category = i.Category,
            Title = i.Title,
            Message = i.Message,
            Recommendation = i.Recommendation
        }).ToList();

        LvIssues.ItemsSource = vmList;
        TxtSummaryCounts.Text = $"{_report.ErrorCount} Kritik Hata, {_report.WarningCount} Uyarı";

        if (_report.HasFatalErrors)
        {
            BannerStatus.Background = new SolidColorBrush(Color.FromRgb(254, 242, 242));
            BannerStatus.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 202, 202));
            TxtBannerIcon.Text = "❌";
            TxtBannerTitle.Text = "DAĞITIM İMKANSIZ - MATEMATİKSEL ÇELİŞKİ TESPİT EDİLDİ";
            TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(153, 27, 27));
            TxtBannerSubtitle.Text = "Aşağıdaki kırmızı maddeler düzeltilmeden çözücü motoru çalıştırılamaz.";
            TxtBannerSubtitle.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
            BtnStartSolve.IsEnabled = false;
            BtnStartSolve.Opacity = 0.5;
        }
        else if (_report.WarningCount > 0)
        {
            BannerStatus.Background = new SolidColorBrush(Color.FromRgb(255, 251, 235));
            BannerStatus.BorderBrush = new SolidColorBrush(Color.FromRgb(254, 243, 199));
            TxtBannerIcon.Text = "⚠️";
            TxtBannerTitle.Text = "DAĞITILABİLİR - BAZI UYARILAR BULUNDU";
            TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(146, 64, 14));
            TxtBannerSubtitle.Text = "Kritik engel yoktur, ancak aşağıdaki uyarılara dikkat etmeniz tavsiye edilir.";
            TxtBannerSubtitle.Foreground = new SolidColorBrush(Color.FromRgb(180, 83, 9));
            BtnStartSolve.IsEnabled = true;
        }
        else
        {
            BannerStatus.Background = new SolidColorBrush(Color.FromRgb(236, 253, 245));
            BannerStatus.BorderBrush = new SolidColorBrush(Color.FromRgb(167, 243, 208));
            TxtBannerIcon.Text = "✅";
            TxtBannerTitle.Text = "TÜM KONTROLLER BAŞARILI - DAĞITIMA HAZIR";
            TxtBannerTitle.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
            TxtBannerSubtitle.Text = "Verilerde hiçbir çakışma veya imkansızlık bulunamadı. Güvenle dağıtım yapabilirsiniz.";
            TxtBannerSubtitle.Foreground = new SolidColorBrush(Color.FromRgb(4, 120, 87));
            BtnStartSolve.IsEnabled = true;
        }
    }

    private void BtnStartSolve_Click(object sender, RoutedEventArgs e)
    {
        ShouldStartSolve = true;
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
