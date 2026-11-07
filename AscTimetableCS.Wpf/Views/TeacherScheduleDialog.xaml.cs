using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class TeacherScheduleDialog : Window
{
    private readonly TimetableData _data;
    private readonly Teacher _teacher;

    public TeacherScheduleDialog(TimetableData data, Teacher teacher)
    {
        InitializeComponent();
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _teacher = teacher ?? throw new ArgumentNullException(nameof(teacher));

        Loaded += (s, e) =>
        {
            Header_Load();
            BuildScheduleGrid();
        };
    }

    private void Header_Load()
    {
        TxtTeacherName.Text = _teacher.Name ?? "Öğretmen";
        TxtBranch.Text = string.IsNullOrWhiteSpace(_teacher.Branch) ? "Branş Belirtilmemiş" : _teacher.Branch;

        int totalHours = _data.Solution?.Count(c => c.TeacherId == _teacher.Id) ?? 0;
        TxtTotalHours.Text = totalHours.ToString();

        TxtFreeDay.Text = string.IsNullOrWhiteSpace(_teacher.PreferredFreeDayName)
            ? "Yok"
            : _teacher.PreferredFreeDayName;

        if (CmbQuickFreeDay != null)
        {
            CmbQuickFreeDay.Items.Clear();
            CmbQuickFreeDay.Items.Add("Yok");
            CmbQuickFreeDay.Items.Add("Mümkün Olan 1 Gün");
            CmbQuickFreeDay.Items.Add("Mümkün Olan 2 Gün");
            CmbQuickFreeDay.Items.Add("Mümkün Olan 3 Gün");
            int totalDays = _data.Constraints?.DaysPerWeek ?? 5;
            for (int d = 0; d < totalDays && d < TimeSlot.DayNames.Length; d++)
            {
                CmbQuickFreeDay.Items.Add(TimeSlot.DayNames[d]);
            }

            if (!string.IsNullOrWhiteSpace(_teacher.PreferredFreeDayName) &&
                CmbQuickFreeDay.Items.Contains(_teacher.PreferredFreeDayName))
            {
                CmbQuickFreeDay.SelectedItem = _teacher.PreferredFreeDayName;
            }
            else
            {
                CmbQuickFreeDay.SelectedIndex = 0;
            }
        }
    }

    private void BuildScheduleGrid()
    {
        if (ScheduleGrid == null || _data == null) return;

        ScheduleGrid.Children.Clear();
        ScheduleGrid.RowDefinitions.Clear();
        ScheduleGrid.ColumnDefinitions.Clear();

        int totalDays = _data.Constraints?.DaysPerWeek ?? 5;
        int totalHours = _data.Constraints?.HoursPerDay ?? 7;

        if (totalDays == 0 || totalHours == 0) return;

        // Sütunlar: Saat etiketi + Günler
        ScheduleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(85) });
        for (int d = 0; d < totalDays; d++)
        {
            ScheduleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        // Satırlar: Başlık satırı + Saatler
        ScheduleGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        for (int h = 0; h < totalHours; h++)
        {
            ScheduleGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 56 });
        }

        // Sol üst köşe
        var corner = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(2),
            Child = new TextBlock
            {
                Text = "Saat / Gün",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetRow(corner, 0);
        Grid.SetColumn(corner, 0);
        ScheduleGrid.Children.Add(corner);

        // Gün Başlıkları
        for (int d = 0; d < totalDays; d++)
        {
            string dayName = d < TimeSlot.DayNames.Length ? TimeSlot.DayNames[d] : $"Gün {d + 1}";
            var header = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(238, 242, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(224, 231, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(2),
                Child = new TextBlock
                {
                    Text = dayName,
                    FontWeight = FontWeights.Bold,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(67, 56, 202)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(header, 0);
            Grid.SetColumn(header, d + 1);
            ScheduleGrid.Children.Add(header);
        }

        // Saat Satırları & Hücreler
        for (int h = 0; h < totalHours; h++)
        {
            // Saat Etiketi
            var hourCell = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(2),
                Child = new TextBlock
                {
                    Text = $"{h + 1}. Ders\n{_data.GetHourTime(h)}",
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 10,
                    TextAlignment = TextAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(hourCell, h + 1);
            Grid.SetColumn(hourCell, 0);
            ScheduleGrid.Children.Add(hourCell);

            // Gün Hücreleri
            for (int d = 0; d < totalDays; d++)
            {
                var cell = _data.Solution?.FirstOrDefault(c => c.TeacherId == _teacher.Id && c.Day == d && c.Hour == h);

                var cellBorder = new Border
                {
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Margin = new Thickness(2),
                    Padding = new Thickness(4)
                };

                if (cell != null)
                {
                    var brush = TryParseBrush(cell.SubjectColor) ?? new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    cellBorder.Background = brush;
                    cellBorder.BorderBrush = brush;
                    cellBorder.Cursor = System.Windows.Input.Cursors.Hand;
                    cellBorder.ToolTip = $"Ders: {cell.SubjectName}\nSınıf: {cell.ClassName}\n(Kilidi değiştirmek için tıklayın)";

                    var cellGrid = new Grid();

                    var textStack = new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };

                    textStack.Children.Add(new TextBlock
                    {
                        Text = cell.SubjectName ?? "",
                        FontWeight = FontWeights.Bold,
                        FontSize = 11.5,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });

                    textStack.Children.Add(new TextBlock
                    {
                        Text = cell.ClassName ?? "",
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 10.5,
                        Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 2, 0, 0)
                    });

                    cellGrid.Children.Add(textStack);

                    if (cell.IsLocked)
                    {
                        var lockBadge = new Border
                        {
                            HorizontalAlignment = HorizontalAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Top,
                            Background = new SolidColorBrush(Color.FromArgb(220, 220, 38, 38)),
                            CornerRadius = new CornerRadius(3),
                            Padding = new Thickness(3, 1, 3, 1),
                            Child = new TextBlock
                            {
                                Text = "🔒",
                                FontSize = 9,
                                Foreground = Brushes.White
                            }
                        };
                        cellGrid.Children.Add(lockBadge);
                    }

                    cellBorder.Child = cellGrid;

                    var targetCell = cell;
                    cellBorder.MouseLeftButtonDown += (s, e) =>
                    {
                        targetCell.IsLocked = !targetCell.IsLocked;
                        BuildScheduleGrid();
                    };
                }
                else
                {
                    cellBorder.Background = Brushes.White;
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                }

                Grid.SetRow(cellBorder, h + 1);
                Grid.SetColumn(cellBorder, d + 1);
                ScheduleGrid.Children.Add(cellBorder);
            }
        }
    }

    private static Brush? TryParseBrush(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        try
        {
            var col = (Color)ColorConverter.ConvertFromString(hex);
            return new SolidColorBrush(col);
        }
        catch { return null; }
    }

    private void BtnCompactGaps_Click(object sender, RoutedEventArgs e)
    {
        if (_data.Solution == null)
        {
            ModernMessageBox.ShowWarning("Henüz dağıtılmış bir program çözümü bulunmuyor.", "Dağıtım Yok", this);
            return;
        }

        int movedCount = 0;
        int totalDays = _data.Constraints?.DaysPerWeek ?? 5;
        int totalHours = _data.Constraints?.HoursPerDay ?? 7;

        for (int d = 0; d < totalDays; d++)
        {
            var dayCells = _data.Solution
                .Where(c => c.TeacherId == _teacher.Id && c.Day == d)
                .OrderBy(c => c.Hour)
                .ToList();

            if (dayCells.Count <= 1) continue;

            for (int i = 0; i < dayCells.Count; i++)
            {
                var cell = dayCells[i];
                if (cell.IsLocked) continue;

                int targetHour = i;
                if (cell.Hour == targetHour) continue;

                // Hedef saatte sınıfın başka dersi var mı?
                bool classBusy = _data.Solution.Any(c => c.ClassId == cell.ClassId && c.Day == d && c.Hour == targetHour && c != cell);
                if (classBusy) continue;

                // Hedef saatte öğretmenin başka dersi var mı?
                bool teacherBusy = _data.Solution.Any(c => c.TeacherId == _teacher.Id && c.Day == d && c.Hour == targetHour && c != cell);
                if (teacherBusy) continue;

                cell.Hour = targetHour;
                movedCount++;
            }
        }

        BuildScheduleGrid();
        if (movedCount > 0)
        {
            ModernMessageBox.ShowSuccess($"{movedCount} ders saati öne çekilerek boşluklar başarıyla kapatıldı.", "Boşluklar Sıkılaştırıldı", this);
        }
        else
        {
            ModernMessageBox.ShowWarning("Kapatılabilecek uygun boşluk bulunamadı veya dersler kilitli.", "Bilgi", this);
        }
    }

    private void BtnBalanceDaily_Click(object sender, RoutedEventArgs e)
    {
        if (_data.Solution == null) return;

        var dayCounts = new List<string>();
        int totalDays = _data.Constraints?.DaysPerWeek ?? 5;
        for (int d = 0; d < totalDays; d++)
        {
            string dayName = d < TimeSlot.DayNames.Length ? TimeSlot.DayNames[d] : $"Gün {d + 1}";
            int count = _data.Solution.Count(c => c.TeacherId == _teacher.Id && c.Day == d);
            dayCounts.Add($"• {dayName}: {count} Saat");
        }

        ModernMessageBox.ShowSuccess($"Öğretmenin Günlük Ders Dağılımı:\n\n{string.Join("\n", dayCounts)}", "Günlük Yük Durumu", this);
    }

    private void BtnToggleLockAll_Click(object sender, RoutedEventArgs e)
    {
        if (_data.Solution == null) return;

        var teacherCells = _data.Solution.Where(c => c.TeacherId == _teacher.Id).ToList();
        if (teacherCells.Count == 0)
        {
            ModernMessageBox.ShowWarning("Bu öğretmenin yerleşmiş dersi bulunmuyor.", "Ders Yok", this);
            return;
        }

        bool anyUnlocked = teacherCells.Any(c => !c.IsLocked);
        foreach (var c in teacherCells)
        {
            c.IsLocked = anyUnlocked;
        }

        BuildScheduleGrid();
        string msg = anyUnlocked
            ? "Öğretmenin tüm dersleri KİLİTLENDİ (Dağıtımlarda sabit kalır)."
            : "Öğretmenin tüm derslerinin kilidi KALDIRILDI.";
        ModernMessageBox.ShowSuccess(msg, "Kilit Durumu Güncellendi", this);
    }

    private void CmbQuickFreeDay_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbQuickFreeDay.SelectedItem is string selectedDay)
        {
            _teacher.PreferredFreeDayName = selectedDay;
            TxtFreeDay.Text = selectedDay;
        }
    }

    private void BtnPrint_Click(object sender, RoutedEventArgs e)
    {
        var printDlg = new PrintReportDialog(_data);
        printDlg.Owner = this;
        printDlg.ShowDialog();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
