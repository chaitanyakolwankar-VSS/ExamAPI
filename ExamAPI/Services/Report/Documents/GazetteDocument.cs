using ExamAPI.Services.Common;
using ExamAPI.Models;
using ExamAPI.DTOs;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExamAPI.Services.Report.Documents
{
    /// <summary>
    /// The result sheet (gazette), A4 landscape. Kept tight so a page carries more students: hairline rules, small
    /// padding, one title line, each subject's heads on one line. Every page ends with the subject key, the
    /// abbreviations, the signature block (Entered by ... Principal, as on the old sheet) and the result date.
    /// </summary>
    public class GazetteDocument : IDocument
    {
        public GazetteReportDto Model { get; }
        public GazetteRequestDto Request { get; }

        /// <summary>Most students one page holds with the signature block (6 subjects per row, 2 rows each).</summary>
        public const int MaxStudentsPerPage = 6;

        /// <summary>The signatures every page ends with, left to right.</summary>
        public static readonly string[] Signatories = { "Entered by", "Read by", "Checked by", "Controller of Examination", "Principal" };

        const float Rule = 0.5f;          // table and divider lines
        const float BaseFont = 7.5f;
        const float SmallFont = 6.5f;
        const float BannerMaxHeight = 56; // about 22 mm: the banner is the sheet's letterhead
        const float LogoHeight = 30;

        public GazetteDocument(GazetteReportDto model, GazetteRequestDto request)
        {
            Model = model;
            Request = request;
        }

        public DocumentMetadata GetMetadata() => DocumentMetadata.Default;
        public DocumentSettings GetSettings() => DocumentSettings.Default;

        public void Compose(IDocumentContainer container)
        {
            container
                .Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.MarginHorizontal(14, Unit.Point);
                    page.MarginVertical(10, Unit.Point);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(BaseFont).FontFamily(Fonts.Arial).LineHeight(1.1f));

                    page.Header().Element(ComposeHeader);
                    page.Content().Element(ComposeContent);
                    page.Footer().Element(ComposeFooter);
                });
        }

        void ComposeHeader(IContainer container)
        {
            container.Column(column =>
            {
                // College Details banner as the header when present, else logo left of the name, else the name alone.
                column.Item().Element(c => BrandedHeader.Compose(c, Model.CollegeBanner, BannerMaxHeight, Model.CollegeLogo, LogoHeight, title =>
                    title.AlignCenter().Text(Model.CollegeName).FontSize(13).SemiBold()));

                // One title line instead of two rows: "Result Sheet: <program> - <semester> - <exam (kind)>".
                column.Item().PaddingTop(2).AlignCenter().Text(text =>
                {
                    text.Span("Result Sheet: ").FontSize(10).Bold();
                    text.Span($"{Model.ProgramName}  -  {Model.Semester}  -  {Model.ExamName}").FontSize(10).Bold();
                });

                column.Item().PaddingTop(3).LineHorizontal(Rule).LineColor(Colors.Black);
            });
        }

        void ComposeContent(IContainer container)
        {
            var studentsPerPage = Math.Clamp(Request.StudentsPerPage, 1, MaxStudentsPerPage);
            var subjectsPerRow = Math.Clamp(Request.SubjectsPerRow, 1, 6);
            var studentChunks = Model.Students.Chunk(studentsPerPage).ToList();

            container.PaddingVertical(3).Column(column =>
            {
                for (int chunkIndex = 0; chunkIndex < studentChunks.Count; chunkIndex++)
                {
                    var chunk = studentChunks[chunkIndex];

                    column.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2.3f); // Seat No / Name / ERN
                            for (int i = 0; i < subjectsPerRow; i++)
                            {
                                columns.RelativeColumn(2);
                            }
                            columns.RelativeColumn(0.85f); // Obt/Tot
                            columns.RelativeColumn(0.65f); // CG / CE
                            columns.RelativeColumn(0.7f); // SGPA
                            if (Model.ShowCgpi)
                            {
                                columns.RelativeColumn(0.8f); // CGPI
                            }
                            columns.RelativeColumn(0.8f); // Remark
                        });

                        table.Header(header =>
                        {
                            header.Cell().Element(HeaderCell).Text("Seat No / Name / ERN");
                            for (int i = 0; i < subjectsPerRow; i++)
                            {
                                header.Cell().Element(HeaderCell).Text("SubCode\nHead: Obt/Max\nC  G  GP  CG");
                            }
                            header.Cell().Element(HeaderCell).Text("Obt/Tot");
                            header.Cell().Element(HeaderCell).Text("CG\nCE");
                            header.Cell().Element(HeaderCell).Text("SGPA");
                            if (Model.ShowCgpi)
                            {
                                header.Cell().Element(HeaderCell).Text("CGPI");
                            }
                            header.Cell().Element(HeaderCell).Text("Remark");
                        });

                        foreach (var student in chunk)
                        {
                            var subjectRows = student.Subjects.Chunk(subjectsPerRow).ToList();
                            if (subjectRows.Count == 0)
                            {
                                subjectRows.Add(Array.Empty<SubjectMarksDto>());
                            }

                            uint rowSpan = (uint)subjectRows.Count;
                            var hasFailure = student.Subjects.Any(subject => string.Equals(subject.Grade, "F", StringComparison.OrdinalIgnoreCase));
                            var displayRemark = hasFailure && Request.NoRleForFail && string.Equals(student.Remark, "RLE", StringComparison.OrdinalIgnoreCase)
                                ? OverallRemarks.Fail
                                : student.Remark;
                            var sgpi = hasFailure && !Request.SgpiForFail ? "--" : FormatNumber(student.SGPI);
                            var cgpi = hasFailure && !Request.CgpiForFail ? "--" : FormatNumber(student.CGPI ?? 0);

                            for (var rowIndex = 0; rowIndex < subjectRows.Count; rowIndex++)
                            {
                                var subjectRow = subjectRows[rowIndex];
                                var isFirstRow = rowIndex == 0;

                                if (isFirstRow)
                                {
                                    table.Cell().RowSpan(rowSpan).Element(BodyCell).AlignMiddle().Column(c =>
                                    {
                                        c.Item().Text(student.SeatNo).Bold();
                                        c.Item().Text(student.StudentName).SemiBold();
                                        c.Item().Text(student.PRN).FontSize(SmallFont);
                                    });
                                }

                                foreach (var sub in subjectRow)
                                {
                                    table.Cell().Element(BodyCell).AlignCenter().Text(text =>
                                    {
                                        text.Line(sub.SubjectCode).Bold();
                                        // Heads side by side ("ESE 26/60  IA 23/40"); a third head wraps onto the next line.
                                        text.Line(string.Join("   ", sub.Heads.Select(head => $"{head.Head} {head.Marks}{head.Grace}/{FormatNumber(head.Max)}")));
                                        text.Span($"{FormatNumber(sub.Credits)}   {sub.Grade}{sub.Grace}   {sub.GradePoint}   {FormatNumber(sub.EarnedGradePoints)}").FontSize(SmallFont);
                                    });
                                }

                                for (var subjectIndex = subjectRow.Length; subjectIndex < subjectsPerRow; subjectIndex++)
                                {
                                    table.Cell().Element(BodyCell).Text(string.Empty);
                                }

                                if (isFirstRow)
                                {
                                    table.Cell().RowSpan(rowSpan).Element(BodyCell).AlignCenter().AlignMiddle().Text($"{FormatNumber(student.TotalObtained)}/{FormatNumber(student.TotalMax)}").Bold();
                                    table.Cell().RowSpan(rowSpan).Element(BodyCell).AlignCenter().AlignMiddle().Text($"{FormatNumber(student.CumulativeGrade ?? 0)}\n{FormatNumber(student.CreditsEarned)}").Bold();
                                    table.Cell().RowSpan(rowSpan).Element(BodyCell).AlignCenter().AlignMiddle().Text(sgpi).Bold();
                                    if (Model.ShowCgpi)
                                    {
                                        table.Cell().RowSpan(rowSpan).Element(BodyCell).AlignCenter().AlignMiddle().Text(cgpi).Bold();
                                    }
                                    table.Cell().RowSpan(rowSpan).Element(BodyCell).AlignCenter().AlignMiddle().Text(displayRemark).Bold();
                                }
                            }
                        }
                    });

                    if (chunkIndex < studentChunks.Count - 1)
                    {
                        column.Item().PageBreak();
                    }
                }
            });
        }

        static IContainer HeaderCell(IContainer cell) =>
            cell.Border(Rule).Background(Colors.Grey.Lighten4).PaddingVertical(2.5f).PaddingHorizontal(3)
                .AlignCenter().AlignMiddle().DefaultTextStyle(x => x.Bold().FontSize(SmallFont + 0.5f));

        static IContainer BodyCell(IContainer cell) =>
            cell.Border(Rule).PaddingVertical(2.5f).PaddingHorizontal(2.5f);

        private string FormatNumber(double value)
        {
            return Request.RoundNumber
                ? Math.Round(value, MidpointRounding.AwayFromZero).ToString()
                : value.ToString("0.##");
        }

        void ComposeFooter(IContainer container)
        {
            var distinctSubjects = Model.Students
                .SelectMany(s => s.Subjects)
                .GroupBy(s => s.SubjectCode)
                .Select(g => g.First())
                .InSubjectOrder(s => s.SortOrder, s => s.SubjectCode, s => s.SubjectName)
                .ToList();
            var subjectText = string.Join("  |  ", distinctSubjects.Select(s => $"{s.SubjectCode}: {s.SubjectName ?? "-"}"));

            var abbrText = "C: Credits  |  G: Grade  |  GP: Grade Point  |  CG: Credits x Grade Point  |  CE: Credits Earned  |  SGPA: Semester Grade Point Average  |  CGPI: Cumulative Grade Point Index  |  --: Not Applicable  |  F: Fail  |  AB: Absent";
            if (Model.SymbolLegend.Count > 0) abbrText += "  |  " + string.Join("  |  ", Model.SymbolLegend);

            container.Column(column =>
            {
                // Signature block first (owner, 2026-12-01): room to sign above each line, the role printed under it;
                // the subject key and abbreviations go below it at the foot of the page.
                column.Item().PaddingTop(30).Row(row =>
                {
                    for (int i = 0; i < Signatories.Length; i++)
                    {
                        if (i > 0) row.ConstantItem(18);
                        var label = Signatories[i];
                        row.RelativeItem().Column(sign =>
                        {
                            sign.Item().LineHorizontal(Rule).LineColor(Colors.Black);
                            sign.Item().PaddingTop(1).AlignCenter().Text(label).FontSize(BaseFont).SemiBold();
                        });
                    }
                });

                column.Item().PaddingTop(6).LineHorizontal(Rule).LineColor(Colors.Black);
                column.Item().PaddingTop(2).Text(text =>
                {
                    text.Span("Subjects: ").Bold().FontSize(SmallFont);
                    text.Span(subjectText).FontSize(SmallFont);
                });
                column.Item().PaddingTop(1).Text(text =>
                {
                    text.Span("Abbreviations: ").Bold().FontSize(SmallFont);
                    text.Span(abbrText).FontSize(SmallFont);
                });

                column.Item().PaddingTop(2).Row(row =>
                {
                    row.RelativeItem().Text($"Result Date: {Model.ResultDate:dd/MM/yyyy}").FontSize(SmallFont);
                    row.RelativeItem().AlignRight().Text(x =>
                    {
                        x.Span("Page ").FontSize(SmallFont);
                        x.CurrentPageNumber().FontSize(SmallFont);
                        x.Span(" of ").FontSize(SmallFont);
                        x.TotalPages().FontSize(SmallFont);
                    });
                });
            });
        }
    }
}
