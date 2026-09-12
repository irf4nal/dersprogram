using System;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

public static class MasterScheduleExcelExportService
{
    public static void ExportMasterSchedule(TimetableData data, string filePath, bool? useShortNames = null)
    {
        using var wb = new XLWorkbook();
        string[] dayNames = TimeSlot.DayNames;
        bool hasCourses = data.CourseSettings?.Enabled == true && data.CourseSettings.HoursPerDay > 0;
        int courseHours = hasCourses ? (data.CourseSettings?.HoursPerDay ?? 0) : 0;
        int displayedDays = data.Constraints.DaysPerWeek;
        bool shortNames = useShortNames ?? data.UseShortSubjectNamesInReports;

        // Kurslarda hafta sonu varsa gün sayısını genişlet
        if (data.Courses.Any(c => c.Day >= 5))
        {
            displayedDays = Math.Max(displayedDays, data.Courses.Max(c => c.Day) + 1);
        }

        // =========================================================================
        // 1. SAYFA: SINIFLAR ÇARŞAF TABLOSU (Genel Dağıtım)
        // =========================================================================
        var wsClasses = wb.Worksheets.Add("Sınıflar Çarşafı");
        BuildClassesSheet(wsClasses, data, dayNames, displayedDays, courseHours, hasCourses, shortNames);

        // =========================================================================
        // 2. SAYFA: ÖĞRETMENLER ÇARŞAF TABLOSU (Öğretmenler Odası Panosu İçin)
        // =========================================================================
        var wsTeachers = wb.Worksheets.Add("Öğretmenler Çarşafı");
        BuildTeachersSheet(wsTeachers, data, dayNames, displayedDays, courseHours, hasCourses, shortNames);

        wb.SaveAs(filePath);
    }

    private static void BuildClassesSheet(IXLWorksheet ws, TimetableData data, string[] dayNames, int displayedDays, int courseHours, bool hasCourses, bool shortNames = false)
    {
        // Üst Başlık Bilgisi
        ws.Cell(1, 1).Value = $"{data.SchoolName.ToUpper()} — SINIF BAZLI GENEL DERS ÇİZELGESİ (ÇARŞAF LİSTE)";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#1E3A8A");

        ws.Cell(2, 1).Value = $"{data.AcademicYear} Eğitim-Öğretim Yılı | DagitPro ile Hazırlanmıştır | Tarih: {DateTime.Now:dd.MM.yyyy HH:mm}";
        ws.Cell(2, 1).Style.Font.Italic = true;
        ws.Cell(2, 1).Style.Font.FontSize = 10;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");

        int headerRow = 4;
        ws.Cell(headerRow, 1).Value = "GÜN";
        ws.Cell(headerRow, 2).Value = "SAAT";
        ws.Cell(headerRow, 1).Style.Font.Bold = true;
        ws.Cell(headerRow, 2).Style.Font.Bold = true;

        int col = 3;
        foreach (var c in data.Classes)
        {
            ws.Cell(headerRow, col).Value = $"{c.Name} Sınıfı";
            ws.Cell(headerRow, col).Style.Font.Bold = true;
            ws.Cell(headerRow, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            col++;
        }

        // Başlık Biçimi
        var headerRange = ws.Range(headerRow, 1, headerRow, col - 1);
        headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A8A");
        headerRange.Style.Font.FontColor = XLColor.White;
        headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(headerRow).Height = 26;

        int currentRow = headerRow + 1;

        for (int d = 0; d < displayedDays; d++)
        {
            string dName = d < dayNames.Length ? dayNames[d] : $"Gün {d + 1}";
            int dayStartRow = currentRow;

            // Normal Saatler
            for (int h = 0; h < data.Constraints.HoursPerDay; h++)
            {
                ws.Cell(currentRow, 1).Value = dName;
                string hTime = data.GetHourTime(h);
                ws.Cell(currentRow, 2).Value = !string.IsNullOrEmpty(hTime) ? $"{h + 1}. Ders\n({hTime})" : $"{h + 1}. Ders";
                ws.Cell(currentRow, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(currentRow, 2).Style.Alignment.WrapText = true;
                ws.Cell(currentRow, 2).Style.Font.Bold = true;
                ws.Cell(currentRow, 2).Style.Font.FontSize = 9;
                ws.Row(currentRow).Height = 32;

                col = 3;
                foreach (var c in data.Classes)
                {
                    var cell = data.Solution.FirstOrDefault(cl => cl.ClassName == c.Name && cl.Day == d && cl.Hour == h);
                    var excelCell = ws.Cell(currentRow, col);

                    if (cell != null)
                    {
                        string subjName = data.FormatSubjectName(cell, shortNames);
                        excelCell.Value = $"{subjName}\n({cell.TeacherName})";
                        excelCell.Style.Alignment.WrapText = true;
                        excelCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        excelCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                        excelCell.Style.Font.FontSize = 9;

                        // Konu rengi uygula (açık pastel dolgu)
                        string? hex = cell.SubjectColor;
                        if (!string.IsNullOrEmpty(hex))
                        {
                            try
                            {
                                excelCell.Style.Fill.BackgroundColor = GetSoftColor(hex);
                            }
                            catch { }
                        }
                    }
                    else
                    {
                        excelCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
                    }

                    excelCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    excelCell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
                    col++;
                }
                currentRow++;
            }

            // Kurs Saatleri (Varsa)
            if (hasCourses)
            {
                for (int ch = 0; ch < courseHours; ch++)
                {
                    ws.Cell(currentRow, 1).Value = dName;
                    ws.Cell(currentRow, 2).Value = $"Kurs {ch + 1}.D";
                    ws.Cell(currentRow, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Cell(currentRow, 2).Style.Font.Bold = true;
                    ws.Cell(currentRow, 2).Style.Font.FontColor = XLColor.FromHtml("#7C3AED");
                    ws.Row(currentRow).Height = 30;

                    col = 3;
                    foreach (var c in data.Classes)
                    {
                        var session = data.Courses.FirstOrDefault(s =>
                            s.Day == d &&
                            s.CourseHourIndex == ch &&
                            (string.Equals(s.ClassOrGroupName, c.Name, StringComparison.OrdinalIgnoreCase) ||
                             s.ClassOrGroupName.Contains(c.Name)));

                        var excelCell = ws.Cell(currentRow, col);

                        if (session != null)
                        {
                            string courseSubj = data.FormatSubjectName(session, shortNames);
                            excelCell.Value = $"[KUR] {courseSubj}\n({session.TeacherName})";
                            excelCell.Style.Alignment.WrapText = true;
                            excelCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            excelCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                            excelCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3E8FF");
                            excelCell.Style.Font.FontSize = 9;
                        }

                        excelCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                        excelCell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
                        col++;
                    }
                    currentRow++;
                }
            }

            // Gün sütununu o günün tüm satırları boyunca birleştir
            int dayEndRow = currentRow - 1;
            if (dayEndRow >= dayStartRow)
            {
                var dayRange = ws.Range(dayStartRow, 1, dayEndRow, 1);
                dayRange.Merge();
                dayRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                dayRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                dayRange.Style.Font.Bold = true;
                dayRange.Style.Font.FontSize = 11;
                dayRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                dayRange.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
                dayRange.Style.Border.OutsideBorderColor = XLColor.FromHtml("#94A3B8");
            }
        }

        ws.Columns(1, 2).Width = 14;
        ws.Columns(3, col - 1).Width = 19;
        ws.SheetView.FreezeRows(headerRow);
    }

    private static void BuildTeachersSheet(IXLWorksheet ws, TimetableData data, string[] dayNames, int displayedDays, int courseHours, bool hasCourses, bool shortNames = false)
    {
        // Üst Başlık Bilgisi
        ws.Cell(1, 1).Value = $"{data.SchoolName.ToUpper()} — ÖĞRETMEN BAZLI GENEL DERS ÇİZELGESİ (ÖĞRETMENLER ODASI ÇARŞAFI)";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");

        ws.Cell(2, 1).Value = $"{data.AcademicYear} Eğitim-Öğretim Yılı | DagitPro ile Hazırlanmıştır | Tarih: {DateTime.Now:dd.MM.yyyy HH:mm}";
        ws.Cell(2, 1).Style.Font.Italic = true;
        ws.Cell(2, 1).Style.Font.FontSize = 10;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");

        int headerRow = 4;
        ws.Cell(headerRow, 1).Value = "GÜN";
        ws.Cell(headerRow, 2).Value = "SAAT";
        ws.Cell(headerRow, 1).Style.Font.Bold = true;
        ws.Cell(headerRow, 2).Style.Font.Bold = true;

        int col = 3;
        foreach (var t in data.Teachers)
        {
            ws.Cell(headerRow, col).Value = $"{t.Name}\n({t.Branch})";
            ws.Cell(headerRow, col).Style.Font.Bold = true;
            ws.Cell(headerRow, col).Style.Alignment.WrapText = true;
            ws.Cell(headerRow, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            col++;
        }

        // Başlık Biçimi
        var headerRange = ws.Range(headerRow, 1, headerRow, col - 1);
        headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#0F766E");
        headerRange.Style.Font.FontColor = XLColor.White;
        headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(headerRow).Height = 30;

        int currentRow = headerRow + 1;

        for (int d = 0; d < displayedDays; d++)
        {
            string dName = d < dayNames.Length ? dayNames[d] : $"Gün {d + 1}";
            int dayStartRow = currentRow;

            // Normal Saatler
            for (int h = 0; h < data.Constraints.HoursPerDay; h++)
            {
                ws.Cell(currentRow, 1).Value = dName;
                string hTime = data.GetHourTime(h);
                ws.Cell(currentRow, 2).Value = !string.IsNullOrEmpty(hTime) ? $"{h + 1}. Ders\n({hTime})" : $"{h + 1}. Ders";
                ws.Cell(currentRow, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(currentRow, 2).Style.Alignment.WrapText = true;
                ws.Cell(currentRow, 2).Style.Font.Bold = true;
                ws.Cell(currentRow, 2).Style.Font.FontSize = 9;
                ws.Row(currentRow).Height = 32;

                col = 3;
                foreach (var t in data.Teachers)
                {
                    var cell = data.Solution.FirstOrDefault(cl => (cl.TeacherId == t.Id || cl.TeacherName == t.Name) && cl.Day == d && cl.Hour == h);
                    var excelCell = ws.Cell(currentRow, col);

                    if (cell != null)
                    {
                        string subjName = data.FormatSubjectName(cell, shortNames);
                        excelCell.Value = $"{cell.ClassName}\n{subjName}";
                        excelCell.Style.Alignment.WrapText = true;
                        excelCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        excelCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                        excelCell.Style.Font.FontSize = 9;

                        string? hex = cell.SubjectColor ?? t.ColorHex;
                        if (!string.IsNullOrEmpty(hex))
                        {
                            try
                            {
                                excelCell.Style.Fill.BackgroundColor = GetSoftColor(hex);
                            }
                            catch { }
                        }
                    }
                    else
                    {
                        // Boş gün kontrolü
                        if (t.PreferredFreeDay == d)
                        {
                            excelCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                        }
                        else
                        {
                            excelCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFFFF");
                        }
                    }

                    excelCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    excelCell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
                    col++;
                }
                currentRow++;
            }

            // Kurs Saatleri (Varsa)
            if (hasCourses)
            {
                for (int ch = 0; ch < courseHours; ch++)
                {
                    ws.Cell(currentRow, 1).Value = dName;
                    ws.Cell(currentRow, 2).Value = $"Kurs {ch + 1}.D";
                    ws.Cell(currentRow, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Cell(currentRow, 2).Style.Font.Bold = true;
                    ws.Cell(currentRow, 2).Style.Font.FontColor = XLColor.FromHtml("#7C3AED");
                    ws.Row(currentRow).Height = 30;

                    col = 3;
                    foreach (var t in data.Teachers)
                    {
                        var session = data.Courses.FirstOrDefault(s =>
                            s.Day == d &&
                            s.CourseHourIndex == ch &&
                            (s.TeacherId == t.Id || s.TeacherName == t.Name));

                        var excelCell = ws.Cell(currentRow, col);

                        if (session != null)
                        {
                            string courseSubj = data.FormatSubjectName(session, shortNames);
                            excelCell.Value = $"[KUR] {session.ClassOrGroupName}\n{courseSubj}";
                            excelCell.Style.Alignment.WrapText = true;
                            excelCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            excelCell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                            excelCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3E8FF");
                            excelCell.Style.Font.FontSize = 9;
                        }

                        excelCell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                        excelCell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
                        col++;
                    }
                    currentRow++;
                }
            }

            // Gün sütununu birleştir
            int dayEndRow = currentRow - 1;
            if (dayEndRow >= dayStartRow)
            {
                var dayRange = ws.Range(dayStartRow, 1, dayEndRow, 1);
                dayRange.Merge();
                dayRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                dayRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                dayRange.Style.Font.Bold = true;
                dayRange.Style.Font.FontSize = 11;
                dayRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                dayRange.Style.Border.OutsideBorder = XLBorderStyleValues.Medium;
                dayRange.Style.Border.OutsideBorderColor = XLColor.FromHtml("#94A3B8");
            }
        }

        ws.Columns(1, 2).Width = 14;
        ws.Columns(3, col - 1).Width = 18;
        ws.SheetView.FreezeRows(headerRow);
    }

    private static XLColor GetSoftColor(string hex)
    {
        try
        {
            var baseColor = System.Drawing.ColorTranslator.FromHtml(hex);
            // %25 orijinal renk + %75 beyaz (Okunabilirliği ve pastel şıklığı korumak için)
            int r = (int)(baseColor.R * 0.25 + 255 * 0.75);
            int g = (int)(baseColor.G * 0.25 + 255 * 0.75);
            int b = (int)(baseColor.B * 0.25 + 255 * 0.75);
            return XLColor.FromArgb(r, g, b);
        }
        catch
        {
            return XLColor.FromHtml("#EFF6FF");
        }
    }
}
