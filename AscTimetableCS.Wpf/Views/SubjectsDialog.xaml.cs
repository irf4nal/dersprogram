using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class SubjectsDialog : Window
{
    private readonly TimetableData _data;
    private Subject? _currentSubject;
    private bool _isUpdatingInternally = false;

    private static readonly (string Hex, string Name)[] PaletteColors = new[]
    {
        // 1. Kırmızılar & Gül & Vişne
        ("#EF4444", "Kırmızı"), ("#DC2626", "Koyu Kırmızı"), ("#B91C1C", "Bordo"),
        ("#F43F5E", "Gül Pembesi"), ("#E11D48", "Koyu Gül"), ("#BE123C", "Vişne Çürüğü"),
        // 2. Turuncular & Kiremit & Amber
        ("#F97316", "Turuncu"), ("#EA580C", "Koyu Turuncu"), ("#C2410C", "Kiremit"),
        ("#F59E0B", "Amber"), ("#D97706", "Koyu Amber"), ("#B45309", "Toprak"),
        // 3. Sarı, Hardal & Fıstık Yeşili
        ("#EAB308", "Altın Sarısı"), ("#CA8A04", "Hardal"), ("#84CC16", "Fıstık Yeşili"),
        ("#65A30D", "Zeytin Yeşili"), ("#22C55E", "Açık Yeşil"), ("#16A34A", "Yeşil"),
        // 4. Zümrüt, Nane & Turkuaz
        ("#10B981", "Zümrüt Yeşili"), ("#059669", "Koyu Zümrüt"), ("#047857", "Orman Yeşili"),
        ("#14B8A6", "Nane Turkuaz"), ("#0D9488", "Koyu Turkuaz"), ("#0F766E", "Petrol"),
        // 5. Camgöbeği, Gök Mavisi & Lacivert
        ("#06B6D4", "Camgöbeği"), ("#0284C7", "Gökyüzü"), ("#3B82F6", "Mavi"),
        ("#2563EB", "Parlak Mavi"), ("#1D4ED8", "Koyu Mavi"), ("#1E3A8A", "Lacivert"),
        // 6. Morlar, Fuşya & Nötrler
        ("#6366F1", "İndigo"), ("#8B5CF6", "Açık Mor"), ("#7C3AED", "Mor"),
        ("#A855F7", "Menekşe"), ("#D946EF", "Fuşya"), ("#EC4899", "Pembe"),
        ("#64748B", "Arduvaz Grisi"), ("#334155", "Koyu Gri"), ("#0F172A", "Gece Mavisi")
    };

    public SubjectsDialog(TimetableData data)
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
        string currentHex = NormalizeHex(_currentSubject?.ColorHex ?? "#2563EB");

        foreach (var (hex, name) in PaletteColors)
        {
            string normHex = NormalizeHex(hex);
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

        var found = PaletteColors.FirstOrDefault(p => string.Equals(NormalizeHex(p.Hex), currentHex, StringComparison.OrdinalIgnoreCase));
        TxtSelectedColorName.Text = found != default ? $"Seçili: {found.Name}" : $"Seçili: {currentHex}";
    }

    private void PaletteColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex && _currentSubject != null)
        {
            hex = NormalizeHex(hex);
            _currentSubject.ColorHex = hex;

            // Atama ve çözümlerdeki rengi güncelle
            foreach (var a in _data.Assignments.Where(a => a.SubjectId == _currentSubject.Id))
            {
                a.SubjectColor = hex;
            }
            if (_data.Solution != null)
            {
                foreach (var cell in _data.Solution.Where(c => c.SubjectName == _currentSubject.Name))
                {
                    cell.SubjectColor = hex;
                }
            }

            ApplyColorToUI(hex);
            BuildColorPalette();
            ColorPickerPopup.IsOpen = false;
            LstSubjects.Items.Refresh();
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
            hex = NormalizeHex(hex);
            var brush = (Brush)new BrushConverter().ConvertFromString(hex)!;
            ColorPreviewBox.Background = brush;
            var found = PaletteColors.FirstOrDefault(p => string.Equals(NormalizeHex(p.Hex), hex, StringComparison.OrdinalIgnoreCase));
            TxtColorHex.Text = found != default ? $"{hex} ({found.Name})" : hex;
            CardPreview.Background = brush;
        }
        catch
        {
            var fallback = new SolidColorBrush(Colors.DodgerBlue);
            ColorPreviewBox.Background = fallback;
            TxtColorHex.Text = "#2563EB (Parlak Mavi)";
            CardPreview.Background = fallback;
        }
    }

    private void RefreshList()
    {
        LstSubjects.ItemsSource = null;
        LstSubjects.ItemsSource = _data.Subjects;
        if (_data.Subjects.Count > 0)
        {
            LstSubjects.SelectedIndex = 0;
        }
    }

    private void LstSubjects_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _currentSubject = LstSubjects.SelectedItem as Subject;
        if (_currentSubject == null) return;

        _isUpdatingInternally = true;
        TxtSubjectName.Text = _currentSubject.Name;
        TxtShortCode.Text = _currentSubject.ShortCode;
        ChkAllowFlexibleSplit.IsChecked = _currentSubject.AllowFlexibleSplit;
        UpdateCardPreviewTitle();
        _isUpdatingInternally = false;

        ApplyColorToUI(_currentSubject.ColorHex);
        BuildColorPalette();
    }

    private void ChkAllowFlexibleSplit_Click(object sender, RoutedEventArgs e)
    {
        if (_isUpdatingInternally || _currentSubject == null) return;
        _currentSubject.AllowFlexibleSplit = ChkAllowFlexibleSplit.IsChecked == true;
    }

    private void TxtSubjectName_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingInternally || _currentSubject == null) return;
        string oldName = _currentSubject.Name;
        string newName = TxtSubjectName.Text.Trim();

        _currentSubject.Name = newName;
        if (!string.IsNullOrEmpty(newName) && !string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.RenameSubject(_data, _currentSubject.Id, oldName, newName, _currentSubject.ColorHex);
        }

        UpdateCardPreviewTitle();
        LstSubjects.Items.Refresh();
    }

    private void TxtShortCode_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingInternally || _currentSubject == null) return;
        _currentSubject.ShortCode = TxtShortCode.Text.Trim();
        UpdateCardPreviewTitle();
        LstSubjects.Items.Refresh();
    }

    private void UpdateCardPreviewTitle()
    {
        string name = string.IsNullOrWhiteSpace(TxtSubjectName.Text) ? "Ders Adı" : TxtSubjectName.Text.Trim();
        string code = string.IsNullOrWhiteSpace(TxtShortCode.Text) ? "" : $" ({TxtShortCode.Text.Trim()})";
        TxtPreviewTitle.Text = $"{name}{code}";
    }

    private static string NormalizeHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return "#2563EB";
        if (!hex.StartsWith("#")) hex = "#" + hex;
        return hex.ToUpperInvariant();
    }

    private void BtnAddSubject_Click(object sender, RoutedEventArgs e)
    {
        var colorHex = PaletteColors[_data.Subjects.Count % PaletteColors.Length].Hex;
        var newS = new Subject
        {
            Name = "Yeni Ders",
            ShortCode = "YEN",
            ColorHex = colorHex
        };
        _data.Subjects.Add(newS);
        RefreshList();
        LstSubjects.SelectedItem = newS;
        TxtSubjectName.Focus();
        TxtSubjectName.SelectAll();
    }

    private void BtnDeleteSubject_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSubject != null)
        {
            if (ModernMessageBox.AskYesNo($"'{_currentSubject.Name}' dersi silinsin mi?\n(Bu derse ait tüm atamalar ve program yerleşimleri de kaldırılacaktır)", "Ders Sil", this))
            {
                var removedName = _currentSubject.Name;
                var removedId = _currentSubject.Id;
                _data.Subjects.Remove(_currentSubject);
                _data.Assignments.RemoveAll(a => a.SubjectId == removedId);
                if (_data.Solution != null)
                {
                    _data.Solution.RemoveAll(c => c.SubjectName == removedName);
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
