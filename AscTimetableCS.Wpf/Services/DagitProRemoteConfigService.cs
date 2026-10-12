using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace AscTimetableCS.Wpf.Services
{
    public static class DagitProRemoteConfigService
    {
        public const string ConfigUrlMain = "https://raw.githubusercontent.com/irf4nal/dagitproguncel/main/dagitpro_config.json";
        public const string ConfigUrlMaster = "https://raw.githubusercontent.com/irf4nal/dagitproguncel/master/dagitpro_config.json";

        private static bool? _cachedAiEnabled = null;
        private static string? _cachedDisabledMessage = null;
        private static DateTime _lastCheckTime = DateTime.MinValue;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

        public static async Task<(bool isEnabled, string message)> CheckAiStatusAsync(bool forceRefresh = false)
        {
            if (!forceRefresh && _cachedAiEnabled.HasValue && (DateTime.UtcNow - _lastCheckTime) < CacheDuration)
            {
                return (_cachedAiEnabled.Value, _cachedDisabledMessage ?? "Yapay zeka (AI) özelliği yapımcı tarafından pasif hale getirilmiştir.");
            }

            try
            {
                using var client = new HttpClient();
                client.Timeout = TimeSpan.FromSeconds(5);
                client.DefaultRequestHeaders.Add("Cache-Control", "no-cache");
                client.DefaultRequestHeaders.Add("Pragma", "no-cache");
                client.DefaultRequestHeaders.UserAgent.ParseAdd("DagitPro-ConfigChecker/1.0");

                long timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                string url = $"{ConfigUrlMain}?t={timestamp}";
                var response = await client.GetAsync(url);
                if (!response.IsSuccessStatusCode)
                {
                    string urlMaster = $"{ConfigUrlMaster}?t={timestamp}";
                    response = await client.GetAsync(urlMaster);
                }

                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(json);
                    var root = doc.RootElement;

                    bool enabled = true;
                    if (root.TryGetProperty("ai_enabled", out var prop))
                    {
                        if (prop.ValueKind == JsonValueKind.True || prop.ValueKind == JsonValueKind.False)
                            enabled = prop.GetBoolean();
                        else if (prop.ValueKind == JsonValueKind.String && bool.TryParse(prop.GetString(), out var parsedBool))
                            enabled = parsedBool;
                    }

                    string msg = "Yapay zeka (AI) özelliği yapımcı tarafından pasif hale getirilmiştir.";
                    if (root.TryGetProperty("ai_disabled_message", out var msgProp) && msgProp.ValueKind == JsonValueKind.String)
                    {
                        string? m = msgProp.GetString();
                        if (!string.IsNullOrWhiteSpace(m)) msg = m.Trim();
                    }

                    _cachedAiEnabled = enabled;
                    _cachedDisabledMessage = msg;
                    _lastCheckTime = DateTime.UtcNow;

                    return (enabled, msg);
                }
            }
            catch
            {
                // Bağlantı hatası veya zaman aşımı
            }

            if (_cachedAiEnabled.HasValue)
            {
                return (_cachedAiEnabled.Value, _cachedDisabledMessage ?? "Yapay zeka (AI) özelliği yapımcı tarafından pasif hale getirilmiştir.");
            }

            // Dosyaya erişilemiyorsa veya henüz yüklenmemişse varsayılan olarak açık tut
            return (true, "");
        }
    }
}
