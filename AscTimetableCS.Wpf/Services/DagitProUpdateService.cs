using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using AscTimetableCS.Wpf.Views;

namespace AscTimetableCS.Wpf.Services
{
    public static class DagitProUpdateService
    {
        public static readonly string CurrentVersion = GetCurrentVersion();
        public static readonly string CurrentVersionDisplay = "v" + CurrentVersion;
        public const string RepoOwner = "irf4nal";
        public const string RepoName = "dagitproguncel";
        public const string TargetExeName = "DagitPro.exe";

        private static string GetCurrentVersion()
        {
            try
            {
                var ver = typeof(DagitProUpdateService).Assembly.GetName().Version;
                if (ver != null)
                {
                    return $"{ver.Major}.{ver.Minor}.{ver.Build}";
                }
            }
            catch { }
            return "1.0.0";
        }

        public class GitHubReleaseInfo
        {
            public string TagName { get; set; } = "";
            public string Name { get; set; } = "";
            public string Body { get; set; } = "";
            public string DownloadUrl { get; set; } = "";
            public long AssetSize { get; set; }
            public string AssetName { get; set; } = "";
            public bool IsNewer { get; set; }
        }

        public static async Task<GitHubReleaseInfo?> GetLatestReleaseAsync()
        {
            try
            {
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("DagitPro-Updater/1.0");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github.v3+json");

                string url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
                var response = await client.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                string json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string tagName = root.TryGetProperty("tag_name", out var tagElem) ? tagElem.GetString() ?? "" : "";
                string name = root.TryGetProperty("name", out var nameElem) ? nameElem.GetString() ?? "" : "";
                string body = root.TryGetProperty("body", out var bodyElem) ? bodyElem.GetString() ?? "" : "";

                string downloadUrl = "";
                long assetSize = 0;
                string assetName = "";

                if (root.TryGetProperty("assets", out var assetsElem) && assetsElem.ValueKind == JsonValueKind.Array)
                {
                    // Önce tam eşleşen exe adını ara
                    foreach (var asset in assetsElem.EnumerateArray())
                    {
                        string aName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                        if (string.Equals(aName, TargetExeName, StringComparison.OrdinalIgnoreCase))
                        {
                            assetName = aName;
                            downloadUrl = asset.TryGetProperty("browser_download_url", out var dl) ? dl.GetString() ?? "" : "";
                            assetSize = asset.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0;
                            break;
                        }
                    }

                    // Bulunamazsa herhangi bir .exe dosyasını al
                    if (string.IsNullOrEmpty(downloadUrl))
                    {
                        foreach (var asset in assetsElem.EnumerateArray())
                        {
                            string aName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                            if (aName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                            {
                                assetName = aName;
                                downloadUrl = asset.TryGetProperty("browser_download_url", out var dl) ? dl.GetString() ?? "" : "";
                                assetSize = asset.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0;
                                break;
                            }
                        }
                    }
                }

                return new GitHubReleaseInfo
                {
                    TagName = tagName,
                    Name = name,
                    Body = body,
                    DownloadUrl = downloadUrl,
                    AssetSize = assetSize,
                    AssetName = assetName,
                    IsNewer = IsNewerVersion(tagName, CurrentVersion)
                };
            }
            catch
            {
                return null;
            }
        }

        public static bool IsNewerVersion(string remoteTag, string localVersion)
        {
            try
            {
                string cleanRemote = CleanVersionString(remoteTag);
                string cleanLocal = CleanVersionString(localVersion);

                if (Version.TryParse(cleanRemote, out var vRemote) && Version.TryParse(cleanLocal, out var vLocal))
                {
                    return vRemote > vLocal;
                }

                return !string.Equals(cleanRemote, cleanLocal, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string CleanVersionString(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return "0.0.0";
            string clean = version.Trim().TrimStart('v', 'V', ' ');
            var parts = clean.Split('.');
            if (parts.Length == 1) return $"{parts[0]}.0.0";
            if (parts.Length == 2) return $"{parts[0]}.{parts[1]}.0";
            return clean;
        }

        public static bool IsUpdateInProgress { get; set; } = false;

        public static async Task<bool> CheckForUpdatesAsync(Window? owner, bool isManual, bool isStandalone = true)
        {
            if (!isStandalone)
            {
                if (isManual)
                {
                    ModernMessageBox.Show(
                        $"DagitPro modülü, Okul Yönetici Uygulaması ile entegre çalışmaktadır.\n\n" +
                        $"Tüm sistemi ve ders dağıtım modülünü en son sürüme güncellemek için ana menüdeki Güncelleme seçeneğini kullanabilirsiniz.\n\n" +
                        $"Mevcut Entegre Modül Sürümü: {CurrentVersionDisplay}",
                        "Ders Dağıtım Modülü", MessageBoxButton.OK, MessageBoxImage.Information, owner);
                }
                return false;
            }

            try
            {
                var release = await GetLatestReleaseAsync();
                if (release == null)
                {
                    if (isManual)
                    {
                        ModernMessageBox.Show("Güncelleme sunucusuna bağlanılamadı. Lütfen internet bağlantınızı kontrol edip tekrar deneyiniz.", "Bağlantı Hatası", MessageBoxButton.OK, MessageBoxImage.Warning, owner);
                    }
                    return false;
                }

                if (release.IsNewer && !string.IsNullOrEmpty(release.DownloadUrl))
                {
                    IsUpdateInProgress = true;
                    try
                    {
                        string notes = string.IsNullOrWhiteSpace(release.Body) ? "Bu sürüm için detaylı not belirtilmemiş." : release.Body.Trim();
                        string msg = $"DagitPro için yeni bir sürüm yayınlandı!\n\n" +
                                     $"📌 Mevcut Sürümünüz: {CurrentVersionDisplay}\n" +
                                     $"🚀 Yeni Sürüm: {release.TagName}\n\n" +
                                     $"📝 Yenilikler ve Değişiklikler:\n{notes}\n\n" +
                                     $"Yeni sürümü şimdi indirip güncellemek istiyor musunuz?";

                        var result = ModernMessageBox.Show(msg, "🚀 Yeni Güncelleme Bulundu!", MessageBoxButton.YesNo, MessageBoxImage.Question, owner);
                        if (result == MessageBoxResult.Yes)
                        {
                            var progressWin = new DagitProUpdateProgressWindow(release.DownloadUrl, release.AssetName, release.TagName, release.AssetSize);
                            if (owner != null) progressWin.Owner = owner;
                            progressWin.ShowDialog();
                        }
                    }
                    finally
                    {
                        IsUpdateInProgress = false;
                    }
                    return true;
                }
                else
                {
                    if (isManual)
                    {
                        ModernMessageBox.Show($"Tebrikler! DagitPro günceldir.\n\nMevcut Sürüm: {CurrentVersionDisplay}", "Program Güncel", MessageBoxButton.OK, MessageBoxImage.Information, owner);
                    }
                    return false;
                }
            }
            catch (Exception ex)
            {
                IsUpdateInProgress = false;
                if (isManual)
                {
                    ModernMessageBox.Show($"Güncelleme kontrolü sırasında beklenmedik bir hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error, owner);
                }
                return false;
            }
        }
    }
}
