using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Engine;

namespace AscTimetableCS.AI;

public class AIResponse
{
    public string ReplyMessage { get; set; } = string.Empty;
    public bool ActionApplied { get; set; }
    public string? ActionDescription { get; set; }
}

public class GeminiAIService
{
    private readonly HttpClient _httpClient;
    private string? _apiKey = "AQ.Ab8RN6LepL5D3C05l_ibEylEBJoLTPvvSTJtJBbW0YQmDk3GFA";
    public bool IsAiEnabled { get; set; } = true;
    public bool HasApiKey => !string.IsNullOrWhiteSpace(_apiKey);
    public string? ApiKey => _apiKey;

    public GeminiAIService(string? apiKey = null)
    {
        _httpClient = new HttpClient();
        _httpClient.Timeout = TimeSpan.FromSeconds(60);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            _apiKey = apiKey.Trim();
        }
    }

    public void SetApiKey(string? apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || 
            apiKey.Trim().Equals("kapali", StringComparison.OrdinalIgnoreCase) || 
            apiKey.Trim().Equals("iptal", StringComparison.OrdinalIgnoreCase) ||
            apiKey.Trim().Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            _apiKey = null;
            IsAiEnabled = false;
        }
        else
        {
            _apiKey = apiKey.Trim();
            IsAiEnabled = true;
        }
    }

    public async Task<(bool success, string message)> TestConnectionAsync(string? keyToTest = null)
    {
        string key = (keyToTest ?? _apiKey ?? "").Trim();
        if (string.IsNullOrWhiteSpace(key))
        {
            return (false, "API anahtarı boş olamaz.");
        }

        string[] modelsToTry = new[] { "gemini-3.8-flash", "gemini-3.5-flash", "gemini-flash-latest", "gemini-3.5-flash-lite" };
        string lastError = "";

        foreach (var model in modelsToTry)
        {
            try
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(key)}";
                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Headers.Add("x-goog-api-key", key);

                var requestBody = new
                {
                    contents = new[]
                    {
                        new { parts = new[] { new { text = "Test. Tek kelimeyle cevap ver: OK" } } }
                    },
                    generationConfig = new
                    {
                        temperature = 0.2,
                        maxOutputTokens = 120,
                        thinkingConfig = new
                        {
                            thinkingBudget = 0
                        }
                    }
                };

                request.Content = JsonContent.Create(requestBody);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var response = await _httpClient.SendAsync(request, cts.Token);
                if (response.IsSuccessStatusCode)
                {
                    return (true, $"Bağlantı başarılı! ({model} aktif)");
                }
                else
                {
                    var errBody = await response.Content.ReadAsStringAsync();
                    lastError = $"Durum: {response.StatusCode}, {errBody}";
                }
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }
        }

        return (false, $"Bağlantı kurulamadı: {lastError}");
    }

    public async Task<AIResponse> ProcessPromptAsync(string userPrompt, TimetableData data)
    {
        var lower = userPrompt.ToLowerInvariant();

        // 1. Doğrudan kural değiştirme emri verilmişse (örn: 'Ahmet öğretmenin Salı gününü boşalt', 'Halil hocayı sabahçı yap')
        // Önce yerel motorda kuralı uygula, eğer bir değişiklik uygulandıysa sonucu hemen döndür
        bool isActionCommand = (lower.Contains("boş") || lower.Contains("kapat") || lower.Contains("sabah")) &&
                               data.Teachers.Any(t => lower.Contains(t.Name.ToLowerInvariant().Split(' ')[0]));

        if (isActionCommand)
        {
            var actionResult = ProcessLocalIntelligentRule(userPrompt, data);
            if (actionResult.ActionApplied)
            {
                return actionResult;
            }
        }

        // 2. Google Gemini Bulut API'si (Eğer kullanıcı yapay zekayı kapatmadıysa ve anahtar varsa)
        if (IsAiEnabled && HasApiKey)
        {
            try
            {
                return await CallGeminiApiAsync(userPrompt, data);
            }
            catch (Exception ex)
            {
                // İnternet kesintisi, kota dolumu vb. durumlarda ASLA ÇÖKMEZ, yerel analiz motoruna yönlendirir
                var localResult = ProcessLocalIntelligentRule(userPrompt, data);
                localResult.ReplyMessage = $"{localResult.ReplyMessage}\n\n*(Bilgi: Bulut Gemini AI yanıt veremediğinden [{ex.Message}] yerel analiz motoru çalıştı)*";
                return localResult;
            }
        }

        // 3. API anahtarı tanımlanmamışsa veya kullanıcı kapattıysa: Yerel Akıllı Analiz Motoru
        return ProcessLocalIntelligentRule(userPrompt, data);
    }

    private async Task<AIResponse> CallGeminiApiAsync(string userPrompt, TimetableData data)
    {
        var teachersSummary = string.Join("\n", data.Teachers.Select(t =>
            $"- {t.Name} (Branş: {t.Branch}, Kod: {t.ShortCode}): {data.Assignments.Where(a => a.TeacherId == t.Id).Sum(a => a.TotalHours)} saat ders, Tercih Edilen Boş Gün: {t.PreferredFreeDayName}, Kapalı Saat Sayısı: {t.UnavailableSlots.Count}"));

        var classesSummary = string.Join(", ", data.Classes.Select(c => $"{c.Name} ({data.Assignments.Where(a => a.ClassId == c.Id).Sum(a => a.TotalHours)} saat)"));

        var diag = TimetableDiagnosticAnalyzer.Analyze(data);
        string diagSummary = diag.HasIssues
            ? $"Sistemde {diag.Issues.Count} kritik kısıtlama uyarısı var:\n" + string.Join("\n", diag.Issues.Select(i => $"* {i.Title}: {i.Description} (Öneri: {i.Recommendation})"))
            : "Sistemde doğrudan bir kapasite aşımı veya çelişki bulunmuyor.";

        var systemPrompt = $@"Sen Türkiye Milli Eğitim Bakanlığı (MEB) müfredatına, ortaokul idareciliğine ve DagitPro akıllı ders dağıtım sistemine tam hakim, {data.SchoolName} Ders Dağıtım Programının resmi DagitPro Yapay Zeka Danışmanısın.
Okul Bilgileri:
- Okul Adı: {data.SchoolName} ({data.AcademicYear})
- Günlük Ders Saati: {data.Constraints.HoursPerDay} saat, Haftalık Gün: {data.Constraints.DaysPerWeek} gün
- Toplam Ders Ataması: {data.Assignments.Count} adet ({data.Assignments.Sum(a => a.TotalHours)} toplam saat)
- Mevcut Dağıtılmış Hücre: {data.Solution.Count} saat
- Ardışık Boşluk Sınırı: {data.Constraints.MaxConsecutiveGaps} saat
- Teşhis / Çakışma Durumu: {diagSummary}

Öğretmen Kadrosu ve Ders Yükleri:
{teachersSummary}

Sınıflar:
{classesSummary}

Kullanıcı Talimatı / Sorusu:
""{userPrompt}""

Görevin:
1. Okul müdürüne saygılı, samimi, profesyonel ve çözüm odaklı Türkçe cevap ver.
2. Soru öğretmenler veya derslerle ilgiliyse yukarıdaki gerçek verileri kullanarak detaylı, net bilgi ver.
3. Sorun dağıtım yapılamaması veya hata ile ilgiliyse MEB kuralları ve kısıtlamalar açısından müdüre adım adım ne yapması gerektiğini açıkça belirt.
4. Yanıtında gereksiz teknik kod terimleri yerine DagitPro menülerini (Öğretmenler, Sınıflar, Ders Atamaları, Kısıtlar) referans göstererek pratik yönlendirmeler yap.
5. Cevabını tam ve eksiksiz olarak, doğrudan ve net 2-4 pratik madde halinde özetle.";

        string[] modelsToTry = new[] { "gemini-3.8-flash", "gemini-3.5-flash", "gemini-flash-latest", "gemini-3.5-flash-lite" };

        string key = _apiKey!.Trim();
        string lastError = "";

        foreach (var model in modelsToTry)
        {
            // Önce thinkingBudget = 0 ile hızlı ve tam yanıt dene; eğer model bu parametreyi desteklemezse normal dene
            var configurations = new object[]
            {
                new
                {
                    temperature = 0.4,
                    maxOutputTokens = 4096,
                    thinkingConfig = new { thinkingBudget = 0 }
                },
                new
                {
                    temperature = 0.4,
                    maxOutputTokens = 4096
                }
            };

            foreach (var genConfig in configurations)
            {
                try
                {
                    string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(key)}";
                    using var request = new HttpRequestMessage(HttpMethod.Post, url);
                    request.Headers.Add("x-goog-api-key", key);

                    var requestBody = new
                    {
                        contents = new[]
                        {
                            new { parts = new[] { new { text = systemPrompt } } }
                        },
                        generationConfig = genConfig
                    };

                    request.Content = JsonContent.Create(requestBody);

                    var response = await _httpClient.SendAsync(request);
                    if (response.IsSuccessStatusCode)
                    {
                        var json = await response.Content.ReadAsStringAsync();
                        using var doc = JsonDocument.Parse(json);

                        if (doc.RootElement.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0)
                        {
                            var candidate = candidates[0];
                            if (candidate.TryGetProperty("content", out var content) && 
                                content.TryGetProperty("parts", out var parts))
                            {
                                var sbText = new System.Text.StringBuilder();
                                foreach (var part in parts.EnumerateArray())
                                {
                                    if (part.TryGetProperty("thought", out var isThought) && isThought.GetBoolean())
                                    {
                                        continue;
                                    }
                                    if (part.TryGetProperty("text", out var textProp))
                                    {
                                        sbText.Append(textProp.GetString());
                                    }
                                }

                                string fullText = sbText.ToString().Trim();
                                if (!string.IsNullOrWhiteSpace(fullText))
                                {
                                    return new AIResponse
                                    {
                                        ReplyMessage = fullText,
                                        ActionApplied = false,
                                        ActionDescription = $"Gemini AI ({model}) yanıtladı."
                                    };
                                }
                            }
                        }
                    }
                    else
                    {
                        var errBody = await response.Content.ReadAsStringAsync();
                        lastError = $"Status: {response.StatusCode}, Body: {errBody}";
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }
            }
        }

        throw new HttpRequestException($"Gemini API çağrısı başarısız oldu: {lastError}");
    }

    /// <summary>
    /// İnternet veya API anahtarı gerektirmeyen, okul ortamlarında sıfır maliyetle çalışan akıllı Türkçe kural analizcisi
    /// </summary>
    private AIResponse ProcessLocalIntelligentRule(string prompt, TimetableData data)
    {
        var lower = prompt.ToLowerInvariant();

        // 1. ÇAKIŞMA / NEDEN DAĞITILAMADI / HATA / NEREDE NE DEĞİŞİKLİK YAPMALIYIM
        if (lower.Contains("neden") || lower.Contains("çakışma") || lower.Contains("hata") ||
            lower.Contains("dağıt") || lower.Contains("olmuyor") || lower.Contains("yapamıyorum") ||
            lower.Contains("değişiklik") || lower.Contains("şart") || lower.Contains("anlamıyorum") ||
            lower.Contains("açıklama") || lower.Contains("analiz") || lower.Contains("kural") ||
            lower.Contains("çözülmüyor"))
        {
            var diag = TimetableDiagnosticAnalyzer.Analyze(data);
            if (diag.HasIssues)
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("🔍 **OTOMATİK ÇAKIŞMA VE KISITLAMA TEŞHİS RAPORU**");
                sb.AppendLine("━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━");
                sb.AppendLine($"Okul veritabanınız ve kısıtlamalarınız analiz edildi. Dağıtımı engelleyen **{diag.Issues.Count} kritik çelişki** tespit edildi:\n");

                for (int i = 0; i < diag.Issues.Count; i++)
                {
                    var issue = diag.Issues[i];
                    sb.AppendLine($"🔴 **{i + 1}. {issue.Title}**");
                    sb.AppendLine($"• **Neden:** {issue.Description}");
                    sb.AppendLine($"• **👉 Ne Yapmalısınız:** {issue.Recommendation}\n");
                }

                sb.AppendLine("Bu adımları uyguladıktan sonra üst menüdeki **'⚡ Otomatik Dağıt'** butonuna basarak dağıtımı tamamlayabilirsiniz.");

                return new AIResponse
                {
                    ReplyMessage = sb.ToString(),
                    ActionApplied = false
                };
            }
            else
            {
                return new AIResponse
                {
                    ReplyMessage = "✓ **Okul Verileri ve Kısıtlama Analizi:**\n" +
                                   "Öğretmenlerinizin toplam ders yükü ve açık saatleri arasında doğrudan matematiksel bir kapasite aşımı bulunmuyor.\n\n" +
                                   "**Eğer Dağıtım Yapılamıyorsa Olası Nedenler:**\n" +
                                   "1. Birden fazla öğretmenin aynı güne boş gün alması sınıfların programını tıkıyor olabilir (Kısıtlamalardan boş günleri farklı günlere dağıtın).\n" +
                                   "2. Kırmızı ile kapatılan tekil saatler (UnavailableSlots) gevşetilebilir.\n" +
                                   "3. '⚙️ Kısıtlar -> Genel Kurallar' sekmesinde 'Ardışık Boşluk Sınırı' seçeneğini 2 Saat yapmayı deneyebilirsiniz.",
                    ActionApplied = false
                };
            }
        }

        // 2. ÖĞRETMEN SORGULARI VEYA KURAL DEĞİŞİKLİKLERİ
        foreach (var teacher in data.Teachers)
        {
            var teacherNameLower = teacher.Name.ToLowerInvariant();
            var firstName = teacherNameLower.Split(' ')[0];

            if (lower.Contains(firstName) || lower.Contains(teacherNameLower))
            {
                // Boş gün kapatma/açma emri
                for (int d = 0; d < TimeSlot.DayNames.Length; d++)
                {
                    var dayName = TimeSlot.DayNames[d].ToLowerInvariant();
                    if (lower.Contains(dayName) && (lower.Contains("boş") || lower.Contains("gelmesin") || lower.Contains("kapat") || lower.Contains("ders verme")))
                    {
                        teacher.PreferredFreeDay = d;
                        return new AIResponse
                        {
                            ReplyMessage = $"Sayın İdarecim, **{teacher.Name}** için **{TimeSlot.DayNames[d]}** günü boş gün olarak ayarlandı. Dağıtım motoru bu güne kesinlikle ders atamayacaktır.",
                            ActionApplied = true,
                            ActionDescription = $"{teacher.Name} - {TimeSlot.DayNames[d]} günü boş gün yapıldı."
                        };
                    }
                }

                // Sabahçı Kuralı
                if (lower.Contains("sabah") || lower.Contains("ilk saat"))
                {
                    for (int d = 0; d < data.Constraints.DaysPerWeek; d++)
                    {
                        for (int h = 4; h < data.Constraints.HoursPerDay; h++)
                        {
                            if (!teacher.UnavailableSlots.Any(s => s.Day == d && s.Hour == h))
                                teacher.UnavailableSlots.Add(new TimeSlot(d, h));
                        }
                    }

                    return new AIResponse
                    {
                        ReplyMessage = $"Sayın İdarecim, **{teacher.Name}** öğretmenin tüm günlerde öğleden sonraki saatleri kapatıldı. Dersleri sabah saatlerine atanacaktır.",
                        ActionApplied = true,
                        ActionDescription = $"{teacher.Name} sabahçı olarak ayarlandı."
                    };
                }

                // Sadece öğretmenin durumunu sorduysa:
                int tHours = data.Assignments.Where(a => a.TeacherId == teacher.Id).Sum(a => a.TotalHours);
                var assignedClasses = string.Join(", ", data.Assignments.Where(a => a.TeacherId == teacher.Id).Select(a => $"{a.ClassName} ({a.SubjectName})").Distinct());
                int closedCount = teacher.UnavailableSlots.Count + (teacher.PreferredFreeDay >= 0 ? data.Constraints.HoursPerDay : 0);
                int openCount = (data.Constraints.DaysPerWeek * data.Constraints.HoursPerDay) - closedCount;

                return new AIResponse
                {
                    ReplyMessage = $"👨‍🏫 **{teacher.Name} ({teacher.Branch}) Bilgileri:**\n" +
                                   $"• **Toplam Haftalık Ders:** {tHours} saat\n" +
                                   $"• **Girdiği Dersler:** {assignedClasses}\n" +
                                   $"• **Boş Gün Tercihi:** {teacher.PreferredFreeDayName}\n" +
                                   $"• **Müsaitlik Durumu:** {openCount} saat açık, {closedCount} saat kapalı\n" +
                                   $"• **Günlük Max Ders Sınırı:** {teacher.MaxHoursPerDay} saat\n" +
                                   (tHours > openCount ? $"\n⚠️ **DİKKAT: Ders saati ({tHours}), açık saatlerinden ({openCount}) fazladır! Kapalı saatlerini açmalısınız.**" : "\n✓ Ders yükü kapasite sınırları içerisindedir."),
                    ActionApplied = false
                };
            }
        }

        // 3. ARDIŞIK BOŞLUK KURALI SORGUSU
        if (lower.Contains("ardışık") || lower.Contains("boşluk") || lower.Contains("peş peşe") || lower.Contains("pencere"))
        {
            return new AIResponse
            {
                ReplyMessage = $"Sistemde **'Ardışık Boşluk Sınırı = 1 Saat'** kuralı aktiftir. Öğretmenlerimize gün içinde 1 saatlik tek boşluklar verilebilir ancak **asla peş peşe 2 saat boşluk oluşmaz.** İsterseniz bunu '⚙️ Kısıtlar' menüsünden 2 saate çıkarabilir veya tamamen sıfırlayabilirsiniz.",
                ActionApplied = false
            };
        }

        // Genel AI Selamlama ve Yardım
        return new AIResponse
        {
            ReplyMessage = $"Merhaba Sayın Müdürüm! DagitPro Yapay Zeka Asistanı hizmetinizde. Bana şunları sorabilir veya talimat verebilirsiniz:\n" +
                           $"• *'Program neden dağıtılamadı?'*\n" +
                           $"• *'Nerede ne değişiklik yapmalıyım?'*\n" +
                           $"• *'Sevcan hocanın dersleri ve durumu nedir?'*\n" +
                           $"• *'Ahmet öğretmenin Salı gününü boşalt'*\n" +
                           $"• *'Halil hocayı sabahçı yap'*",
            ActionApplied = false
        };
    }
}

