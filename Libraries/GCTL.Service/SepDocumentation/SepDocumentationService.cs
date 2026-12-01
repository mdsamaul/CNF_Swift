using GCTL.Core.Data;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.SepDocumentation;
using GCTL.Data.Models;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.Service.SepDocumentation
{
    public class SepDocumentationService : ISepDocumentationService
    {
        private readonly IGenericRepository<SalesCustomer> _customerRepository;
        private readonly IGenericRepository<SalesDeliveryLocation> _deliveryLocationRepository;
        private readonly IGenericRepository<GCTL.Data.Models.SepDocumentation> _sepDocumentationRepository;
        private readonly IGenericRepository<CfDefExpenseType> _shipmentModeRepository;
        private readonly IGenericRepository<SepDocumentInfo> _documentInfoRepository;
        private readonly IGenericRepository<SalesDefPortName>? _portNameRepository;
        private readonly IGenericRepository<CoreBranch>? _branchRepository;
        private readonly IDeleteHistoryService _deleteHistoryService;

        public SepDocumentationService(
            IGenericRepository<SalesCustomer> customerRepository,
            IGenericRepository<SalesDeliveryLocation> deliveryLocationRepository,
            IGenericRepository<GCTL.Data.Models.SepDocumentation> sepDocumentationRepository,
            IGenericRepository<CfDefExpenseType> shipmentModeRepository,
            IGenericRepository<SepDocumentInfo> documentInfoRepository,
            IDeleteHistoryService deleteHistoryService,
            IGenericRepository<SalesDefPortName>? portNameRepository = null,
            IGenericRepository<CoreBranch>? branchRepository = null
            )
        {
            _customerRepository = customerRepository;
            _deliveryLocationRepository = deliveryLocationRepository;
            _sepDocumentationRepository = sepDocumentationRepository;
            _shipmentModeRepository = shipmentModeRepository;
            _documentInfoRepository = documentInfoRepository;
            _deleteHistoryService = deleteHistoryService;
            _portNameRepository = portNameRepository;
            _branchRepository = branchRepository;
        }

        public static string NormalizeStatus(string? raw)
        {
            return ResolveJobStatus(raw, null, null, null, null, null, null, null, null);
        }

        public static string ResolveJobStatus(
            string? rawStatus,
            DateTime? dateOfClearence,
            DateTime? cargoHandoverDate,
            string? beNo,
            DateTime? dischargeDate,
            DateTime? ata,
            DateTime? eta,
            DateTime? etaCtgPort,
            DateTime? etdDate)
        {
            if (!string.IsNullOrWhiteSpace(rawStatus))
            {
                var s = rawStatus.Trim();

                // 1. Delivered
                if (s == "07" || s == "12"
                    || s.Equals("DD", StringComparison.OrdinalIgnoreCase)
                    || s.Equals("D", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Deliver", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Deiver", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Export done", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Shipment", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Complete", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Handover", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Close", StringComparison.OrdinalIgnoreCase))
                {
                    return "Delivered";
                }

                // 2. In Transit (checked before Customs Clearance so "NOT BERTH" / "NOT DISCHARGED" don't match Berth/Discharged)
                if (s == "02" || s == "03" || s == "04"
                    || s.Contains("Transit", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Depart", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Shipping", StringComparison.OrdinalIgnoreCase)
                    || ((s.Contains("NOT", StringComparison.OrdinalIgnoreCase) || s.Contains("NOR", StringComparison.OrdinalIgnoreCase))
                        && (s.Contains("BERTH", StringComparison.OrdinalIgnoreCase)
                            || s.Contains("EBRTH", StringComparison.OrdinalIgnoreCase)
                            || s.Contains("BETRH", StringComparison.OrdinalIgnoreCase)
                            || s.Contains("DISCHARG", StringComparison.OrdinalIgnoreCase)
                            || s.Contains("DISACHRG", StringComparison.OrdinalIgnoreCase)
                            || s.Contains("DISCAHRG", StringComparison.OrdinalIgnoreCase)))
                    || s.StartsWith("ETA", StringComparison.OrdinalIgnoreCase))
                {
                    return "In Transit";
                }

                // 3. Customs Clearance
                if (s == "05" || s == "06"
                    || s.Equals("W", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Clearance", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Custom", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Unstuff", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Unstuuf", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Unstuf", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Discharg", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Dischag", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Discarg", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Diachrg", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Assessment", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Undertak", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Undertal", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Under taking", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Vessel Berth", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Moved to", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Arrived", StringComparison.OrdinalIgnoreCase))
                {
                    return "Customs Clearance";
                }

                // 4. Explicit Pending / Position Not Found
                if (s == "01"
                    || s.Contains("Pending", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Doc", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Position", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Postion", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Psoition", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Positon", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Possition", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Positrion", StringComparison.OrdinalIgnoreCase)
                    || s.Contains("Poistion", StringComparison.OrdinalIgnoreCase))
                {
                    return "Pending";
                }
            }

            // 5. Fallback from operational milestone dates/fields when ShipmentStatus is blank or unrecognized
            if (dateOfClearence.HasValue || cargoHandoverDate.HasValue)
                return "Delivered";
            if (!string.IsNullOrWhiteSpace(beNo) || dischargeDate.HasValue || ata.HasValue)
                return "Customs Clearance";
            if (eta.HasValue || etaCtgPort.HasValue || etdDate.HasValue)
                return "In Transit";

            return "Pending";
        }

        private static bool TryNormalizeCanonicalStatusFilter(string? jobStatus, out string canonicalStatus)
        {
            canonicalStatus = "";
            if (string.IsNullOrWhiteSpace(jobStatus)) return false;
            var s = jobStatus.Trim();
            if (s.Equals("Pending", StringComparison.OrdinalIgnoreCase)) { canonicalStatus = "Pending"; return true; }
            if (s.Equals("In Transit", StringComparison.OrdinalIgnoreCase) || s.Equals("Transit", StringComparison.OrdinalIgnoreCase)) { canonicalStatus = "In Transit"; return true; }
            if (s.Equals("Customs Clearance", StringComparison.OrdinalIgnoreCase) || s.Equals("Clearance", StringComparison.OrdinalIgnoreCase)) { canonicalStatus = "Customs Clearance"; return true; }
            if (s.Equals("Delivered", StringComparison.OrdinalIgnoreCase)) { canonicalStatus = "Delivered"; return true; }
            return false;
        }

        #region Grid & Dashboard

        public async Task<SepDocPagedResult<SepDocJobListDto>> GetJobsPagedAsync(
            int page, int pageSize, string? customerId, string? shipmentMode,
            DateTime? dateFrom, DateTime? dateTo, string? search, string? jobStatus = null)
        {
            try
            {
                var baseDocs = _sepDocumentationRepository.All().AsNoTracking();

                // Multi-value or single customer filter
                if (!string.IsNullOrWhiteSpace(customerId))
                {
                    var cList = customerId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (cList.Length == 1)
                        baseDocs = baseDocs.Where(x => x.CustomerId == cList[0]);
                    else if (cList.Length > 1)
                        baseDocs = baseDocs.Where(x => cList.Contains(x.CustomerId));
                }

                // Multi-value or single shipment mode filter (matches ID or Name)
                if (!string.IsNullOrWhiteSpace(shipmentMode))
                {
                    var mList = shipmentMode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var matchedModeIds = await _shipmentModeRepository.All().AsNoTracking()
                        .Where(m => mList.Contains(m.ExpenseTypeId) || mList.Contains(m.ExpenseType))
                        .Select(m => m.ExpenseTypeId)
                        .ToListAsync();
                    if (matchedModeIds.Count > 0)
                        baseDocs = baseDocs.Where(x => matchedModeIds.Contains(x.ExpenseTypeId));
                    else if (mList.Length == 1)
                        baseDocs = baseDocs.Where(x => x.ExpenseTypeId == mList[0]);
                    else if (mList.Length > 1)
                        baseDocs = baseDocs.Where(x => mList.Contains(x.ExpenseTypeId));
                }

                if (dateFrom.HasValue)
                    baseDocs = baseDocs.Where(x => x.Date >= dateFrom.Value);

                if (dateTo.HasValue)
                {
                    var end = dateTo.Value.Date.AddDays(1);
                    baseDocs = baseDocs.Where(x => x.Date < end);
                }

                if (!string.IsNullOrWhiteSpace(search))
                {
                    search = search.Trim();
                    baseDocs = baseDocs.Where(x =>
                        (x.JobNo != null && x.JobNo.Contains(search)) ||
                        (x.InvoiceNo != null && x.InvoiceNo.Contains(search)) ||
                        (x.Lcno != null && x.Lcno.Contains(search)) ||
                        (x.ContainerNo != null && x.ContainerNo.Contains(search)) ||
                        (x.BillNo != null && x.BillNo.Contains(search)));
                }

                int filteredCount;
                List<GCTL.Data.Models.SepDocumentation> pagedEntities;

                if (!string.IsNullOrWhiteSpace(jobStatus) && TryNormalizeCanonicalStatusFilter(jobStatus, out var targetCanonicalStatus))
                {
                    var statusRows = await baseDocs
                        .OrderByDescending(x => x.Tc)
                        .Select(d => new
                        {
                            d.Tc,
                            d.ShipmentStatus,
                            d.DateOfClearence,
                            d.CargoHandoverDate,
                            d.Beno,
                            d.Dischargedate,
                            d.Ata,
                            d.Eta,
                            d.Etactgport,
                            d.Etddate
                        })
                        .ToListAsync();

                    var matchedTcs = statusRows
                        .Where(d => ResolveJobStatus(d.ShipmentStatus, d.DateOfClearence, d.CargoHandoverDate, d.Beno, d.Dischargedate, d.Ata, d.Eta, d.Etactgport, d.Etddate)
                            .Equals(targetCanonicalStatus, StringComparison.OrdinalIgnoreCase))
                        .Select(d => d.Tc)
                        .ToList();

                    filteredCount = matchedTcs.Count;
                    var pageTcs = matchedTcs.Skip((page - 1) * pageSize).Take(pageSize).ToList();
                    pagedEntities = pageTcs.Count > 0
                        ? await _sepDocumentationRepository.All().AsNoTracking()
                            .Where(x => pageTcs.Contains(x.Tc))
                            .OrderByDescending(x => x.Tc)
                            .ToListAsync()
                        : new List<GCTL.Data.Models.SepDocumentation>();
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(jobStatus))
                    {
                        var status = jobStatus.Trim();
                        if (status.Equals("DocsPending", StringComparison.OrdinalIgnoreCase))
                        {
                            var jobNosWithDocs = _documentInfoRepository.All().AsNoTracking().Select(x => x.JobNo).Distinct();
                            baseDocs = baseDocs.Where(x => !jobNosWithDocs.Contains(x.JobNo));
                        }
                        else
                        {
                            baseDocs = baseDocs.Where(x => x.ShipmentStatus != null && x.ShipmentStatus.Contains(status));
                        }
                    }

                    filteredCount = await baseDocs.CountAsync();
                    pagedEntities = await baseDocs
                        .OrderByDescending(x => x.Tc)
                        .Skip((page - 1) * pageSize)
                        .Take(pageSize)
                        .ToListAsync();
                }

                var totalCount = (dateFrom.HasValue || dateTo.HasValue || !string.IsNullOrWhiteSpace(customerId) || !string.IsNullOrWhiteSpace(shipmentMode) || !string.IsNullOrWhiteSpace(search) || !string.IsNullOrWhiteSpace(jobStatus))
                    ? await _sepDocumentationRepository.All().AsNoTracking().CountAsync()
                    : filteredCount;

                if (pagedEntities.Count == 0)
                {
                    return new SepDocPagedResult<SepDocJobListDto>
                    {
                        Data = new List<SepDocJobListDto>(),
                        TotalRecords = totalCount,
                        FilteredRecords = filteredCount
                    };
                }

                // Resolve customer names, modes, port names for the paged items ONLY
                var custIds = pagedEntities.Where(x => !string.IsNullOrWhiteSpace(x.CustomerId)).Select(x => x.CustomerId!.Trim()).Distinct().ToList();
                var custDict = (await _customerRepository.All().AsNoTracking()
                    .Where(x => custIds.Contains(x.CustomerId) && !string.IsNullOrEmpty(x.CustomerId))
                    .Select(x => new { x.CustomerId, x.CustomerName, x.CustomerAddress })
                    .ToListAsync())
                    .Where(x => !string.IsNullOrWhiteSpace(x.CustomerId))
                    .GroupBy(x => x.CustomerId.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => (Name: (g.First().CustomerName ?? g.Key).Trim(), Address: (g.First().CustomerAddress ?? "").Trim()), StringComparer.OrdinalIgnoreCase);

                var modeDict = (await _shipmentModeRepository.All().AsNoTracking().ToListAsync())
                    .Where(x => !string.IsNullOrWhiteSpace(x.ExpenseTypeId))
                    .GroupBy(x => x.ExpenseTypeId.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => (g.First().ExpenseType ?? g.Key).Trim(), StringComparer.OrdinalIgnoreCase);

                Dictionary<string, (string Name, string Type)>? portDict = null;
                if (_portNameRepository != null)
                {
                    var portIds = pagedEntities.Where(x => !string.IsNullOrWhiteSpace(x.PortNameId)).Select(x => x.PortNameId!.Trim()).Distinct().ToList();
                    if (portIds.Count > 0)
                    {
                        var typeMap = new Dictionary<string, string>
                        {
                            { "0001", "Air Port" },
                            { "0002", "Sea Port" },
                            { "0003", "Land Port" },
                            { "0004", "ICD" },
                            { "0005", "DEPZ" },
                            { "0006", "EPZ" }
                        };

                        portDict = (await _portNameRepository.All().AsNoTracking()
                            .Where(x => portIds.Contains(x.PortNameId) && !string.IsNullOrEmpty(x.PortNameId))
                            .Select(x => new { x.PortNameId, x.PortName, x.PortId })
                            .ToListAsync())
                            .Where(x => !string.IsNullOrWhiteSpace(x.PortNameId))
                            .GroupBy(x => x.PortNameId.Trim(), StringComparer.OrdinalIgnoreCase)
                            .ToDictionary(
                                g => g.Key,
                                g => (
                                    (g.First().PortName ?? g.Key).Trim(),
                                    (g.First().PortId != null && typeMap.TryGetValue(g.First().PortId, out var pt)) ? pt : ""
                                ),
                                StringComparer.OrdinalIgnoreCase
                            );
                    }
                }

                var curMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "001", "BDT" },
                    { "002", "USD" },
                    { "003", "EUR" },
                    { "004", "JPY" },
                    { "005", "INR" },
                    { "006", "HKD" },
                    { "007", "GBP" },
                    { "008", "MYR" },
                    { "009", "CNY" }
                };

                var pageJobNos = pagedEntities.Where(x => !string.IsNullOrWhiteSpace(x.JobNo)).Select(x => x.JobNo!.Trim()).Distinct().ToList();
                Dictionary<string, int> docCounts = new(StringComparer.OrdinalIgnoreCase);
                if (pageJobNos.Count > 0)
                {
                    docCounts = (await _documentInfoRepository.All().AsNoTracking()
                        .Where(x => pageJobNos.Contains(x.JobNo))
                        .Select(x => new { x.JobNo })
                        .ToListAsync())
                        .Where(x => !string.IsNullOrWhiteSpace(x.JobNo))
                        .GroupBy(x => x.JobNo.Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
                }

                var data = pagedEntities.Select(d =>
                {
                    var cKey = (d.CustomerId ?? "").Trim();
                    var custInfo = (!string.IsNullOrEmpty(cKey) && custDict.TryGetValue(cKey, out var ci)) ? ci : (Name: "", Address: "");
                    var custName = custInfo.Name;
                    var custAddr = !string.IsNullOrWhiteSpace(d.CustomerAddress) ? d.CustomerAddress : custInfo.Address;
                    var mKey = (d.ExpenseTypeId ?? "").Trim();
                    var modeName = (!string.IsNullOrEmpty(mKey) && modeDict.TryGetValue(mKey, out var mName)) ? mName : "";
                    var pKey = (d.PortNameId ?? "").Trim();
                    var portInfo = (!string.IsNullOrEmpty(pKey) && portDict != null && portDict.TryGetValue(pKey, out var pi)) ? pi : ("", "");
                    var curKey = (d.CurrencyId ?? "").Trim();
                    var curName = (!string.IsNullOrEmpty(curKey) && curMap.TryGetValue(curKey, out var cur)) ? cur : "USD";
                    var jKey = (d.JobNo ?? "").Trim();
                    var docCount = (!string.IsNullOrEmpty(jKey) && docCounts.TryGetValue(jKey, out var count)) ? count : 0;
                    var effectiveRate = (d.Bdtrate.HasValue && d.Bdtrate.Value > 0) ? d.Bdtrate.Value : 120m;
                    var bdtVal = (d.InvoiceValue ?? d.Lcvalue ?? 0) * effectiveRate;

                    return new SepDocJobListDto
                    {
                        Tc = d.Tc,
                        CustomerId = d.CustomerId,
                        ShipmentModeId = d.ExpenseTypeId,
                        JobNo = d.JobNo,
                        JobDate = d.Date,
                        JobDateFormatted = d.Date.HasValue ? d.Date.Value.ToString("dd/MM/yyyy") : "",
                        CustomerName = custName,
                        CustomerAddress = custAddr,
                        ShipmentMode = modeName,
                        PortName = portInfo.Item1,
                        PortType = portInfo.Item2,
                        CurrencyName = curName,
                        DocReceivedDate = d.DocReceivedDate,
                        DocReceivedDateFormatted = d.DocReceivedDate.HasValue ? d.DocReceivedDate.Value.ToString("dd/MM/yyyy") : "",
                        LCValue = d.Lcvalue,
                        JobStatus = ResolveJobStatus(d.ShipmentStatus, d.DateOfClearence, d.CargoHandoverDate, d.Beno, d.Dischargedate, d.Ata, d.Eta, d.Etactgport, d.Etddate),
                        Eta = d.Etactgport ?? d.Eta,
                        EtaFormatted = (d.Etactgport ?? d.Eta).HasValue ? (d.Etactgport ?? d.Eta)!.Value.ToString("dd/MM/yyyy") : "",
                        InvoiceValue = d.InvoiceValue,
                        BdtRate = d.Bdtrate,
                        TotalBdtValue = bdtVal,
                        TotalBdtValueFormatted = bdtVal > 0 ? "BDT " + bdtVal.ToString("N0") : (d.Lcvalue.HasValue && d.Lcvalue.Value > 0 ? "BDT " + d.Lcvalue.Value.ToString("N0") : ""),
                        DocCount = docCount,

                        LcNo = d.Lcno,
                        InvoiceNo = d.InvoiceNo,
                        BillNo = d.BillNo ?? d.Beno,
                        ContainerNo = d.ContainerNo,
                        ContainerSize = d.ContainerSize,
                        MaterialDescription = d.MaterialDescription,
                        Quantity1 = d.Quntity1,
                        Unit1 = d.Unit1,
                        Quantity2 = d.Quntity2,
                        Unit2 = d.Unit2,
                        VesselName = d.VesselName,
                        DeliveryLocationCode = d.DeliveryLocationCode,
                        BranchCode = d.BranchCode ?? d.CompanyCode,
                        EstimatedDeliveryDate = d.Etactgport ?? d.Eta,
                        ActualDeliveryDate = d.Ata,
                        IsReceiptableExpense = "No",
                        Remarks = d.Remarks
                    };
                }).ToList();

                return new SepDocPagedResult<SepDocJobListDto>
                {
                    Data = data,
                    TotalRecords = totalCount,
                    FilteredRecords = filteredCount
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SepDocumentationService] GetJobsPagedAsync error: {ex}");
                return new SepDocPagedResult<SepDocJobListDto>();
            }
        }

        public async Task<SepDocDashboardSummaryVM> GetDashboardSummaryAsync(
            DateTime? dateFrom, DateTime? dateTo, string? customerId, string? shipmentMode, string? search, string? jobStatus = null)
        {
            var summary = new SepDocDashboardSummaryVM();
            try
            {
                var query = _sepDocumentationRepository.All().AsNoTracking();

                if (!string.IsNullOrWhiteSpace(customerId))
                {
                    var cList = customerId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (cList.Length == 1)
                        query = query.Where(x => x.CustomerId == cList[0]);
                    else if (cList.Length > 1)
                        query = query.Where(x => cList.Contains(x.CustomerId));
                }

                if (!string.IsNullOrWhiteSpace(shipmentMode))
                {
                    var mList = shipmentMode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    var matchedModeIds = await _shipmentModeRepository.All().AsNoTracking()
                        .Where(m => mList.Contains(m.ExpenseTypeId) || mList.Contains(m.ExpenseType))
                        .Select(m => m.ExpenseTypeId)
                        .ToListAsync();
                    if (matchedModeIds.Count > 0)
                        query = query.Where(x => matchedModeIds.Contains(x.ExpenseTypeId));
                    else if (mList.Length == 1)
                        query = query.Where(x => x.ExpenseTypeId == mList[0]);
                    else if (mList.Length > 1)
                        query = query.Where(x => mList.Contains(x.ExpenseTypeId));
                }

                if (dateFrom.HasValue)
                    query = query.Where(x => x.Date >= dateFrom.Value);

                if (dateTo.HasValue)
                {
                    var end = dateTo.Value.Date.AddDays(1);
                    query = query.Where(x => x.Date < end);
                }

                if (!string.IsNullOrWhiteSpace(search))
                {
                    search = search.Trim();
                    query = query.Where(x =>
                        (x.JobNo != null && x.JobNo.Contains(search)) ||
                        (x.InvoiceNo != null && x.InvoiceNo.Contains(search)) ||
                        (x.Lcno != null && x.Lcno.Contains(search)) ||
                        (x.ContainerNo != null && x.ContainerNo.Contains(search)) ||
                        (x.BillNo != null && x.BillNo.Contains(search)));
                }

                bool filterByCanonicalStatus = TryNormalizeCanonicalStatusFilter(jobStatus, out var targetSummaryStatus);
                if (!string.IsNullOrWhiteSpace(jobStatus) && !filterByCanonicalStatus)
                {
                    var status = jobStatus.Trim();
                    if (status.Equals("DocsPending", StringComparison.OrdinalIgnoreCase))
                    {
                        var jobNosWithDocs = _documentInfoRepository.All().AsNoTracking().Select(x => x.JobNo).Distinct();
                        query = query.Where(x => !jobNosWithDocs.Contains(x.JobNo));
                    }
                    else
                    {
                        query = query.Where(x => x.ShipmentStatus != null && x.ShipmentStatus.Contains(status));
                    }
                }

                var rawJobList = await query
                    .Select(d => new
                    {
                        d.Tc,
                        d.JobNo,
                        d.Date,
                        d.ExpenseTypeId,
                        d.ShipmentStatus,
                        d.DocReceivedDate,
                        d.DateOfClearence,
                        d.CargoHandoverDate,
                        d.Beno,
                        d.Dischargedate,
                        d.Ata,
                        d.Eta,
                        d.Etactgport,
                        d.Etddate,
                        d.InvoiceValue,
                        d.Lcvalue,
                        d.Bdtrate,
                        d.CustomerId,
                        d.PortNameId
                    })
                    .ToListAsync();

                var jobList = rawJobList
                    .Select(d => new
                    {
                        d.Tc,
                        d.JobNo,
                        d.Date,
                        d.ExpenseTypeId,
                        d.ShipmentStatus,
                        ResolvedStatus = ResolveJobStatus(d.ShipmentStatus, d.DateOfClearence, d.CargoHandoverDate, d.Beno, d.Dischargedate, d.Ata, d.Eta, d.Etactgport, d.Etddate),
                        d.DocReceivedDate,
                        d.DateOfClearence,
                        d.Ata,
                        d.Eta,
                        d.Etactgport,
                        d.InvoiceValue,
                        d.Lcvalue,
                        d.Bdtrate,
                        d.CustomerId,
                        d.PortNameId
                    })
                    .Where(d => !filterByCanonicalStatus || d.ResolvedStatus.Equals(targetSummaryStatus, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                summary.TotalJobs = jobList.Count;
                var modes = (await _shipmentModeRepository.All().AsNoTracking().ToListAsync())
                    .Where(x => !string.IsNullOrWhiteSpace(x.ExpenseTypeId))
                    .GroupBy(x => x.ExpenseTypeId.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => (g.First().ExpenseType ?? g.Key).Trim(), StringComparer.OrdinalIgnoreCase);

                if (summary.TotalJobs == 0)
                {
                    summary.ModeBreakdown = modes.Values
                        .Select(m => new ModeBreakdownItemDto { ShipmentMode = m, JobCount = 0, Percentage = 0 })
                        .ToList();

                    summary.StatusBreakdown = new List<StatusBreakdownItemDto>
                    {
                        new() { StatusName = "Pending", JobCount = 0, Percentage = 0, Color = "#8a97ab" },
                        new() { StatusName = "In Transit", JobCount = 0, Percentage = 0, Color = "#1d5fb4" },
                        new() { StatusName = "Customs Clearance", JobCount = 0, Percentage = 0, Color = "#e8930c" },
                        new() { StatusName = "Delivered", JobCount = 0, Percentage = 0, Color = "#2f9e5b" }
                    };
                    return summary;
                }

                // Status groupings using ResolvedStatus
                summary.PendingJobs = jobList.Count(x => x.ResolvedStatus == "Pending");
                summary.InTransitJobs = jobList.Count(x => x.ResolvedStatus == "In Transit");
                summary.ClearanceJobs = jobList.Count(x => x.ResolvedStatus == "Customs Clearance");
                summary.DeliveredJobs = jobList.Count(x => x.ResolvedStatus == "Delivered");

                // Total Invoice Value in BDT
                summary.TotalInvoiceValueBDT = jobList.Sum(x =>
                {
                    var rate = (x.Bdtrate.HasValue && x.Bdtrate.Value > 0) ? x.Bdtrate.Value : 120m;
                    return (x.InvoiceValue ?? x.Lcvalue ?? 0) * rate;
                });
                summary.TotalInvoiceValueFormatted = "BDT " + summary.TotalInvoiceValueBDT.ToString("N0");

                // Arrivals next 7 days: query undelivered shipments arriving today or in the next 7 days
                var today = DateTime.Today;
                var next7Days = today.AddDays(8);

                var upcomingCandidates = await _sepDocumentationRepository.All().AsNoTracking()
                    .Where(x => (x.Etactgport ?? x.Eta).HasValue &&
                                (x.Etactgport ?? x.Eta)!.Value >= today &&
                                (x.Etactgport ?? x.Eta)!.Value < next7Days)
                    .OrderBy(x => (x.Etactgport ?? x.Eta))
                    .Take(25)
                    .Select(x => new
                    {
                        x.Tc,
                        x.JobNo,
                        x.Date,
                        x.ExpenseTypeId,
                        x.ShipmentStatus,
                        x.DocReceivedDate,
                        x.DateOfClearence,
                        x.CargoHandoverDate,
                        x.Beno,
                        x.Dischargedate,
                        x.Ata,
                        Eta = x.Etactgport ?? x.Eta,
                        x.Etactgport,
                        x.Etddate,
                        x.InvoiceValue,
                        x.Lcvalue,
                        x.Bdtrate,
                        x.CustomerId,
                        x.PortNameId
                    })
                    .ToListAsync();

                var upcomingRaw = upcomingCandidates
                    .Where(x => ResolveJobStatus(x.ShipmentStatus, x.DateOfClearence, x.CargoHandoverDate, x.Beno, x.Dischargedate, x.Ata, x.Eta, x.Etactgport, x.Etddate) != "Delivered")
                    .Take(10)
                    .ToList();

                summary.ArrivalsNext7Days = upcomingRaw.Count;

                // Avg clearance days
                var completedWithDates = jobList.Where(x => x.DocReceivedDate.HasValue && (x.DateOfClearence.HasValue || x.Ata.HasValue)).ToList();
                if (completedWithDates.Count > 0)
                {
                    summary.AvgClearanceDays = Math.Round(completedWithDates.Average(x => (double)(Math.Max(0, ((x.DateOfClearence ?? x.Ata!.Value).Date - x.DocReceivedDate!.Value.Date).TotalDays))), 1);
                }
                else
                {
                    summary.AvgClearanceDays = 5.0;
                }

                // On time delivery rate
                var deliveredJobs = jobList.Where(x => x.ResolvedStatus == "Delivered").ToList();
                if (deliveredJobs.Count > 0)
                {
                    var onTime = deliveredJobs.Count(x => !x.Eta.HasValue || !x.Ata.HasValue || x.Ata.Value.Date <= x.Eta.Value.Date);
                    summary.OnTimeDeliveryRate = Math.Round(((double)onTime / deliveredJobs.Count) * 100, 1);
                }
                else
                {
                    summary.OnTimeDeliveryRate = 100.0;
                }

                // Docs pending (jobs with 0 docs)
                var targetJobNos = jobList.Where(x => !string.IsNullOrWhiteSpace(x.JobNo)).Select(x => x.JobNo!.Trim()).Distinct().ToList();
                HashSet<string> jobsWithDocsSet = new(StringComparer.OrdinalIgnoreCase);
                if (targetJobNos.Count > 0)
                {
                    var docJobNos = await _documentInfoRepository.All().AsNoTracking()
                        .Where(x => targetJobNos.Contains(x.JobNo))
                        .Select(x => x.JobNo)
                        .Distinct()
                        .ToListAsync();
                    jobsWithDocsSet = new HashSet<string>(docJobNos.Where(j => !string.IsNullOrWhiteSpace(j)).Select(j => j!.Trim()), StringComparer.OrdinalIgnoreCase);
                }
                summary.DocsPendingJobs = jobList.Count(x => string.IsNullOrWhiteSpace(x.JobNo) || !jobsWithDocsSet.Contains(x.JobNo.Trim()));

                // Shipment Mode Breakdown
                summary.ModeBreakdown = jobList
                    .GroupBy(x => (x.ExpenseTypeId ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                    .Select(g =>
                    {
                        var key = g.Key;
                        var modeName = modes.TryGetValue(key, out var name) && !string.IsNullOrWhiteSpace(name)
                            ? name
                            : (string.IsNullOrEmpty(key) ? "Unassigned" : key);
                        var count = g.Count();
                        var val = g.Sum(x =>
                        {
                            var rate = (x.Bdtrate.HasValue && x.Bdtrate.Value > 0) ? x.Bdtrate.Value : 120m;
                            return (x.InvoiceValue ?? x.Lcvalue ?? 0) * rate;
                        });
                        return new ModeBreakdownItemDto
                        {
                            ShipmentModeId = key,
                            ShipmentMode = modeName,
                            JobCount = count,
                            TotalBdtValue = val,
                            Percentage = summary.TotalJobs > 0 ? Math.Round(((double)count / summary.TotalJobs) * 100, 1) : 0
                        };
                    })
                    .OrderByDescending(x => x.JobCount)
                    .ToList();

                // Status Breakdown - exactly 4 statuses summing to TotalJobs
                int otherJobs = summary.TotalJobs - (summary.PendingJobs + summary.InTransitJobs + summary.ClearanceJobs + summary.DeliveredJobs);
                if (otherJobs > 0)
                {
                    summary.PendingJobs += otherJobs;
                }

                summary.StatusBreakdown = new List<StatusBreakdownItemDto>
                {
                    new() { StatusName = "Pending", JobCount = summary.PendingJobs, Percentage = summary.TotalJobs > 0 ? Math.Round(((double)summary.PendingJobs / summary.TotalJobs) * 100, 1) : 0, Color = "#8a97ab" },
                    new() { StatusName = "In Transit", JobCount = summary.InTransitJobs, Percentage = summary.TotalJobs > 0 ? Math.Round(((double)summary.InTransitJobs / summary.TotalJobs) * 100, 1) : 0, Color = "#1d5fb4" },
                    new() { StatusName = "Customs Clearance", JobCount = summary.ClearanceJobs, Percentage = summary.TotalJobs > 0 ? Math.Round(((double)summary.ClearanceJobs / summary.TotalJobs) * 100, 1) : 0, Color = "#e8930c" },
                    new() { StatusName = "Delivered", JobCount = summary.DeliveredJobs, Percentage = summary.TotalJobs > 0 ? Math.Round(((double)summary.DeliveredJobs / summary.TotalJobs) * 100, 1) : 0, Color = "#2f9e5b" }
                };

                if (upcomingRaw.Count > 0)
                {
                    var custIds = upcomingRaw.Where(x => !string.IsNullOrEmpty(x.CustomerId)).Select(x => x.CustomerId!).Distinct().ToList();
                    var custDict = (await _customerRepository.All().AsNoTracking()
                        .Where(x => custIds.Contains(x.CustomerId) && !string.IsNullOrEmpty(x.CustomerId))
                        .Select(x => new { x.CustomerId, x.CustomerName })
                        .ToListAsync())
                        .Where(x => !string.IsNullOrWhiteSpace(x.CustomerId))
                        .GroupBy(x => x.CustomerId.Trim(), StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => (g.First().CustomerName ?? g.Key).Trim(), StringComparer.OrdinalIgnoreCase);

                    Dictionary<string, string>? portDict = null;
                    if (_portNameRepository != null)
                    {
                        var portIds = upcomingRaw.Where(x => !string.IsNullOrEmpty(x.PortNameId)).Select(x => x.PortNameId!).Distinct().ToList();
                        if (portIds.Count > 0)
                        {
                            portDict = (await _portNameRepository.All().AsNoTracking()
                                .Where(x => portIds.Contains(x.PortNameId) && !string.IsNullOrEmpty(x.PortNameId))
                                .Select(x => new { x.PortNameId, x.PortName })
                                .ToListAsync())
                                .Where(x => !string.IsNullOrWhiteSpace(x.PortNameId))
                                .GroupBy(x => x.PortNameId.Trim(), StringComparer.OrdinalIgnoreCase)
                                .ToDictionary(g => g.Key, g => (g.First().PortName ?? g.Key).Trim(), StringComparer.OrdinalIgnoreCase);
                        }
                    }

                    summary.UpcomingArrivals = upcomingRaw.Select(x =>
                    {
                        DateTime etaVal = (x.Etactgport ?? x.Eta) ?? today;
                        int daysLeft = Math.Max(0, (int)(etaVal.Date - today).TotalDays);
                        var cKey = (x.CustomerId ?? "").Trim();
                        var mKey = (x.ExpenseTypeId ?? "").Trim();
                        var pKey = (x.PortNameId ?? "").Trim();

                        return new UpcomingArrivalItemDto
                        {
                            Tc = x.Tc,
                            JobNo = x.JobNo ?? "",
                            CustomerName = custDict.TryGetValue(cKey, out var cName) ? cName : (string.IsNullOrEmpty(cKey) ? "Customer" : cKey),
                            ShipmentMode = modes.TryGetValue(mKey, out var mName) ? mName : (string.IsNullOrEmpty(mKey) ? "" : mKey),
                            Eta = etaVal,
                            EtaFormatted = etaVal.ToString("dd/MM/yyyy"),
                            PortName = (portDict != null && portDict.TryGetValue(pKey, out var pName)) ? pName : (string.IsNullOrEmpty(pKey) ? "" : pKey),
                            DaysLeft = daysLeft
                        };
                    }).ToList();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SepDocumentationService] GetDashboardSummaryAsync error: {ex}");
            }

            summary.ModeBreakdown ??= new List<ModeBreakdownItemDto>();
            summary.StatusBreakdown ??= new List<StatusBreakdownItemDto>();
            summary.UpcomingArrivals ??= new List<UpcomingArrivalItemDto>();
            return summary;
        }

        #endregion

        #region Detail

        public async Task<SepDocumentationEntryViewModel> GetJobDetailAsync(decimal tc)
        {
            var h = await _sepDocumentationRepository.All().AsNoTracking().FirstOrDefaultAsync(x => x.Tc == tc);
            if (h == null) return new SepDocumentationEntryViewModel();
            return await MapToViewModelAsync(h);
        }

        public async Task<SepDocumentationEntryViewModel> GetJobDetailByJobNoAsync(string jobNo)
        {
            var h = await _sepDocumentationRepository.All().AsNoTracking().FirstOrDefaultAsync(x => x.JobNo == jobNo);
            if (h == null) return new SepDocumentationEntryViewModel();
            return await MapToViewModelAsync(h);
        }

        private async Task<SepDocumentationEntryViewModel> MapToViewModelAsync(GCTL.Data.Models.SepDocumentation h)
        {
            var transportModeTypeId = await GetTransportModeTypeAsync(h.ExpenseTypeId);

            return new SepDocumentationEntryViewModel
            {
                Tc = h.Tc,
                JobNo = h.JobNo,
                PrifixId = h.PrifixId,
                //IsCustomJobNo = h.IsCustomJobNo == "1" || h.IsCustomJobNo == "true",
                IsCustomJobNo = h.IsCustomJobNo == "1" || h.IsCustomJobNo == "true" ? "1" : "0",
                ShipmentModeId = h.ExpenseTypeId,
                BranchCode = h.BranchCode,
                TransportModeTypeId = transportModeTypeId,
                Date = h.Date,
                CustomerId = h.CustomerId,
                CustomerAddress = h.CustomerAddress,
                DeliveryLocationCode = h.DeliveryLocationCode,
                PortId = h.PortId,
                PortNameId = h.PortNameId,
                DocReceivedDate = h.DocReceivedDate,
                ExpNo = h.ExpNo,
                ExpDate = h.ExpDate,
                LCNo = h.Lcno,
                LCDate = h.Lcdate,
                LCValue = h.Lcvalue,
                CurrencyId = h.CurrencyId,
                BDTRate = h.Bdtrate,
                IPNo = h.Ipno,
                IPDate = h.Ipdate,
                ImporterID = h.ImporterId,
                ExporterID = h.ExporterId,
                InvoiceNo = h.InvoiceNo,
                InvoiceDate = h.InvoiceDate,
                InvoiceValue = h.InvoiceValue,
                InvoiceCurrencyID = h.InvoiceCurrencyId,
                AssessableRate = h.AssessableRate,
                AssessableValue = h.AssessableValue,
                BLNo = h.Beno,          // legacy: BLNo tracked via Beno/Bldate pairing in existing code
                BLDate = h.Bldate,
                ContainerNo = h.ContainerNo,
                ContainerSize = h.ContainerSize,
                MaterialDescription = h.MaterialDescription,
                Quntity1 = h.Quntity1,
                Unit1 = h.Unit1,
                Quntity2 = h.Quntity2,
                Unit2 = h.Unit2,
                FWDR_ShippingAgent = h.FwdrShippingAgent,
                NameOfFreightForwarder = h.NameOfFreightForwarder,
                VesselRottNo = h.VesselRottNo,
                PlaceOfLoadingID = h.PlaceOfLoadingId,
                ShedYardID = h.ShedYardId,
                HAWB = h.Hawb,
                MAWB = h.Mawb,
                AssessmentNo = h.AssessmentNo,
                RNo = h.Rno,
                ClientStationwiseSLNo = h.ClientStationwiseSlno,
                FreightCharge = h.FreightCharge,
                LCANo = h.Lcano,
                VesselName = h.VesselName,
                PortType = h.PortId,
                ShipmentStatus = string.IsNullOrWhiteSpace(h.ShipmentStatus) ? "" : NormalizeStatus(h.ShipmentStatus),
                Remarks = h.Remarks,

                // shared
                ETDDate = h.Etddate,
                ETACTGPORT = h.Etactgport,
                DocsBankSignDate = h.DocsBankSignDate,
                BENo = h.Beno,
                BEDate = h.Bedate,
                ActualDeliveryDate = h.Ata,

                // Operational & Service Type Dynamic Fields
                IsTransportExpenses = h.IsTransportExpenses,
                ExpenseTypeIdTransport = h.ExpenseTypeIdTransport,
                ShipmentModelId = h.ShipmentModelId,
                ContainerLoadingTypeId = h.ContainerLoadingTypeId,
                Etb = h.Etb,
                Atb = h.Atb,
                DateOfClearence = h.DateOfClearence,
                UnStuffingLocationDate = h.UnStuffingLocationDate,
                UndertakingNo = h.UndertakingNo,
                PONo = h.Pono,
                ConsoleNo = h.ConsoleNo,
                DocumentTypeId = h.DocumentTypeId,
                SupplierId = h.SupplierId,

                // sea
                FinalIgmRecDate = h.FinalIgmRecDate,
                ShipArrivedDate = h.Shiparriveddate,
                UnstuffDischargeDate = h.UnStuffingLocationDate,
                EstimatedDeliveryDate = h.Eta,

                // air
                FlightArrivalDate = h.Atb,
                ArrivalNoticeDate = h.ArrivalNoticeDate,

                // Freight Forwarding Fields
                FfshipperCode = h.FfshipperCode,
                FfconsigneeCodeImporter = h.FfconsigneeCodeImporter,
                FfconsigneeCodeExporter = h.FfconsigneeCodeExporter,
                FfnotifyPartyCode = h.FfnotifyPartyCode,
                FffrieightTermsCode = h.FffrieightTermsCode,
                Ffpolcode = h.Ffpolcode,
                Ffpodcode = h.Ffpodcode,
                FfpodeliverCode = h.FfpodeliverCode,
                FfgrossWeight = h.FfgrossWeight,
                FfgrossWeightUnit = h.FfgrossWeightUnit,
                Ffcbm = h.Ffcbm,
                Ffmawb = h.Ffmawb,
                Ffhawb = h.Ffhawb,
                Ffhawbdate = h.Ffhawbdate,
                FfdepartureDate = h.FfdepartureDate,
                FfarrivalDate = h.FfarrivalDate,
                Ffcommodity = h.Ffcommodity,
                FfcarrierName = h.FfcarrierName,
                Ffetd = h.Ffetd,

                CreatedAt = h.Ldate,
                UpdatedAt = h.ModifyDate
            };
        }

        #endregion

        #region Save / Delete

        //public async Task<CommonReturnViewModel> SaveDocumentationAsync(SepDocumentationEntryViewModel model, string company, string loginUser)
        //{
        //    await _sepDocumentationRepository.BeginTransactionAsync();
        //    try
        //    {
        //        bool isNew = model.Tc == 0;
        //        GCTL.Data.Models.SepDocumentation entity;

        //        if (isNew)
        //        {
        //            var dupExists = await _sepDocumentationRepository.All()
        //                .AnyAsync(x => (x.InvoiceNo == model.InvoiceNo && !string.IsNullOrEmpty(model.InvoiceNo))
        //                            || (x.ExpNo == model.ExpNo && !string.IsNullOrEmpty(model.ExpNo)));
        //            if (dupExists)
        //            {
        //                await _sepDocumentationRepository.RollbackTransactionAsync();
        //                return new CommonReturnViewModel { Success = false, Message = "Exp. No or Invoice No already exists" };
        //            }

        //            entity = new GCTL.Data.Models.SepDocumentation
        //            {
        //                JobNo = model.JobNo,
        //                Ldate = DateTime.Now,
        //                Luser = loginUser,
        //                CompanyCode = company
        //            };
        //        }
        //        else
        //        {
        //            entity = await _sepDocumentationRepository.All().FirstOrDefaultAsync(x => x.Tc == model.Tc);
        //            if (entity == null)
        //            {
        //                await _sepDocumentationRepository.RollbackTransactionAsync();
        //                return new CommonReturnViewModel { Success = false, Message = "Job not found" };
        //            }

        //            var duplicate = await _sepDocumentationRepository.All()
        //                .AnyAsync(x => x.Tc != model.Tc &&
        //                              ((x.InvoiceNo == model.InvoiceNo && !string.IsNullOrEmpty(model.InvoiceNo))
        //                            || (x.ExpNo == model.ExpNo && !string.IsNullOrEmpty(model.ExpNo))));
        //            if (duplicate)
        //            {
        //                await _sepDocumentationRepository.RollbackTransactionAsync();
        //                return new CommonReturnViewModel { Success = false, Message = "Exp. No or Invoice No already exists" };
        //            }
        //        }

        //        entity.PrifixId = model.PrifixId??"";
        //        entity.IsCustomJobNo = model.IsCustomJobNo?.ToString()??"";
        //        entity.ExpenseTypeId = model.ShipmentModeId??"";
        //        entity.Date = model.Date??null;
        //        entity.CustomerId = model.CustomerId??"";
        //        entity.CustomerAddress = model.CustomerAddress??"";
        //        entity.DeliveryLocationCode = model.DeliveryLocationCode??"";
        //        entity.PortId = model.PortId??"";
        //        entity.PortNameId = model.PortNameId??"";
        //        entity.DocReceivedDate = model.DocReceivedDate??null;
        //        entity.ExpNo = model.ExpNo??"";
        //        entity.ExpDate = model.ExpDate??null;
        //        entity.Lcno = model.LCNo??"";
        //        entity.Lcdate = model.LCDate??null;
        //        entity.Lcvalue = model.LCValue??0m;
        //        entity.CurrencyId = model.CurrencyId??"";
        //        entity.Bdtrate = model.BDTRate??0m;
        //        entity.Ipno = model.IPNo??"";
        //        entity.Ipdate = model.IPDate??null;
        //        entity.ImporterId = model.ImporterID??"";
        //        entity.ExporterId = model.ExporterID??"";
        //        entity.InvoiceNo = model.InvoiceNo??"";
        //        entity.InvoiceDate = model.InvoiceDate??null;
        //        entity.InvoiceValue = model.InvoiceValue??0m;
        //        entity.InvoiceCurrencyId = model.InvoiceCurrencyID??"";
        //        entity.AssessableRate = model.AssessableRate??0m;
        //        entity.AssessableValue = model.AssessableValue??0m;
        //        entity.Bldate = model.BLDate??null;
        //        entity.ContainerNo = model.ContainerNo??"";
        //        entity.ContainerSize = model.ContainerSize??"";
        //        entity.MaterialDescription = model.MaterialDescription??"";
        //        entity.Quntity1 = model.Quntity1??0m;
        //        entity.Unit1 = model.Unit1??"";
        //        entity.Quntity2 = model.Quntity2??0m;
        //        entity.Unit2 = model.Unit2??"";
        //        entity.FwdrShippingAgent = model.FWDR_ShippingAgent??"";
        //        entity.NameOfFreightForwarder = model.NameOfFreightForwarder??"";
        //        entity.VesselRottNo = model.VesselRottNo??"";
        //        entity.PlaceOfLoadingId = model.PlaceOfLoadingID??"";
        //        entity.ShedYardId = model.ShedYardID??"";
        //        entity.Hawb = model.HAWB??"";
        //        entity.Mawb = model.MAWB??"";
        //        entity.AssessmentNo = model.AssessmentNo??"";
        //        entity.Rno = model.RNo??"";
        //        entity.ClientStationwiseSlno = model.ClientStationwiseSLNo??"";
        //        entity.FreightCharge = model.FreightCharge??"";
        //        entity.Lcano = model.LCANo??"";
        //        entity.Remarks = model.Remarks??"";

        //        // shared Sea+Air fields
        //        entity.Etddate = model.ETDDate??null;
        //        //entity.DocsBankSignDate = model.DocsBankSignDate;
        //        entity.Beno = model.BENo??"";
        //        entity.Bedate = model.BEDate??null;
        //        entity.Ata = model.ActualDeliveryDate?? null;

        //        // Sea-only fields (only persist if Sea, otherwise leave / clear)
        //        var transportType = (model.TransportModeTypeId ?? await GetTransportModeTypeAsync(model.ShipmentModeId) ?? "").ToUpperInvariant();

        //        if (transportType.Contains("SEA"))
        //        {
        //            //entity.FinalIgmRecDate = model.FinalIgmRecDate;
        //            entity.Shiparriveddate = model.ShipArrivedDate ?? null;
        //            entity.UnStuffingLocationDate = model.UnstuffDischargeDate ?? null;
        //            entity.Eta = model.EstimatedDeliveryDate ?? null;

        //            // clear air-only
        //            entity.Atb = null;
        //            //entity.ArrivalNoticeDate = null;
        //        }
        //        else if (transportType.Contains("AIR"))
        //        {
        //            entity.Atb = model.FlightArrivalDate ?? null;
        //            //entity.ArrivalNoticeDate = model.ArrivalNoticeDate;

        //            // clear sea-only
        //            //entity.FinalIgmRecDate = null;
        //            entity.Shiparriveddate = model.ShipArrivedDate ?? null;
        //            entity.UnStuffingLocationDate = model.UnstuffDischargeDate ?? null;
        //            entity.Eta = model.ETDDate ?? null;
        //        }

        //        entity.Luser = loginUser ?? entity.Luser??"";

        //        if (isNew)
        //        {
        //            await _sepDocumentationRepository.AddAsync(entity);
        //        }
        //        else
        //        {
        //            entity.ModifyDate = DateTime.Now;
        //            await _sepDocumentationRepository.UpdateAsync(entity);
        //        }

        //        await _sepDocumentationRepository.CommitTransactionAsync();

        //        return new CommonReturnViewModel
        //        {
        //            Success = true,
        //            Message = isNew ? "Data added successfully" : "Record updated successfully",
        //            Data = entity.JobNo
        //        };
        //    }
        //    catch (Exception ex)
        //    {
        //        await _sepDocumentationRepository.RollbackTransactionAsync();
        //        return new CommonReturnViewModel { Success = false, Message = "Failed to save data: " + ex.Message };
        //    }
        //}

        //public async Task<CommonReturnViewModel> SaveDocumentationAsync(SepDocumentationEntryViewModel model, string company, string loginUser)
        //{
        //    await _sepDocumentationRepository.BeginTransactionAsync();
        //    try
        //    {
        //        if (model == null)
        //        {
        //            await _sepDocumentationRepository.RollbackTransactionAsync();
        //            return new CommonReturnViewModel { Success = false, Message = "Invalid documentation data." };
        //        }

        //        bool isNew = !model.Tc.HasValue || model.Tc.Value == 0;
        //        GCTL.Data.Models.SepDocumentation entity;
        //        DateTime now = DateTime.Now;

        //        if (isNew)
        //        {
        //            var duplicateExists = await _sepDocumentationRepository
        //                .All()
        //                .AnyAsync(x =>
        //                    (!string.IsNullOrWhiteSpace(model.InvoiceNo) && x.InvoiceNo == model.InvoiceNo) ||
        //                    (!string.IsNullOrWhiteSpace(model.ExpNo) && x.ExpNo == model.ExpNo));

        //            if (duplicateExists)
        //            {
        //                await _sepDocumentationRepository.RollbackTransactionAsync();
        //                return new CommonReturnViewModel { Success = false, Message = "Exp. No or Invoice No already exists." };
        //            }

        //            entity = new GCTL.Data.Models.SepDocumentation
        //            {
        //                Ldate = now,
        //                Luser = loginUser ?? string.Empty,
        //                CompanyCode = company ?? string.Empty,

        //            };
        //        }
        //        else
        //        {
        //            entity = await _sepDocumentationRepository.All().AsNoTracking().FirstOrDefaultAsync(x => x.Tc == model.Tc.Value);

        //            if (entity == null)
        //            {
        //                await _sepDocumentationRepository.RollbackTransactionAsync();
        //                return new CommonReturnViewModel { Success = false, Message = "Documentation record not found." };
        //            }

        //            var duplicateExists = await _sepDocumentationRepository
        //                .All()
        //                .AnyAsync(x =>
        //                    x.Tc != model.Tc.Value &&
        //                    ((!string.IsNullOrWhiteSpace(model.InvoiceNo) && x.InvoiceNo == model.InvoiceNo) ||
        //                     (!string.IsNullOrWhiteSpace(model.ExpNo) && x.ExpNo == model.ExpNo)));

        //            if (duplicateExists)
        //            {
        //                await _sepDocumentationRepository.RollbackTransactionAsync();
        //                return new CommonReturnViewModel { Success = false, Message = "Exp. No or Invoice No already exists." };
        //            }
        //        }

        //        entity.JobNo = model.JobNo ?? entity.JobNo ?? string.Empty;
        //        entity.PrifixId = model.PrifixId ?? entity.PrifixId ?? string.Empty;
        //        entity.Date = model.Date ?? entity.Date;
        //        entity.IsCustomJobNo = model.IsCustomJobNo.HasValue ? model.IsCustomJobNo.Value.ToString() : (entity.IsCustomJobNo ?? string.Empty);
        //        entity.ExpenseTypeId = model.ShipmentModeId ?? entity.ExpenseTypeId ?? string.Empty;
        //        entity.CustomerId = model.CustomerId ?? entity.CustomerId ?? string.Empty;
        //        entity.CustomerAddress = model.CustomerAddress ?? entity.CustomerAddress ?? string.Empty;
        //        entity.DeliveryLocationCode = model.DeliveryLocationCode ?? entity.DeliveryLocationCode ?? string.Empty;
        //        entity.PortId = model.PortId ?? entity.PortId ?? string.Empty;
        //        entity.PortNameId = model.PortNameId ?? entity.PortNameId ?? string.Empty;
        //        entity.DocReceivedDate = model.DocReceivedDate ?? entity.DocReceivedDate;

        //        entity.ExpNo = model.ExpNo ?? entity.ExpNo ?? string.Empty;
        //        entity.ExpDate = model.ExpDate ?? entity.ExpDate;

        //        entity.Lcno = model.LCNo ?? entity.Lcno ?? string.Empty;
        //        entity.Lcdate = model.LCDate ?? entity.Lcdate;
        //        entity.Lcvalue = model.LCValue ?? entity.Lcvalue ?? 0m;
        //        entity.CurrencyId = model.CurrencyId ?? entity.CurrencyId ?? string.Empty;
        //        entity.Bdtrate = model.BDTRate ?? entity.Bdtrate ?? 0m;

        //        entity.Ipno = model.IPNo ?? entity.Ipno ?? string.Empty;
        //        entity.Ipdate = model.IPDate ?? entity.Ipdate;

        //        entity.ImporterId = model.ImporterID ?? entity.ImporterId ?? string.Empty;
        //        entity.ExporterId = model.ExporterID ?? entity.ExporterId ?? string.Empty;

        //        entity.InvoiceNo = model.InvoiceNo ?? entity.InvoiceNo ?? string.Empty;
        //        entity.InvoiceDate = model.InvoiceDate ?? entity.InvoiceDate;
        //        entity.InvoiceValue = model.InvoiceValue ?? entity.InvoiceValue ?? 0m;
        //        entity.InvoiceCurrencyId = model.InvoiceCurrencyID ?? entity.InvoiceCurrencyId ?? string.Empty;

        //        entity.AssessableRate = model.AssessableRate ?? entity.AssessableRate ?? 0m;
        //        entity.AssessableValue = model.AssessableValue ?? entity.AssessableValue ?? 0m;

        //        entity.ContainerNo = model.ContainerNo ?? entity.ContainerNo ?? string.Empty;
        //        entity.ContainerSize = model.ContainerSize ?? entity.ContainerSize ?? string.Empty;
        //        entity.MaterialDescription = model.MaterialDescription ?? entity.MaterialDescription ?? string.Empty;
        //        entity.Quntity1 = model.Quntity1 ?? entity.Quntity1 ?? 0m;
        //        entity.Unit1 = model.Unit1 ?? entity.Unit1 ?? string.Empty;
        //        entity.Quntity2 = model.Quntity2 ?? entity.Quntity2 ?? 0m;
        //        entity.Unit2 = model.Unit2 ?? entity.Unit2 ?? string.Empty;

        //        entity.FwdrShippingAgent = model.FWDR_ShippingAgent ?? entity.FwdrShippingAgent ?? string.Empty;
        //        entity.NameOfFreightForwarder = model.NameOfFreightForwarder ?? entity.NameOfFreightForwarder ?? string.Empty;
        //        entity.VesselRottNo = model.VesselRottNo ?? entity.VesselRottNo ?? string.Empty;
        //        entity.PlaceOfLoadingId = model.PlaceOfLoadingID ?? entity.PlaceOfLoadingId ?? string.Empty;
        //        entity.ShedYardId = model.ShedYardID ?? entity.ShedYardId ?? string.Empty;

        //        entity.Hawb = model.HAWB ?? entity.Hawb ?? string.Empty;
        //        entity.Mawb = model.MAWB ?? entity.Mawb ?? string.Empty;

        //        entity.AssessmentNo = model.AssessmentNo ?? entity.AssessmentNo ?? string.Empty;
        //        entity.Rno = model.RNo ?? entity.Rno ?? string.Empty;
        //        entity.ClientStationwiseSlno = model.ClientStationwiseSLNo ?? entity.ClientStationwiseSlno ?? string.Empty;

        //        entity.FreightCharge = model.FreightCharge ?? entity.FreightCharge ?? string.Empty;
        //        entity.Lcano = model.LCANo ?? entity.Lcano ?? string.Empty;
        //        entity.Remarks = model.Remarks ?? entity.Remarks ?? string.Empty;

        //        entity.Etddate = model.ETDDate ?? entity.Etddate;
        //        entity.Etactgport = model.ETACTGPORT ?? entity.Etactgport;
        //        entity.Beno = model.BENo ?? entity.Beno ?? string.Empty;
        //        entity.Bedate = model.BEDate ?? entity.Bedate;
        //        entity.Ata = model.ActualDeliveryDate ?? entity.Ata;

        //        var transportType = (model.TransportModeTypeId ?? await GetTransportModeTypeAsync(model.ShipmentModeId) ?? string.Empty)
        //            .Trim()
        //            .ToUpperInvariant();

        //        if (transportType == "002" || transportType.Contains("SEA"))
        //        {
        //            entity.Shiparriveddate = model.ShipArrivedDate ?? entity.Shiparriveddate;
        //            entity.UnStuffingLocationDate = model.UnstuffDischargeDate ?? entity.UnStuffingLocationDate;
        //            entity.Eta = model.EstimatedDeliveryDate ?? entity.Eta;
        //        }
        //        else if (transportType == "001" || transportType.Contains("AIR"))
        //        {
        //            entity.Atb = model.FlightArrivalDate ?? entity.Atb;
        //            entity.Eta = model.EstimatedDeliveryDate ?? model.ETDDate ?? entity.Eta;
        //        }
        //        else
        //        {
        //            entity.Shiparriveddate = model.ShipArrivedDate ?? entity.Shiparriveddate;
        //            entity.UnStuffingLocationDate = model.UnstuffDischargeDate ?? entity.UnStuffingLocationDate;
        //            entity.Eta = model.EstimatedDeliveryDate ?? model.ETDDate ?? entity.Eta;
        //            entity.Atb = model.FlightArrivalDate ?? entity.Atb;
        //        }

        //        entity.FinalIgmRecDate = model.FinalIgmRecDate ?? entity.FinalIgmRecDate;
        //        entity.DocsBankSignDate = model.DocsBankSignDate ?? entity.DocsBankSignDate;
        //        entity.ArrivalNoticeDate = model.ArrivalNoticeDate ?? entity.ArrivalNoticeDate;

        //        entity.UndertakingNo = entity.UndertakingNo ?? string.Empty;
        //        entity.BillNo = entity.BillNo ?? string.Empty;
        //        entity.Pono = entity.Pono ?? string.Empty;
        //        entity.Etb = entity.Etb??null;
        //        entity.DateOfClearence = entity.DateOfClearence;
        //        entity.ShipmentStatus = entity.ShipmentStatus ?? string.Empty;
        //        entity.Lip = entity.Lip ?? string.Empty;
        //        entity.Lmac = entity.Lmac ?? string.Empty;
        //        entity.EmployeeId = entity.EmployeeId ?? string.Empty;
        //        entity.SupplierId = entity.SupplierId ?? string.Empty;
        //        entity.TransportCost = entity.TransportCost ?? 0m;
        //        entity.VehicleId = entity.VehicleId ?? string.Empty;
        //        entity.Vehicle = entity.Vehicle ?? string.Empty;
        //        entity.Vendor = entity.Vendor ?? string.Empty;
        //        entity.DocumentationId = entity.DocumentationId ?? string.Empty;
        //        entity.ConsoleNo = entity.ConsoleNo ?? string.Empty;
        //        entity.IsEdit = entity.IsEdit ?? false;
        //        entity.MinimumAgencyCom = entity.MinimumAgencyCom ?? 0m;
        //        entity.CommOnInvoiceValue = entity.CommOnInvoiceValue ?? 0m;
        //        entity.DocumentTypeId = entity.DocumentTypeId ?? string.Empty;
        //        entity.Dischargedate = entity.Dischargedate;
        //        entity.CustomerIdImporter = entity.CustomerIdImporter ?? string.Empty;
        //        entity.DocumentHandoverDate = entity.DocumentHandoverDate;
        //        entity.CargoHandoverDate = entity.CargoHandoverDate;
        //        entity.DepotId = entity.DepotId ?? string.Empty;
        //        entity.BookingConfirmationReference = entity.BookingConfirmationReference ?? string.Empty;
        //        entity.PackingQuantity = entity.PackingQuantity ?? 0m;
        //        entity.PackingUnitType = entity.PackingUnitType ?? string.Empty;
        //        entity.Etactgport = entity.Etactgport;
        //        entity.Bldate = entity.Bldate;

        //        entity.Luser = loginUser ?? entity.Luser ?? string.Empty;
        //        entity.Ldate = entity.Ldate ?? now;
        //        entity.CompanyCode = company ?? entity.CompanyCode ?? string.Empty;
        //        entity.ModifyDate = isNew ? entity.ModifyDate : now;

        //        if (isNew)
        //        {
        //            await _sepDocumentationRepository.AddAsync(entity);
        //        }
        //        else
        //        {
        //            await _sepDocumentationRepository.UpdateAsync(entity);
        //        }

        //        await _sepDocumentationRepository.CommitTransactionAsync();
        //        return new CommonReturnViewModel
        //        {
        //            Success = true,
        //            Message = isNew ? "Data added successfully" : "Record updated successfully",
        //            Data = entity.JobNo
        //        };
        //    }
        //    catch (Exception ex)
        //    {
        //        await _sepDocumentationRepository.RollbackTransactionAsync();
        //        return new CommonReturnViewModel { Success = false, Message = "Failed to save data: " + ex.Message };
        //    }
        //}

        public async Task<CommonReturnViewModel> SaveDocumentationAsync(SepDocumentationEntryViewModel model,string company,string loginUser)
        {
            await _sepDocumentationRepository.BeginTransactionAsync();

            try
            {
                if (model == null)
                {
                    await _sepDocumentationRepository.RollbackTransactionAsync();

                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = "Invalid documentation data."
                    };
                }

                bool isNew = !model.Tc.HasValue || model.Tc.Value == 0;

                GCTL.Data.Models.SepDocumentation? entity;
                DateTime now = DateTime.Now;
                if (isNew)
                {
                    var duplicateExists = await _sepDocumentationRepository.All().AnyAsync(x =>(!string.IsNullOrWhiteSpace(model.InvoiceNo) && x.InvoiceNo == model.InvoiceNo) || (!string.IsNullOrWhiteSpace(model.ExpNo) &&
                             x.ExpNo == model.ExpNo));

                    if (duplicateExists)
                    {
                        await _sepDocumentationRepository.RollbackTransactionAsync();
                        return new CommonReturnViewModel
                        {
                            Success = false,
                            Message = "Exp. No or Invoice No already exists."
                        };
                    }

                    entity = new GCTL.Data.Models.SepDocumentation
                    {
                        Ldate = now,
                        Luser = loginUser ?? string.Empty,
                        CompanyCode = company ?? string.Empty
                    };
                }
                // =========================================================
                // UPDATE
                // =========================================================
                else
                {
                    decimal targetTc = model.Tc.GetValueOrDefault();
                    entity = await _sepDocumentationRepository.All().AsNoTracking().FirstOrDefaultAsync(x => x.Tc == targetTc);

                    if (entity == null)
                    {
                        await _sepDocumentationRepository.RollbackTransactionAsync();

                        return new CommonReturnViewModel
                        {
                            Success = false,
                            Message = "Documentation record not found."
                        };
                    }

                    var duplicateExists = await _sepDocumentationRepository.All().AnyAsync(x => x.Tc != targetTc && ((!string.IsNullOrWhiteSpace(model.InvoiceNo) && x.InvoiceNo == model.InvoiceNo) || (!string.IsNullOrWhiteSpace(model.ExpNo) && x.ExpNo == model.ExpNo)));

                    if (duplicateExists)
                    {
                        await _sepDocumentationRepository.RollbackTransactionAsync();

                        return new CommonReturnViewModel
                        {
                            Success = false,
                            Message = "Exp. No or Invoice No already exists."
                        };
                    }
                }
                entity.JobNo = model.JobNo ?? string.Empty;
                entity.PrifixId = model.PrifixId ?? string.Empty;
                entity.BranchCode = model.BranchCode ?? string.Empty;
                entity.Date = model.Date;
                entity.IsCustomJobNo = model.IsCustomJobNo;
                entity.ExpenseTypeId = model.ShipmentModeId ?? string.Empty;
                entity.CustomerId = model.CustomerId ?? string.Empty;
                entity.CustomerAddress = model.CustomerAddress ?? string.Empty;
                entity.DeliveryLocationCode = model.DeliveryLocationCode ?? string.Empty;
                entity.PortId = model.PortId ?? string.Empty;
                entity.PortNameId = model.PortNameId ?? string.Empty;
                entity.DocReceivedDate = model.DocReceivedDate;
                entity.ExpNo = model.ExpNo ?? string.Empty;
                entity.ExpDate = model.ExpDate;
                entity.Lcno = model.LCNo ?? string.Empty;
                entity.Lcdate = model.LCDate;
                entity.Lcvalue = model.LCValue ?? 0m;
                entity.CurrencyId = model.CurrencyId ?? string.Empty;
                entity.Bdtrate = model.BDTRate ?? 0m;
                entity.Ipno = model.IPNo ?? string.Empty;
                entity.Ipdate = model.IPDate;
                entity.ImporterId = model.ImporterID ?? string.Empty;
                entity.ExporterId = model.ExporterID ?? string.Empty;
                entity.InvoiceNo = model.InvoiceNo ?? string.Empty;
                entity.InvoiceDate = model.InvoiceDate;
                entity.InvoiceValue = model.InvoiceValue ?? 0m;
                entity.InvoiceCurrencyId = model.InvoiceCurrencyID ?? string.Empty;
                entity.AssessableRate = model.AssessableRate ?? 0m;
                entity.AssessableValue = model.AssessableValue ?? 0m;
                entity.ContainerNo = model.ContainerNo ?? string.Empty;
                entity.ContainerSize = model.ContainerSize ?? string.Empty;
                entity.MaterialDescription = model.MaterialDescription ?? string.Empty;
                entity.Quntity1 = model.Quntity1 ?? 0m;
                entity.Unit1 = model.Unit1 ?? string.Empty;
                entity.Quntity2 = model.Quntity2 ?? 0m;
                entity.Unit2 = model.Unit2 ?? string.Empty;
                entity.FwdrShippingAgent = model.FWDR_ShippingAgent ?? string.Empty;
                entity.NameOfFreightForwarder = model.NameOfFreightForwarder ?? string.Empty;
                entity.VesselRottNo = model.VesselRottNo ?? string.Empty;
                entity.PlaceOfLoadingId = model.PlaceOfLoadingID ?? string.Empty;
                entity.ShedYardId = model.ShedYardID ?? string.Empty;
                entity.Hawb = model.HAWB ?? string.Empty;
                entity.Mawb = model.MAWB ?? string.Empty;
                entity.AssessmentNo = model.AssessmentNo ?? string.Empty;
                entity.Rno = model.RNo ?? string.Empty;
                entity.ClientStationwiseSlno = model.ClientStationwiseSLNo ?? string.Empty;
                entity.FreightCharge = model.FreightCharge ?? string.Empty;
                entity.Lcano = model.LCANo ?? string.Empty;
                entity.VesselName = model.VesselName ?? string.Empty;
                entity.Remarks = model.Remarks ?? string.Empty;
                entity.Etddate = model.ETDDate;
                entity.Etactgport = model.ETACTGPORT;
                entity.Beno = model.BENo ?? string.Empty;
                entity.Bedate = model.BEDate;
                entity.Ata = model.ActualDeliveryDate;
                var transportType = (model.TransportModeTypeId ?? await GetTransportModeTypeAsync(model.ShipmentModeId) ?? string.Empty).Trim().ToUpperInvariant();
                var effectiveEta = model.ETACTGPORT ?? model.EstimatedDeliveryDate ?? model.ETDDate ?? entity.Eta;
                if (transportType == "002" || transportType.Contains("SEA"))
                {
                    entity.Shiparriveddate = model.ShipArrivedDate;
                    entity.UnStuffingLocationDate = model.UnstuffDischargeDate;
                    entity.Eta = effectiveEta;
                }
                else if (transportType == "001" ||
                         transportType.Contains("AIR"))
                {
                    entity.Atb = model.FlightArrivalDate;
                    entity.Eta = effectiveEta;
                }
                else
                {
                    entity.Shiparriveddate = model.ShipArrivedDate;
                    entity.UnStuffingLocationDate = model.UnstuffDischargeDate;
                    entity.Eta = effectiveEta;
                    entity.Atb = model.FlightArrivalDate;
                }

                entity.FinalIgmRecDate = model.FinalIgmRecDate;
                entity.DocsBankSignDate = model.DocsBankSignDate;
                entity.ArrivalNoticeDate = model.ArrivalNoticeDate;
                entity.DateOfClearence = model.DateOfClearence ?? model.ActualDeliveryDate;
                entity.Dischargedate = model.UnstuffDischargeDate ?? model.UnStuffingLocationDate;
                if (model.UnStuffingLocationDate.HasValue) entity.UnStuffingLocationDate = model.UnStuffingLocationDate;
                if (model.Etb.HasValue) entity.Etb = model.Etb;
                if (model.Atb.HasValue) entity.Atb = model.Atb;
                entity.IsTransportExpenses = model.IsTransportExpenses ?? "No";
                entity.ExpenseTypeIdTransport = model.ExpenseTypeIdTransport ?? string.Empty;
                entity.ShipmentModelId = model.ShipmentModelId ?? model.ShipmentModel ?? string.Empty;
                entity.ContainerLoadingTypeId = model.ContainerLoadingTypeId ?? model.ShipmentType ?? string.Empty;
                entity.DocumentHandoverDate = model.DocumentHandoverDate;
                entity.CargoHandoverDate = model.CargoHandoverDate;
                entity.Bldate = model.BLDate;
                entity.UndertakingNo = model.UndertakingNo ?? string.Empty;
                entity.BillNo = model.BLNo ?? string.Empty;
                entity.Pono = model.PONo ?? string.Empty;
                entity.ShipmentStatus = model.ShipmentStatus ?? string.Empty;
                entity.Lip = model.Lip ?? string.Empty;
                entity.Lmac = model.Lmac ?? string.Empty;
                entity.EmployeeId = model.UserInfoEmployeeId ?? string.Empty;
                entity.SupplierId = model.SupplierId ?? string.Empty;
                entity.VehicleId = model.VehicleId ?? string.Empty;
                entity.Vehicle = model.Vehicle ?? string.Empty;
                entity.Vendor = model.Vendor ?? string.Empty;
                entity.DocumentationId = model.DocumentationId ?? string.Empty;
                entity.ConsoleNo = model.ConsoleNo ?? string.Empty;
                entity.DocumentTypeId = model.DocumentTypeId ?? string.Empty;
                entity.CustomerIdImporter = model.CustomerID_Importer ?? string.Empty;
                entity.DepotId = model.DepotID ?? string.Empty;
                entity.BookingConfirmationReference = model.BookingConfirmationReference ?? string.Empty;
                entity.PackingUnitType = model.PackingUnitType ?? string.Empty;
                entity.TransportCost = model.TransportCost ?? 0m;
                entity.IsEdit = model.IsEdit ?? false;
                entity.MinimumAgencyCom = model.MinimumAgencyCom ?? 0m;
                entity.CommOnInvoiceValue = model.CommOnInvoiceValue ?? 0m;
                entity.PackingQuantity = model.PackingQuantity ?? 0m;
                entity.Luser = loginUser ?? string.Empty;

                // Freight Forwarding Fields
                entity.FfshipperCode = model.FfshipperCode ?? model.FfShipper ?? string.Empty;
                entity.FfconsigneeCodeImporter = model.FfconsigneeCodeImporter ?? model.FfConsignee ?? string.Empty;
                entity.FfconsigneeCodeExporter = model.FfconsigneeCodeExporter ?? string.Empty;
                entity.FfnotifyPartyCode = model.FfnotifyPartyCode ?? model.FfNotifyParty ?? string.Empty;
                entity.FffrieightTermsCode = model.FffrieightTermsCode ?? model.FfFreightTerms ?? string.Empty;
                entity.Ffpolcode = model.Ffpolcode ?? model.FfPol ?? string.Empty;
                entity.Ffpodcode = model.Ffpodcode ?? model.FfPod ?? string.Empty;
                entity.FfpodeliverCode = model.FfpodeliverCode ?? model.FfPodeliver ?? string.Empty;
                entity.FfgrossWeight = model.FfgrossWeight ?? model.FfGrossWeight ?? string.Empty;
                entity.FfgrossWeightUnit = model.FfgrossWeightUnit ?? model.FfGrossWeightUnit ?? string.Empty;
                entity.Ffcbm = model.Ffcbm ?? model.FfCbm ?? string.Empty;
                entity.Ffmawb = model.Ffmawb ?? model.FfMawb ?? string.Empty;
                entity.Ffhawb = model.Ffhawb ?? model.FfHawb ?? string.Empty;
                entity.Ffhawbdate = model.Ffhawbdate ?? model.FfHawbDate;
                entity.FfdepartureDate = model.FfdepartureDate ?? model.FfDepartureDate;
                entity.FfarrivalDate = model.FfarrivalDate ?? model.FfArrivalDate;
                entity.Ffcommodity = model.Ffcommodity ?? model.FfCommodity ?? string.Empty;
                entity.FfcarrierName = model.FfcarrierName ?? model.FfCarrierName ?? string.Empty;
                entity.Ffetd = model.Ffetd ?? model.FfEtd ?? string.Empty;

                if (isNew)
                {
                    entity.Ldate = now;
                }
                entity.CompanyCode = company ?? string.Empty;

                if (!isNew)
                {
                    entity.ModifyDate = now;
                }
                if (isNew)
                {
                    await _sepDocumentationRepository.AddAsync(entity);
                }
                else
                {
                    await _sepDocumentationRepository.UpdateAsync(entity);
                }

                await _sepDocumentationRepository.CommitTransactionAsync();

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = isNew
                        ? "Data added successfully"
                        : "Record updated successfully",
                    Data = entity.JobNo
                };
            }
            catch (Exception ex)
            {
                await _sepDocumentationRepository.RollbackTransactionAsync();

                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = "Failed to save data: " + ex.Message
                };
            }
        }

        public async Task<CommonReturnViewModel> DeleteDocumentationAsync(List<decimal> ids, DeleteHistoryViewModel? model = null)
        {
            if (ids == null || ids.Count == 0)
                return new CommonReturnViewModel { Success = false, Message = "No records selected" };

            try
            {
                var records = await _sepDocumentationRepository.All()
                    .Where(x => ids.Contains(x.Tc))
                    .ToListAsync();

                if (records.Count == 0)
                {
                    return new CommonReturnViewModel { Success = false, Message = "No records found to delete" };
                }

                var jobNos = records.Select(x => x.JobNo).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();

                // 1. Dependency Check
                if (jobNos.Count > 0)
                {
                    var ignoreTables = new List<string> { "Sep_DocumentInfo" };
                    var alternateColumn = new List<string> { "JobNo" };

                    var dependencyCheck = await _deleteHistoryService.CheckDependenciesAsync(
                        "Sep_Documentation",
                        "JobNo",
                        jobNos,
                        alternateColumn,
                        ignoreTables
                    );

                    if (!dependencyCheck.CanDelete)
                    {
                        return new CommonReturnViewModel
                        {
                            Success = false,
                            Message = dependencyCheck.Message ?? "Cannot delete job(s) because they are referenced in other records."
                        };
                    }
                }

                await _sepDocumentationRepository.BeginTransactionAsync();

                // 2. Log and delete related child documents (Sep_DocumentInfo)
                if (jobNos.Count > 0)
                {
                    var childDocs = await _documentInfoRepository.All()
                        .Where(d => jobNos.Contains(d.JobNo))
                        .ToListAsync();

                    if (childDocs.Count > 0)
                    {
                        if (model != null)
                        {
                            var childModel = new DeleteHistoryViewModel
                            {
                                Luser = model.Luser,
                                Lip = model.Lip,
                                Lmac = model.Lmac,
                                Ldate = model.Ldate,
                                ModifyDate = model.ModifyDate,
                                UserInfoEmployeeId = model.UserInfoEmployeeId,
                                UserCompany = model.UserCompany,
                                tableName = "Sep_DocumentInfo"
                            };
                            await _deleteHistoryService.LogDeletedRecordsAsync(childDocs, childModel);
                        }

                        foreach (var doc in childDocs)
                        {
                            await _documentInfoRepository.DeleteAsync(doc);
                        }
                    }
                }

                // 3. Log master records to DeleteHistory
                if (model != null)
                {
                    model.tableName = "Sep_Documentation";
                    await _deleteHistoryService.LogDeletedRecordsAsync(records, model);
                }

                // 4. Delete master records
                foreach (var r in records)
                    await _sepDocumentationRepository.DeleteAsync(r);

                await _sepDocumentationRepository.CommitTransactionAsync();

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = $"{records.Count} record(s) deleted successfully"
                };
            }
            catch (Exception ex)
            {
                await _sepDocumentationRepository.RollbackTransactionAsync();
                return new CommonReturnViewModel { Success = false, Message = "Error occurred while deleting: " + ex.Message };
            }
        }

        #endregion

        #region Transport mode

        public async Task<string> GetTransportModeTypeAsync(string? shipmentModeId)
        {
            if (string.IsNullOrWhiteSpace(shipmentModeId)) return "";

            var mode = await _shipmentModeRepository.All()
                .AsNoTracking().Where(s => s.ExpenseTypeId == shipmentModeId)
                .FirstOrDefaultAsync();

            return mode?.TransportModeTypeId?.Trim() ?? "";
        }

        #endregion

        #region Dropdowns

        public List<SelectListItem> GetCustomers()
        {
            return _customerRepository.All()
                .Select(c => new SelectListItem { Text = c.CustomerName, Value = c.CustomerId })
                .ToList();
        }

        public List<SelectListItem> GetAddresses()
        {
            return _deliveryLocationRepository.All()
                .Select(a => new SelectListItem { Text = a.LocationAddress, Value = a.DeliveryLocationCode })
                .ToList();
        }

        #endregion
        public async Task<string> GenerateJobNoWithoutIdAsync()
        {
            return "";
        }
        private static readonly Dictionary<string, string> BranchPrefixMap = new(StringComparer.OrdinalIgnoreCase)
        {
            { "01", "HO" },
            { "HO", "HO" },
            { "Head Office", "HO" },
            { "Head Office – Dhaka", "HO" },
            { "Head Office - Dhaka", "HO" },

            { "02", "CTG" },
            { "CTG", "CTG" },
            { "Chittagong Office", "CTG" },
            { "Chattogram Branch", "CTG" },
            { "Chittagong Branch", "CTG" },
            { "Chattogram Office", "CTG" },

            { "03", "DSO" },
            { "DSO", "DSO" },
            { "Dhaka Service Office", "DSO" },
            { "Dhaka  Service Office", "DSO" },

            { "04", "DEPZ" },
            { "DEPZ", "DEPZ" },
            { "Dhaka EPZ Office", "DEPZ" },
            { "DEPZ Office", "DEPZ" },

            { "05", "AEPZ" },
            { "AEPZ", "AEPZ" },
            { "Adamjee EPZ Office", "AEPZ" },
            { "Adamjee EPZ", "AEPZ" },

            { "06", "CEPZ" },
            { "CEPZ", "CEPZ" },
            { "Cumilla EPZ Office", "CEPZ" },
            { "Comilla EPZ Office", "CEPZ" },

            { "07", "BPL" },
            { "BPL", "BPL" },
            { "Benapole Office", "BPL" },
            { "Benapole Branch", "BPL" },

            { "08", "KMO" },
            { "KMO", "KMO" },
            { "Khulna Office", "KMO" },
            { "Mongla Branch", "KMO" }
        };

        private static readonly Dictionary<string, string> ExpenseTypeShortFallback = new(StringComparer.OrdinalIgnoreCase)
        {
            { "0035", "FF-AI" },
            { "Freight Forwarding Service-Air Import", "FF-AI" },
            { "FF-AI", "FF-AI" },

            { "0036", "FF-AE" },
            { "Freight Forwarding Service-Air Export", "FF-AE" },
            { "FF-AE", "FF-AE" },

            { "0037", "FF-OI" },
            { "Freight Forwarding Service-Ocean Import", "FF-OI" },
            { "FF-OI", "FF-OI" },

            { "0038", "FF-OE" },
            { "Freight Forwarding Service-Ocean Export", "FF-OE" },
            { "FF-OE", "FF-OE" },

            { "0039", "CnF-ICDI" },
            { "C&F Service-ICD Import", "CnF-ICDI" },
            { "CnF-ICDI", "CnF-ICDI" },

            { "0040", "CnF-ICDE" },
            { "C&F Service-ICD Export", "CnF-ICDE" },
            { "CnF-ICDE", "CnF-ICDE" },

            { "0041", "TRS-LBD" },
            { "Transport Service-Local BD", "TRS-LBD" },
            { "TRS-LBD", "TRS-LBD" },

            { "0042", "FF-SAI" },
            { "Freight Forwarding Service-Sea-Air-Import", "FF-SAI" },
            { "FF-SAI", "FF-SAI" },

            { "0043", "FF-SAE" },
            { "Freight Forwarding Service-Sea-Air-Export", "FF-SAE" },
            { "FF-SAE", "FF-SAE" },

            { "0044", "CnF-ELIB" },
            { "C&F Service-EPZs-Local Inter Bond & R&M", "CnF-ELIB" },
            { "CnF-ELIB", "CnF-ELIB" },

            { "0045", "CnF-OI" },
            { "C&F Service-Ocean Import", "CnF-OI" },
            { "CnF-OI", "CnF-OI" },

            { "0046", "CnF-AI" },
            { "C&F Service-Air Import", "CnF-AI" },
            { "CnF-AI", "CnF-AI" },

            { "0047", "CnF-CI" },
            { "C&F Service-Courier Import", "CnF-CI" },
            { "CnF-CI", "CnF-CI" },

            { "0048", "CnF-CE" },
            { "C&F Service-Courier Export", "CnF-CE" },
            { "CnF-CE", "CnF-CE" },

            { "0049", "CnF-OE" },
            { "C&F Service-Ocean Export", "CnF-OE" },
            { "CnF-OE", "CnF-OE" },

            { "0050", "CnF-AE" },
            { "C&F Service-Air Export", "CnF-AE" },
            { "CnF-AE", "CnF-AE" },

            { "0051", "CnF-LPI" },
            { "C&F Service-Land Port-Import", "CnF-LPI" },
            { "CnF-LPI", "CnF-LPI" },

            { "0052", "CnF-LPE" },
            { "C&F Service-Land Port-Export", "CnF-LPE" },
            { "CnF-LPE", "CnF-LPE" },

            { "0053", "CnF-EILM" },
            { "C&F Service-EPZs-Import from Local Market", "CnF-EILM" },
            { "CnF-EILM", "CnF-EILM" },

            { "0054", "CnF-EELM" },
            { "C&F Service-EPZs-Export to Local Market", "CnF-EELM" },
            { "CnF-EELM", "CnF-EELM" },

            { "0056", "TRS-OI" },
            { "Transport Service-Ocean Import", "TRS-OI" },
            { "TRS-OI", "TRS-OI" },

            { "0057", "TRS-AI" },
            { "Transport Service-Air Import", "TRS-AI" },
            { "TRS-AI", "TRS-AI" },

            { "0058", "TRS-CI" },
            { "Transport Service-Courier Import", "TRS-CI" },
            { "TRS-CI", "TRS-CI" },

            { "0059", "TRS-ICDI" },
            { "Transport Service-ICD Import", "TRS-ICDI" },
            { "TRS-ICDI", "TRS-ICDI" },

            { "0060", "TRS-LPI" },
            { "Transport Service-Land Port-Import", "TRS-LPI" },
            { "TRS-LPI", "TRS-LPI" },

            { "0061", "TRS-OE" },
            { "Transport Service-Ocean Export", "TRS-OE" },
            { "TRS-OE", "TRS-OE" },

            { "0062", "TRS-AE" },
            { "Transport Service-Air Export", "TRS-AE" },
            { "TRS-AE", "TRS-AE" },

            { "0063", "TRS-CE" },
            { "Transport Service-Courier Export", "TRS-CE" },
            { "TRS-CE", "TRS-CE" },

            { "0064", "TRS-ICDE" },
            { "Transport Service-ICD Export", "TRS-ICDE" },
            { "TRS-ICDE", "TRS-ICDE" },

            { "0065", "TRS-LPE" },
            { "Transport Service-Land Port-Export", "TRS-LPE" },
            { "TRS-LPE", "TRS-LPE" },

            { "0066", "TRS-EILM" },
            { "Transport Service-EPZs-Import from Local Market", "TRS-EILM" },
            { "TRS-EILM", "TRS-EILM" },

            { "0067", "TRS-EELM" },
            { "Transport Service-EPZs-Export to Local Market", "TRS-EELM" },
            { "TRS-EELM", "TRS-EELM" },

            { "0068", "TRS-ELBM" },
            { "Transport Service-EPZs-Local Inter Bond & R&M", "TRS-ELBM" },
            { "TRS-ELBM", "TRS-ELBM" }
        };

        public async Task<string> GenerateJobNoAsync(string? shipmentModeId, string? branchId, string? jobDate, string? customerId = null)
        {
            try
            {
                // 1. Resolve Branch Prefix (e.g. 05 -> AEPZ, 02 -> CTG, 01 -> HO)
                string branchPrefix = "HO";
                if (!string.IsNullOrWhiteSpace(branchId))
                {
                    var bTrim = branchId.Trim();
                    if (BranchPrefixMap.TryGetValue(bTrim, out var bp))
                    {
                        branchPrefix = bp;
                    }
                    else if (_branchRepository != null)
                    {
                        var bEntity = await _branchRepository.All().AsNoTracking()
                            .FirstOrDefaultAsync(b => b.BranchCode == bTrim || b.BranchName == bTrim || (b.BranchName != null && b.BranchName.Contains(bTrim)));
                        if (bEntity != null)
                        {
                            if (!string.IsNullOrEmpty(bEntity.BranchCode) && BranchPrefixMap.TryGetValue(bEntity.BranchCode.Trim(), out var bp2))
                                branchPrefix = bp2;
                            else if (!string.IsNullOrEmpty(bEntity.BranchName) && BranchPrefixMap.TryGetValue(bEntity.BranchName.Trim(), out var bp3))
                                branchPrefix = bp3;
                        }
                    }
                }

                // 2. Resolve Service Type / ExpenseType ShortName (e.g. 0039 -> CnF-ICDI, 0049 -> CnF-OE)
                string expenseTypeShort = "";
                if (!string.IsNullOrWhiteSpace(shipmentModeId))
                {
                    var mTrim = shipmentModeId.Trim();
                    var mode = await _shipmentModeRepository.All().AsNoTracking()
                        .FirstOrDefaultAsync(x => x.ExpenseTypeId == mTrim || x.ExpenseType == mTrim || x.ShortName == mTrim);
                    if (mode != null && !string.IsNullOrWhiteSpace(mode.ShortName))
                    {
                        expenseTypeShort = mode.ShortName.Trim();
                    }
                    else if (ExpenseTypeShortFallback.TryGetValue(mTrim, out var expShort))
                    {
                        expenseTypeShort = expShort;
                    }
                }

                if (string.IsNullOrEmpty(expenseTypeShort))
                {
                    return "";
                }

                // 3. Resolve Date (Month & Year)
                DateTime dt = DateTime.Now;
                if (!string.IsNullOrWhiteSpace(jobDate))
                {
                    var s = jobDate.Trim();
                    if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy", "yyyy/MM/dd", "dd-MMM-yyyy", "d-MMM-yyyy" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedDt))
                    {
                        dt = parsedDt;
                    }
                    else if (DateTime.TryParse(s, System.Globalization.CultureInfo.CurrentCulture, System.Globalization.DateTimeStyles.None, out var parsedDt2))
                    {
                        dt = parsedDt2;
                    }
                    else if (DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsedDt3))
                    {
                        dt = parsedDt3;
                    }
                }

                string month = dt.ToString("MM");
                string year = dt.ToString("yyyy");

                // 4. Query max sequence for this Branch + ExpenseType + Year in Sep_Documentation
                var pattern = $"{branchPrefix}/{expenseTypeShort}/";
                var yearSegment = $"/{year}/";

                var existingJobs = await _sepDocumentationRepository.All().AsNoTracking()
                    .Where(x => x.JobNo != null && x.JobNo.StartsWith(pattern) && x.JobNo.Contains(yearSegment))
                    .Select(x => x.JobNo!)
                    .ToListAsync();

                int maxSeq = 0;
                foreach (var jNo in existingJobs)
                {
                    var parts = jNo.Split('/');
                    if (parts.Length >= 5 && int.TryParse(parts[4], out int seq))
                    {
                        if (seq > maxSeq) maxSeq = seq;
                    }
                }

                int nextSeq = maxSeq + 1;
                return $"{branchPrefix}/{expenseTypeShort}/{month}/{year}/{nextSeq:D6}";
            }
            catch (Exception)
            {
                throw;
            }
        }

        public Task<string> GenerateJobNoAsync(string? shipmentModeId, string? customerId)
        {
            return GenerateJobNoAsync(shipmentModeId, null, null, customerId);
        }
        public async Task<CommonReturnViewModel> GetCustomerInfoAsync(string customerId)
        {
            try
            {
                customerId = (customerId ?? "").Trim();
                var data = await _customerRepository.All().AsNoTracking()
                    .Where(x => x.CustomerId == customerId)
                    .Select(x => new CustomerInfoDto
                    {
                        CustomerId = x.CustomerId,
                        CustomerName = x.CustomerName ?? "",
                        ShortName = x.ShortName ?? "",
                        CustomerAddress = x.CustomerAddress ?? "",
                        ContactPerson = x.ContactPerson ?? "",
                        Phone = x.Phone ?? "",
                        Email = x.Email ?? ""
                    })
                    .FirstOrDefaultAsync();
                var delivaryAddress = await _deliveryLocationRepository.All().AsNoTracking()
                    .Where(x => x.CustomerId == customerId)
                    .Select(x => new DelivaryAddressDto
                    {
                        DelivaryId = x.DeliveryLocationCode,
                        DelivaryAddress = x.LocationAddress
                    })
                    .ToListAsync();
                if (data == null)
                {
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = $"No customer found with CustomerId: {customerId}"
                    };
                }

                if (string.IsNullOrWhiteSpace(data.CustomerAddress) && delivaryAddress.Count > 0)
                {
                    data.CustomerAddress = delivaryAddress.FirstOrDefault(d => !string.IsNullOrWhiteSpace(d.DelivaryAddress))?.DelivaryAddress ?? "";
                }

                data.DelivaryAddress = delivaryAddress;
                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = "Customer info fetched successfully",
                    Data = data
                };
            }
            catch (Exception ex)
            {
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = "Error fetching customer info: " + ex.Message
                };
            }
        }

        #region Document Upload Info

        public async Task<SepJobUploadDetailsDto> GetJobDetailsForUploadAsync(string jobNo)
        {
            if (string.IsNullOrWhiteSpace(jobNo))
                return new SepJobUploadDetailsDto { Success = false, Message = "Job No is required." };

            try
            {
                var job = await _sepDocumentationRepository.All()
                    .Where(d => d.JobNo == jobNo)
                    .OrderByDescending(d => d.Tc)
                    .FirstOrDefaultAsync();

                if (job == null)
                    return new SepJobUploadDetailsDto { Success = false, Message = "Job not found." };

                string customerName = "";
                if (!string.IsNullOrEmpty(job.CustomerId))
                {
                    var customer = await _customerRepository.All()
                        .Where(c => c.CustomerId == job.CustomerId)
                        .Select(c => c.CustomerName)
                        .FirstOrDefaultAsync();
                    customerName = customer ?? "";
                }

                string shipmentMode = "";
                if (!string.IsNullOrEmpty(job.ExpenseTypeId))
                {
                    var mode = await _shipmentModeRepository.All()
                        .Where(s => s.ExpenseTypeId == job.ExpenseTypeId)
                        .Select(s => s.ExpenseType)
                        .FirstOrDefaultAsync();
                    shipmentMode = mode ?? "";
                }

                return new SepJobUploadDetailsDto
                {
                    Success = true,
                    JobNo = job.JobNo ?? "",
                    Date = job.Date.HasValue ? job.Date.Value.ToString("dd/MM/yyyy") : "",
                    CustomerName = customerName,
                    CustomerAddress = job.CustomerAddress ?? "",
                    ShipmentMode = shipmentMode,
                    BeNo = job.Beno ?? "",
                    Message = "Success"
                };
            }
            catch (Exception ex)
            {
                return new SepJobUploadDetailsDto { Success = false, Message = ex.Message };
            }
        }

        public async Task<List<SepJobDocumentItemDto>> GetJobDocumentsAsync(string jobNo)
        {
            if (string.IsNullOrWhiteSpace(jobNo))
                return new List<SepJobDocumentItemDto>();

            try
            {
                return await _documentInfoRepository.All()
                    .Where(d => d.JobNo == jobNo)
                    .OrderBy(d => d.DocCode)
                    .Select(d => new SepJobDocumentItemDto
                    {
                        AutoId = d.AutoId,
                        DocCode = d.DocCode ?? "",
                        JobNo = d.JobNo ?? "",
                        DocumentName = d.DocumentName ?? "",
                        DocumentDiscription = d.DocumentDiscription ?? "",
                        DocumentType = d.DocumentType ?? "",
                        FilePath = !string.IsNullOrEmpty(d.DocumentType) ? "/DocumentInfo/" + d.DocumentType.TrimStart('/') : "",
                        LDate = d.Ldate.HasValue ? d.Ldate.Value.ToString("dd/MM/yyyy hh:mm tt") : "",
                        ModifyDate = d.ModifyDate.HasValue ? d.ModifyDate.Value.ToString("dd/MM/yyyy hh:mm tt") : ""
                    })
                    .ToListAsync();
            }
            catch
            {
                return new List<SepJobDocumentItemDto>();
            }
        }

        public async Task<CommonReturnViewModel> UploadOrUpdateDocumentAsync(SepDocumentUploadRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.JobNo))
                    return new CommonReturnViewModel { Success = false, Message = "Job No is required." };

                if (string.IsNullOrWhiteSpace(request.DocumentName))
                    return new CommonReturnViewModel { Success = false, Message = "Document Name is required." };

                var folderPath = Path.Combine(request.WebRootPath, "DocumentInfo");
                if (!Directory.Exists(folderPath))
                    Directory.CreateDirectory(folderPath);

                // EDIT / UPDATE EXISTING DOCUMENT
                if (!string.IsNullOrWhiteSpace(request.DocCode))
                {
                    var entity = await _documentInfoRepository.All()
                        .FirstOrDefaultAsync(d => d.DocCode == request.DocCode);

                    if (entity == null)
                        return new CommonReturnViewModel { Success = false, Message = "Document not found." };

                    entity.DocumentName = request.DocumentName.Trim();
                    entity.DocumentDiscription = request.Description?.Trim() ?? "";

                    if (request.UploadFile != null && request.UploadFile.Length > 0)
                    {
                        if (request.UploadFile.Length > 15 * 1024 * 1024)
                            return new CommonReturnViewModel { Success = false, Message = "File size exceeds the 15 MB limit." };

                        if (!string.IsNullOrEmpty(entity.DocumentType))
                        {
                            var oldFilePath = Path.Combine(folderPath, entity.DocumentType);
                            if (File.Exists(oldFilePath))
                            {
                                try { File.Delete(oldFilePath); } catch { }
                            }

                            var legacyWwwrootPath = Path.Combine(request.WebRootPath, "wwwroot", entity.DocumentType);
                            if (File.Exists(legacyWwwrootPath))
                            {
                                try { File.Delete(legacyWwwrootPath); } catch { }
                            }
                        }

                        var ext = Path.GetExtension(request.UploadFile.FileName);
                        var fileName = $"{request.DocCode}{ext}";
                        var fullPath = Path.Combine(folderPath, fileName);
                        using (var stream = new FileStream(fullPath, FileMode.Create))
                        {
                            await request.UploadFile.CopyToAsync(stream);
                        }
                        entity.DocumentType = fileName;
                    }

                    entity.ModifyDate = DateTime.Now;
                    entity.Luser = !string.IsNullOrEmpty(request.UserId) ? request.UserId : entity.Luser;
                    entity.Lip = !string.IsNullOrEmpty(request.IpAddress) ? request.IpAddress : entity.Lip;

                    await _documentInfoRepository.UpdateAsync(entity);
                    return new CommonReturnViewModel { Success = true, Message = "Document updated successfully." };
                }

                // CREATE NEW DOCUMENT
                if (request.UploadFile == null || request.UploadFile.Length == 0)
                    return new CommonReturnViewModel { Success = false, Message = "Please select a file to upload." };

                if (request.UploadFile.Length > 15 * 1024 * 1024)
                    return new CommonReturnViewModel { Success = false, Message = "File size exceeds the 15 MB limit." };

                var allDocCodes = await _documentInfoRepository.All()
                    .Select(d => d.DocCode)
                    .ToListAsync();

                int maxNum = 0;
                foreach (var code in allDocCodes)
                {
                    if (int.TryParse(code, out int n) && n > maxNum)
                        maxNum = n;
                }
                string newDocCode = (maxNum + 1).ToString("D8");

                var newExt = Path.GetExtension(request.UploadFile.FileName);
                var newFileName = $"{newDocCode}{newExt}";
                var newFullPath = Path.Combine(folderPath, newFileName);
                using (var stream = new FileStream(newFullPath, FileMode.Create))
                {
                    await request.UploadFile.CopyToAsync(stream);
                }

                var newEntity = new SepDocumentInfo
                {
                    DocCode = newDocCode,
                    JobNo = request.JobNo,
                    DocumentName = request.DocumentName.Trim(),
                    DocumentDiscription = request.Description?.Trim() ?? "",
                    DocumentType = newFileName,
                    Doucment = null,
                    CompanyCode = request.CompanyCode ?? "001",
                    Luser = request.UserId ?? "Admin",
                    Ldate = DateTime.Now,
                    Lip = request.IpAddress ?? "",
                    Lmac = "",
                    UserInfoEmployeeId = request.UserId ?? ""
                };

                await _documentInfoRepository.AddAsync(newEntity);
                return new CommonReturnViewModel { Success = true, Message = "Document uploaded successfully." };
            }
            catch (Exception ex)
            {
                return new CommonReturnViewModel { Success = false, Message = "Error occurred: " + ex.Message };
            }
        }

        public async Task<CommonReturnViewModel> DeleteDocumentsAsync(SepDocDeleteDocRequest request)
        {
            try
            {
                if (request?.DocCodes == null || request.DocCodes.Count == 0)
                    return new CommonReturnViewModel { Success = false, Message = "No documents selected for deletion." };

                var folderPath = Path.Combine(request.WebRootPath, "DocumentInfo");

                var entities = await _documentInfoRepository.All()
                    .Where(d => request.DocCodes.Contains(d.DocCode))
                    .ToListAsync();

                foreach (var entity in entities)
                {
                    if (!string.IsNullOrEmpty(entity.DocumentType))
                    {
                        var filePath = Path.Combine(folderPath, entity.DocumentType);
                        if (File.Exists(filePath))
                        {
                            try { File.Delete(filePath); } catch { }
                        }

                        var legacyWwwrootPath = Path.Combine(request.WebRootPath, "wwwroot", entity.DocumentType);
                        if (File.Exists(legacyWwwrootPath))
                        {
                            try { File.Delete(legacyWwwrootPath); } catch { }
                        }
                    }
                    await _documentInfoRepository.DeleteAsync(entity);
                }

                return new CommonReturnViewModel { Success = true, Message = "Document(s) deleted successfully." };
            }
            catch (Exception ex)
            {
                return new CommonReturnViewModel { Success = false, Message = "Error deleting documents: " + ex.Message };
            }
        }

        #endregion
    }

    public class SelectListItem
    {
        public string Text { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }
}