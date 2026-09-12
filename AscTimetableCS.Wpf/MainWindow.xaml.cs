using System.Windows;
using System.Windows.Input;

namespace AscTimetableCS.Wpf;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        MainControl.IsStandalone = true;
        MainControl.InitializeTrayIcon(this);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        MainControl.HandleKeyDown(e);
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        MainControl.HandleClosing(this, e);
    }

    protected override void OnClosed(System.EventArgs e)
    {
        base.OnClosed(e);
        try
        {
            Application.Current?.Shutdown();
        }
        catch { }
    }
}