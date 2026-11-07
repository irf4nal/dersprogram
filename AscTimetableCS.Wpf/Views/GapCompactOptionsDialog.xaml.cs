using System;
using System.Windows;
using System.Windows.Controls;

namespace AscTimetableCS.Wpf.Views;

public partial class GapCompactOptionsDialog : Window
{
    private const int MinGap = 0;
    private const int MaxGap = 5;
    private const int DefaultGap = 1;

    private int _currentCustomValue = DefaultGap;

    /// <summary>
    /// Kullanıcının seçtiği, dersler arasında izin verilen maksimum boşluk (saat).
    /// </summary>
    public int MaxAllowedGaps { get; private set; } = DefaultGap;

    public GapCompactOptionsDialog(int initialValue = DefaultGap)
    {
        InitializeComponent();

        int start = Math.Clamp(initialValue, MinGap, MaxGap);
        MaxAllowedGaps = start;
        _currentCustomValue = start;

        TxtCustomValue.Text = _currentCustomValue.ToString();
        UpdateStepperButtons();
        SelectOptionByValue(start);
    }

    private void SelectOptionByValue(int value)
    {
        switch (value)
        {
            case 0: Opt0.IsChecked = true; break;
            case 1: Opt1.IsChecked = true; break;
            case 2: Opt2.IsChecked = true; break;
            case 3: Opt3.IsChecked = true; break;
            case 4: Opt4.IsChecked = true; break;
            default:
                // 5 ve üzeri için radyo seçimlerini kaldır, sadece stepper göstersin
                Opt0.IsChecked = false;
                Opt1.IsChecked = false;
                Opt2.IsChecked = false;
                Opt3.IsChecked = false;
                Opt4.IsChecked = false;
                break;
        }
    }

    private void Option_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb) return;
        if (rb.Tag is not string tag) return;

        var parts = tag.Split(' ');
        if (parts.Length < 1 || !int.TryParse(parts[0], out int value)) return;

        value = Math.Clamp(value, MinGap, MaxGap);

        _currentCustomValue = value;
        MaxAllowedGaps = value;

        if (TxtCustomValue != null)
            TxtCustomValue.Text = _currentCustomValue.ToString();

        UpdateStepperButtons();
    }

    private void BtnDecrease_Click(object sender, RoutedEventArgs e)
    {
        if (_currentCustomValue <= MinGap) return;
        _currentCustomValue--;
        ApplyCustomValue();
    }

    private void BtnIncrease_Click(object sender, RoutedEventArgs e)
    {
        if (_currentCustomValue >= MaxGap) return;
        _currentCustomValue++;
        ApplyCustomValue();
    }

    private void ApplyCustomValue()
    {
        TxtCustomValue.Text = _currentCustomValue.ToString();
        MaxAllowedGaps = _currentCustomValue;

        SelectOptionByValue(_currentCustomValue);
        UpdateStepperButtons();
    }

    private void UpdateStepperButtons()
    {
        if (BtnDecrease != null)
            BtnDecrease.IsEnabled = _currentCustomValue > MinGap;

        if (BtnIncrease != null)
            BtnIncrease.IsEnabled = _currentCustomValue < MaxGap;
    }

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        MaxAllowedGaps = Math.Clamp(_currentCustomValue, MinGap, MaxGap);
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
