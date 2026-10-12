using System.Windows;
using System.Windows.Input;
using AscTimetableCS.Wpf.Services;

namespace AscTimetableCS.Wpf.Views
{
    public partial class AboutDialog : Window
    {
        private readonly bool _isStandalone;

        public AboutDialog(bool isStandalone = true)
        {
            InitializeComponent();
            _isStandalone = isStandalone;
            TxtVersionPill.Text = DagitProUpdateService.CurrentVersionDisplay;

            if (!_isStandalone)
            {
                TxtStatusNote.Text = "DagitPro modülü, Okul Yönetici Uygulaması ile entegre çalışmaktadır.";
            }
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
            Close();
        }

        private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            BtnCheckUpdate.IsEnabled = false;
            var originalContent = BtnCheckUpdate.Content;
            BtnCheckUpdate.Content = "⏳ Kontrol ediliyor...";
            TxtStatusNote.Text = "GitHub üzerinden güncellemeler denetleniyor, lütfen bekleyiniz...";

            try
            {
                await DagitProUpdateService.CheckForUpdatesAsync(this, isManual: true, isStandalone: _isStandalone);
                TxtStatusNote.Text = "Güncelleme kontrolü tamamlandı.";
            }
            finally
            {
                BtnCheckUpdate.Content = originalContent;
                BtnCheckUpdate.IsEnabled = true;
            }
        }
    }
}
