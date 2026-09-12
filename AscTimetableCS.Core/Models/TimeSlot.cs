namespace AscTimetableCS.Core.Models;

public record TimeSlot(int Day, int Hour)
{
    public static readonly string[] DayNames = ["Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar"];
    public string DayName => Day >= 0 && Day < DayNames.Length ? DayNames[Day] : $"Gün {Day + 1}";
    public string HourName => $"{Hour + 1}. Ders";

    public override string ToString() => $"{DayName} - {HourName}";
}
