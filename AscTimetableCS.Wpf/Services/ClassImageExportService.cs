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

public static class ClassImageExportService
{
    public static int ExportAllClasses(TimetableData data, string outputFolder, bool? useShortNames = null)
    {
        Directory.CreateDirectory(outputFolder);
        int exported = 0;
        bool shortNames = useShortNames ?? data.UseShortSubjectNamesInReports;

        foreach (var cls in data.Classes)
        {
            string fileName = $"{SanitizeFileName(cls.Name)}_Ders_Programi.png";
            string filePath = Path.Combine(outputFolder, fileName);
            ExportClassCard(data, cls, filePath, shortNames);
            exported++;
        }

        return exported;
    }

    public static void ExportClassCard(TimetableData data, SchoolClass cls, string filePath, bool? useShortNames = null)
    {
        double width = 1100;
        double height = 750;
        bool shortNames = useShortNames ?? data.UseShortSubjectNamesInReports;

        var card = BuildClassVisualCard(data, cls, width, height, shortNames);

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

    private static FrameworkElement BuildClassVisualCard(TimetableData data, SchoolClass cls, double width, double height, bool shortNames = false)
    {
        int nDays = data.Constraints.DaysPerWeek;
        int nHours = data.Constraints.HoursPerDay;
        int courseHours = (data.CourseSettings?.Enabled == true) ? data.CourseSettings.HoursPerDay : 0;
        int totalRows = 1 + nHours + courseHours;

        int classTotalHours = data.Assignments.Where(a => a.ClassName == cls.Name).Sum(a => a.TotalHours);

        // Rehberlik öğretmeni bulma (varsa tanımlı sınıf öğretmeni veya "Rehberlik" dersinin öğretmeni)
        string guideTeacherStr;
        if (!string.IsNullOrWhiteSpace(cls.ClassTeacherName))
        {
            guideTeacherStr = $"Sınıf Rehber Öğretmeni: {cls.ClassTeacherName}";
        }
        else
        {
            var guideLesson = data.Assignments.FirstOrDefault(a => a.ClassName == cls.Name && 
                (a.SubjectName.Contains("Rehber", StringComparison.OrdinalIgnoreCase) || 
                 a.SubjectName.Contains("Kariyer", StringComparison.OrdinalIgnoreCase)));
            guideTeacherStr = guideLesson != null ? $"Sınıf Rehber Öğretmeni: {guideLesson.TeacherName}" : $"Kademe: {cls.GradeLevel}. Sınıf";
        }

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
        mainPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(85) });
        mainPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        mainPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(45) });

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
            Text = $"{yearStr} • {termStr} Sınıf Haftalık Ders Çizelgesi",
            Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
            FontSize = 12,
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(schoolPanel, 0);
        headerGrid.Children.Add(schoolPanel);

        // Sağ: Sınıf Bilgisi
        var classPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        classPanel.Children.Add(new TextBlock
        {
            Text = $"{cls.Name.ToUpperInvariant()} SINIFI",
            Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)), // Yeşil vurgulu #34D399
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Right
        });
        classPanel.Children.Add(new TextBlock
        {
            Text = $"{guideTeacherStr} | Toplam: {classTotalHours} Saat/Hafta",
            Foreground = Brushes.White,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Right,
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(classPanel, 1);
        headerGrid.Children.Add(classPanel);

        headerBorder.Child = headerGrid;
        Grid.SetRow(headerBorder, 0);
        mainPanel.Children.Add(headerBorder);

        // 2. ORTA DERS TABLOSU
        var timetableGrid = new Grid();
        timetableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        for (int d = 0; d < nDays; d++)
        {
            timetableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        timetableGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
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

            for (int d = 0; d < nDays; d++)
            {
                var cell = data.Solution.FirstOrDefault(c => c.ClassName == cls.Name && c.Day == d && c.Hour == h);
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
                        Text = cell.TeacherName,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 10,
                        Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    cellBorder.Child = p;
                }
                else
                {
                    cellBorder.Background = new SolidColorBrush(Colors.White);
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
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
                Background = new SolidColorBrush(Color.FromRgb(245, 243, 255)),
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
                var cSession = data.Courses.FirstOrDefault(c => c.ClassOrGroupName.Contains(cls.Name) && c.Day == d && c.CourseHourIndex == ch);
                var cBorder = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(1)
                };

                if (cSession != null)
                {
                    cBorder.Background = new SolidColorBrush(Color.FromRgb(124, 58, 237));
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
                        Text = cSession.TeacherName,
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

        var txtMsg = new TextBlock
        {
            Text = "🎓 Öğrencilerimize ve velilerimize başarılı bir eğitim-öğretim dönemi dileriz.",
            FontWeight = FontWeights.SemiBold,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(txtMsg, 0);
        footerGrid.Children.Add(txtMsg);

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
        return safe.Replace(' ', '_').Replace('/', '-');
    }
}
