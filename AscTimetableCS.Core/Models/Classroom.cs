namespace AscTimetableCS.Core.Models;

public class Classroom
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string ShortCode { get; set; } = string.Empty;
    public int Capacity { get; set; } = 1; // Aynı anda kaç sınıf ders yapabilir (genelde 1)
    public string ColorHex { get; set; } = "#64748b";

    public override string ToString() => string.IsNullOrWhiteSpace(ShortCode) ? Name : $"{Name} ({ShortCode})";
}
