using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class FreeTeachersDialog : Window
{
    private readonly TimetableData _data;
    private bool _isInitialized = false;

    public class FreeInSchoolItem
    {
        public string Name { get; set; } = string.Empty;
        public string Branch { get; set; } = string.Empty;
        public string TodayLessonCountText { get; set; } = string.Empty;
        public string DutyInfo { get; set; } = string.Empty;
    }

    public class DutyTeacherItem
    {
        public string Name { get; set; } = string.Empty;
        public string Branch { get; set; } = string.Empty;
        public string DutyPlace { get; set; } = string.Empty;
        public string CurrentHourStatus { get; set; } = string.Empty;
    }

    public class FreeDayTeacherItem
    {
        public string Name { get; set; } = string.Empty;
        public string Branch { get; set; } = string.Empty;
        public string WeeklyHoursText { get; set; } = string.Empty;
    }

    public class TeachingTeacherItem
    {
        public string Name { get; set; } = string.Empty;
        public string Branch { get; set; } = string.Empty;
        public string ClassName { get; set; } = string.Empty;
        public string SubjectName { get; set; } = string.Empty;
    }

    public FreeTeachersDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        InitializeCombos();
    }

    private void InitializeCombos()
    {
        int nDays = _data.Constraints.DaysPerWeek;
        int nHours = _data.Constraints.HoursPerDay;

        CmbDay.Items.Clear();
        for (int d = 0; d < nDays; d++)
        {
            CmbDay.Items.Add(TimeSlot.DayNames[d]);
        }
        if (CmbDay.Items.Count > 0) CmbDay.SelectedIndex = 0;

        CmbHour.Items.Clear();
        for (int h = 0; h < nHours; h++)
        {
            CmbHour.Items.Add($"{h + 1}. Ders Saati");
        }
        if (CmbHour.Items.Count > 0) CmbHour.SelectedIndex = 0;

        _isInitialized = true;
        RefreshLists();
    }

    private void Slot_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        RefreshLists();
    }

    private void RefreshLists()
    {
        int day = CmbDay.SelectedIndex;
        int hour = CmbHour.SelectedIndex;

        if (day < 0 || hour < 0) return;

        var freeInSchoolList = new List<FreeInSchoolItem>();
        var dutyList = new List<DutyTeacherItem>();
        var freeDayList = new List<FreeDayTeacherItem>();
        var teachingList = new List<TeachingTeacherItem>();

        foreach (var teacher in _data.Teachers)
        {
            var allTeacherLessons = _data.Solution.Where(c => c.TeacherId == teacher.Id).ToList();
            var dayLessons = allTeacherLessons.Where(c => c.Day == day).ToList();

            // Nöbet kontrolü
            var duty = _data.DutyAssignments.FirstOrDefault(d => d.TeacherId == teacher.Id && d.Day == day);

            // 1. Bu saatte dersi var mı?
            var currentHourLesson = dayLessons.FirstOrDefault(c => c.Hour == hour);

            if (currentHourLesson != null)
            {
                // Derste
                teachingList.Add(new TeachingTeacherItem
                {
                    Name = teacher.Name,
                    Branch = teacher.Branch,
                    ClassName = currentHourLesson.ClassName,
                    SubjectName = currentHourLesson.SubjectName
                });

                if (duty != null)
                {
                    dutyList.Add(new DutyTeacherItem
                    {
                        Name = teacher.Name,
                        Branch = teacher.Branch,
                        DutyPlace = duty.DutyPlaceName,
                        CurrentHourStatus = $"🔴 Derste ({currentHourLesson.ClassName})"
                    });
                }
            }
            else
            {
                // Bu saatte dersi YOK!
                if (dayLessons.Count > 0)
                {
                    // Okulda başka saatlerde dersi var, ama bu saatte boş -> İDEAL İKAME ADAYI
                    freeInSchoolList.Add(new FreeInSchoolItem
                    {
                        Name = teacher.Name,
                        Branch = teacher.Branch,
                        TodayLessonCountText = $"{dayLessons.Count} Saat Dersi Var",
                        DutyInfo = duty != null ? $"🛡️ Nöbetçi ({duty.DutyPlaceName})" : "—"
                    });

                    if (duty != null)
                    {
                        dutyList.Add(new DutyTeacherItem
                        {
                            Name = teacher.Name,
                            Branch = teacher.Branch,
                            DutyPlace = duty.DutyPlaceName,
                            CurrentHourStatus = "🟢 Boşta (İkameye Müsait)"
                        });
                    }
                }
                else
                {
                    // O gün hiç dersi yok (Boş Gün / İzinli)
                    int weeklyHours = allTeacherLessons.Count;
                    freeDayList.Add(new FreeDayTeacherItem
                    {
                        Name = teacher.Name,
                        Branch = teacher.Branch,
                        WeeklyHoursText = $"{weeklyHours} Saat/Hafta"
                    });

                    if (duty != null)
                    {
                        dutyList.Add(new DutyTeacherItem
                        {
                            Name = teacher.Name,
                            Branch = teacher.Branch,
                            DutyPlace = duty.DutyPlaceName,
                            CurrentHourStatus = "🏠 Boş Gününde Nöbetçi"
                        });
                    }
                }
            }
        }

        // Listeleri ata
        DgFreeInSchool.ItemsSource = freeInSchoolList;
        DgDutyTeachers.ItemsSource = dutyList;
        DgFreeDayTeachers.ItemsSource = freeDayList;
        DgTeachingTeachers.ItemsSource = teachingList;

        // Rozetleri güncelle
        TxtCountFreeInSchool.Text = $"{freeInSchoolList.Count} Öğretmen";
        TxtCountDuty.Text = $"{dutyList.Count} Öğretmen";
        TxtCountFreeDay.Text = $"{freeDayList.Count} Öğretmen";
        TxtCountTeaching.Text = $"{teachingList.Count} Öğretmen";
    }

    private void BtnCopySummary_Click(object sender, RoutedEventArgs e)
    {
        int day = CmbDay.SelectedIndex;
        int hour = CmbHour.SelectedIndex;
        if (day < 0 || hour < 0) return;

        string dayName = TimeSlot.DayNames[day];
        string hourName = $"{hour + 1}. Ders Saati";

        var sb = new StringBuilder();
        sb.AppendLine($"📌 *{_data.SchoolName} - İkame / Müsait Öğretmen Listesi*");
        sb.AppendLine($"📅 *Zaman:* {dayName} - {hourName}");
        sb.AppendLine("─────────────────────────────");

        var freeTeachers = DgFreeInSchool.ItemsSource as List<FreeInSchoolItem>;
        if (freeTeachers != null && freeTeachers.Count > 0)
        {
            sb.AppendLine("🟢 *OKULDA BOŞ OLAN ÖĞRETMENLER (İkameye Uygun):*");
            foreach (var t in freeTeachers)
            {
                sb.AppendLine($"• {t.Name} ({t.Branch}) - {t.TodayLessonCountText} {t.DutyInfo}");
            }
        }
        else
        {
            sb.AppendLine("🟢 Okulda bu saatte boşta öğretmen bulunmuyor.");
        }

        sb.AppendLine();
        var dutyTeachers = DgDutyTeachers.ItemsSource as List<DutyTeacherItem>;
        if (dutyTeachers != null && dutyTeachers.Count > 0)
        {
            sb.AppendLine("🛡️ *GÜNÜN NÖBETÇİ ÖĞRETMENLERİ:*");
            foreach (var d in dutyTeachers)
            {
                sb.AppendLine($"• {d.Name} ({d.Branch}) - Yer: {d.DutyPlace} [{d.CurrentHourStatus}]");
            }
        }

        Clipboard.SetText(sb.ToString());
        ModernMessageBox.ShowSuccess("Müsait öğretmenler ve nöbetçi listesi panoya kopyalandı!\nWhatsApp grubunuza veya idare notunuza yapıştırabilirsiniz.", "Panoya Kopyalandı", this);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
