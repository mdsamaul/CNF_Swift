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
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.RequisitionSummaryReport;
using GCTL.Data.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace GCTL.Service.RequisitionSummaryReport
{
    public class RequisitionSummaryReportService : IRequisitionSummaryReportService
    {
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly IRepository<SalesDefPortType> _portTypeRepo;
        private readonly IRepository<CfDefExpenseType> _expenseTypeRepo;
        private readonly IRepository<CoreCompany>? _companyRepo;
        private readonly IRepository<GCTL.Data.Models.SepDocumentation>? _sepDocRepo;
        private readonly string _connectionString;
        private readonly IMemoryCache _cache;
        private static readonly TimeSpan ReportCacheDuration = TimeSpan.FromMinutes(1);

        public RequisitionSummaryReportService(
            IRepository<SalesCustomer> customerRepo,
            IRepository<SalesDefPortType> portTypeRepo,
            IRepository<CfDefExpenseType> expenseTypeRepo,
            IConfiguration configuration,
            IMemoryCache cache,
            IRepository<CoreCompany>? companyRepo = null,
            IRepository<GCTL.Data.Models.SepDocumentation>? sepDocRepo = null)
        {
            _cache = cache;
            _customerRepo = customerRepo;
            _portTypeRepo = portTypeRepo;
            _expenseTypeRepo = expenseTypeRepo;
            _companyRepo = companyRepo;
            _sepDocRepo = sepDocRepo;
            _connectionString = configuration.GetConnectionString("connection")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? string.Empty;
        }

        #region Stored Procedure Execution
        private async Task<List<SpRequisitionSummaryRow>> ExecuteSpAsync(RequisitionSummaryReportFilterVM filter)
        {
            var (from, to) = ParseDates(filter.FromDate, filter.ToDate);
            if (!from.HasValue && !to.HasValue && string.IsNullOrWhiteSpace(filter.JobNos))
            {
                from = DateTime.Today.AddMonths(-3);
                to = DateTime.Today;
            }
            else if (from.HasValue && !to.HasValue)
            {
                to = DateTime.Today;
            }
            else if (!from.HasValue && to.HasValue)
            {
                from = to.Value.AddMonths(-3);
            }
            string dateUse = (from.HasValue && to.HasValue) ? "Y" : "N";

            var parameters = new DynamicParameters();
            parameters.Add("@JobNoId", CleanCommaSeparated(filter.JobNos));
            parameters.Add("@FromDate", from.HasValue ? from.Value.Date : (object)DBNull.Value, DbType.Date);
            parameters.Add("@ToDate", to.HasValue ? to.Value.Date : (object)DBNull.Value, DbType.Date);
            parameters.Add("@DateUse", dateUse);
            parameters.Add("@CustomerId", CleanCommaSeparated(filter.CustomerIds));
            parameters.Add("@ExpenseTypeID", CleanCommaSeparated(filter.ShipmentModeIds));
            parameters.Add("@PortId", CleanCommaSeparated(filter.PortIds));

            // Grid paging / search, KPI summary and PDF with the same filter reuse one SP result briefly.
            string cacheKey = string.Join("|", "ReqSummary", CleanCommaSeparated(filter.JobNos),
                from?.ToString("yyyyMMdd"), to?.ToString("yyyyMMdd"), dateUse,
                CleanCommaSeparated(filter.CustomerIds), CleanCommaSeparated(filter.ShipmentModeIds), CleanCommaSeparated(filter.PortIds));
            // One shared SP run per filter: grid, KPI, preview and export requests arriving together all
            // await the same task instead of each executing the SP.
            var lazy = _cache.GetOrCreate(cacheKey, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = ReportCacheDuration;
                return new Lazy<Task<List<SpRequisitionSummaryRow>>>(async () =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    using var connection = new SqlConnection(_connectionString);
                    var results = (await connection.QueryAsync<SpRequisitionSummaryRow>(
                        "GetJobRequisitionSummary3",
                        parameters,
                        commandType: CommandType.StoredProcedure,
                        commandTimeout: SqlTimeoutSeconds)).ToList();
                    Console.WriteLine($"[RequisitionSummaryReportService] SP returned {results.Count} row(s) in {sw.ElapsedMilliseconds} ms");
                    return results;
                }, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;

            try
            {
                return new List<SpRequisitionSummaryRow>(await lazy.Value);
            }
            catch
            {
                _cache.Remove(cacheKey);
                throw;
            }
        }
        #endregion

        #region Cached / Parallel File Export
        private static readonly TimeSpan FileCacheDuration = TimeSpan.FromMinutes(1);
        private const int SqlTimeoutSeconds = 300;

        private static RequisitionSummaryReportFilterVM CloneFilter(RequisitionSummaryReportFilterVM f) => new()
        {
            FromDate = f.FromDate,
            ToDate = f.ToDate,
            CustomerIds = f.CustomerIds,
            PortIds = f.PortIds,
            ShipmentModeIds = f.ShipmentModeIds,
            JobNos = f.JobNos,
            SelectedJobNos = f.SelectedJobNos
        };

        private static string FileKey(RequisitionSummaryReportFilterVM f, string format) =>
            string.Join("|", "ReqSummaryFile", format, f.FromDate, f.ToDate,
                CleanCommaSeparated(f.CustomerIds), CleanCommaSeparated(f.PortIds), CleanCommaSeparated(f.ShipmentModeIds),
                CleanCommaSeparated(f.JobNos), CleanCommaSeparated(f.SelectedJobNos));

        private Task<byte[]> GetOrBuildFileAsync(RequisitionSummaryReportFilterVM filter, string format)
        {
            var key = FileKey(filter, format);
            var lazy = _cache.GetOrCreate(key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = FileCacheDuration;
                // Task.Run => PDF and Excel each render on their own thread-pool thread (separate cores)
                return new Lazy<Task<byte[]>>(
                    () => format == "EXCEL"
                        ? Task.Run(() => GenerateExcelAsync(filter))
                        : Task.Run(() => GeneratePdfAsync(filter)),
                    System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;

            var task = lazy.Value;
            task.ContinueWith(_ => _cache.Remove(key), TaskContinuationOptions.OnlyOnFaulted);
            return task;
        }

        /// <summary>
        /// Cached export. Requesting PDF pre-builds Excel in the background (and vice versa) so the
        /// next download is instant; same filter within 5 minutes returns the cached bytes.
        /// </summary>
        public async Task<byte[]> ExportCachedAsync(RequisitionSummaryReportFilterVM filter, string format)
        {
            filter = CloneFilter(filter ?? new RequisitionSummaryReportFilterVM());
            format = string.Equals(format, "EXCEL", StringComparison.OrdinalIgnoreCase) ? "EXCEL" : "PDF";

            await ExecuteSpAsync(filter); // warm shared data once

            var other = format == "PDF" ? "EXCEL" : "PDF";
            _ = GetOrBuildFileAsync(CloneFilter(filter), other).ContinueWith(t =>
                Console.WriteLine($"[RequisitionSummaryReportService] background {other} build failed: {t.Exception?.GetBaseException().Message}"),
                TaskContinuationOptions.OnlyOnFaulted);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bytes = await GetOrBuildFileAsync(filter, format);
            Console.WriteLine($"[RequisitionSummaryReportService] {format} ready in {sw.ElapsedMilliseconds} ms ({bytes.Length / 1024} KB)");
            return bytes;
        }
        #endregion

        #region Grid Data
        public async Task<(List<RequisitionSummaryReportItemDTO> Data, int TotalCount, int FilteredCount)> GetGridDataAsync(RequisitionSummaryReportFilterVM filter)
        {
            filter ??= new RequisitionSummaryReportFilterVM();
            var rawList = await ExecuteSpAsync(filter);

            var allItems = rawList.Select(r => new RequisitionSummaryReportItemDTO
            {
                JobNo = r.JobNo?.Trim() ?? string.Empty,
                JobDate = FormatDateDisplay(r.JobDate),
                CustomerName = r.CustomerName?.Trim() ?? string.Empty,
                PortType = r.PortType?.Trim() ?? string.Empty,
                ShipmentMode = r.ShipmentMode?.Trim() ?? string.Empty,
                Receiptable = ParseDecimal(r.Receiptable),
                NonReceiptable = ParseDecimal(r.NonReceiptable),
                Total = ParseDecimal(r.TotalCost)
            }).ToList();

            int totalCount = allItems.Count;

            // Global search
            var query = allItems.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
            {
                var term = filter.SearchTerm.Trim();
                query = query.Where(x =>
                    x.JobNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.JobDate.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.CustomerName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.PortType.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.ShipmentMode.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            var filteredItems = query.ToList();
            int filteredCount = filteredItems.Count;

            // Sorting
            filteredItems = ApplySorting(filteredItems, filter.SortColumn, filter.SortOrder);

            // Pagination
            int start = filter.Start ?? 0;
            int length = filter.Length ?? (filter.PageSize > 0 ? filter.PageSize : 10);

            var paged = (length == -1) ? filteredItems.Skip(start).ToList() : filteredItems.Skip(start).Take(length).ToList();
            for (int i = 0; i < paged.Count; i++)
            {
                paged[i].Sl = start + i + 1;
            }

            return (paged, totalCount, filteredCount);
        }
        #endregion

        #region KPI Summary
        public async Task<RequisitionSummaryReportSummaryDTO> GetSummaryAsync(RequisitionSummaryReportFilterVM filter)
        {
            filter ??= new RequisitionSummaryReportFilterVM();
            var rawList = await ExecuteSpAsync(filter);

            decimal totalRec = 0;
            decimal totalNonRec = 0;
            decimal grandTotal = 0;

            foreach (var r in rawList)
            {
                totalRec += ParseDecimal(r.Receiptable);
                totalNonRec += ParseDecimal(r.NonReceiptable);
                grandTotal += ParseDecimal(r.TotalCost);
            }

            return new RequisitionSummaryReportSummaryDTO
            {
                TotalJobs = rawList.Count,
                TotalReceiptable = totalRec,
                TotalNonReceiptable = totalNonRec,
                GrandTotal = grandTotal
            };
        }
        #endregion

        #region Filter Options
        public async Task<RequisitionSummaryReportFilterOptionsDTO> GetFilterOptionsAsync(
            string? fromDate, string? toDate,
            string? customerIds = null, string? portIds = null, string? shipmentModes = null)
        {
            // Options don't depend on the arguments, so cache them (master data changes rarely)
            return await _cache.GetOrCreateAsync("ReqSummary_FilterOptions", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                return await LoadFilterOptionsAsync();
            }) ?? new RequisitionSummaryReportFilterOptionsDTO();
        }

        private async Task<RequisitionSummaryReportFilterOptionsDTO> LoadFilterOptionsAsync()
        {
            var options = new RequisitionSummaryReportFilterOptionsDTO();

            try
            {
                // Customers
                options.Customers = await _customerRepo.All().AsNoTracking()
                    .Where(c => !string.IsNullOrEmpty(c.CustomerId) && !string.IsNullOrEmpty(c.CustomerName))
                    .OrderBy(c => c.CustomerName)
                    .Select(c => new CommonSelectModel
                    {
                        Code = c.CustomerId,
                        Name = c.CustomerName
                    })
                    .ToListAsync();

                // Port Types
                options.PortTypes = await _portTypeRepo.All().AsNoTracking()
                    .Where(p => !string.IsNullOrEmpty(p.PortId) && !string.IsNullOrEmpty(p.PortType))
                    .OrderBy(p => p.PortType)
                    .Select(p => new CommonSelectModel
                    {
                        Code = p.PortId,
                        Name = p.PortType
                    })
                    .ToListAsync();

                // Shipment Modes (Expense Types)
                options.ShipmentModes = await _expenseTypeRepo.All().AsNoTracking()
                    .Where(e => !string.IsNullOrEmpty(e.ExpenseTypeId) && !string.IsNullOrEmpty(e.ExpenseType))
                    .OrderBy(e => e.ExpenseType)
                    .Select(e => new CommonSelectModel
                    {
                        Code = e.ExpenseTypeId,
                        Name = e.ExpenseType
                    })
                    .ToListAsync();

                // Distinct Job Numbers from SepDocumentation
                if (_sepDocRepo != null)
                {
                    options.JobNos = await _sepDocRepo.All().AsNoTracking()
                        .Where(d => !string.IsNullOrEmpty(d.JobNo))
                        .Select(d => d.JobNo!)
                        .Distinct()
                        .OrderBy(j => j)
                        .Take(500)
                        .ToListAsync();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading filter options: {ex.Message}");
            }

            return options;
        }
        #endregion

        #region PDF Generation
        public async Task<byte[]> GeneratePdfAsync(RequisitionSummaryReportFilterVM filter)
        {
            filter ??= new RequisitionSummaryReportFilterVM();
            var rawList = await ExecuteSpAsync(filter);

            // Filter by selected jobs if user ticked checkboxes
            var selectedJobs = ParseMultiSelect(filter.SelectedJobNos);
            if (selectedJobs.Any())
            {
                rawList = rawList.Where(r => !string.IsNullOrEmpty(r.JobNo) && selectedJobs.Contains(r.JobNo.Trim(), StringComparer.OrdinalIgnoreCase)).ToList();
            }

            string compName = "Swift Logistic Services Ltd";
            string compAddress = "21, Hazaribagh, Dhaka-1209";

            if (_companyRepo != null)
            {
                var comp = await _companyRepo.All().AsNoTracking().FirstOrDefaultAsync();
                if (comp != null)
                {
                    if (!string.IsNullOrWhiteSpace(comp.CompanyName))
                        compName = comp.CompanyName.Trim();

                    var addrParts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(comp.Address1)) addrParts.Add(comp.Address1.Trim());
                    if (!string.IsNullOrWhiteSpace(comp.Address2)) addrParts.Add(comp.Address2.Trim());
                    if (!string.IsNullOrWhiteSpace(comp.City) && !compAddress.Contains(comp.City)) addrParts.Add(comp.City.Trim());

                    if (addrParts.Any())
                        compAddress = string.Join(", ", addrParts);
                }
            }

            var pdfModel = new RequisitionSummaryPdfModel
            {
                CompanyName = compName,
                CompanyAddress = compAddress,
                ReportTitle = "Requisition Summary Report",
                PrintDate = DateTime.Now.ToString("MM/dd/yyyy hh:mm:ss tt")
            };

            // Group by CustomerName
            var customerGroups = rawList
                .GroupBy(r => !string.IsNullOrWhiteSpace(r.CustomerName) ? r.CustomerName.Trim() : "Other")
                .OrderBy(g => g.Key);

            decimal grandRec = 0;
            decimal grandNonRec = 0;
            decimal grandCost = 0;
            int totalJobs = 0;

            foreach (var group in customerGroups)
            {
                var groupModel = new RequisitionSummaryCustomerGroupPdfModel
                {
                    CustomerName = group.Key
                };

                int sl = 1;
                foreach (var item in group)
                {
                    decimal rec = ParseDecimal(item.Receiptable);
                    decimal nonRec = ParseDecimal(item.NonReceiptable);
                    decimal tot = ParseDecimal(item.TotalCost);

                    groupModel.Items.Add(new RequisitionSummaryItemPdfModel
                    {
                        SlNo = sl++,
                        JobNo = item.JobNo?.Trim() ?? string.Empty,
                        JobDate = FormatDateDisplay(item.JobDate),
                        ShipmentMode = item.ShipmentMode?.Trim() ?? string.Empty,
                        Receiptable = rec,
                        NonReceiptable = nonRec,
                        Total = tot
                    });

                    groupModel.SubtotalReceiptable += rec;
                    groupModel.SubtotalNonReceiptable += nonRec;
                    groupModel.SubtotalTotal += tot;

                    grandRec += rec;
                    grandNonRec += nonRec;
                    grandCost += tot;
                    totalJobs++;
                }

                pdfModel.CustomerGroups.Add(groupModel);
            }

            pdfModel.TotalJobsCount = totalJobs;
            pdfModel.GrandTotalReceiptable = grandRec;
            pdfModel.GrandTotalNonReceiptable = grandNonRec;
            pdfModel.GrandTotalCost = grandCost;

            return RequisitionSummaryReportPdfGenerator.GeneratePdf(pdfModel);
        }

        #endregion

        #region Excel Generation

        public async Task<byte[]> GenerateExcelAsync(RequisitionSummaryReportFilterVM filter)
        {
            filter ??= new RequisitionSummaryReportFilterVM();
            var rawList = await ExecuteSpAsync(filter);

            // Filter by SelectedJobNos if specified (from grid checkbox selection)
            if (!string.IsNullOrWhiteSpace(filter.SelectedJobNos))
            {
                var selectedJobSet = new HashSet<string>(
                    filter.SelectedJobNos.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                    StringComparer.OrdinalIgnoreCase);

                if (selectedJobSet.Count > 0)
                {
                    rawList = rawList.Where(r => !string.IsNullOrEmpty(r.JobNo) && selectedJobSet.Contains(r.JobNo.Trim())).ToList();
                }
            }

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Requisition Summary");
            ws.ShowGridLines = true;

            // Column Widths
            ws.Column(1).Width = 8;   // SL
            ws.Column(2).Width = 32;  // Job No
            ws.Column(3).Width = 14;  // Job Date
            ws.Column(4).Width = 25;  // Shipment Mode
            ws.Column(5).Width = 18;  // Receiptable
            ws.Column(6).Width = 18;  // Non-Receiptable
            ws.Column(7).Width = 20;  // Total

            string compName = "Swift Logistic Services Ltd";
            string compAddress = "21, Hazaribagh, Dhaka-1209";

            if (_companyRepo != null)
            {
                var comp = await _companyRepo.All().AsNoTracking().FirstOrDefaultAsync();
                if (comp != null)
                {
                    if (!string.IsNullOrWhiteSpace(comp.CompanyName))
                        compName = comp.CompanyName.Trim();

                    var addrParts = new List<string>();
                    if (!string.IsNullOrWhiteSpace(comp.Address1)) addrParts.Add(comp.Address1.Trim());
                    if (!string.IsNullOrWhiteSpace(comp.Address2)) addrParts.Add(comp.Address2.Trim());
                    if (!string.IsNullOrWhiteSpace(comp.City) && !compAddress.Contains(comp.City)) addrParts.Add(comp.City.Trim());

                    if (addrParts.Any())
                        compAddress = string.Join(", ", addrParts);
                }
            }

            // Header - Company Name (Center aligned)
            ws.Range(1, 1, 1, 7).Merge();
            ws.Cell(1, 1).Value = compName;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            // Header - Company Address (Center aligned)
            ws.Range(2, 1, 2, 7).Merge();
            ws.Cell(2, 1).Value = compAddress;
            ws.Cell(2, 1).Style.Font.FontSize = 10;
            ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            // Header - Report Title (Center aligned)
            ws.Range(3, 1, 3, 7).Merge();
            ws.Cell(3, 1).Value = "Requisition Summary Report";
            ws.Cell(3, 1).Style.Font.Bold = true;
            ws.Cell(3, 1).Style.Font.FontSize = 12;
            ws.Cell(3, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            int row = 5;

            var customerGroups = rawList
                .GroupBy(r => !string.IsNullOrWhiteSpace(r.CustomerName) ? r.CustomerName.Trim() : "Other")
                .OrderBy(g => g.Key);

            decimal grandReceiptable = 0;
            decimal grandNonReceiptable = 0;
            decimal grandTotal = 0;

            foreach (var group in customerGroups)
            {
                // Customer Group Header
                ws.Range(row, 1, row, 7).Merge();
                ws.Cell(row, 1).Value = $"Customer: {group.Key}";
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 1).Style.Font.FontSize = 11;
                ws.Cell(row, 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                ws.Cell(row, 1).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                row++;

                // Table Column Headers
                ws.Cell(row, 1).Value = "SL";
                ws.Cell(row, 2).Value = "Job No";
                ws.Cell(row, 3).Value = "Job Date";
                ws.Cell(row, 4).Value = "Shipment Mode";
                ws.Cell(row, 5).Value = "Receiptable";
                ws.Cell(row, 6).Value = "Non-Receiptable";
                ws.Cell(row, 7).Value = "Total";

                for (int c = 1; c <= 7; c++)
                {
                    ws.Cell(row, c).Style.Font.Bold = true;
                    ws.Cell(row, c).Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
                    ws.Cell(row, c).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    ws.Cell(row, c).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Cell(row, c).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }
                row++;

                int sl = 1;
                decimal subReceiptable = 0;
                decimal subNonReceiptable = 0;
                decimal subTotal = 0;

                foreach (var item in group)
                {
                    decimal rec = ParseDecimal(item.Receiptable);
                    decimal nonRec = ParseDecimal(item.NonReceiptable);
                    decimal tot = ParseDecimal(item.TotalCost);

                    ws.Cell(row, 1).Value = sl++;
                    ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    ws.Cell(row, 2).Value = item.JobNo?.Trim() ?? string.Empty;
                    ws.Cell(row, 3).Value = FormatDateDisplay(item.JobDate);
                    ws.Cell(row, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    ws.Cell(row, 4).Value = item.ShipmentMode?.Trim() ?? string.Empty;

                    ws.Cell(row, 5).Value = rec;
                    ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0.00";
                    ws.Cell(row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                    ws.Cell(row, 6).Value = nonRec;
                    ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
                    ws.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                    ws.Cell(row, 7).Value = tot;
                    ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0.00";
                    ws.Cell(row, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                    for (int c = 1; c <= 7; c++)
                    {
                        ws.Cell(row, c).Style.Border.OutsideBorder = XLBorderStyleValues.Hair;
                    }

                    subReceiptable += rec;
                    subNonReceiptable += nonRec;
                    subTotal += tot;

                    row++;
                }

                // Subtotal Row
                ws.Range(row, 1, row, 4).Merge();
                ws.Cell(row, 1).Value = "Subtotal";
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                ws.Cell(row, 5).Value = subReceiptable;
                ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0.00";
                ws.Cell(row, 5).Style.Font.Bold = true;
                ws.Cell(row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                ws.Cell(row, 6).Value = subNonReceiptable;
                ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
                ws.Cell(row, 6).Style.Font.Bold = true;
                ws.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                ws.Cell(row, 7).Value = subTotal;
                ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0.00";
                ws.Cell(row, 7).Style.Font.Bold = true;
                ws.Cell(row, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                for (int c = 1; c <= 7; c++)
                {
                    ws.Cell(row, c).Style.Border.TopBorder = XLBorderStyleValues.Thin;
                    ws.Cell(row, c).Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                    ws.Cell(row, c).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
                }

                grandReceiptable += subReceiptable;
                grandNonReceiptable += subNonReceiptable;
                grandTotal += subTotal;

                row += 2; // Spacing before next customer group
            }

            // Grand Total Row
            ws.Range(row, 1, row, 4).Merge();
            ws.Cell(row, 1).Value = "Grand Total";
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 1).Style.Font.FontSize = 11;
            ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            ws.Cell(row, 5).Value = grandReceiptable;
            ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 5).Style.Font.Bold = true;
            ws.Cell(row, 5).Style.Font.FontSize = 11;
            ws.Cell(row, 5).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            ws.Cell(row, 6).Value = grandNonReceiptable;
            ws.Cell(row, 6).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 6).Style.Font.Bold = true;
            ws.Cell(row, 6).Style.Font.FontSize = 11;
            ws.Cell(row, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            ws.Cell(row, 7).Value = grandTotal;
            ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 7).Style.Font.Bold = true;
            ws.Cell(row, 7).Style.Font.FontSize = 11;
            ws.Cell(row, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            for (int c = 1; c <= 7; c++)
            {
                ws.Cell(row, c).Style.Border.TopBorder = XLBorderStyleValues.Medium;
                ws.Cell(row, c).Style.Border.BottomBorder = XLBorderStyleValues.Double;
                ws.Cell(row, c).Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            }

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return ms.ToArray();
        }
        #endregion

        #region Helpers
        private static (DateTime? from, DateTime? to) ParseDates(string? fromDate, string? toDate)
        {
            string[] formats = { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "yyyy/MM/dd", "MM/dd/yyyy", "M/d/yyyy" };
            DateTime? f = null, t = null;

            if (!string.IsNullOrWhiteSpace(fromDate))
            {
                if (DateTime.TryParseExact(fromDate.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fd))
                    f = fd.Date;
                else if (DateTime.TryParse(fromDate.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var df))
                    f = df.Date;
            }

            if (!string.IsNullOrWhiteSpace(toDate))
            {
                if (DateTime.TryParseExact(toDate.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var td))
                    t = td.Date;
                else if (DateTime.TryParse(toDate.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                    t = dt.Date;
            }

            return (f, t);
        }

        private static string FormatDateDisplay(string? dateStr)
        {
            if (string.IsNullOrWhiteSpace(dateStr)) return string.Empty;
            string[] formats = { "yyyy/MM/dd", "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy", "M/d/yyyy" };
            if (DateTime.TryParseExact(dateStr.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ||
                DateTime.TryParse(dateStr.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ||
                DateTime.TryParse(dateStr.Trim(), out d))
            {
                return d.ToString("dd/MM/yyyy");
            }
            return dateStr.Trim();
        }

        private static string CleanCommaSeparated(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;
            var parts = input.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                             .Select(x => x.Trim())
                             .Where(x => !string.IsNullOrEmpty(x) && x != "null" && x != "undefined");
            return string.Join(",", parts);
        }

        private static HashSet<string> ParseMultiSelect(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return new HashSet<string>(
                input.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                     .Select(s => s.Trim())
                     .Where(s => !string.IsNullOrEmpty(s) && s != "null" && s != "undefined"),
                StringComparer.OrdinalIgnoreCase);
        }

        private static decimal ParseDecimal(object? val)
        {
            if (val == null) return 0m;
            if (val is decimal d) return d;
            if (val is double db) return (decimal)db;
            if (decimal.TryParse(val.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
            return 0m;
        }

        private static List<RequisitionSummaryReportItemDTO> ApplySorting(
            List<RequisitionSummaryReportItemDTO> list, string? col, string? dir)
        {
            bool desc = string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);
            return (col?.ToLowerInvariant()) switch
            {
                "jobno" => desc ? list.OrderByDescending(x => x.JobNo).ToList() : list.OrderBy(x => x.JobNo).ToList(),
                "jobdate" => desc ? list.OrderByDescending(x => x.JobDate).ToList() : list.OrderBy(x => x.JobDate).ToList(),
                "customername" => desc ? list.OrderByDescending(x => x.CustomerName).ToList() : list.OrderBy(x => x.CustomerName).ToList(),
                "porttype" => desc ? list.OrderByDescending(x => x.PortType).ToList() : list.OrderBy(x => x.PortType).ToList(),
                "shipmentmode" => desc ? list.OrderByDescending(x => x.ShipmentMode).ToList() : list.OrderBy(x => x.ShipmentMode).ToList(),
                "receiptable" => desc ? list.OrderByDescending(x => x.Receiptable).ToList() : list.OrderBy(x => x.Receiptable).ToList(),
                "nonreceiptable" => desc ? list.OrderByDescending(x => x.NonReceiptable).ToList() : list.OrderBy(x => x.NonReceiptable).ToList(),
                "total" => desc ? list.OrderByDescending(x => x.Total).ToList() : list.OrderBy(x => x.Total).ToList(),
                _ => list
            };
        }
        #endregion
    }

    #region Stored Procedure Result Mapping

    internal class SpRequisitionSummaryRow
    {
        public int? ROWNUMBER { get; set; }
        public string? CustomerName { get; set; }
        public string? JobNo { get; set; }
        public string? JobDate { get; set; }
        public string? PortType { get; set; }
        public string? ShipmentMode { get; set; }
        public object? Receiptable { get; set; }
        public object? NonReceiptable { get; set; }
        public object? TotalCost { get; set; }
        public decimal? GrandTotal { get; set; }
        public int? TotalCount { get; set; }
    }

    #endregion
}
