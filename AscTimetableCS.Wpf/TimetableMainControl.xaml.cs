using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AscTimetableCS.AI;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Core.Services;
using AscTimetableCS.Engine;
using AscTimetableCS.Wpf.Views;

namespace AscTimetableCS.Wpf;

public partial class TimetableMainControl : UserControl
{
    public bool IsStandalone { get; set; } = false;
    public static Func<bool>? PermissionCheck { get; set; }
    public static Action<TimetableData>? OnExportToDailyTrackRequested { get; set; }
    private Window? GetParentWindow() => Window.GetWindow(this) ?? Application.Current.MainWindow;
    private TimetableData _data = TimetableData.CreateSampleData();
    private readonly TimetableSolver _solver = new();
    private readonly GeminiAIService _aiService = new();
    private bool _isClassView = true;
    private string _selectedEntityName = "5/A";
    private bool _isInitialized = false;
    private string _activeProjectFilePath = Services.FileManager.GetDefaultProjectFilePath();
    private string? _preSolveSnapshotJson = null;
    private readonly ScheduleHistoryManager _history = new();
    private Point _dragStartPoint;
    private ScheduleCell? _draggedCell;
    private readonly System.Windows.Threading.DispatcherTimer _autoSaveTimer = new();
    private Services.TrayIconManager? _trayManager;
    private bool _isExplicitExit = false;

    private static readonly Dictionary<string, Brush> _brushCache = new();
    private static Brush GetCachedBrush(string? hex, Brush fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        if (_brushCache.TryGetValue(hex, out var brush)) return brush;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var b = new SolidColorBrush(color);
            b.Freeze();
            _brushCache[hex] = b;
            return b;
        }
        catch
        {
            return fallback;
        }
    }

    public TimetableMainControl()
    {
        InitializeComponent();
        _history.HistoryChanged += (s, e) => UpdateUndoRedoUI();
        Loaded += MainWindow_Loaded;
        InitializeTrayIcon();

        // Arka planda her 2 dakikada bir otomatik sessiz güvenlik yedeği (Auto-Save)
        _autoSaveTimer.Interval = TimeSpan.FromMinutes(2);
        _autoSaveTimer.Tick += (s, e) =>
        {
            if (_data != null && _data.Teachers.Count > 0)
            {
                AutoSaveRecoveryService.SaveAutoSave(_data);
            }
        };
        _autoSaveTimer.Start();
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_isInitialized) return;
        _isInitialized = true;
        InitializeTrayIcon();
        LoadApiKey();
        LoadDefaultSchoolData();
        UpdateSchoolInfoUI();
        RefreshEntityList();
        BuildTimetableGrid();
        UpdateAssignedLessonsPanel();

        if (IsStandalone)
        {
            _ = Task.Run(async () =>
            {
                _ = Services.DagitProRemoteConfigService.CheckAiStatusAsync(forceRefresh: true);
                await Task.Delay(3500);
                await Dispatcher.InvokeAsync(() => Services.DagitProUpdateService.CheckForUpdatesAsync(GetParentWindow(), isManual: false, isStandalone: true));
            });
        }
    }

    private void CheckAutoSaveRecovery()
    {
        // Kullanıcı talebi üzerine beklenmeyen kapanma / kurtarma uyarı penceresi kaldırıldı.
    }

    private void UpdateSchoolInfoUI()
    {
        if (_data == null) return;
        string schoolName = string.IsNullOrWhiteSpace(_data.SchoolInfo?.Name) ? _data.SchoolName : _data.SchoolInfo.Name;
        string academicYear = string.IsNullOrWhiteSpace(_data.SchoolInfo?.AcademicYear) ? _data.AcademicYear : _data.SchoolInfo.AcademicYear;
        string term = string.IsNullOrWhiteSpace(_data.SchoolInfo?.Term) ? "1. Dönem" : _data.SchoolInfo.Term;

        var parentWin = GetParentWindow();
        if (parentWin != null && IsStandalone) parentWin.Title = $"DagitPro - {schoolName} ({academicYear} {term})";
        if (TxtHeaderSchoolName != null) TxtHeaderSchoolName.Text = schoolName;
        if (TxtHeaderAcademicYear != null) TxtHeaderAcademicYear.Text = $"{academicYear} • {term}";
        if (TxtHeaderProfileTag != null)
        {
            string pName = System.IO.Path.GetFileName(_activeProjectFilePath);
            if (string.IsNullOrWhiteSpace(pName)) pName = Services.ProfileManager.GetActiveProfileFileName();
            TxtHeaderProfileTag.Text = pName;
        }

        PopulateHeaderProfiles();
    }

    private bool _isPopulatingHeaderProfiles = false;
    private void PopulateHeaderProfiles()
    {
        if (CmbHeaderProfiles == null) return;
        _isPopulatingHeaderProfiles = true;
        try
        {
            var profiles = Services.ProfileManager.GetProfiles();
            CmbHeaderProfiles.ItemsSource = profiles;

            string curFile = System.IO.Path.GetFileName(_activeProjectFilePath);
            var current = profiles.FirstOrDefault(p => p.FileName.Equals(curFile, StringComparison.OrdinalIgnoreCase))
                          ?? profiles.FirstOrDefault(p => p.IsActive)
                          ?? profiles.FirstOrDefault();

            if (current != null)
            {
                CmbHeaderProfiles.SelectedItem = current;
            }
        }
        finally
        {
            _isPopulatingHeaderProfiles = false;
        }
    }

    private void CmbHeaderProfiles_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isPopulatingHeaderProfiles) return;
        if (CmbHeaderProfiles.SelectedItem is Services.SchoolProfileInfo selected)
        {
            if (!string.Equals(selected.FilePath, _activeProjectFilePath, StringComparison.OrdinalIgnoreCase))
            {
                SwitchToProfile(selected.FilePath);
            }
        }
    }

    public void SwitchToProfile(string filePath, TimetableData? preloadedData = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !System.IO.File.Exists(filePath)) return;

        try
        {
            // 1. Mevcut profildeki değişiklikleri sessizce kaydet
            if (_data != null && !string.IsNullOrEmpty(_activeProjectFilePath) 
                && !string.Equals(_activeProjectFilePath, filePath, StringComparison.OrdinalIgnoreCase))
            {
                SaveCurrentProject(showNotification: false);
            }

            // 2. Yeni profil verisini yükle
            TimetableData? loaded = preloadedData ?? Services.FileManager.LoadProject(filePath);
            if (loaded == null) return;

            _data = loaded;
            _activeProjectFilePath = filePath;
            Services.ProfileManager.SetActiveProfile(System.IO.Path.GetFileName(filePath));

            _history.Clear();

            if (_data.Classes.Count > 0)
                _selectedEntityName = _data.Classes[0].Name;
            else if (_data.Teachers.Count > 0)
                _selectedEntityName = _data.Teachers[0].Name;
            else
                _selectedEntityName = "";

            UpdateSchoolInfoUI();
            RefreshEntityList();
            RenderTimetable();
            UpdateAssignedLessonsPanel();

            TxtStatus.Text = $"✓ '{_data.SchoolName}' okul profiline geçildi ({System.IO.Path.GetFileName(_activeProjectFilePath)}).";
            AddAiMessage($"Okul profili aktif edildi:\n• Okul: {_data.SchoolName}\n• Dosya: {System.IO.Path.GetFileName(_activeProjectFilePath)}\n• Müdür: {_data.SchoolInfo.PrincipalName}\n• Dönem: {_data.SchoolInfo.AcademicYear} {_data.SchoolInfo.Term}\n• {_data.Teachers.Count} Öğretmen, {_data.Classes.Count} Sınıf, {_data.Assignments.Count} Ders Ataması");
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Profil değiştirilirken hata oluştu:\n{ex.Message}", "Hata", GetParentWindow());
        }
    }

    private void LoadDefaultSchoolData()
    {
        try
        {
            string docsDir = Services.FileManager.GetDefaultDocumentsDirectory();
            string activeFileName = Services.ProfileManager.GetActiveProfileFileName();
            string jsonPath = System.IO.Path.Combine(docsDir, activeFileName);

            // 1. Eğer belirlenen aktif profil dosyası yoksa:
            if (!System.IO.File.Exists(jsonPath))
            {
                // A. Masaüstünde bu dosya var mı kontrol et (kullanıcı masaüstünden açtığı profiller için)
                string desktopPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), activeFileName);
                if (System.IO.File.Exists(desktopPath))
                {
                    string targetDocsJson = System.IO.Path.Combine(docsDir, activeFileName);
                    try
                    {
                        System.IO.File.Copy(desktopPath, targetDocsJson, overwrite: false);
                        jsonPath = targetDocsJson;
                        Services.ProfileManager.SetActiveProfile(activeFileName);
                    }
                    catch { }
                }
            }

            if (!System.IO.File.Exists(jsonPath))
            {
                // B. Klasördeki diğer json dosyalarına bak
                var otherFiles = System.IO.Directory.GetFiles(docsDir, "*.json")
                    .Where(f => !System.IO.Path.GetFileName(f).Equals("appsettings.json", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (otherFiles.Count > 0)
                {
                    jsonPath = otherFiles[0];
                    Services.ProfileManager.SetActiveProfile(System.IO.Path.GetFileName(jsonPath));
                }
                else
                {
                    // B. Eski Belgelerim\DagitPro klasöründe proje var mı kontrol et (Mevcut çalışmayı korumak için)
                    string oldDocsDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DagitPro");
                    if (System.IO.Directory.Exists(oldDocsDir))
                    {
                        var oldFiles = System.IO.Directory.GetFiles(oldDocsDir, "*.json")
                            .Where(f => !System.IO.Path.GetFileName(f).Equals("appsettings.json", StringComparison.OrdinalIgnoreCase))
                            .Select(f => new System.IO.FileInfo(f))
                            .OrderByDescending(fi => fi.LastWriteTime)
                            .ToList();

                        if (oldFiles.Any())
                        {
                            string sourceFile = oldFiles.First().FullName;
                            string destFile = System.IO.Path.Combine(docsDir, System.IO.Path.GetFileName(sourceFile));
                            try
                            {
                                System.IO.File.Copy(sourceFile, destFile, overwrite: false);
                                jsonPath = destFile;
                                Services.ProfileManager.SetActiveProfile(System.IO.Path.GetFileName(destFile));
                            }
                            catch { }
                        }
                    }

                    // C. Uygulama dizinindeki veya çalışma dizinindeki Yanikagil_Ortaokulu.json dosyasını kopyala
                    if (string.IsNullOrEmpty(jsonPath) || !System.IO.File.Exists(jsonPath))
                    {
                        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                        string appJson = System.IO.Path.Combine(baseDir, "Yanikagil_Ortaokulu.json");
                        if (!System.IO.File.Exists(appJson))
                        {
                            appJson = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Yanikagil_Ortaokulu.json");
                        }

                        if (System.IO.File.Exists(appJson))
                        {
                            string targetDocsJson = System.IO.Path.Combine(docsDir, "Yanikagil_Ortaokulu.json");
                            try
                            {
                                System.IO.File.Copy(appJson, targetDocsJson, overwrite: false);
                                jsonPath = targetDocsJson;
                                Services.ProfileManager.SetActiveProfile("Yanikagil_Ortaokulu.json");
                            }
                            catch
                            {
                                jsonPath = appJson;
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(jsonPath) && System.IO.File.Exists(jsonPath))
            {
                var loaded = Services.FileManager.LoadProject(jsonPath);
                if (loaded != null)
                {
                    _data = loaded;
                    _activeProjectFilePath = jsonPath;
                    Services.ProfileManager.SetActiveProfile(System.IO.Path.GetFileName(jsonPath));
                    UpdateSchoolInfoUI();
                    if (_data.Classes.Count > 0) _selectedEntityName = _data.Classes[0].Name;
                    TxtStatus.Text = $"✓ {_data.SchoolName} verileri yüklendi ({_data.Assignments.Count} ders, {_data.Solution.Count} program hücresi).";
                    AddAiMessage($"Merhaba İrfan Hocam! {_data.SchoolName} ders programı veritabanı başarıyla yüklendi.\n• {_data.Teachers.Count} Öğretmen\n• {_data.Classes.Count} Sınıf\n• {_data.Solution.Count} Saatlik Dağıtım hazır.\n📂 Aktif Profil: {System.IO.Path.GetFileName(_activeProjectFilePath)}\nYaptığınız tüm değişiklikler doğrudan bu profile kaydedilir.");
                    return;
                }
            }
        }
        catch { }

        _activeProjectFilePath = Services.ProfileManager.GetActiveProfileFilePath();
        AddAiMessage("Merhaba Sayın Müdürüm! Ben DagitPro Yapay Zeka Asistanınızım. Ders programı kurallarını doğal dille bana söyleyebilir, çakışmaları analiz ettirebilir veya aşağıdaki hızlı komutları kullanabilirsiniz.");
    }

    private void LoadApiKey()
    {
        try
        {
            // 1. Öncelik: Belgelerim\DagitPro\appsettings.json
            string docsSettings = Services.FileManager.GetSettingsFilePath();
            string path = docsSettings;

            if (!System.IO.File.Exists(path))
            {
                // 2. Uygulama (.exe) yanındaki appsettings.json
                string exeSettings = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");
                if (System.IO.File.Exists(exeSettings))
                {
                    path = exeSettings;
                    try { System.IO.File.Copy(exeSettings, docsSettings, overwrite: false); } catch { }
                }
                else
                {
                    string currentSettings = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "appsettings.json");
                    if (System.IO.File.Exists(currentSettings))
                    {
                        path = currentSettings;
                    }
                }
            }

            if (System.IO.File.Exists(path))
            {
                string json = System.IO.File.ReadAllText(path);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("IsAiEnabled", out var enabledProp))
                {
                    _aiService.IsAiEnabled = enabledProp.GetBoolean();
                }

                if (doc.RootElement.TryGetProperty("GeminiApiKey", out var keyProp))
                {
                    string? key = keyProp.GetString();
                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        _aiService.SetApiKey(key);
                    }
                }
            }

            UpdateAiStatusHeader();
        }
        catch { }
    }

    private void UpdateAiStatusHeader()
    {
        if (TxtAiStatusHeader != null)
        {
            if (_aiService.IsAiEnabled && _aiService.HasApiKey)
            {
                TxtAiStatusHeader.Text = "Gemini Flash (Bulut AI Aktif)";
            }
            else if (!_aiService.IsAiEnabled)
            {
                TxtAiStatusHeader.Text = "Yapay Zeka Kapalı (Yerel Motor)";
            }
            else
            {
                TxtAiStatusHeader.Text = "Yerel Akıllı Analiz Motoru";
            }
        }
    }

    private void BtnAiConfig_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.AiSettingsDialog(_aiService) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            UpdateAiStatusHeader();
            if (_aiService.IsAiEnabled && _aiService.HasApiKey)
            {
                TxtStatus.Text = "✓ Gemini AI Bulut Motoru yapılandırıldı ve aktif edildi.";
            }
            else
            {
                TxtStatus.Text = "✓ Yapay Zeka ayarları güncellendi (Yerel analiz devrede).";
            }
        }
    }

    private void TxtSearchEntity_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshEntityList();
    }

    private void BtnClearSearch_Click(object sender, RoutedEventArgs e)
    {
        if (TxtSearchEntity != null)
        {
            TxtSearchEntity.Clear();
            RefreshEntityList();
        }
    }

    private void RefreshEntityList()
    {
        if (LstEntities == null) return;
        LstEntities.Items.Clear();

        string query = TxtSearchEntity?.Text.Trim() ?? "";
        bool hasFilter = !string.IsNullOrWhiteSpace(query);
        if (BtnClearSearch != null)
            BtnClearSearch.Visibility = hasFilter ? Visibility.Visible : Visibility.Collapsed;

        if (_isClassView)
        {
            foreach (var c in _data.Classes)
            {
                if (!hasFilter || c.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                    LstEntities.Items.Add(c.Name);
            }
        }
        else
        {
            foreach (var t in _data.Teachers)
            {
                if (!hasFilter || t.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) || t.Branch.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                    LstEntities.Items.Add(t.Name);
            }
        }

        if (LstEntities.Items.Count > 0)
        {
            LstEntities.SelectedIndex = 0;
            _selectedEntityName = LstEntities.SelectedItem?.ToString() ?? "";
        }
    }

    private void ViewMode_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || RbClasses == null || RbTeachers == null || LstEntities == null) return;

        _isClassView = RbClasses.IsChecked == true;
        RefreshEntityList();
        RenderTimetable();
        UpdateAssignedLessonsPanel();
    }

    private void LstEntities_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || LstEntities?.SelectedItem == null || TxtSelectedTitle == null) return;

        _selectedEntityName = LstEntities.SelectedItem.ToString() ?? "";
        TxtSelectedTitle.Text = _isClassView ? $"{_selectedEntityName} Sınıfı" : $"{_selectedEntityName} (Öğretmen)";
        RenderTimetable();
        UpdateAssignedLessonsPanel();
    }

    private void LstEntities_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstEntities?.SelectedItem == null)
            return;

        var selectedName = LstEntities.SelectedItem as string;
        if (string.IsNullOrEmpty(selectedName))
            return;

        var parentWindow = Window.GetWindow(this);

        if (_isClassView)
        {
            var schoolClass = _data?.Classes?.FirstOrDefault(c => c.Name == selectedName);
            if (schoolClass == null)
                return;

            var dialog = new Views.ClassScheduleDialog(_data, schoolClass);
            if (parentWindow != null)
                dialog.Owner = parentWindow;
            dialog.ShowDialog();

            RenderTimetable();
            SaveCurrentProject(showNotification: false);
        }
        else
        {
            var teacher = _data?.Teachers?.FirstOrDefault(t => t.Name == selectedName);
            if (teacher == null)
                return;

            var dialog = new Views.TeacherScheduleDialog(_data, teacher);
            if (parentWindow != null)
                dialog.Owner = parentWindow;
            dialog.ShowDialog();

            RenderTimetable();
            SaveCurrentProject(showNotification: false);
        }
    }

    private int GetDisplayedDaysCount()
    {
        int count = _data.Constraints.DaysPerWeek;
        if (_data.CourseSettings != null && _data.CourseSettings.Enabled)
        {
            if (_data.CourseSettings.ActiveDays.Contains(6) || _data.Courses.Any(c => c.Day == 6))
                count = Math.Max(count, 7);
            else if (_data.CourseSettings.ActiveDays.Contains(5) || _data.Courses.Any(c => c.Day == 5))
                count = Math.Max(count, 6);
        }
        return count;
    }

    private void BuildTimetableGrid()
    {
        if (TimetableGrid == null) return;
        TimetableGrid.ColumnDefinitions.Clear();
        TimetableGrid.RowDefinitions.Clear();

        int totalDays = GetDisplayedDaysCount();

        // 1 Saat Başlığı Sütunu + Gün Sütunları
        TimetableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        for (int d = 0; d < totalDays; d++)
        {
            TimetableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        // 1 Gün Başlığı Satırı + Normal Ders Saati Satırları
        TimetableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
        {
            TimetableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        // Varsa Kurs Satırları (Normal saatlerin altında Kurs 1. Ders, Kurs 2. Ders...)
        if (_data.CourseSettings != null && _data.CourseSettings.Enabled && _data.CourseSettings.HoursPerDay > 0)
        {
            for (int ch = 0; ch < _data.CourseSettings.HoursPerDay; ch++)
            {
                TimetableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            }
        }

        RenderTimetable();
    }

    private void RenderTimetable()
    {
        if (!_isInitialized || TimetableGrid == null) return;
        TimetableGrid.Children.Clear();

        int totalDays = GetDisplayedDaysCount();

        // O(1) Çizelge Hücre Eşleştirme Sözlüğü (Performans İyileştirmesi)
        var currentClass = _isClassView ? _data.Classes.FirstOrDefault(c => c.Name == _selectedEntityName) : null;
        var currentTeacher = !_isClassView ? _data.Teachers.FirstOrDefault(t => t.Name == _selectedEntityName) : null;

        var cellLookup = new Dictionary<(int Day, int Hour), ScheduleCell>();
        if (_data.Solution != null && _data.Solution.Count > 0)
        {
            foreach (var sc in _data.Solution)
            {
                bool match = false;
                if (_isClassView)
                {
                    match = (currentClass != null && sc.ClassId == currentClass.Id)
                         || string.Equals(sc.ClassName, _selectedEntityName, StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    match = (currentTeacher != null && !string.IsNullOrEmpty(sc.TeacherId) && sc.TeacherId == currentTeacher.Id)
                         || string.Equals(sc.TeacherName, _selectedEntityName, StringComparison.OrdinalIgnoreCase);
                }
                if (match)
                {
                    cellLookup[(sc.Day, sc.Hour)] = sc;
                }
            }
        }

        // 1. GÜN BAŞLIKLARI (ÜST SATIR)
        var cornerHeader = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = "Saat / Gün",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139))
            }
        };
        Grid.SetRow(cornerHeader, 0);
        Grid.SetColumn(cornerHeader, 0);
        TimetableGrid.Children.Add(cornerHeader);

        for (int d = 0; d < totalDays; d++)
        {
            var dayHeader = new Border
            {
                Background = new SolidColorBrush(d >= 5 ? Color.FromRgb(245, 243, 255) : Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = TimeSlot.DayNames[d].ToUpperInvariant(),
                    FontWeight = FontWeights.Bold,
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(d >= 5 ? Color.FromRgb(109, 40, 217) : Color.FromRgb(30, 41, 59))
                }
            };
            Grid.SetRow(dayHeader, 0);
            Grid.SetColumn(dayHeader, d + 1);
            TimetableGrid.Children.Add(dayHeader);
        }

        // 2. DERS SAATİ BAŞLIKLARI (SOL SÜTUN)
        for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
        {
            var hourHeader = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = $"{h + 1}. Ders", FontWeight = FontWeights.Bold, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)), HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = GetHourTime(h), FontSize = 9, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            Grid.SetRow(hourHeader, h + 1);
            Grid.SetColumn(hourHeader, 0);
            TimetableGrid.Children.Add(hourHeader);
        }

        // 3. DERS HÜCRELERİ (aSc Tarzı Renkli Kartlar)
        for (int d = 0; d < totalDays; d++)
        {
            for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
            {
                if (d >= _data.Constraints.DaysPerWeek)
                {
                    var weekendCell = new Border
                    {
                        Margin = new Thickness(2),
                        CornerRadius = new CornerRadius(6),
                        BorderThickness = new Thickness(1),
                        Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                        Child = new TextBlock
                        {
                            Text = "—",
                            FontSize = 11,
                            Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    Grid.SetRow(weekendCell, h + 1);
                    Grid.SetColumn(weekendCell, d + 1);
                    TimetableGrid.Children.Add(weekendCell);
                    continue;
                }

                cellLookup.TryGetValue((d, h), out var cell);

                var cellBorder = new Border
                {
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1),
                    AllowDrop = true
                };

                int targetDay = d;
                int targetHour = h;
                Brush originalBorderBrush = Brushes.Transparent;

                if (cell != null)
                {
                    // DOLU DERS KARTI (aSc Renkli Stil - Önbellekli Fırça)
                    var cardBrush = GetCachedBrush(cell.SubjectColor, Brushes.DodgerBlue);
                    cellBorder.Background = cardBrush;
                    originalBorderBrush = cardBrush;
                    cellBorder.BorderBrush = originalBorderBrush;

                    var cellGrid = new Grid();

                    var contentPanel = new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(2, 1, 2, 1)
                    };

                    var txtSubject = new TextBlock
                    {
                        Text = cell.SubjectName,
                        Foreground = Brushes.White,
                        FontWeight = FontWeights.Bold,
                        FontSize = 11.5,
                        TextAlignment = TextAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };

                    string subInfo = _isClassView ? cell.TeacherName : cell.ClassName;
                    if (!string.IsNullOrEmpty(cell.ClassroomName))
                        subInfo += $" 🏛️{cell.ClassroomName}";
                    if (!string.IsNullOrEmpty(cell.GroupName))
                        subInfo += $" ({cell.GroupName})";

                    var txtSubInfo = new TextBlock
                    {
                        Text = subInfo,
                        Foreground = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                        FontSize = 9.5,
                        TextAlignment = TextAlignment.Center,
                        Margin = new Thickness(0, 1, 0, 0),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };

                    contentPanel.Children.Add(txtSubject);
                    contentPanel.Children.Add(txtSubInfo);
                    cellGrid.Children.Add(contentPanel);

                    // 🔒 KİLİT ROZETİ / BUTONU (Hücreye tek tıkla kilit aç / kapa)
                    var currentCell = cell;
                    var lockBadge = new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 1, 1, 0),
                        Padding = new Thickness(3, 1, 3, 1),
                        Background = currentCell.IsLocked ? new SolidColorBrush(Color.FromArgb(220, 220, 38, 38)) : new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)),
                        CornerRadius = new CornerRadius(3),
                        Cursor = Cursors.Hand,
                        ToolTip = currentCell.IsLocked 
                            ? "🔒 Bu ders bu saate KİLİTLİ (Dağıtımda yeri asla değişmez).\nKilidi kaldırmak için tıklayın." 
                            : "🔓 Dersi bu saate sabitlemek / kilitlemek için tıklayın."
                    };

                    var txtLock = new TextBlock
                    {
                        Text = currentCell.IsLocked ? "🔒" : "🔓",
                        FontSize = 10,
                        Foreground = currentCell.IsLocked ? Brushes.White : new SolidColorBrush(Color.FromArgb(180, 255, 255, 255))
                    };
                    lockBadge.Child = txtLock;

                    lockBadge.MouseLeftButtonDown += (s, e) =>
                    {
                        e.Handled = true; // Manuel pencere açılmasını engeller
                        var preSol = SnapshotService.CloneSolution(_data.Solution ?? new List<ScheduleCell>());
                        var preCr = SnapshotService.CloneCourses(_data.Courses);
                        currentCell.IsLocked = !currentCell.IsLocked;
                        _history.PushState($"Ders {(currentCell.IsLocked ? "Kilitlendi" : "Kilidi Açıldı")} ({currentCell.SubjectName})", preSol, preCr);
                        RenderTimetable();
                        SaveCurrentProject(showNotification: false);
                        TxtStatus.Text = currentCell.IsLocked 
                            ? $"🔒 {currentCell.SubjectName} dersi {TimeSlot.DayNames[currentCell.Day]} {currentCell.Hour + 1}. saate sabitlendi (Dağıtımda yeri değişmeyecek)." 
                            : $"🔓 {currentCell.SubjectName} dersinin sabitlemesi kaldırıldı.";
                    };
                    cellGrid.Children.Add(lockBadge);

                    cellBorder.Child = cellGrid;

                    // Sağ Tık Menüsü (ContextMenu)
                    var contextMenu = new ContextMenu();
                    var miLock = new MenuItem
                    {
                        Header = currentCell.IsLocked ? "🔓 Dersi Serbest Bırak (Kilidi Kaldır)" : "🔒 Dersi Bu Saate Sabitle (Dağıtımda Dokunma)",
                        FontWeight = FontWeights.Bold
                    };
                    miLock.Click += (s, e) =>
                    {
                        var preSol = SnapshotService.CloneSolution(_data.Solution ?? new List<ScheduleCell>());
                        var preCr = SnapshotService.CloneCourses(_data.Courses);
                        currentCell.IsLocked = !currentCell.IsLocked;
                        _history.PushState($"Ders {(currentCell.IsLocked ? "Kilitlendi" : "Kilidi Açıldı")} ({currentCell.SubjectName})", preSol, preCr);
                        RenderTimetable();
                        SaveCurrentProject(showNotification: false);
                    };
                    contextMenu.Items.Add(miLock);

                    var miSwap = new MenuItem { Header = "🔄 Manuel Taşı / Takas Et..." };
                    miSwap.Click += (s, e) => OpenManualSwapDialog(currentCell);
                    contextMenu.Items.Add(miSwap);

                    if (!string.IsNullOrEmpty(currentCell?.TeacherName))
                    {
                        var miTeacherSchedule = new MenuItem { Header = $"👨‍🏫 {currentCell.TeacherName} Detaylı Programı..." };
                        miTeacherSchedule.Click += (s, ev) =>
                        {
                            var teacher = _data?.Teachers?.FirstOrDefault(t => t.Name == currentCell.TeacherName);
                            if (teacher == null) return;

                            var parentWindow = Window.GetWindow(this);
                            var dialog = new Views.TeacherScheduleDialog(_data, teacher);
                            if (parentWindow != null)
                                dialog.Owner = parentWindow;
                            dialog.ShowDialog();

                            RenderTimetable();
                            SaveCurrentProject(showNotification: false);
                        };
                        contextMenu.Items.Add(miTeacherSchedule);
                    }

                    if (!string.IsNullOrEmpty(currentCell?.ClassName))
                    {
                        var miClassSchedule = new MenuItem { Header = $"🏫 {currentCell.ClassName} Sınıf Programı..." };
                        miClassSchedule.Click += (s, ev) =>
                        {
                            var schoolClass = _data?.Classes?.FirstOrDefault(c => c.Name == currentCell.ClassName);
                            if (schoolClass == null) return;

                            var parentWindow = Window.GetWindow(this);
                            var dialog = new Views.ClassScheduleDialog(_data, schoolClass);
                            if (parentWindow != null)
                                dialog.Owner = parentWindow;
                            dialog.ShowDialog();

                            RenderTimetable();
                            SaveCurrentProject(showNotification: false);
                        };
                        contextMenu.Items.Add(miClassSchedule);
                    }

                    cellBorder.ContextMenu = contextMenu;

                    // Drag & Drop Başlatıcı (PreviewMouseLeftButtonDown + PreviewMouseMove)
                    cellBorder.Cursor = Cursors.Hand;
                    cellBorder.ToolTip = $"{currentCell.SubjectName} ({subInfo})\n• Farenin sol tuşuyla tutup başka bir saate SÜRÜKLEYEBİLİRSİNİZ.\n• Tıklayarak Taşı/Takas penceresini açabilirsiniz.\n• Sağ üstteki 🔒 simgesine tıklayarak dersi bu saate sabitleyebilirsiniz.";

                    cellBorder.PreviewMouseLeftButtonDown += (s, e) =>
                    {
                        _dragStartPoint = e.GetPosition(null);
                        _draggedCell = currentCell;
                    };

                    cellBorder.PreviewMouseMove += (s, e) =>
                    {
                        if (e.LeftButton == MouseButtonState.Pressed && _draggedCell == currentCell)
                        {
                            Point currentPoint = e.GetPosition(null);
                            Vector diff = _dragStartPoint - currentPoint;
                            if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                                Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                            {
                                var dragData = new DataObject(typeof(ScheduleCell), currentCell);
                                DragDrop.DoDragDrop(cellBorder, dragData, DragDropEffects.Move);
                                _draggedCell = null;
                            }
                        }
                    };

                    cellBorder.MouseLeftButtonUp += (s, e) =>
                    {
                        if (_draggedCell == currentCell)
                        {
                            _draggedCell = null;
                            OpenManualSwapDialog(currentCell);
                        }
                    };
                }
                else
                {
                    // BOŞ HÜCRE VEYA MÜSAİT OLMAYAN SAAT
                    bool isUnavailable = false;
                    string unavailReason = "🚫 Müsait Değil";

                    if (_isClassView)
                    {
                        var cls = _data.Classes.FirstOrDefault(c => c.Name == _selectedEntityName);
                        if (cls != null && cls.MaxHoursPerDay > 0 && h >= cls.MaxHoursPerDay)
                        {
                            isUnavailable = true;
                            unavailReason = "🚫 Ders Yok";
                        }
                    }
                    else
                    {
                        var t = _data.Teachers.FirstOrDefault(t => t.Name == _selectedEntityName);
                        if (t != null && t.UnavailableSlots.Any(s => s.Day == d && s.Hour == h))
                        {
                            isUnavailable = true;
                            unavailReason = "🚫 Müsait Değil";
                        }
                    }

                    if (isUnavailable)
                    {
                        cellBorder.Background = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                        originalBorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
                        cellBorder.BorderBrush = originalBorderBrush;
                        cellBorder.Child = new TextBlock
                        {
                            Text = unavailReason,
                            FontSize = 10,
                            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                    }
                    else
                    {
                        cellBorder.Background = new SolidColorBrush(Color.FromRgb(255, 255, 255));
                        originalBorderBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                        cellBorder.BorderBrush = originalBorderBrush;
                        cellBorder.ToolTip = "Boş saat: Bir dersi sürükleyip buraya bırakabilirsiniz.";
                    }
                }

                // Sürükleme Efektleri (DragOver, DragEnter, DragLeave, Drop)
                cellBorder.DragOver += (s, e) =>
                {
                    if (e.Data.GetDataPresent(typeof(ScheduleCell)))
                    {
                        e.Effects = DragDropEffects.Move;
                    }
                    else
                    {
                        e.Effects = DragDropEffects.None;
                    }
                    e.Handled = true;
                };

                cellBorder.DragEnter += (s, e) =>
                {
                    if (e.Data.GetDataPresent(typeof(ScheduleCell)))
                    {
                        cellBorder.BorderBrush = Brushes.LimeGreen;
                        cellBorder.BorderThickness = new Thickness(2);
                    }
                };

                cellBorder.DragLeave += (s, e) =>
                {
                    cellBorder.BorderBrush = originalBorderBrush;
                    cellBorder.BorderThickness = new Thickness(1);
                };

                cellBorder.Drop += (s, e) =>
                {
                    cellBorder.BorderBrush = originalBorderBrush;
                    cellBorder.BorderThickness = new Thickness(1);
                    if (e.Data.GetData(typeof(ScheduleCell)) is ScheduleCell droppedSource)
                    {
                        ExecuteDragDropMoveOrSwap(droppedSource, targetDay, targetHour);
                    }
                };

                Grid.SetRow(cellBorder, h + 1);
                Grid.SetColumn(cellBorder, d + 1);
                TimetableGrid.Children.Add(cellBorder);
            }
        }

        // 4. KURS HÜCRELERİ (Ders Planının Altında Kurs 1. Ders, Kurs 2. Ders...)
        if (_data.CourseSettings != null && _data.CourseSettings.Enabled && _data.CourseSettings.HoursPerDay > 0)
        {
            int baseRow = _data.Constraints.HoursPerDay + 1;
            int courseHours = _data.CourseSettings.HoursPerDay;

            for (int ch = 0; ch < courseHours; ch++)
            {
                int rowIdx = baseRow + ch;

                // Sol Başlık: "Kurs 1. Ders"
                var courseHeader = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(245, 243, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(221, 214, 254)),
                    BorderThickness = new Thickness(1),
                    Child = new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children =
                        {
                            new TextBlock 
                            { 
                                Text = $"Kurs {ch + 1}.D", 
                                FontWeight = FontWeights.Bold, 
                                FontSize = 11, 
                                Foreground = new SolidColorBrush(Color.FromRgb(109, 40, 217)), 
                                HorizontalAlignment = HorizontalAlignment.Center 
                            },
                            new TextBlock 
                            { 
                                Text = "🎯 DYK", 
                                FontSize = 9, 
                                Foreground = new SolidColorBrush(Color.FromRgb(139, 92, 246)), 
                                HorizontalAlignment = HorizontalAlignment.Center 
                            }
                        }
                    }
                };
                Grid.SetRow(courseHeader, rowIdx);
                Grid.SetColumn(courseHeader, 0);
                TimetableGrid.Children.Add(courseHeader);

                // Günlük Kurs Hücreleri
                for (int d = 0; d < totalDays; d++)
                {
                    CourseSession? session = null;
                    if (_isClassView)
                    {
                        session = _data.Courses.FirstOrDefault(c => 
                            c.Day == d && 
                            c.CourseHourIndex == ch && 
                            (string.Equals(c.ClassOrGroupName, _selectedEntityName, StringComparison.OrdinalIgnoreCase) || 
                             c.ClassOrGroupName.Contains(_selectedEntityName)));
                    }
                    else
                    {
                        session = _data.Courses.FirstOrDefault(c => 
                            c.Day == d && 
                            c.CourseHourIndex == ch && 
                            string.Equals(c.TeacherName, _selectedEntityName, StringComparison.OrdinalIgnoreCase));
                    }

                    var cellBorder = new Border
                    {
                        Margin = new Thickness(2),
                        CornerRadius = new CornerRadius(6),
                        BorderThickness = new Thickness(1.5)
                    };

                    if (session != null)
                    {
                        Color cColor = Color.FromRgb(124, 58, 237);
                        try
                        {
                            if (!string.IsNullOrWhiteSpace(session.SubjectColor))
                                cColor = (Color)ColorConverter.ConvertFromString(session.SubjectColor);
                        }
                        catch { }

                        cellBorder.Background = new SolidColorBrush(cColor);
                        cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(109, 40, 217));

                        var panel = new StackPanel
                        {
                            VerticalAlignment = VerticalAlignment.Center,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Margin = new Thickness(4)
                        };

                        panel.Children.Add(new TextBlock
                        {
                            Text = $"🎯 {session.SubjectName}",
                            Foreground = Brushes.White,
                            FontWeight = FontWeights.Bold,
                            FontSize = 12,
                            TextAlignment = TextAlignment.Center,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });

                        string subInfo = _isClassView ? session.TeacherName : session.ClassOrGroupName;
                        if (!string.IsNullOrEmpty(session.ClassroomName))
                            subInfo += $" 🏛️{session.ClassroomName}";

                        panel.Children.Add(new TextBlock
                        {
                            Text = $"{subInfo} (Kurs)",
                            Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)),
                            FontSize = 10,
                            TextAlignment = TextAlignment.Center,
                            Margin = new Thickness(0, 2, 0, 0),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });

                        cellBorder.Child = panel;
                        cellBorder.Cursor = Cursors.Hand;
                        cellBorder.ToolTip = $"🎯 Kurs: {session.TeacherName} - {session.SubjectName} ({session.ClassOrGroupName})\nKursları düzenlemek için tıklayın.";
                        cellBorder.MouseLeftButtonDown += (s, e) =>
                        {
                            BtnOpenCourses_Click(s, e);
                        };
                    }
                    else
                    {
                        // Boş Kurs Hücresi
                        cellBorder.Background = new SolidColorBrush(Color.FromRgb(250, 250, 255));
                        cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(237, 233, 254));
                        cellBorder.Cursor = Cursors.Hand;
                        cellBorder.ToolTip = $"Bu saatte planlanmış kurs yok.\nYeni kurs eklemek için tıklayın.";
                        cellBorder.MouseLeftButtonDown += (s, e) =>
                        {
                            BtnOpenCourses_Click(s, e);
                        };
                    }

                    Grid.SetRow(cellBorder, rowIdx);
                    Grid.SetColumn(cellBorder, d + 1);
                    TimetableGrid.Children.Add(cellBorder);
                }
            }
        }
    }

    private string GetHourTime(int hour)
    {
        return _data.GetHourTime(hour);
    }

    // DAĞITIM ÖNCESİ DOĞRULAMA (Kaşif & aSc Standardı)
    private void BtnPreFlightCheck_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.PreFlightDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true && dlg.ShouldStartSolve)
        {
            BtnSolve_Click(sender, e);
        }
    }

    // MEB ÖĞRETMEN NÖBET DAĞITIMI MERKEZİ
    private void BtnOpenDutySchedule_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.DutyScheduleDialog(_data) { Owner = GetParentWindow() };
        dlg.ShowDialog();
        SaveCurrentProject(showNotification: false);
    }

    // MANUEL DERS TAŞIMA VE TAKAS (SWAP)
    private void BtnManualSwap_Click(object sender, RoutedEventArgs e)
    {
        ScheduleCell? targetCell = null;
        if (_isClassView)
        {
            var currentClass = _data.Classes.FirstOrDefault(c => c.Name == _selectedEntityName);
            targetCell = _data.Solution.FirstOrDefault(c => 
                (currentClass != null && c.ClassId == currentClass.Id) || string.Equals(c.ClassName, _selectedEntityName, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            var currentTeacher = _data.Teachers.FirstOrDefault(t => t.Name == _selectedEntityName);
            targetCell = _data.Solution.FirstOrDefault(c => 
                (currentTeacher != null && !string.IsNullOrEmpty(c.TeacherId) && c.TeacherId == currentTeacher.Id) || string.Equals(c.TeacherName, _selectedEntityName, StringComparison.OrdinalIgnoreCase));
        }

        if (targetCell == null)
        {
            targetCell = _data.Solution.FirstOrDefault();
        }

        if (targetCell == null)
        {
            ModernMessageBox.ShowWarning("Taşınacak aktif bir ders programı hücresi bulunamadı. Lütfen önce '⚡ Otomatik Dağıt' butonuna basınız.", "Ders Bulunamadı", GetParentWindow());
            return;
        }

        OpenManualSwapDialog(targetCell);
    }

    private void OpenManualSwapDialog(ScheduleCell targetCell)
    {
        var preSol = SnapshotService.CloneSolution(_data.Solution);
        var preCr = SnapshotService.CloneCourses(_data.Courses);
        var dlg = new Views.ManualSwapDialog(_data, targetCell, _isClassView) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            _history.PushState($"Ders Taşıma ({targetCell.SubjectName})", preSol, preCr);
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Ders başarıyla taşındı / takas edildi ve kaydedildi.";
        }
    }

    // SÜRÜKLE-BIRAK (DRAG & DROP) İLE CANLI TAŞIMA VE TAKAS
    private void ExecuteDragDropMoveOrSwap(ScheduleCell sourceCell, int targetDay, int targetHour)
    {
        if (sourceCell.Day == targetDay && sourceCell.Hour == targetHour) return;

        // Hedef hücredeki dersi bul (aktif görünüme göre)
        ScheduleCell? targetCell = null;
        if (_isClassView)
        {
            var currentClass = _data.Classes.FirstOrDefault(c => c.Name == _selectedEntityName);
            targetCell = _data.Solution.FirstOrDefault(c => 
                ((currentClass != null && c.ClassId == currentClass.Id) || string.Equals(c.ClassName, _selectedEntityName, StringComparison.OrdinalIgnoreCase))
                && c.Day == targetDay && c.Hour == targetHour);
        }
        else
        {
            var currentTeacher = _data.Teachers.FirstOrDefault(t => t.Name == _selectedEntityName);
            targetCell = _data.Solution.FirstOrDefault(c => 
                ((currentTeacher != null && !string.IsNullOrEmpty(c.TeacherId) && c.TeacherId == currentTeacher.Id) || string.Equals(c.TeacherName, _selectedEntityName, StringComparison.OrdinalIgnoreCase))
                && c.Day == targetDay && c.Hour == targetHour);
        }

        string? conflictWarning = null;

        // 1. Taşınan öğretmenin hedef saatte başka sınıfta dersi var mı?
        var teacherClash = _data.Solution.FirstOrDefault(c => c != sourceCell && c != targetCell && c.TeacherId == sourceCell.TeacherId && c.Day == targetDay && c.Hour == targetHour);
        if (teacherClash != null)
        {
            conflictWarning = $"⚠️ Öğretmen Çakışması: {sourceCell.TeacherName} o saatte {teacherClash.ClassName} sınıfında derste!";
        }

        // 2. Taşınan sınıfın hedef saatte başka dersi var mı?
        var classClash = _data.Solution.FirstOrDefault(c => c != sourceCell && c != targetCell && c.ClassId == sourceCell.ClassId && c.Day == targetDay && c.Hour == targetHour);
        if (classClash != null)
        {
            conflictWarning = $"⚠️ Sınıf Çakışması: {sourceCell.ClassName} sınıfının o saatte {classClash.SubjectName} dersi var!";
        }

        // 3. Hedef hücre doluysa ve takas yapılıyorsa, hedefteki öğretmenin kaynak saatte çakışması var mı?
        if (targetCell != null)
        {
            var targetTeacherClash = _data.Solution.FirstOrDefault(c => c != sourceCell && c != targetCell && c.TeacherId == targetCell.TeacherId && c.Day == sourceCell.Day && c.Hour == sourceCell.Hour);
            if (targetTeacherClash != null)
            {
                conflictWarning = $"⚠️ Takas Çakışması: {targetCell.TeacherName} kaynak saatte {targetTeacherClash.ClassName} sınıfında derste!";
            }
        }

        if (conflictWarning != null)
        {
            bool proceed = ModernMessageBox.AskYesNo(
                $"{conflictWarning}\n\nYine de bu işlemi gerçekleştirmek istiyor musunuz?",
                "Çakışma Uyarısı",
                GetParentWindow());
            if (!proceed) return;
        }

        var preSol = SnapshotService.CloneSolution(_data.Solution);
        var preCr = SnapshotService.CloneCourses(_data.Courses);

        if (targetCell != null)
        {
            // Takas (Swap)
            int sDay = sourceCell.Day;
            int sHour = sourceCell.Hour;
            sourceCell.Day = targetDay;
            sourceCell.Hour = targetHour;
            targetCell.Day = sDay;
            targetCell.Hour = sHour;

            _history.PushState($"Ders Takası ({sourceCell.SubjectName} ↔ {targetCell.SubjectName})", preSol, preCr);
            TxtStatus.Text = $"🔄 {sourceCell.SubjectName} ile {targetCell.SubjectName} takas edildi.";
        }
        else
        {
            // Taşıma (Move)
            sourceCell.Day = targetDay;
            sourceCell.Hour = targetHour;

            _history.PushState($"Ders Taşındı ({sourceCell.SubjectName} ➡️ {TimeSlot.DayNames[targetDay]} {targetHour + 1}. Saat)", preSol, preCr);
            TxtStatus.Text = $"✓ {sourceCell.SubjectName} dersi {TimeSlot.DayNames[targetDay]} {targetHour + 1}. saate taşındı.";
        }

        RenderTimetable();
        UpdateAssignedLessonsPanel();
        SaveCurrentProject(showNotification: false);
    }

    // REVİZYON VE DEĞİŞİKLİK RAPORU (KİMLERİN PROGRAMI DEĞİŞTİ?)
    private void BtnOpenRevisionReport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.RevisionReportDialog(_data) { Owner = GetParentWindow() };
        dlg.ShowDialog();
    }

    // DAĞITIM VERSİYONLAMA VE ANLIK GÖRÜNTÜLER (SNAPSHOTS)
    private void BtnOpenSnapshots_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.SnapshotsDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            _history.PushState("Versiyon Geri Yüklendi", _data.Solution, _data.Courses);
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Seçilen dağıtım versiyonu başarıyla yüklendi ve kaydedildi.";
            AddAiMessage("Seçilen dağıtım versiyonu yüklendi ve program güncellendi.");
        }
    }

    // DAĞITIM KALİTE KARNESİ VE İSTATİSTİK PANELİ
    private void BtnOpenQualityReport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.QualityReportDialog(_data) { Owner = GetParentWindow() };
        dlg.ShowDialog();
    }

    // BOŞTA OLAN ÖĞRETMENLER VE İKAME BULUCU
    private void BtnOpenFreeTeachers_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.FreeTeachersDialog(_data) { Owner = GetParentWindow() };
        dlg.ShowDialog();
    }

    // ÖĞRETMEN WHATSAPP (PNG) ÇIKTI PAKETİ
    private void BtnQuickWhatsAppExport_Click(object sender, RoutedEventArgs e)
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string defaultFolder = System.IO.Path.Combine(desktop, "DagitPro_Ogretmen_Programlari");

        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Öğretmen Programı Görsellerinin (PNG) Kaydedileceği Klasörü Seçin",
            InitialDirectory = desktop
        };

        string targetFolder = defaultFolder;
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            targetFolder = dlg.FolderName;
        }

        try
        {
            int count = Services.TeacherImageExportService.ExportAllTeachers(_data, targetFolder);
            bool open = ModernMessageBox.AskYesNo(
                $"{count} adet öğretmen ders programı kartı başarıyla yüksek çözünürlüklü PNG görseli olarak kaydedildi!\n\nKlasör: {targetFolder}\n\nKlasörü şimdi Windows Gezgini'nde açmak ister misiniz?",
                "WhatsApp Paketi Hazır",
                GetParentWindow());

            if (open)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = targetFolder,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Görseller kaydedilirken hata oluştu:\n{ex.Message}", "Hata", GetParentWindow());
        }
    }

    // SINIF WHATSAPP (PNG) ÇIKTI PAKETİ
    private void BtnQuickClassWhatsAppExport_Click(object sender, RoutedEventArgs e)
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string defaultFolder = System.IO.Path.Combine(desktop, "DagitPro_Sinif_Programlari");

        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Sınıf Programı Görsellerinin (PNG) Kaydedileceği Klasörü Seçin",
            InitialDirectory = desktop
        };

        string targetFolder = defaultFolder;
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            targetFolder = dlg.FolderName;
        }

        try
        {
            int count = Services.ClassImageExportService.ExportAllClasses(_data, targetFolder);
            bool open = ModernMessageBox.AskYesNo(
                $"{count} adet sınıf haftalık ders programı kartı başarıyla yüksek çözünürlüklü PNG görseli olarak kaydedildi!\n\nKlasör: {targetFolder}\n\nKlasörü şimdi Windows Gezgini'nde açmak ister misiniz?",
                "Sınıf WhatsApp Paketi Hazır",
                GetParentWindow());

            if (open)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = targetFolder,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Sınıf görselleri kaydedilirken hata oluştu:\n{ex.Message}", "Hata", GetParentWindow());
        }
    }

    // HIZLI ÖĞRETMEN TERCİH & BOŞ GÜN MATRİSİ (TOPLU GİRİŞ)
    private void BtnOpenTeacherBatchPreferences_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.TeacherBatchPreferenceDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            RefreshEntityList();
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            AutoSaveRecoveryService.SaveAutoSave(_data);
            TxtStatus.Text = "✓ Öğretmen boş gün ve tercih matrisi güncellendi ve kaydedildi.";
            AddAiMessage("Öğretmen boş gün ve kısıt tercihleri toplu olarak güncellendi.");
        }
    }

    // RENKLİ ÇARŞAF LİSTE (GENEL DAĞITIM TABLOSU) EXCEL ÇIKTISI (.XLSX)
    private void BtnExportMasterScheduleExcel_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Renkli Çarşaf Liste (Genel Dağıtım Tablosu) Excel Olarak Kaydet",
            Filter = "Excel Çalışma Kitabı (*.xlsx)|*.xlsx|Tüm Dosyalar (*.*)|*.*",
            FileName = $"{_data.SchoolName}_Carsaf_Ders_Cizelgesi_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                MasterScheduleExcelExportService.ExportMasterSchedule(_data, sfd.FileName);
                bool open = ModernMessageBox.AskYesNo(
                    $"Renkli Çarşaf Liste Excel dosyası başarıyla oluşturuldu!\n\n" +
                    $"• Dosya: {sfd.FileName}\n" +
                    $"• Sayfa 1: Sınıflar Çarşafı (Renkli Hücreler)\n" +
                    $"• Sayfa 2: Öğretmenler Çarşafı (Öğretmenler Odası Panosu)\n\n" +
                    $"Dosyayı şimdi Microsoft Excel ile açmak ister misiniz?",
                    "Çarşaf Liste Hazır",
                    GetParentWindow());

                if (open)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = sfd.FileName,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Excel dosyası kaydedilirken hata oluştu:\n{ex.Message}", "Hata", GetParentWindow());
            }
        }
    }

    // OTOMATİK DAĞIT
    private void BtnSolve_Click(object sender, RoutedEventArgs e)
    {
        ExecuteSolve(isAlternative: false);
    }

    // ALTERNATİF DAĞIT (Aynı Kurallarla Farklı Kombinasyon)
    private void BtnSolveAlternative_Click(object sender, RoutedEventArgs e)
    {
        ExecuteSolve(isAlternative: true);
    }

    private void ExecuteSolve(bool isAlternative)
    {
        if (PermissionCheck != null && !PermissionCheck.Invoke())
        {
            ModernMessageBox.ShowWarning("Gözlemci modunda otomatik dağıtım yapma yetkiniz bulunmamaktadır!", "Yetki Kısıtlaması", GetParentWindow());
            return;
        }

        // Öğretmeni atanmamış ders kontrolü
        var unassignedLessons = _data.Assignments.Where(a => !a.HasTeacher).ToList();
        if (unassignedLessons.Count > 0)
        {
            string sampleList = string.Join("\n", unassignedLessons.Take(6).Select(u => $"• {u.ClassName} - {u.SubjectName} ({u.TotalHours} saat)"));
            if (unassignedLessons.Count > 6)
            {
                sampleList += $"\n... ve {unassignedLessons.Count - 6} ders daha.";
            }

            ModernMessageBox.ShowWarning(
                $"Ders dağıtımına başlamadan önce tüm derslere öğretmen atanmalıdır!\n\n" +
                $"Öğretmeni henüz atanmamış {unassignedLessons.Count} ders ({unassignedLessons.Sum(u => u.TotalHours)} saat) tespit edildi:\n\n" +
                sampleList + "\n\n" +
                "Lütfen 'Öğretmen Dağıtımı' ekranından bu derslerin öğretmenlerini belirleyin.",
                "Öğretmeni Atanmamış Dersler Var", GetParentWindow());
            return;
        }

        // Dağıtım öncesi matematiksel imkansızlık ve kapasite denetimi
        var validator = new Engine.PreFlightValidator();
        var preCheck = validator.Validate(_data);
        if (preCheck.HasFatalErrors)
        {
            var preDlg = new Views.PreFlightDialog(_data) { Owner = GetParentWindow() };
            preDlg.ShowDialog();
            return;
        }

        // Dağıtım öncesi anlık yedek (snapshot) al (Hızlı Geri Al / Dağıtım Öncesine Dön)
        try
        {
            _preSolveSnapshotJson = System.Text.Json.JsonSerializer.Serialize(_data);
            BtnRevertSnapshot.IsEnabled = true;
            _history.PushState(isAlternative ? "Alternatif Dağıtım" : "Otomatik Dağıtım", _data.Solution, _data.Courses);
        }
        catch { }

        TxtStatus.Text = isAlternative ? "⏳ Alternatif ders dağıtımı hesaplanıyor..." : "⏳ Otomatik ders dağıtımı başlatılıyor...";
        BtnSolve.IsEnabled = false;
        if (BtnSolveAlternative != null) BtnSolveAlternative.IsEnabled = false;
        if (BtnSolveAlternativeQuick != null) BtnSolveAlternativeQuick.IsEnabled = false;
        BtnClearSchedule.IsEnabled = false;

        var progressDlg = new Views.SolveProgressDialog(_data, _solver, isAlternative) { Owner = GetParentWindow() };
        progressDlg.ShowDialog();

        BtnSolve.IsEnabled = true;
        if (BtnSolveAlternative != null) BtnSolveAlternative.IsEnabled = true;
        if (BtnSolveAlternativeQuick != null) BtnSolveAlternativeQuick.IsEnabled = true;
        BtnClearSchedule.IsEnabled = true;

        var result = progressDlg.Result;

        if (progressDlg.IsCancelled || (result != null && !result.Success && result.Message != null && result.Message.Contains("iptal edildi")))
        {
            TxtStatus.Text = "⚠️ Ders dağıtımı kullanıcı tarafından iptal edildi.";
            AddAiMessage("⚠️ Ders dağıtım işlemi iptal edildi. Mevcut çizelge korundu.");
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            return;
        }

        if (result == null)
        {
            TxtStatus.Text = "✗ Ders dağıtımı tamamlanamadı.";
            return;
        }

        if (result.Success)
        {
            _data.Solution = result.Cells;
            try
            {
                string snapTag = isAlternative ? $"Alternatif Dağıtım #{_data.Snapshots.Count + 1}" : $"Otomatik Dağıtım #{_data.Snapshots.Count + 1}";
                var snap = SnapshotService.CreateSnapshot(_data, snapTag);
            }
            catch { }
            SaveCurrentProject(showNotification: false);
            string distType = isAlternative ? "Alternatif ders dağıtımı" : "Ders dağıtımı";
            TxtStatus.Text = $"✓ {distType} tamamlandı ve otomatik kaydedildi! ({result.SolveDurationSeconds} saniye) - Tüm kısıtlar sağlandı.";
            RenderTimetable();
            AddAiMessage($"🎉 {distType} **{result.SolveDurationSeconds} saniyede** sıfır çakışmayla başarıyla yapıldı ve kaydedildi! Belirlediğiniz tüm kurallara tam olarak uyuldu.");
            ModernMessageBox.ShowSuccess($"{distType} başarıyla tamamlandı ve kaydedildi!\n\nÇözüm Süresi: {result.SolveDurationSeconds} saniye\nAtanan Ders Hücresi: {_data.Solution.Count}\nTüm öğretmen boş günleri ve sınıf kuralları eksiksiz sağlandı.", "Dağıtım Başarılı", GetParentWindow());
        }
        else
        {
            TxtStatus.Text = "✗ Hata: Ders dağıtımı yapılamadı!";
            var advisorDlg = new Views.DistributionAdvisorDialog(_data, result, _aiService) { Owner = GetParentWindow() };
            if (advisorDlg.ShowDialog() == true)
            {
                if (advisorDlg.ShouldAcceptCurrentSchedule && result.Cells != null && result.Cells.Count > 0)
                {
                    _data.Solution = result.Cells;
                    try { var snap = SnapshotService.CreateSnapshot(_data, "Kullanıcı Onaylı Mevcut Dağıtım"); } catch { }
                    SaveCurrentProject(showNotification: false);
                    TxtStatus.Text = $"✓ Ders dağıtımı mevcut haliyle ({result.Cells.Count} saat) kabul edildi ve yüklendi!";
                    RenderTimetable();
                    AddAiMessage($"📋 Dağıtım mevcut haliyle ({result.Cells.Count} saat) kabul edilerek programa aktarıldı ve kaydedildi.");
                    ModernMessageBox.ShowSuccess($"Ders programı ({result.Cells.Count} saat) başarıyla yüklendi ve kaydedildi!", "Program Yüklendi", GetParentWindow());
                    return;
                }
                else if (advisorDlg.ShouldRetrySolve)
                {
                    TxtStatus.Text = "🪄 Önerilen esnek ayarlar uygulandı, yeniden dağıtılıyor...";
                    AddAiMessage("🪄 Akıllı Dağıtım Danışmanı önerisi uygulandı. Dersler yeniden dağıtılıyor...");
                    ExecuteSolve(isAlternative);
                    return;
                }
            }
            else if (advisorDlg.ShouldOpenConstraints)
            {
                var constrDlg = new Views.ConstraintsDialog(_data) { Owner = GetParentWindow() };
                if (constrDlg.ShowDialog() == true)
                {
                    SaveCurrentProject(showNotification: false);
                    ExecuteSolve(isAlternative);
                }
                return;
            }

            AddAiMessage($"⚠️ Dağıtım tamamlanamadı. Dağıtım Danışmanı rehberlik sağladı:\n{result.Message}");
        }
    }

    // MEVCUT DAĞITIMI TEMİZLE
    private void BtnClearSchedule_Click(object sender, RoutedEventArgs e)
    {
        if (PermissionCheck != null && !PermissionCheck.Invoke())
        {
            ModernMessageBox.ShowWarning("Gözlemci modunda çizelgeyi temizleme yetkiniz bulunmamaktadır!", "Yetki Kısıtlaması", GetParentWindow());
            return;
        }
        if (_data.Solution == null || _data.Solution.Count == 0)
        {
            ModernMessageBox.ShowWarning("Zaten temizlenecek aktif bir ders programı bulunmuyor.", "Bilgi", GetParentWindow());
            return;
        }

        if (ModernMessageBox.AskYesNo(
            "Mevcut ders dağıtımı (çizelge) temizlensin mi?\n\nNot: Öğretmenleriniz, sınıflarınız ve ders atamalarınız ASLA silinmez. Yalnızca oluşturulmuş haftalık ders tablosu sıfırlanır.",
            "Dağıtımı Temizle",
            GetParentWindow()))
        {
            _history.PushState("Dağıtımı Temizle", _data.Solution, _data.Courses);
            _data.Solution.Clear();
            SaveCurrentProject(showNotification: false);
            RenderTimetable();
            TxtStatus.Text = "Haftalık ders dağıtımı temizlendi ve kaydedildi. '⚡ Otomatik Dağıt' butonuna basarak yeniden dağıtım yapabilirsiniz.";
            AddAiMessage("🧹 Mevcut ders dağıtımı temizlendi ve kaydedildi. Tüm dersler, sınıflar ve öğretmenler korundu. 'Otomatik Dağıt' ile yeni dağıtım yapabilirsiniz.");
        }
    }

    // DAĞITIM ÖNCESİ ANLIK YEDEĞE DÖN (SNAPSHOT & REVERT)
    private void BtnRevertSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_preSolveSnapshotJson))
        {
            ModernMessageBox.ShowWarning("Geri dönülecek bir dağıtım öncesi anlık yedeği bulunamadı.", "Yedek Bulunamadı", GetParentWindow());
            return;
        }

        if (!ModernMessageBox.AskYesNo(
            "Otomatik dağıtım çalıştırılmadan hemen önceki program durumuna geri dönmek istiyor musunuz?\n\nSon dağıtılan çizelge geri alınacak ve önceki programınız yüklenecektir.",
            "Dağıtım Öncesine Dön",
            GetParentWindow()))
        {
            return;
        }

        try
        {
            var restored = System.Text.Json.JsonSerializer.Deserialize<TimetableData>(_preSolveSnapshotJson);
            if (restored != null)
            {
                _data = restored;
                SaveCurrentProject(showNotification: false);
                UpdateSchoolInfoUI();
                RefreshEntityList();
                BuildTimetableGrid();
                RenderTimetable();
                UpdateAssignedLessonsPanel();
                TxtStatus.Text = "⏪ Başarıyla dağıtım öncesindeki duruma geri dönüldü.";
                AddAiMessage("⏪ Program başarıyla dağıtım öncesindeki durumuna geri döndürüldü.");
                ModernMessageBox.ShowSuccess("Dağıtım öncesindeki duruma başarıyla geri dönüldü!", "Geri Alındı", GetParentWindow());
            }
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Geri yükleme sırasında hata oluştu: {ex.Message}", "Hata", GetParentWindow());
        }
    }

    // EXCEL ŞABLONU İNDİR
    private void BtnExportExcelTemplate_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "DagitPro Excel Veri Giriş Şablonu Kaydet",
            Filter = "Excel Çalışma Kitabı (*.xlsx)|*.xlsx",
            FileName = "DagitPro_Veri_Girisi_Sablonu.xlsx"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                ExcelImportService.GenerateTemplate(dlg.FileName);
                ModernMessageBox.ShowSuccess(
                    $"Örnek Excel şablonu başarıyla oluşturuldu!\n\nDosya: {dlg.FileName}\n\nBu şablonu Excel ile açıp öğretmen, sınıf, ders ve ders atamalarınızı girdikten sonra '📥 Excel'den Yükle' butonu ile programa tek tıkla aktarabilirsiniz.",
                    "Şablon Hazır",
                    GetParentWindow());
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Şablon oluşturulurken hata oluştu: {ex.Message}", "Hata", GetParentWindow());
            }
        }
    }

    // EXCEL'DEN TOPLU VERİ YÜKLE
    private void BtnImportExcel_Click(object sender, RoutedEventArgs e)
    {
        if (PermissionCheck != null && !PermissionCheck.Invoke())
        {
            ModernMessageBox.ShowWarning("Gözlemci modunda Excel içe aktarma yetkiniz bulunmamaktadır!", "Yetki Kısıtlaması", GetParentWindow());
            return;
        }
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Excel Dosyasından Veri Yükle",
            Filter = "Excel Dosyaları (*.xlsx;*.xls)|*.xlsx;*.xls|Tüm Dosyalar (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true)
        {
            bool appendMode = false;
            if (_data.Teachers.Count > 0 || _data.Classes.Count > 0)
            {
                var answer = ModernMessageBox.AskYesNo(
                    "Mevcut veriler temizlenip Excel'den sıfırdan mı yüklensin?\n\n[EVET] = Mevcut listeler temizlenir, Excel verileri sıfırdan yüklenir.\n[HAYIR] = Mevcut listeler korunur, Excel verileri listeye eklenir.",
                    "Yükleme Modu Seçimi",
                    GetParentWindow());
                appendMode = !answer; // Evet = sıfırdan (appendMode=false), Hayır = ekle (appendMode=true)
            }

            try
            {
                var result = ExcelImportService.ImportFromExcel(dlg.FileName, _data, appendMode);
                if (result.Success)
                {
                    SaveCurrentProject(showNotification: false);
                    RefreshEntityList();
                    BuildTimetableGrid();
                    RenderTimetable();
                    UpdateAssignedLessonsPanel();

                    string warningsText = result.Warnings.Count > 0
                        ? $"\n\nNotlar:\n• " + string.Join("\n• ", result.Warnings.Take(5))
                        : "";

                    ModernMessageBox.ShowSuccess(
                        $"{result.SummaryMessage}{warningsText}\n\nVeriler başarıyla projeye eklendi ve kaydedildi!",
                        "Excel İçe Aktarımı Tamamlandı",
                        GetParentWindow());

                    AddAiMessage($"📥 Excel'den veri içe aktarımı tamamlandı:\n• {result.TeachersImported} Öğretmen\n• {result.ClassesImported} Sınıf\n• {result.SubjectsImported} Ders\n• {result.LessonsImported} Ders Ataması projeye aktarıldı.");
                }
                else
                {
                    ModernMessageBox.ShowError($"Excel içe aktarılamadı:\n" + string.Join("\n", result.Errors), "Hata", GetParentWindow());
                }
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Excel okunurken beklenmeyen hata oluştu: {ex.Message}", "Hata", GetParentWindow());
            }
        }
    }

    private Border AddAiLoadingMessage(string message)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(245, 243, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(192, 132, 252)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10, 10, 10, 0),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 4, 40, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = message,
                Foreground = new SolidColorBrush(Color.FromRgb(126, 34, 206)),
                FontSize = 12,
                FontStyle = FontStyles.Italic,
                TextWrapping = TextWrapping.Wrap
            }
        };
        AiChatMessagesPanel.Children.Add(border);
        AiChatScrollViewer.ScrollToEnd();
        return border;
    }

    // YAPAY ZEKA PANELİ ETKİLEŞİMİ
    private async void BtnSendAiPrompt_Click(object sender, RoutedEventArgs e)
    {
        string prompt = TxtAiPrompt.Text.Trim();
        if (string.IsNullOrWhiteSpace(prompt)) return;

        TxtAiPrompt.Clear();
        AddUserMessage(prompt);

        var loadingIndicator = AddAiLoadingMessage("🤖 Yanıt hazırlanıyor, lütfen bekleyiniz...");
        TxtStatus.Text = "🤖 Yapay Zeka yanıt hazırlıyor...";
        if (BtnSendAiPrompt != null) BtnSendAiPrompt.IsEnabled = false;

        try
        {
            var aiResponse = await _aiService.ProcessPromptAsync(prompt, _data);

            if (AiChatMessagesPanel.Children.Contains(loadingIndicator))
            {
                AiChatMessagesPanel.Children.Remove(loadingIndicator);
            }

            string reply = !string.IsNullOrWhiteSpace(aiResponse?.ReplyMessage)
                ? aiResponse.ReplyMessage
                : "Yapay zeka bir yanıt üretemedi. Lütfen sorunuzu kontrol edip tekrar deneyiniz.";

            AddAiMessage(reply);
            TxtStatus.Text = "Hazır.";

            if (aiResponse != null && aiResponse.ActionApplied)
            {
                RenderTimetable();
                UpdateAssignedLessonsPanel();
                SaveCurrentProject(showNotification: false);
            }
        }
        catch (Exception ex)
        {
            if (AiChatMessagesPanel.Children.Contains(loadingIndicator))
            {
                AiChatMessagesPanel.Children.Remove(loadingIndicator);
            }
            AddAiMessage($"⚠️ Yanıt alınamadı:\n{ex.Message}\n\nİnternet bağlantınızı kontrol edip tekrar deneyebilirsiniz.");
            TxtStatus.Text = "⚠️ AI yanıt hatası.";
        }
        finally
        {
            if (BtnSendAiPrompt != null) BtnSendAiPrompt.IsEnabled = true;
            TxtAiPrompt.Focus();
        }
    }

    private void TxtAiPrompt_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            BtnSendAiPrompt_Click(sender, e);
        }
    }

    private void QuickChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn)
        {
            TxtAiPrompt.Text = btn.Content.ToString();
            BtnSendAiPrompt_Click(sender, e);
        }
    }

    private void AddUserMessage(string message)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
            CornerRadius = new CornerRadius(10, 10, 0, 10),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(40, 4, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock
            {
                Text = message,
                Foreground = Brushes.White,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            }
        };
        AiChatMessagesPanel.Children.Add(border);
        AiChatScrollViewer.ScrollToEnd();
    }

    private void AddAiMessage(string message)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(243, 232, 255)),
            CornerRadius = new CornerRadius(10, 10, 10, 0),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 4, 40, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = message,
                Foreground = new SolidColorBrush(Color.FromRgb(88, 28, 135)),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            }
        };
        AiChatMessagesPanel.Children.Add(border);
        AiChatScrollViewer.ScrollToEnd();
    }

    private async void BtnToggleAI_Click(object sender, RoutedEventArgs e)
    {
        if (AiPanelColumn.Width.Value > 0)
        {
            AiPanelColumn.Width = new GridLength(0);
            return;
        }

        if (!IsStandalone)
        {
            AiPanelColumn.Width = new GridLength(360);
            return;
        }

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            var (isEnabled, disabledMessage) = await Services.DagitProRemoteConfigService.CheckAiStatusAsync(forceRefresh: false);
            if (!isEnabled)
            {
                ModernMessageBox.Show(
                    string.IsNullOrWhiteSpace(disabledMessage)
                        ? "Yapay zeka (AI) özelliği yapımcı tarafından pasif hale getirilmiştir."
                        : disabledMessage,
                    "Yapay Zeka (AI) Bilgilendirmesi",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning,
                    GetParentWindow());
                return;
            }

            AiPanelColumn.Width = new GridLength(360);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private void UpdateUndoRedoUI()
    {
        if (BtnUndo != null)
        {
            BtnUndo.IsEnabled = _history.CanUndo;
            BtnUndo.ToolTip = _history.CanUndo ? $"Geri Al (Ctrl+Z): {_history.UndoDescription}" : "Geri alınacak işlem yok (Ctrl+Z)";
        }
        if (BtnRedo != null)
        {
            BtnRedo.IsEnabled = _history.CanRedo;
            BtnRedo.ToolTip = _history.CanRedo ? $"İleri Al (Ctrl+Y): {_history.RedoDescription}" : "İleri alınacak işlem yok (Ctrl+Y)";
        }
    }

    private void ExecuteUndo()
    {
        if (!_history.CanUndo) return;
        var item = _history.Undo(_data.Solution, _data.Courses);
        if (item != null)
        {
            _data.Solution = SnapshotService.CloneSolution(item.Solution);
            _data.Courses = SnapshotService.CloneCourses(item.Courses);
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = $"↩️ Geri alındı: {item.Description}";
        }
    }

    private void ExecuteRedo()
    {
        if (!_history.CanRedo) return;
        var item = _history.Redo(_data.Solution, _data.Courses);
        if (item != null)
        {
            _data.Solution = SnapshotService.CloneSolution(item.Solution);
            _data.Courses = SnapshotService.CloneCourses(item.Courses);
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = $"↪️ İleri alındı: {item.Description}";
        }
    }

    private void BtnUndo_Click(object sender, RoutedEventArgs e) => ExecuteUndo();
    private void BtnRedo_Click(object sender, RoutedEventArgs e) => ExecuteRedo();

    public void HandleKeyDown(KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (e.Key == Key.S)
            {
                SaveCurrentProject(showNotification: true);
                e.Handled = true;
            }
            else if (e.Key == Key.Z)
            {
                ExecuteUndo();
                e.Handled = true;
            }
            else if (e.Key == Key.Y)
            {
                ExecuteRedo();
                e.Handled = true;
            }
        }
    }

    private void UserControl_KeyDown(object sender, KeyEventArgs e)
    {
        HandleKeyDown(e);
    }

    public void InitializeTrayIcon(Window? win = null)
    {
        if (!IsStandalone) return;
        if (_trayManager != null) return;
        try
        {
            win ??= GetParentWindow();
            if (win == null) return;
            _trayManager = new Services.TrayIconManager(
                mainWindow: win,
                onRestore: () => RestoreFromTray(),
                onSolve: () => BtnSolve_Click(this, new RoutedEventArgs()),
                onSave: () => SaveCurrentProject(showNotification: true),
                onPrint: () => BtnOpenPrintReports_Click(this, new RoutedEventArgs()),
                onExit: () => ExitApplicationCompletely()
            );
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainWindow] Tray icon init failed: {ex.Message}");
        }
    }

    public void RestoreFromTray()
    {
        _trayManager?.RestoreFromTray();
    }

    public void ExitApplicationCompletely()
    {
        _isExplicitExit = true;
        try
        {
            SaveCurrentProject(showNotification: false);
            _trayManager?.Dispose();
        }
        catch { }
        System.Windows.Application.Current.Shutdown();
    }

    private void BtnMinimizeToTray_Click(object sender, RoutedEventArgs e)
    {
        if (!IsStandalone)
        {
            SaveCurrentProject(showNotification: false);
            ModernMessageBox.ShowSuccess("Sistem tepsisi simgesi bağımsız masaüstü modunda aktiftir. Verileriniz kaydedildi.", "Bilgi", GetParentWindow());
            return;
        }
        SaveCurrentProject(showNotification: false);
        if (_trayManager == null)
        {
            InitializeTrayIcon(GetParentWindow());
        }

        if (_trayManager != null)
        {
            _trayManager.MinimizeToTray();
        }
        else
        {
            GetParentWindow()?.Hide();
        }
    }

    private void BtnExportToDailyTrack_Click(object sender, RoutedEventArgs e)
    {
        if (PermissionCheck != null && !PermissionCheck.Invoke())
        {
            ModernMessageBox.ShowWarning("Bu işlem için yetkiniz bulunmamaktadır (Gözlemci Modu).", "Yetki Reddedildi", GetParentWindow());
            return;
        }

        if (_data.Solution == null || _data.Solution.Count == 0)
        {
            ModernMessageBox.ShowWarning("Aktarılacak ders programı bulunamadı.\n\nLütfen önce '⚡ Otomatik Dağıt' butonunu kullanarak dağıtımı tamamlayınız.", "Ders Programı Yok", GetParentWindow());
            return;
        }

        if (OnExportToDailyTrackRequested != null)
        {
            SaveCurrentProject(showNotification: false);
            OnExportToDailyTrackRequested.Invoke(_data);
        }
        else
        {
            ModernMessageBox.Show("Bu özellik Yönetici Uygulaması entegrasyonu ile çalışmaktadır.", "Bilgi", MessageBoxButton.OK, MessageBoxImage.Information, GetParentWindow());
        }
    }

    private void BtnExitApp_Click(object sender, RoutedEventArgs e)
    {
        if (!IsStandalone)
        {
            SaveCurrentProject(showNotification: false);
            ModernMessageBox.ShowSuccess("Ders dağıtım verileri güvenle kaydedildi.", "Bilgi", GetParentWindow());
            return;
        }
        if (ModernMessageBox.AskYesNo(
            "DagitPro programından tamamen çıkmak istediğinize emin misiniz?\n(Mevcut ders dağıtımı otomatik olarak kaydedilecektir.)",
            "Programdan Çıkış",
            GetParentWindow()))
        {
            ExitApplicationCompletely();
        }
    }

    public void HandleClosing(Window? win, System.ComponentModel.CancelEventArgs e)
    {
        if (!IsStandalone) return;
        if (_isExplicitExit)
        {
            try
            {
                SaveCurrentProject(showNotification: false);
                _trayManager?.Dispose();
            }
            catch { }
            return;
        }

        // Kapatma [X] tuşuna basıldığında program sistem tepsisine küçültülsün
        e.Cancel = true;
        try
        {
            SaveCurrentProject(showNotification: false);
            if (_trayManager == null)
            {
                InitializeTrayIcon(win ?? GetParentWindow());
            }

            if (_trayManager != null)
            {
                _trayManager.MinimizeToTray();
            }
            else
            {
                (win ?? GetParentWindow())?.Hide();
            }
        }
        catch
        {
            (win ?? GetParentWindow())?.Hide();
        }
    }

    private void SaveCurrentProject(bool showNotification = false)
    {
        if (PermissionCheck != null && !PermissionCheck.Invoke())
        {
            if (showNotification)
                ModernMessageBox.ShowWarning("Gözlemci modunda kaydetme yetkiniz bulunmamaktadır!", "Yetki Kısıtlaması", GetParentWindow());
            return;
        }
        try
        {
            if (_data == null) return;

            string targetDir = Services.FileManager.GetDefaultDocumentsDirectory();
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string originalExternalPath = _activeProjectFilePath;
            bool isExternal = false;

            if (string.IsNullOrEmpty(_activeProjectFilePath))
            {
                string activeName = Services.ProfileManager.GetActiveProfileFileName();
                _activeProjectFilePath = System.IO.Path.Combine(targetDir, activeName);
            }
            else
            {
                string currentDir = System.IO.Path.GetDirectoryName(_activeProjectFilePath) ?? "";
                if (!string.Equals(System.IO.Path.GetFullPath(currentDir), System.IO.Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase))
                {
                    isExternal = true;
                    string fName = System.IO.Path.GetFileName(_activeProjectFilePath);
                    string destPath = System.IO.Path.Combine(targetDir, fName);

                    if (System.IO.File.Exists(destPath))
                    {
                        var res = ModernMessageBox.Show(
                            $"'{fName}' isimli bir profil kayıt klasöründe zaten mevcut.\n\n" +
                            "Mevcut profilin üzerine yazılsın mı?\n\n" +
                            "• [Evet] : Mevcut profilin üzerine yaz\n" +
                            "• [Hayır] : Yeni bir profil olarak ekle (kopya adı ile)",
                            "Profil Çakışması",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question,
                            GetParentWindow());

                        if (res == MessageBoxResult.Cancel)
                        {
                            TxtStatus.Text = "⚠️ Kaydetme işlemi iptal edildi.";
                            return;
                        }

                        if (res == MessageBoxResult.Yes)
                        {
                            _activeProjectFilePath = destPath;
                        }
                        else
                        {
                            string baseName = System.IO.Path.GetFileNameWithoutExtension(fName);
                            string ext = System.IO.Path.GetExtension(fName);
                            string candidateName;
                            int counter = 1;
                            do
                            {
                                candidateName = counter == 1 ? $"{baseName}_kopya{ext}" : $"{baseName}_kopya_{counter}{ext}";
                                counter++;
                            } while (System.IO.File.Exists(System.IO.Path.Combine(targetDir, candidateName)));

                            _activeProjectFilePath = System.IO.Path.Combine(targetDir, candidateName);

                            if (!string.IsNullOrWhiteSpace(_data.SchoolName) && !_data.SchoolName.EndsWith("(Kopya)", StringComparison.OrdinalIgnoreCase))
                            {
                                _data.SchoolName = $"{_data.SchoolName} (Kopya)";
                                if (_data.SchoolInfo != null)
                                {
                                    _data.SchoolInfo.Name = _data.SchoolName;
                                }
                            }
                        }
                    }
                    else
                    {
                        _activeProjectFilePath = destPath;
                    }
                }
            }

            // 1. Profil klasöründeki dosyaya kaydet
            Services.FileManager.SaveProject(_activeProjectFilePath, _data);
            Services.ProfileManager.SetActiveProfile(System.IO.Path.GetFileName(_activeProjectFilePath));

            // 2. Harici bir konumdan açılmışsa, kullanıcının o harici dosyasını da senkronize et
            if (isExternal && !string.IsNullOrEmpty(originalExternalPath) && !string.Equals(originalExternalPath, _activeProjectFilePath, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Services.FileManager.SaveProject(originalExternalPath, _data);
                }
                catch { }
            }

            if (IsStandalone)
            {
                // Sadece bağımsız geliştirme modunda çalışma klasörlerini senkronize et (Yanikagil ise)
                try
                {
                    string currentDirFile = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Yanikagil_Ortaokulu.json");
                    if (currentDirFile != _activeProjectFilePath && System.IO.File.Exists(currentDirFile) && System.IO.Path.GetFileName(_activeProjectFilePath).Equals("Yanikagil_Ortaokulu.json", StringComparison.OrdinalIgnoreCase))
                    {
                        Services.FileManager.SaveProject(currentDirFile, _data);
                    }

                    var parent = System.IO.Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory)?.Parent?.Parent?.FullName;
                    if (!string.IsNullOrEmpty(parent))
                    {
                        string projDirFile = System.IO.Path.Combine(parent, "Yanikagil_Ortaokulu.json");
                        if (System.IO.File.Exists(projDirFile) && projDirFile != _activeProjectFilePath && System.IO.Path.GetFileName(_activeProjectFilePath).Equals("Yanikagil_Ortaokulu.json", StringComparison.OrdinalIgnoreCase))
                        {
                            Services.FileManager.SaveProject(projDirFile, _data);
                        }
                    }
                }
                catch { }
            }

            UpdateSchoolInfoUI();

            string fileName = System.IO.Path.GetFileName(_activeProjectFilePath);
            TxtStatus.Text = $"💾 Değişiklikler kaydedildi: {fileName} ({DateTime.Now:HH:mm:ss})";

            if (showNotification)
            {
                ModernMessageBox.ShowSuccess(
                    $"Tüm değişiklikler '{_data.SchoolName}' profiline başarıyla kaydedildi!\n\n" +
                    $"• Profil Dosyası: {fileName}\n" +
                    $"• Öğretmen Sayısı: {_data.Teachers.Count}\n" +
                    $"• Sınıf Sayısı: {_data.Classes.Count}\n" +
                    $"• Ders Atamaları: {_data.Assignments.Count}\n" +
                    $"• Dağıtılmış Ders Hücreleri: {_data.Solution.Count}",
                    "Okul Profili Kaydedildi",
                    GetParentWindow());
            }
        }
        catch (Exception ex)
        {
            if (showNotification)
            {
                ModernMessageBox.ShowError($"Kaydetme hatası:\n{ex.Message}", "Hata", GetParentWindow());
            }
            TxtStatus.Text = $"⚠️ Kaydetme hatası: {ex.Message}";
        }
    }

    public void ReloadProjectDataForYear()
    {
        try
        {
            if (_data != null && _data.Teachers.Count > 0 && !string.IsNullOrEmpty(_activeProjectFilePath))
            {
                Services.FileManager.SaveProject(_activeProjectFilePath, _data);
            }
        }
        catch { }

        _activeProjectFilePath = "";
        LoadDefaultSchoolData();
        UpdateSchoolInfoUI();
        RefreshEntityList();
        BuildTimetableGrid();
        UpdateAssignedLessonsPanel();
    }

    private void BtnSaveProject_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentProject(showNotification: true);
    }

    private void BtnSaveAsProject_Click(object sender, RoutedEventArgs e)
    {
        if (PermissionCheck != null && !PermissionCheck.Invoke())
        {
            ModernMessageBox.ShowWarning("Gözlemci modunda farklı kaydetme yetkiniz bulunmamaktadır!", "Yetki Kısıtlaması", GetParentWindow());
            return;
        }
        var sfd = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Okul Ayarlarını ve Ders Programını Farklı Kaydet",
            Filter = "DagitPro Proje Dosyası (*.json)|*.json|Tüm Dosyalar (*.*)|*.*",
            FileName = string.IsNullOrWhiteSpace(_data.SchoolName) ? "Okul_Ders_Programi.json" : $"{_data.SchoolName}_Ders_Programi.json",
            InitialDirectory = Services.FileManager.GetDefaultDocumentsDirectory()
        };

        if (!string.IsNullOrEmpty(_activeProjectFilePath) && System.IO.File.Exists(_activeProjectFilePath))
        {
            try
            {
                sfd.InitialDirectory = System.IO.Path.GetDirectoryName(_activeProjectFilePath);
            }
            catch { }
        }

        if (sfd.ShowDialog() == true)
        {
            try
            {
                Services.FileManager.SaveProject(sfd.FileName, _data);
                _activeProjectFilePath = sfd.FileName;
                Services.ProfileManager.SetActiveProfile(System.IO.Path.GetFileName(sfd.FileName));
                UpdateSchoolInfoUI();
                ModernMessageBox.ShowSuccess($"Tüm okul ayarları ve ders programı başarıyla kaydedildi!\n\nProfil: {System.IO.Path.GetFileName(sfd.FileName)}\n\nBu ayarları dilediğiniz zaman 'Kayıtlı Ayarları Yükle' butonundan tekrar yükleyebilirsiniz.", "Farklı Kaydet", GetParentWindow());
                TxtStatus.Text = $"Kayıt yapıldı: {System.IO.Path.GetFileName(sfd.FileName)}";
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Kaydetme hatası: {ex.Message}", "Hata", GetParentWindow());
            }
        }
    }

    private void BtnOpenSchoolInfo_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.SchoolInfoDialog(_data, _activeProjectFilePath) { Owner = GetParentWindow() };

        // Dialog içerisindeki açılır listeden başka bir okul seçildiği anda anında o profile geç
        dlg.OnProfileSwitched = (newData, newPath) =>
        {
            SwitchToProfile(newPath, newData);
        };

        var result = dlg.ShowDialog();
        if (result == true || dlg.ProfileSwitched)
        {
            SwitchToProfile(dlg.ResultFilePath, dlg.ResultData);
        }
    }

    private void BtnOpenLessonHours_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.LessonHoursDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            RenderTimetable();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Ders saatleri ve zaman tablosu güncellendi ve kaydedildi.";
            ModernMessageBox.Show("Ders saatleri ve zaman tablosu başarıyla güncellendi.\n\nÇizelge ve çıktılarda bu saatler geçerli olacaktır.", "Ders Saatleri Kaydedildi", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnAbout_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.AboutDialog(IsStandalone) { Owner = GetParentWindow() };
        dlg.ShowDialog();
    }

    private void BtnOpenTeachers_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.TeachersDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(_data);
            RefreshEntityList();
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Öğretmen listesi ve müsaitlikleri güncellendi ve kaydedildi.";
        }
    }

    private void BtnOpenClasses_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.ClassesDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(_data);
            RefreshEntityList();
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Sınıf listesi güncellendi ve kaydedildi.";
        }
    }

    private void BtnOpenSubjects_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.SubjectsDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(_data);
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Ders listesi güncellendi ve kaydedildi.";
        }
    }

    private void BtnOpenClassCurriculum_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.ClassCurriculumDialog(_data) { Owner = GetParentWindow() };
        bool? res = dlg.ShowDialog();
        if (res == true || dlg.HasChanges)
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(_data);
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Sınıf dersleri ve müfredat güncellendi ve kaydedildi.";
            AddAiMessage($"Sınıf dersleri ve müfredat güncellendi. Toplam {_data.Assignments.Count} ders tanımlı.");
        }
    }

    private void BtnOpenAssignments_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.AssignmentsDialog(_data) { Owner = GetParentWindow() };
        bool? res = dlg.ShowDialog();
        if (res == true || dlg.HasChanges)
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(_data);
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Ders atamaları güncellendi ve kaydedildi.";
            AddAiMessage($"Ders atamaları güncellendi ve kaydedildi. Toplam {_data.Assignments.Count} ders tanımlı. 'Otomatik Dağıt' butonuna basarak yeni dağıtımı yapabilirsiniz.");
        }
    }

    private void BtnOpenClassrooms_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.ClassroomsDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.Synchronize(_data);
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Özel derslik listesi güncellendi ve kaydedildi.";
        }
    }

    private void BtnOpenPrintReports_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.PrintReportDialog(_data) { Owner = GetParentWindow() };
        dlg.ShowDialog();
    }

    private void BtnOpenConstraints_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.ConstraintsDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Kısıtlamalar güncellendi ve kaydedildi.";
        }
    }

    private void BtnOpenCourses_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Views.CoursesDialog(_data) { Owner = GetParentWindow() };
        if (dlg.ShowDialog() == true)
        {
            BuildTimetableGrid();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = $"Kurslar (DYK) güncellendi. Toplam {_data.Courses.Count} kurs seansı tanımlı.";
        }
    }

    private void BtnOpenDocumentsFolder_Click(object sender, RoutedEventArgs e)
    {
        Services.FileManager.OpenDocumentsDirectoryInExplorer();
    }

    private void BtnOpenProject_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Kayıtlı Okul Ayarlarını ve Ders Programını Seçin",
            Filter = "DagitPro Proje Dosyası (*.json)|*.json|Tüm Dosyalar (*.*)|*.*",
            InitialDirectory = Services.FileManager.GetDefaultDocumentsDirectory()
        };

        if (!string.IsNullOrEmpty(_activeProjectFilePath) && System.IO.File.Exists(_activeProjectFilePath))
        {
            try
            {
                ofd.InitialDirectory = System.IO.Path.GetDirectoryName(_activeProjectFilePath);
            }
            catch { }
        }

        if (ofd.ShowDialog() == true)
        {
            try
            {
                var loaded = Services.FileManager.LoadProject(ofd.FileName);
                if (loaded != null)
                {
                    _data = loaded;
                    _activeProjectFilePath = ofd.FileName;
                    string docsDir = Services.FileManager.GetDefaultDocumentsDirectory();
                    string selectedDir = System.IO.Path.GetDirectoryName(ofd.FileName) ?? "";
                    if (string.Equals(System.IO.Path.GetFullPath(selectedDir), System.IO.Path.GetFullPath(docsDir), StringComparison.OrdinalIgnoreCase))
                    {
                        Services.ProfileManager.SetActiveProfile(System.IO.Path.GetFileName(ofd.FileName));
                    }
                    _history.Clear();
                    UpdateSchoolInfoUI();

                    if (_isClassView && _data.Classes.Count > 0)
                    {
                        _selectedEntityName = _data.Classes[0].Name;
                    }
                    else if (!_isClassView && _data.Teachers.Count > 0)
                    {
                        _selectedEntityName = _data.Teachers[0].Name;
                    }

                    RefreshEntityList();
                    BuildTimetableGrid();
                    UpdateAssignedLessonsPanel();
                    TxtStatus.Text = $"Kayıtlı ayarlar yüklendi: {System.IO.Path.GetFileName(ofd.FileName)}";
                    ModernMessageBox.ShowSuccess(
                        $"Kayıtlı okul ayarları ve ders programı başarıyla yüklendi!\n\n" +
                        $"• Okul: {_data.SchoolName}\n" +
                        $"• Öğretmen Sayısı: {_data.Teachers.Count}\n" +
                        $"• Sınıf Sayısı: {_data.Classes.Count}\n" +
                        $"• Ders Atamaları: {_data.Assignments.Count}\n" +
                        $"• Dağıtılmış Dersler: {_data.Solution.Count} saat",
                        "Ayarlar Yüklendi",
                        GetParentWindow());
                    AddAiMessage($"'{System.IO.Path.GetFileName(ofd.FileName)}' dosyasındaki tüm okul ayarları, öğretmen kısıtlamaları ve ders programı başarıyla yüklendi.");
                }
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Yükleme hatası: {ex.Message}", "Hata", GetParentWindow());
            }
        }
    }

    private void BtnImportKkk_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "kkk.zip / E-Müfredat (*.zip;*.bin)|*.zip;*.bin|Tüm Dosyalar (*.*)|*.*",
            Title = "kkk.zip veya E-Müfredat Yedek Dosyasını Seçin"
        };

        if (ofd.ShowDialog() == true)
        {
            try
            {
                var imported = Services.KkkImporter.ImportFromFile(ofd.FileName);
                _data = imported;
                SaveCurrentProject(showNotification: false);
                UpdateSchoolInfoUI();
                if (_data.Classes.Count > 0) _selectedEntityName = _data.Classes[0].Name;
                RefreshEntityList();
                BuildTimetableGrid();
                UpdateAssignedLessonsPanel();
                ModernMessageBox.ShowSuccess($"'{System.IO.Path.GetFileName(ofd.FileName)}' dosyasından okul verileri başarıyla aktarıldı ve kaydedildi!\n\n• Okul: {_data.SchoolName}\n• Sınıflar: {_data.Classes.Count}\n• Öğretmenler: {_data.Teachers.Count}\n• Ders Atamaları: {_data.Assignments.Count}\n• Dağıtılmış Saat: {_data.Solution.Count}", "İçe Aktarma Başarılı", GetParentWindow());
                TxtStatus.Text = $"✓ {_data.SchoolName} aktarıldı ve kaydedildi ({_data.Assignments.Count} ders).";
                AddAiMessage($"Harika! '{System.IO.Path.GetFileName(ofd.FileName)}' dosyasından {_data.Teachers.Count} öğretmen ve {_data.Classes.Count} sınıf başarıyla içe aktarıldı ve kaydedildi.");
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Dosya aktarılırken hata oluştu:\n{ex.Message}", "Hata", GetParentWindow());
            }
        }
    }

    // ATANAN DERSLER (MÜFREDAT) KART ÇEKMECESİ GÜNCELLEME
    private void UpdateAssignedLessonsPanel()
    {
        if (IcAssignedLessons == null || TxtAssignedHeader == null || TxtAssignedCount == null) return;

        var list = new System.Collections.Generic.List<AssignedLessonCardViewModel>();

        if (_isClassView)
        {
            var currentClass = _data.Classes.FirstOrDefault(c => c.Name == _selectedEntityName);
            var asgns = _data.Assignments.Where(a => 
                (currentClass != null && a.ClassId == currentClass.Id) || string.Equals(a.ClassName, _selectedEntityName, StringComparison.OrdinalIgnoreCase)).ToList();
            int totalHours = asgns.Sum(a => a.TotalHours);
            TxtAssignedHeader.Text = $"📋 {_selectedEntityName} Sınıfına Atanan Dersler:";
            TxtAssignedCount.Text = $"({asgns.Count} ders, toplam {totalHours} saat)";
            if (TxtSelectedStats != null) TxtSelectedStats.Text = $"Haftalık Ders: {totalHours} saat";

            foreach (var a in asgns)
            {
                list.Add(new AssignedLessonCardViewModel
                {
                    HeaderText = a.SubjectName,
                    SubText = $"👨‍🏫 {a.TeacherName}",
                    DetailText = $"{a.TotalHours} Saat • Blok: {a.BlockDistribution}",
                    BorderBrushColor = GetCachedBrush(a.SubjectColor, Brushes.DodgerBlue)
                });
            }
        }
        else
        {
            var currentTeacher = _data.Teachers.FirstOrDefault(t => t.Name == _selectedEntityName);
            var asgns = _data.Assignments.Where(a => 
                (currentTeacher != null && !string.IsNullOrEmpty(a.TeacherId) && a.TeacherId == currentTeacher.Id) || string.Equals(a.TeacherName, _selectedEntityName, StringComparison.OrdinalIgnoreCase)).ToList();
            int totalHours = asgns.Sum(a => a.TotalHours);
            TxtAssignedHeader.Text = $"📋 {_selectedEntityName} Öğretmenine Atanan Dersler:";
            TxtAssignedCount.Text = $"({asgns.Count} ders, toplam {totalHours} saat)";
            if (TxtSelectedStats != null) TxtSelectedStats.Text = $"Haftalık Yük: {totalHours} saat";

            foreach (var a in asgns)
            {
                list.Add(new AssignedLessonCardViewModel
                {
                    HeaderText = $"🏫 {a.ClassName} - {a.SubjectName}",
                    SubText = $"Haftalık: {a.TotalHours} Saat",
                    DetailText = $"Blok: {a.BlockDistribution}",
                    BorderBrushColor = GetCachedBrush(a.SubjectColor, Brushes.DodgerBlue)
                });
            }
        }

        IcAssignedLessons.ItemsSource = list;
    }

    private void BtnEditSelectedAssignments_Click(object sender, RoutedEventArgs e)
    {
        string? initClass = _isClassView ? _selectedEntityName : null;
        string? initTeacher = !_isClassView ? _selectedEntityName : null;

        var dlg = new Views.AssignmentsDialog(_data, initClass, initTeacher) { Owner = GetParentWindow() };
        bool? res = dlg.ShowDialog();
        if (res == true || dlg.HasChanges)
        {
            RenderTimetable();
            UpdateAssignedLessonsPanel();
            SaveCurrentProject(showNotification: false);
            TxtStatus.Text = "Ders atamaları güncellendi ve kaydedildi.";
            AddAiMessage($"Ders atamaları güncellendi ve kaydedildi. Toplam {_data.Assignments.Count} ders tanımlı.");
        }
    }

    private void BtnToggleAssignedDrawer_Click(object sender, RoutedEventArgs e)
    {
        if (SvAssignedLessons.Visibility == Visibility.Visible)
        {
            SvAssignedLessons.Visibility = Visibility.Collapsed;
            BtnToggleAssignedDrawer.Content = "▼ Göster";
        }
        else
        {
            SvAssignedLessons.Visibility = Visibility.Visible;
            BtnToggleAssignedDrawer.Content = "▲ Gizle";
        }
    }
}

public class AssignedLessonCardViewModel
{
    public string HeaderText { get; set; } = string.Empty;
    public string SubText { get; set; } = string.Empty;
    public string DetailText { get; set; } = string.Empty;
    public Brush BorderBrushColor { get; set; } = Brushes.DodgerBlue;
}