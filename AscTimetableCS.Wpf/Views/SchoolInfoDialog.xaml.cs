using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using AscTimetableCS.Core.Models;
using AscTimetableCS.Wpf.Services;

namespace AscTimetableCS.Wpf.Views;

public partial class SchoolInfoDialog : Window
{
    private TimetableData _currentData;
    private string _activeProfilePath;
    private bool _isPopulatingProfiles = false;

    public bool ProfileSwitched { get; private set; } = false;
    public Action<TimetableData, string>? OnProfileSwitched { get; set; }

    public TimetableData ResultData => _currentData;
    public string ResultFilePath => _activeProfilePath;

    public SchoolInfoDialog(TimetableData data, string currentFilePath = "")
    {
        InitializeComponent();
        _currentData = data;
        _activeProfilePath = string.IsNullOrWhiteSpace(currentFilePath) 
            ? ProfileManager.GetActiveProfileFilePath() 
            : currentFilePath;

        LoadProfiles(Path.GetFileName(_activeProfilePath));
        LoadFormFromData(_currentData);
    }

    private void LoadProfiles(string? selectFileName = null)
    {
        _isPopulatingProfiles = true;
        try
        {
            var profiles = ProfileManager.GetProfiles();
            CmbProfiles.ItemsSource = profiles;

            SchoolProfileInfo? target = null;
            if (!string.IsNullOrWhiteSpace(selectFileName))
            {
                target = profiles.FirstOrDefault(p => p.FileName.Equals(selectFileName, StringComparison.OrdinalIgnoreCase));
            }

            if (target == null && !string.IsNullOrWhiteSpace(_activeProfilePath))
            {
                string curName = Path.GetFileName(_activeProfilePath);
                target = profiles.FirstOrDefault(p => p.FileName.Equals(curName, StringComparison.OrdinalIgnoreCase));
            }

            if (target == null)
            {
                target = profiles.FirstOrDefault(p => p.IsActive) ?? profiles.FirstOrDefault();
            }

            if (target != null)
            {
                CmbProfiles.SelectedItem = target;
                _activeProfilePath = target.FilePath;
            }
        }
        finally
        {
            _isPopulatingProfiles = false;
        }
    }

    private void LoadFormFromData(TimetableData data)
    {
        var info = data.SchoolInfo ?? new SchoolInfo();
        TxtSchoolName.Text = string.IsNullOrWhiteSpace(info.Name) ? data.SchoolName : info.Name;
        TxtAcademicYear.Text = string.IsNullOrWhiteSpace(info.AcademicYear) ? data.AcademicYear : info.AcademicYear;
        TxtInstitutionCode.Text = info.InstitutionCode ?? "";
        TxtPrincipalName.Text = info.PrincipalName ?? "";
        TxtVicePrincipalName.Text = info.VicePrincipalName ?? "";
        TxtDistrict.Text = info.District ?? "";
        TxtCity.Text = info.City ?? "";
        TxtNotes.Text = info.Notes ?? "";

        // Okul Türü
        bool typeMatched = false;
        foreach (ComboBoxItem item in CmbSchoolType.Items)
        {
            if (item.Content?.ToString() == info.SchoolType)
            {
                CmbSchoolType.SelectedItem = item;
                typeMatched = true;
                break;
            }
        }
        if (!typeMatched && CmbSchoolType.Items.Count > 1)
        {
            CmbSchoolType.SelectedIndex = 1; // Ortaokul
        }

        // Dönem
        bool termMatched = false;
        foreach (ComboBoxItem item in CmbTerm.Items)
        {
            if (item.Content?.ToString() == info.Term)
            {
                CmbTerm.SelectedItem = item;
                termMatched = true;
                break;
            }
        }
        if (!termMatched && CmbTerm.Items.Count > 0)
        {
            CmbTerm.SelectedIndex = 0;
        }
    }

    private void SaveFormToData(TimetableData data)
    {
        if (data.SchoolInfo == null) data.SchoolInfo = new SchoolInfo();
        var info = data.SchoolInfo;

        info.Name = TxtSchoolName.Text.Trim();
        info.AcademicYear = TxtAcademicYear.Text.Trim();
        info.InstitutionCode = TxtInstitutionCode.Text.Trim();
        info.PrincipalName = TxtPrincipalName.Text.Trim();
        info.VicePrincipalName = TxtVicePrincipalName.Text.Trim();
        info.District = TxtDistrict.Text.Trim();
        info.City = TxtCity.Text.Trim();
        info.Notes = TxtNotes.Text.Trim();

        if (CmbSchoolType.SelectedItem is ComboBoxItem typeItem)
        {
            info.SchoolType = typeItem.Content?.ToString() ?? "Ortaokul";
        }

        if (CmbTerm.SelectedItem is ComboBoxItem termItem)
        {
            info.Term = termItem.Content?.ToString() ?? "1. Dönem";
        }

        data.SchoolName = info.Name;
        data.AcademicYear = info.AcademicYear;
    }

    private void CmbProfiles_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isPopulatingProfiles) return;

        if (CmbProfiles.SelectedItem is SchoolProfileInfo selected)
        {
            if (!string.Equals(selected.FilePath, _activeProfilePath, StringComparison.OrdinalIgnoreCase)
                && File.Exists(selected.FilePath))
            {
                // Önce mevcut profildeki form değişikliklerini kaydet
                SaveFormToData(_currentData);
                try
                {
                    FileManager.SaveProject(_activeProfilePath, _currentData);
                }
                catch { }

                // Seçilen profili anında yükle
                var loaded = FileManager.LoadProject(selected.FilePath);
                if (loaded != null)
                {
                    _currentData = loaded;
                    _activeProfilePath = selected.FilePath;
                    ProfileManager.SetActiveProfile(Path.GetFileName(selected.FilePath));
                    ProfileSwitched = true;
                    LoadFormFromData(_currentData);

                    // Ana pencereyi derhal haberdar et: Anında seçilen profile geçilsin!
                    OnProfileSwitched?.Invoke(_currentData, _activeProfilePath);

                    if (TxtProfileNotice != null)
                    {
                        TxtProfileNotice.Text = $"✓ '{selected.SchoolName}' profiline anında geçildi. Çalışma alanı güncellendi.";
                        TxtProfileNotice.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(22, 163, 74));
                    }
                }
            }
        }
    }

    private void BtnToggleNewProfile_Click(object sender, RoutedEventArgs e)
    {
        bool isVisible = PnlNewProfile.Visibility == Visibility.Visible;
        PnlNewProfile.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
        if (!isVisible)
        {
            TxtNewProfileSchoolName.Text = "";
            TxtNewProfileSchoolName.Focus();
        }
    }

    private void BtnCancelNewProfile_Click(object sender, RoutedEventArgs e)
    {
        PnlNewProfile.Visibility = Visibility.Collapsed;
        TxtNewProfileSchoolName.Text = "";
    }

    private void BtnCreateNewProfile_Click(object sender, RoutedEventArgs e)
    {
        string newName = TxtNewProfileSchoolName.Text.Trim();
        if (string.IsNullOrWhiteSpace(newName))
        {
            ModernMessageBox.ShowWarning("Lütfen yeni okul / kurum için bir ad yazın.", "Okul Adı Gerekli", this);
            TxtNewProfileSchoolName.Focus();
            return;
        }

        // Mevcut verileri son haliyle kaydet
        SaveFormToData(_currentData);
        try
        {
            FileManager.SaveProject(_activeProfilePath, _currentData);
        }
        catch { }

        bool copyStaff = ChkCopyTeachersAndRooms.IsChecked == true;
        var createdData = ProfileManager.CreateNewProfile(newName, copyStaff, _currentData, out string createdFilePath);

        _currentData = createdData;
        _activeProfilePath = createdFilePath;
        ProfileSwitched = true;

        PnlNewProfile.Visibility = Visibility.Collapsed;
        TxtNewProfileSchoolName.Text = "";

        LoadProfiles(Path.GetFileName(createdFilePath));
        LoadFormFromData(_currentData);

        // Ana pencereyi haberdar et
        OnProfileSwitched?.Invoke(_currentData, _activeProfilePath);

        string staffMsg = copyStaff 
            ? $"\n\nKadrodaki {_currentData.Teachers.Count} öğretmen ve {_currentData.Classrooms.Count} derslik yeni profile aktarıldı." 
            : "";
        ModernMessageBox.ShowSuccess($"'{newName}' profili başarıyla oluşturuldu ve aktif yapıldı!{staffMsg}", "Yeni Profil Aktif", this);
    }

    private void BtnDeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (CmbProfiles.SelectedItem is not SchoolProfileInfo selected) return;

        var profiles = ProfileManager.GetProfiles();
        if (profiles.Count <= 1)
        {
            ModernMessageBox.ShowWarning("Sistemde en az bir okul profili bulunmalıdır. Tek kalan profil silinemez.", "Silme Kısıtlaması", this);
            return;
        }

        bool confirmed = ModernMessageBox.AskYesNo(
            $"'{selected.SchoolName}' ({selected.FileName}) okul profilini ve bu okula ait ders dağıtım kayıtlarını silmek istediğinize emin misiniz?\n\nBu işlem geri alınamaz.",
            "Profili Silme Onayı",
            this);

        if (!confirmed) return;

        bool success = ProfileManager.DeleteProfile(selected.FileName);
        if (success)
        {
            string newActiveName = ProfileManager.GetActiveProfileFileName();
            string newActivePath = ProfileManager.GetActiveProfileFilePath();

            var loaded = File.Exists(newActivePath) ? FileManager.LoadProject(newActivePath) : null;
            if (loaded != null)
            {
                _currentData = loaded;
                _activeProfilePath = newActivePath;
            }

            ProfileSwitched = true;
            LoadProfiles(newActiveName);
            LoadFormFromData(_currentData);

            OnProfileSwitched?.Invoke(_currentData, _activeProfilePath);
            ModernMessageBox.ShowSuccess($"'{selected.SchoolName}' profili silindi. Diğer aktif profile geçildi.", "Profil Silindi", this);
        }
        else
        {
            ModernMessageBox.ShowError("Profil dosyası silinirken bir hata oluştu.", "Hata", this);
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        SaveFormToData(_currentData);

        try
        {
            FileManager.SaveProject(_activeProfilePath, _currentData);
            ProfileManager.SetActiveProfile(Path.GetFileName(_activeProfilePath));
        }
        catch (Exception ex)
        {
            ModernMessageBox.ShowError($"Profil kaydedilirken hata oluştu:\n{ex.Message}", "Kayıt Hatası", this);
            return;
        }

        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        // Eğer kullanıcı ComboBox'tan profil değiştirmişse, DialogResult = true olsun ki ana pencere yeni profili korusun
        DialogResult = ProfileSwitched;
        Close();
    }
}
