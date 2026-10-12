using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace AscTimetableCS.Wpf.Views
{
    public partial class DagitProUpdateProgressWindow : Window
    {
        private readonly string _downloadUrl;
        private readonly string _targetExeName;
        private readonly string _newVersion;
        private readonly long _expectedSize;
        private readonly CancellationTokenSource _cts = new();
        private bool _isDownloading = false;

        public DagitProUpdateProgressWindow(string downloadUrl, string targetExeName, string newVersion, long expectedSize)
        {
            InitializeComponent();
            _downloadUrl = downloadUrl;
            _targetExeName = string.IsNullOrWhiteSpace(targetExeName) ? Path.GetFileName(Environment.ProcessPath ?? "DagitPro.exe") : targetExeName;
            _newVersion = newVersion;
            _expectedSize = expectedSize;

            TxtTitle.Text = $"DagitPro Güncellemesi ({_newVersion})";
            if (_expectedSize > 0)
            {
                double mb = _expectedSize / (1024.0 * 1024.0);
                TxtBytesInfo.Text = $"0 MB / {mb:F1} MB";
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_isDownloading) return;
            _isDownloading = true;
            await StartDownloadAsync();
        }

        private async Task StartDownloadAsync()
        {
            string tempExePath = Path.Combine(Path.GetTempPath(), $"update_{Path.GetFileNameWithoutExtension(_targetExeName)}_{Guid.NewGuid():N}.exe");

            try
            {
                TxtStatus.Text = "İndirme başlatılıyor...";
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromMinutes(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) DagitPro-Updater/1.0");

                using var response = await client.GetAsync(_downloadUrl, HttpCompletionOption.ResponseHeadersRead, _cts.Token);
                response.EnsureSuccessStatusCode();

                long totalBytes = response.Content.Headers.ContentLength ?? _expectedSize;

                await using (var contentStream = await response.Content.ReadAsStreamAsync(_cts.Token))
                await using (var fileStream = new FileStream(tempExePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buffer = new byte[81920];
                    long totalRead = 0;
                    int read;
                    var sw = Stopwatch.StartNew();
                    long lastReportMs = 0;

                    while ((read = await contentStream.ReadAsync(buffer.AsMemory(0, buffer.Length), _cts.Token)) > 0)
                    {
                        await fileStream.WriteAsync(buffer.AsMemory(0, read), _cts.Token);
                        totalRead += read;

                        long elapsedMs = sw.ElapsedMilliseconds;
                        if (elapsedMs - lastReportMs > 100 || (totalBytes > 0 && totalRead == totalBytes))
                        {
                            lastReportMs = elapsedMs;
                            double pct = totalBytes > 0 ? (double)totalRead / totalBytes * 100.0 : 0;
                            double readMb = totalRead / (1024.0 * 1024.0);
                            double totMb = totalBytes / (1024.0 * 1024.0);
                            double speedMb = elapsedMs > 0 ? (readMb / (elapsedMs / 1000.0)) : 0;

                            PbDownload.Value = Math.Min(100, Math.Max(0, pct));
                            TxtPercentage.Text = $"%{pct:F1}";
                            TxtBytesInfo.Text = totalBytes > 0 ? $"{readMb:F1} MB / {totMb:F1} MB" : $"{readMb:F1} MB";
                            TxtSpeedInfo.Text = $"{speedMb:F1} MB/s";
                            TxtStatus.Text = "Yeni sürüm dosyası indiriliyor...";
                        }
                    }
                }

                // İndirme başarıyla bitti
                TxtStatus.Text = "İndirme tamamlandı! Güncelleme uygulanıyor...";
                PbDownload.Value = 100;
                TxtPercentage.Text = "%100";
                BtnCancel.IsEnabled = false;

                await Task.Delay(1000);

                // PowerShell güncelleme betiğini çalıştır ve uygulamayı kapat
                ApplyUpdateAndRestart(tempExePath);
            }
            catch (OperationCanceledException)
            {
                try { if (File.Exists(tempExePath)) File.Delete(tempExePath); } catch { }
                Close();
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tempExePath)) File.Delete(tempExePath); } catch { }
                ModernMessageBox.Show($"İndirme sırasında bir hata oluştu:\n{ex.Message}", "Güncelleme Hatası", MessageBoxButton.OK, MessageBoxImage.Error, this);
                Close();
            }
        }

        private void ApplyUpdateAndRestart(string tempExePath)
        {
            try
            {
                string currentExe = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (string.IsNullOrWhiteSpace(currentExe))
                {
                    ModernMessageBox.Show("Mevcut program yolu tespit edilemedi.", "Hata", MessageBoxButton.OK, MessageBoxImage.Error, this);
                    Close();
                    return;
                }

                int currentPid = Process.GetCurrentProcess().Id;
                string ps1Path = Path.Combine(Path.GetTempPath(), $"apply_dagitpro_update_{Guid.NewGuid():N}.ps1");

                string ps1Content = $@"
$procId = {currentPid}
$tempFile = '{tempExePath.Replace("'", "''")}'
$destFile = '{currentExe.Replace("'", "''")}'
$scriptPath = $MyInvocation.MyCommand.Path

try {{
    Wait-Process -Id $procId -Timeout 25 -ErrorAction SilentlyContinue
}} catch {{}}

Start-Sleep -Milliseconds 800

$retries = 25
$success = $false
while ($retries -gt 0) {{
    try {{
        Copy-Item -LiteralPath $tempFile -Destination $destFile -Force -ErrorAction Stop
        Remove-Item -LiteralPath $tempFile -Force -ErrorAction SilentlyContinue
        $success = $true
        break
    }} catch {{
        Start-Sleep -Milliseconds 500
        $retries--
    }}
}}

if ($success) {{
    Start-Process -FilePath $destFile
}}

try {{
    if ($scriptPath -and (Test-Path -LiteralPath $scriptPath)) {{
        Remove-Item -LiteralPath $scriptPath -Force -ErrorAction SilentlyContinue
    }}
}} catch {{}}
";

                File.WriteAllText(ps1Path, ps1Content, Encoding.UTF8);

                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ps1Path}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                Process.Start(psi);
                Application.Current.Shutdown();
                Environment.Exit(0);
            }
            catch (Exception ex)
            {
                ModernMessageBox.Show($"Güncelleme başlatılamadı:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error, this);
                Close();
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            if (BtnCancel.IsEnabled)
            {
                BtnCancel.IsEnabled = false;
                TxtStatus.Text = "İptal ediliyor...";
                _cts.Cancel();
            }
        }
    }
}
