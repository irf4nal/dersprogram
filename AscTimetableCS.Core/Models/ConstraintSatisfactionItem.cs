using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AscTimetableCS.Core.Models;

public class ConstraintSatisfactionItem : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _icon = "📌";
    private string _targetText = "%100 (Zorunlu)";
    private int _targetPercent = 100;
    private int _achievedPercent = 100;
    private string _statusText = "0 İhlal";

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public string Icon
    {
        get => _icon;
        set => SetField(ref _icon, value);
    }

    public string TargetText
    {
        get => _targetText;
        set => SetField(ref _targetText, value);
    }

    public int TargetPercent
    {
        get => _targetPercent;
        set
        {
            if (SetField(ref _targetPercent, value))
                OnPropertyChanged(nameof(IsSatisfied));
        }
    }

    public int AchievedPercent
    {
        get => _achievedPercent;
        set
        {
            if (SetField(ref _achievedPercent, value))
                OnPropertyChanged(nameof(IsSatisfied));
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => SetField(ref _statusText, value);
    }

    public bool IsSatisfied => AchievedPercent >= TargetPercent;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
