using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AscTimetableCS.Core.Models;

public class Teacher : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public string Id { get; set; } = Guid.NewGuid().ToString();
    
    private string _name = string.Empty;
    public string Name 
    { 
        get => _name; 
        set { if (_name != value) { _name = value; OnPropertyChanged(); } } 
    }

    private string _shortCode = string.Empty;
    public string ShortCode 
    { 
        get => _shortCode; 
        set { if (_shortCode != value) { _shortCode = value; OnPropertyChanged(); } } 
    }

    private string _branch = string.Empty;
    public string Branch 
    { 
        get => _branch; 
        set { if (_branch != value) { _branch = value; OnPropertyChanged(); } } 
    }

    public string ColorHex { get; set; } = "#3498db";

    private int _maxHoursPerDay = 7;
    public int MaxHoursPerDay 
    { 
        get => _maxHoursPerDay; 
        set { if (_maxHoursPerDay != value) { _maxHoursPerDay = value; OnPropertyChanged(); } } 
    }

    private int _minHoursPerDay = 2;
    public int MinHoursPerDay 
    { 
        get => _minHoursPerDay; 
        set { if (_minHoursPerDay != value) { _minHoursPerDay = value; OnPropertyChanged(); } } 
    }

    public int MaxHoursPerWeek { get; set; } = 30;

    private int _maxDaysPerWeek = 5;
    public int MaxDaysPerWeek 
    { 
        get => _maxDaysPerWeek; 
        set { if (_maxDaysPerWeek != value) { _maxDaysPerWeek = value; OnPropertyChanged(); } } 
    }

    private int _maxConsecutiveLessons = 4;
    public int MaxConsecutiveLessons 
    { 
        get => _maxConsecutiveLessons; 
        set { if (_maxConsecutiveLessons != value) { _maxConsecutiveLessons = value; OnPropertyChanged(); } } 
    }

    private int _maxGapsPerDay = 2;
    public int MaxGapsPerDay 
    { 
        get => _maxGapsPerDay; 
        set { if (_maxGapsPerDay != value) { _maxGapsPerDay = value; OnPropertyChanged(); } } 
    }

    private bool _keepAtSchoolFullDay = false;
    // Özel aSc/Kaşif Kuralı: Öğretmeni ilk ve son ders saatine yayarak gün boyu okulda tutma (arada boşluk verebilme)
    public bool KeepAtSchoolFullDay
    {
        get => _keepAtSchoolFullDay;
        set { if (_keepAtSchoolFullDay != value) { _keepAtSchoolFullDay = value; OnPropertyChanged(); } }
    }

    private int _flexibleFreeDaysCount = 0;
    // Özel Talep: Belirli bir gün değil, haftada "mümkün olan 1, 2 veya 3 gün" boşluk bırakabilme
    public int FlexibleFreeDaysCount
    {
        get => _flexibleFreeDaysCount;
        set
        {
            if (_flexibleFreeDaysCount != value)
            {
                _flexibleFreeDaysCount = value;
                if (_flexibleFreeDaysCount > 0) _preferredFreeDay = -1;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PreferredFreeDayName));
            }
        }
    }

    private int _preferredFreeDay = -1;
    public int PreferredFreeDay 
    { 
        get => _preferredFreeDay; 
        set 
        { 
            if (_preferredFreeDay != value) 
            { 
                _preferredFreeDay = value; 
                if (_preferredFreeDay >= 0) _flexibleFreeDaysCount = 0;
                OnPropertyChanged(); 
                OnPropertyChanged(nameof(PreferredFreeDayName)); 
            } 
        } 
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string PreferredFreeDayName
    {
        get
        {
            if (FlexibleFreeDaysCount > 0)
                return $"Mümkün Olan {FlexibleFreeDaysCount} Gün";

            return PreferredFreeDay switch
            {
                0 => "Pazartesi",
                1 => "Salı",
                2 => "Çarşamba",
                3 => "Perşembe",
                4 => "Cuma",
                _ => "Yok"
            };
        }
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == "Yok")
            {
                PreferredFreeDay = -1;
                FlexibleFreeDaysCount = 0;
                MaxDaysPerWeek = 5;
                return;
            }

            if (value.StartsWith("Mümkün Olan") || value.Contains("Mümkün"))
            {
                int count = 1;
                var digits = new string(value.Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out int parsed) && parsed > 0)
                {
                    count = parsed;
                }
                PreferredFreeDay = -1;
                FlexibleFreeDaysCount = count;
                MaxDaysPerWeek = Math.Max(1, 5 - count);
                return;
            }

            int newDay = value switch
            {
                "Pazartesi" => 0,
                "Salı" => 1,
                "Çarşamba" => 2,
                "Perşembe" => 3,
                "Cuma" => 4,
                _ => -1
            };

            PreferredFreeDay = newDay;
            if (newDay >= 0)
            {
                FlexibleFreeDaysCount = 0;
                MaxDaysPerWeek = 4;
            }
        }
    }

    // Öğretmenin okula gelemeyeceği veya ders istemediği saatler
    public List<TimeSlot> UnavailableSlots { get; set; } = [];

    // Nöbetçi olduğu günler (0: Pazartesi ... 4: Cuma)
    public List<int> DutyDays { get; set; } = [];

    // ==========================================================
    // ÖĞRETMEN BAZLI ÖZEL KISITLAMA ALANLARI (MİRAS & GEÇERSİZ KILMA)
    // ==========================================================
    private bool _hasCustomConstraints = false;
    /// <summary>
    /// Bu öğretmen için okulun genel kısıtlamalarını geçersiz kılıp kişiye özel kuralları devreye sokar.
    /// </summary>
    public bool HasCustomConstraints
    {
        get => _hasCustomConstraints;
        set 
        { 
            if (_hasCustomConstraints != value) 
            { 
                _hasCustomConstraints = value; 
                OnPropertyChanged(); 
                OnPropertyChanged(nameof(CustomStatusBadge)); 
                OnPropertyChanged(nameof(DisplayNameWithBadge)); 
            } 
        }
    }

    private int _customMaxConsecutiveGaps = 1;
    /// <summary>
    /// Öğretmene özel peş peşe (ardışık) boşluk limiti (0: Boşluk yasak, 1: En fazla 1 saat, 2: En fazla 2 saat, 99: Serbest)
    /// </summary>
    public int CustomMaxConsecutiveGaps
    {
        get => _customMaxConsecutiveGaps;
        set { if (_customMaxConsecutiveGaps != value) { _customMaxConsecutiveGaps = value; OnPropertyChanged(); } }
    }

    private int _customMaxConsecutiveGapsWeight = 100;
    /// <summary>
    /// Öğretmene özel peş peşe boşluk kuralı önem/ağırlık derecesi (%0 - %100)
    /// </summary>
    public int CustomMaxConsecutiveGapsWeight
    {
        get => _customMaxConsecutiveGapsWeight;
        set { if (_customMaxConsecutiveGapsWeight != value) { _customMaxConsecutiveGapsWeight = value; OnPropertyChanged(); } }
    }

    private int _customSpreadFullDayWeight = 80;
    /// <summary>
    /// Öğretmene özel ilk ve son saate yayma (geniş gün) önem derecesi (%0 - %100)
    /// </summary>
    public int CustomSpreadFullDayWeight
    {
        get => _customSpreadFullDayWeight;
        set { if (_customSpreadFullDayWeight != value) { _customSpreadFullDayWeight = value; OnPropertyChanged(); } }
    }

    private int _customMaxGapsPerWeek = 6;
    /// <summary>
    /// Öğretmene özel haftalık toplam pencere / boşluk limiti
    /// </summary>
    public int CustomMaxGapsPerWeek
    {
        get => _customMaxGapsPerWeek;
        set { if (_customMaxGapsPerWeek != value) { _customMaxGapsPerWeek = value; OnPropertyChanged(); } }
    }

    private bool _customEnforceMinDailyLessons = true;
    /// <summary>
    /// Öğretmene özel geldiği gün en az ders saati kuralı (1 saat için okula gelmeme)
    /// </summary>
    public bool CustomEnforceMinDailyLessons
    {
        get => _customEnforceMinDailyLessons;
        set { if (_customEnforceMinDailyLessons != value) { _customEnforceMinDailyLessons = value; OnPropertyChanged(); } }
    }

    private int _customMinDailyLessonsWeight = 80;
    /// <summary>
    /// Öğretmene özel min günlük ders kuralı ağırlığı (%0 - %100)
    /// </summary>
    public int CustomMinDailyLessonsWeight
    {
        get => _customMinDailyLessonsWeight;
        set { if (_customMinDailyLessonsWeight != value) { _customMinDailyLessonsWeight = value; OnPropertyChanged(); } }
    }

    private int _customFreeDayWeight = 100;
    /// <summary>
    /// Öğretmene özel boş gün (izin günü) öncelik ağırlığı (100: %100 Kesin Zorunlu, 90: %90 Yüksek Öncelikli, 70: %70 Esnek Tercih, 0: Kapalı)
    /// </summary>
    public int CustomFreeDayWeight
    {
        get => _customFreeDayWeight;
        set { if (_customFreeDayWeight != value) { _customFreeDayWeight = value; OnPropertyChanged(); } }
    }

    private bool _customEnforceMaxDaysPerWeek = true;
    /// <summary>
    /// Öğretmene özel haftalık maksimum gün sayısı / dersleri belirli günlere toplama kuralı
    /// </summary>
    public bool CustomEnforceMaxDaysPerWeek
    {
        get => _customEnforceMaxDaysPerWeek;
        set { if (_customEnforceMaxDaysPerWeek != value) { _customEnforceMaxDaysPerWeek = value; OnPropertyChanged(); } }
    }

    private bool _customDailyBalance = false;
    /// <summary>
    /// Öğretmene özel günlük ders yükü dengesi kuralı
    /// </summary>
    public bool CustomDailyBalance
    {
        get => _customDailyBalance;
        set { if (_customDailyBalance != value) { _customDailyBalance = value; OnPropertyChanged(); } }
    }

    private int _customDailyVariance = 2;
    /// <summary>
    /// Öğretmene özel günlük ders yükü dengesinde günler arası izin verilen maksimum fark
    /// </summary>
    public int CustomDailyVariance
    {
        get => _customDailyVariance;
        set { if (_customDailyVariance != value) { _customDailyVariance = value; OnPropertyChanged(); } }
    }

    private int _customDailyBalanceWeight = 80;
    /// <summary>
    /// Öğretmene özel günlük denge kuralı ağırlığı (%0 - %100)
    /// </summary>
    public int CustomDailyBalanceWeight
    {
        get => _customDailyBalanceWeight;
        set { if (_customDailyBalanceWeight != value) { _customDailyBalanceWeight = value; OnPropertyChanged(); } }
    }

    private bool _customPreventConsecutiveSameClass = true;
    /// <summary>
    /// Aynı sınıfa üst üste farklı ders/blok vermeme engeli (örn: Mat ardından Mat Uyg.)
    /// </summary>
    public bool CustomPreventConsecutiveSameClass
    {
        get => _customPreventConsecutiveSameClass;
        set { if (_customPreventConsecutiveSameClass != value) { _customPreventConsecutiveSameClass = value; OnPropertyChanged(); } }
    }

    private int _customConsecutiveSameClassWeight = 80;
    /// <summary>
    /// Aynı sınıfa üst üste farklı ders vermeme kuralı ağırlığı (%0 - %100)
    /// </summary>
    public int CustomConsecutiveSameClassWeight
    {
        get => _customConsecutiveSameClassWeight;
        set { if (_customConsecutiveSameClassWeight != value) { _customConsecutiveSameClassWeight = value; OnPropertyChanged(); } }
    }

    private bool _customSpreadLessonsOverDays = true;
    /// <summary>
    /// Öğretmenin ders bloklarını günlere yayma kuralı
    /// </summary>
    public bool CustomSpreadLessonsOverDays
    {
        get => _customSpreadLessonsOverDays;
        set { if (_customSpreadLessonsOverDays != value) { _customSpreadLessonsOverDays = value; OnPropertyChanged(); } }
    }

    private bool _customMinDaySpanBetweenBlocks = true;
    /// <summary>
    /// Öğretmenin ders blokları arasına gün boşluğu bırakma kuralı (ardışık gün yığılmasını önler)
    /// </summary>
    public bool CustomMinDaySpanBetweenBlocks
    {
        get => _customMinDaySpanBetweenBlocks;
        set { if (_customMinDaySpanBetweenBlocks != value) { _customMinDaySpanBetweenBlocks = value; OnPropertyChanged(); } }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string CustomStatusBadge => HasCustomConstraints ? "⭐ Özel Ayarlı" : "🌐 Genel Ayar";

    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayNameWithBadge => HasCustomConstraints ? $"⭐ {Name} ({Branch}) [Özel Ayarlı]" : $"{Name} ({Branch})";

    public override string ToString() => DisplayNameWithBadge;
}
