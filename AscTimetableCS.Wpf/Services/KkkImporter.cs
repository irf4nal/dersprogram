using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using AscTimetableCS.Core.Models;

namespace AscTimetableCS.Wpf.Services;

public static class KkkImporter
{
    private static readonly Dictionary<string, (string Code, string Color)> SubjCatalog = new()
    {
        ["Matematik"] = ("MAT", "#2980B9"),
        ["Türkçe"] = ("TÜRK", "#C0392B"),
        ["Fen Bilimleri"] = ("FEN", "#27AE60"),
        ["Sosyal Bilgiler"] = ("SOS", "#D35400"),
        ["T.C. İnkılap Tarihi ve Atatürkçülük"] = ("İNK", "#E67E22"),
        ["Yabancı Dil"] = ("YDİL", "#F39C12"),
        ["Din Kültürü ve Ahlak Bilgisi"] = ("DİN", "#16A085"),
        ["Görsel Sanatlar"] = ("GÖR", "#8E44AD"),
        ["Müzik"] = ("MÜZ", "#E91E63"),
        ["Beden Eğitimi ve Spor"] = ("BED", "#2C3E50"),
        ["Bilişim Teknolojileri ve Yazılım"] = ("BİL", "#00BCD4"),
        ["Spor ve Fiziki Etkinlikler"] = ("SPOR", "#1ABC9C"),
        ["Rehberlik ve Yönlendirme"] = ("REH", "#7F8C8D"),
        ["Ahlak ve Vatandaşlık Eğitimi"] = ("AHLAK", "#9B59B6"),
        ["Matematik Uygulamaları"] = ("MAT UYG", "#3498DB"),
        ["Teknoloji ve Tasarım"] = ("TEK", "#795548"),
        ["Hukuk ve Adalet"] = ("HUK", "#607D8B")
    };

    private static readonly Dictionary<int, string> SubjIndexToName = new()
    {
        [1] = "Matematik",
        [2] = "Türkçe",
        [3] = "Türkçe",
        [4] = "Fen Bilimleri",
        [5] = "Sosyal Bilgiler",
        [6] = "T.C. İnkılap Tarihi ve Atatürkçülük",
        [7] = "Yabancı Dil",
        [8] = "Yabancı Dil",
        [9] = "Din Kültürü ve Ahlak Bilgisi",
        [10] = "Görsel Sanatlar",
        [11] = "Müzik",
        [12] = "Beden Eğitimi ve Spor",
        [13] = "Bilişim Teknolojileri ve Yazılım",
        [14] = "Spor ve Fiziki Etkinlikler",
        [15] = "Rehberlik ve Yönlendirme",
        [16] = "Ahlak ve Vatandaşlık Eğitimi",
        [17] = "Matematik Uygulamaları",
        [18] = "Teknoloji ve Tasarım",
        [19] = "Yabancı Dil",
        [20] = "Yabancı Dil",
        [24] = "Hukuk ve Adalet"
    };

    public static TimetableData ImportFromFile(string filePath)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var enc = Encoding.GetEncoding("windows-1254");

        byte[] rawBytes = File.ReadAllBytes(filePath);
        byte[] data;

        // Check if zlib compressed (starts with 0x78)
        if (rawBytes.Length > 2 && rawBytes[0] == 0x78 && (rawBytes[1] == 0xDA || rawBytes[1] == 0x9C || rawBytes[1] == 0x01))
        {
            using var ms = new MemoryStream(rawBytes);
            using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            zlib.CopyTo(outMs);
            data = outMs.ToArray();
        }
        else
        {
            data = rawBytes;
        }

        var timetable = new TimetableData
        {
            SchoolName = "T.C. KAPAKLI KAYMAKAMLIĞI YANIKAĞIL ORTAOKULU",
            AcademicYear = "2024-2025",
            Constraints = new TimetableConstraints
            {
                DaysPerWeek = 5,
                HoursPerDay = 7,
                MaxConsecutiveGaps = 1,
                MaxTotalGapsPerDay = 2,
                SpreadLessonsOverDays = true,
                SolverTimeoutSeconds = 30
            }
        };

        // Extract school name if present
        try
        {
            int nameLen = data[0];
            if (nameLen > 5 && nameLen < 100)
            {
                string sName = enc.GetString(data, 1, nameLen).Trim();
                if (sName.Contains("KAYMAKAMLIĞI") || sName.Contains("ORTAOKULU"))
                {
                    timetable.SchoolName = sName;
                }
            }
        }
        catch { }

        // 1. Subjects
        var subjectDict = new Dictionary<string, Subject>();
        foreach (var (sName, meta) in SubjCatalog)
        {
            var subj = new Subject
            {
                Name = sName,
                ShortCode = meta.Code,
                ColorHex = meta.Color
            };
            subjectDict[sName] = subj;
            timetable.Subjects.Add(subj);
        }

        // 2. Classes (7 classes at offset 12801, step 1364)
        var classDict = new Dictionary<string, (SchoolClass Cls, int Offset)>();
        for (int i = 0; i < 7; i++)
        {
            int p = 12801 + i * 1364;
            if (p + 10 >= data.Length) break;
            int len = data[p];
            string cName = enc.GetString(data, p + 1, len).Trim();
            int grade = 5;
            if (cName.Contains('/')) int.TryParse(cName.Split('/')[0], out grade);

            var cls = new SchoolClass
            {
                Name = cName,
                ShortCode = cName,
                GradeLevel = grade,
                ColorHex = "#34495E"
            };
            classDict[cName] = (cls, p);
            timetable.Classes.Add(cls);
        }

        // 3. Teachers (7 teachers at offset 22349, step 7060)
        var teacherDict = new Dictionary<string, (Teacher Tch, int Offset)>();
        string[] tColors = ["#2980B9", "#C0392B", "#2C3E50", "#D35400", "#27AE60", "#8E44AD", "#F39C12"];

        for (int i = 0; i < 7; i++)
        {
            int p = 22349 + i * 7060;
            if (p + 100 >= data.Length) break;
            int len = data[p];
            string tName = enc.GetString(data, p + 1, len).Trim();
            if (tName.Contains("RFAN")) tName = "İRFAN ALAN";
            else if (tName.Contains("HALL")) tName = "HALİL ŞEN";
            else if (tName.Contains("GRSEL")) tName = "GÜRSEL KÖKKISA";

            int branchLen = data[p + 44];
            string branch = branchLen < 30 ? enc.GetString(data, p + 45, branchLen).Trim() : "";

            string code = tName.Length >= 3 ? tName[..3] : tName;
            if (tName == "İRFAN ALAN") code = "İRF";
            else if (tName == "HALİL ŞEN") code = "HŞEN";
            else if (tName == "GÜRSEL KÖKKISA") code = "GÜR";
            else if (tName == "ANIL SAV") code = "ANIL";
            else if (tName == "AHMET UZAN") code = "AHM";
            else if (tName == "SEVCAN CAN") code = "SEV";
            else if (tName == "HATİCE TUBA KARACA") code = "HTC";

            var tch = new Teacher
            {
                Name = tName,
                ShortCode = code,
                Branch = branch,
                ColorHex = tColors[i % tColors.Length],
                MaxHoursPerDay = 7
            };
            teacherDict[tName] = (tch, p);
            timetable.Teachers.Add(tch);
        }

        // 4. Extract Grids
        var classGrid = new Dictionary<string, Dictionary<(int Day, int Hour), int>>();
        foreach (var (cName, (cls, p)) in classDict)
        {
            var grid = new Dictionary<(int, int), int>();
            for (int d = 0; d < 5; d++)
            {
                for (int h = 0; h < 7; h++)
                {
                    int off = p + 199 + (d * 18 + h) * 4;
                    int code = BitConverter.ToInt32(data, off);
                    grid[(d, h)] = code;
                }
            }
            classGrid[cName] = grid;
        }

        var teacherGrid = new Dictionary<string, Dictionary<(int Day, int Hour), int>>();
        foreach (var (tName, (tch, p)) in teacherDict)
        {
            var grid = new Dictionary<(int, int), int>();
            for (int d = 0; d < 5; d++)
            {
                for (int h = 0; h < 7; h++)
                {
                    int off = p + 559 + (d * 18 + h) * 4;
                    int code = data[off];
                    grid[(d, h)] = code;
                }
            }
            teacherGrid[tName] = grid;
        }

        // 5. Block metadata lookup
        var codeToMeta = new Dictionary<int, int>();
        for (int i = 0; i < 58; i++)
        {
            int p = 74208 + i * 2764;
            if (p + 310 > data.Length) break;
            int c296 = BitConverter.ToInt32(data, p + 296);
            int c300 = BitConverter.ToInt32(data, p + 300);
            int sIdx = BitConverter.ToInt32(data, p + 304);
            codeToMeta[c296] = sIdx;
            codeToMeta[c300] = sIdx;
        }

        // 6. Generate Assignments
        var activeCodes = new HashSet<int>();
        foreach (var (_, cg) in classGrid)
        {
            foreach (var (_, code) in cg)
            {
                if (code > 0) activeCodes.Add(code);
            }
        }

        var codeToAssignment = new Dictionary<int, LessonAssignment>();

        foreach (int code in activeCodes.OrderBy(c => c))
        {
            // Class
            string? cName = classGrid.FirstOrDefault(kv => kv.Value.Values.Contains(code)).Key;
            if (cName == null) continue;

            // Teacher
            string? tName = teacherGrid.FirstOrDefault(kv => kv.Value.Values.Contains(code)).Key;
            if (tName == null) continue;

            var slots = classGrid[cName].Where(kv => kv.Value == code).Select(kv => kv.Key).ToList();
            int hrs = slots.Count;
            if (hrs == 0) continue;

            // Subject determination
            string? sName = null;
            if (codeToMeta.TryGetValue(code, out int sIdx) && SubjIndexToName.TryGetValue(sIdx, out string? foundName))
            {
                sName = foundName;
            }

            if (code == 46) sName = "Bilişim Teknolojileri ve Yazılım";
            else if (code is 57 or 58 or 59) sName = "Yabancı Dil";

            if (sName == null || !subjectDict.ContainsKey(sName))
            {
                string tBranch = teacherDict[tName].Tch.Branch;
                if (tBranch.Contains("Matematik")) sName = "Matematik";
                else if (tBranch.Contains("Türkçe")) sName = "Türkçe";
                else if (tBranch.Contains("Fen")) sName = "Fen Bilimleri";
                else if (tBranch.Contains("Sosyal")) sName = "Sosyal Bilgiler";
                else if (tBranch.Contains("İngilizce") || tBranch.Contains("Yabancı")) sName = "Yabancı Dil";
                else if (tBranch.Contains("Beden")) sName = "Beden Eğitimi ve Spor";
                else sName = "Rehberlik ve Yönlendirme";
            }

            var subj = subjectDict[sName];
            var tch = teacherDict[tName].Tch;
            var cls = classDict[cName].Cls;

            // Block distribution
            var dayCounts = slots.GroupBy(s => s.Day).Select(g => g.Count()).OrderByDescending(c => c);
            string distStr = string.Join("+", dayCounts);

            var asgn = new LessonAssignment
            {
                TeacherId = tch.Id,
                TeacherName = tch.Name,
                ClassId = cls.Id,
                ClassName = cls.Name,
                SubjectId = subj.Id,
                SubjectName = subj.Name,
                SubjectColor = subj.ColorHex,
                TotalHours = hrs,
                BlockDistribution = distStr
            };

            timetable.Assignments.Add(asgn);
            codeToAssignment[code] = asgn;
        }

        // 7. Generate Existing Solution Cells
        foreach (var (cName, (cls, _)) in classDict)
        {
            for (int d = 0; d < 5; d++)
            {
                for (int h = 0; h < 7; h++)
                {
                    int code = classGrid[cName][(d, h)];
                    if (code > 0 && codeToAssignment.TryGetValue(code, out var asgn))
                    {
                        timetable.Solution.Add(new ScheduleCell
                        {
                            Day = d,
                            Hour = h,
                            AssignmentId = asgn.Id,
                            TeacherId = asgn.TeacherId,
                            TeacherName = asgn.TeacherName,
                            ClassId = asgn.ClassId,
                            ClassName = asgn.ClassName,
                            SubjectName = asgn.SubjectName,
                            SubjectColor = asgn.SubjectColor,
                            IsLocked = false
                        });
                    }
                }
            }
        }

        return timetable;
    }
}
