using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class ConstraintsDialog : Window
{
    private readonly TimetableData _data;

    public class FreeDayOption
    {
        public int DayIndex { get; set; }
        public string DayName { get; set; } = string.Empty;
        public override string ToString() => DayName;
    }

    private Teacher? _selectedTeacherForAvailability;
    private Teacher? _selectedCustomTeacher;
    private bool _isUpdatingCustomTeacherUI = false;

    public IReadOnlyList<string> FreeDayList { get; } = new List<string> 
    { 
        "Yok", 
        "Mümkün Olan 1 Gün", 
        "Mümkün Olan 2 Gün", 
        "Mümkün Olan 3 Gün", 
        "Pazartesi", 
        "Salı", 
        "Çarşamba", 
        "Perşembe", 
        "Cuma" 
    };

    public ConstraintsDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        LoadSettings();
    }

    private void LoadSettings()
    {
        var c = _data.Constraints;

        // 1. Genel Kurallar
        TxtDaysPerWeek.Text = c.DaysPerWeek.ToString();
        TxtHoursPerDay.Text = c.HoursPerDay.ToString();
        TxtSolverTimeout.Text = c.SolverTimeoutSeconds.ToString();
        TxtMaxTotalGapsPerDay.Text = c.MaxTotalGapsPerDay.ToString();
        TxtMaxGapsPerWeek.Text = c.MaxGapsPerWeek.ToString();

        ChkSpreadLessons.IsChecked = c.SpreadLessonsOverDays;
        ChkMinDaySpan.IsChecked = c.EnforceMinDaySpanBetweenBlocks;
        ChkAllowClassGaps.IsChecked = !c.AllowClassGaps; // Checkbox indicates "Boşluk yasağı aktif"
        ChkClassDailyBalance.IsChecked = c.EnforceClassDailyBalance;
        ChkPreferHardLessons.IsChecked = c.PreferHardLessonsInMorning;
        ChkPreventHeavyDays.IsChecked = c.PreventHeavyDaysForClasses;
        ChkProtectPostPE.IsChecked = c.ProtectPostPhysicalEducation;
        ChkTeacherMinDaily.IsChecked = c.EnforceTeacherMinDailyLessons;
        switch (c.TeacherMinDailyLessons)
        {
            case 2: CmbTeacherMinDailyLessons.SelectedIndex = 0; break;
            case 3: CmbTeacherMinDailyLessons.SelectedIndex = 1; break;
            case 4: CmbTeacherMinDailyLessons.SelectedIndex = 2; break;
            case 5: CmbTeacherMinDailyLessons.SelectedIndex = 3; break;
            default: CmbTeacherMinDailyLessons.SelectedIndex = 1; break;
        }
        ChkTeacherMaxDays.IsChecked = c.EnforceTeacherMaxDaysPerWeek;
        if (CmbGeneralFreeDayWeight != null)
        {
            for (int i = 0; i < CmbGeneralFreeDayWeight.Items.Count; i++)
            {
                if (CmbGeneralFreeDayWeight.Items[i] is ComboBoxItem item && item.Tag?.ToString() == c.FreeDayWeight.ToString())
                {
                    CmbGeneralFreeDayWeight.SelectedIndex = i;
                    break;
                }
            }
        }

        // Ardışık Boşluk
        if (c.MaxConsecutiveGaps == 1)
            CmbConsecutiveGaps.SelectedIndex = 0;
        else if (c.MaxConsecutiveGaps == 0)
            CmbConsecutiveGaps.SelectedIndex = 1;
        else if (c.MaxConsecutiveGaps == 2)
            CmbConsecutiveGaps.SelectedIndex = 2;
        else
            CmbConsecutiveGaps.SelectedIndex = 3;

        // Tüm Gün Okulda Tutma (İlk ve Son Saate Yayma)
        ChkKeepTeachersFullDay.IsChecked = c.KeepTeachersAtSchoolFullDay;

        // Çubuklar (Slider) ve Yüzdelik Kısıt Kontrolleri (Özel Rakam + Kolay Seçim)
        SetupWeightControl(SldConsecutiveGapsWeight, TxtConsecutiveGapsWeight, CmbConsecutiveGapsWeight, c.MaxConsecutiveGapsWeight);
        SetupWeightControl(SldSpreadFullDayWeight, TxtSpreadFullDayWeight, CmbSpreadFullDayWeight, c.SpreadFullDayWeight);
        SetupWeightControl(SldClassDailyBalanceWeight, TxtClassDailyBalanceWeight, CmbClassDailyBalanceWeight, c.ClassDailyBalanceWeight);
        SetupWeightControl(SldTeacherMinDailyWeight, TxtTeacherMinDailyWeight, CmbTeacherMinDailyWeight, c.TeacherMinDailyLessonsWeight);
        SetupWeightControl(SldPreferHardLessonsWeight, TxtPreferHardLessonsWeight, CmbPreferHardLessonsWeight, c.PreferHardLessonsWeight);
        SetupWeightControl(SldProtectPostPEWeight, TxtProtectPostPEWeight, CmbProtectPostPEWeight, c.ProtectPostPEWeight);

        // Yeni kısıtlamaların ayarlarını yükle
        ChkTeacherDailyBalance.IsChecked = c.EnforceTeacherDailyBalance;
        ChkPreventConsecutiveHeavy.IsChecked = c.PreventConsecutiveHeavyLessons;
        ChkSynchronizeSubject.IsChecked = c.SynchronizeSpecificSubject;
        TxtSyncSubjectName.Text = string.IsNullOrWhiteSpace(c.SynchronizedSubjectName) ? "Rehberlik" : c.SynchronizedSubjectName;

        for (int i = 0; i < CmbSyncDay.Items.Count; i++)
        {
            if (CmbSyncDay.Items[i] is ComboBoxItem item && item.Tag?.ToString() == c.SynchronizedDay.ToString())
            {
                CmbSyncDay.SelectedIndex = i;
                break;
            }
        }
        for (int i = 0; i < CmbSyncHour.Items.Count; i++)
        {
            if (CmbSyncHour.Items[i] is ComboBoxItem item && item.Tag?.ToString() == c.SynchronizedHour.ToString())
            {
                CmbSyncHour.SelectedIndex = i;
                break;
            }
        }

        SetupWeightControl(SldTeacherDailyBalanceWeight, TxtTeacherDailyBalanceWeight, CmbTeacherDailyBalanceWeight, c.TeacherDailyBalanceWeight);
        SetupWeightControl(SldPreventConsecutiveHeavyWeight, TxtPreventConsecutiveHeavyWeight, CmbPreventConsecutiveHeavyWeight, c.ConsecutiveHeavyLessonsWeight);
        ChkPreventConsecutiveSameClass.IsChecked = c.PreventConsecutiveSameClassLessons;
        SetupWeightControl(SldPreventConsecutiveSameClassWeight, TxtPreventConsecutiveSameClassWeight, CmbPreventConsecutiveSameClassWeight, c.ConsecutiveSameClassLessonsWeight);
        SetupWeightControl(SldSynchronizeSubjectWeight, TxtSynchronizeSubjectWeight, CmbSynchronizeSubjectWeight, c.SynchronizeSubjectWeight);

        // 2. DataGrid Bağlantıları
        DgTeacherConstraints.ItemsSource = _data.Teachers;
        DgClassConstraints.ItemsSource = _data.Classes;
        DgSubjectConstraints.ItemsSource = _data.Subjects;

        if (_data.Teachers.Count > 0)
        {
            DgTeacherConstraints.SelectedIndex = 0;
            _selectedTeacherForAvailability = _data.Teachers[0];
            BuildTeacherAvailabilityGrid();
        }

        InitCustomTeachersTab();
    }

    private void DgTeacherConstraints_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedTeacherForAvailability = DgTeacherConstraints.SelectedItem as Teacher;
        BuildTeacherAvailabilityGrid();
    }

    private void BuildTeacherAvailabilityGrid()
    {
        if (GridTeacherAvailability == null) return;
        GridTeacherAvailability.Children.Clear();
        GridTeacherAvailability.ColumnDefinitions.Clear();
        GridTeacherAvailability.RowDefinitions.Clear();

        if (_selectedTeacherForAvailability == null)
        {
            if (TxtSelectedTeacherForSlot != null)
                TxtSelectedTeacherForSlot.Text = "🕐 Lütfen tablodan bir öğretmen seçin";
            return;
        }

        if (TxtSelectedTeacherForSlot != null)
            TxtSelectedTeacherForSlot.Text = $"🕐 {_selectedTeacherForAvailability.Name} ({_selectedTeacherForAvailability.Branch}) — Boş Gün: {_selectedTeacherForAvailability.PreferredFreeDayName}";

        int nDays = _data.Constraints.DaysPerWeek;
        int nHours = _data.Constraints.HoursPerDay;

        // 1. Sütun Tanımları: 85px Saat Sütunu + nDays eşit Gün Sütunları
        GridTeacherAvailability.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(85) });
        for (int d = 0; d < nDays; d++)
        {
            GridTeacherAvailability.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        // 2. Satır Tanımları: 36px Gün Başlıkları + her ders saati için 48px
        GridTeacherAvailability.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
        for (int h = 0; h < nHours; h++)
        {
            GridTeacherAvailability.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
        }

        // 3. Sol Üst Köşe: "Saat / Gün" Başlığı
        var cornerHeader = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(1),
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
        GridTeacherAvailability.Children.Add(cornerHeader);

        // 4. Gün Başlıkları (PAZARTESİ, SALI, ÇARŞAMBA...) - Tıklanabilir: Tüm günü aç/kapat
        for (int d = 0; d < nDays; d++)
        {
            int dayIndex = d;
            var dayHeader = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{TimeSlot.DayNames[d]} gününün tüm saatlerini topluca açmak / kapatmak için tıklayın"
            };

            var dayPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            dayPanel.Children.Add(new TextBlock
            {
                Text = TimeSlot.DayNames[d].ToUpperInvariant(),
                FontWeight = FontWeights.Bold,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                HorizontalAlignment = HorizontalAlignment.Center
            });

            dayHeader.Child = dayPanel;
            dayHeader.MouseDown += (s, ev) => ToggleWholeDay(dayIndex);

            Grid.SetRow(dayHeader, 0);
            Grid.SetColumn(dayHeader, d + 1);
            GridTeacherAvailability.Children.Add(dayHeader);
        }

        // 5. Ders Saati Başlıkları (1. Ders, 08:30-09:10...) - Tıklanabilir: Haftalık o saati aç/kapat
        for (int h = 0; h < nHours; h++)
        {
            int hourIndex = h;
            var hourHeader = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{h + 1}. ders saatini haftalık olarak açmak / kapatmak için tıklayın"
            };

            var hourPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            hourPanel.Children.Add(new TextBlock
            {
                Text = $"{h + 1}. Ders",
                FontWeight = FontWeights.Bold,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            hourPanel.Children.Add(new TextBlock
            {
                Text = GetHourTime(h),
                FontSize = 9,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                HorizontalAlignment = HorizontalAlignment.Center
            });

            hourHeader.Child = hourPanel;
            hourHeader.MouseDown += (s, ev) => ToggleWholeHour(hourIndex);

            Grid.SetRow(hourHeader, h + 1);
            Grid.SetColumn(hourHeader, 0);
            GridTeacherAvailability.Children.Add(hourHeader);
        }

        // 6. Ders Hücreleri (Ana Ekran Tarzı Renkli Kartlar ve Müsaitlik Durumları)
        for (int h = 0; h < nHours; h++)
        {
            for (int d = 0; d < nDays; d++)
            {
                int slotDay = d;
                int slotHour = h;

                // Öğretmenin mevcut programda atanmış dersi var mı?
                var assignedCell = _data.Solution.FirstOrDefault(c =>
                    (c.TeacherId == _selectedTeacherForAvailability.Id || c.TeacherName == _selectedTeacherForAvailability.Name)
                    && c.Day == slotDay && c.Hour == slotHour);

                // Bu saat kapalı mı?
                bool isFreeDay = _selectedTeacherForAvailability.PreferredFreeDay == slotDay;
                bool isExplicitUnavailable = _selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == slotDay && s.Hour == slotHour);
                bool isUnavailable = isFreeDay || isExplicitUnavailable;

                var cellBorder = new Border
                {
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1.5),
                    Cursor = System.Windows.Input.Cursors.Hand
                };

                var cellPanel = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(3)
                };

                if (isUnavailable)
                {
                    // 🟥 KAPALI HÜCRE
                    cellBorder.Background = new SolidColorBrush(Color.FromRgb(254, 226, 226)); // Açık Kırmızı
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(239, 68, 68));  // Kırmızı Kenarlık
                    cellBorder.ToolTip = "Bu saat KAPALI (ders verilemez). Müsait yapmak için tıklayın.";

                    cellPanel.Children.Add(new TextBlock
                    {
                        Text = "❌ KAPALI",
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });

                    string subReason = isFreeDay ? "(Boş Gün)" : "Ders Verilemez";
                    if (assignedCell != null)
                    {
                        subReason += $" - {assignedCell.ClassName} ({assignedCell.SubjectName})";
                    }

                    cellPanel.Children.Add(new TextBlock
                    {
                        Text = subReason,
                        FontSize = 9,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }
                else if (assignedCell != null)
                {
                    // 🟦 MÜSAİT VE PROGRAMDA DERS ATANMIŞ (Ana ekrandaki gibi renkli kart!)
                    Color color = Colors.DodgerBlue;
                    try
                    {
                        color = (Color)ColorConverter.ConvertFromString(assignedCell.SubjectColor);
                    }
                    catch { }

                    cellBorder.Background = new SolidColorBrush(color);
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(220, color.R, color.G, color.B));
                    cellBorder.ToolTip = $"{assignedCell.SubjectName} ({assignedCell.ClassName}) - Mevcut atanmış ders. Bu saati öğretmene kapatmak için tıklayın.";

                    cellPanel.Children.Add(new TextBlock
                    {
                        Text = assignedCell.SubjectName,
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });

                    cellPanel.Children.Add(new TextBlock
                    {
                        Text = assignedCell.ClassName,
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });

                    cellPanel.Children.Add(new TextBlock
                    {
                        Text = "✓ Müsait (Tıkla: Kapat)",
                        FontSize = 8,
                        Foreground = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                }
                else
                {
                    // 🟩 MÜSAİT VE BOŞ SAAT (Ders Atanabilir)
                    cellBorder.Background = new SolidColorBrush(Color.FromRgb(240, 253, 244)); // Açık Yeşil
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(134, 239, 172)); // Yeşil Kenarlık
                    cellBorder.ToolTip = "MÜSAİT SAAT (Ders atanabilir). Kapatmak için tıklayın.";

                    cellPanel.Children.Add(new TextBlock
                    {
                        Text = "✓ MÜSAİT",
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.FromRgb(22, 163, 74)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });

                    cellPanel.Children.Add(new TextBlock
                    {
                        Text = "(Boş Saat)",
                        FontSize = 9,
                        Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                }

                cellBorder.Child = cellPanel;

                // Tıklama ile Müsait / Kapalı geçişi
                cellBorder.MouseDown += (s, ev) =>
                {
                    if (isUnavailable)
                    {
                        // Kapalıysa -> Aç
                        if (isFreeDay)
                        {
                            // Boş gün olarak işaretlenmiş günde tek bir saat açılıyorsa:
                            // Tercih edilen boş günü sıfırla, günün diğer saatlerini kapalı olarak kaydet
                            _selectedTeacherForAvailability.PreferredFreeDay = -1;
                            for (int otherH = 0; otherH < nHours; otherH++)
                            {
                                if (otherH != slotHour)
                                {
                                    if (!_selectedTeacherForAvailability.UnavailableSlots.Any(slot => slot.Day == slotDay && slot.Hour == otherH))
                                        _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(slotDay, otherH));
                                }
                            }
                        }
                        else
                        {
                            _selectedTeacherForAvailability.UnavailableSlots.RemoveAll(slot => slot.Day == slotDay && slot.Hour == slotHour);
                        }
                    }
                    else
                    {
                        // Müsaitse -> Kapat
                        if (!_selectedTeacherForAvailability.UnavailableSlots.Any(slot => slot.Day == slotDay && slot.Hour == slotHour))
                        {
                            _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(slotDay, slotHour));
                        }
                    }

                    BuildTeacherAvailabilityGrid();
                };

                Grid.SetRow(cellBorder, h + 1);
                Grid.SetColumn(cellBorder, d + 1);
                GridTeacherAvailability.Children.Add(cellBorder);
            }
        }
    }

    private void ToggleWholeDay(int day)
    {
        if (_selectedTeacherForAvailability == null) return;
        int nHours = _data.Constraints.HoursPerDay;

        bool allUnavailable = true;
        for (int h = 0; h < nHours; h++)
        {
            bool isSlotUnavail = _selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == day && s.Hour == h)
                                 || _selectedTeacherForAvailability.PreferredFreeDay == day;
            if (!isSlotUnavail)
            {
                allUnavailable = false;
                break;
            }
        }

        if (allUnavailable)
        {
            _selectedTeacherForAvailability.UnavailableSlots.RemoveAll(s => s.Day == day);
            if (_selectedTeacherForAvailability.PreferredFreeDay == day)
                _selectedTeacherForAvailability.PreferredFreeDay = -1;
        }
        else
        {
            for (int h = 0; h < nHours; h++)
            {
                if (!_selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == day && s.Hour == h))
                    _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(day, h));
            }
        }

        BuildTeacherAvailabilityGrid();
    }

    private void ToggleWholeHour(int hour)
    {
        if (_selectedTeacherForAvailability == null) return;
        int nDays = _data.Constraints.DaysPerWeek;

        bool allUnavailable = true;
        for (int d = 0; d < nDays; d++)
        {
            bool isSlotUnavail = _selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == d && s.Hour == hour)
                                 || _selectedTeacherForAvailability.PreferredFreeDay == d;
            if (!isSlotUnavail)
            {
                allUnavailable = false;
                break;
            }
        }

        if (allUnavailable)
        {
            _selectedTeacherForAvailability.UnavailableSlots.RemoveAll(s => s.Hour == hour);
        }
        else
        {
            for (int d = 0; d < nDays; d++)
            {
                if (!_selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == d && s.Hour == hour))
                    _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(d, hour));
            }
        }

        BuildTeacherAvailabilityGrid();
    }

    private void BtnMakeAllAvailable_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTeacherForAvailability == null) return;
        _selectedTeacherForAvailability.UnavailableSlots.Clear();
        _selectedTeacherForAvailability.PreferredFreeDay = -1;
        BuildTeacherAvailabilityGrid();
    }

    private void BtnCloseMorning_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTeacherForAvailability == null) return;
        int nDays = _data.Constraints.DaysPerWeek;
        for (int d = 0; d < nDays; d++)
        {
            if (!_selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == d && s.Hour == 0))
                _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(d, 0));
        }
        BuildTeacherAvailabilityGrid();
    }

    private void BtnCloseAfternoon_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTeacherForAvailability == null) return;
        int nDays = _data.Constraints.DaysPerWeek;
        int lastHour = _data.Constraints.HoursPerDay - 1;
        for (int d = 0; d < nDays; d++)
        {
            if (!_selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == d && s.Hour == lastHour))
                _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(d, lastHour));
        }
        BuildTeacherAvailabilityGrid();
    }

    private void BtnMakeMorningOnly_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTeacherForAvailability == null) return;
        int nDays = _data.Constraints.DaysPerWeek;
        int nHours = _data.Constraints.HoursPerDay;
        // Sabah saatlerini aç (İlk 4 saat: 0..3)
        _selectedTeacherForAvailability.UnavailableSlots.RemoveAll(s => s.Hour < 4);
        // Öğleden sonraki saatleri kapat (4..nHours-1)
        for (int d = 0; d < nDays; d++)
        {
            for (int h = 4; h < nHours; h++)
            {
                if (!_selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == d && s.Hour == h))
                    _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(d, h));
            }
        }
        BuildTeacherAvailabilityGrid();
    }

    private void BtnMakeAfternoonOnly_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTeacherForAvailability == null) return;
        int nDays = _data.Constraints.DaysPerWeek;
        int nHours = _data.Constraints.HoursPerDay;
        int afternoonStart = Math.Max(0, nHours - 4);
        // Öğleden sonra saatlerini aç (Son 4 saat)
        _selectedTeacherForAvailability.UnavailableSlots.RemoveAll(s => s.Hour >= afternoonStart);
        // Sabah saatlerini kapat (0..afternoonStart-1)
        for (int d = 0; d < nDays; d++)
        {
            for (int h = 0; h < afternoonStart; h++)
            {
                if (!_selectedTeacherForAvailability.UnavailableSlots.Any(s => s.Day == d && s.Hour == h))
                    _selectedTeacherForAvailability.UnavailableSlots.Add(new TimeSlot(d, h));
            }
        }
        BuildTeacherAvailabilityGrid();
    }

    private string GetHourTime(int hour)
    {
        return _data.GetHourTime(hour);
    }


    private bool ValidateTeacherFreeDayCapacity(Teacher teacher, string selectedDay, ComboBox cmb)
    {
        if (selectedDay != "Yok")
        {
            int totalHours = _data.Assignments.Where(a => a.TeacherId == teacher.Id).Sum(a => a.TotalHours);
            int nDays = _data.Constraints?.DaysPerWeek ?? 5;
            int nHours = _data.Constraints?.HoursPerDay ?? 7;

            int freeCount = 1;
            if (selectedDay.StartsWith("Mümkün Olan"))
            {
                var digits = new string(selectedDay.Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out int fc) && fc > 0) freeCount = fc;
            }

            int allowedDays = nDays - freeCount;
            int maxCapacity = allowedDays * nHours;

            if (totalHours > maxCapacity)
            {
                ModernMessageBox.ShowWarning(
                    $"{teacher.Name} öğretmeninin haftalık {totalHours} saat dersi bulunmaktadır.\n\n" +
                    $"Haftada {freeCount} gün boş bırakıldığında kalan {allowedDays} günde (günlük maks {nHours} saatten) en fazla {maxCapacity} saat ders alabilir. " +
                    $"Kalan {totalHours - maxCapacity} saat fiziksel olarak sığmayacağı için bu öğretmene {freeCount} gün boş gün verilemez!\n\n" +
                    $"Lütfen önce öğretmenin ders yükünü en fazla {maxCapacity} saate düşürün.",
                    "Fiziksel Kapasite Yetersiz",
                    this);
                cmb.SelectedItem = teacher.PreferredFreeDayName;
                return false;
            }
        }
        return true;
    }

    private void CmbFreeDay_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (sender is ComboBox cmb && cmb.DataContext is Teacher teacher && cmb.SelectedItem is string selectedDay)
        {
            if (!ValidateTeacherFreeDayCapacity(teacher, selectedDay, cmb)) return;

            teacher.PreferredFreeDayName = selectedDay;
            if (_selectedTeacherForAvailability == teacher)
            {
                BuildTeacherAvailabilityGrid();
            }
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var c = _data.Constraints;

        if (int.TryParse(TxtDaysPerWeek.Text, out int days) && days is >= 1 and <= 7)
            c.DaysPerWeek = days;

        if (int.TryParse(TxtHoursPerDay.Text, out int hours) && hours is >= 1 and <= 12)
            c.HoursPerDay = hours;

        if (int.TryParse(TxtSolverTimeout.Text.Trim(), out int timeout) && timeout >= 0)
            c.SolverTimeoutSeconds = timeout;

        if (int.TryParse(TxtMaxTotalGapsPerDay.Text, out int maxGaps))
            c.MaxTotalGapsPerDay = maxGaps;

        if (int.TryParse(TxtMaxGapsPerWeek.Text, out int maxWeekGaps))
            c.MaxGapsPerWeek = maxWeekGaps;

        c.SpreadLessonsOverDays = ChkSpreadLessons.IsChecked == true;
        c.EnforceMinDaySpanBetweenBlocks = ChkMinDaySpan.IsChecked == true;
        c.AllowClassGaps = ChkAllowClassGaps.IsChecked != true; // False = no gaps allowed
        c.EnforceClassDailyBalance = ChkClassDailyBalance.IsChecked == true;
        c.PreferHardLessonsInMorning = ChkPreferHardLessons.IsChecked == true;
        c.PreventHeavyDaysForClasses = ChkPreventHeavyDays.IsChecked == true;
        c.ProtectPostPhysicalEducation = ChkProtectPostPE.IsChecked == true;
        c.EnforceTeacherMinDailyLessons = ChkTeacherMinDaily.IsChecked == true;
        switch (CmbTeacherMinDailyLessons.SelectedIndex)
        {
            case 0: c.TeacherMinDailyLessons = 2; break;
            case 1: c.TeacherMinDailyLessons = 3; break;
            case 2: c.TeacherMinDailyLessons = 4; break;
            case 3: c.TeacherMinDailyLessons = 5; break;
            default: c.TeacherMinDailyLessons = 3; break;
        }
        c.EnforceTeacherMaxDaysPerWeek = ChkTeacherMaxDays.IsChecked == true;
        if (CmbGeneralFreeDayWeight?.SelectedItem is ComboBoxItem gItem && int.TryParse(gItem.Tag?.ToString(), out int gw))
            c.FreeDayWeight = gw;

        switch (CmbConsecutiveGaps.SelectedIndex)
        {
            case 0: c.MaxConsecutiveGaps = 1; break;
            case 1: c.MaxConsecutiveGaps = 0; break;
            case 2: c.MaxConsecutiveGaps = 2; break;
            case 3: c.MaxConsecutiveGaps = 99; break;
        }

        // Çubuklardan (Slider) belirlenen tam yüzdelik değerler doğrudan kısıtlamalara aktarılır
        c.MaxConsecutiveGapsWeight = (int)Math.Round(SldConsecutiveGapsWeight.Value);
        c.KeepTeachersAtSchoolFullDay = ChkKeepTeachersFullDay.IsChecked == true;
        c.SpreadFullDayWeight = (int)Math.Round(SldSpreadFullDayWeight.Value);
        c.ClassDailyBalanceWeight = (int)Math.Round(SldClassDailyBalanceWeight.Value);
        c.TeacherMinDailyLessonsWeight = (int)Math.Round(SldTeacherMinDailyWeight.Value);
        c.PreferHardLessonsWeight = (int)Math.Round(SldPreferHardLessonsWeight.Value);
        c.ProtectPostPEWeight = (int)Math.Round(SldProtectPostPEWeight.Value);

        // Yeni kısıtlamaların ayarlarını kaydet
        c.EnforceTeacherDailyBalance = ChkTeacherDailyBalance.IsChecked == true;
        c.TeacherDailyBalanceWeight = (int)Math.Round(SldTeacherDailyBalanceWeight.Value);

        c.PreventConsecutiveHeavyLessons = ChkPreventConsecutiveHeavy.IsChecked == true;
        c.ConsecutiveHeavyLessonsWeight = (int)Math.Round(SldPreventConsecutiveHeavyWeight.Value);

        c.PreventConsecutiveSameClassLessons = ChkPreventConsecutiveSameClass.IsChecked == true;
        c.ConsecutiveSameClassLessonsWeight = (int)Math.Round(SldPreventConsecutiveSameClassWeight.Value);

        c.SynchronizeSpecificSubject = ChkSynchronizeSubject.IsChecked == true;
        c.SynchronizedSubjectName = TxtSyncSubjectName.Text?.Trim() ?? "Rehberlik";
        if (CmbSyncDay.SelectedItem is ComboBoxItem dayItem && int.TryParse(dayItem.Tag?.ToString(), out int sDay))
            c.SynchronizedDay = sDay;
        if (CmbSyncHour.SelectedItem is ComboBoxItem hourItem && int.TryParse(hourItem.Tag?.ToString(), out int sHour))
            c.SynchronizedHour = sHour;
        c.SynchronizeSubjectWeight = (int)Math.Round(SldSynchronizeSubjectWeight.Value);

        // Seçili öğretmenin özel kısıtlamalarını kaydet
        SaveCurrentTeacherCustomSettings();

        // Commit DataGrid edits
        DgTeacherConstraints.CommitEdit(DataGridEditingUnit.Row, true);
        DgClassConstraints.CommitEdit(DataGridEditingUnit.Row, true);
        DgSubjectConstraints.CommitEdit(DataGridEditingUnit.Row, true);

        ModernMessageBox.ShowSuccess("Tüm okul, öğretmen, sınıf ve ders kısıtlamaları başarıyla kaydedildi!\nOtomatik dağıtım bu kurallara göre çalışacaktır.", "Kısıtlamalar Kaydedildi", this);

        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // YÜZDELİK ÇUBUKLAR (SLIDER) VE HIZLI SEÇİM (PRESET) ÇİFT YÖNLÜ SENKRONİZASYONU
    private bool _isUpdatingWeights = false;

    private void SetupWeightControl(Slider slider, TextBlock textBlock, ComboBox comboBox, int initialValue)
    {
        _isUpdatingWeights = true;
        int val = Math.Clamp(initialValue, 0, 100);
        slider.Value = val;
        textBlock.Text = $"%{val}";
        UpdateComboFromValue(comboBox, val);
        _isUpdatingWeights = false;
    }

    private static void UpdateComboFromValue(ComboBox comboBox, int value)
    {
        int index = value switch
        {
            100 => 0,
            80 => 1,
            50 => 2,
            25 => 3,
            0 => 4,
            _ => 5 // Özel Seviye
        };
        if (comboBox.SelectedIndex != index)
        {
            comboBox.SelectedIndex = index;
        }
    }

    private void SldWeight_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _isUpdatingWeights) return;
        if (sender is not Slider slider) return;

        int intVal = (int)Math.Round(slider.Value);

        _isUpdatingWeights = true;
        if (slider == SldConsecutiveGapsWeight && TxtConsecutiveGapsWeight != null && CmbConsecutiveGapsWeight != null)
        {
            TxtConsecutiveGapsWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbConsecutiveGapsWeight, intVal);
        }
        else if (slider == SldSpreadFullDayWeight && TxtSpreadFullDayWeight != null && CmbSpreadFullDayWeight != null)
        {
            TxtSpreadFullDayWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbSpreadFullDayWeight, intVal);
        }
        else if (slider == SldClassDailyBalanceWeight && TxtClassDailyBalanceWeight != null && CmbClassDailyBalanceWeight != null)
        {
            TxtClassDailyBalanceWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbClassDailyBalanceWeight, intVal);
        }
        else if (slider == SldTeacherMinDailyWeight && TxtTeacherMinDailyWeight != null && CmbTeacherMinDailyWeight != null)
        {
            TxtTeacherMinDailyWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbTeacherMinDailyWeight, intVal);
        }
        else if (slider == SldPreferHardLessonsWeight && TxtPreferHardLessonsWeight != null && CmbPreferHardLessonsWeight != null)
        {
            TxtPreferHardLessonsWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbPreferHardLessonsWeight, intVal);
        }
        else if (slider == SldProtectPostPEWeight && TxtProtectPostPEWeight != null && CmbProtectPostPEWeight != null)
        {
            TxtProtectPostPEWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbProtectPostPEWeight, intVal);
        }
        else if (slider == SldTeacherDailyBalanceWeight && TxtTeacherDailyBalanceWeight != null && CmbTeacherDailyBalanceWeight != null)
        {
            TxtTeacherDailyBalanceWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbTeacherDailyBalanceWeight, intVal);
        }
        else if (slider == SldPreventConsecutiveHeavyWeight && TxtPreventConsecutiveHeavyWeight != null && CmbPreventConsecutiveHeavyWeight != null)
        {
            TxtPreventConsecutiveHeavyWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbPreventConsecutiveHeavyWeight, intVal);
        }
        else if (slider == SldSynchronizeSubjectWeight && TxtSynchronizeSubjectWeight != null && CmbSynchronizeSubjectWeight != null)
        {
            TxtSynchronizeSubjectWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbSynchronizeSubjectWeight, intVal);
        }
        else if (slider == SldPreventConsecutiveSameClassWeight && TxtPreventConsecutiveSameClassWeight != null && CmbPreventConsecutiveSameClassWeight != null)
        {
            TxtPreventConsecutiveSameClassWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbPreventConsecutiveSameClassWeight, intVal);
        }
        else if (slider == SldTeacherCustomConsecutiveGapsWeight && TxtTeacherCustomConsecutiveGapsWeight != null && CmbTeacherCustomConsecutiveGapsWeight != null)
        {
            TxtTeacherCustomConsecutiveGapsWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbTeacherCustomConsecutiveGapsWeight, intVal);
            SaveCurrentTeacherCustomSettings();
        }
        else if (slider == SldTeacherCustomSpreadFullDayWeight && TxtTeacherCustomSpreadFullDayWeight != null && CmbTeacherCustomSpreadFullDayWeight != null)
        {
            TxtTeacherCustomSpreadFullDayWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbTeacherCustomSpreadFullDayWeight, intVal);
            SaveCurrentTeacherCustomSettings();
        }
        else if (slider == SldTeacherCustomMinDailyWeight && TxtTeacherCustomMinDailyWeight != null && CmbTeacherCustomMinDailyWeight != null)
        {
            TxtTeacherCustomMinDailyWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbTeacherCustomMinDailyWeight, intVal);
            SaveCurrentTeacherCustomSettings();
        }
        else if (slider == SldTeacherCustomDailyBalanceWeight && TxtTeacherCustomDailyBalanceWeight != null && CmbTeacherCustomDailyBalanceWeight != null)
        {
            TxtTeacherCustomDailyBalanceWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbTeacherCustomDailyBalanceWeight, intVal);
            SaveCurrentTeacherCustomSettings();
        }
        else if (slider == SldTeacherCustomPreventConsecutiveSameClassWeight && TxtTeacherCustomPreventConsecutiveSameClassWeight != null && CmbTeacherCustomPreventConsecutiveSameClassWeight != null)
        {
            TxtTeacherCustomPreventConsecutiveSameClassWeight.Text = $"%{intVal}";
            UpdateComboFromValue(CmbTeacherCustomPreventConsecutiveSameClassWeight, intVal);
            SaveCurrentTeacherCustomSettings();
        }
        _isUpdatingWeights = false;
    }

    private void CmbWeight_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingWeights) return;
        if (sender is not ComboBox combo || combo.SelectedItem is not ComboBoxItem item) return;

        if (item.Tag is string tagStr && int.TryParse(tagStr, out int targetVal) && targetVal >= 0)
        {
            _isUpdatingWeights = true;
            if (combo == CmbConsecutiveGapsWeight && SldConsecutiveGapsWeight != null && TxtConsecutiveGapsWeight != null)
            {
                SldConsecutiveGapsWeight.Value = targetVal;
                TxtConsecutiveGapsWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbSpreadFullDayWeight && SldSpreadFullDayWeight != null && TxtSpreadFullDayWeight != null)
            {
                SldSpreadFullDayWeight.Value = targetVal;
                TxtSpreadFullDayWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbClassDailyBalanceWeight && SldClassDailyBalanceWeight != null && TxtClassDailyBalanceWeight != null)
            {
                SldClassDailyBalanceWeight.Value = targetVal;
                TxtClassDailyBalanceWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbTeacherMinDailyWeight && SldTeacherMinDailyWeight != null && TxtTeacherMinDailyWeight != null)
            {
                SldTeacherMinDailyWeight.Value = targetVal;
                TxtTeacherMinDailyWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbPreferHardLessonsWeight && SldPreferHardLessonsWeight != null && TxtPreferHardLessonsWeight != null)
            {
                SldPreferHardLessonsWeight.Value = targetVal;
                TxtPreferHardLessonsWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbProtectPostPEWeight && SldProtectPostPEWeight != null && TxtProtectPostPEWeight != null)
            {
                SldProtectPostPEWeight.Value = targetVal;
                TxtProtectPostPEWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbTeacherDailyBalanceWeight && SldTeacherDailyBalanceWeight != null && TxtTeacherDailyBalanceWeight != null)
            {
                SldTeacherDailyBalanceWeight.Value = targetVal;
                TxtTeacherDailyBalanceWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbPreventConsecutiveHeavyWeight && SldPreventConsecutiveHeavyWeight != null && TxtPreventConsecutiveHeavyWeight != null)
            {
                SldPreventConsecutiveHeavyWeight.Value = targetVal;
                TxtPreventConsecutiveHeavyWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbSynchronizeSubjectWeight && SldSynchronizeSubjectWeight != null && TxtSynchronizeSubjectWeight != null)
            {
                SldSynchronizeSubjectWeight.Value = targetVal;
                TxtSynchronizeSubjectWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbPreventConsecutiveSameClassWeight && SldPreventConsecutiveSameClassWeight != null && TxtPreventConsecutiveSameClassWeight != null)
            {
                SldPreventConsecutiveSameClassWeight.Value = targetVal;
                TxtPreventConsecutiveSameClassWeight.Text = $"%{targetVal}";
            }
            else if (combo == CmbTeacherCustomConsecutiveGapsWeight && SldTeacherCustomConsecutiveGapsWeight != null && TxtTeacherCustomConsecutiveGapsWeight != null)
            {
                SldTeacherCustomConsecutiveGapsWeight.Value = targetVal;
                TxtTeacherCustomConsecutiveGapsWeight.Text = $"%{targetVal}";
                SaveCurrentTeacherCustomSettings();
            }
            else if (combo == CmbTeacherCustomSpreadFullDayWeight && SldTeacherCustomSpreadFullDayWeight != null && TxtTeacherCustomSpreadFullDayWeight != null)
            {
                SldTeacherCustomSpreadFullDayWeight.Value = targetVal;
                TxtTeacherCustomSpreadFullDayWeight.Text = $"%{targetVal}";
                SaveCurrentTeacherCustomSettings();
            }
            else if (combo == CmbTeacherCustomMinDailyWeight && SldTeacherCustomMinDailyWeight != null && TxtTeacherCustomMinDailyWeight != null)
            {
                SldTeacherCustomMinDailyWeight.Value = targetVal;
                TxtTeacherCustomMinDailyWeight.Text = $"%{targetVal}";
                SaveCurrentTeacherCustomSettings();
            }
            else if (combo == CmbTeacherCustomDailyBalanceWeight && SldTeacherCustomDailyBalanceWeight != null && TxtTeacherCustomDailyBalanceWeight != null)
            {
                SldTeacherCustomDailyBalanceWeight.Value = targetVal;
                TxtTeacherCustomDailyBalanceWeight.Text = $"%{targetVal}";
                SaveCurrentTeacherCustomSettings();
            }
            else if (combo == CmbTeacherCustomPreventConsecutiveSameClassWeight && SldTeacherCustomPreventConsecutiveSameClassWeight != null && TxtTeacherCustomPreventConsecutiveSameClassWeight != null)
            {
                SldTeacherCustomPreventConsecutiveSameClassWeight.Value = targetVal;
                TxtTeacherCustomPreventConsecutiveSameClassWeight.Text = $"%{targetVal}";
                SaveCurrentTeacherCustomSettings();
            }
            _isUpdatingWeights = false;
        }
    }

    // ==========================================================
    // ÖĞRETMEN BAZLI ÖZEL KISITLAMALAR SEKMESİ MANTIĞI
    // ==========================================================
    private void InitCustomTeachersTab()
    {
        if (CmbCustomTeacherSelect == null) return;

        CmbCustomTeacherSelect.ItemsSource = null;
        CmbCustomTeacherSelect.ItemsSource = _data.Teachers;

        if (CmbTeacherCustomFreeDay != null)
            CmbTeacherCustomFreeDay.ItemsSource = FreeDayList;

        if (_data.Teachers.Count > 0)
        {
            CmbCustomTeacherSelect.SelectedIndex = 0;
            _selectedCustomTeacher = _data.Teachers[0];
            LoadTeacherCustomSettingsIntoForm(_selectedCustomTeacher);
        }
        else
        {
            _selectedCustomTeacher = null;
            LoadTeacherCustomSettingsIntoForm(null);
        }

        UpdateCustomTeachersSummary();
    }

    private void CmbCustomTeacherSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingCustomTeacherUI) return;

        // Önce önceki öğretmenin formdaki son değişikliklerini kaydet
        SaveCurrentTeacherCustomSettings();

        _selectedCustomTeacher = CmbCustomTeacherSelect.SelectedItem as Teacher;
        LoadTeacherCustomSettingsIntoForm(_selectedCustomTeacher);
    }

    private void LoadTeacherCustomSettingsIntoForm(Teacher? t)
    {
        if (PnlTeacherCustomControls == null || ChkEnableCustomConstraints == null) return;

        _isUpdatingCustomTeacherUI = true;

        if (CmbTeacherCustomFreeDay != null && CmbTeacherCustomFreeDay.ItemsSource == null)
        {
            CmbTeacherCustomFreeDay.ItemsSource = FreeDayList;
        }

        if (t == null)
        {
            PnlTeacherCustomControls.IsEnabled = false;
            ChkEnableCustomConstraints.IsEnabled = false;
            ChkEnableCustomConstraints.IsChecked = false;
            BtnResetTeacherCustomConstraints.IsEnabled = false;
            if (TxtCustomTeacherBadgeText != null)
                TxtCustomTeacherBadgeText.Text = "Lütfen listeden bir öğretmen seçiniz.";
            _isUpdatingCustomTeacherUI = false;
            return;
        }

        ChkEnableCustomConstraints.IsEnabled = true;
        BtnResetTeacherCustomConstraints.IsEnabled = true;
        ChkEnableCustomConstraints.IsChecked = t.HasCustomConstraints;

        if (t.HasCustomConstraints)
        {
            // Özel Kısıt Aktif Rozeti
            PnlTeacherCustomControls.IsEnabled = true;
            PnlTeacherCustomControls.Opacity = 1.0;
            if (PnlCustomTeacherBadge != null)
            {
                PnlCustomTeacherBadge.Background = new SolidColorBrush(Color.FromRgb(250, 245, 255)); // Açık Mor
                PnlCustomTeacherBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(216, 180, 254)); // Mor Kenarlık
            }
            if (TxtCustomTeacherBadgeIcon != null)
                TxtCustomTeacherBadgeIcon.Text = "⭐";
            if (TxtCustomTeacherBadgeText != null)
            {
                TxtCustomTeacherBadgeText.Text = $"Bu öğretmen için ÖZEL KISITLAMALAR devrededir. Okulun genel kuralları bu öğretmen için geçersiz kılınmıştır.";
                TxtCustomTeacherBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(107, 33, 168));
            }

            // Kart 1: Ardışık Boşluk
            SelectConsecutiveGapsCombo(t.CustomMaxConsecutiveGaps);
            SetupWeightControl(SldTeacherCustomConsecutiveGapsWeight, TxtTeacherCustomConsecutiveGapsWeight, CmbTeacherCustomConsecutiveGapsWeight, t.CustomMaxConsecutiveGapsWeight);

            // Kart 2: Tüm Gün Okulda Tutma
            if (ChkTeacherCustomKeepFullDay != null)
                ChkTeacherCustomKeepFullDay.IsChecked = t.KeepAtSchoolFullDay;
            SetupWeightControl(SldTeacherCustomSpreadFullDayWeight, TxtTeacherCustomSpreadFullDayWeight, CmbTeacherCustomSpreadFullDayWeight, t.CustomSpreadFullDayWeight);

            // Kart 3: Günlük & Haftalık Boşluk Limitleri
            if (TxtTeacherCustomMaxDailyGaps != null)
                TxtTeacherCustomMaxDailyGaps.Text = t.MaxGapsPerDay.ToString();
            if (TxtTeacherCustomMaxWeeklyGaps != null)
                TxtTeacherCustomMaxWeeklyGaps.Text = t.CustomMaxGapsPerWeek.ToString();

            // Kart 4: Günlük & Haftalık Ders Sınırları ve Gün Toplama
            if (TxtTeacherCustomMaxHoursPerDay != null)
                TxtTeacherCustomMaxHoursPerDay.Text = t.MaxHoursPerDay.ToString();
            if (TxtTeacherCustomMaxConsecutiveLessons != null)
                TxtTeacherCustomMaxConsecutiveLessons.Text = t.MaxConsecutiveLessons.ToString();
            if (ChkTeacherCustomEnforceMaxDays != null)
                ChkTeacherCustomEnforceMaxDays.IsChecked = t.CustomEnforceMaxDaysPerWeek;
            if (TxtTeacherCustomMaxDaysPerWeek != null)
                TxtTeacherCustomMaxDaysPerWeek.Text = t.MaxDaysPerWeek.ToString();
            if (ChkTeacherCustomEnforceMinDaily != null)
                ChkTeacherCustomEnforceMinDaily.IsChecked = t.CustomEnforceMinDailyLessons;
            if (TxtTeacherCustomMinHoursPerDay != null)
                TxtTeacherCustomMinHoursPerDay.Text = t.MinHoursPerDay.ToString();
            SetupWeightControl(SldTeacherCustomMinDailyWeight, TxtTeacherCustomMinDailyWeight, CmbTeacherCustomMinDailyWeight, t.CustomMinDailyLessonsWeight);

            // Kart 5: Günlük Ders Yükü Dengesi
            if (ChkTeacherCustomDailyBalance != null)
                ChkTeacherCustomDailyBalance.IsChecked = t.CustomDailyBalance;
            if (TxtTeacherCustomDailyVariance != null)
                TxtTeacherCustomDailyVariance.Text = t.CustomDailyVariance.ToString();
            SetupWeightControl(SldTeacherCustomDailyBalanceWeight, TxtTeacherCustomDailyBalanceWeight, CmbTeacherCustomDailyBalanceWeight, t.CustomDailyBalanceWeight);

            // Kart 6: Aynı Sınıfa Üst Üste Ders Verme Engeli
            if (ChkTeacherCustomPreventConsecutiveSameClass != null)
                ChkTeacherCustomPreventConsecutiveSameClass.IsChecked = t.CustomPreventConsecutiveSameClass;
            SetupWeightControl(SldTeacherCustomPreventConsecutiveSameClassWeight, TxtTeacherCustomPreventConsecutiveSameClassWeight, CmbTeacherCustomPreventConsecutiveSameClassWeight, t.CustomConsecutiveSameClassWeight);

            // Kart 7: Boş Gün Tercihi
            if (CmbTeacherCustomFreeDay != null)
                CmbTeacherCustomFreeDay.SelectedItem = t.PreferredFreeDayName;
            if (CmbTeacherCustomFreeDayWeight != null)
            {
                for (int i = 0; i < CmbTeacherCustomFreeDayWeight.Items.Count; i++)
                {
                    if (CmbTeacherCustomFreeDayWeight.Items[i] is ComboBoxItem item && item.Tag?.ToString() == t.CustomFreeDayWeight.ToString())
                    {
                        CmbTeacherCustomFreeDayWeight.SelectedIndex = i;
                        break;
                    }
                }
            }

            // Kart 8: Ders Bloklarını Yayma
            if (ChkTeacherCustomSpreadLessons != null)
                ChkTeacherCustomSpreadLessons.IsChecked = t.CustomSpreadLessonsOverDays;
            if (ChkTeacherCustomMinDaySpan != null)
                ChkTeacherCustomMinDaySpan.IsChecked = t.CustomMinDaySpanBetweenBlocks;
        }
        else
        {
            // Genel Kurallar Miras Alındı Rozeti
            PnlTeacherCustomControls.IsEnabled = false;
            PnlTeacherCustomControls.Opacity = 0.55;
            if (PnlCustomTeacherBadge != null)
            {
                PnlCustomTeacherBadge.Background = new SolidColorBrush(Color.FromRgb(240, 253, 244)); // Açık Yeşil
                PnlCustomTeacherBadge.BorderBrush = new SolidColorBrush(Color.FromRgb(134, 239, 172)); // Yeşil Kenarlık
            }
            if (TxtCustomTeacherBadgeIcon != null)
                TxtCustomTeacherBadgeIcon.Text = "🌐";
            if (TxtCustomTeacherBadgeText != null)
            {
                TxtCustomTeacherBadgeText.Text = $"Bu öğretmen şu anda okulun GENEL KURALLARINI kullanıyor (Miras alındı). Değiştirmek için yukarıdan etkinleştirin.";
                TxtCustomTeacherBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(22, 101, 52));
            }

            // Formda okulun genel kısıtlamalarını göster (Referans olarak izlenebilir)
            SelectConsecutiveGapsCombo(_data.Constraints.MaxConsecutiveGaps);
            SetupWeightControl(SldTeacherCustomConsecutiveGapsWeight, TxtTeacherCustomConsecutiveGapsWeight, CmbTeacherCustomConsecutiveGapsWeight, _data.Constraints.MaxConsecutiveGapsWeight);

            if (ChkTeacherCustomKeepFullDay != null)
                ChkTeacherCustomKeepFullDay.IsChecked = _data.Constraints.KeepTeachersAtSchoolFullDay;
            SetupWeightControl(SldTeacherCustomSpreadFullDayWeight, TxtTeacherCustomSpreadFullDayWeight, CmbTeacherCustomSpreadFullDayWeight, _data.Constraints.SpreadFullDayWeight);

            if (TxtTeacherCustomMaxDailyGaps != null)
                TxtTeacherCustomMaxDailyGaps.Text = _data.Constraints.MaxTotalGapsPerDay.ToString();
            if (TxtTeacherCustomMaxWeeklyGaps != null)
                TxtTeacherCustomMaxWeeklyGaps.Text = _data.Constraints.MaxGapsPerWeek.ToString();

            if (TxtTeacherCustomMaxHoursPerDay != null)
                TxtTeacherCustomMaxHoursPerDay.Text = _data.Constraints.HoursPerDay.ToString();
            if (TxtTeacherCustomMaxConsecutiveLessons != null)
                TxtTeacherCustomMaxConsecutiveLessons.Text = "4";
            if (ChkTeacherCustomEnforceMaxDays != null)
                ChkTeacherCustomEnforceMaxDays.IsChecked = _data.Constraints.EnforceTeacherMaxDaysPerWeek;
            if (TxtTeacherCustomMaxDaysPerWeek != null)
                TxtTeacherCustomMaxDaysPerWeek.Text = _data.Constraints.DaysPerWeek.ToString();
            if (ChkTeacherCustomEnforceMinDaily != null)
                ChkTeacherCustomEnforceMinDaily.IsChecked = _data.Constraints.EnforceTeacherMinDailyLessons;
            if (TxtTeacherCustomMinHoursPerDay != null)
                TxtTeacherCustomMinHoursPerDay.Text = "2";
            SetupWeightControl(SldTeacherCustomMinDailyWeight, TxtTeacherCustomMinDailyWeight, CmbTeacherCustomMinDailyWeight, _data.Constraints.TeacherMinDailyLessonsWeight);

            if (ChkTeacherCustomDailyBalance != null)
                ChkTeacherCustomDailyBalance.IsChecked = _data.Constraints.EnforceTeacherDailyBalance;
            if (TxtTeacherCustomDailyVariance != null)
                TxtTeacherCustomDailyVariance.Text = "2";
            SetupWeightControl(SldTeacherCustomDailyBalanceWeight, TxtTeacherCustomDailyBalanceWeight, CmbTeacherCustomDailyBalanceWeight, _data.Constraints.TeacherDailyBalanceWeight);

            if (ChkTeacherCustomPreventConsecutiveSameClass != null)
                ChkTeacherCustomPreventConsecutiveSameClass.IsChecked = _data.Constraints.PreventConsecutiveSameClassLessons;
            SetupWeightControl(SldTeacherCustomPreventConsecutiveSameClassWeight, TxtTeacherCustomPreventConsecutiveSameClassWeight, CmbTeacherCustomPreventConsecutiveSameClassWeight, _data.Constraints.ConsecutiveSameClassLessonsWeight);

            if (CmbTeacherCustomFreeDay != null)
                CmbTeacherCustomFreeDay.SelectedItem = t.PreferredFreeDayName;
            if (CmbTeacherCustomFreeDayWeight != null)
            {
                for (int i = 0; i < CmbTeacherCustomFreeDayWeight.Items.Count; i++)
                {
                    if (CmbTeacherCustomFreeDayWeight.Items[i] is ComboBoxItem item && item.Tag?.ToString() == _data.Constraints.FreeDayWeight.ToString())
                    {
                        CmbTeacherCustomFreeDayWeight.SelectedIndex = i;
                        break;
                    }
                }
            }

            if (ChkTeacherCustomSpreadLessons != null)
                ChkTeacherCustomSpreadLessons.IsChecked = _data.Constraints.SpreadLessonsOverDays;
            if (ChkTeacherCustomMinDaySpan != null)
                ChkTeacherCustomMinDaySpan.IsChecked = _data.Constraints.EnforceMinDaySpanBetweenBlocks;
        }

        UpdateCustomTeachersSummary();
        _isUpdatingCustomTeacherUI = false;
    }

    private void SelectConsecutiveGapsCombo(int gaps)
    {
        if (CmbTeacherCustomConsecutiveGaps == null) return;
        for (int i = 0; i < CmbTeacherCustomConsecutiveGaps.Items.Count; i++)
        {
            if (CmbTeacherCustomConsecutiveGaps.Items[i] is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int tagVal) && tagVal == gaps)
            {
                CmbTeacherCustomConsecutiveGaps.SelectedIndex = i;
                return;
            }
        }
        CmbTeacherCustomConsecutiveGaps.SelectedIndex = 0;
    }

    private void ChkEnableCustomConstraints_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedCustomTeacher == null) return;

        bool isEnabled = ChkEnableCustomConstraints.IsChecked == true;
        _selectedCustomTeacher.HasCustomConstraints = isEnabled;

        if (isEnabled)
        {
            // Genel ayarlardan ilk kopyayı alarak başlat
            _selectedCustomTeacher.CustomMaxConsecutiveGaps = _data.Constraints.MaxConsecutiveGaps;
            _selectedCustomTeacher.CustomMaxConsecutiveGapsWeight = _data.Constraints.MaxConsecutiveGapsWeight;
            _selectedCustomTeacher.KeepAtSchoolFullDay = _data.Constraints.KeepTeachersAtSchoolFullDay;
            _selectedCustomTeacher.CustomSpreadFullDayWeight = _data.Constraints.SpreadFullDayWeight;
            _selectedCustomTeacher.MaxGapsPerDay = _data.Constraints.MaxTotalGapsPerDay;
            _selectedCustomTeacher.CustomMaxGapsPerWeek = _data.Constraints.MaxGapsPerWeek;
            _selectedCustomTeacher.MaxHoursPerDay = _data.Constraints.HoursPerDay;
            _selectedCustomTeacher.MaxConsecutiveLessons = 4;
            _selectedCustomTeacher.CustomEnforceMaxDaysPerWeek = _data.Constraints.EnforceTeacherMaxDaysPerWeek;
            _selectedCustomTeacher.MaxDaysPerWeek = _data.Constraints.DaysPerWeek;
            _selectedCustomTeacher.CustomEnforceMinDailyLessons = _data.Constraints.EnforceTeacherMinDailyLessons;
            _selectedCustomTeacher.MinHoursPerDay = 2;
            _selectedCustomTeacher.CustomMinDailyLessonsWeight = _data.Constraints.TeacherMinDailyLessonsWeight;
            _selectedCustomTeacher.CustomDailyBalance = _data.Constraints.EnforceTeacherDailyBalance;
            _selectedCustomTeacher.CustomDailyVariance = 2;
            _selectedCustomTeacher.CustomDailyBalanceWeight = _data.Constraints.TeacherDailyBalanceWeight;
            _selectedCustomTeacher.CustomPreventConsecutiveSameClass = _data.Constraints.PreventConsecutiveSameClassLessons;
            _selectedCustomTeacher.CustomConsecutiveSameClassWeight = _data.Constraints.ConsecutiveSameClassLessonsWeight;
            _selectedCustomTeacher.CustomSpreadLessonsOverDays = _data.Constraints.SpreadLessonsOverDays;
            _selectedCustomTeacher.CustomMinDaySpanBetweenBlocks = _data.Constraints.EnforceMinDaySpanBetweenBlocks;
        }

        CmbCustomTeacherSelect?.Items.Refresh();
        LoadTeacherCustomSettingsIntoForm(_selectedCustomTeacher);
    }

    private void BtnResetTeacherCustomConstraints_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedCustomTeacher == null) return;

        _selectedCustomTeacher.HasCustomConstraints = false;
        _selectedCustomTeacher.CustomMaxConsecutiveGaps = _data.Constraints.MaxConsecutiveGaps;
        _selectedCustomTeacher.CustomMaxConsecutiveGapsWeight = _data.Constraints.MaxConsecutiveGapsWeight;
        _selectedCustomTeacher.KeepAtSchoolFullDay = _data.Constraints.KeepTeachersAtSchoolFullDay;
        _selectedCustomTeacher.CustomSpreadFullDayWeight = _data.Constraints.SpreadFullDayWeight;
        _selectedCustomTeacher.MaxGapsPerDay = _data.Constraints.MaxTotalGapsPerDay;
        _selectedCustomTeacher.CustomMaxGapsPerWeek = _data.Constraints.MaxGapsPerWeek;
        _selectedCustomTeacher.MaxHoursPerDay = _data.Constraints.HoursPerDay;
        _selectedCustomTeacher.MaxConsecutiveLessons = 4;
        _selectedCustomTeacher.CustomEnforceMaxDaysPerWeek = _data.Constraints.EnforceTeacherMaxDaysPerWeek;
        _selectedCustomTeacher.MaxDaysPerWeek = _data.Constraints.DaysPerWeek;
        _selectedCustomTeacher.CustomEnforceMinDailyLessons = _data.Constraints.EnforceTeacherMinDailyLessons;
        _selectedCustomTeacher.MinHoursPerDay = 2;
        _selectedCustomTeacher.CustomMinDailyLessonsWeight = _data.Constraints.TeacherMinDailyLessonsWeight;
        _selectedCustomTeacher.CustomDailyBalance = _data.Constraints.EnforceTeacherDailyBalance;
        _selectedCustomTeacher.CustomDailyVariance = 2;
        _selectedCustomTeacher.CustomDailyBalanceWeight = _data.Constraints.TeacherDailyBalanceWeight;
        _selectedCustomTeacher.CustomPreventConsecutiveSameClass = _data.Constraints.PreventConsecutiveSameClassLessons;
        _selectedCustomTeacher.CustomConsecutiveSameClassWeight = _data.Constraints.ConsecutiveSameClassLessonsWeight;
        _selectedCustomTeacher.CustomSpreadLessonsOverDays = _data.Constraints.SpreadLessonsOverDays;
        _selectedCustomTeacher.CustomMinDaySpanBetweenBlocks = _data.Constraints.EnforceMinDaySpanBetweenBlocks;

        CmbCustomTeacherSelect?.Items.Refresh();
        LoadTeacherCustomSettingsIntoForm(_selectedCustomTeacher);
    }

    private void TeacherCustomField_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingCustomTeacherUI) return;
        SaveCurrentTeacherCustomSettings();
    }

    private void TeacherCustomField_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingCustomTeacherUI) return;
        SaveCurrentTeacherCustomSettings();
    }

    private void TeacherCustomField_Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingCustomTeacherUI) return;
        SaveCurrentTeacherCustomSettings();
    }

    private void CmbTeacherCustomFreeDay_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingCustomTeacherUI) return;
        if (sender is ComboBox cmb && cmb.SelectedItem is string selectedDay && _selectedCustomTeacher != null)
        {
            if (!ValidateTeacherFreeDayCapacity(_selectedCustomTeacher, selectedDay, cmb)) return;

            _selectedCustomTeacher.PreferredFreeDayName = selectedDay;
            if (_selectedTeacherForAvailability == _selectedCustomTeacher)
            {
                BuildTeacherAvailabilityGrid();
            }
            DgTeacherConstraints?.Items.Refresh();
        }
    }

    private void SaveCurrentTeacherCustomSettings()
    {
        if (_selectedCustomTeacher == null || !_selectedCustomTeacher.HasCustomConstraints) return;

        // Kart 1: Ardışık Boşluk
        if (CmbTeacherCustomConsecutiveGaps?.SelectedItem is ComboBoxItem gapsItem && int.TryParse(gapsItem.Tag?.ToString(), out int gaps))
            _selectedCustomTeacher.CustomMaxConsecutiveGaps = gaps;

        if (SldTeacherCustomConsecutiveGapsWeight != null)
            _selectedCustomTeacher.CustomMaxConsecutiveGapsWeight = (int)Math.Round(SldTeacherCustomConsecutiveGapsWeight.Value);

        // Kart 2: Tüm Gün Okulda Tutma
        if (ChkTeacherCustomKeepFullDay != null)
            _selectedCustomTeacher.KeepAtSchoolFullDay = ChkTeacherCustomKeepFullDay.IsChecked == true;

        if (SldTeacherCustomSpreadFullDayWeight != null)
            _selectedCustomTeacher.CustomSpreadFullDayWeight = (int)Math.Round(SldTeacherCustomSpreadFullDayWeight.Value);

        // Kart 3: Günlük & Haftalık Boşluk Limitleri
        if (TxtTeacherCustomMaxDailyGaps != null && int.TryParse(TxtTeacherCustomMaxDailyGaps.Text.Trim(), out int maxDailyGaps) && maxDailyGaps >= 0)
            _selectedCustomTeacher.MaxGapsPerDay = maxDailyGaps;

        if (TxtTeacherCustomMaxWeeklyGaps != null && int.TryParse(TxtTeacherCustomMaxWeeklyGaps.Text.Trim(), out int maxWeeklyGaps) && maxWeeklyGaps >= 0)
            _selectedCustomTeacher.CustomMaxGapsPerWeek = maxWeeklyGaps;

        // Kart 4: Günlük & Haftalık Ders Sınırları ve Gün Toplama
        if (TxtTeacherCustomMaxHoursPerDay != null && int.TryParse(TxtTeacherCustomMaxHoursPerDay.Text.Trim(), out int maxHours) && maxHours > 0)
            _selectedCustomTeacher.MaxHoursPerDay = maxHours;

        if (TxtTeacherCustomMaxConsecutiveLessons != null && int.TryParse(TxtTeacherCustomMaxConsecutiveLessons.Text.Trim(), out int maxConsec) && maxConsec > 0)
            _selectedCustomTeacher.MaxConsecutiveLessons = maxConsec;

        if (ChkTeacherCustomEnforceMaxDays != null)
            _selectedCustomTeacher.CustomEnforceMaxDaysPerWeek = ChkTeacherCustomEnforceMaxDays.IsChecked == true;

        if (TxtTeacherCustomMaxDaysPerWeek != null && int.TryParse(TxtTeacherCustomMaxDaysPerWeek.Text.Trim(), out int maxDays) && maxDays is >= 1 and <= 7)
            _selectedCustomTeacher.MaxDaysPerWeek = maxDays;

        if (ChkTeacherCustomEnforceMinDaily != null)
            _selectedCustomTeacher.CustomEnforceMinDailyLessons = ChkTeacherCustomEnforceMinDaily.IsChecked == true;

        if (TxtTeacherCustomMinHoursPerDay != null && int.TryParse(TxtTeacherCustomMinHoursPerDay.Text.Trim(), out int minHours) && minHours >= 0)
            _selectedCustomTeacher.MinHoursPerDay = minHours;

        if (SldTeacherCustomMinDailyWeight != null)
            _selectedCustomTeacher.CustomMinDailyLessonsWeight = (int)Math.Round(SldTeacherCustomMinDailyWeight.Value);

        // Kart 5: Günlük Ders Yükü Dengesi
        if (ChkTeacherCustomDailyBalance != null)
            _selectedCustomTeacher.CustomDailyBalance = ChkTeacherCustomDailyBalance.IsChecked == true;

        if (TxtTeacherCustomDailyVariance != null && int.TryParse(TxtTeacherCustomDailyVariance.Text.Trim(), out int dailyVar) && dailyVar is >= 1 and <= 5)
            _selectedCustomTeacher.CustomDailyVariance = dailyVar;

        if (SldTeacherCustomDailyBalanceWeight != null)
            _selectedCustomTeacher.CustomDailyBalanceWeight = (int)Math.Round(SldTeacherCustomDailyBalanceWeight.Value);

        // Kart 6: Aynı Sınıfa Üst Üste Ders Verme Engeli
        if (ChkTeacherCustomPreventConsecutiveSameClass != null)
            _selectedCustomTeacher.CustomPreventConsecutiveSameClass = ChkTeacherCustomPreventConsecutiveSameClass.IsChecked == true;

        if (SldTeacherCustomPreventConsecutiveSameClassWeight != null)
            _selectedCustomTeacher.CustomConsecutiveSameClassWeight = (int)Math.Round(SldTeacherCustomPreventConsecutiveSameClassWeight.Value);

        // Kart 7: Boş Gün Tercihi
        if (CmbTeacherCustomFreeDay?.SelectedItem is string selectedFreeDay)
            _selectedCustomTeacher.PreferredFreeDayName = selectedFreeDay;
        if (CmbTeacherCustomFreeDayWeight?.SelectedItem is ComboBoxItem fdwItem && int.TryParse(fdwItem.Tag?.ToString(), out int fdw))
            _selectedCustomTeacher.CustomFreeDayWeight = fdw;

        // Kart 8: Ders Bloklarını Yayma
        if (ChkTeacherCustomSpreadLessons != null)
            _selectedCustomTeacher.CustomSpreadLessonsOverDays = ChkTeacherCustomSpreadLessons.IsChecked == true;

        if (ChkTeacherCustomMinDaySpan != null)
            _selectedCustomTeacher.CustomMinDaySpanBetweenBlocks = ChkTeacherCustomMinDaySpan.IsChecked == true;
    }

    private void CmbTeacherCustomFreeDayWeight_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _isUpdatingCustomTeacherUI || _selectedCustomTeacher == null) return;
        SaveCurrentTeacherCustomSettings();
    }

    private void UpdateCustomTeachersSummary()
    {
        if (TxtCustomTeachersSummary == null) return;

        var customTeachers = _data.Teachers.Where(t => t.HasCustomConstraints).ToList();
        if (customTeachers.Count == 0)
        {
            TxtCustomTeachersSummary.Text = "💡 Şu anda hiçbir öğretmene özel kısıtlama tanımlı değil. Tüm öğretmenler okulun genel kurallarına tabidir.";
            TxtCustomTeachersSummary.Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139));
        }
        else
        {
            var names = string.Join(", ", customTeachers.Select(t => t.Name));
            TxtCustomTeachersSummary.Text = $"⭐ Özel Kısıt Tanımlı {customTeachers.Count} Öğretmen: {names}";
            TxtCustomTeachersSummary.Foreground = new SolidColorBrush(Color.FromRgb(124, 58, 237));
        }
    }
}
