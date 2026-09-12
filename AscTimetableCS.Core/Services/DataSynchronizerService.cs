using System;
using System.Collections.Generic;
using System.Linq;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Core.Services;

/// <summary>
/// Proje genelinde öğretmen, sınıf, ders ve derslik isim değişikliklerini,
/// atamaları (Assignments) ve yerleşim hücrelerini (Solution) iki yönlü
/// senkronize eden merkezi servis.
/// </summary>
public static class DataSynchronizerService
{
    /// <summary>
    /// Veri kümesindeki tüm ilişkileri (ID ve İsim) çift yönlü kontrol eder ve günceller.
    /// Kopuk veya eski isim kalıntılarını onarır.
    /// </summary>
    public static void Synchronize(TimetableData data)
    {
        if (data == null) return;

        // 1. DERS ATAMALARI (ASSIGNMENTS) SENKRONİZASYONU
        foreach (var a in data.Assignments)
        {
            // Öğretmen Senkronizasyonu
            if (!string.IsNullOrWhiteSpace(a.TeacherId))
            {
                var t = data.Teachers.FirstOrDefault(x => x.Id == a.TeacherId);
                if (t != null)
                {
                    a.TeacherName = t.Name;
                }
                else
                {
                    // ID bulunamadıysa isim üzerinden eşleştirmeyi dene
                    var tByName = data.Teachers.FirstOrDefault(x => !string.IsNullOrEmpty(a.TeacherName) && 
                        string.Equals(x.Name, a.TeacherName, StringComparison.OrdinalIgnoreCase));
                    if (tByName != null)
                    {
                        a.TeacherId = tByName.Id;
                        a.TeacherName = tByName.Name;
                    }
                    else
                    {
                        // Öğretmen silinmişse atamayı boşa çıkar (havuza döndür)
                        a.TeacherId = string.Empty;
                        a.TeacherName = string.Empty;
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(a.TeacherName))
            {
                // TeacherId boş ama TeacherName doluysa ID'yi bağla
                var t = data.Teachers.FirstOrDefault(x => 
                    string.Equals(x.Name, a.TeacherName, StringComparison.OrdinalIgnoreCase));
                if (t != null)
                {
                    a.TeacherId = t.Id;
                    a.TeacherName = t.Name;
                }
            }

            // Sınıf Senkronizasyonu
            if (!string.IsNullOrWhiteSpace(a.ClassId))
            {
                var c = data.Classes.FirstOrDefault(x => x.Id == a.ClassId);
                if (c != null)
                {
                    a.ClassName = c.Name;
                }
                else
                {
                    var cByName = data.Classes.FirstOrDefault(x => !string.IsNullOrEmpty(a.ClassName) && 
                        string.Equals(x.Name, a.ClassName, StringComparison.OrdinalIgnoreCase));
                    if (cByName != null)
                    {
                        a.ClassId = cByName.Id;
                        a.ClassName = cByName.Name;
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(a.ClassName))
            {
                var c = data.Classes.FirstOrDefault(x => 
                    string.Equals(x.Name, a.ClassName, StringComparison.OrdinalIgnoreCase));
                if (c != null)
                {
                    a.ClassId = c.Id;
                    a.ClassName = c.Name;
                }
            }

            // Ders (Subject) Senkronizasyonu
            if (!string.IsNullOrWhiteSpace(a.SubjectId))
            {
                var s = data.Subjects.FirstOrDefault(x => x.Id == a.SubjectId);
                if (s != null)
                {
                    a.SubjectName = s.Name;
                    a.SubjectColor = s.ColorHex;
                }
                else
                {
                    var sByName = data.Subjects.FirstOrDefault(x => !string.IsNullOrEmpty(a.SubjectName) && 
                        string.Equals(x.Name, a.SubjectName, StringComparison.OrdinalIgnoreCase));
                    if (sByName != null)
                    {
                        a.SubjectId = sByName.Id;
                        a.SubjectName = sByName.Name;
                        a.SubjectColor = sByName.ColorHex;
                    }
                }
            }
            else if (!string.IsNullOrWhiteSpace(a.SubjectName))
            {
                var s = data.Subjects.FirstOrDefault(x => 
                    string.Equals(x.Name, a.SubjectName, StringComparison.OrdinalIgnoreCase));
                if (s != null)
                {
                    a.SubjectId = s.Id;
                    a.SubjectName = s.Name;
                    a.SubjectColor = s.ColorHex;
                }
            }

            // Derslik Senkronizasyonu
            if (!string.IsNullOrWhiteSpace(a.ClassroomId))
            {
                var cr = data.Classrooms.FirstOrDefault(x => x.Id == a.ClassroomId);
                if (cr != null)
                {
                    a.ClassroomName = cr.Name;
                }
            }
        }

        // 2. HAFTALIK ÇÖZÜM TABLOSU (SOLUTION CELLS) SENKRONİZASYONU
        if (data.Solution != null)
        {
            foreach (var cell in data.Solution)
            {
                if (!string.IsNullOrWhiteSpace(cell.AssignmentId))
                {
                    var asgn = data.Assignments.FirstOrDefault(a => a.Id == cell.AssignmentId);
                    if (asgn != null)
                    {
                        cell.TeacherId = asgn.TeacherId;
                        cell.TeacherName = asgn.TeacherName;
                        cell.ClassId = asgn.ClassId;
                        cell.ClassName = asgn.ClassName;
                        cell.SubjectName = asgn.SubjectName;
                        cell.SubjectColor = asgn.SubjectColor;
                        cell.ClassroomName = asgn.ClassroomName;
                        cell.GroupName = asgn.GroupName;
                        continue;
                    }
                }

                // Atama kaydı yoksa öğretmen ve sınıfı doğrudan eşleştir
                if (!string.IsNullOrWhiteSpace(cell.TeacherId))
                {
                    var t = data.Teachers.FirstOrDefault(x => x.Id == cell.TeacherId);
                    if (t != null) cell.TeacherName = t.Name;
                }
                else if (!string.IsNullOrWhiteSpace(cell.TeacherName))
                {
                    var t = data.Teachers.FirstOrDefault(x => 
                        string.Equals(x.Name, cell.TeacherName, StringComparison.OrdinalIgnoreCase));
                    if (t != null)
                    {
                        cell.TeacherId = t.Id;
                        cell.TeacherName = t.Name;
                    }
                }

                if (!string.IsNullOrWhiteSpace(cell.ClassId))
                {
                    var c = data.Classes.FirstOrDefault(x => x.Id == cell.ClassId);
                    if (c != null) cell.ClassName = c.Name;
                }
                else if (!string.IsNullOrWhiteSpace(cell.ClassName))
                {
                    var c = data.Classes.FirstOrDefault(x => 
                        string.Equals(x.Name, cell.ClassName, StringComparison.OrdinalIgnoreCase));
                    if (c != null)
                    {
                        cell.ClassId = c.Id;
                        cell.ClassName = c.Name;
                    }
                }
            }
        }

        // 3. KURSLAR (COURSES) SENKRONİZASYONU
        if (data.Courses != null)
        {
            foreach (var crs in data.Courses)
            {
                if (!string.IsNullOrWhiteSpace(crs.TeacherId))
                {
                    var t = data.Teachers.FirstOrDefault(x => x.Id == crs.TeacherId);
                    if (t != null) crs.TeacherName = t.Name;
                }
                else if (!string.IsNullOrWhiteSpace(crs.TeacherName))
                {
                    var t = data.Teachers.FirstOrDefault(x => 
                        string.Equals(x.Name, crs.TeacherName, StringComparison.OrdinalIgnoreCase));
                    if (t != null) crs.TeacherName = t.Name;
                }
            }
        }

        // 4. NÖBET ATAMALARI (DUTY ASSIGNMENTS) SENKRONİZASYONU
        if (data.DutyAssignments != null)
        {
            foreach (var duty in data.DutyAssignments)
            {
                if (!string.IsNullOrWhiteSpace(duty.TeacherId))
                {
                    var t = data.Teachers.FirstOrDefault(x => x.Id == duty.TeacherId);
                    if (t != null) duty.TeacherName = t.Name;
                }
                else if (!string.IsNullOrWhiteSpace(duty.TeacherName))
                {
                    var t = data.Teachers.FirstOrDefault(x => 
                        string.Equals(x.Name, duty.TeacherName, StringComparison.OrdinalIgnoreCase));
                    if (t != null)
                    {
                        duty.TeacherId = t.Id;
                        duty.TeacherName = t.Name;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Bir öğretmenin ismi veya branşı değiştiğinde tüm atamalara ve çizelgeye anında yansıtır.
    /// </summary>
    public static void RenameTeacher(TimetableData data, string teacherId, string oldName, string newName, string newBranch)
    {
        if (data == null) return;

        var t = data.Teachers.FirstOrDefault(x => x.Id == teacherId);
        if (t != null)
        {
            t.Name = newName;
            t.Branch = newBranch;
        }

        foreach (var a in data.Assignments.Where(a => a.TeacherId == teacherId || 
            (!string.IsNullOrEmpty(oldName) && string.Equals(a.TeacherName, oldName, StringComparison.OrdinalIgnoreCase))))
        {
            a.TeacherId = teacherId;
            a.TeacherName = newName;
        }

        if (data.Solution != null)
        {
            foreach (var cell in data.Solution.Where(c => c.TeacherId == teacherId || 
                (!string.IsNullOrEmpty(oldName) && string.Equals(c.TeacherName, oldName, StringComparison.OrdinalIgnoreCase))))
            {
                cell.TeacherId = teacherId;
                cell.TeacherName = newName;
            }
        }

        if (data.Courses != null)
        {
            foreach (var crs in data.Courses.Where(c => c.TeacherId == teacherId || 
                (!string.IsNullOrEmpty(oldName) && string.Equals(c.TeacherName, oldName, StringComparison.OrdinalIgnoreCase))))
            {
                crs.TeacherName = newName;
            }
        }

        if (data.DutyAssignments != null)
        {
            foreach (var duty in data.DutyAssignments.Where(d => d.TeacherId == teacherId || 
                (!string.IsNullOrEmpty(oldName) && string.Equals(d.TeacherName, oldName, StringComparison.OrdinalIgnoreCase))))
            {
                duty.TeacherId = teacherId;
                duty.TeacherName = newName;
            }
        }
    }

    /// <summary>
    /// Bir sınıfın ismi değiştiğinde tüm atamalara ve çizelgeye yansıtır.
    /// </summary>
    public static void RenameClass(TimetableData data, string classId, string oldName, string newName)
    {
        if (data == null) return;

        var cls = data.Classes.FirstOrDefault(x => x.Id == classId);
        if (cls != null) cls.Name = newName;

        foreach (var a in data.Assignments.Where(a => a.ClassId == classId || 
            (!string.IsNullOrEmpty(oldName) && string.Equals(a.ClassName, oldName, StringComparison.OrdinalIgnoreCase))))
        {
            a.ClassId = classId;
            a.ClassName = newName;
        }

        if (data.Solution != null)
        {
            foreach (var cell in data.Solution.Where(c => c.ClassId == classId || 
                (!string.IsNullOrEmpty(oldName) && string.Equals(c.ClassName, oldName, StringComparison.OrdinalIgnoreCase))))
            {
                cell.ClassId = classId;
                cell.ClassName = newName;
            }
        }

        if (data.Courses != null)
        {
            foreach (var crs in data.Courses.Where(c => 
                (!string.IsNullOrEmpty(oldName) && string.Equals(c.ClassOrGroupName, oldName, StringComparison.OrdinalIgnoreCase))))
            {
                crs.ClassOrGroupName = newName;
            }
        }
    }

    /// <summary>
    /// Bir dersin ismi veya rengi değiştiğinde tüm atamalara ve çizelgeye yansıtır.
    /// </summary>
    public static void RenameSubject(TimetableData data, string subjectId, string oldName, string newName, string colorHex)
    {
        if (data == null) return;

        var s = data.Subjects.FirstOrDefault(x => x.Id == subjectId);
        if (s != null)
        {
            s.Name = newName;
            s.ColorHex = colorHex;
        }

        foreach (var a in data.Assignments.Where(a => a.SubjectId == subjectId || 
            (!string.IsNullOrEmpty(oldName) && string.Equals(a.SubjectName, oldName, StringComparison.OrdinalIgnoreCase))))
        {
            a.SubjectId = subjectId;
            a.SubjectName = newName;
            a.SubjectColor = colorHex;
        }

        if (data.Solution != null)
        {
            foreach (var cell in data.Solution.Where(c => 
                (!string.IsNullOrEmpty(oldName) && string.Equals(c.SubjectName, oldName, StringComparison.OrdinalIgnoreCase))))
            {
                cell.SubjectName = newName;
                cell.SubjectColor = colorHex;
            }
        }
    }

    /// <summary>
    /// Bir dersliğin ismi değiştiğinde atamalara ve çizelgeye yansıtır.
    /// </summary>
    public static void RenameClassroom(TimetableData data, string roomId, string oldName, string newName)
    {
        if (data == null) return;

        var r = data.Classrooms.FirstOrDefault(x => x.Id == roomId);
        if (r != null) r.Name = newName;

        foreach (var a in data.Assignments.Where(a => a.ClassroomId == roomId || 
            (!string.IsNullOrEmpty(oldName) && string.Equals(a.ClassroomName, oldName, StringComparison.OrdinalIgnoreCase))))
        {
            a.ClassroomId = roomId;
            a.ClassroomName = newName;
        }

        if (data.Solution != null)
        {
            foreach (var cell in data.Solution.Where(c => 
                (!string.IsNullOrEmpty(oldName) && string.Equals(c.ClassroomName, oldName, StringComparison.OrdinalIgnoreCase))))
            {
                cell.ClassroomName = newName;
            }
        }
    }
}
