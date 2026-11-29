using ClosedXML.Excel;
using Dapper;
using GCTL.Core.ViewModels.AssessmentReport;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.AssessmentReport
{
    public class ActualAssessmentReportService : IActualAssessmentReportService
    {
        private readonly GCTL_ERP_DBContext _context;
        private readonly IDbConnection _dbConnection;

        public ActualAssessmentReportService(GCTL_ERP_DBContext context, IDbConnection dbConnection)
        {
            _context = context;
            _dbConnection = dbConnection;
        }

        private static (DateTime? from, DateTime? to) ParseDates(string? dateFromStr, string? dateToStr)
        {
            DateTime? from = null;
            DateTime? to = null;

            if (!string.IsNullOrWhiteSpace(dateFromStr))
            {
                if (DateTime.TryParseExact(dateFromStr.Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    from = d;
                else if (DateTime.TryParse(dateFromStr, out var d2))
                    from = d2;
            }

            if (!string.IsNullOrWhiteSpace(dateToStr))
            {
                if (DateTime.TryParseExact(dateToStr.Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    to = d;
                else if (DateTime.TryParse(dateToStr, out var d2))
                    to = d2;
            }

            return (from, to);
        }

        public async Task<ActualAssessmentReportResultVM> GetGridDataAsync(ActualAssessmentReportFilterVM filter)
        {
            int pageSize = filter.PageSize;
            if (pageSize <= 0)
            {
                pageSize = 1000000; // All records
            }

            var result = new ActualAssessmentReportResultVM
            {
                PageNumber = filter.PageNumber < 1 ? 1 : filter.PageNumber,
                PageSize = pageSize
            };

            var (dateFrom, dateTo) = ParseDates(filter.DateFrom, filter.DateTo);

            var parameters = new DynamicParameters();
            parameters.Add("@DateFrom", dateFrom);
            parameters.Add("@DateTo", dateTo);
            parameters.Add("@ModeOfShipment", string.IsNullOrWhiteSpace(filter.ModeOfShipment) ? null : filter.ModeOfShipment.Trim());
            parameters.Add("@TypeOfDoc", string.IsNullOrWhiteSpace(filter.TypeOfDoc) ? null : filter.TypeOfDoc.Trim());
            parameters.Add("@CustomerId", string.IsNullOrWhiteSpace(filter.CustomerId) ? null : filter.CustomerId.Trim());
            parameters.Add("@ImporterName", string.IsNullOrWhiteSpace(filter.ImporterName) ? null : filter.ImporterName.Trim());
            parameters.Add("@JobNo", string.IsNullOrWhiteSpace(filter.JobNo) ? null : filter.JobNo.Trim());
            parameters.Add("@SearchTerm", string.IsNullOrWhiteSpace(filter.SearchTerm) ? null : filter.SearchTerm.Trim());
            parameters.Add("@SelectedTCs", string.IsNullOrWhiteSpace(filter.SelectedTCs) ? null : filter.SelectedTCs.Trim());
            parameters.Add("@PageNumber", result.PageNumber);
            parameters.Add("@PageSize", result.PageSize);
            parameters.Add("@SortColumn", string.IsNullOrWhiteSpace(filter.SortColumn) ? "Date" : filter.SortColumn.Trim());
            parameters.Add("@SortOrder", string.IsNullOrWhiteSpace(filter.SortOrder) ? "DESC" : filter.SortOrder.Trim());
            parameters.Add("@IsExport", 0);

            using var multi = await _dbConnection.QueryMultipleAsync(
                "sp_ActualAssessmentReport",
                parameters,
                commandType: CommandType.StoredProcedure
            );

            result.Summary = (await multi.ReadFirstOrDefaultAsync<ActualAssessmentReportSummaryVM>()) ?? new ActualAssessmentReportSummaryVM();
            result.Items = (await multi.ReadAsync<ActualAssessmentReportItemVM>()).ToList();
            result.TotalCount = result.Summary.TotalRecords;

            return result;
        }

        public async Task<List<ActualAssessmentReportItemVM>> GetAllForExportAsync(ActualAssessmentReportFilterVM filter)
        {
            var (dateFrom, dateTo) = ParseDates(filter.DateFrom, filter.DateTo);

            var parameters = new DynamicParameters();
            parameters.Add("@DateFrom", dateFrom);
            parameters.Add("@DateTo", dateTo);
            parameters.Add("@ModeOfShipment", string.IsNullOrWhiteSpace(filter.ModeOfShipment) ? null : filter.ModeOfShipment.Trim());
            parameters.Add("@TypeOfDoc", string.IsNullOrWhiteSpace(filter.TypeOfDoc) ? null : filter.TypeOfDoc.Trim());
            parameters.Add("@CustomerId", string.IsNullOrWhiteSpace(filter.CustomerId) ? null : filter.CustomerId.Trim());
            parameters.Add("@ImporterName", string.IsNullOrWhiteSpace(filter.ImporterName) ? null : filter.ImporterName.Trim());
            parameters.Add("@JobNo", string.IsNullOrWhiteSpace(filter.JobNo) ? null : filter.JobNo.Trim());
            parameters.Add("@SearchTerm", string.IsNullOrWhiteSpace(filter.SearchTerm) ? null : filter.SearchTerm.Trim());
            parameters.Add("@SelectedTCs", string.IsNullOrWhiteSpace(filter.SelectedTCs) ? null : filter.SelectedTCs.Trim());
            parameters.Add("@PageNumber", 1);
            parameters.Add("@PageSize", 100000);
            parameters.Add("@SortColumn", string.IsNullOrWhiteSpace(filter.SortColumn) ? "Date" : filter.SortColumn.Trim());
            parameters.Add("@SortOrder", string.IsNullOrWhiteSpace(filter.SortOrder) ? "DESC" : filter.SortOrder.Trim());
            parameters.Add("@IsExport", 1);

            using var multi = await _dbConnection.QueryMultipleAsync(
                "sp_ActualAssessmentReport",
                parameters,
                commandType: CommandType.StoredProcedure
            );

            await multi.ReadFirstOrDefaultAsync<ActualAssessmentReportSummaryVM>(); // skip summary
            var list = (await multi.ReadAsync<ActualAssessmentReportItemVM>()).ToList();
            return list;
        }

        private byte[]? _logoBytes;
        private bool _logoLoaded;

        private byte[]? GetLogoBytes()
        {
            if (_logoLoaded) return _logoBytes;
            _logoLoaded = true;

            try
            {
                var candidatePaths = new List<string?>
                {
                    Path.Combine(AppContext.BaseDirectory, "wwwroot", "images", "fermosa-wX200.png"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "wwwroot", "images", "fermosa-wX200.png"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "UIs", "GCTL.UI.Core", "wwwroot", "images", "fermosa-wX200.png"),
                    Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "fermosa-wX200.png"),
                    Path.Combine(Directory.GetCurrentDirectory(), "..", "UIs", "GCTL.UI.Core", "wwwroot", "images", "fermosa-wX200.png"),
                    @"D:\GCTL\GCTL\Project\CNF\GCTL.Framework\UIs\GCTL.UI.Core\wwwroot\images\fermosa-wX200.png"
                };

                foreach (var path in candidatePaths)
                {
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        _logoBytes = File.ReadAllBytes(path);
                        break;
                    }
                }
            }
            catch
            {
                _logoBytes = null;
            }

            return _logoBytes;
        }

        private async Task<(string companyName, string address)> GetCompanyInfoAsync()
        {
            try
            {
                var comp = await _context.CoreCompanies.AsNoTracking().FirstOrDefaultAsync();
                if (comp != null)
                {
                    string addr = string.Join(", ", new[] { comp.Address1, comp.Address2, comp.City }.Where(x => !string.IsNullOrWhiteSpace(x)));
                    return (comp.CompanyName ?? "Formosa Logistics Limited", string.IsNullOrWhiteSpace(addr) ? "21, Hazaribagh, Dhaka-1209" : addr);
                }
            }
            catch
            {
                // fallback
            }

            return ("Formosa Logistics Limited", "21, Hazaribagh, Dhaka-1209");
        }

        #region QuestPDF Report Generation
        public async Task<byte[]> GeneratePdfReportAsync(ActualAssessmentReportFilterVM filter)
        {
            QuestPDF.Settings.License = LicenseType.Community;

            var items = await GetAllForExportAsync(filter);
            decimal grandTotalInvUSD = items.Sum(x => x.InvoiceValueUSD);
            decimal grandTotalAssessBDT = items.Sum(x => x.AssessableValueBDT);

            var customerGroups = items
                .GroupBy(x => string.IsNullOrWhiteSpace(x.CustomerName) ? "Unknown Customer" : x.CustomerName.Trim())
                .OrderBy(g => g.Key)
                .ToList();

            string dateRangeStr = !string.IsNullOrWhiteSpace(filter.DateFrom) && !string.IsNullOrWhiteSpace(filter.DateTo)
                ? $"{filter.DateFrom} - {filter.DateTo}" : "All Dates";

            var (compName, compAddress) = await GetCompanyInfoAsync();
            var logoBytes = GetLogoBytes();

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(12);
                    page.DefaultTextStyle(x => x.FontSize(7).FontFamily("Calibri"));

                    page.Header().Column(col =>
                    {
                        col.Item().Row(r =>
                        {
                            // Left: Logo
                            if (logoBytes != null && logoBytes.Length > 0)
                            {
                                r.ConstantItem(85).AlignLeft().AlignTop().Image(logoBytes).FitArea();
                            }
                            else
                            {
                                r.ConstantItem(85);
                            }

                            // Center: Dynamic Company Name, Branch/Address & Title
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().AlignCenter().Text(compName).FontSize(13).Bold().FontColor("#000000");
                                c.Item().AlignCenter().Text(compAddress).FontSize(8.5f).FontColor("#333333");
                                c.Item().AlignCenter().PaddingTop(2).Text("DATE WISE/JOB/INOVICE/CUSTOMER WISE ACTUAL ASSESSMENT REPORT").FontSize(10.5f).Bold().FontColor("#000000");
                                c.Item().AlignCenter().PaddingTop(1).Text($"Date Range : {dateRangeStr}").FontSize(7.5f).SemiBold().FontColor("#444444");
                            });

                            // Right spacer to keep title perfectly centered
                            r.ConstantItem(85);
                        });
                    });

                    page.Content().PaddingTop(4).Column(contentCol =>
                    {
                        if (customerGroups.Count == 0)
                        {
                            contentCol.Item().Padding(20).AlignCenter().Text("No assessment records found matching criteria.").FontSize(9).Italic();
                            return;
                        }

                        foreach (var group in customerGroups)
                        {
                            // Customer Group Heading (Clean, no border)
                            contentCol.Item().PaddingTop(6).PaddingBottom(2).Text($"Customer: {group.Key}").FontSize(8.5f).Bold().FontColor("#000000");

                            contentCol.Item().PaddingBottom(8).Table(table =>
                            {
                                table.ColumnsDefinition(cols =>
                                {
                                    cols.ConstantColumn(48);   // 1. Date
                                    cols.RelativeColumn(1.3f); // 2. Job No
                                    cols.RelativeColumn(1.2f); // 3. Customer Name
                                    cols.RelativeColumn(1.2f); // 4. Importer Name
                                    cols.RelativeColumn(0.9f); // 5. Mode of Shipment
                                    cols.ConstantColumn(40);   // 6. Type of Doc
                                    cols.RelativeColumn(1.0f); // 7. Inv No
                                    cols.ConstantColumn(58);   // 8. Inv Value USD
                                    cols.ConstantColumn(48);   // 9. BL Date
                                    cols.RelativeColumn(0.9f); // 10. Assessment No
                                    cols.ConstantColumn(55);   // 11. Rate BDT
                                    cols.ConstantColumn(68);   // 12. Value BDT
                                });

                                // Header: repeats automatically on every new page
                                table.Header(h =>
                                {
                                    // Column Headers (Center horizontal & vertical, matching body border perfectly)
                                    h.Cell().Element(HStyle).Text("Date");
                                    h.Cell().Element(HStyle).Text("Job No.");
                                    h.Cell().Element(HStyle).Text("Customer Name");
                                    h.Cell().Element(HStyle).Text("Importer Name");
                                    h.Cell().Element(HStyle).Text("Mode Of Shipment");
                                    h.Cell().Element(HStyle).Text("Type Of Doct.");
                                    h.Cell().Element(HStyle).Text("Inv. No.");
                                    h.Cell().Element(HStyle).Text("Inv. Value (USD)");
                                    h.Cell().Element(HStyle).Text("BL Date");
                                    h.Cell().Element(HStyle).Text("Assessment No.");
                                    h.Cell().Element(HStyle).Text("Assessment Rate (BDT)");
                                    h.Cell().Element(HStyle).Text("Assessment Value (BDT)");

                                    static IContainer HStyle(IContainer container) =>
                                        container.Border(0.5f).BorderColor("#cbd5e1").Padding(2.5f)
                                        .AlignCenter().AlignMiddle()
                                        .DefaultTextStyle(x => x.FontColor("#000000").Bold().FontSize(6.5f));
                                });

                                // Customer Rows
                                decimal subTotalUSD = 0;
                                decimal subTotalBDT = 0;

                                foreach (var it in group)
                                {
                                    subTotalUSD += it.InvoiceValueUSD;
                                    subTotalBDT += it.AssessableValueBDT;

                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignCenter().Text(it.DateFormatted);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignLeft().Text(it.JobNo);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignLeft().Text(it.CustomerName);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignLeft().Text(it.ImporterName);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignLeft().Text(it.ModeOfShipment);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignCenter().Text(it.TypeOfDoc);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignLeft().Text(it.InvoiceNo);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignRight().Text(it.InvoiceValueUSD > 0 ? it.InvoiceValueUSD.ToString("N2") : "-");
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignCenter().Text(it.BLDateFormatted);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignLeft().Text(it.AssessmentNo);
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignRight().Text(it.AssessableRateBDT > 0 ? it.AssessableRateBDT.ToString("N2") : "-");
                                    table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.2f).AlignRight().Text(it.AssessableValueBDT > 0 ? it.AssessableValueBDT.ToString("N2") : "-");
                                }

                                // Customer Subtotal Row (Clean, matching body border)
                                table.Cell().ColumnSpan(7).Border(0.5f).BorderColor("#cbd5e1").Padding(2.5f).AlignRight().Text($"Sub Total ({group.Key}):").Bold();
                                table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.5f).AlignRight().Text(subTotalUSD > 0 ? subTotalUSD.ToString("N2") : "-").Bold();
                                table.Cell().ColumnSpan(3).Border(0.5f).BorderColor("#cbd5e1").Padding(2.5f).Text("");
                                table.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(2.5f).AlignRight().Text(subTotalBDT > 0 ? subTotalBDT.ToString("N2") : "-").Bold();
                            });
                        }

                        // Report Grand Total Summary Table (Clean, matching body border)
                        contentCol.Item().PaddingTop(2).Table(totalTable =>
                        {
                            totalTable.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(48);
                                cols.RelativeColumn(1.3f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(1.2f);
                                cols.RelativeColumn(0.9f);
                                cols.ConstantColumn(40);
                                cols.RelativeColumn(1.0f);
                                cols.ConstantColumn(58);
                                cols.ConstantColumn(48);
                                cols.RelativeColumn(0.9f);
                                cols.ConstantColumn(55);
                                cols.ConstantColumn(68);
                            });

                            totalTable.Cell().ColumnSpan(7).Border(0.5f).BorderColor("#cbd5e1").Padding(3.5f).AlignRight().Text("Grand Total:").Bold().FontSize(7.5f);
                            totalTable.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(3.5f).AlignRight().Text(grandTotalInvUSD > 0 ? grandTotalInvUSD.ToString("N2") : "0.00").Bold().FontSize(7.5f);
                            totalTable.Cell().ColumnSpan(3).Border(0.5f).BorderColor("#cbd5e1").Padding(3.5f).Text("");
                            totalTable.Cell().Border(0.5f).BorderColor("#cbd5e1").Padding(3.5f).AlignRight().Text(grandTotalAssessBDT > 0 ? grandTotalAssessBDT.ToString("N2") : "0.00").Bold().FontSize(7.5f);
                        });
                    });

                    // Footer Matching Exact Uploaded Screenshot: Print Date: DD/MM/YYYY hh:mm tt | GCTL-Infosys | Page X of Y
                    page.Footer().Column(fCol =>
                    {
                        fCol.Item().PaddingBottom(2).LineHorizontal(0.5f).LineColor("#cbd5e1");
                        fCol.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"Print Date: {DateTime.Now:dd/MM/yyyy hh:mm tt}").FontSize(7f).FontColor("#64748b");
                            r.RelativeItem().AlignCenter().Text("GCTL-Infosys").FontSize(7f).FontColor("#64748b");
                            r.RelativeItem().AlignRight().Text(t =>
                            {
                                t.Span("Page ").FontSize(7f).FontColor("#64748b");
                                t.CurrentPageNumber().FontSize(7f).FontColor("#64748b");
                                t.Span(" of ").FontSize(7f).FontColor("#64748b");
                                t.TotalPages().FontSize(7f).FontColor("#64748b");
                            });
                        });
                    });
                });
            });

            return doc.GeneratePdf();
        }
        #endregion

        #region ClosedXML Excel Report Generation
        public async Task<byte[]> GenerateExcelReportAsync(ActualAssessmentReportFilterVM filter)
        {
            var items = await GetAllForExportAsync(filter);

            var customerGroups = items
                .GroupBy(x => string.IsNullOrWhiteSpace(x.CustomerName) ? "Unknown Customer" : x.CustomerName.Trim())
                .OrderBy(g => g.Key)
                .ToList();

            var (compName, compAddress) = await GetCompanyInfoAsync();
            string dateRangeStr = !string.IsNullOrWhiteSpace(filter.DateFrom) && !string.IsNullOrWhiteSpace(filter.DateTo)
                ? $"{filter.DateFrom} - {filter.DateTo}" : "All Dates";

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Assessment Report");

            // Company Logo (Top-Left)
            var logoBytes = GetLogoBytes();
            if (logoBytes != null && logoBytes.Length > 0)
            {
                try
                {
                    using var logoMs = new MemoryStream(logoBytes);
                    ws.AddPicture(logoMs, "CompanyLogo")
                        .MoveTo(ws.Cell(1, 1), 4, 4)
                        .Scale(0.35);
                }
                catch
                {
                    // Ignore if picture cannot be placed in worksheet
                }
            }

            // Title Header (Exact matches PDF)
            ws.Cell(1, 1).Value = compName;
            ws.Range(1, 1, 1, 12).Merge();
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 13;
            ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(2, 1).Value = compAddress;
            ws.Range(2, 1, 2, 12).Merge();
            ws.Cell(2, 1).Style.Font.FontSize = 9.5;
            ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(3, 1).Value = "DATE WISE/JOB/INOVICE/CUSTOMER WISE ACTUAL ASSESSMENT REPORT";
            ws.Range(3, 1, 3, 12).Merge();
            ws.Cell(3, 1).Style.Font.Bold = true;
            ws.Cell(3, 1).Style.Font.FontSize = 11;
            ws.Cell(3, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(4, 1).Value = $"Date Range : {dateRangeStr}";
            ws.Range(4, 1, 4, 12).Merge();
            ws.Cell(4, 1).Style.Font.FontSize = 9;
            ws.Cell(4, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            string[] headers = new[]
            {
                "Date", "Job No.", "Customer Name", "Importer Name", "Mode Of Shipment",
                "Type Of Document", "Invoice No.", "Invoice Value USD", "BL Date", "Assessment No.",
                "Assessment Rate (BDT)", "Assessment Value (BDT)"
            };

            // Table Column Headers (Rendered once at top of table)
            int row = 6;
            for (int col = 0; col < headers.Length; col++)
            {
                var cell = ws.Cell(row, col + 1);
                cell.Value = headers[col];
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontSize = 9.5;
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
            }

            decimal grandUSD = 0;
            decimal grandBDT = 0;

            // Customer Groups
            foreach (var group in customerGroups)
            {
                row++;
                // Customer Heading (Clean, no border)
                ws.Cell(row, 1).Value = $"Customer: {group.Key}";
                ws.Range(row, 1, row, 12).Merge();
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 1).Style.Font.FontSize = 9.5;

                decimal subUSD = 0;
                decimal subBDT = 0;

                foreach (var item in group)
                {
                    row++;
                    subUSD += item.InvoiceValueUSD;
                    subBDT += item.AssessableValueBDT;

                    ws.Cell(row, 1).SetValue(item.Date.HasValue ? item.Date.Value.ToString("dd/MM/yyyy") : "");
                    ws.Cell(row, 2).SetValue(item.JobNo);
                    ws.Cell(row, 3).SetValue(item.CustomerName);
                    ws.Cell(row, 4).SetValue(item.ImporterName);
                    ws.Cell(row, 5).SetValue(item.ModeOfShipment);
                    ws.Cell(row, 6).SetValue(item.TypeOfDoc);
                    ws.Cell(row, 7).SetValue(item.InvoiceNo);
                    ws.Cell(row, 8).SetValue(item.InvoiceValueUSD);
                    ws.Cell(row, 9).SetValue(item.BLDate.HasValue ? item.BLDate.Value.ToString("dd/MM/yyyy") : "");
                    ws.Cell(row, 10).SetValue(item.AssessmentNo);
                    ws.Cell(row, 11).SetValue(item.AssessableRateBDT);
                    ws.Cell(row, 12).SetValue(item.AssessableValueBDT);

                    ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Cell(row, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.00";
                    ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00";
                    ws.Cell(row, 12).Style.NumberFormat.Format = "#,##0.00";

                    for (int c = 1; c <= 12; c++)
                    {
                        ws.Cell(row, c).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                        ws.Cell(row, c).Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
                        ws.Cell(row, c).Style.Font.FontSize = 9;
                    }
                }

                // Subtotal Row for this Customer (Matching PDF)
                row++;
                ws.Cell(row, 1).Value = $"Sub Total ({group.Key}):";
                ws.Range(row, 1, row, 7).Merge();
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                ws.Cell(row, 8).SetValue(subUSD);
                ws.Cell(row, 8).Style.Font.Bold = true;
                ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.00";

                ws.Cell(row, 12).SetValue(subBDT);
                ws.Cell(row, 12).Style.Font.Bold = true;
                ws.Cell(row, 12).Style.NumberFormat.Format = "#,##0.00";

                for (int c = 1; c <= 12; c++)
                {
                    ws.Cell(row, c).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    ws.Cell(row, c).Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
                }

                grandUSD += subUSD;
                grandBDT += subBDT;

                // Blank row between customer groups like PDF
                row++;
            }

            // Grand Total Row (Matching PDF)
            row++;
            ws.Cell(row, 1).Value = "Grand Total:";
            ws.Range(row, 1, row, 7).Merge();
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            ws.Cell(row, 8).SetValue(grandUSD);
            ws.Cell(row, 8).Style.Font.Bold = true;
            ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.00";

            ws.Cell(row, 12).SetValue(grandBDT);
            ws.Cell(row, 12).Style.Font.Bold = true;
            ws.Cell(row, 12).Style.NumberFormat.Format = "#,##0.00";

            for (int c = 1; c <= 12; c++)
            {
                ws.Cell(row, c).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                ws.Cell(row, c).Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
            }

            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return ms.ToArray();
        }
        #endregion

        #region CSV Export Generation
        public async Task<byte[]> GenerateCsvReportAsync(ActualAssessmentReportFilterVM filter)
        {
            var items = await GetAllForExportAsync(filter);

            var customerGroups = items
                .GroupBy(x => string.IsNullOrWhiteSpace(x.CustomerName) ? "Unknown Customer" : x.CustomerName.Trim())
                .OrderBy(g => g.Key)
                .ToList();

            var (compName, compAddress) = await GetCompanyInfoAsync();
            string dateRangeStr = !string.IsNullOrWhiteSpace(filter.DateFrom) && !string.IsNullOrWhiteSpace(filter.DateTo)
                ? $"{filter.DateFrom} - {filter.DateTo}" : "All Dates";

            var sb = new StringBuilder();

            // Header Section Matching Excel & PDF
            sb.AppendLine($"\"{EscapeCsv(compName)}\"");
            sb.AppendLine($"\"{EscapeCsv(compAddress)}\"");
            sb.AppendLine("\"DATE WISE/JOB/INOVICE/CUSTOMER WISE ACTUAL ASSESSMENT REPORT\"");
            sb.AppendLine($"\"Date Range : {EscapeCsv(dateRangeStr)}\"");
            sb.AppendLine();

            // Table Column Headers (Rendered once at top)
            sb.AppendLine("\"Date\",\"Job No.\",\"Customer Name\",\"Importer Name\",\"Mode Of Shipment\",\"Type Of Document\",\"Invoice No.\",\"Invoice Value USD\",\"BL Date\",\"Assessment No.\",\"Assessment Rate (BDT)\",\"Assessment Value (BDT)\"");

            decimal grandUSD = 0;
            decimal grandBDT = 0;

            foreach (var group in customerGroups)
            {
                sb.AppendLine($"\"Customer: {EscapeCsv(group.Key)}\"");

                decimal subUSD = 0;
                decimal subBDT = 0;

                foreach (var item in group)
                {
                    subUSD += item.InvoiceValueUSD;
                    subBDT += item.AssessableValueBDT;

                    string usdStr = item.InvoiceValueUSD > 0 ? item.InvoiceValueUSD.ToString("N2") : "-";
                    string rateStr = item.AssessableRateBDT > 0 ? item.AssessableRateBDT.ToString("N2") : "-";
                    string bdtStr = item.AssessableValueBDT > 0 ? item.AssessableValueBDT.ToString("N2") : "-";

                    sb.AppendLine($"\"{EscapeCsv(item.DateFormatted)}\",\"{EscapeCsv(item.JobNo)}\",\"{EscapeCsv(item.CustomerName)}\",\"{EscapeCsv(item.ImporterName)}\",\"{EscapeCsv(item.ModeOfShipment)}\",\"{EscapeCsv(item.TypeOfDoc)}\",\"{EscapeCsv(item.InvoiceNo)}\",\"{usdStr}\",\"{EscapeCsv(item.BLDateFormatted)}\",\"{EscapeCsv(item.AssessmentNo)}\",\"{rateStr}\",\"{bdtStr}\"");
                }

                // Subtotal Row
                sb.AppendLine($"\"Sub Total ({EscapeCsv(group.Key)}):\",,,,,,\"{subUSD:N2}\",,,,\"{subBDT:N2}\"");
                sb.AppendLine();

                grandUSD += subUSD;
                grandBDT += subBDT;
            }

            // Grand Total Row
            sb.AppendLine($"\"Grand Total:\",,,,,,\"{grandUSD:N2}\",,,,\"{grandBDT:N2}\"");

            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        }

        private static string EscapeCsv(string? val)
        {
            if (string.IsNullOrEmpty(val)) return string.Empty;
            return val.Replace("\"", "\"\"");
        }
        #endregion
    }
}
