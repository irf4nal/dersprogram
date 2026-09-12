using System.Windows;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Engine;

namespace AscTimetableCS.Wpf.Views;

public partial class DistributionAdvisorDialog : Window
{
    private readonly TimetableData _data;
    private readonly SolverResult _solverResult;

    public bool ShouldRetrySolve { get; private set; } = false;
    public bool ShouldOpenConstraints { get; private set; } = false;

    public DistributionAdvisorDialog(TimetableData data, SolverResult solverResult)
    {
        InitializeComponent();
        _data = data;
        _solverResult = solverResult;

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
