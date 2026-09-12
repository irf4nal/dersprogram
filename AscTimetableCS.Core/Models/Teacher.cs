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

    public int MinHoursPerDay { get; set; } = 2;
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

    public override string ToString() => $"{Name} ({Branch})";
}
