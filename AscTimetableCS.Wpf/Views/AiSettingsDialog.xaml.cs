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
        TxtApiKey.Text = _aiService.ApiKey ?? "";
    }

    private void BtnClearKey_Click(object sender, RoutedEventArgs e)
    {
        TxtApiKey.Text = "";
        TxtTestStatus.Text = "Anahtar temizlendi.";
        TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
    }

    private async void BtnTestConnection_Click(object sender, RoutedEventArgs e)
    {
        string key = TxtApiKey.Text.Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            TxtTestStatus.Text = "Lütfen önce bir API anahtarı girin.";
            TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            return;
        }

        BtnTestConnection.IsEnabled = false;
        TxtTestStatus.Text = "⏳ Google Gemini API test ediliyor...";
        TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(124, 58, 237));

        try
        {
            var (success, message) = await _aiService.TestConnectionAsync(key);
            if (success)
            {
                TxtTestStatus.Text = $"✓ {message}";
                TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
            }
            else
            {
                TxtTestStatus.Text = $"✗ {message}";
                TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
            }
        }
        catch (Exception ex)
        {
            TxtTestStatus.Text = $"✗ Hata: {ex.Message}";
            TxtTestStatus.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
        }
        finally
        {
            BtnTestConnection.IsEnabled = true;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        bool isEnabled = ChkEnableAi.IsChecked == true;
        string key = TxtApiKey.Text.Trim();

        _aiService.IsAiEnabled = isEnabled;
        _aiService.SetApiKey(key);

        // appsettings.json dosyasına kaydet
        SaveKeyToAppSettings(key, isEnabled);

        ModernMessageBox.ShowSuccess("Yapay zeka ayarları başarıyla kaydedildi.", "Ayarlar Kaydedildi", this);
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
