using System.Windows;

namespace AscTimetableCS.Wpf.Views;

public partial class GapCompactOptionsDialog : Window
{
    public int MaxAllowedGaps { get; private set; } = 1;

    public GapCompactOptionsDialog()
    {
        InitializeComponent();
    }

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        if (RbZero.IsChecked == true)
            MaxAllowedGaps = 0;
        else if (RbOne.IsChecked == true)
            MaxAllowedGaps = 1;
        else if (RbTwo.IsChecked == true)
            MaxAllowedGaps = 2;
        else
            MaxAllowedGaps = 1;

        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
