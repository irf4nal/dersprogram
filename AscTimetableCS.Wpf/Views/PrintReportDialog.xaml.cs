using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using AscTimetableCS.Core.Models;
using ClosedXML.Excel;

namespace AscTimetableCS.Wpf.Views;

public partial class PrintReportDialog : Window
{
    private readonly TimetableData _data;
    private string _currentGeneratedHtml = string.Empty;

    public PrintReportDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        Loaded += PrintReportDialog_Loaded;
    }

    private void PrintReportDialog_Loaded(object sender, RoutedEventArgs e)
    {
        if (_data.UseShortSubjectNamesInReports)
        {
            RbSubjectShortName.IsChecked = true;
        }
        else
        {
            RbSubjectFullName.IsChecked = true;
        }
        UpdateEntityFilterOptions();
        GenerateAndDisplayReport();
    }

    private void SubjectNameFormat_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _data.UseShortSubjectNamesInReports = (RbSubjectShortName.IsChecked == true);
        GenerateAndDisplayReport();
    }

    private void ReportType_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateEntityFilterOptions();
        GenerateAndDisplayReport();
    }

    private void UpdateEntityFilterOptions()
    {
        if (CmbEntityFilter == null || TxtFilterLabel == null) return;

        CmbEntityFilter.Items.Clear();

        if (RbTeachers.IsChecked == true)
        {
            TxtFilterLabel.Text = "Öğretmen Seçin:";
            CmbEntityFilter.Items.Add("Tüm Öğretmenler (Toplu A4)");
            foreach (var t in _data.Teachers) CmbEntityFilter.Items.Add(t.Name);
            CmbEntityFilter.SelectedIndex = 0;
            CmbEntityFilter.Visibility = Visibility.Visible;
            TxtFilterLabel.Visibility = Visibility.Visible;
        }
        else if (RbClasses.IsChecked == true)
        {
            TxtFilterLabel.Text = "Sınıf Seçin:";
            CmbEntityFilter.Items.Add("Tüm Sınıflar (Toplu A4)");
            foreach (var c in _data.Classes) CmbEntityFilter.Items.Add(c.Name);
            CmbEntityFilter.SelectedIndex = 0;
            CmbEntityFilter.Visibility = Visibility.Visible;
            TxtFilterLabel.Visibility = Visibility.Visible;
        }
        else
        {
            CmbEntityFilter.Visibility = Visibility.Collapsed;
            TxtFilterLabel.Visibility = Visibility.Collapsed;
        }
    }

    private void CmbEntityFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        GenerateAndDisplayReport();
    }

    private void GenerateAndDisplayReport()
    {
        if (RbTeachers.IsChecked == true)
        {
            string selected = CmbEntityFilter.SelectedItem?.ToString() ?? "Tüm Öğretmenler (Toplu A4)";
            _currentGeneratedHtml = GenerateTeachersHtml(selected);
            TxtFooterStats.Text = $"Öğretmen El Programları: {_data.Teachers.Count} öğretmen, toplam {_data.Solution.Count} saatlik dağıtım, {_data.Courses.Count} kurs seansı.";
        }
        else if (RbClasses.IsChecked == true)
        {
            string selected = CmbEntityFilter.SelectedItem?.ToString() ?? "Tüm Sınıflar (Toplu A4)";
            _currentGeneratedHtml = GenerateClassesHtml(selected);
            TxtFooterStats.Text = $"Sınıf Ders Programları: {_data.Classes.Count} sınıf, haftalık müfredat ve DYK kursları.";
        }
        else if (RbEOkul.IsChecked == true)
        {
            _currentGeneratedHtml = GenerateEOkulHtml();
            TxtFooterStats.Text = $"e-Okul Haftalık Ders Çizelgesi: {_data.Classes.Count} sınıf için MEB e-Okul formatında döküm.";
        }
        else
        {
            _currentGeneratedHtml = GenerateMasterTableHtml();
            TxtFooterStats.Text = $"Genel İdare Çarşaf Çizelgesi: Tüm sınıflar, öğretmenler ve kurslar tek sayfada.";
        }

        try
        {
            WebPreview.NavigateToString(_currentGeneratedHtml);
        }
        catch { }
    }

    private string GetHtmlStyleHeader()
    {
        return @"
<!DOCTYPE html>
<html lang='tr'>
<head>
<meta charset='utf-8'/>
<title>DagitPro - Ders Programı Çıktısı</title>
<style>
    body { font-family: 'Segoe UI', Tahoma, Geneva, Verdana, sans-serif; margin: 20px; background-color: #ffffff; color: #1e293b; }
    .page { page-break-after: always; padding: 20px; border: 1px solid #e2e8f0; margin-bottom: 25px; border-radius: 8px; }
    .header { text-align: center; border-bottom: 2px solid #2563eb; padding-bottom: 12px; margin-bottom: 16px; }
    .header h2 { margin: 0; color: #1e3a8a; font-size: 18px; text-transform: uppercase; }
    .header h3 { margin: 4px 0 0 0; color: #2563eb; font-size: 16px; }
    .header p { margin: 4px 0 0 0; font-size: 12px; color: #64748b; }
    table { width: 100%; border-collapse: collapse; margin-top: 10px; font-size: 12px; }
    th { background-color: #f1f5f9; color: #1e293b; font-weight: bold; border: 1px solid #cbd5e1; padding: 8px 4px; text-align: center; }
    td { border: 1px solid #cbd5e1; padding: 6px 4px; text-align: center; height: 40px; vertical-align: middle; }
    .hour-col { width: 85px; font-weight: bold; background-color: #f8fafc; }
    .cell-content { font-weight: bold; color: #1e293b; }
    .cell-sub { font-size: 10px; color: #475569; display: block; margin-top: 2px; }
    .signatures { margin-top: 30px; display: flex; justify-content: space-between; padding: 0 40px; }
    .sig-block { text-align: center; font-size: 12px; font-weight: bold; }
    .sig-title { font-size: 11px; color: #64748b; margin-top: 35px; font-weight: normal; }
    @media print {
        body { margin: 0; padding: 0; }
        .page { border: none; margin: 0; padding: 10mm; page-break-after: always; }
        .no-print { display: none; }
    }
</style>
</head>
<body>";
    }

    private int GetDisplayedDaysCount()
    {
        int days = _data.Constraints.DaysPerWeek;
        if (_data.CourseSettings?.Enabled == true)
        {
            if (_data.CourseSettings.ActiveDays?.Contains(6) == true || _data.Courses.Any(c => c.Day == 6))
                days = Math.Max(days, 7);
            else if (_data.CourseSettings.ActiveDays?.Contains(5) == true || _data.Courses.Any(c => c.Day == 5))
                days = Math.Max(days, 6);
        }
        return days;
    }

    private string GenerateTeachersHtml(string filter)
    {
        var sb = new StringBuilder();
        sb.Append(GetHtmlStyleHeader());

        var teachers = _data.Teachers.AsEnumerable();
        if (filter != "Tüm Öğretmenler (Toplu A4)")
        {
            teachers = teachers.Where(t => t.Name == filter);
        }

        bool hasCourses = _data.CourseSettings?.Enabled == true && _data.CourseSettings.HoursPerDay > 0;
        int courseHours = hasCourses ? (_data.CourseSettings?.HoursPerDay ?? 0) : 0;
        int displayedDays = GetDisplayedDaysCount();

        foreach (var t in teachers)
        {
            int totalHours = _data.Solution.Count(c => c.TeacherName == t.Name);
            int courseCount = _data.Courses.Count(c => c.TeacherName == t.Name);

            sb.Append("<div class='page'>");
            sb.Append("<div class='header'>");
            sb.Append($"<h2>{_data.SchoolName}</h2>");
            sb.Append($"<h3>{t.Name.ToUpperInvariant()} — HAFTALIK DERS PROGRAMI ({t.Branch})</h3>");
            string courseInfo = courseCount > 0 ? $" | Kurs Yükü: <strong>{courseCount} Saat DYK</strong>" : "";
            sb.Append($"<p>{_data.AcademicYear} Eğitim-Öğretim Yılı | Haftalık Normal Ders: <strong>{totalHours} Saat</strong>{courseInfo} | Boş Gün: <strong>{t.PreferredFreeDayName}</strong></p>");
            sb.Append("</div>");

            sb.Append("<table>");
            sb.Append("<thead><tr><th class='hour-col'>Saat</th>");
            for (int d = 0; d < displayedDays; d++)
            {
                string dName = d < TimeSlot.DayNames.Length ? TimeSlot.DayNames[d] : $"Gün {d + 1}";
                sb.Append($"<th>{dName}</th>");
            }
            sb.Append("</tr></thead>");
            sb.Append("<tbody>");

            // 1. Normal Ders Saatleri
            for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
            {
                sb.Append("<tr>");
                sb.Append($"<td class='hour-col'>{h + 1}. Ders<br/><span style='font-size:9px;color:#64748b;'>{GetHourTime(h)}</span></td>");

                for (int d = 0; d < displayedDays; d++)
                {
                    if (d >= _data.Constraints.DaysPerWeek)
                    {
                        sb.Append("<td style='background-color:#f8fafc;color:#cbd5e1;font-size:10px;'>—</td>");
                        continue;
                    }

                    var cell = _data.Solution.FirstOrDefault(c => c.TeacherName == t.Name && c.Day == d && c.Hour == h);
                    if (cell != null)
                    {
                        sb.Append($"<td style='background-color:{GetLightColor(cell.SubjectColor)};'>");
                        sb.Append($"<div class='cell-content'>{_data.FormatSubjectName(cell)}</div>");
                        sb.Append($"<span class='cell-sub'>🏫 {cell.ClassName}{(string.IsNullOrEmpty(cell.ClassroomName) ? "" : " • " + cell.ClassroomName)}</span>");
                        sb.Append("</td>");
                    }
                    else
                    {
                        bool isUnavailable = t.UnavailableSlots.Any(s => s.Day == d && s.Hour == h) || (t.PreferredFreeDay == d);
                        if (isUnavailable)
                        {
                            sb.Append("<td style='background-color:#f1f5f9;color:#94a3b8;font-size:10px;'>—</td>");
                        }
                        else
                        {
                            sb.Append("<td></td>");
                        }
                    }
                }
                sb.Append("</tr>");
            }

            // 2. Varsa Kurs Saatleri (Ders Bitimi DYK)
            if (hasCourses)
            {
                for (int ch = 0; ch < courseHours; ch++)
                {
                    sb.Append("<tr style='background-color:#faf5ff;'>");
                    sb.Append($"<td class='hour-col' style='color:#7c3aed;background-color:#f5f3ff;'>Kurs {ch + 1}.D<br/><span style='font-size:9px;color:#a855f7;'>DYK</span></td>");

                    for (int d = 0; d < displayedDays; d++)
                    {
                        var session = _data.Courses.FirstOrDefault(c => c.TeacherName == t.Name && c.Day == d && c.CourseHourIndex == ch);
                        if (session != null)
                        {
                            sb.Append("<td style='background-color:#f3e8ff;border-color:#d8b4fe;'>");
                            sb.Append($"<div class='cell-content' style='color:#6b21a8;'>🎯 {_data.FormatSubjectName(session)}</div>");
                            sb.Append($"<span class='cell-sub' style='color:#7e22ce;'>👥 {session.ClassOrGroupName}{(string.IsNullOrEmpty(session.ClassroomName) ? "" : " • " + session.ClassroomName)}</span>");
                            sb.Append("</td>");
                        }
                        else
                        {
                            sb.Append("<td style='background-color:#faf5ff;'></td>");
                        }
                    }
                    sb.Append("</tr>");
                }
            }

            sb.Append("</tbody></table>");

            // İmza Bloğu
            string vpName = string.IsNullOrWhiteSpace(_data.SchoolInfo?.VicePrincipalName) ? "Müdür Yardımcısı" : $"{_data.SchoolInfo.VicePrincipalName}<br/>Müdür Yardımcısı";
            string pName = string.IsNullOrWhiteSpace(_data.SchoolInfo?.PrincipalName) ? "Okul Müdürü" : $"{_data.SchoolInfo.PrincipalName}<br/>Okul Müdürü";
            sb.Append("<div class='signatures'>");
            sb.Append($"<div class='sig-block'>{vpName}<div class='sig-title'>İmza / Mühür</div></div>");
            sb.Append($"<div class='sig-block'>UYGUNDUR<br/>{pName}<div class='sig-title'>İmza / Mühür</div></div>");
            sb.Append("</div>");

            sb.Append("</div>");
        }

        sb.Append("</body></html>");
        return sb.ToString();
    }

    private string GenerateClassesHtml(string filter)
    {
        var sb = new StringBuilder();
        sb.Append(GetHtmlStyleHeader());

        var classes = _data.Classes.AsEnumerable();
        if (filter != "Tüm Sınıflar (Toplu A4)")
        {
            classes = classes.Where(c => c.Name == filter);
        }

        bool hasCourses = _data.CourseSettings?.Enabled == true && _data.CourseSettings.HoursPerDay > 0;
        int courseHours = hasCourses ? (_data.CourseSettings?.HoursPerDay ?? 0) : 0;
        int displayedDays = GetDisplayedDaysCount();

        foreach (var c in classes)
        {
            int totalHours = _data.Solution.Count(cell => cell.ClassName == c.Name);

            sb.Append("<div class='page'>");
            sb.Append("<div class='header'>");
            sb.Append($"<h2>{_data.SchoolName}</h2>");
            sb.Append($"<h3>{c.Name} SINIFI HAFTALIK DERS ÇİZELGESİ</h3>");
            sb.Append($"<p>{_data.AcademicYear} Eğitim-Öğretim Yılı | Haftalık: <strong>{totalHours} Saat / Hafta</strong></p>");
            sb.Append("</div>");

            sb.Append("<table>");
            sb.Append("<thead><tr><th class='hour-col'>Saat</th>");
            for (int d = 0; d < displayedDays; d++)
            {
                string dName = d < TimeSlot.DayNames.Length ? TimeSlot.DayNames[d] : $"Gün {d + 1}";
                sb.Append($"<th>{dName}</th>");
            }
            sb.Append("</tr></thead>");
            sb.Append("<tbody>");

            // 1. Normal Ders Saatleri
            for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
            {
                sb.Append("<tr>");
                sb.Append($"<td class='hour-col'>{h + 1}. Ders<br/><span style='font-size:9px;color:#64748b;'>{GetHourTime(h)}</span></td>");

                for (int d = 0; d < displayedDays; d++)
                {
                    if (d >= _data.Constraints.DaysPerWeek)
                    {
                        sb.Append("<td style='background-color:#f8fafc;color:#cbd5e1;font-size:10px;'>—</td>");
                        continue;
                    }

                    var cell = _data.Solution.FirstOrDefault(cell => cell.ClassName == c.Name && cell.Day == d && cell.Hour == h);
                    if (cell != null)
                    {
                        sb.Append($"<td style='background-color:{GetLightColor(cell.SubjectColor)};'>");
                        sb.Append($"<div class='cell-content'>{_data.FormatSubjectName(cell)}</div>");
                        sb.Append($"<span class='cell-sub'>👨‍🏫 {cell.TeacherName}{(string.IsNullOrEmpty(cell.ClassroomName) ? "" : " • " + cell.ClassroomName)}</span>");
                        sb.Append("</td>");
                    }
                    else
                    {
                        if (c.MaxHoursPerDay > 0 && h >= c.MaxHoursPerDay)
                        {
                            sb.Append("<td style='background-color:#f8fafc;color:#cbd5e1;font-size:10px;'>—</td>");
                        }
                        else
                        {
                            sb.Append("<td></td>");
                        }
                    }
                }
                sb.Append("</tr>");
            }

            // 2. Varsa Kurs Saatleri (Ders Bitimi DYK)
            if (hasCourses)
            {
                for (int ch = 0; ch < courseHours; ch++)
                {
                    sb.Append("<tr style='background-color:#faf5ff;'>");
                    sb.Append($"<td class='hour-col' style='color:#7c3aed;background-color:#f5f3ff;'>Kurs {ch + 1}.D<br/><span style='font-size:9px;color:#a855f7;'>DYK</span></td>");

                    for (int d = 0; d < displayedDays; d++)
                    {
                        var session = _data.Courses.FirstOrDefault(s => 
                            s.Day == d && 
                            s.CourseHourIndex == ch && 
                            (string.Equals(s.ClassOrGroupName, c.Name, StringComparison.OrdinalIgnoreCase) || 
                             s.ClassOrGroupName.Contains(c.Name)));

                        if (session != null)
                        {
                            sb.Append("<td style='background-color:#f3e8ff;border-color:#d8b4fe;'>");
                            sb.Append($"<div class='cell-content' style='color:#6b21a8;'>🎯 {_data.FormatSubjectName(session)}</div>");
                            sb.Append($"<span class='cell-sub' style='color:#7e22ce;'>👨‍🏫 {session.TeacherName}{(string.IsNullOrEmpty(session.ClassroomName) ? "" : " • " + session.ClassroomName)}</span>");
                            sb.Append("</td>");
                        }
                        else
                        {
                            sb.Append("<td style='background-color:#faf5ff;'></td>");
                        }
                    }
                    sb.Append("</tr>");
                }
            }

            sb.Append("</tbody></table>");

            sb.Append("<div class='signatures'>");
            string pName = string.IsNullOrWhiteSpace(_data.SchoolInfo?.PrincipalName) ? "Okul Müdürü" : $"{_data.SchoolInfo.PrincipalName}<br/>Okul Müdürü";
            sb.Append("<div class='sig-block'>Sınıf Rehber Öğretmeni<div class='sig-title'>İmza</div></div>");
            sb.Append($"<div class='sig-block'>UYGUNDUR<br/>{pName}<div class='sig-title'>İmza / Mühür</div></div>");
            sb.Append("</div>");

            sb.Append("</div>");
        }

        sb.Append("</body></html>");
        return sb.ToString();
    }

    private string GenerateMasterTableHtml()
    {
        var sb = new StringBuilder();
        sb.Append(GetHtmlStyleHeader());

        bool hasCourses = _data.CourseSettings?.Enabled == true && _data.CourseSettings.HoursPerDay > 0;
        int courseHours = hasCourses ? (_data.CourseSettings?.HoursPerDay ?? 0) : 0;
        int totalDailyHours = _data.Constraints.HoursPerDay + courseHours;
        int displayedDays = GetDisplayedDaysCount();

        sb.Append("<div class='page' style='border:none;'>");
        sb.Append("<div class='header'>");
        sb.Append($"<h2>{_data.SchoolName}</h2>");
        sb.Append("<h3>GENEL İDARE ÇARŞAF DERS ÇİZELGESİ (TÜM SINIFLAR)</h3>");
        sb.Append($"<p>{_data.AcademicYear} Eğitim-Öğretim Yılı | Toplam {_data.Classes.Count} Sınıf, {_data.Teachers.Count} Öğretmen, {_data.Courses.Count} Kurs Seansı</p>");
        sb.Append("</div>");

        sb.Append("<table style='font-size:10px;'>");
        sb.Append("<thead><tr><th style='width:60px;'>Gün</th><th style='width:55px;'>Saat</th>");

        foreach (var c in _data.Classes)
        {
            sb.Append($"<th>{c.Name}</th>");
        }
        sb.Append("</tr></thead><tbody>");

        for (int d = 0; d < displayedDays; d++)
        {
            string dName = d < TimeSlot.DayNames.Length ? TimeSlot.DayNames[d] : $"Gün {d + 1}";

            // 1. Normal Ders Saatleri
            for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
            {
                sb.Append("<tr>");
                if (h == 0)
                {
                    sb.Append($"<td rowspan='{totalDailyHours}' style='font-weight:bold;background:#e2e8f0;vertical-align:middle;'>{dName}</td>");
                }
                sb.Append($"<td class='hour-col' style='font-size:9px;'>{h + 1}. Saat</td>");

                foreach (var c in _data.Classes)
                {
                    if (d >= _data.Constraints.DaysPerWeek)
                    {
                        sb.Append("<td style='background-color:#f8fafc;color:#cbd5e1;font-size:9px;'>—</td>");
                        continue;
                    }

                    var cell = _data.Solution.FirstOrDefault(cell => cell.ClassName == c.Name && cell.Day == d && cell.Hour == h);
                    if (cell != null)
                    {
                        sb.Append($"<td style='background-color:{GetLightColor(cell.SubjectColor)};padding:2px;'>");
                        sb.Append($"<strong>{_data.FormatSubjectName(cell)}</strong><br/>");
                        sb.Append($"<span style='font-size:9px;color:#334155;'>{cell.TeacherName}</span>");
                        sb.Append("</td>");
                    }
                    else
                    {
                        if (c.MaxHoursPerDay > 0 && h >= c.MaxHoursPerDay)
                        {
                            sb.Append("<td style='background-color:#f8fafc;color:#cbd5e1;font-size:9px;'>—</td>");
                        }
                        else
                        {
                            sb.Append("<td></td>");
                        }
                    }
                }
                sb.Append("</tr>");
            }

            // 2. Varsa Kurs Saatleri
            if (hasCourses)
            {
                for (int ch = 0; ch < courseHours; ch++)
                {
                    sb.Append("<tr style='background-color:#faf5ff;'>");
                    sb.Append($"<td class='hour-col' style='font-size:9px;color:#7c3aed;background-color:#f5f3ff;'>Kurs {ch + 1}.D</td>");

                    foreach (var c in _data.Classes)
                    {
                        var session = _data.Courses.FirstOrDefault(s => 
                            s.Day == d && 
                            s.CourseHourIndex == ch && 
                            (string.Equals(s.ClassOrGroupName, c.Name, StringComparison.OrdinalIgnoreCase) || 
                             s.ClassOrGroupName.Contains(c.Name)));

                        if (session != null)
                        {
                            sb.Append("<td style='background-color:#f3e8ff;padding:2px;border-color:#d8b4fe;'>");
                            sb.Append($"<strong style='color:#6b21a8;'>🎯 {_data.FormatSubjectName(session)}</strong><br/>");
                            sb.Append($"<span style='font-size:9px;color:#7e22ce;'>{session.TeacherName}</span>");
                            sb.Append("</td>");
                        }
                        else
                        {
                            sb.Append("<td style='background-color:#faf5ff;'></td>");
                        }
                    }
                    sb.Append("</tr>");
                }
            }
        }

        string vpNameMaster = string.IsNullOrWhiteSpace(_data.SchoolInfo?.VicePrincipalName) ? "Müdür Yardımcısı" : $"{_data.SchoolInfo.VicePrincipalName}<br/>Müdür Yardımcısı";
        string pNameMaster = string.IsNullOrWhiteSpace(_data.SchoolInfo?.PrincipalName) ? "Okul Müdürü" : $"{_data.SchoolInfo.PrincipalName}<br/>Okul Müdürü";
        sb.Append("<div class='signatures' style='margin-top:24px;'>");
        sb.Append($"<div class='sig-block'>{vpNameMaster}<div class='sig-title'>İmza / Mühür</div></div>");
        sb.Append($"<div class='sig-block'>UYGUNDUR<br/>{pNameMaster}<div class='sig-title'>İmza / Mühür</div></div>");
        sb.Append("</div>");

        sb.Append("</tbody></table></div></body></html>");
        return sb.ToString();
    }

    private static string GetLightColor(string hexColor)
    {
        if (string.IsNullOrEmpty(hexColor) || !hexColor.StartsWith('#')) return "#f0f9ff";
        return hexColor + "22";
    }

    private string GetHourTime(int hour)
    {
        return _data.GetHourTime(hour);
    }

    private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"dagitpro_ders_programi_{DateTime.Now:yyyyMMdd_HHmmss}.html");
            File.WriteAllText(tempFile, _currentGeneratedHtml, Encoding.UTF8);

            Process.Start(new ProcessStartInfo
            {
                FileName = tempFile,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"HTML dışa aktarılamadı:\n{ex.Message}", "Hata", this);
        }
    }

    // RENKLİ ÇARŞAF LİSTE EXCEL ÇIKTISI (ClosedXML)
    private void BtnExportMasterScheduleExcel_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Renkli Çarşaf Liste (Genel Dağıtım Tablosu) Excel Olarak Kaydet",
            Filter = "Excel Çalışma Kitabı (*.xlsx)|*.xlsx|Tüm Dosyalar (*.*)|*.*",
            FileName = $"{_data.SchoolName}_Carsaf_Ders_Cizelgesi_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                AscTimetableCS.Core.Services.MasterScheduleExcelExportService.ExportMasterSchedule(_data, sfd.FileName);
                bool open = ModernMessageBox.AskYesNo(
                    $"Renkli Çarşaf Liste Excel dosyası başarıyla oluşturuldu!\n\n" +
                    $"• Dosya: {sfd.FileName}\n" +
                    $"• Sayfa 1: Sınıflar Çarşafı (Renkli Hücreler)\n" +
                    $"• Sayfa 2: Öğretmenler Çarşafı (Öğretmenler Odası Panosu)\n\n" +
                    $"Dosyayı şimdi Microsoft Excel ile açmak ister misiniz?",
                    "Çarşaf Liste Hazır",
                    this);

                if (open)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = sfd.FileName,
                        UseShellExecute = true
                    });
                }
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Excel dosyası kaydedilirken hata oluştu:\n{ex.Message}", "Hata", this);
            }
        }
    }

    // KAPSANMIŞ VE GELİŞMİŞ ÇOK SAYFALI EXCEL (.XLSX) AKTARIMI (ClosedXML)
    private void BtnExportExcel_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel Çalışma Kitabı (*.xlsx)|*.xlsx|Tüm Dosyalar (*.*)|*.*",
            FileName = $"{_data.SchoolName}_Ders_Programi_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                using var wb = new XLWorkbook();
                string[] dayNames = TimeSlot.DayNames;
                bool hasCourses = _data.CourseSettings?.Enabled == true && _data.CourseSettings.HoursPerDay > 0;
                int courseHours = hasCourses ? (_data.CourseSettings?.HoursPerDay ?? 0) : 0;
                int displayedDays = GetDisplayedDaysCount();

                // ==================== 1. SAYFA: GENEL ÇARŞAF ====================
                var wsMaster = wb.Worksheets.Add("Genel Çarşaf");
                wsMaster.Cell(1, 1).Value = $"{_data.SchoolName} - GENEL İDARE ÇARŞAF DERS ÇİZELGESİ";
                wsMaster.Cell(1, 1).Style.Font.Bold = true;
                wsMaster.Cell(1, 1).Style.Font.FontSize = 14;
                wsMaster.Cell(2, 1).Value = $"{_data.AcademicYear} Eğitim-Öğretim Yılı | DagitPro ile Hazırlanmıştır";
                wsMaster.Cell(2, 1).Style.Font.Italic = true;

                int row = 4;
                wsMaster.Cell(row, 1).Value = "Gün";
                wsMaster.Cell(row, 2).Value = "Saat";
                wsMaster.Cell(row, 1).Style.Font.Bold = true;
                wsMaster.Cell(row, 2).Style.Font.Bold = true;

                int col = 3;
                foreach (var c in _data.Classes)
                {
                    wsMaster.Cell(row, col).Value = c.Name;
                    wsMaster.Cell(row, col).Style.Font.Bold = true;
                    wsMaster.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    col++;
                }

                // Başlık Satırını Biçimlendir
                var headerRange = wsMaster.Range(row, 1, row, col - 1);
                headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A8A");
                headerRange.Style.Font.FontColor = XLColor.White;

                row++;

                for (int d = 0; d < displayedDays; d++)
                {
                    string dName = d < dayNames.Length ? dayNames[d] : $"Gün {d + 1}";

                    // Normal ders saatleri
                    for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
                    {
                        wsMaster.Cell(row, 1).Value = dName;
                        wsMaster.Cell(row, 2).Value = $"{h + 1}. Ders";
                        wsMaster.Cell(row, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                        if (d < _data.Constraints.DaysPerWeek)
                        {
                            col = 3;
                            foreach (var c in _data.Classes)
                            {
                                var cell = _data.Solution.FirstOrDefault(cell => cell.ClassName == c.Name && cell.Day == d && cell.Hour == h);
                                if (cell != null)
                                {
                                    wsMaster.Cell(row, col).Value = $"{_data.FormatSubjectName(cell)}\n({cell.TeacherName})";
                                    wsMaster.Cell(row, col).Style.Alignment.WrapText = true;
                                    wsMaster.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                                }
                                col++;
                            }
                        }
                        row++;
                    }

                    // Varsa kurs saatleri
                    if (hasCourses)
                    {
                        for (int ch = 0; ch < courseHours; ch++)
                        {
                            wsMaster.Cell(row, 1).Value = dName;
                            wsMaster.Cell(row, 2).Value = $"Kurs {ch + 1}.D";
                            wsMaster.Cell(row, 2).Style.Font.Bold = true;
                            wsMaster.Cell(row, 2).Style.Font.FontColor = XLColor.FromHtml("#7C3AED");

                            col = 3;
                            foreach (var c in _data.Classes)
                            {
                                var session = _data.Courses.FirstOrDefault(s => 
                                    s.Day == d && 
                                    s.CourseHourIndex == ch && 
                                    (string.Equals(s.ClassOrGroupName, c.Name, StringComparison.OrdinalIgnoreCase) || 
                                     s.ClassOrGroupName.Contains(c.Name)));

                                if (session != null)
                                {
                                    wsMaster.Cell(row, col).Value = $"[KUR] {_data.FormatSubjectName(session)}\n({session.TeacherName})";
                                    wsMaster.Cell(row, col).Style.Alignment.WrapText = true;
                                    wsMaster.Cell(row, col).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                                    wsMaster.Cell(row, col).Style.Fill.BackgroundColor = XLColor.FromHtml("#F3E8FF");
                                }
                                col++;
                            }
                            row++;
                        }
                    }
                }

                wsMaster.Columns().AdjustToContents(10.0, 30.0);

                // ==================== 2. SAYFA: ÖĞRETMEN PROGRAMLARI ====================
                var wsTeachers = wb.Worksheets.Add("Öğretmen Programları");
                int tRow = 1;

                foreach (var t in _data.Teachers)
                {
                    wsTeachers.Cell(tRow, 1).Value = $"{t.Name} ({t.Branch}) - Haftalık Ders Çizelgesi";
                    wsTeachers.Cell(tRow, 1).Style.Font.Bold = true;
                    wsTeachers.Cell(tRow, 1).Style.Font.FontSize = 12;
                    tRow++;

                    wsTeachers.Cell(tRow, 1).Value = "Saat";
                    wsTeachers.Cell(tRow, 1).Style.Font.Bold = true;
                    for (int d = 0; d < displayedDays; d++)
                    {
                        wsTeachers.Cell(tRow, d + 2).Value = d < dayNames.Length ? dayNames[d] : $"Gün {d + 1}";
                        wsTeachers.Cell(tRow, d + 2).Style.Font.Bold = true;
                        wsTeachers.Cell(tRow, d + 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                    var tHeader = wsTeachers.Range(tRow, 1, tRow, displayedDays + 1);
                    tHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#2563EB");
                    tHeader.Style.Font.FontColor = XLColor.White;
                    tRow++;

                    // Normal Saatler
                    for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
                    {
                        wsTeachers.Cell(tRow, 1).Value = $"{h + 1}. Ders";
                        for (int d = 0; d < displayedDays; d++)
                        {
                            if (d < _data.Constraints.DaysPerWeek)
                            {
                                var cell = _data.Solution.FirstOrDefault(c => c.TeacherName == t.Name && c.Day == d && c.Hour == h);
                                if (cell != null)
                                {
                                    wsTeachers.Cell(tRow, d + 2).Value = $"{_data.FormatSubjectName(cell)}\n{cell.ClassName}";
                                    wsTeachers.Cell(tRow, d + 2).Style.Alignment.WrapText = true;
                                    wsTeachers.Cell(tRow, d + 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                                }
                            }
                        }
                        tRow++;
                    }

                    // Kurs Saatleri
                    if (hasCourses)
                    {
                        for (int ch = 0; ch < courseHours; ch++)
                        {
                            wsTeachers.Cell(tRow, 1).Value = $"Kurs {ch + 1}.D";
                            wsTeachers.Cell(tRow, 1).Style.Font.Bold = true;
                            wsTeachers.Cell(tRow, 1).Style.Font.FontColor = XLColor.FromHtml("#7C3AED");

                            for (int d = 0; d < displayedDays; d++)
                            {
                                var session = _data.Courses.FirstOrDefault(c => c.TeacherName == t.Name && c.Day == d && c.CourseHourIndex == ch);
                                if (session != null)
                                {
                                    wsTeachers.Cell(tRow, d + 2).Value = $"[KUR] {_data.FormatSubjectName(session)}\n{session.ClassOrGroupName}";
                                    wsTeachers.Cell(tRow, d + 2).Style.Alignment.WrapText = true;
                                    wsTeachers.Cell(tRow, d + 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                                    wsTeachers.Cell(tRow, d + 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#F3E8FF");
                                }
                            }
                            tRow++;
                        }
                    }

                    tRow += 2; // Öğretmenler arası boşluk
                }
                wsTeachers.Columns().AdjustToContents(10.0, 25.0);

                // ==================== 3. SAYFA: SINIF PROGRAMLARI ====================
                var wsClasses = wb.Worksheets.Add("Sınıf Programları");
                int cRow = 1;

                foreach (var c in _data.Classes)
                {
                    wsClasses.Cell(cRow, 1).Value = $"{c.Name} Sınıfı - Haftalık Ders Programı";
                    wsClasses.Cell(cRow, 1).Style.Font.Bold = true;
                    wsClasses.Cell(cRow, 1).Style.Font.FontSize = 12;
                    cRow++;

                    wsClasses.Cell(cRow, 1).Value = "Saat";
                    wsClasses.Cell(cRow, 1).Style.Font.Bold = true;
                    for (int d = 0; d < displayedDays; d++)
                    {
                        wsClasses.Cell(cRow, d + 2).Value = d < dayNames.Length ? dayNames[d] : $"Gün {d + 1}";
                        wsClasses.Cell(cRow, d + 2).Style.Font.Bold = true;
                        wsClasses.Cell(cRow, d + 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                    var cHeader = wsClasses.Range(cRow, 1, cRow, displayedDays + 1);
                    cHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#059669");
                    cHeader.Style.Font.FontColor = XLColor.White;
                    cRow++;

                    for (int h = 0; h < _data.Constraints.HoursPerDay; h++)
                    {
                        wsClasses.Cell(cRow, 1).Value = $"{h + 1}. Ders";
                        for (int d = 0; d < displayedDays; d++)
                        {
                            if (d < _data.Constraints.DaysPerWeek)
                            {
                                var cell = _data.Solution.FirstOrDefault(cell => cell.ClassName == c.Name && cell.Day == d && cell.Hour == h);
                                if (cell != null)
                                {
                                    wsClasses.Cell(cRow, d + 2).Value = $"{_data.FormatSubjectName(cell)}\n{cell.TeacherName}";
                                    wsClasses.Cell(cRow, d + 2).Style.Alignment.WrapText = true;
                                    wsClasses.Cell(cRow, d + 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                                }
                            }
                        }
                        cRow++;
                    }

                    if (hasCourses)
                    {
                        for (int ch = 0; ch < courseHours; ch++)
                        {
                            wsClasses.Cell(cRow, 1).Value = $"Kurs {ch + 1}.D";
                            wsClasses.Cell(cRow, 1).Style.Font.Bold = true;
                            wsClasses.Cell(cRow, 1).Style.Font.FontColor = XLColor.FromHtml("#7C3AED");

                            for (int d = 0; d < displayedDays; d++)
                            {
                                var session = _data.Courses.FirstOrDefault(s => 
                                    s.Day == d && 
                                    s.CourseHourIndex == ch && 
                                    (string.Equals(s.ClassOrGroupName, c.Name, StringComparison.OrdinalIgnoreCase) || 
                                     s.ClassOrGroupName.Contains(c.Name)));

                                if (session != null)
                                {
                                    wsClasses.Cell(cRow, d + 2).Value = $"[KUR] {_data.FormatSubjectName(session)}\n{session.TeacherName}";
                                    wsClasses.Cell(cRow, d + 2).Style.Alignment.WrapText = true;
                                    wsClasses.Cell(cRow, d + 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                                    wsClasses.Cell(cRow, d + 2).Style.Fill.BackgroundColor = XLColor.FromHtml("#F3E8FF");
                                }
                            }
                            cRow++;
                        }
                    }

                    cRow += 2;
                }
                wsClasses.Columns().AdjustToContents(10.0, 25.0);

                // ==================== 4. SAYFA: KURSLAR (DYK) ====================
                if (_data.Courses.Count > 0)
                {
                    var wsCourses = wb.Worksheets.Add("Kurslar (DYK)");
                    wsCourses.Cell(1, 1).Value = $"{_data.SchoolName} - DESTEKLEME VE YETİŞTİRME KURSLARI (DYK)";
                    wsCourses.Cell(1, 1).Style.Font.Bold = true;
                    wsCourses.Cell(1, 1).Style.Font.FontSize = 13;

                    wsCourses.Cell(3, 1).Value = "Gün";
                    wsCourses.Cell(3, 2).Value = "Kurs Saati";
                    wsCourses.Cell(3, 3).Value = "Öğretmen";
                    wsCourses.Cell(3, 4).Value = "Ders";
                    wsCourses.Cell(3, 5).Value = "Sınıf / Kurs Grubu";
                    wsCourses.Cell(3, 6).Value = "Derslik";

                    var dykHeader = wsCourses.Range(3, 1, 3, 6);
                    dykHeader.Style.Font.Bold = true;
                    dykHeader.Style.Fill.BackgroundColor = XLColor.FromHtml("#7C3AED");
                    dykHeader.Style.Font.FontColor = XLColor.White;

                    int dykRow = 4;
                    foreach (var crs in _data.Courses.OrderBy(c => c.Day).ThenBy(c => c.CourseHourIndex))
                    {
                        wsCourses.Cell(dykRow, 1).Value = crs.DayName;
                        wsCourses.Cell(dykRow, 2).Value = crs.HourName;
                        wsCourses.Cell(dykRow, 3).Value = crs.TeacherName;
                        wsCourses.Cell(dykRow, 4).Value = _data.FormatSubjectName(crs);
                        wsCourses.Cell(dykRow, 5).Value = crs.ClassOrGroupName;
                        wsCourses.Cell(dykRow, 6).Value = crs.ClassroomName;
                        dykRow++;
                    }
                    wsCourses.Columns().AdjustToContents();
                }

                // ==================== 5. SAYFA: e-OKUL ÇİZELGESİ ====================
                var wsEOkul = wb.Worksheets.Add("e-Okul Çizelgesi");
                wsEOkul.Cell(1, 1).Value = $"{_data.SchoolName} - MEB e-OKUL HAFTALIK DERS PROGRAMI GİRİŞ FORMATI";
                wsEOkul.Cell(1, 1).Style.Font.Bold = true;
                wsEOkul.Cell(1, 1).Style.Font.FontSize = 13;

                wsEOkul.Cell(3, 1).Value = "Sınıf";
                wsEOkul.Range(3, 1, 4, 1).Merge();
                wsEOkul.Cell(3, 1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                wsEOkul.Cell(3, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                int eCol = 2;
                int nDaysEOkul = Math.Min(5, _data.Constraints.DaysPerWeek);
                int nHoursEOkul = _data.Constraints.HoursPerDay;

                for (int d = 0; d < nDaysEOkul; d++)
                {
                    int startCol = eCol;
                    int endCol = eCol + nHoursEOkul - 1;
                    wsEOkul.Cell(3, startCol).Value = TimeSlot.DayNames[d].ToUpperInvariant();
                    wsEOkul.Range(3, startCol, 3, endCol).Merge();
                    wsEOkul.Cell(3, startCol).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    wsEOkul.Cell(3, startCol).Style.Font.Bold = true;

                    for (int h = 0; h < nHoursEOkul; h++)
                    {
                        wsEOkul.Cell(4, eCol).Value = $"{h + 1}. Saat";
                        wsEOkul.Cell(4, eCol).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                        wsEOkul.Cell(4, eCol).Style.Font.Bold = true;
                        eCol++;
                    }
                }

                var eHeaderRange = wsEOkul.Range(3, 1, 4, eCol - 1);
                eHeaderRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A8A");
                eHeaderRange.Style.Font.FontColor = XLColor.White;
                eHeaderRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                eHeaderRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

                int eRow = 5;
                foreach (var cls in _data.Classes)
                {
                    wsEOkul.Cell(eRow, 1).Value = cls.Name;
                    wsEOkul.Cell(eRow, 1).Style.Font.Bold = true;
                    wsEOkul.Cell(eRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    int curCol = 2;
                    for (int d = 0; d < nDaysEOkul; d++)
                    {
                        for (int h = 0; h < nHoursEOkul; h++)
                        {
                            var cell = _data.Solution.FirstOrDefault(c => c.ClassId == cls.Id && c.Day == d && c.Hour == h);
                            if (cell != null)
                            {
                                wsEOkul.Cell(eRow, curCol).Value = $"{_data.FormatSubjectName(cell)}\n({cell.TeacherName})";
                                wsEOkul.Cell(eRow, curCol).Style.Alignment.WrapText = true;
                            }
                            else
                            {
                                wsEOkul.Cell(eRow, curCol).Value = "—";
                            }
                            wsEOkul.Cell(eRow, curCol).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                            wsEOkul.Cell(eRow, curCol).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                            curCol++;
                        }
                    }
                    eRow++;
                }

                wsEOkul.Range(5, 1, eRow - 1, eCol - 1).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                wsEOkul.Range(5, 1, eRow - 1, eCol - 1).Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                wsEOkul.Columns().AdjustToContents();

                // Kaydet
                wb.SaveAs(sfd.FileName);

                if (ModernMessageBox.AskYesNo($"Ders programı başarıyla çok sayfalı Excel tablosu (.xlsx) olarak kaydedildi!\n\nDosya: {sfd.FileName}\n\nDosyayı şimdi açmak ister misiniz?", "Excel Aktarımı Başarılı", this))
                {
                    Process.Start(new ProcessStartInfo { FileName = sfd.FileName, UseShellExecute = true });
                }
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"Excel (.xlsx) dışa aktarma hatası:\n{ex.Message}", "Hata", this);
            }
        }
    }

    private string GenerateEOkulHtml()
    {
        var sb = new StringBuilder();
        sb.Append(GetHtmlStyleHeader());

        string schoolName = string.IsNullOrWhiteSpace(_data.SchoolInfo?.Name) ? _data.SchoolName : _data.SchoolInfo.Name;
        string termStr = string.IsNullOrWhiteSpace(_data.SchoolInfo?.Term) ? "1. Dönem" : _data.SchoolInfo.Term;
        string yearStr = string.IsNullOrWhiteSpace(_data.SchoolInfo?.AcademicYear) ? _data.AcademicYear : _data.SchoolInfo.AcademicYear;

        sb.Append("<div class='page'>");
        sb.Append($"<div class='header'><h2>{schoolName}</h2>");
        sb.Append($"<p>{yearStr} • {termStr} — MEB e-Okul Haftalık Ders Programı Giriş Formatı</p></div>");

        sb.Append("<table style='width:100%; border-collapse:collapse; font-size:11px;'>");

        int nDays = Math.Min(5, _data.Constraints.DaysPerWeek);
        int nHours = _data.Constraints.HoursPerDay;

        sb.Append("<tr style='background-color:#1e3a8a; color:white;'>");
        sb.Append("<th rowspan='2' style='border:1px solid #cbd5e1; padding:6px;'>Sınıf</th>");
        for (int d = 0; d < nDays; d++)
        {
            sb.Append($"<th colspan='{nHours}' style='border:1px solid #cbd5e1; padding:6px; text-align:center;'>{TimeSlot.DayNames[d].ToUpperInvariant()}</th>");
        }
        sb.Append("</tr>");

        sb.Append("<tr style='background-color:#2563eb; color:white;'>");
        for (int d = 0; d < nDays; d++)
        {
            for (int h = 0; h < nHours; h++)
            {
                sb.Append($"<th style='border:1px solid #cbd5e1; padding:4px; font-size:10px; text-align:center;'>{h + 1}</th>");
            }
        }
        sb.Append("</tr>");

        int rIdx = 0;
        foreach (var cls in _data.Classes)
        {
            string bg = (rIdx % 2 == 0) ? "#ffffff" : "#f8fafc";
            sb.Append($"<tr style='background-color:{bg};'>");
            sb.Append($"<td style='border:1px solid #cbd5e1; padding:6px; font-weight:bold; text-align:center;'>{cls.Name}</td>");

            for (int d = 0; d < nDays; d++)
            {
                for (int h = 0; h < nHours; h++)
                {
                    var cell = _data.Solution.FirstOrDefault(c => c.ClassId == cls.Id && c.Day == d && c.Hour == h);
                    if (cell != null)
                    {
                        sb.Append($"<td style='border:1px solid #cbd5e1; padding:4px; text-align:center; line-height:1.2;'>");
                        sb.Append($"<strong style='color:#0f172a;'>{_data.FormatSubjectName(cell)}</strong><br/>");
                        sb.Append($"<span style='font-size:9px; color:#64748b;'>{cell.TeacherName}</span>");
                        sb.Append("</td>");
                    }
                    else
                    {
                        sb.Append("<td style='border:1px solid #cbd5e1; padding:4px; text-align:center; color:#cbd5e1;'>—</td>");
                    }
                }
            }

            sb.Append("</tr>");
            rIdx++;
        }

        sb.Append("</table>");
        sb.Append("<div class='footer'><p>DagitPro ile e-Okul veri girişi için üretilmiştir.</p></div>");
        sb.Append("</div></body></html>");

        return sb.ToString();
    }

    private void BtnExportWhatsAppImages_Click(object sender, RoutedEventArgs e)
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string defaultFolder = Path.Combine(desktop, "DagitPro_Ogretmen_Programlari");

        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Öğretmen Programı Görsellerinin (PNG) Kaydedileceği Klasörü Seçin",
            InitialDirectory = desktop
        };

        string targetFolder = defaultFolder;
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            targetFolder = dlg.FolderName;
        }

        try
        {
            int count = Services.TeacherImageExportService.ExportAllTeachers(_data, targetFolder);
            bool open = ModernMessageBox.AskYesNo(
                $"{count} adet öğretmen ders programı kartı başarıyla yüksek çözünürlüklü PNG görseli olarak kaydedildi!\n\nKlasör: {targetFolder}\n\nKlasörü şimdi Windows Gezgini'nde açmak ister misiniz?",
                "WhatsApp Paketi Hazır",
                this);

            if (open)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = targetFolder,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Görseller kaydedilirken hata oluştu:\n{ex.Message}", "Hata", this);
        }
    }

    private void BtnExportClassWhatsAppImages_Click(object sender, RoutedEventArgs e)
    {
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string defaultFolder = Path.Combine(desktop, "DagitPro_Sinif_Programlari");

        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Sınıf Programı Görsellerinin (PNG) Kaydedileceği Klasörü Seçin",
            InitialDirectory = desktop
        };

        string targetFolder = defaultFolder;
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            targetFolder = dlg.FolderName;
        }

        try
        {
            int count = Services.ClassImageExportService.ExportAllClasses(_data, targetFolder);
            bool open = ModernMessageBox.AskYesNo(
                $"{count} adet sınıf haftalık ders programı kartı başarıyla yüksek çözünürlüklü PNG görseli olarak kaydedildi!\n\nKlasör: {targetFolder}\n\nKlasörü şimdi Windows Gezgini'nde açmak ister misiniz?",
                "Sınıf WhatsApp Paketi Hazır",
                this);

            if (open)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = targetFolder,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Sınıf görselleri kaydedilirken hata oluştu:\n{ex.Message}", "Hata", this);
        }
    }

    private void BtnExportCsv_Click(object sender, RoutedEventArgs e)
    {
        var sfd = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Excel CSV Dosyası (*.csv)|*.csv|Tüm Dosyalar (*.*)|*.*",
            FileName = $"{_data.SchoolName}_Ders_Programi_Carsaf.csv"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Gün;Saat;Sınıf;Ders;Öğretmen;Derslik");

                string[] days = TimeSlot.DayNames;
                foreach (var cell in _data.Solution.OrderBy(c => c.Day).ThenBy(c => c.Hour).ThenBy(c => c.ClassName))
                {
                    string dayStr = cell.Day < days.Length ? days[cell.Day] : $"Gün {cell.Day + 1}";
                    sb.AppendLine($"{dayStr};{cell.Hour + 1}. Saat;{cell.ClassName};{_data.FormatSubjectName(cell)};{cell.TeacherName};{cell.ClassroomName ?? ""}");
                }

                if (_data.CourseSettings?.Enabled == true && _data.Courses.Count > 0)
                {
                    sb.AppendLine("");
                    sb.AppendLine("--- DESTEKLEME VE YETİŞTİRME KURSLARI (DYK) ---");
                    sb.AppendLine("Gün;Kurs Saati;Sınıf / Grup;Ders;Öğretmen;Derslik");
                    foreach (var c in _data.Courses.OrderBy(c => c.Day).ThenBy(c => c.CourseHourIndex))
                    {
                        sb.AppendLine($"{c.DayName};{c.HourName};{c.ClassOrGroupName};{_data.FormatSubjectName(c)};{c.TeacherName};{c.ClassroomName}");
                    }
                }

                File.WriteAllText(sfd.FileName, sb.ToString(), Encoding.UTF8);
                ModernMessageBox.ShowSuccess($"Ders programı başarıyla CSV olarak kaydedildi!\n\nDosya: {sfd.FileName}", "Dışa Aktarma", this);
            }
            catch (Exception ex)
            {
                ModernMessageBox.ShowError($"CSV dışa aktarma hatası:\n{ex.Message}", "Hata", this);
            }
        }
    }

    private void BtnPrintDirect_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            dynamic doc = WebPreview.Document;
            doc?.execCommand("Print", true, null);
        }
        catch
        {
            BtnExportHtml_Click(sender, e);
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
