namespace AscTimetableCS.Core.Models;

public class LessonAssignment
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string TeacherId { get; set; } = string.Empty;
    public string TeacherName { get; set; } = string.Empty;
    public string ClassId { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public string SubjectId { get; set; } = string.Empty;
    public string SubjectName { get; set; } = string.Empty;
    public string SubjectColor { get; set; } = "#3498db";

    // Özel derslik / kabin (örn: Fen Laboratuvarı, Bilişim Odası, Spor Salonu)
    public string? ClassroomId { get; set; }
    public string? ClassroomName { get; set; }

    // Sınıf Bölünmesi / Grup (örn: "Tümü", "Grup 1", "Grup 2")
    public string GroupName { get; set; } = "Tümü";

    // Birleştirilmiş sınıflar (örn: 2/A + 3/A + 4/A birlikte)
    public List<string> CombinedClassNames { get; set; } = [];
    public bool IsCombined => CombinedClassNames.Count > 0;

    // Öğretmen atanmış mı?
    public bool HasTeacher => !string.IsNullOrWhiteSpace(TeacherId);

    // Haftalık toplam ders saati (örn: 4 saat)
    public int TotalHours { get; set; } = 2;

    // Blok dağılım şablonu (Örn: "2+2", "2+1+1", "1+1")
    public string BlockDistribution { get; set; } = "2";

    // Gerektiğinde 2 saatlik blok 1+1 bölünebilir mi?
    public bool AllowFlexibleSplit { get; set; } = false;

    // Parsed block lesson lengths, e.g. "2+2" -> [2, 2]
    public List<int> GetBlocks()
    {
        if (string.IsNullOrWhiteSpace(BlockDistribution))
            return [TotalHours];

        var parts = BlockDistribution.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var list = new List<int>();
        foreach (var p in parts)
        {
            if (int.TryParse(p, out int val) && val > 0)
                list.Add(val);
        }

        return list.Count > 0 ? list : [TotalHours];
    }

    public override string ToString() => $"{ClassName} - {SubjectName} ({TeacherName}) [{TotalHours}s]";
}
