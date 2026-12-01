using System.Text.RegularExpressions;
using ExamAPI.DTOs;
using ExamAPI.Services.Common;
using ExamAPI.Services.Report.Documents;
using QuestPDF.Fluent;

namespace ExamAPI.Tests;

/// <summary>
/// The gazette page must hold its students plus the signature block: a class shaped like the live ECE Sem III sheet
/// (11 subjects, two heads each, a long abbreviation line) lays out at exactly ceil(students / per page) pages.
/// Set GAZETTE_SAMPLE_DIR to also write the PDFs for a visual check.
/// </summary>
public sealed class GazetteLayoutTests
{
    public GazetteLayoutTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    private static readonly (string Code, string Name, (string Head, int Max)[] Heads, double Credits)[] Subjects =
    {
        ("ECEPCC301", "Engineering Mathematics for Electrical Circuits", new[] { ("ESE", 60), ("IA", 40) }, 2),
        ("ECEPCC301 T", "Engineering Mathematics for Electrical Circuits TW", new[] { ("TW", 25) }, 1),
        ("ECEPCC302", "Electrical Machines - I", new[] { ("ESE", 60), ("IA", 40) }, 3),
        ("ECEPCC303", "Electronics Engineering", new[] { ("ESE", 60), ("IA", 40) }, 3),
        ("ECEPCC304", "Measurements and Measuring Instruments", new[] { ("ESE", 60), ("IA", 40) }, 3),
        ("ECEPCL302", "Electrical Machines and Measurements Lab", new[] { ("PR OR", 25), ("TW", 25) }, 1),
        ("ECEPCL303", "Electronics Engineering Lab", new[] { ("PR OR", 25), ("TW", 25) }, 1),
        ("CEPL301", "Mini Project", new[] { ("PR OR", 25), ("TW", 50) }, 2),
        ("HSL301", "Entrepreneurship Development", new[] { ("TW", 50) }, 2),
        ("VECL301", "Environmental Science", new[] { ("TW", 50) }, 2),
        ("ECEOE3013", "Web Designing OE", new[] { ("PR OR", 30), ("TW", 20) }, 2),
    };

    private static GazetteReportDto Class(int students)
    {
        var random = new Random(7);
        var dto = new GazetteReportDto
        {
            CollegeName = "VIVA Institute of Technology",
            ProgramName = "Electrical & Computer Engineering",
            Semester = "Semester 3",
            ExamName = ExamTypeKeys.NameWithKind("December 2026", "Regular", false),
            ResultDate = new DateTime(2026, 12, 1),
            SymbolLegend = { "/: Female", "*: O.5045 Grace" },
            CollegeBanner = Banner(),
        };
        for (var i = 0; i < students; i++)
        {
            var s = new StudentResultSummaryDto
            {
                SeatNo = (3264001 + i).ToString(),
                StudentName = (i % 3 == 0 ? "/" : "") + "PRAJAPATI NIKHIL RAMRATAN SEEMA",
                PRN = "MU0341120250233326",
                Remark = i % 2 == 0 ? "Pass" : "Fail",
                SGPI = 7.27,
            };
            foreach (var (code, name, heads, credits) in Subjects)
            {
                var sub = new SubjectMarksDto { SubjectCode = code, SubjectName = name, Credits = credits, Grade = "B", GradePoint = 8 };
                foreach (var (head, max) in heads)
                    sub.Heads.Add(new HeadMarksDto { Head = head, Max = max, Marks = i % 4 == 1 && head == "PR OR" ? "AB" : random.Next(max / 3, max).ToString(), Grace = i == 5 && head == "ESE" ? "*" : "" });
                s.Subjects.Add(sub);
            }
            s.TotalObtained = 499; s.TotalMax = 750; s.CumulativeGrade = 160; s.CreditsEarned = 22;
            dto.Students.Add(s);
        }
        return dto;
    }

    /// <summary>A wide letterhead like the live college banner (738 x 159 px), drawn with QuestPDF.</summary>
    private static byte[] Banner() =>
        Document.Create(c => c.Page(p => { p.Size(738, 159, QuestPDF.Infrastructure.Unit.Point); p.Content().Background("#1f3a93").AlignCenter().AlignMiddle().Text("COLLEGE BANNER").FontSize(48).FontColor("#ffffff"); }))
            .GenerateImages().First();

    private static int Pages(byte[] pdf) =>
        Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Type\s*/Page[^s]").Count;

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Each_page_holds_its_students_and_the_signature_block(int perPage)
    {
        var request = new GazetteRequestDto { StudentsPerPage = perPage, SubjectsPerRow = 6 };
        var pdf = new GazetteDocument(Class(72), request).GeneratePdf();

        var dir = Environment.GetEnvironmentVariable("GAZETTE_SAMPLE_DIR");
        if (!string.IsNullOrEmpty(dir)) File.WriteAllBytes(Path.Combine(dir, $"gazette-{perPage}-per-page.pdf"), pdf);

        Assert.Equal((int)Math.Ceiling(72 / (double)perPage), Pages(pdf));
    }

    [Theory]
    [InlineData("December 2026", "Regular", false, "December 2026 (Regular)")]
    [InlineData("May 2026", "A.T.K.T", false, "May 2026 (A.T.K.T)")]
    [InlineData("May 2026", "KT", false, "May 2026 (A.T.K.T)")]
    [InlineData("May 2026", "Re-Exam", false, "May 2026 (Re-Exam)")]
    [InlineData("May 2026 Reval", "Regular", true, "May 2026 Reval (Revaluation)")]
    [InlineData("May 2026 ATKT", "ATKT", false, "May 2026 ATKT")]
    [InlineData("Dec 2026", null, false, "Dec 2026 (Regular)")]
    public void Exam_name_says_which_kind_of_exam_it_is(string name, string? type, bool reval, string expected)
        => Assert.Equal(expected, ExamTypeKeys.NameWithKind(name, type, reval));
}
