using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using AscTimetableCS.AI;

namespace AscTimetableCS.Wpf.Views;

public partial class AiSettingsDialog : Window
{
    private readonly GeminiAIService _aiService;

    public AiSettingsDialog(GeminiAIService aiService)
    {
        InitializeComponent();
        _aiService = aiService;

        ChkEnableAi.IsChecked = _aiService.IsAiEnabled;
    }

    private async void BtnTestConnection_Click(object sender, RoutedEventArgs e)
    {
        BtnTestConnection.IsEnabled = false;
        TxtTestStatus.Text = "⏳ Yapay zeka servisi kontrol ediliyor...";
        TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(124, 58, 237));

        try
        {
            var (success, _) = await _aiService.TestConnectionAsync();
            if (success)
            {
                TxtTestStatus.Text = "✓ Yapay Zeka Asistanı Aktif ve Bağlantı Başarılı.";
                TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
            }
            else
            {
                TxtTestStatus.Text = "⚠️ İnternet Bağlantısı Yok (Yerel Motor Devrede).";
                TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12));
            }
        }
        catch
        {
            TxtTestStatus.Text = "⚠️ İnternet Bağlantısı Yok (Yerel Motor Devrede).";
            TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(194, 65, 12));
        }
        finally
        {
            BtnTestConnection.IsEnabled = true;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        bool isEnabled = ChkEnableAi?.IsChecked == true;
        _aiService.IsAiEnabled = isEnabled;

        // appsettings.json dosyasına kaydet
        SaveKeyToAppSettings(_aiService.ApiKey ?? "", isEnabled);

        ModernMessageBox.ShowSuccess("Yapay zeka asistanı ayarları başarıyla güncellendi.", "Ayarlar Kaydedildi", this);
        DialogResult = true;
        Close();
    }

    private void SaveKeyToAppSettings(string key, bool isEnabled)
    {
        try
        {
            var config = new
            {
                GeminiApiKey = key,
                IsAiEnabled = isEnabled
            };
            string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });

            // 1. Belgelerim\DagitPro\appsettings.json
            string docsPath = Services.FileManager.GetSettingsFilePath();
            string? dir = Path.GetDirectoryName(docsPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(docsPath, json);

            // 2. BaseDirectory\appsettings.json
            string exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
            try { File.WriteAllText(exePath, json); } catch { }
        }
        catch { }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
