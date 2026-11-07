using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AscTimetableCS.Wpf.Views;

public partial class ModernMessageBox : Window
{
    public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

    public ModernMessageBox()
    {
        InitializeComponent();
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.Cancel;
        Close();
    }

    private void BtnPrimary_Click(object sender, RoutedEventArgs e)
    {
        if (BtnSecondary.Visibility == Visibility.Visible)
        {
            // Yes / No or OK / Cancel
            Result = MessageBoxResult.Yes;
        }
        else
        {
            Result = MessageBoxResult.OK;
        }
        Close();
    }

    private void BtnSecondary_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.No;
        Close();
    }

    private void BtnTertiary_Click(object sender, RoutedEventArgs e)
    {
        Result = MessageBoxResult.Cancel;
        Close();
    }

    public static MessageBoxResult Show(string message, string title = "Bilgi", MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.Information, Window? owner = null)
    {
        var dlg = new ModernMessageBox();
        Window? targetOwner = owner;
        if (targetOwner != null && (!targetOwner.IsLoaded || !targetOwner.IsVisible))
        {
            targetOwner = null;
        }
        if (targetOwner == null && Application.Current?.MainWindow != null && Application.Current.MainWindow.IsVisible)
        {
            targetOwner = Application.Current.MainWindow;
        }

        try
        {
            if (targetOwner != null && targetOwner.IsVisible)
            {
                dlg.Owner = targetOwner;
            }
        }
        catch
        {
            dlg.Owner = null;
        }

        dlg.TxtTitle.Text = title;
        dlg.TxtHeading.Text = title;
        dlg.TxtMessage.Text = message;

        // Configure Icon & Color Scheme
        switch (icon)
        {
            case MessageBoxImage.Information:
                dlg.TxtIcon.Text = "ℹ️";
                dlg.IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EFF6FF"));
                dlg.IconBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3B82F6"));
                dlg.BtnPrimary.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563EB"));
                break;

            case MessageBoxImage.Warning:
                dlg.TxtIcon.Text = "⚠️";
                dlg.IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFBEB"));
                dlg.IconBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F59E0B"));
                dlg.BtnPrimary.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D97706"));
                break;

            case MessageBoxImage.Error:
                dlg.TxtIcon.Text = "✕";
                dlg.TxtIcon.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
                dlg.TxtIcon.FontWeight = FontWeights.Bold;
                dlg.IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF2F2"));
                dlg.IconBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
                dlg.BtnPrimary.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DC2626"));
                break;

            case MessageBoxImage.Question:
                dlg.TxtIcon.Text = "❓";
                dlg.IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EEF2FF"));
                dlg.IconBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6366F1"));
                dlg.BtnPrimary.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4F46E5"));
                break;

            default: // None / Success
                dlg.TxtIcon.Text = "✓";
                dlg.TxtIcon.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
                dlg.TxtIcon.FontWeight = FontWeights.Bold;
                dlg.IconBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ECFDF5"));
                dlg.IconBadge.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"));
                dlg.BtnPrimary.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#059669"));
                break;
        }

        // Configure Buttons
        if (buttons == MessageBoxButton.YesNoCancel)
        {
            dlg.BtnPrimary.Content = "Evet";
            dlg.BtnSecondary.Content = "Hayır";
            dlg.BtnSecondary.Visibility = Visibility.Visible;
            dlg.BtnTertiary.Content = "İptal";
            dlg.BtnTertiary.Visibility = Visibility.Visible;
        }
        else if (buttons == MessageBoxButton.YesNo)
        {
            dlg.BtnPrimary.Content = "Evet";
            dlg.BtnSecondary.Content = "Hayır";
            dlg.BtnSecondary.Visibility = Visibility.Visible;
            dlg.BtnTertiary.Visibility = Visibility.Collapsed;
        }
        else if (buttons == MessageBoxButton.OKCancel)
        {
            dlg.BtnPrimary.Content = "Tamam";
            dlg.BtnSecondary.Content = "İptal";
            dlg.BtnSecondary.Visibility = Visibility.Visible;
            dlg.BtnTertiary.Visibility = Visibility.Collapsed;
        }
        else
        {
            dlg.BtnPrimary.Content = "Tamam";
            dlg.BtnSecondary.Visibility = Visibility.Collapsed;
            dlg.BtnTertiary.Visibility = Visibility.Collapsed;
        }

        dlg.ShowDialog();
        return dlg.Result;
    }

    public static bool AskYesNo(string message, string title = "Onay", Window? owner = null)
    {
        return Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question, owner) == MessageBoxResult.Yes;
    }

    public static void ShowSuccess(string message, string title = "Başarılı", Window? owner = null)
    {
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.None, owner);
    }

    public static void ShowWarning(string message, string title = "Uyarı", Window? owner = null)
    {
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning, owner);
    }

    public static void ShowError(string message, string title = "Hata", Window? owner = null)
    {
        Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error, owner);
    }
}
