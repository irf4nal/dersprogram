namespace AscTimetableCS.Core.Models;

public class SchoolInfo
{
    public string Name { get; set; } = "Örnek Okul";
    public string SchoolType { get; set; } = "Ortaokul"; // İlkokul, Ortaokul, İmam Hatip Ortaokulu, Anadolu Lisesi, Çok Programlı Lise vb.
    public string AcademicYear { get; set; } = "2024-2025";
    public string Term { get; set; } = "1. Dönem"; // 1. Dönem, 2. Dönem
    public string PrincipalName { get; set; } = string.Empty; // Okul Müdürü
    public string VicePrincipalName { get; set; } = string.Empty; // Müdür Yardımcısı / Program Sorumlusu
    public string District { get; set; } = string.Empty; // İlçe
    public string City { get; set; } = string.Empty; // İl
    public string InstitutionCode { get; set; } = string.Empty; // Kurum Kodu
    public string Notes { get; set; } = string.Empty; // Resmi Çizelge Açıklama Notu
}
