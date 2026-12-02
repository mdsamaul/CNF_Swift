using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Finance.GeneralLedgerReport;
using GCTL.Data.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using QuestPDF.Fluent;

namespace GCTL.Service.Finance.GeneralLedgerReport
{
    public class GeneralLedgerReportService : IGeneralLedgerReportService
    {
        private readonly GCTL_ERP_DBContext _context;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan DataCacheDuration = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan FileCacheDuration = TimeSpan.FromMinutes(1);

        public GeneralLedgerReportService(GCTL_ERP_DBContext context, Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _context = context;
            _cache = cache;
        }

        #region Cache helpers
        private static string ReportKey(GeneralLedgerReportFilterVM f)
        {
            var codes = new List<string>();
            if (f.GeneralLedgerCodeNos != null) codes.AddRange(f.GeneralLedgerCodeNos.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
            if (!string.IsNullOrWhiteSpace(f.GeneralLedgerCodeNo)) codes.Add(f.GeneralLedgerCodeNo.Trim());
            var codeKey = string.Join(",", codes.SelectMany(c => c.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                .Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase));
            return string.Join("|", "GLReport", f.CompanyCode?.Trim(), f.BranchCode?.Trim(), codeKey,
                f.FromDate?.ToString("yyyyMMdd"), f.ToDate?.ToString("yyyyMMdd"));
        }

        /// <summary>
        /// Cached per filter for 5 minutes: grid, PDF and Excel share one load. Concurrent identical
        /// requests share the in-flight load. (No Task.Run: the load uses the scoped DbContext.)
        /// The returned report is treated as read-only by all callers.
        /// </summary>
        public async Task<GeneralLedgerReportVM> GetLedgerReportAsync(GeneralLedgerReportFilterVM filter)
        {
            filter ??= new GeneralLedgerReportFilterVM();
            if (_cache == null) return await LoadLedgerReportAsync(filter);

            var key = ReportKey(filter);
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = DataCacheDuration;
                return new Lazy<Task<GeneralLedgerReportVM>>(async () =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var r = await LoadLedgerReportAsync(filter);
                    Console.WriteLine($"[GeneralLedgerReportService] report loaded ({r.Items?.Count ?? 0} rows) in {sw.ElapsedMilliseconds} ms");
                    return r;
                }, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;

            try
            {
                return await lazy.Value;
            }
            catch
            {
                _cache.Remove(key);
                throw;
            }
        }

        private Task<byte[]> GetOrBuildFileAsync(GeneralLedgerReportVM data, GeneralLedgerReportFilterVM filter, string format)
        {
            // Pure CPU work on already-loaded data => safe on another core
            Func<Task<byte[]>> build = format == "EXCEL"
                ? () => Task.Run(() => BuildExcelAsync(data))
                : () => Task.Run(() => new GeneralLedgerPdf(data).GeneratePdf());
            if (_cache == null) return build();

            var key = "FILE|" + format + "|" + ReportKey(filter);
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = FileCacheDuration;
                return new Lazy<Task<byte[]>>(build, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            var task = lazy.Value;
            task.ContinueWith(_ => _cache.Remove(key), TaskContinuationOptions.OnlyOnFaulted);
            return task;
        }

        private async Task<byte[]> ExportCachedAsync(GeneralLedgerReportFilterVM filter, string format)
        {
            filter ??= new GeneralLedgerReportFilterVM();
            var data = await GetLedgerReportAsync(filter);

            // Pre-build the other format on another core so the next click is instant
            var other = format == "PDF" ? "EXCEL" : "PDF";
            if (_cache != null)
            {
                _ = GetOrBuildFileAsync(data, filter, other).ContinueWith(t =>
                    Console.WriteLine($"[GeneralLedgerReportService] background {other} build failed: {t.Exception?.GetBaseException().Message}"),
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bytes = await GetOrBuildFileAsync(data, filter, format);
            Console.WriteLine($"[GeneralLedgerReportService] {format} ready in {sw.ElapsedMilliseconds} ms ({bytes.Length / 1024} KB)");
            return bytes;
        }
        #endregion

        public async Task<List<CommonSelectVM>> GetCompaniesAsync()
        {
            try
            {
                return await _context.CoreCompanies
                    .OrderBy(o => o.CompanyName)
                    .Select(o => new CommonSelectVM
                    {
                        Id = 1,
                        Code = o.CompanyCode,
                        Name = o.CompanyName
                    })
                    .ToListAsync();
            }
            catch
            {
                return new List<CommonSelectVM>
                {
                    new() { Id = 1, Code = "001", Name = "Swift Logistic Services Ltd" }
                };
            }
        }

        public async Task<List<CommonSelectVM>> GetBranchesAsync(string? companyCode = null)
        {
            try
            {
                var query = _context.CoreBranches.AsQueryable();
                if (!string.IsNullOrEmpty(companyCode) && companyCode != "0" && companyCode != "All")
                {
                    query = query.Where(b => b.CompanyCode == companyCode);
                }

                return await query
                    .OrderBy(b => b.BranchName)
                    .Select(b => new CommonSelectVM
                    {
                        Id = (int)b.AutoId,
                        Code = b.BranchCode,
                        Name = b.BranchName
                    })
                    .ToListAsync();
            }
            catch
            {
                return new List<CommonSelectVM>();
            }
        }

        public async Task<List<CommonSelectVM>> GetAccountHeadsAsync()
        {
            var groups = new Dictionary<string, string>();
            var controls = new Dictionary<string, string>();
            var subsidiaries = new Dictionary<string, string>();

            try { groups = await _context.AccGroupLedgers.AsNoTracking().ToDictionaryAsync(x => x.GroupLedgerCodeNo, x => x.GroupLedgerName); } catch { }
            try { controls = await _context.AccControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.ControlLedgerCodeNo, x => x.ControlLedgerName); } catch { }
            try { subsidiaries = await _context.AccSubsidiaryLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubsidiaryLedgerCodeNo ?? x.SusidiaryLedgerCodeNo ?? string.Empty, x => x.SubsidiaryLedgerName); } catch { }

            var (resolveGlName, _) = await GetGlNameResolversAsync();

            var gls = await _context.AccGeneralLedgers
                .Where(g => (g.IsActive == null || g.IsActive == "1" || g.IsActive == "Y"))
                .OrderBy(g => g.GeneralLedgerCodeNo)
                .AsNoTracking()
                .ToListAsync();

            return gls.Select(g =>
            {
                string grpName = g.GroupLedgerCodeNo != null && groups.TryGetValue(g.GroupLedgerCodeNo, out var gn) ? gn : "";
                string ctlName = g.ControlLedgerCodeNo != null && controls.TryGetValue(g.ControlLedgerCodeNo, out var cn) ? cn : "";
                string subName = g.SubsidiaryLedgerCodeNo != null && subsidiaries.TryGetValue(g.SubsidiaryLedgerCodeNo, out var sn) ? sn : "";

                string groupLabel;
                if (!string.IsNullOrEmpty(subName) && !string.IsNullOrEmpty(grpName))
                {
                    if (subName.IndexOf("Trade Receivable", StringComparison.OrdinalIgnoreCase) >= 0 || subName.IndexOf("Customer", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        groupLabel = $"{grpName} › {subName} (Customers)";
                    }
                    else if (subName.IndexOf("Trade Payable", StringComparison.OrdinalIgnoreCase) >= 0 || subName.IndexOf("Supplier", StringComparison.OrdinalIgnoreCase) >= 0 || subName.IndexOf("Trade Creditors", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        groupLabel = $"{grpName} › {subName} (Suppliers)";
                    }
                    else
                    {
                        groupLabel = $"{grpName} › {subName}";
                    }
                }
                else if (!string.IsNullOrEmpty(grpName) && !string.IsNullOrEmpty(ctlName))
                {
                    groupLabel = $"{grpName} › {ctlName}";
                }
                else
                {
                    groupLabel = !string.IsNullOrEmpty(grpName) ? grpName : (!string.IsNullOrEmpty(ctlName) ? ctlName : "General");
                }

                var resolvedName = resolveGlName(g.GeneralLedgerName);

                return new CommonSelectVM
                {
                    Code = g.GeneralLedgerCodeNo,
                    Name = g.GeneralLedgerCodeNo + " – " + resolvedName,
                    GroupName = groupLabel
                };
            }).ToList();
        }

        private sealed class GlSpHeaderRow
        {
            public string? CompanyName { get; set; }
            public string? BranchName { get; set; }
            public string? AccountCode { get; set; }
            public string? AccountName { get; set; }
            public string? HierarchyPath { get; set; }
            public DateTime FromDate { get; set; }
            public DateTime ToDate { get; set; }
            public decimal OpeningBalance { get; set; }
            public decimal TotalDebit { get; set; }
            public decimal TotalCredit { get; set; }
            public decimal ClosingBalance { get; set; }
        }

        private async Task<GeneralLedgerReportVM> LoadLedgerReportAsync(GeneralLedgerReportFilterVM filter)
        {
            var report = new GeneralLedgerReportVM();
            filter ??= new GeneralLedgerReportFilterVM();

            var now = DateTime.Today;
            var defaultFrom = now.AddMonths(-3);
            var fromDate = (filter.FromDate.HasValue && filter.FromDate.Value.Year > 1900)
                ? filter.FromDate.Value.Date
                : defaultFrom;
            var toDate = (filter.ToDate.HasValue && filter.ToDate.Value.Year > 1900)
                ? filter.ToDate.Value.Date
                : now;

            report.FromDate = fromDate;
            report.ToDate = toDate;

            var reqCodes = new List<string>();
            if (filter.GeneralLedgerCodeNos != null && filter.GeneralLedgerCodeNos.Any())
            {
                foreach (var c in filter.GeneralLedgerCodeNos)
                {
                    if (!string.IsNullOrWhiteSpace(c) && !c.Equals("All", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var p in c.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var tp = p.Trim();
                            if (!string.IsNullOrEmpty(tp) && !tp.Equals("All", StringComparison.OrdinalIgnoreCase) && !reqCodes.Contains(tp, StringComparer.OrdinalIgnoreCase))
                                reqCodes.Add(tp);
                        }
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(filter.GeneralLedgerCodeNo) && !filter.GeneralLedgerCodeNo.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var p in filter.GeneralLedgerCodeNo.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var tp = p.Trim();
                    if (!string.IsNullOrEmpty(tp) && !tp.Equals("All", StringComparison.OrdinalIgnoreCase) && !reqCodes.Contains(tp, StringComparer.OrdinalIgnoreCase))
                        reqCodes.Add(tp);
                }
            }

            string? accountCodesCsv = reqCodes.Count > 0 ? string.Join(",", reqCodes) : null;
            string? companyCode = (!string.IsNullOrWhiteSpace(filter.CompanyCode) && filter.CompanyCode != "0" && !filter.CompanyCode.Equals("All", StringComparison.OrdinalIgnoreCase))
                ? filter.CompanyCode.Trim() : null;
            string? branchCode = (!string.IsNullOrWhiteSpace(filter.BranchCode) && !filter.BranchCode.Equals("All", StringComparison.OrdinalIgnoreCase))
                ? filter.BranchCode.Trim() : null;

            var connStr = _context.Database.GetConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            using var multi = await conn.QueryMultipleAsync(
                "dbo.Rpt_proc_GeneralLedgerReport",
                new
                {
                    CompanyCode = companyCode,
                    BranchCode = branchCode,
                    AccountCodes = accountCodesCsv,
                    FromDate = fromDate,
                    ToDate = toDate
                },
                commandType: CommandType.StoredProcedure,
                commandTimeout: 180);

            var header = await multi.ReadFirstOrDefaultAsync<GlSpHeaderRow>();
            var items = (await multi.ReadAsync<GeneralLedgerItemVM>()).ToList();

            if (header != null)
            {
                report.CompanyName = header.CompanyName ?? "Swift Logistic Services Ltd";
                report.BranchName = header.BranchName ?? "All Branches";
                report.AccountCode = header.AccountCode ?? "";
                report.AccountName = header.AccountName ?? "";
                report.HierarchyPath = header.HierarchyPath ?? "";
                report.FromDate = header.FromDate;
                report.ToDate = header.ToDate;
                report.OpeningBalance = header.OpeningBalance;
                report.OpeningBalanceFormatted = FormatDrCr(header.OpeningBalance);
                report.TotalDebit = header.TotalDebit;
                report.TotalCredit = header.TotalCredit;
                report.ClosingBalance = header.ClosingBalance;
                report.ClosingBalanceFormatted = FormatDrCr(header.ClosingBalance);
            }

            report.Items = items;
            return report;
        }

        public Task<byte[]> ExportExcelAsync(GeneralLedgerReportFilterVM filter) => ExportCachedAsync(filter, "EXCEL");

        private async Task<byte[]> BuildExcelAsync(GeneralLedgerReportVM data)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var package = new ExcelPackage();
            var ws = package.Workbook.Worksheets.Add("General Ledger");

            // Title Header
            ws.Cells["A1:H1"].Merge = true;
            ws.Cells["A1"].Value = data.CompanyName;
            ws.Cells["A1"].Style.Font.Size = 16;
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A2:H2"].Merge = true;
            ws.Cells["A2"].Value = "GENERAL LEDGER REPORT";
            ws.Cells["A2"].Style.Font.Size = 13;
            ws.Cells["A2"].Style.Font.Bold = true;
            ws.Cells["A2"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A3:H3"].Merge = true;
            ws.Cells["A3"].Value = $"Period: {data.PeriodFormatted}  |  Branch: {data.BranchName}";
            ws.Cells["A3"].Style.Font.Size = 10;
            ws.Cells["A3"].Style.Font.Italic = true;
            ws.Cells["A3"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            // Account Meta
            ws.Cells["A5"].Value = "Account Head:";
            ws.Cells["A5"].Style.Font.Bold = true;
            ws.Cells["B5:E5"].Merge = true;
            ws.Cells["B5"].Value = $"{data.AccountCode} - {data.AccountName}";

            ws.Cells["F5"].Value = "Opening Balance:";
            ws.Cells["F5"].Style.Font.Bold = true;
            ws.Cells["G5:H5"].Merge = true;
            ws.Cells["G5"].Value = data.OpeningBalanceFormatted;
            ws.Cells["G5"].Style.Font.Bold = true;

            ws.Cells["A6"].Value = "Hierarchy:";
            ws.Cells["A6"].Style.Font.Bold = true;
            ws.Cells["B6:H6"].Merge = true;
            ws.Cells["B6"].Value = data.HierarchyPath;

            // Table Column Headers
            int row = 8;
            string[] headers = { "Date", "Voucher No", "Inv-Cha.", "Narration", "Counter Head", "Debit (৳)", "Credit (৳)", "Balance (৳)" };
            for (int i = 0; i < headers.Length; i++)
            {
                ws.Cells[row, i + 1].Value = headers[i];
            }

            using (var rng = ws.Cells[row, 1, row, headers.Length])
            {
                rng.Style.Font.Bold = true;
                rng.Style.Fill.PatternType = ExcelFillStyle.Solid;
                rng.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(14, 90, 74));
                rng.Style.Font.Color.SetColor(System.Drawing.Color.White);
                rng.Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            }
            ws.Cells[row, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;

            // Opening Balance Row
            row++;
            ws.Cells[row, 1].Value = data.FromDateFormatted;
            ws.Cells[row, 4].Value = "Balance Forward";
            ws.Cells[row, 4].Style.Font.Bold = true;
            if (data.OpeningBalance > 0)
                ws.Cells[row, 6].Value = data.OpeningBalance.ToString("N2");
            else if (data.OpeningBalance < 0)
                ws.Cells[row, 7].Value = Math.Abs(data.OpeningBalance).ToString("N2");
            ws.Cells[row, 8].Value = data.OpeningBalanceFormatted;
            ws.Cells[row, 8].Style.Font.Bold = true;
            ws.Cells[row, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            using (var rng = ws.Cells[row, 1, row, 8])
            {
                rng.Style.Fill.PatternType = ExcelFillStyle.Solid;
                rng.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(241, 245, 242));
            }

            // Transaction Data Rows
            foreach (var item in data.Items)
            {
                row++;
                ws.Cells[row, 1].Value = item.DateFormatted;
                ws.Cells[row, 2].Value = item.VoucherNo;
                ws.Cells[row, 3].Value = item.InvoiceNo ?? "";
                ws.Cells[row, 4].Value = item.Narration;
                ws.Cells[row, 5].Value = item.CounterHead ?? "";
                ws.Cells[row, 6].Value = item.Debit > 0 ? item.Debit.ToString("N2") : "0.00";
                ws.Cells[row, 7].Value = item.Credit > 0 ? item.Credit.ToString("N2") : "0.00";
                ws.Cells[row, 8].Value = item.RunningBalanceFormatted;
            }
            // Right-align the amount columns for all transaction rows at once
            if (data.Items != null && data.Items.Count > 0)
            {
                ws.Cells[row - data.Items.Count + 1, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            }

            // Total / Closing Row
            row++;
            ws.Cells[row, 1, row, 5].Merge = true;
            ws.Cells[row, 1].Value = "Total";
            var totDr = data.TotalDebit + (data.OpeningBalance > 0 ? data.OpeningBalance : 0);
            var totCr = data.TotalCredit + (data.OpeningBalance < 0 ? Math.Abs(data.OpeningBalance) : 0);
            ws.Cells[row, 6].Value = totDr.ToString("N2");
            ws.Cells[row, 7].Value = totCr.ToString("N2");
            ws.Cells[row, 8].Value = data.ClosingBalanceFormatted;

            using (var rng = ws.Cells[row, 1, row, 8])
            {
                rng.Style.Font.Bold = true;
                rng.Style.Fill.PatternType = ExcelFillStyle.Solid;
                rng.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(241, 245, 242));
                rng.Style.Border.Top.Style = ExcelBorderStyle.Medium;
                rng.Style.Border.Bottom.Style = ExcelBorderStyle.Double;
            }
            ws.Cells[row, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;

            // Fixed widths (AutoFitColumns measures every cell; slow for long ledgers)
            double[] widths = { 12, 18, 14, 50, 32, 16, 16, 20 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
            ws.Column(4).Style.WrapText = true;
            return await package.GetAsByteArrayAsync();
        }

        public Task<byte[]> GeneratePdfAsync(GeneralLedgerReportFilterVM filter) => ExportCachedAsync(filter, "PDF");

        private async Task<(Func<string?, string> resolveName, Func<string?, string?> resolveShortName)> GetGlNameResolversAsync()
        {
            var custLookup = new Dictionary<string, (string Name, string? Short)>(StringComparer.OrdinalIgnoreCase);
            var bankLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var expLookup = new Dictionary<string, (string Name, string? Short)>(StringComparer.OrdinalIgnoreCase);
            var supLookup = new Dictionary<string, (string Name, string? Short)>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var customers = await _context.SalesCustomers
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.CustomerId))
                    .Select(x => new { x.CustomerId, x.CustomerName, x.ShortName })
                    .ToListAsync();
                foreach (var c in customers)
                {
                    var id = c.CustomerId.Trim();
                    var disp = !string.IsNullOrWhiteSpace(c.CustomerName)
                        ? $"{c.CustomerName.Trim()} ({id})"
                        : id;
                    custLookup[id] = (disp, c.ShortName);
                }
            }
            catch { /* best-effort */ }

            try
            {
                var banks = await _context.CoreBankAccountInformations
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.AccountNo))
                    .Select(x => new { x.AccountNo, x.AccountName })
                    .ToListAsync();
                foreach (var b in banks)
                {
                    var no = b.AccountNo.Trim();
                    var disp = !string.IsNullOrWhiteSpace(b.AccountName)
                        ? $"{b.AccountName.Trim()} ({no})"
                        : no;
                    bankLookup[no] = disp;
                }
            }
            catch { /* best-effort */ }

            try
            {
                var expHeads = await _context.CfDefExpenseHeads
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.ExpenseHeadId))
                    .Select(x => new { x.ExpenseHeadId, x.ExpenseHead, x.ShortName })
                    .ToListAsync();
                foreach (var e in expHeads)
                {
                    var id = e.ExpenseHeadId.Trim();
                    var disp = !string.IsNullOrWhiteSpace(e.ExpenseHead)
                        ? $"{e.ExpenseHead.Trim()} ({id})"
                        : id;
                    expLookup[id] = (disp, e.ShortName);
                }
            }
            catch { /* best-effort */ }

            try
            {
                var suppliers = await _context.RmgDefSuppliers
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.SupplierId))
                    .Select(x => new { x.SupplierId, x.SupplierName, x.SupplierCode })
                    .ToListAsync();
                foreach (var s in suppliers)
                {
                    var id = s.SupplierId.Trim();
                    var disp = !string.IsNullOrWhiteSpace(s.SupplierName)
                        ? $"{s.SupplierName.Trim()} ({id})"
                        : id;
                    supLookup[id] = (disp, s.SupplierCode);
                }
            }
            catch { /* best-effort */ }

            string ResolveName(string? rawName)
            {
                if (string.IsNullOrWhiteSpace(rawName)) return string.Empty;
                var trimmed = rawName.Trim();

                if (custLookup.TryGetValue(trimmed, out var c)) return c.Name;
                if (bankLookup.TryGetValue(trimmed, out var b)) return b;
                if (expLookup.TryGetValue(trimmed, out var e)) return e.Name;
                if (supLookup.TryGetValue(trimmed, out var s)) return s.Name;

                var openIdx = trimmed.LastIndexOf('(');
                var closeIdx = trimmed.LastIndexOf(')');
                if (openIdx >= 0 && closeIdx > openIdx)
                {
                    var inside = trimmed.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
                    if (custLookup.TryGetValue(inside, out var c2)) return c2.Name;
                    if (bankLookup.TryGetValue(inside, out var b2)) return b2;
                    if (expLookup.TryGetValue(inside, out var e2)) return e2.Name;
                    if (supLookup.TryGetValue(inside, out var s2)) return s2.Name;
                }

                return trimmed;
            }

            string? ResolveShort(string? rawName)
            {
                if (string.IsNullOrWhiteSpace(rawName)) return null;
                var trimmed = rawName.Trim();

                if (custLookup.TryGetValue(trimmed, out var c)) return c.Short;
                if (expLookup.TryGetValue(trimmed, out var e)) return e.Short;
                if (supLookup.TryGetValue(trimmed, out var s)) return s.Short;

                var openIdx = trimmed.LastIndexOf('(');
                var closeIdx = trimmed.LastIndexOf(')');
                if (openIdx >= 0 && closeIdx > openIdx)
                {
                    var inside = trimmed.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
                    if (custLookup.TryGetValue(inside, out var c2)) return c2.Short;
                    if (expLookup.TryGetValue(inside, out var e2)) return e2.Short;
                    if (supLookup.TryGetValue(inside, out var s2)) return s2.Short;
                }

                return null;
            }

            return (ResolveName, ResolveShort);
        }

        private static string FormatDrCr(decimal amount)
        {
            decimal rounded = Math.Round(amount, 2);
            if (Math.Abs(rounded) < 0.005m)
                return "0.00";

            if (rounded > 0)
                return rounded.ToString("N2") + " Dr";

            return Math.Abs(rounded).ToString("N2") + " Cr";
        }
    }
}
