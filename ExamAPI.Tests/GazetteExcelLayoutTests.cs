using ClosedXML.Excel;
using ExamAPI.DTOs;
using ExamAPI.Services.Report;
using ExamAPI.Services.Report.Documents;

namespace ExamAPI.Tests;

/// <summary>The Excel gazette follows the approved PDF layout: banner header, one title row, and per page
/// students, then signatures, then the Subjects and Abbreviations legends.</summary>
public sealed class GazetteExcelLayoutTests
{
    private static GazetteReportDto Report(int students, byte[]? banner)
    {
        var dto = new GazetteReportDto
        {
            CollegeName = "Viva College",
            CollegeBanner = banner,
            ProgramName = "B.Pharm",
            Semester = "Semester 6",
            ExamName = "December 2026 (Regular)",
            ResultDate = new DateTime(2026, 12, 1),
        };
        for (var i = 0; i < students; i++)
        {
            var s = new StudentResultSummaryDto { SeatNo = (100 + i).ToString(), StudentName = $"Student {i}", PRN = "P" + i, Remark = "Pass" };
            var sub = new SubjectMarksDto { SubjectCode = "SUB1", SubjectName = "Subject One", Credits = 2, Grade = "A" };
            sub.Heads.Add(new HeadMarksDto { Head = "ESE", Max = 60, Marks = "40" });
            s.Subjects.Add(sub);
            dto.Students.Add(s);
        }
        return dto;
    }

    private static IXLWorksheet Sheet(GazetteReportDto dto, int perPage)
    {
        var bytes = ReportService.BuildGazetteExcel(dto, new GazetteRequestDto { StudentsPerPage = perPage, SubjectsPerRow = 4 });
        return new XLWorkbook(new MemoryStream(bytes)).Worksheet("Gazette");
    }

    private static List<int> RowsStarting(IXLWorksheet ws, string prefix) =>
        ws.RowsUsed().Where(r => r.Cell(1).GetString().StartsWith(prefix, StringComparison.Ordinal)).Select(r => r.RowNumber()).ToList();

    [Fact]
    public void Banner_is_inserted_and_the_college_name_row_is_dropped()
    {
        var ws = Sheet(Report(2, UploadsTests.Png), 6);
        Assert.Single(ws.Pictures);
        Assert.Equal("", ws.Cell(1, 1).GetString());
        Assert.StartsWith("Result Sheet: B.Pharm  -  Semester 6  -  December 2026 (Regular)", ws.Cell(2, 1).GetString());
    }

    [Fact]
    public void Without_a_banner_the_college_name_is_printed()
    {
        var ws = Sheet(Report(2, null), 6);
        Assert.Empty(ws.Pictures);
        Assert.Equal("Viva College", ws.Cell(1, 1).GetString());
    }

    [Fact]
    public void Each_page_ends_students_then_signatures_then_subjects_then_abbreviations()
    {
        var ws = Sheet(Report(8, UploadsTests.Png), 6); // 6 + 2 -> two page chunks

        var lastStudent = RowsStarting(ws, "Student ");
        var signs = RowsStarting(ws, GazetteDocument.Signatories[0]);
        var subjects = RowsStarting(ws, "Subjects:");
        var abbr = RowsStarting(ws, "Abbreviations:");

        Assert.Equal(2, signs.Count);
        Assert.Equal(2, subjects.Count);
        Assert.Equal(2, abbr.Count);
        Assert.Single(ws.PageSetup.RowBreaks);

        for (var page = 0; page < 2; page++)
        {
            var students = lastStudent.Where(r => r < signs[page] && (page == 0 || r > abbr[0])).ToList();
            Assert.NotEmpty(students);
            Assert.True(students.Max() < signs[page]);
            Assert.True(signs[page] < subjects[page]);
            Assert.True(subjects[page] < abbr[page]);
            // every signatory label sits on the signature row
            foreach (var label in GazetteDocument.Signatories)
                Assert.Contains(ws.Row(signs[page]).Cells().Select(c => c.GetString()), t => t == label);
        }
        Assert.Equal(abbr[0], ws.PageSetup.RowBreaks.Single());
    }
}
