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
using GCTL.Core.ViewModels.CustomerRateReport;
using GCTL.Data.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GCTL.Service.CustomerRateReport
{
    public class CustomerRateReportService : ICustomerRateReportService
    {
        private readonly GCTL_ERP_DBContext _context;
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;

        public CustomerRateReportService(
            GCTL_ERP_DBContext context,
            IRepository<SalesCustomer> customerRepo,
            Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _context = context;
            _customerRepo = customerRepo;
            _cache = cache;
        }

        public async Task<List<CommonSelectModel>> GetCustomerListAsync()
        {
            return await _customerRepo.All().AsNoTracking()
                .OrderBy(c => c.CustomerName)
                .Select(c => new CommonSelectModel
                {
                    Code = c.CustomerId,
                    Name = c.CustomerName
                })
                .ToListAsync();
        }

        #region Cached full dataset (all customers built once, filtered in memory)
        private const string AllRowsCacheKey = "CustomerRateReport_AllRows";
        private static readonly TimeSpan DataCacheDuration = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan FileCacheDuration = TimeSpan.FromMinutes(1);

        private sealed class RateDataSet
        {
            public List<CustomerRateReportCustomerRowDTO> Rows { get; init; } = new();
            public Dictionary<string, CustomerRateReportCustomerRowDTO> ById { get; init; } = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> HasCosting { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private async Task<RateDataSet> GetDataSetAsync()
        {
            if (_cache == null) return await BuildDataSetAsync();

            var lazy = _cache.GetOrCreate(AllRowsCacheKey, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = DataCacheDuration;
                return new Lazy<Task<RateDataSet>>(BuildDataSetAsync, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;

            try
            {
                return await lazy.Value;
            }
            catch
            {
                _cache.Remove(AllRowsCacheKey);
                throw;
            }
        }

        private sealed class SpCustomerRateHeaderRow
        {
            public string CustomerId { get; set; } = string.Empty;
            public string CustomerName { get; set; } = string.Empty;
            public string CustomerCompany { get; set; } = string.Empty;
            public string CustomerAddress { get; set; } = string.Empty;
            public string Phone { get; set; } = string.Empty;
            public string Fax { get; set; } = string.Empty;
            public string Email { get; set; } = string.Empty;
            public string CustomerPhoto { get; set; } = string.Empty;
            public string ContactPersonFormatted { get; set; } = string.Empty;
            public bool HasCosting { get; set; }
            public decimal MinimumAgencyCommission { get; set; }
            public decimal OnInvoiceValue { get; set; }
        }

        private sealed class SpCustomerRateDetailRow
        {
            public string CustomerId { get; set; } = string.Empty;
            public string ChcId { get; set; } = string.Empty;
            public string ChcHead { get; set; } = "-";
            public decimal? BillAmount { get; set; }
        }

        /// <summary>
        /// Loads all customer rate rows via dbo.Rpt_proc_CustomerRateReport (2 result sets:
        /// customer headers + costing details) and caches the dataset in memory.
        /// </summary>
        private async Task<RateDataSet> BuildDataSetAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();

            var connStr = _context.Database.GetConnectionString();
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            using var multi = await conn.QueryMultipleAsync(
                "dbo.Rpt_proc_CustomerRateReport",
                new { CustomerIds = (string?)null },
                commandType: CommandType.StoredProcedure,
                commandTimeout: 120);

            var customers = (await multi.ReadAsync<SpCustomerRateHeaderRow>()).ToList();
            var detailList = (await multi.ReadAsync<SpCustomerRateDetailRow>()).ToList();

            var detailsByCustomer = detailList
                .GroupBy(d => d.CustomerId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            var set = new RateDataSet();
            foreach (var c in customers)
            {
                if (c.HasCosting) set.HasCosting.Add(c.CustomerId);
                detailsByCustomer.TryGetValue(c.CustomerId, out var details);
                details ??= new List<SpCustomerRateDetailRow>();

                var row = BuildRowFromSp(c, details);
                set.Rows.Add(row);
                set.ById[c.CustomerId] = row;
            }

            Console.WriteLine($"[CustomerRateReportService] SP built {set.Rows.Count} customer rows from {detailList.Count} details in {sw.ElapsedMilliseconds} ms");
            return set;
        }

        private static CustomerRateReportCustomerRowDTO BuildRowFromSp(
            SpCustomerRateHeaderRow c,
            List<SpCustomerRateDetailRow> detailsList)
        {
            string custId = c.CustomerId;
            string custName = string.IsNullOrWhiteSpace(c.CustomerName) ? custId : c.CustomerName;

            decimal totalHandling = detailsList.Sum(d => d.BillAmount ?? 0m);
            decimal minComm = c.HasCosting ? c.MinimumAgencyCommission : 0m;
            decimal onInvVal = c.HasCosting ? c.OnInvoiceValue : 0m;

            string photoUrl = string.Empty;
            if (!string.IsNullOrWhiteSpace(c.CustomerPhoto))
            {
                photoUrl = c.CustomerPhoto.StartsWith("/") || c.CustomerPhoto.StartsWith("http") || c.CustomerPhoto.StartsWith("data:")
                    ? c.CustomerPhoto
                    : $"/uploads/CRM/Image/{c.CustomerPhoto}";
            }

            var row = new CustomerRateReportCustomerRowDTO
            {
                CustomerId = custId,
                Name = custName,
                CustomerName = custName,
                CustomerCompany = c.CustomerCompany ?? string.Empty,
                Address = c.CustomerAddress ?? string.Empty,
                CustomerAddress = c.CustomerAddress ?? string.Empty,
                Phone = c.Phone ?? string.Empty,
                Fax = c.Fax ?? string.Empty,
                Email = c.Email ?? string.Empty,
                Photo = photoUrl,
                ContactPerson = c.ContactPersonFormatted ?? string.Empty,
                TotalChcItems = detailsList.Count,
                TotalHandlingAmount = totalHandling,
                FormattedHandlingAmount = totalHandling.ToString("#,##0.00", CultureInfo.InvariantCulture),
                MinAgencyCommission = minComm,
                FormattedMinAgencyCommission = minComm.ToString("#,##0.00", CultureInfo.InvariantCulture),
                OnInvoiceValue = onInvVal,
                FormattedOnInvoiceValue = $"{onInvVal.ToString("0.00", CultureInfo.InvariantCulture)}%",
                RateItems = new List<CustomerRateReportItemDTO>()
            };

            row.RateItems.Add(new CustomerRateReportItemDTO { CustomerId = custId, CustomerName = custName, Section = "A.", Particulars = "Custom Handling Charge:", FormattedAmount = string.Empty, Remarks = string.Empty, IsHeader = true });
            foreach (var detail in detailsList)
            {
                row.RateItems.Add(new CustomerRateReportItemDTO
                {
                    CustomerId = custId,
                    CustomerName = custName,
                    Section = string.Empty,
                    Particulars = string.IsNullOrWhiteSpace(detail.ChcHead) ? "-" : detail.ChcHead,
                    Amount = detail.BillAmount,
                    FormattedAmount = detail.BillAmount.HasValue ? detail.BillAmount.Value.ToString("#,##0.00", CultureInfo.InvariantCulture) : "0.00",
                    Remarks = string.Empty,
                    IsHeader = false
                });
            }
            row.RateItems.Add(new CustomerRateReportItemDTO { CustomerId = custId, CustomerName = custName, Section = "B.", Particulars = "Agency Commission:", FormattedAmount = string.Empty, Remarks = string.Empty, IsHeader = true });
            row.RateItems.Add(new CustomerRateReportItemDTO
            {
                CustomerId = custId,
                CustomerName = custName,
                Section = string.Empty,
                Particulars = "Minimum Agency Commission",
                Amount = c.HasCosting ? c.MinimumAgencyCommission : (decimal?)null,
                FormattedAmount = c.HasCosting ? c.MinimumAgencyCommission.ToString("#,##0.00", CultureInfo.InvariantCulture) : "0.00",
                Remarks = string.Empty,
                IsHeader = false
            });
            row.RateItems.Add(new CustomerRateReportItemDTO
            {
                CustomerId = custId,
                CustomerName = custName,
                Section = string.Empty,
                Particulars = "On Invoice Value",
                Amount = c.HasCosting ? c.OnInvoiceValue : (decimal?)null,
                FormattedAmount = c.HasCosting ? $"{c.OnInvoiceValue.ToString("0.00", CultureInfo.InvariantCulture)}%" : "0.00%",
                Remarks = string.Empty,
                IsHeader = false
            });

            return row;
        }

        /// <summary>Rows for the given customer IDs (all customers when none selected), sorted by ID.</summary>
        private async Task<(List<CustomerRateReportCustomerRowDTO> Rows, RateDataSet Set)> GetRowsAsync(string? customerIds, string? singleCustomerId)
        {
            var set = await GetDataSetAsync();
            var ids = ParseCustomerIds(customerIds, singleCustomerId);
            if (!ids.Any()) return (set.Rows, set);

            var rows = ids.Select(id => set.ById.TryGetValue(id, out var r) ? r : null)
                .Where(r => r != null)
                .Select(r => r!)
                .OrderBy(r => r.CustomerId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return (rows, set);
        }
        #endregion

        #region Grid / Summary
        public async Task<(List<CustomerRateReportCustomerRowDTO> Data, int TotalCount, int FilteredCount)> GetGridDataAsync(CustomerRateReportFilterVM filter)
        {
            filter ??= new CustomerRateReportFilterVM();
            var (rows, _) = await GetRowsAsync(filter.CustomerIds, filter.CustomerId);

            int totalCount = rows.Count;
            IEnumerable<CustomerRateReportCustomerRowDTO> query = rows;

            if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
            {
                var term = filter.SearchTerm.Trim();
                query = query.Where(x =>
                    x.CustomerName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.CustomerId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.CustomerAddress.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Phone.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Fax.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Email.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.ContactPerson.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.RateItems.Any(r => r.Particulars.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            var list = query.ToList();
            int filteredCount = list.Count;

            if (filter.Length.HasValue && filter.Length.Value > 0)
            {
                int start = filter.Start ?? 0;
                list = list.Skip(start).Take(filter.Length.Value).ToList();
            }

            return (list, totalCount, filteredCount);
        }

        public async Task<CustomerRateReportSummaryDTO> GetSummaryAsync(string? customerIds)
        {
            var (rows, set) = await GetRowsAsync(customerIds, null);
            var withCosting = rows.Where(r => set.HasCosting.Contains(r.CustomerId)).ToList();

            return new CustomerRateReportSummaryDTO
            {
                TotalCustomers = rows.Count,
                TotalChcItems = rows.Sum(r => r.TotalChcItems),
                TotalHandlingAmount = rows.Sum(r => r.TotalHandlingAmount),
                MinAgencyCommission = withCosting.Sum(r => r.MinAgencyCommission),
                OnInvoiceValue = withCosting.Any() ? withCosting.Average(r => r.OnInvoiceValue) : 0m
            };
        }
        #endregion

        #region Cached / Parallel Export
        private static string FileKey(string format, string? customerIds, string? customerId) =>
            "CustomerRateReport_FILE_" + format + "_" + string.Join(",", ParseCustomerIds(customerIds, customerId).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

        private Task<byte[]> GetOrBuildFileAsync(CustomerRateReportFilterVM filter, string format)
        {
            Func<Task<byte[]>> build = format == "EXCEL"
                ? () => Task.Run(() => BuildExcelAsync(filter))
                : () => Task.Run(() => BuildPdfAsync(filter));
            if (_cache == null) return build();

            var key = FileKey(format, filter.CustomerIds, filter.CustomerId);
            var lazy = _cache.GetOrCreate(key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = FileCacheDuration;
                return new Lazy<Task<byte[]>>(build, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            var task = lazy.Value;
            task.ContinueWith(_ => _cache.Remove(key), TaskContinuationOptions.OnlyOnFaulted);
            return task;
        }

        private async Task<byte[]> ExportAsync(CustomerRateReportFilterVM filter, string format)
        {
            var copy = new CustomerRateReportFilterVM { CustomerIds = filter?.CustomerIds, CustomerId = filter?.CustomerId };
            await GetDataSetAsync(); // warm shared data once

            // Build the other format on another core in the background so the next download is instant
            var other = format == "PDF" ? "EXCEL" : "PDF";
            var otherCopy = new CustomerRateReportFilterVM { CustomerIds = copy.CustomerIds, CustomerId = copy.CustomerId };
            _ = GetOrBuildFileAsync(otherCopy, other).ContinueWith(t =>
                Console.WriteLine($"[CustomerRateReportService] background {other} build failed: {t.Exception?.GetBaseException().Message}"),
                TaskContinuationOptions.OnlyOnFaulted);

            return await GetOrBuildFileAsync(copy, format);
        }

        public Task<byte[]> GeneratePdfAsync(CustomerRateReportFilterVM filter) => ExportAsync(filter ?? new CustomerRateReportFilterVM(), "PDF");

        public Task<byte[]> GenerateExcelAsync(CustomerRateReportFilterVM filter) => ExportAsync(filter ?? new CustomerRateReportFilterVM(), "EXCEL");

        private async Task<byte[]> BuildPdfAsync(CustomerRateReportFilterVM filter)
        {
            var (rows, _) = await GetRowsAsync(filter.CustomerIds, filter.CustomerId);
            var sw = System.Diagnostics.Stopwatch.StartNew();

            var pdfModel = new CustomerRateReportPdfModel
            {
                PrintDate = DateTime.Now.ToString("dd/MM/yyyy hh:mm:ss tt")
            };

            foreach (var r in rows)
            {
                var group = new CustomerRateReportCustomerGroupPdfModel
                {
                    CustomerId = r.CustomerId,
                    CustomerName = r.CustomerName,
                    CustomerAddress = r.CustomerAddress,
                    MinAgencyCommission = r.MinAgencyCommission,
                    OnInvoiceValue = r.OnInvoiceValue,
                    TotalHandlingAmount = r.TotalHandlingAmount
                };
                foreach (var item in r.RateItems)
                {
                    group.Items.Add(new CustomerRateReportItemPdfModel
                    {
                        Section = item.Section,
                        Particulars = item.Particulars,
                        Amount = item.FormattedAmount,
                        Remarks = item.Remarks,
                        IsSectionHeader = item.IsHeader
                    });
                }
                pdfModel.CustomerGroups.Add(group);
            }

            var bytes = CustomerRateReportPdfGenerator.GeneratePdf(pdfModel);
            Console.WriteLine($"[CustomerRateReportService] PDF for {rows.Count} customer(s) in {sw.ElapsedMilliseconds} ms ({bytes.Length / 1024} KB)");
            return bytes;
        }

        private async Task<byte[]> BuildExcelAsync(CustomerRateReportFilterVM filter)
        {
            var (rows, _) = await GetRowsAsync(filter.CustomerIds, filter.CustomerId);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Customer Rate Report");
            ws.ShowGridLines = true;

            ws.Column(1).Width = 8;
            ws.Column(2).Width = 45;
            ws.Column(3).Width = 20;
            ws.Column(4).Width = 25;

            ws.Range(1, 1, 1, 4).Merge();
            ws.Cell(1, 1).Value = "Swift Logistic Services Ltd";
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Range(2, 1, 2, 4).Merge();
            ws.Cell(2, 1).Value = "9th Floor, TCB Bhaban, 1 Kawran Bazar Rd, Dhaka 1215";
            ws.Cell(2, 1).Style.Font.FontSize = 10;
            ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Range(3, 1, 3, 4).Merge();
            ws.Cell(3, 1).Value = "Customer Rate Report";
            ws.Cell(3, 1).Style.Font.Bold = true;
            ws.Cell(3, 1).Style.Font.FontSize = 12;
            ws.Cell(3, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            int row = 5;
            string today = DateTime.Now.ToString("dd/MM/yyyy");

            if (!rows.Any())
            {
                ws.Range(row, 1, row, 4).Merge();
                ws.Cell(row, 1).Value = "No rate records found for the selected customer(s).";
                ws.Cell(row, 1).Style.Font.Italic = true;
                ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }

            foreach (var r in rows)
            {
                ws.Range(row, 1, row, 3).Merge();
                ws.Cell(row, 1).Value = $"Customer: {r.CustomerName}";
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 1).Style.Font.FontSize = 11;
                ws.Cell(row, 4).Value = $"Date: {today}";
                ws.Cell(row, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                row++;

                if (!string.IsNullOrWhiteSpace(r.CustomerAddress))
                {
                    ws.Range(row, 1, row, 4).Merge();
                    ws.Cell(row, 1).Value = $"Address: {r.CustomerAddress}";
                    ws.Cell(row, 1).Style.Font.FontSize = 9;
                    ws.Cell(row, 1).Style.Font.FontColor = XLColor.FromHtml("#475569");
                    row++;
                }

                // Table header
                ws.Cell(row, 2).Value = "Particulars";
                ws.Cell(row, 3).Value = "Amount (BDT)";
                ws.Cell(row, 4).Value = "Remarks";
                var hdr = ws.Range(row, 1, row, 4);
                hdr.Style.Font.Bold = true;
                hdr.Style.Fill.BackgroundColor = XLColor.FromHtml("#e2e8f0");
                hdr.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                hdr.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                hdr.Style.Border.OutsideBorderColor = XLColor.FromHtml("#94a3b8");
                hdr.Style.Border.InsideBorderColor = XLColor.FromHtml("#94a3b8");
                ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(row, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                row++;

                int blockStart = row;
                foreach (var item in r.RateItems)
                {
                    ws.Cell(row, 1).Value = item.Section;
                    ws.Cell(row, 2).Value = item.Particulars;

                    if (item.IsHeader)
                    {
                        var sec = ws.Range(row, 1, row, 4);
                        sec.Style.Font.Bold = true;
                        sec.Style.Fill.BackgroundColor = XLColor.FromHtml("#f1f5f9");
                    }
                    else if (item.Particulars == "On Invoice Value" || !item.Amount.HasValue)
                    {
                        ws.Cell(row, 3).Value = item.FormattedAmount;
                    }
                    else
                    {
                        ws.Cell(row, 3).Value = item.Amount.Value;
                        ws.Cell(row, 3).Style.NumberFormat.Format = "#,##0.00";
                    }
                    row++;
                }

                if (row > blockStart)
                {
                    var block = ws.Range(blockStart, 1, row - 1, 4);
                    block.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    block.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                    block.Style.Border.OutsideBorderColor = XLColor.FromHtml("#e2e8f0");
                    block.Style.Border.InsideBorderColor = XLColor.FromHtml("#e2e8f0");
                    ws.Range(blockStart, 1, row - 1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(blockStart, 3, row - 1, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }

                row++; // spacer
            }

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return ms.ToArray();
        }
        #endregion

        private static List<string> ParseCustomerIds(string? customerIds, string? singleCustomerId)
        {
            var raw = !string.IsNullOrWhiteSpace(customerIds) ? customerIds : singleCustomerId;
            if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
            return raw.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrEmpty(x) && x != "null" && x != "undefined")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
