namespace AscTimetableCS.Core.Models;

public class Subject
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public string ShortCode { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#2ecc71";
    public int MentalDemand { get; set; } = 3; // Zorluk Seviyesi (1: Hafif, 5: En Ağır)
    public int MaxBlocksPerDay { get; set; } = 1; // Günde en fazla kaç blok (aynı gün 2 blok olmasın)
    public bool AllowFlexibleSplit { get; set; } = false; // Gerektiğinde 2 saatlik blok 1+1 bölünebilir

    public override string ToString() => $"{Name} [{ShortCode}]";
}
