using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Dapper;
using GCTL.Core.Data;
using GCTL.Core.ViewModels.PaymentReceiveReport;
using GCTL.Data.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GCTL.Service.PaymentReceiveReport
{
    public class PaymentReceiveReportService : IPaymentReceiveReportService
    {
        private readonly IRepository<CoreCompany> _companyRepo;
        private readonly IWebHostEnvironment? _env;
        private readonly string? _connectionString;
        private byte[]? _logoBytes;
        private bool _logoLoaded;
        private readonly object _logoLock = new();
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan DataCacheDuration = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan FileCacheDuration = TimeSpan.FromMinutes(1);

        public PaymentReceiveReportService(
            IRepository<CoreCompany> companyRepo,
            IConfiguration configuration,
            IWebHostEnvironment? env = null,
            Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _cache = cache;
            _companyRepo = companyRepo;
            _env = env;
            _connectionString = configuration.GetConnectionString("connection")
                                ?? configuration.GetConnectionString("DefaultConnection");
        }

        public async Task<PaymentReceiveReportViewModel> GetFilterOptionsAsync()
        {
            var vm = new PaymentReceiveReportViewModel();
            using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            // Customer Types
            var customerTypes = new List<SelectListItem>
            {
                new SelectListItem { Value = "", Text = "All Customer Types" },
                new SelectListItem { Value = "1", Text = "In House" },
                new SelectListItem { Value = "0", Text = "General" }
            };

            //var dbCustomerTypes = (await connection.QueryAsync<(string Value, string Text)>(
            //    "SELECT CustomerTypeID AS Value, CustomerType AS Text FROM Sales_Def_CustomerType WHERE CustomerType IS NOT NULL ORDER BY CustomerType"
            //)).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList();

            //foreach (var ct in dbCustomerTypes)
            //{
            //    if (!customerTypes.Any(x => string.Equals(x.Text, ct.Text, StringComparison.OrdinalIgnoreCase)))
            //    {
            //        customerTypes.Add(ct);
            //    }
            //}
            vm.CustomerTypes = customerTypes;

            // Districts
            var districts = (await connection.QueryAsync<(string Value, string Text)>(
                "SELECT District AS Value, District AS Text FROM HRM_Def_District WHERE District IS NOT NULL ORDER BY District"
            )).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList();
            districts.Insert(0, new SelectListItem { Value = "", Text = "All Districts" });
            vm.Districts = districts;

            // Thanas (unused in UI filter, kept empty for ViewModel compatibility)
            vm.Thanas = new List<SelectListItem>();

            // Employees
            var employees = (await connection.QueryAsync<(string Value, string Text)>(
                "SELECT EmployeeID AS Value, RTRIM(LTRIM(ISNULL(FirstName, '') + ' ' + ISNULL(LastName, ''))) AS Text FROM HRM_Employee WHERE FirstName IS NOT NULL ORDER BY FirstName"
            )).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList();
            employees.Insert(0, new SelectListItem { Value = "", Text = "All Employees" });
            vm.Employees = employees;

            // Payment Types
            var paymentTypes = (await connection.QueryAsync<(string Value, string Text)>(
                "SELECT PaymentTypeID AS Value, PaymentType AS Text FROM Sales_Def_PaymentType WHERE PaymentType IS NOT NULL ORDER BY PaymentType"
            )).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList();
            paymentTypes.Insert(0, new SelectListItem { Value = "", Text = "All Payment Types" });
            vm.PaymentTypes = paymentTypes;

            // Payment Modes
            var paymentModes = (await connection.QueryAsync<(string Value, string Text)>(
                "SELECT PaymentModeID AS Value, PaymentModeName AS Text FROM Sales_Def_PaymentMode WHERE PaymentModeName IS NOT NULL ORDER BY PaymentModeName"
            )).Select(x => new SelectListItem { Value = x.Value, Text = x.Text }).ToList();
            paymentModes.Insert(0, new SelectListItem { Value = "", Text = "All Payment Modes" });
            vm.PaymentModes = paymentModes;

            // Payment Statuses
            vm.PaymentStatuses = new List<SelectListItem>
            {
                new SelectListItem { Value = "", Text = "All Statuses" },
                new SelectListItem { Value = "Approved", Text = "Approved" },
                new SelectListItem { Value = "Pending", Text = "Pending" }
            };

            return vm;
        }

        public async Task<(List<PaymentReceiveReportItemDTO> Items, PaymentReceiveReportSummaryDTO Summary)> GetGridDataAsync(PaymentReceiveReportFilter filter)
        {
            static string? Clean(string? val)
            {
                if (string.IsNullOrWhiteSpace(val)) return null;
                var trimmed = val.Trim();
                if (trimmed.StartsWith("--", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("Select ", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.StartsWith("All ", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(trimmed, "All", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                return trimmed;
            }

            var p = new
            {
                FromDate = Clean(filter.FromDate),
                ToDate = Clean(filter.ToDate),
                CustomerTypeId = Clean(filter.CustomerTypeId),
                District = Clean(filter.District),
                Thana = Clean(filter.Thana),
                EmployeeId = Clean(filter.EmployeeId),
                PaymentTypeId = Clean(filter.PaymentTypeId),
                PaymentModeId = Clean(filter.PaymentModeId),
                PaymentStatus = Clean(filter.PaymentStatus)
            };

            // One SP run per filter set, shared by grid, KPI, preview, PDF and Excel for 5 minutes
            string cacheKey = string.Join("|", "PaymentReceive", p.FromDate, p.ToDate, p.CustomerTypeId, p.District, p.Thana,
                p.EmployeeId, p.PaymentTypeId, p.PaymentModeId, p.PaymentStatus);

            async Task<List<PaymentReceiveReportItemDTO>> Load()
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                using var connection = new SqlConnection(_connectionString);
                var parameters = new DynamicParameters();
                parameters.Add("@FromDate", p.FromDate);
                parameters.Add("@ToDate", p.ToDate);
                parameters.Add("@CustomerTypeId", p.CustomerTypeId);
                parameters.Add("@District", p.District);
                parameters.Add("@Thana", p.Thana);
                parameters.Add("@EmployeeId", p.EmployeeId);
                parameters.Add("@PaymentTypeId", p.PaymentTypeId);
                parameters.Add("@PaymentModeId", p.PaymentModeId);
                parameters.Add("@PaymentStatus", p.PaymentStatus);

                var rows = (await connection.QueryAsync<PaymentReceiveReportItemDTO>(
                    "dbo.rpt_proc_PaymentReceiveReport",
                    parameters,
                    commandType: CommandType.StoredProcedure,
                    commandTimeout: 300
                )).ToList();
                Console.WriteLine($"[PaymentReceiveReportService] SP returned {rows.Count} row(s) in {sw.ElapsedMilliseconds} ms");
                return rows;
            }

            List<PaymentReceiveReportItemDTO> items;
            if (_cache == null)
            {
                items = await Load();
            }
            else
            {
                var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, cacheKey, entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = DataCacheDuration;
                    return new Lazy<Task<List<PaymentReceiveReportItemDTO>>>(() => Task.Run(Load),
                        System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
                })!;
                try
                {
                    var cached = await lazy.Value;
                    if (cached.Count == 0) _cache.Remove(cacheKey);
                    items = new List<PaymentReceiveReportItemDTO>(cached);
                }
                catch
                {
                    _cache.Remove(cacheKey);
                    throw;
                }
            }

            if (!string.IsNullOrWhiteSpace(filter.SelectedPaymentReceiveNos))
            {
                var selectedSet = new HashSet<string>(
                    filter.SelectedPaymentReceiveNos
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => s.Trim()),
                    StringComparer.OrdinalIgnoreCase
                );
                if (selectedSet.Count > 0)
                {
                    // Copy before renumbering so the cached rows keep their original SL numbers
                    long newSl = 1;
                    items = items.Where(x => selectedSet.Contains(x.PaymentReceiveNo))
                        .Select(x => CopyWithSl(x, newSl++))
                        .ToList();
                }
            }

            var summary = new PaymentReceiveReportSummaryDTO
            {
                TotalTransactions = items.Count,
                TotalReceivedAmount = items.Sum(x => x.PaymentAmount),
                TotalBankFee = items.Sum(x => x.BankFeeOnlineCharge),
                RegularAmount = items.Where(x => (x.PaymentType ?? "").IndexOf("Regular", StringComparison.OrdinalIgnoreCase) >= 0).Sum(x => x.PaymentAmount),
                AdvanceAmount = items.Where(x => (x.PaymentType ?? "").IndexOf("Advance", StringComparison.OrdinalIgnoreCase) >= 0).Sum(x => x.PaymentAmount)
            };

            return (items, summary);
        }

        private async Task<(string CompanyName, string CompanyAddress)> GetCompanyHeaderAsync()
        {
            const string companyCacheKey = "PaymentReceiveReport|CompanyHeader";
            if (_cache != null && _cache.TryGetValue(companyCacheKey, out (string Name, string Addr) cached))
            {
                return cached;
            }

            // Use independent SqlConnection so background Task.Run never touches scoped EF DbContext
            try
            {
                await using var conn = new SqlConnection(_connectionString);
                var row = await conn.QueryFirstOrDefaultAsync<(string? CompanyName, string? Address1, string? Address2, string? City)>(
                    "SELECT TOP 1 CompanyName, Address1, Address2, City FROM dbo.Core_Company WITH (NOLOCK) ORDER BY CompanyCode ASC");
                var name = !string.IsNullOrWhiteSpace(row.CompanyName) ? row.CompanyName.Trim() : "Swift Logistic Services Limited.";
                var addr = !string.IsNullOrWhiteSpace(row.Address1) ? row.Address1.Trim()
                         : !string.IsNullOrWhiteSpace(row.Address2) ? row.Address2.Trim()
                         : !string.IsNullOrWhiteSpace(row.City) ? row.City.Trim() : string.Empty;
                var result = (name, addr);
                _cache?.Set(companyCacheKey, result, TimeSpan.FromMinutes(10));
                return result;
            }
            catch
            {
                return ("Swift Logistic Services Limited.", string.Empty);
            }
        }

        private async Task<byte[]> BuildPdfAsync(PaymentReceiveReportFilter filter)
        {
            var (items, summary) = await GetGridDataAsync(filter);
            var (companyName, companyAddress) = await GetCompanyHeaderAsync();
            var logo = GetLogoBytes();

            QuestPDF.Settings.License = LicenseType.Community;

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(12);
                    page.DefaultTextStyle(x => x.FontSize(7).FontFamily("Arial"));

                    // Header
                    page.Header().Column(col =>
                    {
                        col.Item().Row(r =>
                        {
                            if (logo != null)
                            {
                                r.ConstantItem(60).Height(30).Image(logo, ImageScaling.FitArea);
                            }
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().AlignCenter().Text(companyName).Bold().FontSize(13);
                                if (!string.IsNullOrWhiteSpace(companyAddress))
                                {
                                    c.Item().AlignCenter().Text(companyAddress).FontSize(8).FontColor(Colors.Grey.Darken1);
                                }
                                c.Item().AlignCenter().Text("Payment Receive Report").Bold().FontSize(11).FontColor(Colors.Black);

                                var dateRangeStr = $"Date: {(!string.IsNullOrEmpty(filter.FromDate) ? filter.FromDate : "Start")} to {(!string.IsNullOrEmpty(filter.ToDate) ? filter.ToDate : "Today")}";
                                c.Item().AlignCenter().Text(dateRangeStr).FontSize(7.5f).Italic();
                            });
                        });
                    });

                    // Content
                    page.Content().PaddingTop(5).Column(col =>
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cd =>
                            {
                                cd.ConstantColumn(18);  // SL
                                cd.ConstantColumn(60);  // PR No
                                cd.ConstantColumn(42);  // Date
                                cd.ConstantColumn(46);  // Cust ID
                                cd.RelativeColumn(2);   // Customer Name
                                cd.ConstantColumn(40);  // Type
                                cd.RelativeColumn(1.8f);// Address
                                cd.RelativeColumn(1.4f);// Employee
                                cd.RelativeColumn(1.4f);// Invoice No/List
                                cd.ConstantColumn(38);  // Pay Type
                                cd.ConstantColumn(38);  // Mode
                                cd.ConstantColumn(52);  // Amount
                                cd.ConstantColumn(38);  // Bank Fee
                                cd.ConstantColumn(42);  // Cheque No
                                cd.ConstantColumn(40);  // Cheque Date
                                cd.RelativeColumn(1.5f);// Deposit Bank AC
                                cd.ConstantColumn(40);  // Maturity
                                cd.ConstantColumn(38);  // Status
                            });

                            // Table Header
                            table.Header(h =>
                            {
                                void HeaderCell(string text) =>
                                    h.Cell().Background(Colors.White)
                                            .Border(0.5f).BorderColor(Colors.Grey.Darken1)
                                            .Padding(2)
                                            .AlignMiddle()
                                            .AlignCenter()
                                            .Text(text).Bold().FontSize(6.2f);

                                HeaderCell("SL");
                                HeaderCell("PR No");
                                HeaderCell("Date");
                                HeaderCell("Cust ID");
                                HeaderCell("Customer");
                                HeaderCell("Cust Type");
                                HeaderCell("Billing Address");
                                HeaderCell("Employee");
                                HeaderCell("Invoice List");
                                HeaderCell("Type");
                                HeaderCell("Mode");
                                HeaderCell("Amount");
                                HeaderCell("Bank Fee");
                                HeaderCell("Cheque No");
                                HeaderCell("Cheque Dt");
                                HeaderCell("Deposit Bank A/C");
                                HeaderCell("Maturity");
                                HeaderCell("Status");
                            });

                            if (items.Count == 0)
                            {
                                table.Cell().ColumnSpan(18).Border(0.5f).BorderColor(Colors.Grey.Lighten2)
                                    .Padding(10).AlignCenter()
                                    .Text("No payment receive records found for the selected criteria.").Italic().FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                            }
                            else
                            {
                                // Rows
                                int sl = 1;
                                foreach (var item in items)
                                {
                                    void DataCell(string text, bool right = false, bool center = false, string? color = null, bool bold = false) =>
                                        table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten2)
                                                   .Padding(2)
                                                   .AlignMiddle()
                                                   .Element(c => center ? c.AlignCenter() : (right ? c.AlignRight() : c.AlignLeft()))
                                                   .Text(t =>
                                                   {
                                                       var span = t.Span(text ?? "").FontSize(5.8f);
                                                       if (bold) span.Bold();
                                                       if (!string.IsNullOrEmpty(color)) span.FontColor(color);
                                                   });

                                    DataCell(sl++.ToString(), center: true);
                                    DataCell(item.PaymentReceiveNo, center: true);
                                    DataCell(item.PaymentReceiveDate, center: true);
                                    DataCell(item.CustomerID, center: true);
                                    DataCell(item.Customer);
                                    DataCell(item.CustomerType, center: true);
                                    DataCell(item.BillingAddress);
                                    DataCell(item.Employee);
                                    DataCell(item.InvoiceNoList);
                                    DataCell(item.PaymentType, center: true);
                                    DataCell(item.PaymentMode, center: true);
                                    DataCell(item.PaymentAmount.ToString("#,##0.00"), right: true);
                                    DataCell(item.BankFeeOnlineCharge > 0 ? item.BankFeeOnlineCharge.ToString("#,##0.00") : "-", right: true);
                                    DataCell(item.ChequeNo, center: true);
                                    DataCell(item.ChequeDate, center: true);
                                    DataCell(item.DepositBankAccount);
                                    DataCell(item.MaturityDate, center: true);
                                    var isApproved = string.Equals(item.PaymentStatus, "Approved", StringComparison.OrdinalIgnoreCase);
                                    DataCell(item.PaymentStatus ?? "Pending", center: true, color: isApproved ? "#15803d" : "#b45309", bold: true);
                                }
                            }

                            // Summary Row
                            table.Cell().ColumnSpan(11).Border(0.5f).BorderColor(Colors.Grey.Darken1).Background(Colors.Grey.Lighten4)
                                 .Padding(3).AlignRight().Text("Total:").Bold().FontSize(6.8f);

                            table.Cell().Border(0.5f).BorderColor(Colors.Grey.Darken1).Background(Colors.Grey.Lighten4)
                                 .Padding(3).AlignRight().Text(summary.TotalReceivedAmount.ToString("#,##0.00")).Bold().FontSize(6.8f);

                            table.Cell().Border(0.5f).BorderColor(Colors.Grey.Darken1).Background(Colors.Grey.Lighten4)
                                 .Padding(3).AlignRight().Text(summary.TotalBankFee > 0 ? summary.TotalBankFee.ToString("#,##0.00") : "-").Bold().FontSize(6.8f);

                            table.Cell().ColumnSpan(5).Border(0.5f).BorderColor(Colors.Grey.Darken1).Background(Colors.Grey.Lighten4)
                                 .Padding(3).Text("");
                        });
                    });

                    // Footer
                    page.Footer().Row(r =>
                    {
                        r.RelativeItem().Text($"Printed: {DateTime.Now:dd/MM/yyyy hh:mm tt}").FontSize(6).FontColor(Colors.Grey.Medium);
                        r.RelativeItem().AlignRight().Text(x =>
                        {
                            x.Span("Page ");
                            x.CurrentPageNumber();
                            x.Span(" of ");
                            x.TotalPages();
                        });
                    });
                });
            });

            return document.GeneratePdf();
        }

        private async Task<byte[]> BuildExcelAsync(PaymentReceiveReportFilter filter)
        {
            var (items, summary) = await GetGridDataAsync(filter);
            var (companyName, companyAddress) = await GetCompanyHeaderAsync();

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Payment Receive Report");

            const int totalCols = 19;

            // Title Block
            ws.Cell(1, 1).Value = companyName;
            ws.Range(1, 1, 1, totalCols).Merge().Style.Font.SetBold().Font.SetFontSize(14).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            int nextRow = 2;
            if (!string.IsNullOrWhiteSpace(companyAddress))
            {
                ws.Cell(nextRow, 1).Value = companyAddress;
                ws.Range(nextRow, 1, nextRow, totalCols).Merge().Style.Font.SetFontSize(9).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                nextRow++;
            }

            ws.Cell(nextRow, 1).Value = "Payment Receive Report";
            ws.Range(nextRow, 1, nextRow, totalCols).Merge().Style.Font.SetBold().Font.SetFontSize(12).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            nextRow++;

            var dateStr = $"Date: {(!string.IsNullOrEmpty(filter.FromDate) ? filter.FromDate : "Start")} to {(!string.IsNullOrEmpty(filter.ToDate) ? filter.ToDate : "Today")}";
            ws.Cell(nextRow, 1).Value = dateStr;
            ws.Range(nextRow, 1, nextRow, totalCols).Merge().Style.Font.SetItalic().Font.SetFontSize(9).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            nextRow += 2;

            // Table Header
            string[] headers = new[]
            {
                "SL No.", "Payment Receive No.", "Date", "Customer ID", "Customer", "Customer Type",
                "Billing Address", "Employee", "Invoice No./List", "Payment Type", "Payment Mode",
                "Payment Amount", "Bank Fee/Online Charge", "Cheque No.", "Cheque Date",
                "Cheque Bank", "Deposit Bank Account", "Maturity Date", "Status"
            };

            int startRow = nextRow;
            for (int i = 0; i < headers.Length; i++)
            {
                var cell = ws.Cell(startRow, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.SetBold();
                cell.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#EAEAEA"));
                cell.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
                cell.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                cell.Style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);
            }

            int row = startRow + 1;
            int sl = 1;
            int dataStart = row;
            foreach (var item in items)
            {
                ws.Cell(row, 1).SetValue(sl++);
                ws.Cell(row, 2).SetValue(item.PaymentReceiveNo);
                ws.Cell(row, 3).SetValue(item.PaymentReceiveDate);
                ws.Cell(row, 4).SetValue(item.CustomerID);
                ws.Cell(row, 5).SetValue(item.Customer);
                ws.Cell(row, 6).SetValue(item.CustomerType);
                ws.Cell(row, 7).SetValue(item.BillingAddress);
                ws.Cell(row, 8).SetValue(item.Employee);
                ws.Cell(row, 9).SetValue(item.InvoiceNoList);
                ws.Cell(row, 10).SetValue(item.PaymentType);
                ws.Cell(row, 11).SetValue(item.PaymentMode);
                ws.Cell(row, 12).SetValue(item.PaymentAmount);
                ws.Cell(row, 13).SetValue(item.BankFeeOnlineCharge);
                ws.Cell(row, 14).SetValue(item.ChequeNo);
                ws.Cell(row, 15).SetValue(item.ChequeDate);
                ws.Cell(row, 16).SetValue(item.ChequeBank);
                ws.Cell(row, 17).SetValue(item.DepositBankAccount);
                ws.Cell(row, 18).SetValue(item.MaturityDate);
                ws.Cell(row, 19).SetValue(item.PaymentStatus);
                row++;
            }

            // Style the whole data block once per column group (instead of per cell / per row)
            if (row > dataStart)
            {
                int dataEnd = row - 1;
                var block = ws.Range(dataStart, 1, dataEnd, totalCols);
                block.Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
                block.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin);
                foreach (var col in new[] { 1, 2, 3, 4, 6, 10, 11, 14, 15, 18, 19 })
                    ws.Range(dataStart, col, dataEnd, col).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
                var money = ws.Range(dataStart, 12, dataEnd, 13);
                money.Style.NumberFormat.Format = "#,##0.00";
                money.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
            }

            // Total row
            ws.Cell(row, 1).Value = "Total:";
            ws.Range(row, 1, row, 11).Merge().Style.Font.SetBold().Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);

            var totalAmt = ws.Cell(row, 12);
            totalAmt.SetValue(summary.TotalReceivedAmount);
            totalAmt.Style.Font.SetBold();
            totalAmt.Style.NumberFormat.Format = "#,##0.00";
            totalAmt.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);

            var totalFee = ws.Cell(row, 13);
            totalFee.SetValue(summary.TotalBankFee);
            totalFee.Style.Font.SetBold();
            totalFee.Style.NumberFormat.Format = "#,##0.00";
            totalFee.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);

            ws.Range(row, 1, row, totalCols).Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F5F5F5"));
            ws.Range(row, 1, row, totalCols).Style.Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            ws.Range(row, 1, row, totalCols).Style.Border.SetInsideBorder(XLBorderStyleValues.Thin);

            // Fixed widths (AdjustToContents measures every cell = slow on big sheets)
            double[] widths = { 7, 18, 12, 12, 32, 14, 40, 22, 28, 14, 14, 15, 15, 14, 12, 22, 28, 12, 12 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
            ws.Row(startRow).Style.Alignment.WrapText = true;

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        private static PaymentReceiveReportItemDTO CopyWithSl(PaymentReceiveReportItemDTO x, long sl) => new()
        {
            SLNo = sl,
            PaymentReceiveNo = x.PaymentReceiveNo,
            PaymentReceiveDate = x.PaymentReceiveDate,
            CustomerID = x.CustomerID,
            Customer = x.Customer,
            CustomerType = x.CustomerType,
            BillingAddress = x.BillingAddress,
            Employee = x.Employee,
            InvoiceNoList = x.InvoiceNoList,
            PaymentType = x.PaymentType,
            PaymentMode = x.PaymentMode,
            PaymentAmount = x.PaymentAmount,
            BankFeeOnlineCharge = x.BankFeeOnlineCharge,
            ChequeNo = x.ChequeNo,
            ChequeDate = x.ChequeDate,
            ChequeBank = x.ChequeBank,
            DepositBankAccount = x.DepositBankAccount,
            MaturityDate = x.MaturityDate,
            PaymentStatus = x.PaymentStatus
        };

        #region Cached / Parallel Export
        private static PaymentReceiveReportFilter CloneFilter(PaymentReceiveReportFilter f) => new()
        {
            FromDate = f.FromDate,
            ToDate = f.ToDate,
            CustomerTypeId = f.CustomerTypeId,
            District = f.District,
            Thana = f.Thana,
            EmployeeId = f.EmployeeId,
            PaymentTypeId = f.PaymentTypeId,
            PaymentModeId = f.PaymentModeId,
            PaymentStatus = f.PaymentStatus,
            SelectedPaymentReceiveNos = f.SelectedPaymentReceiveNos
        };

        private static string FileKey(PaymentReceiveReportFilter f, string format) =>
            string.Join("|", "PaymentReceiveFile", format, f.FromDate, f.ToDate, f.CustomerTypeId, f.District, f.Thana,
                f.EmployeeId, f.PaymentTypeId, f.PaymentModeId, f.PaymentStatus, f.SelectedPaymentReceiveNos);

        private Task<byte[]> GetOrBuildFileAsync(PaymentReceiveReportFilter filter, string format)
        {
            Func<Task<byte[]>> build = format == "EXCEL"
                ? () => Task.Run(() => BuildExcelAsync(filter))
                : () => Task.Run(() => BuildPdfAsync(filter));
            if (_cache == null) return build();

            var key = FileKey(filter, format);
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = FileCacheDuration;
                return new Lazy<Task<byte[]>>(build, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            var task = lazy.Value;
            task.ContinueWith(_ => _cache.Remove(key), TaskContinuationOptions.OnlyOnFaulted);
            return task;
        }

        /// <summary>
        /// Cached export: the requested format is returned from cache when available, and the other
        /// format is pre-built on another core so the next download (PDF <-> Excel) is instant.
        /// </summary>
        private async Task<byte[]> ExportCachedAsync(PaymentReceiveReportFilter filter, string format)
        {
            filter = CloneFilter(filter ?? new PaymentReceiveReportFilter());
            await GetGridDataAsync(filter); // warm the shared data once

            var other = format == "PDF" ? "EXCEL" : "PDF";
            if (_cache != null)
            {
                _ = GetOrBuildFileAsync(CloneFilter(filter), other).ContinueWith(t =>
                    Console.WriteLine($"[PaymentReceiveReportService] background {other} build failed: {t.Exception?.GetBaseException().Message}"),
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bytes = await GetOrBuildFileAsync(filter, format);
            Console.WriteLine($"[PaymentReceiveReportService] {format} ready in {sw.ElapsedMilliseconds} ms ({bytes.Length / 1024} KB)");
            return bytes;
        }

        public Task<byte[]> GeneratePdfReportAsync(PaymentReceiveReportFilter filter) => ExportCachedAsync(filter, "PDF");

        public Task<byte[]> ExportExcelAsync(PaymentReceiveReportFilter filter) => ExportCachedAsync(filter, "EXCEL");
        #endregion

        private byte[]? GetLogoBytes()
        {
            lock (_logoLock) return LoadLogoBytesUnsafe();
        }

        private byte[]? LoadLogoBytesUnsafe()
        {
            if (_logoLoaded) return _logoBytes;
            _logoLoaded = true;

            try
            {
                if (_env?.WebRootPath != null)
                {
                    string path = Path.Combine(_env.WebRootPath, "images", "logo.png");
                    if (File.Exists(path))
                    {
                        _logoBytes = File.ReadAllBytes(path);
                    }
                }
            }
            catch
            {
                // Fallback
            }
            return _logoBytes;
        }
    }
}

