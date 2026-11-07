using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Engine;

namespace AscTimetableCS.Wpf.Views;

public partial class SolveProgressDialog : Window
{
    public SolverResult? Result { get; private set; }
    public bool IsCancelled { get; private set; } = false;

    private readonly TimetableData _data;
    private readonly TimetableSolver _solver;
    private readonly CancellationTokenSource _cts = new();
    private readonly DispatcherTimer _timer = new();
    private readonly Stopwatch _stopwatch = new();
    private readonly ObservableCollection<ConstraintSatisfactionItem> _metricsCollection = new();
    private readonly bool _isAlternative = false;
    private bool _isRunning = false;
    private bool _isClosingAllowed = false;
    private bool _acceptBestRequested = false;
    private Task<SolverResult>? _solveTask = null;

    private long _lastSolutionCount = 0;
    private int _lastSolutionQuality = 0;
    private TimeSpan _lastSolutionTime = TimeSpan.Zero;
    private string _lastSolutionTimeStr = "";

    private enum StepState { Pending, Active, Done }

    public SolveProgressDialog(TimetableData data, TimetableSolver solver, bool isAlternative = false)
    {
        InitializeComponent();
        _data = data;
        _solver = solver;
        _isAlternative = isAlternative;

        Loaded += SolveProgressDialog_Loaded;
    }

    private void SolveProgressDialog_Loaded(object sender, RoutedEventArgs e)
    {
        // 1. İstatistikleri ve Başlık Bilgilerini Doldur
        string sName = string.IsNullOrWhiteSpace(_data.SchoolName) ? "Okul Ders Dağıtımı" : _data.SchoolName;
        TxtHeaderTitle.Text = _isAlternative ? "ALTERNATİF DERS DAĞITIMI YAPILIYOR" : "OTOMATİK DERS DAĞITIMI YAPILIYOR";
        TxtSchoolTitle.Text = _isAlternative 
            ? $"{sName} • DagitPro Alternatif Optimizasyon Motoru" 
            : $"{sName} • DagitPro Akıllı Optimizasyon Motoru";
        TxtStageTitle.Text = _isAlternative 
            ? "Alternatif ders atamaları analiz ediliyor..." 
            : "Ders atamaları analiz ediliyor...";
        TxtStepLabel4.Text = _isAlternative 
            ? "4. DagitPro Alternatif Optimizasyon Motoru" 
            : "4. DagitPro Akıllı Optimizasyon Motoru";

        int totalHours = _data.Assignments.Sum(a => a.TotalHours);
        TxtStatTeachers.Text = _data.Teachers.Count.ToString();
        TxtStatClasses.Text = _data.Classes.Count.ToString();
        TxtStatHours.Text = $"{totalHours} saat";
        
        // Akıllı Tahmini Süre Aralığı Hesabı
        var (minSec, maxSec) = TimetableSolver.EstimateSolveDurationRange(_data);
        TxtStatEstimated.Text = $"~{minSec}-{maxSec} sn";

        // Süre Sınırı (0 ise Süresiz)
        TxtStatTimeout.Text = _data.Constraints.SolverTimeoutSeconds <= 0 
            ? "Süresiz" 
            : $"{_data.Constraints.SolverTimeoutSeconds} sn";

        // 2. Kural Karnesini İlk Değerlerle Doldur
        InitInitialMetrics();

        // 3. Zamanlayıcıyı Başlat (Geçen Süre Sayacı ve Canlı Durum Takibi)
        _stopwatch.Start();
        _timer.Interval = TimeSpan.FromMilliseconds(100);
        _timer.Tick += (s, ev) =>
        {
            var el = _stopwatch.Elapsed;
            string timeFormatted = $"{el.Minutes:D2}:{el.Seconds:D2} sn";
            TxtElapsedHeader.Text = timeFormatted;

            // Eğer bir çözüm bulunmuşsa ve üzerinden 4 saniyeden fazla geçmişse arama durumunu canlı güncelle
            if (_lastSolutionCount > 0)
            {
                int idleSec = (int)(el - _lastSolutionTime).TotalSeconds;
                if (idleSec >= 4)
                {
                    TxtLiveSolutionDetail.Text = $"[{_lastSolutionTimeStr} sn] Çözüm #{_lastSolutionCount} aktif (Kalite: %{_lastSolutionQuality}) • Son {idleSec} saniyedir daha yüksek bir çözüm aranıyor... Dilediğiniz an 'Mevcut En İyiyi Al' diyerek bitirebilirsiniz.";
                }
            }
        };
        _timer.Start();

        // 4. Dağıtım Sürecini Başlat
        RunSolveAsync();
    }

    private async void RunSolveAsync()
    {
        _isRunning = true;
        try
        {
            _solveTask = Task.Run(() =>
            {
                return _solver.Solve(
                    _data,
                    enableDiagnostic: true,
                    // Non-blocking asenkron bildirim: Motor asla arayüz çizimini beklemez, arayüz takılmaz
                    onProgress: (p) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ApplyProgress(p)),
                    cancellationToken: _cts.Token,
                    isAlternative: _isAlternative,
                    acceptBestRequested: () => _acceptBestRequested
                );
            });
            Result = await _solveTask;
        }
        catch (OperationCanceledException)
        {
            Result = new SolverResult
            {
                Success = false,
                Message = "Ders dağıtımı kullanıcı tarafından iptal edildi."
            };
        }
        catch (Exception ex)
        {
            try
            {
                string logDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DagitPro", "Logs");
                System.IO.Directory.CreateDirectory(logDir);
                string logFile = System.IO.Path.Combine(logDir, "solver_errors.log");
                System.IO.File.AppendAllText(logFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
            }
            catch { }

            Console.WriteLine($"[Solver Error] {ex}");
            Result = new SolverResult
            {
                Success = false,
                Message = $"Dağıtım sırasında beklenmeyen bir hata oluştu:\n{ex.Message}"
            };
        }
        finally
        {
            _isRunning = false;
            try { _timer.Stop(); } catch { }
            try { _stopwatch.Stop(); } catch { }
        }

        if (_cts.IsCancellationRequested && !_acceptBestRequested)
        {
            IsCancelled = true;
            _isClosingAllowed = true;
            try
            {
                if (IsLoaded)
                {
                    DialogResult = false;
                    Close();
                }
            }
            catch { }
            return;
        }

        if (Result != null && Result.Success)
        {
            SetStep(1, StepState.Done, "Tamamlandı");
            SetStep(2, StepState.Done, "Tamamlandı");
            SetStep(3, StepState.Done, "Tamamlandı");
            SetStep(4, StepState.Done, "Tamamlandı");

            PbProgress.Value = 100;
            TxtPercent.Text = "%100";
            string solveWord = _isAlternative ? "Alternatif Ders Dağıtımı" : "Ders Dağıtımı";
            TxtStageTitle.Text = $"✓ {solveWord} Başarıyla Tamamlandı!";
            TxtStageDetail.Text = $"{Result.SolveDurationSeconds} saniyede sıfır çakışmayla tüm dersler yerleştirildi.";
            TxtFooterStatus.Text = "✓ Çizelgeye aktarılıyor...";

            await Task.Delay(350);
            _isClosingAllowed = true;
            DialogResult = true;
            Close();
        }
        else
        {
            _isClosingAllowed = true;
            DialogResult = false;
            Close();
        }
    }

    private void ApplyProgress(SolverProgressInfo p)
    {
        TxtStageTitle.Text = p.Stage;
        TxtStageDetail.Text = p.Detail;
        PbProgress.Value = p.Percent;
        TxtPercent.Text = $"%{p.Percent}";
        TxtFooterStatus.Text = p.Detail;

        if (p.ConstraintMetrics != null && p.ConstraintMetrics.Count > 0)
        {
            foreach (var incoming in p.ConstraintMetrics)
            {
                var existing = _metricsCollection.FirstOrDefault(m => m.Name == incoming.Name);
                if (existing != null)
                {
                    existing.TargetText = incoming.TargetText;
                    existing.TargetPercent = incoming.TargetPercent;
                    existing.AchievedPercent = incoming.AchievedPercent;
                    existing.StatusText = incoming.StatusText;
                }
                else
                {
                    _metricsCollection.Add(incoming);
                }
            }
        }

        if (p.HasFeasibleSolution)
        {
            BtnAcceptBest.IsEnabled = true;
            BrdSolutionBadge.Background = new SolidColorBrush(Color.FromRgb(209, 250, 229));
            TxtSolutionBadge.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
            TxtSolutionBadge.Text = p.SolutionCount <= 1 ? "🟢 ÇAKIŞMASIZ ÇÖZÜM BULUNDU" : "✨ DAHA İYİ ÇÖZÜM BULUNDU";
            TxtSolutionCount.Text = $"Çözüm #{p.SolutionCount} Aktif";
            TxtQualityScore.Text = $"Kalite: %{p.QualityScore}";

            if (p.SolutionCount > _lastSolutionCount)
            {
                _lastSolutionCount = p.SolutionCount;
                _lastSolutionQuality = p.QualityScore;
                _lastSolutionTime = _stopwatch.Elapsed;
                _lastSolutionTimeStr = $"{_lastSolutionTime.Minutes:D2}:{_lastSolutionTime.Seconds:D2}";
            }

            string elapsedStr = $"{_stopwatch.Elapsed.Minutes:D2}:{_stopwatch.Elapsed.Seconds:D2}";
            TxtLiveSolutionDetail.Text = $"[{elapsedStr} sn] Çözüm #{p.SolutionCount} bulundu (Kalite: %{p.QualityScore}). Tüm sınıflar ve öğretmenler çakışmasız yerleştirildi. Dilediğiniz an 'Mevcut En İyiyi Al' butonuna basarak bu programı uygulayabilirsiniz.";
            BtnAcceptBest.Content = $"✨ Mevcut En İyiyi Al ve Bitir (%{p.QualityScore} Kaliteyle Uygula)";
        }
        else
        {
            TxtQualityScore.Text = $"İlerleme: %{p.Percent}";
            TxtLiveSolutionDetail.Text = p.Detail;
        }

        if (p.Percent <= 25)
        {
            SetStep(1, StepState.Active, "İnceleniyor...");
            SetStep(2, StepState.Pending, "Bekliyor");
            SetStep(3, StepState.Pending, "Bekliyor");
            SetStep(4, StepState.Pending, "Bekliyor");
        }
        else if (p.Percent <= 45)
        {
            SetStep(1, StepState.Done, "Tamamlandı");
            SetStep(2, StepState.Active, "Kuruluyor...");
            SetStep(3, StepState.Pending, "Bekliyor");
            SetStep(4, StepState.Pending, "Bekliyor");
        }
        else if (p.Percent <= 65)
        {
            SetStep(1, StepState.Done, "Tamamlandı");
            SetStep(2, StepState.Done, "Tamamlandı");
            SetStep(3, StepState.Active, "Yükleniyor...");
            SetStep(4, StepState.Pending, "Bekliyor");
        }
        else if (p.Percent < 95)
        {
            SetStep(1, StepState.Done, "Tamamlandı");
            SetStep(2, StepState.Done, "Tamamlandı");
            SetStep(3, StepState.Done, "Tamamlandı");
            SetStep(4, StepState.Active, "Çözülüyor...");
        }
        else
        {
            SetStep(1, StepState.Done, "Tamamlandı");
            SetStep(2, StepState.Done, "Tamamlandı");
            SetStep(3, StepState.Done, "Tamamlandı");
            SetStep(4, StepState.Done, "Tamamlandı");
        }
    }

    private void SetStep(int stepIndex, StepState state, string statusText)
    {
        var iconBlock = stepIndex switch
        {
            1 => TxtStepIcon1,
            2 => TxtStepIcon2,
            3 => TxtStepIcon3,
            4 => TxtStepIcon4,
            _ => null
        };

        var labelBlock = stepIndex switch
        {
            1 => TxtStepLabel1,
            2 => TxtStepLabel2,
            3 => TxtStepLabel3,
            4 => TxtStepLabel4,
            _ => null
        };

        var statusBlock = stepIndex switch
        {
            1 => TxtStepStatus1,
            2 => TxtStepStatus2,
            3 => TxtStepStatus3,
            4 => TxtStepStatus4,
            _ => null
        };

        if (iconBlock == null || labelBlock == null || statusBlock == null) return;

        statusBlock.Text = statusText;

        switch (state)
        {
            case StepState.Pending:
                iconBlock.Text = "⚪";
                labelBlock.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                labelBlock.FontWeight = FontWeights.Normal;
                statusBlock.Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                break;
            case StepState.Active:
                iconBlock.Text = "⚡";
                labelBlock.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                labelBlock.FontWeight = FontWeights.Bold;
                statusBlock.Foreground = new SolidColorBrush(Color.FromRgb(2, 132, 199));
                break;
            case StepState.Done:
                iconBlock.Text = "✅";
                labelBlock.Foreground = new SolidColorBrush(Color.FromRgb(6, 95, 70));
                labelBlock.FontWeight = FontWeights.SemiBold;
                statusBlock.Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                break;
        }
    }

    private void BtnAcceptBest_Click(object sender, RoutedEventArgs e)
    {
        _acceptBestRequested = true;
        BtnAcceptBest.IsEnabled = false;
        BtnCancel.IsEnabled = false;
        TxtStageTitle.Text = "✨ Mevcut En İyi Çözüm Alınıyor...";
        TxtStageDetail.Text = "Bulunan en yüksek puanlı çizelge hazırlanıyor, lütfen bekleyiniz...";
        TxtFooterStatus.Text = "Durduruluyor ve uygulanıyor...";
        _cts.Cancel();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        _acceptBestRequested = false;
        if (ModernMessageBox.AskYesNo(
            "Ders dağıtımı işlemi henüz tamamlanmadı.\n\nİşlemi kaydetmeden iptal etmek istediğinize emin misiniz?",
            "Dağıtımı İptal Et",
            this))
        {
            CancelSolve();
        }
    }

    private async void CancelSolve()
    {
        if (IsCancelled) return;
        _acceptBestRequested = false;
        IsCancelled = true;
        BtnCancel.IsEnabled = false;
        BtnAcceptBest.IsEnabled = false;
        TxtStageTitle.Text = "⚠️ Dağıtım İptal Ediliyor...";
        TxtStageDetail.Text = "Çözücü motoru durduruluyor, lütfen bekleyiniz...";
        TxtFooterStatus.Text = "İptal ediliyor...";

        try { _cts.Cancel(); } catch { }
        try { _timer.Stop(); } catch { }
        try { _stopwatch.Stop(); } catch { }

        if (_solveTask != null && !_solveTask.IsCompleted)
        {
            try
            {
                // Solver thread'inin temizce durmasını ve native C++ kaynaklarını serbest bırakmasını en fazla 1.2 sn bekle
                await Task.WhenAny(_solveTask, Task.Delay(1200));
            }
            catch { }
        }

        _isClosingAllowed = true;
        try
        {
            DialogResult = false;
            Close();
        }
        catch { }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isClosingAllowed && _isRunning)
        {
            if (ModernMessageBox.AskYesNo(
                "Ders dağıtımı işlemi devam ediyor.\n\nDağıtımı iptal etmek istediğinize emin misiniz?",
                "Dağıtım İptal Edilsin mi?",
                this))
            {
                _isClosingAllowed = true;
                e.Cancel = false;
                CancelSolve();
                return;
            }
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void InitInitialMetrics()
    {
        _metricsCollection.Clear();
        var c = _data.Constraints;
        if (c != null)
        {
            // 1. Dersler Arası Boşluk Sınırı
            _metricsCollection.Add(new ConstraintSatisfactionItem
            {
                Name = "Dersler Arası Boşluk Sınırı",
                Icon = "🛡️",
                TargetText = c.MaxConsecutiveGapsWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.MaxConsecutiveGapsWeight}",
                TargetPercent = c.MaxConsecutiveGapsWeight,
                AchievedPercent = 0,
                StatusText = "Hesaplanıyor..."
            });

            // 2. İlk ve Son Saate Yayma (Geniş Gün)
            if (c.KeepTeachersAtSchoolFullDay || _data.Teachers.Any(t => t.KeepAtSchoolFullDay))
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "İlk ve Son Saate Yayma (Geniş Gün)",
                    Icon = "⏰",
                    TargetText = c.SpreadFullDayWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.SpreadFullDayWeight}",
                    TargetPercent = c.SpreadFullDayWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 3. Aynı Sınıfa Peş Peşe Ders Yasağı
            if (c.PreventConsecutiveSameClassLessons)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Aynı Sınıfa Peş Peşe Ders Yasağı",
                    Icon = "👥",
                    TargetText = c.ConsecutiveSameClassLessonsWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.ConsecutiveSameClassLessonsWeight}",
                    TargetPercent = c.ConsecutiveSameClassLessonsWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 4. Sınıf Günlük Ders Saati Dengesi
            if (c.EnforceClassDailyBalance)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Sınıf Günlük Ders Saati Dengesi",
                    Icon = "⚖️",
                    TargetText = c.ClassDailyBalanceWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.ClassDailyBalanceWeight}",
                    TargetPercent = c.ClassDailyBalanceWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 5. Zor Derslerin Sabah Dağıtımı
            if (c.PreferHardLessonsInMorning)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Zor Derslerin Sabah Dağıtımı",
                    Icon = "🧠",
                    TargetText = c.PreferHardLessonsWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.PreferHardLessonsWeight}",
                    TargetPercent = c.PreferHardLessonsWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 6. Beden Eğitimi Sonrası Koruma
            if (c.ProtectPostPhysicalEducation)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Beden Eğitimi Sonrası Koruma",
                    Icon = "🏃",
                    TargetText = c.ProtectPostPEWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.ProtectPostPEWeight}",
                    TargetPercent = c.ProtectPostPEWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 7. Öğretmen Günlük Min. Ders Saati
            if (c.EnforceTeacherMinDailyLessons)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Öğretmen Günlük Min. Ders Saati",
                    Icon = "⏳",
                    TargetText = c.TeacherMinDailyLessonsWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.TeacherMinDailyLessonsWeight}",
                    TargetPercent = c.TeacherMinDailyLessonsWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 8. Öğretmen Günlük Ders Yükü Adaleti
            if (c.EnforceTeacherDailyBalance)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Öğretmen Günlük Ders Yükü Adaleti",
                    Icon = "📊",
                    TargetText = c.TeacherDailyBalanceWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.TeacherDailyBalanceWeight}",
                    TargetPercent = c.TeacherDailyBalanceWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 9. Sınıflarda Peş Peşe Ağır Ders Sınırı
            if (c.PreventConsecutiveHeavyLessons)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Sınıflarda Peş Peşe Ağır Ders Sınırı",
                    Icon = "🛑",
                    TargetText = c.ConsecutiveHeavyLessonsWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.ConsecutiveHeavyLessonsWeight}",
                    TargetPercent = c.ConsecutiveHeavyLessonsWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 10. Senkronize / Sabit Ders Kısıtı
            if (c.SynchronizeSpecificSubject && !string.IsNullOrWhiteSpace(c.SynchronizedSubjectName))
            {
                string targetSubj = c.SynchronizedSubjectName.Trim();
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = $"Senkronize Ders ({targetSubj})",
                    Icon = "🔗",
                    TargetText = c.SynchronizeSubjectWeight >= 100 ? "%100 (Zorunlu)" : $"%{c.SynchronizeSubjectWeight}",
                    TargetPercent = c.SynchronizeSubjectWeight,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 11. Sınıflarda Günlük Ağır Ders Sınırı
            if (c.PreventHeavyDaysForClasses)
            {
                int maxHeavy = c.MaxHeavyHoursPerDay > 0 ? c.MaxHeavyHoursPerDay : 4;
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Sınıf Günlük Maks. Ağır Ders Sınırı",
                    Icon = "📚",
                    TargetText = $"%100 (Maks {maxHeavy}s)",
                    TargetPercent = 100,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 12. Ders Blokları Arası Gün Boşluğu
            if (c.EnforceMinDaySpanBetweenBlocks)
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Ders Blokları Arası Gün Yayılımı",
                    Icon = "📆",
                    TargetText = "%100 (Yayılım)",
                    TargetPercent = 100,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }

            // 13. Öğretmen Boş Gün Tercihleri
            if (_data.Teachers.Any(t => t.PreferredFreeDay >= 0 && t.PreferredFreeDay < c.DaysPerWeek))
            {
                _metricsCollection.Add(new ConstraintSatisfactionItem
                {
                    Name = "Öğretmen Boş Gün Tercihleri",
                    Icon = "📅",
                    TargetText = "%100 (Zorunlu)",
                    TargetPercent = 100,
                    AchievedPercent = 0,
                    StatusText = "Hesaplanıyor..."
                });
            }
        }
        ItemsConstraintMetrics.ItemsSource = _metricsCollection;
    }
}
