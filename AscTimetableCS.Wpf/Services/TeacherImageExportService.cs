using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Services;

public static class TeacherImageExportService
{
    public static int ExportAllTeachers(TimetableData data, string outputFolder, bool? useShortNames = null)
    {
        Directory.CreateDirectory(outputFolder);
        int exported = 0;
        bool shortNames = useShortNames ?? data.UseShortSubjectNamesInReports;

        foreach (var teacher in data.Teachers)
        {
            string fileName = $"{SanitizeFileName(teacher.Name)}_Ders_Programi.png";
            string filePath = Path.Combine(outputFolder, fileName);
            ExportTeacherCard(data, teacher, filePath, shortNames);
            exported++;
        }

        return exported;
    }

    public static void ExportTeacherCard(TimetableData data, Teacher teacher, string filePath, bool? useShortNames = null)
    {
        double width = 1100;
        double height = 750;
        bool shortNames = useShortNames ?? data.UseShortSubjectNamesInReports;

        var card = BuildTeacherVisualCard(data, teacher, width, height, shortNames);

        card.Measure(new Size(width, height));
        card.Arrange(new Rect(0, 0, width, height));
        card.UpdateLayout();

        var renderBitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        renderBitmap.Render(card);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(renderBitmap));

        using var fs = new FileStream(filePath, FileMode.Create);
        encoder.Save(fs);
    }

    private static FrameworkElement BuildTeacherVisualCard(TimetableData data, Teacher teacher, double width, double height, bool shortNames = false)
    {
        int nDays = data.Constraints.DaysPerWeek;
        int nHours = data.Constraints.HoursPerDay;
        int courseHours = (data.CourseSettings?.Enabled == true) ? data.CourseSettings.HoursPerDay : 0;
        int totalRows = 1 + nHours + courseHours; // Başlık satırı + Normal saatler + Kurs saatleri

        int teacherTotalHours = data.Assignments.Where(a => a.TeacherId == teacher.Id).Sum(a => a.TotalHours);

        var root = new Border
        {
            Width = width,
            Height = height,
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(20)
        };

        var mainPanel = new Grid();
        mainPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(85) }); // Header
        mainPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Grid
        mainPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(45) }); // Footer

        // 1. ÜST HEADER
        var headerBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)), // #1E293B
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 10, 16, 10),
            Margin = new Thickness(0, 0, 0, 12)
        };

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Sol: Okul Bilgisi
        var schoolPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        schoolPanel.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(data.SchoolInfo?.Name) ? data.SchoolName : data.SchoolInfo.Name,
            Foreground = Brushes.White,
            FontSize = 18,
            FontWeight = FontWeights.Bold
        });
        string termStr = string.IsNullOrWhiteSpace(data.SchoolInfo?.Term) ? "1. Dönem" : data.SchoolInfo.Term;
        string yearStr = string.IsNullOrWhiteSpace(data.SchoolInfo?.AcademicYear) ? data.AcademicYear : data.SchoolInfo.AcademicYear;
        schoolPanel.Children.Add(new TextBlock
        {
            Text = $"{yearStr} • {termStr} Haftalık Öğretmen Ders Programı",
            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
            FontSize = 12,
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(schoolPanel, 0);
        headerGrid.Children.Add(schoolPanel);

        // Sağ: Öğretmen Bilgisi
        var teacherPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        teacherPanel.Children.Add(new TextBlock
        {
            Text = teacher.Name.ToUpperInvariant(),
            Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250)), // Mavi vurgulu
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Right
        });
        teacherPanel.Children.Add(new TextBlock
        {
            Text = $"Branş: {teacher.Branch} | Toplam: {teacherTotalHours} Saat/Hafta",
            Foreground = Brushes.White,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Right,
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(teacherPanel, 1);
        headerGrid.Children.Add(teacherPanel);

        headerBorder.Child = headerGrid;
        Grid.SetRow(headerBorder, 0);
        mainPanel.Children.Add(headerBorder);

        // 2. ORTA DERS TABLOSU
        var timetableGrid = new Grid();
        timetableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) }); // Saat sütunu
        for (int d = 0; d < nDays; d++)
        {
            timetableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        timetableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) }); // Gün başlıkları
        for (int r = 1; r < totalRows; r++)
        {
            timetableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        // Sol Üst Köşe
        var corner = new Border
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
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetRow(corner, 0);
        Grid.SetColumn(corner, 0);
        timetableGrid.Children.Add(corner);

        // Gün Başlıkları
        for (int d = 0; d < nDays; d++)
        {
            var dayBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(1),
                Child = new TextBlock
                {
                    Text = TimeSlot.DayNames[d].ToUpperInvariant(),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(dayBorder, 0);
            Grid.SetColumn(dayBorder, d + 1);
            timetableGrid.Children.Add(dayBorder);
        }

        // Saat Satırları ve Hücreler
        for (int h = 0; h < nHours; h++)
        {
            var hourSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            hourSp.Children.Add(new TextBlock
            {
                Text = $"{h + 1}. Ders",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            string hourTimeStr = data.GetHourTime(h);
            if (!string.IsNullOrEmpty(hourTimeStr))
            {
                hourSp.Children.Add(new TextBlock
                {
                    Text = hourTimeStr,
                    FontSize = 9,
                    Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 1, 0, 0)
                });
            }

            var hourBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(1),
                Child = hourSp
            };
            Grid.SetRow(hourBorder, h + 1);
            Grid.SetColumn(hourBorder, 0);
            timetableGrid.Children.Add(hourBorder);

            // Hücreler
            for (int d = 0; d < nDays; d++)
            {
                var cell = data.Solution.FirstOrDefault(c => c.TeacherId == teacher.Id && c.Day == d && c.Hour == h);
                var cellBorder = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(1)
                };

                if (cell != null)
                {
                    Color color = Colors.DodgerBlue;
                    try
                    {
                        color = (Color)ColorConverter.ConvertFromString(cell.SubjectColor);
                    }
                    catch { }

                    cellBorder.Background = new SolidColorBrush(color);
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(220, color.R, color.G, color.B));

                    var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    p.Children.Add(new TextBlock
                    {
                        Text = data.FormatSubjectName(cell, shortNames),
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    p.Children.Add(new TextBlock
                    {
                        Text = cell.ClassName,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 10,
                        Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    cellBorder.Child = p;
                }
                else
                {
                    // Boş saat
                    bool isFreeDay = teacher.PreferredFreeDay == d;
                    cellBorder.Background = new SolidColorBrush(isFreeDay ? Color.FromRgb(241, 245, 249) : Colors.White);
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));

                    if (isFreeDay)
                    {
                        cellBorder.Child = new TextBlock
                        {
                            Text = "Boş Gün",
                            FontSize = 9,
                            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                    }
                }

                Grid.SetRow(cellBorder, h + 1);
                Grid.SetColumn(cellBorder, d + 1);
                timetableGrid.Children.Add(cellBorder);
            }
        }

        // Varsa Kurs Saatleri
        for (int ch = 0; ch < courseHours; ch++)
        {
            int rowIdx = 1 + nHours + ch;
            var courseHeader = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(245, 243, 255)), // Mor
                BorderBrush = new SolidColorBrush(Color.FromRgb(221, 214, 254)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(1),
                Child = new TextBlock
                {
                    Text = $"Kurs {ch + 1}",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(109, 40, 217)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(courseHeader, rowIdx);
            Grid.SetColumn(courseHeader, 0);
            timetableGrid.Children.Add(courseHeader);

            for (int d = 0; d < nDays; d++)
            {
                var cSession = data.Courses.FirstOrDefault(c => c.TeacherId == teacher.Id && c.Day == d && c.CourseHourIndex == ch);
                var cBorder = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(1)
                };

                if (cSession != null)
                {
                    cBorder.Background = new SolidColorBrush(Color.FromRgb(124, 58, 237)); // #7C3AED
                    cBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(109, 40, 217));

                    var cp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    cp.Children.Add(new TextBlock
                    {
                        Text = $"🎯 {data.FormatSubjectName(cSession, shortNames)}",
                        FontWeight = FontWeights.Bold,
                        FontSize = 10,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    cp.Children.Add(new TextBlock
                    {
                        Text = cSession.ClassOrGroupName,
                        FontSize = 9,
                        Foreground = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    cBorder.Child = cp;
                }
                else
                {
                    cBorder.Background = new SolidColorBrush(Color.FromRgb(250, 250, 250));
                    cBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
                }

                Grid.SetRow(cBorder, rowIdx);
                Grid.SetColumn(cBorder, d + 1);
                timetableGrid.Children.Add(cBorder);
            }
        }

        Grid.SetRow(timetableGrid, 1);
        mainPanel.Children.Add(timetableGrid);

        // 3. ALT FOOTER
        var footerBorder = new Border
        {
            Margin = new Thickness(0, 10, 0, 0),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(4, 8, 4, 0)
        };

        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Nöbet Bilgisi
        var duty = data.DutyAssignments.FirstOrDefault(d => d.TeacherId == teacher.Id);
        string dutyText = duty != null && duty.Day >= 0 && duty.Day < TimeSlot.DayNames.Length
            ? $"🛡️ Haftalık Nöbet Görevi: {TimeSlot.DayNames[duty.Day]} — {duty.DutyPlaceName}" 
            : "🛡️ Nöbet Görevi: Tanımlanmadı";

        var txtDuty = new TextBlock
        {
            Text = dutyText,
            FontWeight = FontWeights.SemiBold,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(txtDuty, 0);
        footerGrid.Children.Add(txtDuty);

        // İdareci & Sistem İmzası
        var txtSign = new TextBlock
        {
            Text = $"DagitPro Akıllı Okul Yönetim Sistemi • {DateTime.Now:dd.MM.yyyy HH:mm}",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(txtSign, 1);
        footerGrid.Children.Add(txtSign);

        footerBorder.Child = footerGrid;
        Grid.SetRow(footerBorder, 2);
        mainPanel.Children.Add(footerBorder);

        root.Child = mainPanel;
        return root;
    }

    private static string SanitizeFileName(string name)
    {
        var invalids = Path.GetInvalidFileNameChars();
        string safe = new string(name.Select(c => invalids.Contains(c) ? '_' : c).ToArray());
        return safe.Replace(' ', '_');
    }
}
