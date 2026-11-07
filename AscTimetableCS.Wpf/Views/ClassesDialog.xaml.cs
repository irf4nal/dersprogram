using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class ClassesDialog : Window
{
    private readonly TimetableData _data;
    private SchoolClass? _currentClass;

    private static readonly (string Hex, string Name)[] CuratedColors = new[]
    {
        ("#EF4444", "Kırmızı"), ("#DC2626", "Koyu Kırmızı"), ("#B91C1C", "Bordo"),
        ("#F43F5E", "Gül Pembesi"), ("#E11D48", "Koyu Gül"), ("#BE123C", "Vişne"),
        ("#F97316", "Turuncu"), ("#EA580C", "Koyu Turuncu"), ("#C2410C", "Kiremit"),
        ("#F59E0B", "Amber"), ("#D97706", "Koyu Amber"), ("#B45309", "Toprak"),
        ("#EAB308", "Sarı"), ("#84CC16", "Fıstık Yeşili"), ("#22C55E", "Açık Yeşil"),
        ("#16A34A", "Yeşil"), ("#10B981", "Zümrüt"), ("#059669", "Koyu Yeşil"),
        ("#14B8A6", "Nane Turkuaz"), ("#06B6D4", "Camgöbeği"), ("#0284C7", "Gökyüzü"),
        ("#3B82F6", "Mavi"), ("#2563EB", "Parlak Mavi"), ("#1D4ED8", "Koyu Mavi"),
        ("#6366F1", "İndigo"), ("#8B5CF6", "Açık Mor"), ("#7C3AED", "Mor"),
        ("#A855F7", "Menekşe"), ("#D946EF", "Fuşya"), ("#EC4899", "Pembe"),
        ("#64748B", "Arduvaz Grisi"), ("#334155", "Koyu Arduvaz"), ("#0F172A", "Gece Mavisi"),
        ("#8470FF", "Lavanta"), ("#20B2AA", "Açık Deniz"), ("#E67E22", "Havuç Turuncusu")
    };

    public ClassesDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        BuildColorPalette();
        RefreshList();
    }

    private static bool IsColorBright(string hex)
    {
        try
        {
            hex = hex.TrimStart('#');
            if (hex.Length == 6)
            {
                byte r = Convert.ToByte(hex.Substring(0, 2), 16);
                byte g = Convert.ToByte(hex.Substring(2, 2), 16);
                byte b = Convert.ToByte(hex.Substring(4, 2), 16);
                double luminance = 0.299 * r + 0.587 * g + 0.114 * b;
                return luminance > 165;
            }
        }
        catch { }
        return false;
    }

    private void BuildColorPalette()
    {
        ColorPaletteWrap.Children.Clear();
        string currentHex = (_currentClass?.ColorHex ?? "#E67E22").Trim().ToUpperInvariant();
        if (!currentHex.StartsWith('#')) currentHex = "#" + currentHex;

        foreach (var (hex, name) in CuratedColors)
        {
            string normHex = hex.ToUpperInvariant();
            bool isSelected = string.Equals(normHex, currentHex, StringComparison.OrdinalIgnoreCase);
            bool isBright = IsColorBright(normHex);

            var btn = new Button
            {
                Width = 32,
                Height = 32,
                Margin = new Thickness(3),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = isSelected ? $"{name} ({normHex}) — Seçili Renk ✓" : $"{name} ({normHex})",
                Tag = normHex,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };

            var border = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = (Brush)new BrushConverter().ConvertFromString(normHex)!,
                BorderBrush = isSelected
                    ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F172A"))
                    : new SolidColorBrush((Color)ColorConverter.ConvertFromString(isBright ? "#94A3B8" : "#E2E8F0")),
                BorderThickness = new Thickness(isSelected ? 2.5 : 1)
            };

            if (isSelected)
            {
                var checkmark = new TextBlock
                {
                    Text = "✓",
                    FontWeight = FontWeights.Bold,
                    FontSize = 13,
                    Foreground = isBright ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F172A")) : Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                border.Child = checkmark;
            }

            btn.Content = border;
            btn.Click += PaletteColor_Click;
            ColorPaletteWrap.Children.Add(btn);
        }

        var found = CuratedColors.FirstOrDefault(p => string.Equals(p.Hex, currentHex, StringComparison.OrdinalIgnoreCase));
        TxtSelectedColorName.Text = found != default ? $"Seçili: {found.Name}" : $"Seçili: {currentHex}";
    }

    private void PaletteColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex && _currentClass != null)
        {
            _currentClass.ColorHex = hex;
            ApplyColorToUI(hex);
            BuildColorPalette();
            ColorPickerPopup.IsOpen = false;
            LstClasses.Items.Refresh();
        }
    }

    private void BtnColorTrigger_Click(object sender, RoutedEventArgs e)
    {
        BuildColorPalette();
        ColorPickerPopup.IsOpen = !ColorPickerPopup.IsOpen;
    }

    private void ApplyColorToUI(string hex)
    {
        try
        {
            var brush = (Brush)new BrushConverter().ConvertFromString(hex)!;
            ColorPreviewBox.Background = brush;
            var found = CuratedColors.FirstOrDefault(p => string.Equals(p.Hex, hex, StringComparison.OrdinalIgnoreCase));
            TxtColorHex.Text = found != default ? $"{hex.ToUpper()} ({found.Name})" : hex.ToUpper();
        }
        catch
        {
            // Default fallback
            ColorPreviewBox.Background = new SolidColorBrush(Colors.Orange);
            TxtColorHex.Text = "#E67E22 (Havuç Turuncusu)";
        }
    }

    private void RefreshList()
    {
        LstClasses.ItemsSource = null;
        LstClasses.ItemsSource = _data.Classes;
        if (_data.Classes.Count > 0)
        {
            LstClasses.SelectedIndex = 0;
        }
    }

    private void SelectGradeLevelInCombo(int level)
    {
        bool found = false;
        foreach (ComboBoxItem item in CmbGradeLevel.Items)
        {
            if (item.Tag is string s && int.TryParse(s, out int val) && val == level)
            {
                CmbGradeLevel.SelectedItem = item;
                found = true;
                break;
            }
        }
        if (!found)
        {
            CmbGradeLevel.Text = level > 0 ? $"{level}. Sınıf" : level.ToString();
        }
    }

    private void LstClasses_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _currentClass = LstClasses.SelectedItem as SchoolClass;
        if (_currentClass != null)
        {
            TxtClassName.Text = _currentClass.Name;
            SelectGradeLevelInCombo(_currentClass.GradeLevel);
            TxtMaxHoursPerDay.Text = _currentClass.MaxHoursPerDay.ToString();
            ApplyColorToUI(_currentClass.ColorHex);
            BuildColorPalette();
        }
    }

    private void LstClasses_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (LstClasses.SelectedItem is not SchoolClass schoolClass || _data == null)
            return;

        var dialog = new ClassScheduleDialog(_data, schoolClass)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void BtnOpenSchedule_Click(object sender, RoutedEventArgs e)
    {
        if (_currentClass == null || _data == null)
        {
            MessageBox.Show("Lütfen önce listeden bir sınıf seçin.", "Sınıf Seçilmedi", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new ClassScheduleDialog(_data, _currentClass)
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void CmbGradeLevel_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_currentClass == null) return;
        if (CmbGradeLevel.SelectedItem is ComboBoxItem item && item.Tag is string s && int.TryParse(s, out int level))
        {
            _currentClass.GradeLevel = level;
            LstClasses.Items.Refresh();
        }
    }

    private void CmbGradeLevel_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_currentClass == null) return;
        string text = CmbGradeLevel.Text?.Trim() ?? string.Empty;
        var match = System.Text.RegularExpressions.Regex.Match(text, @"\d+");
        if (match.Success && int.TryParse(match.Value, out int level))
        {
            _currentClass.GradeLevel = level;
            SelectGradeLevelInCombo(level);
            LstClasses.Items.Refresh();
        }
    }

    private void TxtClassName_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_currentClass == null) return;
        string name = TxtClassName.Text.Trim();
        var match = System.Text.RegularExpressions.Regex.Match(name, @"^\s*(\d+)");
        if (match.Success && int.TryParse(match.Groups[1].Value, out int detectedLevel) && detectedLevel is >= 1 and <= 12)
        {
            if (_currentClass.GradeLevel <= 0 || _currentClass.GradeLevel == 1)
            {
                _currentClass.GradeLevel = detectedLevel;
                SelectGradeLevelInCombo(detectedLevel);
            }
        }
    }

    private void TxtClassInfo_Changed(object sender, RoutedEventArgs e)
    {
        if (_currentClass == null) return;
        string oldName = _currentClass.Name;
        string newName = TxtClassName.Text.Trim();

        _currentClass.Name = newName;
        
        if (int.TryParse(TxtMaxHoursPerDay.Text, out int maxDaily) && maxDaily > 0)
            _currentClass.MaxHoursPerDay = maxDaily;

        if (!string.IsNullOrEmpty(newName) && !string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.RenameClass(_data, _currentClass.Id, oldName, newName);
        }

        LstClasses.Items.Refresh();
    }

    private void BtnPreset6Hours_Click(object sender, RoutedEventArgs e)
    {
        if (_currentClass != null)
        {
            _currentClass.MaxHoursPerDay = 6;
            TxtMaxHoursPerDay.Text = "6";
            LstClasses.Items.Refresh();
        }
    }

    private void BtnPreset7Hours_Click(object sender, RoutedEventArgs e)
    {
        if (_currentClass != null)
        {
            _currentClass.MaxHoursPerDay = 7;
            TxtMaxHoursPerDay.Text = "7";
            LstClasses.Items.Refresh();
        }
    }

    private void BtnPreset8Hours_Click(object sender, RoutedEventArgs e)
    {
        if (_currentClass != null)
        {
            _currentClass.MaxHoursPerDay = 8;
            TxtMaxHoursPerDay.Text = "8";
            LstClasses.Items.Refresh();
        }
    }

    private void BtnAddClass_Click(object sender, RoutedEventArgs e)
    {
        var newC = new SchoolClass 
        { 
            Name = "Yeni Sınıf", 
            GradeLevel = 5, 
            MaxHoursPerDay = _data.Constraints.HoursPerDay > 0 ? _data.Constraints.HoursPerDay : 7,
            ColorHex = "#3B82F6" 
        };
        _data.Classes.Add(newC);
        RefreshList();
        LstClasses.SelectedItem = newC;
        TxtClassName.Focus();
        TxtClassName.SelectAll();
    }

    private void BtnDeleteClass_Click(object sender, RoutedEventArgs e)
    {
        if (_currentClass != null)
        {
            if (ModernMessageBox.AskYesNo($"'{_currentClass.Name}' sınıfı silinsin mi?\n(Bu sınıfa ait tüm ders atamaları da kaldırılacaktır)", "Sınıf Sil", this))
            {
                _data.Classes.Remove(_currentClass);
                // İlişkili atamaları ve program yerleşimlerini de temizle
                _data.Assignments.RemoveAll(a => a.ClassId == _currentClass.Id);
                if (_data.Solution != null)
                {
                    _data.Solution.RemoveAll(c => c.ClassId == _currentClass.Id);
                }
                RefreshList();
            }
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
