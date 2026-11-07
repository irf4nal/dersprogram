using System;
using System.Windows;
using AscTimetableCS.AI;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Engine;

namespace AscTimetableCS.Wpf.Views;

public partial class DistributionAdvisorDialog : Window
{
    private readonly TimetableData _data;
    private readonly SolverResult _solverResult;
    private readonly GeminiAIService? _aiService;

    public bool ShouldRetrySolve { get; private set; } = false;
    public bool ShouldOpenConstraints { get; private set; } = false;
    public bool ShouldAcceptCurrentSchedule { get; private set; } = false;

    public DistributionAdvisorDialog(TimetableData data, SolverResult solverResult, GeminiAIService? aiService = null)
    {
        InitializeComponent();
        _data = data;
        _solverResult = solverResult;
        _aiService = aiService;

        PopulateAdvisorInfo();
    }

    private void PopulateAdvisorInfo()
    {
        var guidance = _solverResult.Diagnostic?.Guidance;
        if (guidance != null)
        {
            TxtConflictTitle.Text = string.IsNullOrEmpty(guidance.Title) ? "Tespit Edilen Çakışma / Engel" : guidance.Title;
            TxtConflictReason.Text = guidance.ConflictReason;
            TxtRecommendation.Text = guidance.Recommendation;

            if (!string.IsNullOrEmpty(guidance.ActionButtonText))
            {
                BtnApplyAndSolve.Content = guidance.ActionButtonText;
            }
        }
        else
        {
            TxtConflictTitle.Text = "Kural ve Kısıtlama Çakışması";
            TxtConflictReason.Text = _solverResult.Message;
            TxtRecommendation.Text = "Kısıtlamalar penceresini açarak ardışık boşluk sınırını veya öğretmen izinli günlerini esnetmeyi deneyin.";
            BtnApplyAndSolve.Content = "🪄 Boşluk Sınırını 2 Saat Yap ve Dağıt";
        }

        TxtDetailedReport.Text = _solverResult.Diagnostic?.FullReportText ?? _solverResult.Message;

        // Mevcut program butonu: Eğer bir miktar veya tam ders hücresi çözülmüşse butonu göster
        if (_solverResult.Cells != null && _solverResult.Cells.Count > 0)
        {
            BtnAcceptCurrentSchedule.Visibility = Visibility.Visible;
            BtnAcceptCurrentSchedule.Content = $"📋 Mevcut Programı Kabul Et ve Yükle ({_solverResult.Cells.Count} Saat)";
        }
        else
        {
            BtnAcceptCurrentSchedule.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnAcceptCurrentSchedule_Click(object sender, RoutedEventArgs e)
    {
        if (_solverResult.Cells == null || _solverResult.Cells.Count == 0)
        {
            ModernMessageBox.ShowWarning("Henüz yerleştirilmiş bir ders hücresi bulunmuyor.", "Hücre Yok", this);
            return;
        }

        bool confirm = ModernMessageBox.AskYesNo(
            $"Mevcut programda {_solverResult.Cells.Count} adet ders hücresi yerleştirilmiştir.\n\n" +
            "Bu programı kural uyarısına rağmen geçerli ders programı olarak kabul edip ana ekrana yüklemek istiyor musunuz?",
            "Mevcut Programı Kabul Et", this);

        if (confirm)
        {
            ShouldAcceptCurrentSchedule = true;
            DialogResult = true;
            Close();
        }
    }

    private async void BtnAskGeminiAi_Click(object sender, RoutedEventArgs e)
    {
        BtnAskGeminiAi.IsEnabled = false;
        TxtAiAdvice.Text = "⏳ DagitPro Yapay Zekası (Gemini) kısıtlamaları, öğretmen boş günlerini ve ders saatlerini analiz ediyor, lütfen bekleyin...";

        try
        {
            if (_aiService != null)
            {
                string conflictInfo = _solverResult.Diagnostic?.FullReportText ?? _solverResult.Message;
                string prompt = $"Ders dağıtımı yapılırken şu çakışma ve engeller oluştu:\n{conflictInfo}\n\nOkul müdürüne bu kısıtlamaları MEB kuralları ve öğretmen memnuniyeti açısından en az tavizle nasıl çözebileceği konusunda 2-3 pratik ve net tavsiye ver.";
                var resp = await _aiService.ProcessPromptAsync(prompt, _data);
                TxtAiAdvice.Text = resp.ReplyMessage;
            }
            else
            {
                TxtAiAdvice.Text = "Yapay zeka servisi hazır değil. Kısıtlamaları düzenleyerek tekrar deneyebilirsiniz.";
            }
        }
        catch (Exception ex)
        {
            TxtAiAdvice.Text = $"Analiz tamamlanamadı: {ex.Message}";
        }
        finally
        {
            BtnAskGeminiAi.IsEnabled = true;
        }
    }

    private void BtnApplyAndSolve_Click(object sender, RoutedEventArgs e)
    {
        var guidance = _solverResult.Diagnostic?.Guidance;
        if (guidance != null)
        {
            guidance.ApplyFix(_data);
        }
        else
        {
            // Fallback: relax consecutive gaps
            _data.Constraints.MaxConsecutiveGaps = 2;
            _data.Constraints.MaxConsecutiveGapsWeight = 80;
        }

        ShouldRetrySolve = true;
        DialogResult = true;
        Close();
    }

    private void BtnOpenConstraints_Click(object sender, RoutedEventArgs e)
    {
        ShouldOpenConstraints = true;
        DialogResult = false;
        Close();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
