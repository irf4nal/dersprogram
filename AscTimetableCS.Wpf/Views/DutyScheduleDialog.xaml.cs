using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Engine;

namespace AscTimetableCS.Wpf.Views;

public partial class DutyScheduleDialog : Window
{
    private readonly TimetableData _data;

    public DutyScheduleDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;

        EnsureDefaultDutyPlaces();
        RefreshPlacesList();
        RenderDutyMatrix();
    }

    private void EnsureDefaultDutyPlaces()
    {
        if (_data.DutyPlaces.Count == 0)
        {
            _data.DutyPlaces.Add(new DutyPlace { Name = "Bahçe", Description = "Okul Bahçesi ve Giriş Kapısı" });
            _data.DutyPlaces.Add(new DutyPlace { Name = "1. Kat", Description = "1. Kat Koridoru" });
            _data.DutyPlaces.Add(new DutyPlace { Name = "2. Kat", Description = "2. Kat Koridoru" });
            _data.DutyPlaces.Add(new DutyPlace { Name = "Zemin Kat", Description = "Zemin Kat ve İdari Koridor" });
        }
    }

    private void RefreshPlacesList()
    {
        LstDutyPlaces.ItemsSource = null;
        LstDutyPlaces.ItemsSource = _data.DutyPlaces;
        if (_data.DutyPlaces.Count > 0)
            LstDutyPlaces.SelectedIndex = 0;
    }

    private void RenderDutyMatrix()
    {
        DutyGrid.Children.Clear();
        DutyGrid.ColumnDefinitions.Clear();
        DutyGrid.RowDefinitions.Clear();

        int nDays = _data.Constraints.DaysPerWeek;
        var places = _data.DutyPlaces;

        // 1. Sütunlar: Nöbet Yeri + Günler
        DutyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        for (int d = 0; d < nDays; d++)
        {
            DutyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        }

        // 2. Satırlar: Başlık Satırı + Her Nöbet Yeri
        DutyGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        for (int p = 0; p < places.Count; p++)
        {
            DutyGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(70) });
        }

        // Başlık Hücreleri
        var cornerHeader = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = "Nöbet Yeri",
                FontWeight = FontWeights.Bold,
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetRow(cornerHeader, 0);
        Grid.SetColumn(cornerHeader, 0);
        DutyGrid.Children.Add(cornerHeader);

        for (int d = 0; d < nDays; d++)
        {
            var dayHeader = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = TimeSlot.DayNames[d],
                    FontWeight = FontWeights.Bold,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetRow(dayHeader, 0);
            Grid.SetColumn(dayHeader, d + 1);
            DutyGrid.Children.Add(dayHeader);
        }

        // Satır İçerikleri
        for (int p = 0; p < places.Count; p++)
        {
            var place = places[p];

            // Nöbet Yeri Başlığı
            var placeHeader = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = $"🛡️ {place.Name}", FontWeight = FontWeights.Bold, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)) },
                        new TextBlock { Text = place.Description, FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)), TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                }
            };
            Grid.SetRow(placeHeader, p + 1);
            Grid.SetColumn(placeHeader, 0);
            DutyGrid.Children.Add(placeHeader);

            // Günlük Atama Hücreleri
            for (int d = 0; d < nDays; d++)
            {
                int currentDay = d;
                var assignment = _data.DutyAssignments.FirstOrDefault(a => a.Day == currentDay && a.DutyPlaceId == place.Id);

                var cellBorder = new Border
                {
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1)
                };

                if (assignment != null)
                {
                    cellBorder.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254));

                    var sp = new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(4)
                    };

                    sp.Children.Add(new TextBlock
                    {
                        Text = assignment.TeacherName,
                        FontWeight = FontWeights.Bold,
                        FontSize = 12,
                        Foreground = new SolidColorBrush(Color.FromRgb(30, 58, 138)),
                        TextAlignment = TextAlignment.Center
                    });

                    if (!string.IsNullOrEmpty(assignment.Branch))
                    {
                        sp.Children.Add(new TextBlock
                        {
                            Text = assignment.Branch,
                            FontSize = 10,
                            Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                            TextAlignment = TextAlignment.Center,
                            Margin = new Thickness(0, 2, 0, 0)
                        });
                    }

                    cellBorder.Child = sp;
                }
                else
                {
                    cellBorder.Background = new SolidColorBrush(Color.FromRgb(255, 255, 255));
                    cellBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(241, 245, 249));
                    cellBorder.Child = new TextBlock
                    {
                        Text = "— Boş —",
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }

                Grid.SetRow(cellBorder, p + 1);
                Grid.SetColumn(cellBorder, d + 1);
                DutyGrid.Children.Add(cellBorder);
            }
        }

        TxtStatus.Text = $"Toplam {_data.DutyAssignments.Count} nöbet görevi tanımlı ({_data.DutyPlaces.Count} nöbet yeri).";
    }

    private void BtnSolveDuty_Click(object sender, RoutedEventArgs e)
    {
        var solver = new DutySolver();
        var res = solver.Solve(_data);

        if (res.Success)
        {
            _data.DutyAssignments = res.Assignments;
            RenderDutyMatrix();
            ModernMessageBox.ShowSuccess(res.Message, "Nöbet Dağıtımı Başarılı", this);
        }
        else
        {
            ModernMessageBox.ShowWarning(res.Message, "Nöbet Dağıtılamadı", this);
        }
    }

    private void BtnAddPlace_Click(object sender, RoutedEventArgs e)
    {
        string name = TxtNewPlaceName.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            ModernMessageBox.ShowWarning("Lütfen bir nöbet yeri adı girin (Örn: Bahçe, 3. Kat).", "Uyarı", this);
            return;
        }

        _data.DutyPlaces.Add(new DutyPlace { Name = name });
        TxtNewPlaceName.Clear();
        RefreshPlacesList();
        RenderDutyMatrix();
    }

    private void BtnDeletePlace_Click(object sender, RoutedEventArgs e)
    {
        if (LstDutyPlaces.SelectedItem is DutyPlace place)
        {
            _data.DutyPlaces.Remove(place);
            _data.DutyAssignments.RemoveAll(a => a.DutyPlaceId == place.Id);
            RefreshPlacesList();
            RenderDutyMatrix();
        }
    }

    private void BtnClearDuty_Click(object sender, RoutedEventArgs e)
    {
        if (ModernMessageBox.AskYesNo("Tüm nöbet görevleri sıfırlansın mı?", "Nöbetleri Temizle", this))
        {
            _data.DutyAssignments.Clear();
            RenderDutyMatrix();
        }
    }

    private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang='tr'><head><meta charset='UTF-8'>");
        sb.AppendLine($"<title>{_data.SchoolName} Haftalık Öğretmen Nöbet Çizelgesi</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { font-family: 'Segoe UI', Arial, sans-serif; margin: 30px; color: #1e293b; }");
        sb.AppendLine("h2 { text-align: center; margin-bottom: 4px; font-size: 18px; text-transform: uppercase; }");
        sb.AppendLine("h3 { text-align: center; margin-top: 0; margin-bottom: 20px; font-size: 14px; font-weight: normal; color: #475569; }");
        sb.AppendLine("table { width: 100%; border-collapse: collapse; margin-bottom: 30px; }");
        sb.AppendLine("th, td { border: 1px solid #cbd5e1; padding: 10px; text-align: center; font-size: 12px; }");
        sb.AppendLine("th { background-color: #f1f5f9; font-weight: bold; }");
        sb.AppendLine(".place-name { font-weight: bold; background-color: #f8fafc; text-align: left; }");
        sb.AppendLine(".teacher-name { font-weight: bold; font-size: 13px; color: #1e40af; }");
        sb.AppendLine(".branch { font-size: 10px; color: #64748b; }");
        sb.AppendLine(".signatures { margin-top: 50px; display: flex; justify-content: space-between; padding: 0 40px; text-align: center; }");
        sb.AppendLine("@media print { body { margin: 10mm; } .no-print { display: none; } }");
        sb.AppendLine("</style></head><body>");

        sb.AppendLine("<div class='no-print' style='margin-bottom: 20px;'><button onclick='window.print()' style='padding: 8px 18px; font-size: 13px; font-weight: bold; background: #2563eb; color: white; border: none; border-radius: 6px; cursor: pointer;'>🖨️ Sayfayı Yazdır (A4)</button></div>");

        sb.AppendLine($"<h2>T.C.<br>{_data.SchoolName} MÜDÜRLÜĞÜ</h2>");
        sb.AppendLine($"<h3>{_data.AcademicYear} EĞİTİM ÖĞRETİM YILI HAFTALIK ÖĞRETMEN NÖBET ÇİZELGESİ</h3>");

        sb.AppendLine("<table>");
        sb.AppendLine("<thead><tr><th>NÖBET YERİ</th>");
        for (int d = 0; d < _data.Constraints.DaysPerWeek; d++)
        {
            sb.AppendLine($"<th>{TimeSlot.DayNames[d].ToUpper()}</th>");
        }
        sb.AppendLine("</tr></thead><tbody>");

        foreach (var p in _data.DutyPlaces)
        {
            sb.AppendLine("<tr>");
            sb.AppendLine($"<td class='place-name'>{p.Name}</td>");
            for (int d = 0; d < _data.Constraints.DaysPerWeek; d++)
            {
                var a = _data.DutyAssignments.FirstOrDefault(assign => assign.Day == d && assign.DutyPlaceId == p.Id);
                if (a != null)
                {
                    sb.AppendLine($"<td><div class='teacher-name'>{a.TeacherName}</div><div class='branch'>{a.Branch}</div></td>");
                }
                else
                {
                    sb.AppendLine("<td>—</td>");
                }
            }
            sb.AppendLine("</tr>");
        }
        sb.AppendLine("</tbody></table>");

        sb.AppendLine("<div class='signatures'>");
        sb.AppendLine("<div>Nöbet Kulübü Başkanı<br><br><br><br>İmza</div>");
        sb.AppendLine("<div>Müdür Başyardımcısı<br><br><br><br>İmza</div>");
        sb.AppendLine("<div>UYGUNDUR<br>.... / .... / 2026<br>Okul Müdürü<br><br><br>İmza / Mühür</div>");
        sb.AppendLine("</div>");

        sb.AppendLine("</body></html>");

        string tempPath = Path.Combine(Path.GetTempPath(), "MEB_Nobet_Cizelgesi.html");
        File.WriteAllText(tempPath, sb.ToString(), Encoding.UTF8);

        Process.Start(new ProcessStartInfo(tempPath) { UseShellExecute = true });
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
