using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Core.Services;

namespace AscTimetableCS.Wpf.Views;

public partial class SnapshotsDialog : Window
{
    private readonly TimetableData _data;
    private TimetableQualityReport? _currentLiveReport;

    public SnapshotsDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        Loaded += SnapshotsDialog_Loaded;
    }

    private void SnapshotsDialog_Loaded(object sender, RoutedEventArgs e)
    {
        _currentLiveReport = TimetableQualityService.Analyze(_data);
        RefreshList();
    }

    private void RefreshList()
    {
        var viewModels = _data.Snapshots
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new SnapshotItemViewModel(s))
            .ToList();

        LstSnapshots.ItemsSource = viewModels;
        if (viewModels.Count > 0)
        {
            LstSnapshots.SelectedIndex = 0;
        }
        else
        {
            UpdateDetails(null);
        }
    }

    private void LstSnapshots_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LstSnapshots.SelectedItem is SnapshotItemViewModel selectedVm)
        {
            var snapshot = _data.Snapshots.FirstOrDefault(s => s.Id == selectedVm.Id);
            UpdateDetails(snapshot);
        }
        else
        {
            UpdateDetails(null);
        }
    }

    private void UpdateDetails(TimetableSnapshot? snapshot)
    {
        if (snapshot == null)
        {
            TxtDetailTitle.Text = "Kayıtlı Versiyon Bulunmuyor";
            TxtDetailSubtitle.Text = "Yukarıdaki '📸 Mevcut Durumu Versiyon Olarak Kaydet' butonuna basarak anlık görüntü alabilirsiniz.";
            TxtDetailScore.Text = "--";
            TxtDetailPlacedHours.Text = "--";
            TxtDetailGaps.Text = "--";
            TxtDetailFreeDayRate.Text = "--";
            TxtCompareScoreDiff.Text = "• Skor Kıyaslaması: --";
            TxtCompareGapDiff.Text = "• Öğretmen Boşluk Farkı: --";
            TxtComparePlacedDiff.Text = "• Yerleşim Farkı: --";
            TxtCompareRecommendation.Text = string.Empty;
            BtnRestoreSnapshot.IsEnabled = false;
            BtnDeleteSnapshot.IsEnabled = false;
            return;
        }

        BtnRestoreSnapshot.IsEnabled = true;
        BtnDeleteSnapshot.IsEnabled = true;

        TxtDetailTitle.Text = snapshot.Name;
        string noteStr = string.IsNullOrWhiteSpace(snapshot.Note) ? "" : $" • Not: {snapshot.Note}";
        TxtDetailSubtitle.Text = $"Kayıt Tarihi: {snapshot.CreatedAt:dd.MM.yyyy HH:mm:ss}{noteStr}";

        TxtDetailScore.Text = snapshot.QualityScore.ToString();
        TxtDetailPlacedHours.Text = snapshot.TotalPlacedHours.ToString();
        TxtDetailGaps.Text = snapshot.TotalGaps.ToString();
        TxtDetailFreeDayRate.Text = $"%{snapshot.FreeDaySatisfactionRate:F0}";

        // Mevcut aktif dağıtımla kıyaslama
        if (_currentLiveReport != null)
        {
            int scoreDiff = snapshot.QualityScore - _currentLiveReport.OverallScore;
            int gapDiff = snapshot.TotalGaps - _currentLiveReport.TotalTeacherGaps;
            int placedDiff = snapshot.TotalPlacedHours - _data.Solution.Count;

            string scoreStr = scoreDiff > 0
                ? $"🟢 Aktif dağıtımdan +{scoreDiff} PUAN DAHA YÜKSEK"
                : (scoreDiff < 0 ? $"🔴 Aktif dağıtımdan {scoreDiff} PUAN DÜŞÜK" : "⚪ Aktif dağıtımla AYNI SKORDA");

            string gapStr = gapDiff < 0
                ? $"🟢 Aktif dağıtıma göre {Math.Abs(gapDiff)} DAHA AZ ÖĞRETMEN BOŞLUĞU (Daha kompakt)"
                : (gapDiff > 0 ? $"🔴 Aktif dağıtıma göre +{gapDiff} DAHA FAZLA BOŞLUK" : "⚪ Öğretmen boşluk sayısı aynı");

            string placedStr = placedDiff > 0
                ? $"🟢 +{placedDiff} saat daha fazla ders yerleşmiş"
                : (placedDiff < 0 ? $"🔴 {placedDiff} saat daha az ders yerleşmiş" : "⚪ Yerleşen ders saati aynı");

            TxtCompareScoreDiff.Text = $"• Skor Durumu: {scoreStr}";
            TxtCompareGapDiff.Text = $"• Boşluk Durumu: {gapStr}";
            TxtComparePlacedDiff.Text = $"• Ders Yerleşimi: {placedStr}";

            if (scoreDiff > 0 && gapDiff <= 0)
            {
                TxtCompareRecommendation.Text = "💡 Bu versiyon mevcut programınızdan daha yüksek kaliteye ve daha az boşluğa sahip. Geri yüklenmesi tavsiye edilir.";
                TxtCompareRecommendation.Foreground = new SolidColorBrush(Color.FromRgb(5, 150, 105));
            }
            else
            {
                TxtCompareRecommendation.Text = "İstediğiniz zaman bu versiyonu aktif hale getirebilir veya diğer versiyonlarla kıyaslayabilirsiniz.";
                TxtCompareRecommendation.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
            }
        }
    }

    private void BtnSaveCurrentAsSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (_data.Solution.Count == 0)
        {
            ModernMessageBox.ShowWarning("Henüz dağıtılmış bir ders programı bulunmuyor. Önce '⚡ Otomatik Dağıt' ile dağıtım yapınız.", "Dağıtım Yok", this);
            return;
        }

        var newSnapshot = SnapshotService.CreateSnapshot(_data);
        RefreshList();
        ModernMessageBox.ShowSuccess($"Mevcut dağıtım '{newSnapshot.Name}' adıyla versiyon olarak başarıyla kaydedildi!", "Versiyon Kaydedildi", this);
    }

    private void BtnRestoreSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (LstSnapshots.SelectedItem is not SnapshotItemViewModel selectedVm) return;

        var snapshot = _data.Snapshots.FirstOrDefault(s => s.Id == selectedVm.Id);
        if (snapshot == null) return;

        bool confirm = ModernMessageBox.AskYesNo(
            $"'{snapshot.Name}' versiyonunu aktif ders programı olarak yüklemek istiyor musunuz?\n\n" +
            $"• Kalite Puanı: {snapshot.QualityScore}/100\n" +
            $"• Toplam Ders: {snapshot.TotalPlacedHours} Saat\n" +
            $"• Öğretmen Boşluğu: {snapshot.TotalGaps} Saat\n\n" +
            $"(Mevcut durumunuz geri al (Ctrl+Z) geçmişine kaydedilecektir.)",
            "Versiyonu Geri Yükle",
            this);

        if (confirm)
        {
            SnapshotService.RestoreSnapshot(_data, snapshot.Id);
            DialogResult = true;
            Close();
        }
    }

    private void BtnDeleteSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (LstSnapshots.SelectedItem is not SnapshotItemViewModel selectedVm) return;

        bool confirm = ModernMessageBox.AskYesNo(
            $"'{selectedVm.Name}' versiyonunu silmek istediğinizden emin misiniz?",
            "Versiyonu Sil",
            this);

        if (confirm)
        {
            SnapshotService.DeleteSnapshot(_data, selectedVm.Id);
            RefreshList();
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}

public class SnapshotItemViewModel
{
    public string Id { get; }
    public string Name { get; }
    public string DisplaySubtitle { get; }
    public string ScoreBadgeText { get; }
    public Brush ScoreBadgeBrush { get; }

    public SnapshotItemViewModel(TimetableSnapshot snapshot)
    {
        Id = snapshot.Id;
        Name = snapshot.Name;
        DisplaySubtitle = $"{snapshot.CreatedAt:dd.MM.yyyy HH:mm} • {snapshot.TotalPlacedHours} Saat • {snapshot.TotalGaps} Boşluk";
        ScoreBadgeText = $"{snapshot.QualityScore} Puan";

        ScoreBadgeBrush = snapshot.QualityScore switch
        {
            >= 85 => new SolidColorBrush(Color.FromRgb(16, 185, 129)), // Yeşil
            >= 70 => new SolidColorBrush(Color.FromRgb(37, 99, 235)),  // Mavi
            >= 50 => new SolidColorBrush(Color.FromRgb(245, 158, 11)), // Turuncu
            _ => new SolidColorBrush(Color.FromRgb(239, 68, 68))       // Kırmızı
        };
    }
}
