using Dapper;
using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels.ClearAndF.BillEntry;
using GCTL.Core.ViewModels.Common;
using GCTL.Data.Models;
using GCTL.Service.Pagination;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.Service.BillService
{
    public class JobBillEntryReportService : IJobBillEntryReportService
    {
        private readonly IRepository<CfBillEntry> _billEntryRepository;
        private readonly IRepository<CfBillEntryDetailsChchead> _billChcRepository;
        private readonly IRepository<CfBillEntryDetail> _billDetailRepository;
        private readonly IRepository<SalesCustomer> _customerRepository;
        private readonly IRepository<CfDefExpenseType> _shipmentModeRepository;
        private readonly IRepository<GCTL.Data.Models.SepDocumentation>? _sepDocumentationRepository;
        private readonly IRepository<CfDefExpenseHead>? _expHeadRepository;
        private readonly IRepository<RmgProdDefUnitType>? _unitRepository;
        private readonly IRepository<SalesDefPortName>? _portNameRepository;
        private readonly IRepository<CaDefCurrency>? _currencyRepository;
        private readonly IRepository<AccVoucherEntry>? _voucherEntryRepository;
        private readonly IRepository<CoreBranch>? _branchRepository;
        private readonly string? _connectionString;
        private readonly IServiceScopeFactory? _scopeFactory;

        public JobBillEntryReportService(
            IRepository<CfBillEntry> billEntryRepository,
            IRepository<CfBillEntryDetailsChchead> billChcRepository,
            IRepository<CfBillEntryDetail> billDetailRepository,
            IRepository<SalesCustomer> customerRepository,
            IRepository<CfDefExpenseType> shipmentModeRepository,
            IRepository<GCTL.Data.Models.SepDocumentation>? sepDocumentationRepository = null,
            IRepository<CfDefExpenseHead>? expHeadRepository = null,
            IRepository<RmgProdDefUnitType>? unitRepository = null,
            IRepository<SalesDefPortName>? portNameRepository = null,
            IRepository<CaDefCurrency>? currencyRepository = null,
            IRepository<AccVoucherEntry>? voucherEntryRepository = null,
            IRepository<CoreBranch>? branchRepository = null,
            IConfiguration? configuration = null)
        {
            _billEntryRepository = billEntryRepository;
            _billChcRepository = billChcRepository;
            _billDetailRepository = billDetailRepository;
            _customerRepository = customerRepository;
            _shipmentModeRepository = shipmentModeRepository;
            _sepDocumentationRepository = sepDocumentationRepository;
            _expHeadRepository = expHeadRepository;
            _unitRepository = unitRepository;
            _portNameRepository = portNameRepository;
            _currencyRepository = currencyRepository;
            _voucherEntryRepository = voucherEntryRepository;
            _branchRepository = branchRepository;
            Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null;
            if (configuration != null)
            {
                _connectionString = configuration.GetConnectionString("connection")
                    ?? configuration.GetConnectionString("DefaultConnection")
                    ?? configuration.GetConnectionString("GCTLConnection");
            }
        }

        #region Cache (1 minute): grid pages, KPI summary, filter options and PDF
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);
        private IServiceScopeFactory? scopeFactory;

        private static string FilterKey(JobBillEntryReportFilterVM f) =>
            string.Join("|", f.FromDate?.Trim(), f.ToDate?.Trim(), f.BranchCode?.Trim(), f.ShipmentModes?.Trim(),
                f.CustomerIds?.Trim(), f.BillNos?.Trim(), f.SearchTerm?.Trim());

        /// <summary>
        /// Generic per-key cache; concurrent identical requests share the same in-flight load.
        /// No Task.Run: loads use the request's scoped repositories/DbContext.
        /// </summary>
        private async Task<T> GetCachedAsync<T>(string key, Func<Task<T>> load)
        {
            if (_cache == null) return await load();

            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                return new Lazy<Task<T>>(load, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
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

        public Task<JobBillEntryReportFilterOptionsDTO> GetFilterOptionsAsync(string? fromDate, string? toDate, string? branchCode = null, string? shipmentModes = null, string? customerIds = null)
            => GetCachedAsync($"JobBill|Options|{fromDate}|{toDate}|{branchCode}|{shipmentModes}|{customerIds}",
                () => LoadFilterOptionsAsync(fromDate, toDate, branchCode, shipmentModes, customerIds));

        public Task<JobBillEntryReportSummaryDTO> GetSummaryAsync(JobBillEntryReportFilterVM filter)
        {
            filter ??= new JobBillEntryReportFilterVM();
            return GetCachedAsync("JobBill|Summary|" + FilterKey(filter), () => LoadSummaryAsync(filter));
        }

        public Task<PaginationResponse<JobBillEntryReportItemDTO>> GetGridDataAsync(JobBillEntryReportFilterVM filter)
        {
            filter ??= new JobBillEntryReportFilterVM();
            // Paging + sorting are part of the key: going back to a page or re-sorting is instant
            var key = $"JobBill|Grid|{FilterKey(filter)}|{filter.Start}|{filter.Length}|{filter.PageNumber}|{filter.PageSize}|{filter.SortColumn}|{filter.SortOrder}";
            return GetCachedAsync(key, () => LoadGridDataAsync(filter));
        }

        public async Task<byte[]> GeneratePdfAsync(JobBillEntryReportFilterVM filter)
        {
            filter ??= new JobBillEntryReportFilterVM();
            var key = $"JobBill|PDF|{FilterKey(filter)}|{filter.SelectedBillNos?.Trim()}";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bytes = await GetCachedAsync(key, () => BuildPdfAsync(filter));
            Console.WriteLine($"[JobBillEntryReportService] PDF ready in {sw.ElapsedMilliseconds} ms ({bytes.Length / 1024} KB)");
            return bytes;
        }
        #endregion

        public async Task<List<string>> GetBillNumbersAsync()
        {
            return await _billEntryRepository.All().AsNoTracking()
                .Where(b => !string.IsNullOrEmpty(b.BillNo))
                .Select(b => b.BillNo)
                .Distinct()
                .OrderBy(b => b)
                .ToListAsync();
        }

        private async Task<JobBillEntryReportFilterOptionsDTO> LoadFilterOptionsAsync(string? fromDate, string? toDate, string? branchCode = null, string? shipmentModes = null, string? customerIds = null)
        {
            var result = new JobBillEntryReportFilterOptionsDTO();
            try
            {
                // 0. Branches from Core_Branch master table
                if (_branchRepository != null)
                {
                    result.Branches = await _branchRepository.All().AsNoTracking()
                        .Where(b => !string.IsNullOrEmpty(b.BranchCode) && !string.IsNullOrEmpty(b.BranchName))
                        .OrderBy(b => b.BranchName)
                        .Select(b => new CommonSelectModel
                        {
                            Code = b.BranchCode,
                            Name = b.BranchName
                        })
                        .ToListAsync();
                }

                var query = _billEntryRepository.All().AsNoTracking();
                var (from, to) = ParseDates(fromDate, toDate);
                if (from.HasValue)
                {
                    query = query.Where(b => b.BillDate >= from.Value.Date);
                }
                if (to.HasValue)
                {
                    var nextDay = to.Value.Date.AddDays(1);
                    query = query.Where(b => b.BillDate < nextDay);
                }

                if (!string.IsNullOrWhiteSpace(branchCode) && !string.Equals(branchCode, "ALL", StringComparison.OrdinalIgnoreCase))
                {
                    var bCode = branchCode.Trim();
                    query = query.Where(b =>
                        (b.CompanyCode != null && b.CompanyCode == bCode) ||
                        (bCode == "02" && b.JobNo != null && b.JobNo.Contains("Ctg")) ||
                        (bCode == "03" && ((b.JobNo != null && b.JobNo.Contains("Dha")) || (b.ExpenseTypeId != null && (b.ExpenseTypeId == "0001" || b.ExpenseTypeId == "0002" || b.ExpenseTypeId == "0003")))) ||
                        (bCode == "04" && b.JobNo != null && b.JobNo.Contains("Pangaon"))
                    );
                }

                // 1. Shipment Modes from available bills in date range
                var modeIds = await query
                    .Where(b => !string.IsNullOrEmpty(b.ExpenseTypeId))
                    .Select(b => b.ExpenseTypeId)
                    .Distinct()
                    .ToListAsync();

                if (modeIds.Any())
                {
                    var modes = await _shipmentModeRepository.All().AsNoTracking()
                        .Where(m => modeIds.Contains(m.ExpenseTypeId))
                        .Select(m => new CommonSelectModel
                        {
                            Code = m.ExpenseTypeId,
                            Name = !string.IsNullOrEmpty(m.ExpenseType) ? m.ExpenseType : m.ExpenseTypeId
                        })
                        .ToListAsync();

                    var foundIds = new HashSet<string>(modes.Select(m => m.Code), StringComparer.OrdinalIgnoreCase);
                    foreach (var id in modeIds)
                    {
                        if (!foundIds.Contains(id))
                        {
                            modes.Add(new CommonSelectModel { Code = id, Name = id });
                        }
                    }

                    result.ShipmentModes = modes.OrderBy(m => m.Name).ToList();
                }

                // 2. Customers: based on Date range + selected Shipment Mode(s) (if any)
                var custQuery = query;
                var selectedModes = ParseMultiSelect(shipmentModes);
                if (selectedModes.Any() && modeIds.Any(m => selectedModes.Contains(m, StringComparer.OrdinalIgnoreCase)))
                {
                    custQuery = custQuery.Where(b => b.ExpenseTypeId != null && selectedModes.Contains(b.ExpenseTypeId));
                }

                var custIds = await custQuery
                    .Where(b => !string.IsNullOrEmpty(b.CustomerId))
                    .Select(b => b.CustomerId)
                    .Distinct()
                    .ToListAsync();

                if (custIds.Any())
                {
                    var customers = await _customerRepository.All().AsNoTracking()
                        .Where(c => custIds.Contains(c.CustomerId))
                        .Select(c => new CommonSelectModel
                        {
                            Code = c.CustomerId,
                            Name = !string.IsNullOrEmpty(c.CustomerName) ? c.CustomerName : c.CustomerId
                        })
                        .ToListAsync();

                    var foundCustIds = new HashSet<string>(customers.Select(c => c.Code), StringComparer.OrdinalIgnoreCase);
                    foreach (var id in custIds)
                    {
                        if (!foundCustIds.Contains(id))
                        {
                            customers.Add(new CommonSelectModel { Code = id, Name = id });
                        }
                    }

                    result.Customers = customers.OrderBy(c => c.Name).ToList();
                }

                // 3. Bill Nos: based on Date range + selected Shipment Mode(s) (if any) + selected Customer(s) (if any)
                var billQuery = custQuery;
                var selectedCusts = ParseMultiSelect(customerIds);
                if (selectedCusts.Any() && custIds.Any(c => selectedCusts.Contains(c, StringComparer.OrdinalIgnoreCase)))
                {
                    billQuery = billQuery.Where(b => b.CustomerId != null && selectedCusts.Contains(b.CustomerId));
                }

                result.BillNos = await billQuery
                    .Where(b => !string.IsNullOrEmpty(b.BillNo))
                    .Select(b => b.BillNo)
                    .Distinct()
                    .OrderBy(b => b)
                    .ToListAsync();

                return result;
            }
            catch
            {
                return result;
            }
        }

        private async Task<JobBillEntryReportSummaryDTO> LoadSummaryAsync(JobBillEntryReportFilterVM filter)
        {
            try
            {
                var query = BuildBaseQuery(filter);

                int count = await query.CountAsync();
                decimal netTotal = 0m;
                decimal totalDue = 0m;
                if (count > 0)
                {
                    netTotal = await query.SumAsync(b => (b.BillAmount ?? 0m) - (b.SpecialDiscount ?? 0m));

                    if (_voucherEntryRepository != null)
                    {
                        var unpaidQuery = query.Where(b => !_voucherEntryRepository.All()
                            .Any(v => v.PeriodCodeNo == "From Bill Entry" && v.InvoiceNo == b.BillNo));

                        totalDue = await unpaidQuery.SumAsync(b => (b.BillAmount ?? 0m) - (b.SpecialDiscount ?? 0m));
                    }
                }

                // Last service value and date of the most recent bill
                decimal lastVal = 0m;
                string lastServiceDate = "-";
                string lastBillNo = "-";
                var latestBill = await query.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.Tc).FirstOrDefaultAsync();
                if (latestBill != null)
                {
                    lastVal = (latestBill.BillAmount ?? 0m) - (latestBill.SpecialDiscount ?? 0m);
                    if (latestBill.BillDate.HasValue)
                    {
                        lastServiceDate = latestBill.BillDate.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
                    }
                    if (!string.IsNullOrEmpty(latestBill.BillNo))
                    {
                        lastBillNo = latestBill.BillNo;
                    }
                }

                return new JobBillEntryReportSummaryDTO
                {
                    TotalBillCount = count,
                    NetServiceValue = netTotal,
                    TotalDueOutstanding = totalDue,
                    LastServiceValue = lastVal,
                    LastServiceDate = lastServiceDate,
                    LastBillNo = lastBillNo
                };
            }
            catch
            {
                return new JobBillEntryReportSummaryDTO
                {
                    TotalBillCount = 0,
                    NetServiceValue = 0m,
                    TotalDueOutstanding = 0m,
                    LastServiceValue = 0m,
                    LastServiceDate = "-",
                    LastBillNo = "-"
                };
            }
        }

        private async Task<PaginationResponse<JobBillEntryReportItemDTO>> LoadGridDataAsync(JobBillEntryReportFilterVM filter)
        {
            try
            {
                int totalRecords = await _billEntryRepository.All().CountAsync();
                var query = BuildBaseQuery(filter);
                query = query.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.Tc);

                // Determine paging
                int pageSize = 10;
                int pageNumber = 1;
                if (filter.Length.HasValue)
                {
                    if (filter.Length.Value == -1)
                    {
                        pageSize = -1;
                        pageNumber = 1;
                    }
                    else if (filter.Length.Value > 0)
                    {
                        pageSize = filter.Length.Value;
                        pageNumber = (filter.Start ?? 0) / pageSize + 1;
                    }
                }
                else if (filter.PageSize != 0)
                {
                    pageSize = filter.PageSize;
                    pageNumber = filter.PageNumber > 0 ? filter.PageNumber : 1;
                }

                // Map client sort column name to entity property name
                string? mappedSortCol = filter.SortColumn?.ToLower() switch
                {
                    "totalamount" or "billamount" => nameof(CfBillEntry.BillAmount),
                    "deduction" or "specialdiscount" => nameof(CfBillEntry.SpecialDiscount),
                    "weight" or "docweight" => nameof(CfBillEntry.DocWeight),
                    "quantity" => nameof(CfBillEntry.Quantity),
                    "billno" => nameof(CfBillEntry.BillNo),
                    "billdate" or "date" => nameof(CfBillEntry.BillDate),
                    "jobno" => nameof(CfBillEntry.JobNo),
                    "materialdescription" => nameof(CfBillEntry.MaterialDescription),
                    _ => filter.SortColumn
                };

                var paginationRequest = new PaginationRequest
                {
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    SearchTerm = filter.SearchTerm,
                    SortColumn = mappedSortCol,
                    SortOrder = filter.SortOrder
                };

                // Use DeferredPaginationService for high-performance index-seek pagination over 17,000+ records
                var paginatedResult = await DeferredPaginationService.GetPaginatedDataAsync(query, paginationRequest, b => b.Tc);
                var pagedBills = paginatedResult.Data?.ToList() ?? new List<CfBillEntry>();
                var pagedBillNos = pagedBills.Select(b => b.BillNo).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();

                // Fetch related CHC heads and Details in batch only for the paged 10 records
                var chcList = await _billChcRepository.All().AsNoTracking()
                    .Where(c => c.BillNo != null && pagedBillNos.Contains(c.BillNo))
                    .ToListAsync();

                var detailList = await _billDetailRepository.All().AsNoTracking()
                    .Where(d => d.BillNo != null && pagedBillNos.Contains(d.BillNo))
                    .ToListAsync();

                // Fetch expense heads for the paged details
                Dictionary<string, CfDefExpenseHead> headDict = new();
                if (_expHeadRepository != null)
                {
                    var expHeadIds = detailList.Select(d => d.ExpenseHeadId).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
                    if (expHeadIds.Any())
                    {
                        var heads = await _expHeadRepository.All().AsNoTracking()
                            .Where(h => h.ExpenseHeadId != null && expHeadIds.Contains(h.ExpenseHeadId))
                            .ToListAsync();
                        headDict = heads.ToDictionary(h => h.ExpenseHeadId!, h => h);
                    }
                }

                // Fetch related SepDocumentation and Units for the paged records
                var pagedJobNos = pagedBills.Select(b => b.JobNo).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
                Dictionary<string, GCTL.Data.Models.SepDocumentation> docDict = new();
                if (_sepDocumentationRepository != null && pagedJobNos.Any())
                {
                    var docs = await _sepDocumentationRepository.All().AsNoTracking()
                        .Where(d => d.JobNo != null && pagedJobNos.Contains(d.JobNo))
                        .ToListAsync();
                    docDict = docs.GroupBy(d => d.JobNo!).ToDictionary(g => g.Key, g => g.First());
                }

                Dictionary<string, string> unitDict = new();
                if (_unitRepository != null)
                {
                    var units = await _unitRepository.All().AsNoTracking().ToListAsync();
                    unitDict = units.Where(u => !string.IsNullOrEmpty(u.UnitTypId))
                                    .ToDictionary(u => u.UnitTypId, u => u.UnitTypeName ?? u.ShortName ?? u.UnitTypId);
                }

                int sl = pageSize > 0 ? ((pageNumber - 1) * pageSize + 1) : 1;
                var items = new List<JobBillEntryReportItemDTO>();

                foreach (var b in pagedBills)
                {
                    var bBillNo = b.BillNo ?? string.Empty;
                    var bChcs = chcList.Where(c => c.BillNo == bBillNo).ToList();
                    var bDetails = detailList.Where(d => d.BillNo == bBillNo).ToList();

                    decimal receiptable = 0m;
                    decimal nonReceiptable = 0m;
                    decimal transport = 0m;
                    decimal agencyFromHeads = 0m;

                    foreach (var chc in bChcs)
                    {
                        var head = chc.BillHead ?? chc.ChcheadDescription ?? string.Empty;
                        decimal amt = chc.BillAmount ?? 0m;
                        if (amt == 0 && string.IsNullOrWhiteSpace(head)) continue;

                        if (head.Contains("Transport", StringComparison.OrdinalIgnoreCase))
                        {
                            transport += amt;
                        }
                        else if (head.Contains("Agency", StringComparison.OrdinalIgnoreCase))
                        {
                            agencyFromHeads += amt;
                        }
                        else if (string.Equals(chc.IsReceiptable, "Y", StringComparison.OrdinalIgnoreCase))
                        {
                            receiptable += amt;
                        }
                        else
                        {
                            nonReceiptable += amt;
                        }
                    }

                    foreach (var det in bDetails)
                    {
                        headDict.TryGetValue(det.ExpenseHeadId ?? string.Empty, out var eh);
                        var head = !string.IsNullOrWhiteSpace(det.BillHead) ? det.BillHead : (eh?.ExpenseHead ?? string.Empty);
                        decimal amt = det.ExpenseBillAmount ?? det.ActualAmount ?? 0m;
                        if (amt == 0 && string.IsNullOrWhiteSpace(head)) continue;

                        string isRec = eh?.IsReceiptable ?? string.Empty;

                        if (head.Contains("Transport", StringComparison.OrdinalIgnoreCase))
                        {
                            transport += amt;
                        }
                        else if (head.Contains("Agency", StringComparison.OrdinalIgnoreCase))
                        {
                            agencyFromHeads += amt;
                        }
                        else if (string.Equals(isRec, "Y", StringComparison.OrdinalIgnoreCase))
                        {
                            receiptable += amt;
                        }
                        else
                        {
                            nonReceiptable += amt;
                        }
                    }

                    decimal agencyComm = agencyFromHeads > 0 ? agencyFromHeads : (b.MinimumAgencyCommission ?? 0m);
                    decimal total = b.BillAmount ?? 0m;
                    decimal deduction = b.SpecialDiscount ?? 0m;
                    decimal net = total - deduction;

                    docDict.TryGetValue(b.JobNo ?? string.Empty, out var doc);

                    string qUnitId = b.QunitTypeId ?? doc?.Unit1 ?? string.Empty;
                    string qUnitName = unitDict.TryGetValue(qUnitId, out var qun) ? qun : qUnitId;
                    decimal? qty = b.Quantity ?? doc?.Quntity1;
                    string qtyStr = (qty.HasValue && qty.Value != 0)
                        ? (!string.IsNullOrWhiteSpace(qUnitName) ? $"{qty.Value:0.##} {qUnitName}".Trim() : qty.Value.ToString("0.##"))
                        : "-";

                    string wUnitId = b.WunitTypeId ?? doc?.Unit2 ?? string.Empty;
                    string wUnitName = unitDict.TryGetValue(wUnitId, out var wun) ? wun : wUnitId;
                    decimal? weight = b.DocWeight ?? doc?.Quntity2;
                    string weightStr = (weight.HasValue && weight.Value != 0)
                        ? (!string.IsNullOrWhiteSpace(wUnitName) ? $"{weight.Value:0.##} {wUnitName}".Trim() : weight.Value.ToString("0.##"))
                        : "-";

                    items.Add(new JobBillEntryReportItemDTO
                    {
                        Sl = sl++,
                        BillNo = bBillNo,
                        BillDate = b.BillDate.HasValue ? b.BillDate.Value.ToString("dd/MM/yyyy") : "-",
                        JobNo = b.JobNo ?? "-",
                        MaterialDescription = b.MaterialDescription ?? "-",
                        Quantity = qtyStr,
                        Weight = weightStr,
                        ReceiptableAmount = receiptable,
                        NonReceiptableAmount = nonReceiptable,
                        TransportAmount = transport,
                        AgencyCommission = agencyComm,
                        TotalAmount = total,
                        Deduction = deduction,
                        NetAmount = net
                    });
                }

                return new PaginationResponse<JobBillEntryReportItemDTO>
                {
                    Data = items,
                    TotalCount = totalRecords,
                    FilteredCount = paginatedResult.FilteredCount,
                    PaginationInfo = paginatedResult.PaginationInfo == null ? null : new PaginationResponse<JobBillEntryReportItemDTO>.PaginationInfo2
                    {
                        StartItem = paginatedResult.PaginationInfo.StartItem,
                        EndItem = paginatedResult.PaginationInfo.EndItem,
                        TotalItems = paginatedResult.PaginationInfo.TotalItems,
                        TotalPages = paginatedResult.PaginationInfo.TotalPages,
                        CurrentPage = paginatedResult.PaginationInfo.CurrentPage
                    }
                };
            }
            catch (Exception)
            {
                return new PaginationResponse<JobBillEntryReportItemDTO>
                {
                    Data = new List<JobBillEntryReportItemDTO>(),
                    TotalCount = 0,
                    FilteredCount = 0
                };
            }
        }

        public async Task GeneratePdfToStreamAsync(JobBillEntryReportFilterVM filter, System.IO.Stream outputStream)
        {
            var printModels = await PreparePrintModelsAsync(filter);
            JobBillPdfGenerator.GeneratePdfToStream(printModels, outputStream);
        }

        private async Task<byte[]> BuildPdfAsync(JobBillEntryReportFilterVM filter)
        {
            using var ms = new System.IO.MemoryStream();
            await GeneratePdfToStreamAsync(filter, ms);
            return ms.ToArray();
        }

        private async Task<List<JobBillPrintVM>> PreparePrintModelsAsync(JobBillEntryReportFilterVM filter)
        {
            // 1. Stored Procedure Fast Path (Single database trip matching legacy proc_CF_BillInfo2 logic)
            if (!string.IsNullOrWhiteSpace(_connectionString))
            {
                try
                {
                    await using var conn = new SqlConnection(_connectionString);
                    await conn.OpenAsync();

                    using var multi = await conn.QueryMultipleAsync(
                        "[dbo].[SP_JobBillEntryReport_PrintData]",
                        new
                        {
                            FromDate = filter?.FromDate,
                            ToDate = filter?.ToDate,
                            BranchCode = filter?.BranchCode,
                            ShipmentModes = filter?.ShipmentModes,
                            CustomerIds = filter?.CustomerIds,
                            BillNos = filter?.BillNos,
                            SelectedBillNos = filter?.SelectedBillNos,
                            SearchTerm = filter?.SearchTerm
                        },
                        commandType: CommandType.StoredProcedure,
                        commandTimeout: 180);

                    var masters = (await multi.ReadAsync<JobBillMasterSPDTO>()).ToList();
                    var charges = (await multi.ReadAsync<JobBillChargeSPDTO>()).ToList();

                    if (masters.Any())
                    {
                        var chargeLookup = charges.ToLookup(c => (c.BillNo ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase);

                        var spPrintModels = masters.AsParallel().AsOrdered().Select(b =>
                        {
                            var billNo = (b.BillNo ?? string.Empty).Trim();
                            var billCharges = chargeLookup[billNo];

                            var receiptableList = new List<JobBillPrintChargeItem>();
                            var nonReceiptableList = new List<JobBillPrintChargeItem>();
                            var transportList = new List<JobBillPrintChargeItem>();
                            var agencyList = new List<JobBillPrintChargeItem>();

                            foreach (var c in billCharges)
                            {
                                var head = (c.ExpenseHead ?? string.Empty).Trim();
                                var amt = c.BillAmount;
                                if (amt <= 0 && string.IsNullOrWhiteSpace(head)) continue;

                                switch (c.IsReceiptable)
                                {
                                    case 4:
                                        receiptableList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                                        break;
                                    case 6:
                                        nonReceiptableList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                                        break;
                                    case 7:
                                        transportList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                                        break;
                                    case 2:
                                    case 8:
                                    case 9:
                                        agencyList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                                        break;
                                }
                            }

                            decimal recSub = receiptableList.Sum(x => x.Amount);
                            decimal nonRecSub = nonReceiptableList.Sum(x => x.Amount);
                            decimal transSub = transportList.Sum(x => x.Amount);
                            decimal agencySub = agencyList.Sum(x => x.Amount);

                            decimal grandTotal = b.BillAmount ?? (recSub + nonRecSub + transSub + agencySub);
                            decimal deductions = b.SpecialDiscount ?? 0m;
                            decimal netDue = grandTotal - deductions;

                            return new JobBillPrintVM
                            {
                                CompanyName = b.CompanyName,
                                CompanyAddress = b.CompanyAddress,
                                BillNo = b.BillNo,
                                BillDate = b.BillDate,
                                JobNo = b.JobNo,
                                CustomerName = b.CustomerName,
                                CustomerAddress = b.CustomerAddress,
                                MaterialDescription = b.MaterialDescription,
                                Quantity = b.Quantity,
                                PackingQuantity = b.PackingQuantity,
                                BlNo = b.BlNo,
                                BlDate = b.BlDate,
                                BeNo = b.BeNo,
                                BeDate = b.BeDate,
                                Weight = b.Weight,
                                InvoiceNo = b.InvoiceNo,
                                InvoiceDate = b.InvoiceDate,
                                ExpNo = b.ExpNo,
                                ExpDate = b.ExpDate,
                                HawbNo = b.HawbNo,
                                Destination = b.Destination,
                                DocRecvDate = b.DocRecvDate,
                                ArrivalDate = b.ArrivalDate,
                                DeliveryDate = b.DeliveryDate,
                                LcNo = b.LcNo,
                                LcDate = b.LcDate,
                                Currency = b.Currency,
                                InvoiceValue = b.InvoiceValue,
                                AssessableValue = b.AssessableValue,
                                ReceiptableItems = receiptableList,
                                ReceiptableSubtotal = recSub,
                                NonReceiptableItems = nonReceiptableList,
                                NonReceiptableSubtotal = nonRecSub,
                                TransportItems = transportList,
                                TransportSubtotal = transSub,
                                AgencyCommissionItems = agencyList,
                                AgencyCommissionSubtotal = agencySub,
                                TotalAmount = grandTotal,
                                Deductions = deductions > 0 ? deductions : null,
                                NetDue = netDue,
                                Remarks = b.Remarks ?? string.Empty,
                                InWords = JobBillPdfGenerator.ConvertToWords(netDue)
                            };
                        }).ToList();

                        return spPrintModels;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[JobBillEntryReportService] SP execution failed, falling back to EF Core: {ex.Message}");
                }
            }

            // 2. EF Core Fallback
            var selectedBills = ParseMultiSelect(filter?.SelectedBillNos);
            if (!selectedBills.Any() && !string.IsNullOrWhiteSpace(filter?.BillNos))
            {
                selectedBills = ParseMultiSelect(filter.BillNos);
            }

            // Main bill query runs on its own context with a longer command timeout
            List<CfBillEntry> bills;
            using (var scope = _scopeFactory.CreateScope())
            {
                var ctx = CreateContext(scope);
                IQueryable<CfBillEntry> query = selectedBills.Any()
                    ? ctx.Set<CfBillEntry>().AsNoTracking().Where(b => b.BillNo != null && selectedBills.Contains(b.BillNo))
                    : ApplyFilters(ctx.Set<CfBillEntry>().AsNoTracking(), filter ?? new JobBillEntryReportFilterVM());

                bills = await query.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.Tc).ToListAsync();
            }

            if (!bills.Any())
            {
                return new List<JobBillPrintVM>();
            }

            var billNos = bills.Select(b => b.BillNo).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var jobNos = bills.Select(b => b.JobNo).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();

            // Load all related data in parallel: every query gets its own DbContext (separate scope),
            // keys are chunked (index seek instead of a slow IN(subquery + LIKE)), concurrency = CPU cores.
            var docsTask = (_sepDocumentationRepository == null || !jobNos.Any())
                ? Task.FromResult(new List<GCTL.Data.Models.SepDocumentation>())
                : LoadByKeysParallelAsync<GCTL.Data.Models.SepDocumentation>(jobNos, (q, k) => q.Where(d => d.JobNo != null && k.Contains(d.JobNo)));
            var chcTask = LoadByKeysParallelAsync<CfBillEntryDetailsChchead>(billNos, (q, k) => q.Where(c => c.BillNo != null && k.Contains(c.BillNo)));
            var detailTask = LoadByKeysParallelAsync<CfBillEntryDetail>(billNos, (q, k) => q.Where(d => d.BillNo != null && k.Contains(d.BillNo)));
            var custTask = LoadAllAsync<SalesCustomer>();
            var unitTask = _unitRepository == null ? Task.FromResult(new List<RmgProdDefUnitType>()) : LoadAllAsync<RmgProdDefUnitType>();
            var currTask = _currencyRepository == null ? Task.FromResult(new List<CaDefCurrency>()) : LoadAllAsync<CaDefCurrency>();
            var portTask = _portNameRepository == null ? Task.FromResult(new List<SalesDefPortName>()) : LoadAllAsync<SalesDefPortName>();
            var headTask = _expHeadRepository == null ? Task.FromResult(new List<CfDefExpenseHead>()) : LoadAllAsync<CfDefExpenseHead>();

            await Task.WhenAll(docsTask, chcTask, detailTask, custTask, unitTask, currTask, portTask, headTask);

            var chcList = chcTask.Result;
            var detailList = detailTask.Result;

            var docDict = new Dictionary<string, GCTL.Data.Models.SepDocumentation>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in docsTask.Result)
            {
                if (!string.IsNullOrEmpty(d.JobNo) && !docDict.ContainsKey(d.JobNo))
                    docDict[d.JobNo] = d;
            }

            var custDict = new Dictionary<string, SalesCustomer>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in custTask.Result)
            {
                if (!string.IsNullOrWhiteSpace(c.CustomerId))
                    custDict[c.CustomerId.Trim()] = c;
                if (!string.IsNullOrWhiteSpace(c.CustomerCode))
                    custDict[c.CustomerCode.Trim()] = c;
            }

            Dictionary<string, string> unitDict = new(StringComparer.OrdinalIgnoreCase);
            foreach (var u in unitTask.Result)
            {
                if (!string.IsNullOrEmpty(u.UnitTypId) && !unitDict.ContainsKey(u.UnitTypId))
                    unitDict[u.UnitTypId] = u.UnitTypeName ?? u.ShortName ?? u.UnitTypId;
            }

            Dictionary<string, string> currDict = new(StringComparer.OrdinalIgnoreCase);
            foreach (var c in currTask.Result)
            {
                if (!string.IsNullOrEmpty(c.CurrencyId) && !currDict.ContainsKey(c.CurrencyId))
                    currDict[c.CurrencyId] = c.ShortName ?? c.CurrencyName ?? c.CurrencyId;
            }

            Dictionary<string, string> portDict = new(StringComparer.OrdinalIgnoreCase);
            foreach (var p in portTask.Result)
            {
                if (!string.IsNullOrEmpty(p.PortNameId) && !portDict.ContainsKey(p.PortNameId))
                    portDict[p.PortNameId] = p.PortName ?? p.ShortName ?? p.PortNameId;
            }

            Dictionary<string, CfDefExpenseHead> headDict = new(StringComparer.OrdinalIgnoreCase);
            foreach (var h in headTask.Result)
            {
                if (!string.IsNullOrEmpty(h.ExpenseHeadId) && !headDict.ContainsKey(h.ExpenseHeadId))
                    headDict[h.ExpenseHeadId] = h;
            }

            // Pre-index CHC and Details for instant O(1) lookups (eliminates 2.26 billion comparisons)
            var chcLookup = chcList.ToLookup(c => c.BillNo?.Trim() ?? string.Empty, StringComparer.OrdinalIgnoreCase);
            var detailLookup = detailList.ToLookup(d => d.BillNo?.Trim() ?? string.Empty, StringComparer.OrdinalIgnoreCase);

            var printModels = bills.AsParallel().AsOrdered().Select(b =>
            {
                var bBillNo = (b.BillNo ?? string.Empty).Trim();
                var bJobNo = (b.JobNo ?? string.Empty).Trim();
                docDict.TryGetValue(bJobNo, out var doc);

                string customerCode = (b.CustomerId ?? doc?.CustomerId ?? string.Empty).Trim();
                custDict.TryGetValue(customerCode, out var customer);

                string custName = customer?.CustomerName ?? customer?.CustomerCompany ?? customerCode;
                string custAddress = !string.IsNullOrWhiteSpace(b.Address) ? b.Address : (customer?.CustomerAddress ?? doc?.CustomerAddress ?? string.Empty);

                string qUnitId = b.QunitTypeId ?? doc?.Unit1 ?? string.Empty;
                string qUnitName = unitDict.TryGetValue(qUnitId, out var qun) ? qun : qUnitId;
                decimal? qty = b.Quantity ?? doc?.Quntity1;
                string qtyStr = qty.HasValue ? $"{qty.Value:0.00} {qUnitName}".Trim() : string.Empty;

                string packUnitId = doc?.PackingUnitType ?? string.Empty;
                string packUnitName = unitDict.TryGetValue(packUnitId, out var pun) ? pun : packUnitId;
                decimal? packQty = doc?.PackingQuantity;
                string packQtyStr = packQty.HasValue ? $"{packQty.Value:0.00} {packUnitName}".Trim() : "0.00";

                string wUnitId = b.WunitTypeId ?? doc?.Unit2 ?? string.Empty;
                string wUnitName = unitDict.TryGetValue(wUnitId, out var wun) ? wun : wUnitId;
                decimal? weight = b.DocWeight ?? doc?.Quntity2;
                string weightStr = weight.HasValue ? $"{weight.Value:0.00} {wUnitName}".Trim() : string.Empty;

                string currId = b.InvoiceCurrencyId ?? doc?.InvoiceCurrencyId ?? "USD";
                string currName = currDict.TryGetValue(currId, out var cn) ? cn : currId;

                string destId = b.Destination ?? string.Empty;
                string destName = portDict.TryGetValue(destId, out var dn) ? dn : destId;

                var bChcs = chcLookup[bBillNo];
                var bDetails = detailLookup[bBillNo];

                decimal? commPercent = b.OnInvoiceValue ?? doc?.CommOnInvoiceValue;
                string percentSuffix = (commPercent.HasValue && commPercent.Value > 0)
                    ? $" ({commPercent.Value:0.##}%)"
                    : string.Empty;

                var receiptableList = new List<JobBillPrintChargeItem>();
                var nonReceiptableList = new List<JobBillPrintChargeItem>();
                var transportList = new List<JobBillPrintChargeItem>();
                var agencyList = new List<JobBillPrintChargeItem>();

                foreach (var chc in bChcs)
                {
                    var head = chc.BillHead ?? chc.ChcheadDescription ?? string.Empty;
                    decimal amt = chc.BillAmount ?? 0m;
                    if (amt == 0 && string.IsNullOrWhiteSpace(head)) continue;

                    if (head.Contains("Transport", StringComparison.OrdinalIgnoreCase))
                    {
                        transportList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                    }
                    else if (head.Contains("Agency", StringComparison.OrdinalIgnoreCase))
                    {
                        var agencyHead = (!string.IsNullOrEmpty(percentSuffix) && !head.Contains("(") && !head.Contains("%"))
                            ? $"{head}{percentSuffix}"
                            : head;
                        agencyList.Add(new JobBillPrintChargeItem { Particulars = agencyHead, Amount = amt });
                    }
                    else if (string.Equals(chc.IsReceiptable, "Y", StringComparison.OrdinalIgnoreCase))
                    {
                        receiptableList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                    }
                    else
                    {
                        nonReceiptableList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                    }
                }

                foreach (var det in bDetails)
                {
                    headDict.TryGetValue(det.ExpenseHeadId ?? string.Empty, out var eh);
                    var head = !string.IsNullOrWhiteSpace(det.BillHead) ? det.BillHead : (eh?.ExpenseHead ?? string.Empty);
                    decimal amt = det.ExpenseBillAmount ?? det.ActualAmount ?? 0m;
                    if (amt == 0 && string.IsNullOrWhiteSpace(head)) continue;

                    string isRec = eh?.IsReceiptable ?? string.Empty;

                    if (head.Contains("Transport", StringComparison.OrdinalIgnoreCase))
                    {
                        transportList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                    }
                    else if (head.Contains("Agency", StringComparison.OrdinalIgnoreCase))
                    {
                        var agencyHead = (!string.IsNullOrEmpty(percentSuffix) && !head.Contains("(") && !head.Contains("%"))
                            ? $"{head}{percentSuffix}"
                            : head;
                        agencyList.Add(new JobBillPrintChargeItem { Particulars = agencyHead, Amount = amt });
                    }
                    else if (string.Equals(isRec, "Y", StringComparison.OrdinalIgnoreCase))
                    {
                        receiptableList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                    }
                    else
                    {
                        nonReceiptableList.Add(new JobBillPrintChargeItem { Particulars = head, Amount = amt });
                    }
                }

                decimal agComm = b.MinimumAgencyCommission ?? 0m;
                if (agComm > 0 && !agencyList.Any())
                {
                    agencyList.Add(new JobBillPrintChargeItem { Particulars = $"Agency Commission{percentSuffix}", Amount = agComm });
                }

                decimal recSub = receiptableList.Sum(x => x.Amount);
                decimal nonRecSub = nonReceiptableList.Sum(x => x.Amount);
                decimal transSub = transportList.Sum(x => x.Amount);
                decimal agencySub = agencyList.Sum(x => x.Amount);

                decimal grandTotal = b.BillAmount ?? (recSub + nonRecSub + transSub + agencySub);
                decimal deductions = b.SpecialDiscount ?? 0m;
                decimal netDue = grandTotal - deductions;

                return new JobBillPrintVM
                {
                    BillNo = b.BillNo ?? string.Empty,
                    BillDate = b.BillDate.HasValue ? b.BillDate.Value.ToString("dd/MM/yyyy") : string.Empty,
                    JobNo = b.JobNo ?? (doc?.JobNo ?? string.Empty),
                    CustomerName = custName,
                    CustomerAddress = custAddress,
                    MaterialDescription = b.MaterialDescription ?? (doc?.MaterialDescription ?? string.Empty),
                    Quantity = qtyStr,
                    PackingQuantity = packQtyStr,
                    BlNo = b.Blno ?? (doc?.BillNo ?? string.Empty),
                    BlDate = b.Bldate.HasValue ? b.Bldate.Value.ToString("dd/MM/yyyy") : (doc?.Bldate.HasValue == true ? doc.Bldate.Value.ToString("dd/MM/yyyy") : string.Empty),
                    BeNo = b.Beno ?? (doc?.Beno ?? string.Empty),
                    BeDate = b.Bedate.HasValue ? b.Bedate.Value.ToString("dd/MM/yyyy") : (doc?.Bedate.HasValue == true ? doc.Bedate.Value.ToString("dd/MM/yyyy") : string.Empty),
                    Weight = weightStr,
                    InvoiceNo = b.Invno ?? (doc?.InvoiceNo ?? string.Empty),
                    InvoiceDate = b.Invdate.HasValue ? b.Invdate.Value.ToString("dd/MM/yyyy") : (doc?.InvoiceDate.HasValue == true ? doc.InvoiceDate.Value.ToString("dd/MM/yyyy") : string.Empty),
                    ExpNo = doc?.ExpNo ?? string.Empty,
                    ExpDate = doc?.ExpDate.HasValue == true ? doc.ExpDate.Value.ToString("dd/MM/yyyy") : string.Empty,
                    HawbNo = doc?.Hawb ?? string.Empty,
                    Destination = destName,
                    DocRecvDate = b.DocRecvDate.HasValue ? b.DocRecvDate.Value.ToString("dd/MM/yyyy") : (doc?.DocReceivedDate.HasValue == true ? doc.DocReceivedDate.Value.ToString("dd/MM/yyyy") : string.Empty),
                    ArrivalDate = b.ArrivalDate.HasValue ? b.ArrivalDate.Value.ToString("dd/MM/yyyy") : (doc?.Ata.HasValue == true ? doc.Ata.Value.ToString("dd/MM/yyyy") : string.Empty),
                    DeliveryDate = b.DeliveryDate.HasValue ? b.DeliveryDate.Value.ToString("dd/MM/yyyy") : (doc?.DateOfClearence.HasValue == true ? doc.DateOfClearence.Value.ToString("dd/MM/yyyy") : string.Empty),
                    LcNo = doc?.Lcno ?? (doc?.Lcano ?? string.Empty),
                    LcDate = doc?.Lcdate.HasValue == true ? doc.Lcdate.Value.ToString("dd/MM/yyyy") : string.Empty,
                    Currency = currName,
                    InvoiceValue = b.InvoiceValue ?? doc?.InvoiceValue,
                    AssessableValue = b.AssessableValue ?? doc?.AssessableValue,
                    ReceiptableItems = receiptableList,
                    ReceiptableSubtotal = recSub,
                    NonReceiptableItems = nonReceiptableList,
                    NonReceiptableSubtotal = nonRecSub,
                    TransportItems = transportList,
                    TransportSubtotal = transSub,
                    AgencyCommissionItems = agencyList,
                    AgencyCommissionSubtotal = agencySub,
                    TotalAmount = grandTotal,
                    Deductions = deductions > 0 ? deductions : null,
                    NetDue = netDue,
                    Remarks = b.Remarks ?? string.Empty,
                    InWords = JobBillPdfGenerator.ConvertToWords(netDue)
                };
            }).ToList();

            return printModels;
        }

        private const int PdfCommandTimeoutSeconds = 300;
        private const int KeyChunkSize = 1000;

        private static GCTL_ERP_DBContext CreateContext(IServiceScope scope)
        {
            var ctx = scope.ServiceProvider.GetRequiredService<GCTL_ERP_DBContext>();
            ctx.Database.SetCommandTimeout(PdfCommandTimeoutSeconds);
            return ctx;
        }

        private async Task<List<T>> LoadAllAsync<T>() where T : class
        {
            using var scope = _scopeFactory.CreateScope();
            var ctx = CreateContext(scope);
            return await ctx.Set<T>().AsNoTracking().ToListAsync();
        }

        private async Task<List<T>> LoadByKeysParallelAsync<T>(List<string> keys, Func<IQueryable<T>, string[], IQueryable<T>> filter) where T : class
        {
            if (keys == null || keys.Count == 0) return new List<T>();

            using var gate = new System.Threading.SemaphoreSlim(Math.Max(2, Environment.ProcessorCount));
            var tasks = keys.Chunk(KeyChunkSize).Select(async chunk =>
            {
                await gate.WaitAsync();
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var ctx = CreateContext(scope);
                    return await filter(ctx.Set<T>().AsNoTracking(), chunk).ToListAsync();
                }
                finally
                {
                    gate.Release();
                }
            }).ToList();

            var results = await Task.WhenAll(tasks);
            return results.SelectMany(r => r).ToList();
        }

        private IQueryable<CfBillEntry> BuildBaseQuery(JobBillEntryReportFilterVM filter)
            => ApplyFilters(_billEntryRepository.All().AsNoTracking(), filter);

        private static IQueryable<CfBillEntry> ApplyFilters(IQueryable<CfBillEntry> query, JobBillEntryReportFilterVM filter)
        {

            // Date Filter
            var (fromDate, toDate) = ParseDates(filter.FromDate, filter.ToDate);
            if (fromDate.HasValue)
            {
                query = query.Where(b => b.BillDate >= fromDate.Value.Date);
            }
            if (toDate.HasValue)
            {
                var nextDay = toDate.Value.Date.AddDays(1);
                query = query.Where(b => b.BillDate < nextDay);
            }

            // Branch Filter
            if (!string.IsNullOrWhiteSpace(filter.BranchCode) && !string.Equals(filter.BranchCode, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                var bCode = filter.BranchCode.Trim();
                query = query.Where(b =>
                    (b.CompanyCode != null && b.CompanyCode == bCode) ||
                    (bCode == "02" && b.JobNo != null && b.JobNo.Contains("Ctg")) ||
                    (bCode == "03" && ((b.JobNo != null && b.JobNo.Contains("Dha")) || (b.ExpenseTypeId != null && (b.ExpenseTypeId == "0001" || b.ExpenseTypeId == "0002" || b.ExpenseTypeId == "0003")))) ||
                    (bCode == "04" && b.JobNo != null && b.JobNo.Contains("Pangaon"))
                );
            }

            // Shipment Mode Filter (Multi-select)
            var modes = ParseMultiSelect(filter.ShipmentModes);
            if (modes.Any())
            {
                query = query.Where(b => b.ExpenseTypeId != null && modes.Contains(b.ExpenseTypeId));
            }

            // Customer Filter (Multi-select)
            var customers = ParseMultiSelect(filter.CustomerIds);
            if (customers.Any())
            {
                query = query.Where(b => b.CustomerId != null && customers.Contains(b.CustomerId));
            }

            // Bill No Filter (Multi-select)
            var billNos = ParseMultiSelect(filter.BillNos);
            if (billNos.Any())
            {
                query = query.Where(b => b.BillNo != null && billNos.Contains(b.BillNo));
            }

            // Global Search Term (DataTables input)
            if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
            {
                var term = filter.SearchTerm.Trim();
                query = query.Where(b => (b.BillNo != null && b.BillNo.Contains(term)) ||
                                         (b.JobNo != null && b.JobNo.Contains(term)) ||
                                         (b.MaterialDescription != null && b.MaterialDescription.Contains(term)));
            }

            return query;
        }

        private static IQueryable<CfBillEntry> ApplySorting(IQueryable<CfBillEntry> query, string? sortColumn, string? sortOrder)
        {
            bool isAsc = string.Equals(sortOrder, "asc", StringComparison.OrdinalIgnoreCase);

            return (sortColumn?.ToLower()) switch
            {
                "billno" => isAsc ? query.OrderBy(b => b.BillNo).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.BillNo).ThenByDescending(b => b.Tc),
                "billdate" or "date" => isAsc ? query.OrderBy(b => b.BillDate).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.Tc),
                "jobno" => isAsc ? query.OrderBy(b => b.JobNo).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.JobNo).ThenByDescending(b => b.Tc),
                "materialdescription" => isAsc ? query.OrderBy(b => b.MaterialDescription).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.MaterialDescription).ThenByDescending(b => b.Tc),
                "quantity" => isAsc ? query.OrderBy(b => b.Quantity).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.Quantity).ThenByDescending(b => b.Tc),
                "weight" or "docweight" => isAsc ? query.OrderBy(b => b.DocWeight).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.DocWeight).ThenByDescending(b => b.Tc),
                "totalamount" or "billamount" => isAsc ? query.OrderBy(b => b.BillAmount).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.BillAmount).ThenByDescending(b => b.Tc),
                "deduction" or "specialdiscount" => isAsc ? query.OrderBy(b => b.SpecialDiscount).ThenByDescending(b => b.Tc) : query.OrderByDescending(b => b.SpecialDiscount).ThenByDescending(b => b.Tc),
                _ => query.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.Tc)
            };
        }

        private static List<string> ParseMultiSelect(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return new List<string>();
            return input.Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => s.Trim())
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToList();
        }

        private static (DateTime? fromDate, DateTime? toDate) ParseDates(string? fromStr, string? toStr)
        {
            string[] formats = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "MM/dd/yyyy", "M/d/yyyy" };
            DateTime? f = null;
            DateTime? t = null;

            if (!string.IsNullOrWhiteSpace(fromStr))
            {
                if (DateTime.TryParseExact(fromStr.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var pf))
                    f = pf;
                else if (DateTime.TryParse(fromStr.Trim(), out var df))
                    f = df;
            }

            if (!string.IsNullOrWhiteSpace(toStr))
            {
                if (DateTime.TryParseExact(toStr.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var pt))
                    t = pt;
                else if (DateTime.TryParse(toStr.Trim(), out var dt))
                    t = dt;
            }

            return (f, t);
        }

        private class JobBillMasterSPDTO
        {
            public string CompanyName { get; set; } = string.Empty;
            public string CompanyAddress { get; set; } = string.Empty;
            public string BillNo { get; set; } = string.Empty;
            public string BillDate { get; set; } = string.Empty;
            public string JobNo { get; set; } = string.Empty;
            public string CustomerName { get; set; } = string.Empty;
            public string CustomerAddress { get; set; } = string.Empty;
            public string MaterialDescription { get; set; } = string.Empty;
            public string Quantity { get; set; } = string.Empty;
            public string PackingQuantity { get; set; } = string.Empty;
            public string Weight { get; set; } = string.Empty;
            public string BlNo { get; set; } = string.Empty;
            public string BlDate { get; set; } = string.Empty;
            public string BeNo { get; set; } = string.Empty;
            public string BeDate { get; set; } = string.Empty;
            public string InvoiceNo { get; set; } = string.Empty;
            public string InvoiceDate { get; set; } = string.Empty;
            public string ExpNo { get; set; } = string.Empty;
            public string ExpDate { get; set; } = string.Empty;
            public string HawbNo { get; set; } = string.Empty;
            public string Destination { get; set; } = string.Empty;
            public string DocRecvDate { get; set; } = string.Empty;
            public string ArrivalDate { get; set; } = string.Empty;
            public string DeliveryDate { get; set; } = string.Empty;
            public string LcNo { get; set; } = string.Empty;
            public string LcDate { get; set; } = string.Empty;
            public string Currency { get; set; } = "USD";
            public decimal? InvoiceValue { get; set; }
            public decimal? AssessableValue { get; set; }
            public decimal? BillAmount { get; set; }
            public decimal? SpecialDiscount { get; set; }
            public string Remarks { get; set; } = string.Empty;
        }

        private class JobBillChargeSPDTO
        {
            public string BillNo { get; set; } = string.Empty;
            public string ExpenseHead { get; set; } = string.Empty;
            public decimal BillAmount { get; set; }
            public int IsReceiptable { get; set; }
        }
    }
}
