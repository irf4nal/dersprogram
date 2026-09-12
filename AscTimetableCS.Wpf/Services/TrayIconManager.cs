using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace AscTimetableCS.Wpf.Services;

/// <summary>
/// Windows Sistem Tepsisi (Notification Area / System Tray) yöneticisi.
/// Programın arka planda çalışmasını, tepsiye küçültülmesini ve tepsi menüsünü yönetir.
/// </summary>
public sealed class TrayIconManager : IDisposable
{
    private readonly Window _mainWindow;
    private readonly Action? _onRestore;
    private readonly Action? _onSolve;
    private readonly Action? _onSave;
    private readonly Action? _onPrint;
    private readonly Action? _onExit;

    private WinForms.NotifyIcon? _notifyIcon;
    private bool _isDisposed;
    private bool _hasShownFirstMinimizeTip;

    public TrayIconManager(
        Window mainWindow,
        Action? onRestore = null,
        Action? onSolve = null,
        Action? onSave = null,
        Action? onPrint = null,
        Action? onExit = null)
    {
        _mainWindow = mainWindow ?? throw new ArgumentNullException(nameof(mainWindow));
        _onRestore = onRestore;
        _onSolve = onSolve;
        _onSave = onSave;
        _onPrint = onPrint;
        _onExit = onExit;

        InitializeNotifyIcon();
    }

    private void InitializeNotifyIcon()
    {
        try
        {
            _notifyIcon = new WinForms.NotifyIcon
            {
                Text = "DagitPro - Akıllı Ders Dağıtım Sistemi",
                Visible = true,
                Icon = LoadApplicationIcon()
            };

            // Çift tıklandığında pencereyi geri yükle
            _notifyIcon.DoubleClick += (s, e) => _onRestore?.Invoke();

            // Sağ tık bağlam menüsü oluştur
            var contextMenu = new WinForms.ContextMenuStrip();

            var itemRestore = new WinForms.ToolStripMenuItem("📌 DagitPro'yu Aç / Göster")
            {
                Font = new Drawing.Font(contextMenu.Font, Drawing.FontStyle.Bold)
            };
            itemRestore.Click += (s, e) => _onRestore?.Invoke();
            contextMenu.Items.Add(itemRestore);

            contextMenu.Items.Add(new WinForms.ToolStripSeparator());

            var itemSolve = new WinForms.ToolStripMenuItem("⚡ Otomatik Dağıtım Yap");
            itemSolve.Click += (s, e) => _onSolve?.Invoke();
            contextMenu.Items.Add(itemSolve);

            var itemSave = new WinForms.ToolStripMenuItem("💾 Projeyi Kaydet");
            itemSave.Click += (s, e) => _onSave?.Invoke();
            contextMenu.Items.Add(itemSave);

            var itemPrint = new WinForms.ToolStripMenuItem("🖨️ Yazdırma & Rapor Merkezi");
            itemPrint.Click += (s, e) => _onPrint?.Invoke();
            contextMenu.Items.Add(itemPrint);

            contextMenu.Items.Add(new WinForms.ToolStripSeparator());

            var itemExit = new WinForms.ToolStripMenuItem("❌ Programdan Tamamen Çık");
            itemExit.Click += (s, e) => _onExit?.Invoke();
            contextMenu.Items.Add(itemExit);

            _notifyIcon.ContextMenuStrip = contextMenu;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TrayIconManager] NotifyIcon başlatılırken hata: {ex.Message}");
        }
    }

    private Drawing.Icon LoadApplicationIcon()
    {
        try
        {
            // 1. Çalışma klasöründeki logo.ico dosyasını dene
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string directFile = Path.Combine(exeDir, "logo.ico");
            if (File.Exists(directFile))
            {
                return new Drawing.Icon(directFile);
            }

            // 2. Üst proje klasöründeki logo.ico dosyasını dene
            var parentDir = Directory.GetParent(exeDir)?.Parent?.Parent?.FullName;
            if (!string.IsNullOrEmpty(parentDir))
            {
                string projectFile = Path.Combine(parentDir, "logo.ico");
                if (File.Exists(projectFile))
                {
                    return new Drawing.Icon(projectFile);
                }
            }

            // 3. WPF Resource olarak gömülü olan logo.ico dosyasını dene
            try
            {
                var resourceStream = Application.GetResourceStream(new Uri("pack://application:,,,/logo.ico"));
                if (resourceStream?.Stream != null)
                {
                    return new Drawing.Icon(resourceStream.Stream);
                }
            }
            catch { }

            // 4. Çalışan .exe dosyasından simgeyi çıkar
            string? procFileName = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(procFileName))
            {
                var extracted = Drawing.Icon.ExtractAssociatedIcon(procFileName);
                if (extracted != null) return extracted;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TrayIconManager] Simge yüklenemedi: {ex.Message}");
        }

        // 5. Varsayılan Windows uygulama simgesi
        return Drawing.SystemIcons.Application;
    }

    /// <summary>
    /// Pencereyi gizleyip sistem tepsisine küçültür ve bildirim baloncuğu gösterir.
    /// </summary>
    public void MinimizeToTray(bool showTip = true)
    {
        try
        {
            _mainWindow.Hide();

            if (showTip && _notifyIcon != null)
            {
                string message = _hasShownFirstMinimizeTip
                    ? "Program arka planda çalışmaya devam ediyor. Açmak için simgeye çift tıklayın."
                    : "DagitPro arka planda sistem tepsisinde çalışıyor.\nTekrar açmak için simgeye çift tıklayın, tamamen kapatmak için sağ tıklayıp 'Çıkış'ı seçin.";

                _notifyIcon.ShowBalloonTip(
                    2500,
                    "DagitPro Sistem Tepsisinde",
                    message,
                    WinForms.ToolTipIcon.Info);

                _hasShownFirstMinimizeTip = true;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TrayIconManager] MinimizeToTray hatası: {ex.Message}");
        }
    }

    /// <summary>
    /// Pencereyi sistem tepsisinden ekrana geri getirir ve öne alır.
    /// </summary>
    public void RestoreFromTray()
    {
        try
        {
            if (!_mainWindow.IsVisible)
            {
                _mainWindow.Show();
            }

            if (_mainWindow.WindowState == WindowState.Minimized)
            {
                _mainWindow.WindowState = WindowState.Normal;
            }

            _mainWindow.Activate();
            _mainWindow.Focus();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TrayIconManager] RestoreFromTray hatası: {ex.Message}");
        }
    }

    /// <summary>
    /// Sistem tepsisinde özel balon bildirimi gösterir.
    /// </summary>
    public void ShowNotification(string title, string message, WinForms.ToolTipIcon icon = WinForms.ToolTipIcon.Info, int timeoutMs = 2500)
    {
        try
        {
            _notifyIcon?.ShowBalloonTip(timeoutMs, title, message, icon);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TrayIconManager] Bildirim hatası: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        try
        {
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.ContextMenuStrip?.Dispose();
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
        }
        catch { }
    }
}
