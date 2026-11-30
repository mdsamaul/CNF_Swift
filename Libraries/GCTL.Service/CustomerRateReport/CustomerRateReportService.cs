using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.CustomerRateReport;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GCTL.Service.CustomerRateReport
{
    public class CustomerRateReportService : ICustomerRateReportService
    {
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly IRepository<CustomerWiseCostingEntry> _cwcRepo;
        private readonly IRepository<CustomerWiseCostingDetailsEntry> _cwcdeRepo;
        private readonly IRepository<CustomerHandilingCharge> _chcRepo;
        private readonly IRepository<SalesContactPerson> _contactPersonRepo;
        private readonly IRepository<HrmDefDesignation> _designationRepo;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;

        public CustomerRateReportService(
            IRepository<SalesCustomer> customerRepo,
            IRepository<CustomerWiseCostingEntry> cwcRepo,
            IRepository<CustomerWiseCostingDetailsEntry> cwcdeRepo,
            IRepository<CustomerHandilingCharge> chcRepo,
            IRepository<SalesContactPerson> contactPersonRepo,
            IRepository<HrmDefDesignation> designationRepo,
            Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _cache = cache;
            _customerRepo = customerRepo;
            _cwcRepo = cwcRepo;
            _cwcdeRepo = cwcdeRepo;
            _chcRepo = chcRepo;
            _contactPersonRepo = contactPersonRepo;
            _designationRepo = designationRepo;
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

        /// <summary>
        /// Builds rows for ALL customers with a handful of whole-table queries (no per-customer
        /// round-trips, no huge IN lists), then everything else filters this in memory.
        /// </summary>
        private async Task<RateDataSet> BuildDataSetAsync()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();

            var custList = await _customerRepo.All().AsNoTracking()
                .Where(c => !string.IsNullOrEmpty(c.CustomerId))
                .ToListAsync();
            var chcList = await _chcRepo.All().AsNoTracking().Where(x => !string.IsNullOrEmpty(x.Chcid)).ToListAsync();
            var desigList = await _designationRepo.All().AsNoTracking().Where(d => !string.IsNullOrEmpty(d.DesignationCode)).ToListAsync();
            var cpList = await _contactPersonRepo.All().AsNoTracking().Where(cp => !string.IsNullOrEmpty(cp.Cpid)).ToListAsync();
            var costingList = await _cwcRepo.All().AsNoTracking().Where(c => !string.IsNullOrEmpty(c.CustomerId)).ToListAsync();
            var detailList = await _cwcdeRepo.All().AsNoTracking().ToListAsync();

            var chcDict = chcList.GroupBy(x => x.Chcid).ToDictionary(g => g.Key, g => g.First().Chchead ?? g.Key);
            var designations = desigList.GroupBy(d => d.DesignationCode)
                .ToDictionary(g => g.Key, g => g.First().DesignationName ?? string.Empty, StringComparer.OrdinalIgnoreCase);
            var contactPersons = cpList.GroupBy(cp => cp.Cpid)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            // Latest costing per customer (same rule as before: highest Tc)
            var latestCosting = costingList
                .GroupBy(c => c.CustomerId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Tc).First(), StringComparer.OrdinalIgnoreCase);
            var costingOwner = latestCosting.Values
                .Where(c => !string.IsNullOrEmpty(c.CostingId))
                .GroupBy(c => c.CostingId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().CustomerId, StringComparer.OrdinalIgnoreCase);

            // Same rule as before: detail belongs to a customer if it is on the customer's latest costing
            // OR its CustomerId is that customer. One pass, DB order preserved, no duplicates.
            var detailsByCustomer = new Dictionary<string, List<CustomerWiseCostingDetailsEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in detailList)
            {
                string? byCosting = (!string.IsNullOrEmpty(d.CostingId) && costingOwner.TryGetValue(d.CostingId, out var owner)) ? owner : null;
                string? byCustomer = string.IsNullOrEmpty(d.CustomerId) ? null : d.CustomerId;

                if (byCosting != null) AddDetail(detailsByCustomer, byCosting, d);
                if (byCustomer != null && !string.Equals(byCustomer, byCosting, StringComparison.OrdinalIgnoreCase))
                    AddDetail(detailsByCustomer, byCustomer, d);
            }

            var set = new RateDataSet();
            var customers = custList.GroupBy(c => c.CustomerId, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(c => c.CustomerId, StringComparer.OrdinalIgnoreCase);

            foreach (var customer in customers)
            {
                string custId = customer.CustomerId;
                latestCosting.TryGetValue(custId, out var costing);
                if (costing != null) set.HasCosting.Add(custId);
                detailsByCustomer.TryGetValue(custId, out var details);
                details ??= new List<CustomerWiseCostingDetailsEntry>();

                var row = BuildRow(customer, costing, details, chcDict, designations, contactPersons);
                set.Rows.Add(row);
                set.ById[custId] = row;
            }

            Console.WriteLine($"[CustomerRateReportService] built {set.Rows.Count} customer rows from {detailList.Count} details in {sw.ElapsedMilliseconds} ms");
            return set;
        }

        private static void AddDetail(Dictionary<string, List<CustomerWiseCostingDetailsEntry>> map, string custId, CustomerWiseCostingDetailsEntry d)
        {
            if (!map.TryGetValue(custId, out var list))
            {
                list = new List<CustomerWiseCostingDetailsEntry>();
                map[custId] = list;
            }
            list.Add(d);
        }

        private static CustomerRateReportCustomerRowDTO BuildRow(
            SalesCustomer customer,
            CustomerWiseCostingEntry? costing,
            List<CustomerWiseCostingDetailsEntry> detailsList,
            Dictionary<string, string> chcDict,
            Dictionary<string, string> designations,
            Dictionary<string, SalesContactPerson> contactPersons)
        {
            string custId = customer.CustomerId;
            string custName = customer.CustomerName ?? custId;

            decimal totalHandling = detailsList.Sum(d => d.BillAmount ?? 0m);
            decimal minComm = costing?.MinimumAgencyCommission ?? 0m;
            decimal onInvVal = costing?.OnInvoiceValue ?? 0m;

            string photoUrl = string.Empty;
            if (!string.IsNullOrWhiteSpace(customer.CustomerPhoto))
            {
                photoUrl = customer.CustomerPhoto.StartsWith("/") || customer.CustomerPhoto.StartsWith("http") || customer.CustomerPhoto.StartsWith("data:")
                    ? customer.CustomerPhoto
                    : $"/uploads/CRM/Image/{customer.CustomerPhoto}";
            }

            string contactPersonFormatted = string.Empty;
            if (!string.IsNullOrWhiteSpace(customer.ContactPerson))
            {
                var lines = new List<string>();
                foreach (var cpId in customer.ContactPerson.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0))
                {
                    if (!contactPersons.TryGetValue(cpId, out var cp)) continue;
                    string desig = (!string.IsNullOrEmpty(cp.DesignationCode) && designations.TryGetValue(cp.DesignationCode, out var dName)) ? dName : string.Empty;
                    var line = string.Join(", ", new[] { cp.ContactPersonName, desig, cp.ContactPersonMobile, cp.ContactPersonEmail }
                        .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
                    if (!string.IsNullOrWhiteSpace(line)) lines.Add(line);
                }
                if (lines.Any()) contactPersonFormatted = string.Join(",\r\n", lines);
            }
            if (string.IsNullOrWhiteSpace(contactPersonFormatted))
            {
                contactPersonFormatted = customer.ContatPerson1 ?? string.Empty;
            }

            var row = new CustomerRateReportCustomerRowDTO
            {
                CustomerId = custId,
                Name = custName,
                CustomerName = custName,
                CustomerCompany = customer.CustomerCompany ?? string.Empty,
                Address = customer.CustomerAddress ?? string.Empty,
                CustomerAddress = customer.CustomerAddress ?? string.Empty,
                Phone = customer.Phone ?? string.Empty,
                Fax = customer.Fax ?? string.Empty,
                Email = customer.Email ?? string.Empty,
                Photo = photoUrl,
                ContactPerson = contactPersonFormatted,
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
                string headName = (!string.IsNullOrEmpty(detail.Chcid) && chcDict.TryGetValue(detail.Chcid, out var h)) ? h : (detail.Chcid ?? "-");
                row.RateItems.Add(new CustomerRateReportItemDTO
                {
                    CustomerId = custId,
                    CustomerName = custName,
                    Section = string.Empty,
                    Particulars = headName,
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
                Amount = costing?.MinimumAgencyCommission,
                FormattedAmount = costing != null ? costing.MinimumAgencyCommission.ToString("#,##0.00", CultureInfo.InvariantCulture) : "0.00",
                Remarks = string.Empty,
                IsHeader = false
            });
            row.RateItems.Add(new CustomerRateReportItemDTO
            {
                CustomerId = custId,
                CustomerName = custName,
                Section = string.Empty,
                Particulars = "On Invoice Value",
                Amount = costing?.OnInvoiceValue,
                FormattedAmount = costing != null ? $"{costing.OnInvoiceValue.ToString("0.00", CultureInfo.InvariantCulture)}%" : "0.00%",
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
