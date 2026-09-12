using System.Windows;
using System.Windows.Controls;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Views;

public partial class ClassroomsDialog : Window
{
    private readonly TimetableData _data;
    private Classroom? _selectedClassroom;

    public ClassroomsDialog(TimetableData data)
    {
        InitializeComponent();
        _data = data;
        LoadClassrooms();
    }

    private void LoadClassrooms()
    {
        LstClassrooms.ItemsSource = null;
        LstClassrooms.ItemsSource = _data.Classrooms;

        if (_data.Classrooms.Count > 0)
        {
            LstClassrooms.SelectedIndex = 0;
        }
    }

    private void LstClassrooms_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedClassroom = LstClassrooms.SelectedItem as Classroom;
        if (_selectedClassroom != null)
        {
            TxtRoomName.Text = _selectedClassroom.Name;
            TxtShortCode.Text = _selectedClassroom.ShortCode;
            TxtCapacity.Text = _selectedClassroom.Capacity.ToString();
        }
        else
        {
            TxtRoomName.Text = string.Empty;
            TxtShortCode.Text = string.Empty;
            TxtCapacity.Text = "1";
        }
    }

    private void TxtRoomInfo_Changed(object sender, RoutedEventArgs e)
    {
        if (_selectedClassroom == null) return;
        string oldName = _selectedClassroom.Name;
        string newName = TxtRoomName.Text.Trim();

        _selectedClassroom.Name = newName;
        _selectedClassroom.ShortCode = TxtShortCode.Text.Trim();
        if (int.TryParse(TxtCapacity.Text.Trim(), out int cap) && cap > 0)
        {
            _selectedClassroom.Capacity = cap;
        }

        if (!string.IsNullOrEmpty(newName) && !string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            AscTimetableCS.Core.Services.DataSynchronizerService.RenameClassroom(_data, _selectedClassroom.Id, oldName, newName);
        }

        LstClassrooms.Items.Refresh();
    }

    private void BtnAddClassroom_Click(object sender, RoutedEventArgs e)
    {
        var newRoom = new Classroom
        {
            Name = $"Derslik {_data.Classrooms.Count + 1}",
            ShortCode = $"D{_data.Classrooms.Count + 1}",
            Capacity = 1
        };

        _data.Classrooms.Add(newRoom);
        LoadClassrooms();
        LstClassrooms.SelectedItem = newRoom;
        TxtRoomName.Focus();
        TxtRoomName.SelectAll();
    }

    private void BtnDeleteClassroom_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedClassroom == null) return;

        if (ModernMessageBox.AskYesNo($"'{_selectedClassroom.Name}' dersliğini silmek istediğinize emin misiniz?", 
            "Derslik Sil", this))
        {
            var roomId = _selectedClassroom.Id;
            var roomName = _selectedClassroom.Name;
            _data.Classrooms.Remove(_selectedClassroom);

            // İlişkili atamalardaki ve çözüm hücrelerindeki derslik referanslarını temizle
            foreach (var a in _data.Assignments.Where(a => a.ClassroomId == roomId))
            {
                a.ClassroomId = null;
                a.ClassroomName = null;
            }
            if (_data.Solution != null)
            {
                foreach (var cell in _data.Solution.Where(c => c.ClassroomName == roomName))
                {
                    cell.ClassroomName = null;
                }
            }

            LoadClassrooms();
        }
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
