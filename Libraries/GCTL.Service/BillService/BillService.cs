using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Accounts;
using GCTL.Core.ViewModels.ClearAndF.BillEntry;
using GCTL.Core.ViewModels.ClearAndF.Update;
using GCTL.Core.ViewModels.Finance.VoucherEntryVM;
using GCTL.Service.Finance.VoucherEntry;
using GCTL.Data.Models;
using GCTL.Service.Pagination;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using System.Globalization;

namespace GCTL.Service.BillService
{
    public class BillService : IBillService
    {
        private readonly IRepository<GCTL.Data.Models.SepDocumentation> _sepDocumentationRepository;
        private readonly IRepository<CfBillEntry> _billEntryRepository;
        private readonly IRepository<CfDefExpenseType> _shipmentModeRepository;
        private readonly IRepository<SalesCustomer> _customerRepository;
        private readonly IRepository<CfOperationalFundRequisitionDetail> _ofrdRepository;
        private readonly IRepository<CfDefExpenseHead> _expHeadRepository;
        private readonly IRepository<GCTL.Data.Models.CoreServiceType> _stRepository;
        private readonly IRepository<CustomerWiseCostingDetailsEntry> _cwcdeRepository;
        private readonly IRepository<CustomerWiseCostingEntry> _cwcRepository;
        private readonly IRepository<CustomerHandilingCharge> _cRepository;
        private readonly IRepository<CfBillEntryDetail> _billDetailRepository;
        private readonly IRepository<CfBillEntryDetailsChchead> _billChcRepository;
        private readonly IRepository<AccGeneralLedger> _accGeneralLedgerRepository;
        private readonly IVoucherEntryService _voucherEntryService;
        private readonly IRepository<RmgProdDefUnitType>? _unitRepository;
        private readonly IRepository<SalesDefPortName>? _portNameRepository;
        private readonly IRepository<CaDefCurrency>? _currencyRepository;
        private readonly IRepository<AccVoucherEntry>? _voucherEntryRepo;
        private readonly IRepository<AccVoucherEntryDetail>? _voucherDetailRepo;
        private readonly IRepository<AccVoucherInvoicePaymentReceived>? _voucherPaymentRepo;
        private readonly IRepository<CoreBranch>? _branchRepository;

        public BillService(
            IRepository<GCTL.Data.Models.SepDocumentation> sepDocumentationRepository,
            IRepository<CfBillEntry> billEntryRepository,
            IRepository<CfDefExpenseType> shipmentModeRepository,
            IRepository<SalesCustomer> customerRepository,
            IRepository<CfOperationalFundRequisitionDetail> ofrdRepository,
            IRepository<CfDefExpenseHead> expHeadRepository,
            IRepository<GCTL.Data.Models.CoreServiceType> stRepository,
            IRepository<CustomerWiseCostingDetailsEntry> cwcdeRepository,
            IRepository<CustomerWiseCostingEntry> cwcRepository,
            IRepository<CustomerHandilingCharge> cRepository,
            IRepository<CfBillEntryDetail> billDetailRepository,
            IRepository<CfBillEntryDetailsChchead> billChcRepository,
            IRepository<AccGeneralLedger> accGeneralLedgerRepository,
            IVoucherEntryService voucherEntryService,
            IRepository<RmgProdDefUnitType>? unitRepository = null,
            IRepository<SalesDefPortName>? portNameRepository = null,
            IRepository<CaDefCurrency>? currencyRepository = null,
            IRepository<AccVoucherEntry>? voucherEntryRepo = null,
            IRepository<AccVoucherEntryDetail>? voucherDetailRepo = null,
            IRepository<AccVoucherInvoicePaymentReceived>? voucherPaymentRepo = null,
            IRepository<CoreBranch>? branchRepository = null)
        {
            _sepDocumentationRepository = sepDocumentationRepository;
            _billEntryRepository = billEntryRepository;
            _shipmentModeRepository = shipmentModeRepository;
            _customerRepository = customerRepository;
            _ofrdRepository = ofrdRepository;
            _expHeadRepository = expHeadRepository;
            _stRepository = stRepository;
            _cwcdeRepository = cwcdeRepository;
            _cwcRepository = cwcRepository;
            _cRepository = cRepository;
            _billDetailRepository = billDetailRepository;
            _billChcRepository = billChcRepository;
            _accGeneralLedgerRepository = accGeneralLedgerRepository;
            _voucherEntryService = voucherEntryService;
            _unitRepository = unitRepository;
            _portNameRepository = portNameRepository;
            _currencyRepository = currencyRepository;
            _voucherEntryRepo = voucherEntryRepo;
            _voucherDetailRepo = voucherDetailRepo;
            _voucherPaymentRepo = voucherPaymentRepo;
            _branchRepository = branchRepository;
        }

        public async Task<PaginationResponse<JobDto>> GetBillPagedAsync(PaginationRequest request, string? customerName, string? shipmentMode, string? dateFrom, string? dateTo)
        {
            try
            {
                var billedJobNos = _billEntryRepository.All()
                    .Where(s => !string.IsNullOrEmpty(s.JobNo))
                    .Select(s => s.JobNo);

                var baseQuery = from d in _sepDocumentationRepository.All().AsNoTracking()
                                where !billedJobNos.Contains(d.JobNo)
                                join c in _customerRepository.All().AsNoTracking()
                                    on d.CustomerId equals c.CustomerId into customers
                                from c in customers.DefaultIfEmpty()
                                join s in _shipmentModeRepository.All().AsNoTracking()
                                    on d.ExpenseTypeId equals s.ExpenseTypeId into modes
                                from s in modes.DefaultIfEmpty()
                                select new
                                {
                                    Tc = d.Tc,
                                    JobNo = d.JobNo ?? string.Empty,
                                    ShipmentMode = s != null ? s.ExpenseType : string.Empty,
                                    ExpenseTypeId = d.ExpenseTypeId,
                                    Date = d.Date,
                                    CustomerId = d.CustomerId,
                                    CustomerName = c != null ? c.CustomerName : string.Empty,
                                    CustomerAddress = c != null ? c.CustomerAddress : (d.CustomerAddress ?? string.Empty),
                                    DocReceivedDate = d.DocReceivedDate,
                                    Invoice = d.InvoiceNo ?? string.Empty,
                                    Beno = d.Beno ?? string.Empty
                                };

                // Apply custom dropdown / date filters
                if (!string.IsNullOrWhiteSpace(customerName))
                    baseQuery = baseQuery.Where(j => j.CustomerId == customerName);

                if (!string.IsNullOrWhiteSpace(shipmentMode))
                    baseQuery = baseQuery.Where(j => j.ExpenseTypeId == shipmentMode);

                var formats = new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "d-M-yyyy", "dd-MM-yyyy" };
                if (!string.IsNullOrWhiteSpace(dateFrom) && DateTime.TryParseExact(dateFrom.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fromDate))
                    baseQuery = baseQuery.Where(j => j.Date >= fromDate);

                if (!string.IsNullOrWhiteSpace(dateTo) && DateTime.TryParseExact(dateTo.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var toDate))
                {
                    var toDateEnd = toDate.Date.AddDays(1);
                    baseQuery = baseQuery.Where(j => j.Date < toDateEnd);
                }

                // Project into JobDto for PaginationService
                var query = baseQuery.Select(h => new JobDto
                {
                    Id = (int)h.Tc,
                    JobNo = h.JobNo,
                    ShipmentMode = h.ShipmentMode,
                    JobDate = h.Date,
                    CustomerName = h.CustomerName,
                    CustomerAddress = h.CustomerAddress,
                    DocReceivedDate = h.DocReceivedDate,
                    Invoice = h.Invoice,
                    Beno = h.Beno
                });

                if (string.IsNullOrEmpty(request.SortColumn))
                {
                    request.SortColumn = nameof(JobDto.Id);
                    request.SortOrder = "desc";
                }

                return await PaginationService<JobDto>.GetPaginatedData(query, request);
            }
            catch (Exception)
            {
                return new PaginationResponse<JobDto>
                {
                    Data = new List<JobDto>(),
                    TotalCount = 0,
                    FilteredCount = 0
                };
            }
        }

        public async Task<BillEntryJobVM> GetJobDetailAsync(decimal id)
        {
            var job = await _sepDocumentationRepository.All().AsNoTracking()
                .Where(j => j.Tc == id)
                .Select(h => new
                {
                    h.Tc,
                    h.JobNo,
                    h.ExpenseTypeId,
                    h.IsCustomJobNo,
                    h.Date,
                    h.CustomerId,
                    h.DeliveryLocationCode,
                    h.PortId,
                    h.DocReceivedDate,
                    h.ExpNo,
                    h.ExpDate,
                    h.Lcvalue,
                    h.Ipno,
                    h.Ipdate,
                    h.ImporterId,
                    h.InvoiceNo,
                    h.InvoiceDate,
                    h.InvoiceValue,
                    h.InvoiceCurrencyId,
                    h.Beno,
                    h.Bedate,
                    h.Bldate,
                    h.ContainerNo,
                    h.ContainerSize,
                    h.Lcano,
                    h.Dischargedate,
                    h.MaterialDescription,
                    h.Quntity1,
                    h.Unit1,
                    h.Quntity2,
                    h.Unit2,
                    h.NameOfFreightForwarder,
                    h.VesselRottNo,
                    h.Remarks,
                    h.Ldate,
                    h.ModifyDate,
                    h.BillNo,
                    h.CustomerAddress,
                    h.Lcno,
                    h.Lcdate,
                    h.CurrencyId,
                    h.Bdtrate,
                    h.ConsoleNo,
                    h.MinimumAgencyCom,
                    h.CommOnInvoiceValue,
                    h.AssessableRate,
                    h.AssessableValue,
                    h.UndertakingNo,
                    h.Ata,
                    h.Shiparriveddate,
                    h.Hawb,
                    h.PackingQuantity,
                    h.PackingUnitType,
                    h.Eta,
                    h.DateOfClearence,
                    h.UnStuffingLocationDate,
                    h.PlaceOfLoadingId,
                    h.Etddate,
                    h.ShedYardId,
                    h.FreightCharge,
                    h.BranchCode
                })
                .FirstOrDefaultAsync();

            if (job == null)
                throw new Exception("Job not found");

            var existingBill = await _billEntryRepository.All().AsNoTracking()
                .Where(b => b.JobNo == job.JobNo)
                .OrderByDescending(b => b.Tc)
                .FirstOrDefaultAsync();

            var branchCode = existingBill?.BranchCode ?? job.BranchCode ?? string.Empty;
            string branchName = string.Empty;
            if (!string.IsNullOrWhiteSpace(branchCode) && _branchRepository != null)
            {
                var br = await _branchRepository.All().AsNoTracking().FirstOrDefaultAsync(b => b.BranchCode == branchCode);
                branchName = br?.BranchName ?? branchCode;
            }

            return new BillEntryJobVM
            {
                AgComm = existingBill?.MinimumAgencyCommission ?? job.MinimumAgencyCom,
                Amount = existingBill?.BillAmount,
                BdtRate = job.Bdtrate,
                BdtTotal = (existingBill?.Lcvalue ?? job.Lcvalue ?? 0m) * (job.Bdtrate ?? 0m),
                BeDate = job.Bedate.HasValue ? job.Bedate.Value.ToString("yyyy-MM-dd") : string.Empty,
                BeNo = job.Beno ?? string.Empty,
                BillDate = existingBill?.BillDate.HasValue == true ? existingBill.BillDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                BillNo = existingBill != null ? (existingBill.BillNo ?? string.Empty) : string.Empty,
                PrifixId = existingBill?.PrifixId ?? "0001",
                BranchCode = existingBill?.BranchCode ?? job.BranchCode ?? string.Empty,
                BlDate = job.Bldate.HasValue ? job.Bldate.Value.ToString("yyyy-MM-dd") : string.Empty,
                BlNo = job.BillNo ?? string.Empty,
                ConsoleNo = job.ConsoleNo ?? string.Empty,
                ContainerNo = job.ContainerNo ?? string.Empty,
                ContainerSize = job.ContainerSize ?? string.Empty,
                CreatedAt = job.Ldate,
                CustomerAddress = job.CustomerAddress ?? string.Empty,
                CustomerDeliveryAddress = job.DeliveryLocationCode ?? string.Empty,
                CustomerId = job.CustomerId,
                CustomerName = job.CustomerId ?? string.Empty,
                DestinationId = existingBill?.Destination ?? string.Empty,
                DischargeDate = job.Dischargedate.HasValue ? job.Dischargedate.Value.ToString("yyyy-MM-dd") : string.Empty,
                DocReceivedDate = job.DocReceivedDate.HasValue ? job.DocReceivedDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                DocsReceivedDate = job.DocReceivedDate.HasValue ? job.DocReceivedDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                ExpDate = job.ExpDate.HasValue ? job.ExpDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                ForwarderId = job.NameOfFreightForwarder,
                HeadId = string.Empty,
                Id = (int)job.Tc,
                ImporterId = job.ImporterId,
                InvoiceDate = job.InvoiceDate.HasValue ? job.InvoiceDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                InvoiceNo = job.InvoiceNo ?? string.Empty,
                InvoiceValue = existingBill?.InvoiceValue ?? job.InvoiceValue,
                InvValCurrencyId = !string.IsNullOrEmpty(existingBill?.InvoiceCurrencyId) ? existingBill.InvoiceCurrencyId : (job.InvoiceCurrencyId ?? string.Empty),
                IpDate = job.Ipdate.HasValue ? job.Ipdate.Value.ToString("yyyy-MM-dd") : string.Empty,
                IpEpNo = job.Ipno ?? string.Empty,
                IsCustomJobNo = job.IsCustomJobNo ?? string.Empty,
                JobDate = job.Date.HasValue ? job.Date.Value.ToString("yyyy-MM-dd") : string.Empty,
                JobNo = job.JobNo ?? string.Empty,
                LcaNo = job.Lcano ?? string.Empty,
                LcDate = job.Lcdate.HasValue ? job.Lcdate.Value.ToString("yyyy-MM-dd") : string.Empty,
                LcExpNo = job.ExpNo ?? string.Empty,
                LcNo = job.Lcno ?? string.Empty,
                LcValCurrencyId = !string.IsNullOrEmpty(existingBill?.LcurrencyId) ? existingBill.LcurrencyId : (job.CurrencyId ?? string.Empty),
                LcValue = existingBill?.Lcvalue ?? job.Lcvalue,
                MaterialDescription = job.MaterialDescription ?? string.Empty,
                OnInvVal = existingBill?.OnInvoiceValue ?? job.CommOnInvoiceValue,
                PortId = job.PortId,
                Quantity = job.Quntity1,
                QuantityUnitId = job.Unit1,
                Remarks = existingBill?.Remarks ?? job.Remarks ?? string.Empty,
                ShipmentMode = job.ExpenseTypeId ?? string.Empty,
                ShipmentModeId = job.ExpenseTypeId,
                UpdatedAt = existingBill?.ModifyDate ?? job.ModifyDate ?? job.Ldate,
                VesselRottNo = job.VesselRottNo ?? string.Empty,
                Weight = job.Quntity2,
                WeightUnitId = job.Unit2,

                InvBdtRate = existingBill?.AssessableRate ?? job.AssessableRate,
                InvBdtTotal = existingBill?.AssessableValue ?? job.AssessableValue ?? ((existingBill?.InvoiceValue ?? job.InvoiceValue ?? 0m) * (existingBill?.AssessableRate ?? job.AssessableRate ?? 0m)),
                NoTransport = existingBill?.NumberOfTransport,
                DemarageDay = existingBill?.NumberOfDemerageDay,
                UndertakingNo = existingBill?.UndertakingNo ?? job.UndertakingNo,
                ArrivalDate = existingBill?.ArrivalDate.HasValue == true ? existingBill.ArrivalDate.Value.ToString("yyyy-MM-dd") : (job.Ata.HasValue ? job.Ata.Value.ToString("yyyy-MM-dd") : (job.Shiparriveddate.HasValue ? job.Shiparriveddate.Value.ToString("yyyy-MM-dd") : string.Empty)),
                EfrNo = existingBill?.Efrno ?? string.Empty,
                EfrDate = existingBill?.Efrdate.HasValue == true ? existingBill.Efrdate.Value.ToString("yyyy-MM-dd") : string.Empty,
                RotNo = existingBill?.Rotno ?? job.VesselRottNo ?? string.Empty,
                //PoNo = job.Pono ?? string.Empty,
                Hawb = job.Hawb ?? string.Empty,
                PackQty = job.PackingQuantity,
                PackQtyUnitId = job.PackingUnitType ?? string.Empty,
                EtaDate = job.Eta.HasValue ? job.Eta.Value.ToString("yyyy-MM-dd") : string.Empty,
                AtaDate = job.Ata.HasValue ? job.Ata.Value.ToString("yyyy-MM-dd") : string.Empty,
                //EtbDate = job.Etb.HasValue ? job.Etb.Value.ToString("yyyy-MM-dd") : string.Empty,
                //AtbDate = job.Atb.HasValue ? job.Atb.Value.ToString("yyyy-MM-dd") : string.Empty,
                DateOfClearence = job.DateOfClearence.HasValue ? job.DateOfClearence.Value.ToString("yyyy-MM-dd") : string.Empty,
                EtaDeliveryDate = job.Eta.HasValue ? job.Eta.Value.ToString("yyyy-MM-dd") : string.Empty,
                ActualDeliveryDate = existingBill?.DeliveryDate.HasValue == true ? existingBill.DeliveryDate.Value.ToString("yyyy-MM-dd") : (job.DateOfClearence.HasValue ? job.DateOfClearence.Value.ToString("yyyy-MM-dd") : (job.Ata.HasValue ? job.Ata.Value.ToString("yyyy-MM-dd") : string.Empty)),
                UnstuffingDate = job.UnStuffingLocationDate.HasValue ? job.UnStuffingLocationDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                PlaceOfLoadingId = job.PlaceOfLoadingId ?? string.Empty,
                EtdDate = job.Etddate.HasValue ? job.Etddate.Value.ToString("yyyy-MM-dd") : string.Empty,
                ShedYardId = job.ShedYardId ?? string.Empty,
                FreightChargeId = job.FreightCharge ?? string.Empty,
                //BranchCode = branchCode,
                BranchName = branchName,
                Itc = existingBill?.Itc,
                Cv = existingBill?.Cv,
                VatCurrAccCf = existingBill?.VatCurrAccCf,
                VatCurrAccTransport = existingBill?.VatCurrAccTransport,
                AdvanceAmount = existingBill?.AdvanceAmount
            };
        }

        public async Task<List<ExpenseDetailDto>> GetExpenseDetailsAsync(decimal id, string? billNo = null)
        {
            GCTL.Data.Models.SepDocumentation? job = null;
            if (id > 0)
            {
                job = await _sepDocumentationRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Tc == id);
            }

            if (job == null && !string.IsNullOrWhiteSpace(billNo))
            {
                var bill = await _billEntryRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(b => b.BillNo == billNo);
                if (bill != null && !string.IsNullOrWhiteSpace(bill.JobNo))
                {
                    job = await _sepDocumentationRepository.All().AsNoTracking()
                        .FirstOrDefaultAsync(e => e.JobNo == bill.JobNo);
                }
            }

            if (job == null || string.IsNullOrEmpty(job.JobNo))
            {
                if (!string.IsNullOrWhiteSpace(billNo))
                {
                    var savedDetailsOnly = await _billDetailRepository.All().AsNoTracking()
                        .Where(d => d.BillNo == billNo)
                        .ToListAsync();

                    if (savedDetailsOnly.Any())
                    {
                        var expHeadDict = await _expHeadRepository.All().AsNoTracking()
                            .ToDictionaryAsync(h => h.ExpenseHeadId, h => h);
                        var stDict = await _stRepository.All().AsNoTracking()
                            .ToDictionaryAsync(s => s.ServiceTypeId, s => s.ServiceTypeName);

                        int seq = 1;
                        return savedDetailsOnly.Select(d =>
                        {
                            expHeadDict.TryGetValue(d.ExpenseHeadId ?? string.Empty, out var eh);
                            string stName = string.Empty;
                            if (eh != null && !string.IsNullOrEmpty(eh.ServiceTypeId))
                            {
                                stDict.TryGetValue(eh.ServiceTypeId, out stName);
                            }
                            return new ExpenseDetailDto
                            {
                                ExpenseHeadId = d.ExpenseHeadId,
                                SerialNo = eh?.SerialNo ?? (seq++).ToString(),
                                Head = d.BillHead ?? eh?.ExpenseHead ?? string.Empty,
                                IsRec = eh != null ? (eh.IsReceiptable == "Y" ? "Yes" : eh.IsReceiptable == "N" ? "No" : string.Empty) : string.Empty,
                                ServiceType = stName,
                                ConfirmAmt = d.ActualAmount ?? 0m,
                                BillAmt = d.ExpenseBillAmount ?? d.ActualAmount ?? 0m,
                                Include = true
                            };
                        }).ToList();
                    }
                }

                return new List<ExpenseDetailDto>();
            }

            var query = from fr in _ofrdRepository.All().AsNoTracking()
                        where fr.JobNo == job.JobNo
                        join eh in _expHeadRepository.All().AsNoTracking()
                            on fr.ExpenseHeadId equals eh.ExpenseHeadId into expHeads
                        from eh in expHeads.DefaultIfEmpty()
                        join st in _stRepository.All().AsNoTracking()
                            on fr.ServiceTypeId equals st.ServiceTypeId into serviceTypes
                        from st in serviceTypes.DefaultIfEmpty()
                        select new
                        {
                            frServiceTypeId = fr.ServiceTypeId,
                            ehServiceTypeId = eh.ServiceTypeId,
                            frExpenseHeadId = fr.ExpenseHeadId,
                            ehExpenseHeadId = eh.ExpenseHeadId,
                            SerialNo = eh.SerialNo,
                            Head = eh.ExpenseHead,
                            IsReceiptable = eh.IsReceiptable,
                            ServiceType = st.ServiceTypeName,
                            ConfirmAmt = fr.ActualAmount,
                            BillAmt = fr.ActualAmount
                        };

            var rawOfrList = await query.ToListAsync();

            var ofrList = rawOfrList.Select(x => new
            {
                ServiceTypeId = x.frServiceTypeId ?? x.ehServiceTypeId ?? string.Empty,
                IsReceiptable = x.IsReceiptable ?? string.Empty,
                ExpenseHeadId = x.frExpenseHeadId ?? x.ehExpenseHeadId ?? string.Empty,
                SerialNo = x.SerialNo ?? string.Empty,
                Head = x.Head ?? string.Empty,
                IsRec = x.IsReceiptable == "Y" ? "Yes" : (x.IsReceiptable == "N" ? "No" : string.Empty),
                ServiceType = x.ServiceType ?? string.Empty,
                ConfirmAmt = x.ConfirmAmt,
                BillAmt = x.BillAmt
            }).ToList();

            if (!string.IsNullOrWhiteSpace(billNo))
            {
                var savedDetails = await _billDetailRepository.All().AsNoTracking()
                    .Where(d => d.BillNo == billNo)
                    .ToListAsync();

                var savedDict = savedDetails
                    .Where(d => !string.IsNullOrEmpty(d.ExpenseHeadId))
                    .GroupBy(d => d.ExpenseHeadId)
                    .ToDictionary(g => g.Key!, g => g.First());

                var handledHeadIds = new HashSet<string>();
                var result = new List<ExpenseDetailDto>();

                foreach (var item in ofrList)
                {
                    CfBillEntryDetail? savedItem = null;
                    bool isPresentInBill = !string.IsNullOrEmpty(item.ExpenseHeadId) && savedDict.TryGetValue(item.ExpenseHeadId, out savedItem);
                    if (isPresentInBill)
                    {
                        handledHeadIds.Add(item.ExpenseHeadId!);
                    }

                    result.Add(new ExpenseDetailDto
                    {
                        ExpenseHeadId = item.ExpenseHeadId,
                        SerialNo = item.SerialNo,
                        Head = item.Head,
                        IsRec = item.IsRec,
                        ServiceType = item.ServiceType,
                        ConfirmAmt = item.ConfirmAmt ?? 0.00m,
                        BillAmt = isPresentInBill && savedItem != null ? (savedItem.ExpenseBillAmount ?? savedItem.ActualAmount ?? item.BillAmt ?? 0m) : (item.ConfirmAmt ?? 0m),
                        Include = isPresentInBill
                    });
                }

                foreach (var saved in savedDetails)
                {
                    if (!string.IsNullOrEmpty(saved.ExpenseHeadId) && handledHeadIds.Contains(saved.ExpenseHeadId))
                        continue;

                    result.Add(new ExpenseDetailDto
                    {
                        ExpenseHeadId = saved.ExpenseHeadId,
                        SerialNo = string.Empty,
                        Head = saved.BillHead ?? string.Empty,
                        IsRec = string.Empty,
                        ServiceType = string.Empty,
                        ConfirmAmt = saved.ActualAmount ?? 0m,
                        BillAmt = saved.ExpenseBillAmount ?? saved.ActualAmount ?? 0m,
                        Include = true
                    });
                }

                return result
                    .OrderBy(x => x.ServiceType ?? string.Empty)
                    .ThenBy(x => x.IsRec == "Yes" ? 0 : (x.IsRec == "No" ? 1 : 2))
                    .ThenBy(x => int.TryParse(x.SerialNo, out int s) ? s : int.MaxValue)
                    .ThenBy(x => x.SerialNo ?? string.Empty)
                    .ToList();
            }

            return ofrList
                .OrderBy(x => x.ServiceType ?? string.Empty)
                .ThenBy(x => x.IsRec == "Yes" ? 0 : (x.IsRec == "No" ? 1 : 2))
                .ThenBy(x => int.TryParse(x.SerialNo, out int s) ? s : int.MaxValue)
                .ThenBy(x => x.SerialNo ?? string.Empty)
                .Select(x => new ExpenseDetailDto
                {
                    ExpenseHeadId = x.ExpenseHeadId,
                    SerialNo = x.SerialNo,
                    Head = x.Head,
                    IsRec = x.IsRec,
                    ServiceType = x.ServiceType,
                    ConfirmAmt = x.ConfirmAmt ?? 0.00m,
                    BillAmt = x.BillAmt,
                    Include = false
                })
                .ToList();
        }

        public async Task<List<ChargeTableItemDto>> GetChargeTableDataAsync(decimal id, string? billNo = null, string? customerId = null, string? shipmentModeId = null)
        {
            GCTL.Data.Models.SepDocumentation? job = null;
            if (id > 0)
            {
                job = await _sepDocumentationRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(e => e.Tc == id);
            }

            CfBillEntry? bill = null;
            if (!string.IsNullOrWhiteSpace(billNo))
            {
                bill = await _billEntryRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(b => b.BillNo == billNo);
            }

            if (job == null && bill != null && !string.IsNullOrWhiteSpace(bill.JobNo))
            {
                job = await _sepDocumentationRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(e => e.JobNo == bill.JobNo);
            }

            string targetCustomerId = (!string.IsNullOrWhiteSpace(customerId) ? customerId : (bill?.CustomerId ?? job?.CustomerId ?? string.Empty)).Trim();
            string targetExpenseTypeId = (!string.IsNullOrWhiteSpace(shipmentModeId) ? shipmentModeId : (bill?.ExpenseTypeId ?? job?.ExpenseTypeId ?? string.Empty)).Trim();

            var query = from cwde in _cwcdeRepository.All().AsNoTracking()
                        where (cwde.CustomerId == targetCustomerId || (cwde.CustomerId != null && cwde.CustomerId.Trim() == targetCustomerId)) &&
                              (cwde.ExpenseTypeId == targetExpenseTypeId || (cwde.ExpenseTypeId != null && cwde.ExpenseTypeId.Trim() == targetExpenseTypeId))
                        join chc in _cRepository.All().AsNoTracking()
                            on cwde.Chcid equals chc.Chcid into gj
                        from subChc in gj.DefaultIfEmpty()
                        select new
                        {
                            CwdeChcid = cwde.Chcid,
                            ChcId = subChc.Chcid,
                            ExpenseTypeId = subChc.ExpenseTypeId,
                            CwdeExpenseTypeId = cwde.ExpenseTypeId,
                            IsReceiptable = subChc.IsReceiptable,
                            SerialNo = subChc.SerialNo,
                            Chc = subChc.Chchead,
                            Description = subChc.ChcheadDescription,
                            BillAmt = cwde.BillAmount,
                            Tc = cwde.Tc
                        };

            var rawList = await query.ToListAsync();

            var baseList = rawList.Select(x => new
            {
                Chcid = x.CwdeChcid ?? x.ChcId ?? string.Empty,
                ExpenseTypeId = x.ExpenseTypeId ?? x.CwdeExpenseTypeId ?? string.Empty,
                IsRec = x.IsReceiptable == "Y" ? "Yes" : (x.IsReceiptable == "N" ? "No" : string.Empty),
                SerialNo = x.SerialNo ?? string.Empty,
                Chc = x.Chc ?? string.Empty,
                Description = x.Description ?? string.Empty,
                BillAmt = x.BillAmt,
                Tc = x.Tc
            }).ToList();

            if (!string.IsNullOrWhiteSpace(billNo))
            {
                var savedChcs = await _billChcRepository.All().AsNoTracking()
                    .Where(c => c.BillNo == billNo)
                    .ToListAsync();

                var savedDict = savedChcs
                    .Where(c => !string.IsNullOrEmpty(c.Chcid))
                    .GroupBy(c => c.Chcid)
                    .ToDictionary(g => g.Key, g => g.First());

                var handledChcIds = new HashSet<string>();
                var result = new List<ChargeTableItemDto>();

                foreach (var item in baseList)
                {
                    ChargeTableItemDto? savedItemDto = null;
                    CfBillEntryDetailsChchead? savedItem = null;
                    bool isPresentInBill = !string.IsNullOrEmpty(item.Chcid) && savedDict.TryGetValue(item.Chcid, out savedItem);
                    if (isPresentInBill)
                    {
                        handledChcIds.Add(item.Chcid!);
                    }

                    result.Add(new ChargeTableItemDto
                    {
                        Chcid = item.Chcid,
                        SerialNo = item.SerialNo,
                        IsRec = item.IsRec,
                        Chc = item.Chc,
                        Description = isPresentInBill && savedItem != null && !string.IsNullOrEmpty(savedItem.ChcheadDescription) ? savedItem.ChcheadDescription : item.Description,
                        BillAmt = isPresentInBill && savedItem != null ? (savedItem.BillAmount ?? item.BillAmt) : item.BillAmt,
                        Tc = isPresentInBill && savedItem != null ? savedItem.Tc : item.Tc,
                        Include = isPresentInBill
                    });
                }

                int extraSeq = 1;
                foreach (var saved in savedChcs)
                {
                    if (!string.IsNullOrEmpty(saved.Chcid) && handledChcIds.Contains(saved.Chcid))
                        continue;

                    result.Add(new ChargeTableItemDto
                    {
                        Chcid = saved.Chcid,
                        SerialNo = (extraSeq++).ToString(),
                        IsRec = saved.IsReceiptable == "Y" ? "Yes" : (saved.IsReceiptable == "N" ? "No" : (saved.IsReceiptable ?? string.Empty)),
                        Chc = saved.BillHead ?? string.Empty,
                        Description = saved.ChcheadDescription ?? string.Empty,
                        BillAmt = saved.BillAmount,
                        Tc = saved.Tc,
                        Include = true
                    });
                }

                return result
                    .OrderBy(x => x.IsRec == "Yes" ? 0 : (x.IsRec == "No" ? 1 : 2))
                    .ThenBy(x => int.TryParse(x.SerialNo, out int s) ? s : int.MaxValue)
                    .ThenBy(x => x.SerialNo ?? string.Empty)
                    .ToList();
            }

            return baseList
                .OrderBy(x => x.IsRec == "Yes" ? 0 : (x.IsRec == "No" ? 1 : 2))
                .ThenBy(x => int.TryParse(x.SerialNo, out int s) ? s : int.MaxValue)
                .ThenBy(x => x.SerialNo ?? string.Empty)
                .Select(x => new ChargeTableItemDto
                {
                    Chcid = x.Chcid,
                    SerialNo = x.SerialNo,
                    IsRec = x.IsRec,
                    Chc = x.Chc,
                    Description = x.Description,
                    BillAmt = x.BillAmt,
                    Tc = x.Tc,
                    Include = false
                })
                .ToList();
        }

        public async Task<CommonReturnViewModel> AddCostAsync(AddCostRequestDto request, UserInfoViewModel? userInfo)
        {
            await _cwcRepository.BeginTransactionAsync();

            try
            {
                // Find CHCID from headId (CustomerHandilingCharge.Tc)
                var head = await _cRepository.All()
                    .Where(e => e.Tc == request.HeadId)
                    .Select(e => e.Chcid)
                    .FirstOrDefaultAsync();

                // Find job info from SepDocumentation
                var sep = await _sepDocumentationRepository.All()
                    .Where(e => e.Tc == request.Tc)
                    .Select(e => new
                    {
                        tc = e.Tc,
                        jobNo = e.JobNo,
                        customerId = e.CustomerId,
                        expenseType = e.ExpenseTypeId
                    })
                    .FirstOrDefaultAsync();

                if (sep == null)
                {
                    await _cwcRepository.RollbackTransactionAsync();
                    return new CommonReturnViewModel { Success = false, Message = "Job not found" };
                }

                var now = DateTime.Now;
                string username = userInfo?.Username ?? "System";
                string empId = !string.IsNullOrEmpty(userInfo?.EmployeeId) ? userInfo.EmployeeId : username;
                string companyCode = !string.IsNullOrEmpty(userInfo?.CompanyCode) ? userInfo.CompanyCode : "GCTL";
                string ip = userInfo?.IPAddress ?? string.Empty;
                string mac = userInfo?.MacAddress ?? string.Empty;

                var lastEntry = await _cwcdeRepository.All().OrderByDescending(x => x.Tc).FirstOrDefaultAsync();
                var lastEntry11 = await _cwcRepository.All().OrderByDescending(x => x.Tc).FirstOrDefaultAsync();

                string nextDetailsId = "0001";
                if (lastEntry != null && int.TryParse(lastEntry.CostingDetailsId, out int parsedDetailsId))
                {
                    nextDetailsId = (parsedDetailsId + 1).ToString("D4");
                }

                string nextCostingId = "0001";
                if (lastEntry11 != null && int.TryParse(lastEntry11.CostingId, out int parsedCostingId))
                {
                    nextCostingId = (parsedCostingId + 1).ToString("D4");
                }

                string effectiveCustomerId = !string.IsNullOrWhiteSpace(request.CustomerId) ? request.CustomerId.Trim() : (sep.customerId ?? string.Empty).Trim();
                string effectiveExpenseType = !string.IsNullOrWhiteSpace(request.ExpenseTypeId) ? request.ExpenseTypeId.Trim() : (sep.expenseType ?? string.Empty).Trim();

                var entry1 = new CustomerWiseCostingEntry
                {
                    CostingId = nextCostingId,
                    CustomerId = effectiveCustomerId,
                    ExpenseTypeId = effectiveExpenseType,
                    CompanyCode = companyCode,
                    EmployeeId = empId,
                    Luser = username,
                    Ldate = now,
                    Lip = ip,
                    Lmac = mac
                };

                await _cwcRepository.AddAsync(entry1);

                var entry = new CustomerWiseCostingDetailsEntry
                {
                    CostingDetailsId = nextDetailsId,
                    BillAmount = request.Cost,
                    CostingId = entry1.CostingId,
                    CustomerId = effectiveCustomerId,
                    Chcid = head ?? string.Empty,
                    CompanyCode = companyCode,
                    ExpenseTypeId = effectiveExpenseType,
                    EmployeeId = empId,
                    Luser = username,
                    Ldate = now,
                    Lip = ip,
                    Lmac = mac
                };

                await _cwcdeRepository.AddAsync(entry);
                await _cwcRepository.CommitTransactionAsync();

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = "Cost added successfully",
                    Data = sep.tc
                };
            }
            catch (Exception ex)
            {
                await _cwcRepository.RollbackTransactionAsync();
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = ex.Message
                };
            }
        }

        public async Task<CommonReturnViewModel> DeleteChargeAsync(decimal tc, UserInfoViewModel? userInfo)
        {
            var result = await _cwcdeRepository.DeleteWithAuditAsync(
                ids: new List<string> { tc.ToString() },
                keyColumnName: "Tc");

            return new CommonReturnViewModel
            {
                Success = result.Success,
                Message = result.Message
            };
        }

        public async Task<PaginationResponse<BillHistoryDto>> GetBillHistoryPagedAsync(PaginationRequest request)
        {
            try
            {
                var query = from b in _billEntryRepository.All().AsNoTracking()
                            join s in _shipmentModeRepository.All().AsNoTracking()
                                on b.ExpenseTypeId equals s.ExpenseTypeId into modes
                            from s in modes.DefaultIfEmpty()
                            join c in _customerRepository.All().AsNoTracking()
                                on b.CustomerId equals c.CustomerId into customers
                            from c in customers.DefaultIfEmpty()
                            join d in _sepDocumentationRepository.All().AsNoTracking()
                                on b.JobNo equals d.JobNo into docs
                            from d in docs.DefaultIfEmpty()
                            select new BillHistoryDto
                            {
                                Tc = b.Tc,
                                BillNo = b.BillNo ?? string.Empty,
                                BillDate = b.BillDate,
                                JobNo = b.JobNo ?? string.Empty,
                                ShipmentMode = s != null ? s.ExpenseType : string.Empty,
                                Customer = c != null ? c.CustomerName : (b.CustomerId ?? string.Empty),
                                DeliveryDate = b.DeliveryDate.HasValue ? b.DeliveryDate : (d != null ? d.DateOfClearence : null),
                                Hawb = d != null ? (d.Hawb ?? string.Empty) : string.Empty,
                                BeNo = b.Beno ?? (d != null ? (d.Beno ?? string.Empty) : string.Empty),
                                InvoiceValue = b.InvoiceValue ?? (d != null ? d.InvoiceValue : null)
                            };

                if (string.IsNullOrEmpty(request.SortColumn))
                {
                    request.SortColumn = nameof(BillHistoryDto.Tc);
                    request.SortOrder = "desc";
                }

                return await PaginationService<BillHistoryDto>.GetPaginatedData(query, request);
            }
            catch (Exception)
            {
                return new PaginationResponse<BillHistoryDto>
                {
                    Data = new List<BillHistoryDto>(),
                    TotalCount = 0,
                    FilteredCount = 0
                };
            }
        }

        public async Task<BillEntryJobVM?> GetBillDetailAsync(string billNo)
        {
            if (string.IsNullOrWhiteSpace(billNo))
                return null;

            var bill = await _billEntryRepository.All().AsNoTracking()
                .FirstOrDefaultAsync(b => b.BillNo == billNo);

            if (bill == null)
                return null;

            GCTL.Data.Models.SepDocumentation? doc = null;
            if (!string.IsNullOrEmpty(bill.JobNo))
            {
                doc = await _sepDocumentationRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(d => d.JobNo == bill.JobNo);
            }

            var branchCode = bill.BranchCode ?? doc?.BranchCode ?? string.Empty;
            string branchName = string.Empty;
            if (!string.IsNullOrWhiteSpace(branchCode) && _branchRepository != null)
            {
                var br = await _branchRepository.All().AsNoTracking().FirstOrDefaultAsync(b => b.BranchCode == branchCode);
                branchName = br?.BranchName ?? branchCode;
            }

            return new BillEntryJobVM
            {
                Id = (int)(doc?.Tc ?? bill.Tc),
                BillNo = bill.BillNo ?? string.Empty,
                BillDate = bill.BillDate.HasValue ? bill.BillDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                JobNo = bill.JobNo ?? (doc?.JobNo ?? string.Empty),
                JobDate = doc?.Date.HasValue == true ? doc.Date.Value.ToString("yyyy-MM-dd") : string.Empty,
                ShipmentMode = bill.ExpenseTypeId ?? (doc?.ExpenseTypeId ?? string.Empty),
                ShipmentModeId = bill.ExpenseTypeId ?? doc?.ExpenseTypeId,
                IsCustomJobNo = doc?.IsCustomJobNo ?? string.Empty,
                CustomerId = bill.CustomerId ?? doc?.CustomerId,
                CustomerName = bill.CustomerId ?? (doc?.CustomerId ?? string.Empty),
                CustomerAddress = bill.Address ?? (doc?.CustomerAddress ?? string.Empty),
                CustomerDeliveryAddress = doc?.DeliveryLocationCode ?? string.Empty,
                PortId = doc?.PortId,
                DocReceivedDate = bill.DocRecvDate.HasValue ? bill.DocRecvDate.Value.ToString("yyyy-MM-dd") : (doc?.DocReceivedDate.HasValue == true ? doc.DocReceivedDate.Value.ToString("yyyy-MM-dd") : string.Empty),
                DocsReceivedDate = bill.DocRecvDate.HasValue ? bill.DocRecvDate.Value.ToString("yyyy-MM-dd") : (doc?.DocReceivedDate.HasValue == true ? doc.DocReceivedDate.Value.ToString("yyyy-MM-dd") : string.Empty),
                ExpDate = doc?.ExpDate.HasValue == true ? doc.ExpDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                LcExpNo = doc?.ExpNo ?? string.Empty,
                LcNo = doc?.Lcno ?? string.Empty,
                LcDate = doc?.Lcdate.HasValue == true ? doc.Lcdate.Value.ToString("yyyy-MM-dd") : string.Empty,
                LcValCurrencyId = bill.LcurrencyId ?? (doc?.CurrencyId ?? string.Empty),
                LcValue = bill.Lcvalue ?? doc?.Lcvalue,
                BdtRate = doc?.Bdtrate,
                BdtTotal = ((bill.Lcvalue ?? doc?.Lcvalue) ?? 0m) * (doc?.Bdtrate ?? 0m),
                IpEpNo = bill.Ipno ?? (doc?.Ipno ?? string.Empty),
                IpDate = bill.Ipdate.HasValue ? bill.Ipdate.Value.ToString("yyyy-MM-dd") : (doc?.Ipdate.HasValue == true ? doc.Ipdate.Value.ToString("yyyy-MM-dd") : string.Empty),
                ImporterId = doc?.ImporterId,
                InvoiceNo = bill.Invno ?? (doc?.InvoiceNo ?? string.Empty),
                InvoiceDate = bill.Invdate.HasValue ? bill.Invdate.Value.ToString("yyyy-MM-dd") : (doc?.InvoiceDate.HasValue == true ? doc.InvoiceDate.Value.ToString("yyyy-MM-dd") : string.Empty),
                InvoiceValue = bill.InvoiceValue ?? doc?.InvoiceValue,
                InvValCurrencyId = bill.InvoiceCurrencyId ?? (doc?.InvoiceCurrencyId ?? string.Empty),
                BlNo = bill.Blno ?? string.Empty,
                BlDate = bill.Bldate.HasValue ? bill.Bldate.Value.ToString("yyyy-MM-dd") : (doc?.Bldate.HasValue == true ? doc.Bldate.Value.ToString("yyyy-MM-dd") : string.Empty),
                BeNo = bill.Beno ?? (doc?.Beno ?? string.Empty),
                BeDate = bill.Bedate.HasValue ? bill.Bedate.Value.ToString("yyyy-MM-dd") : (doc?.Bedate.HasValue == true ? doc.Bedate.Value.ToString("yyyy-MM-dd") : string.Empty),
                ContainerNo = bill.ContainerNo ?? (doc?.ContainerNo ?? string.Empty),
                ContainerSize = doc?.ContainerSize ?? string.Empty,
                LcaNo = doc?.Lcano ?? string.Empty,
                DischargeDate = doc?.Dischargedate.HasValue == true ? doc.Dischargedate.Value.ToString("yyyy-MM-dd") : string.Empty,
                MaterialDescription = bill.MaterialDescription ?? (doc?.MaterialDescription ?? string.Empty),
                Quantity = bill.Quantity ?? doc?.Quntity1,
                QuantityUnitId = bill.QunitTypeId ?? doc?.Unit1,
                Weight = bill.DocWeight ?? doc?.Quntity2,
                WeightUnitId = bill.WunitTypeId ?? doc?.Unit2,
                ForwarderId = doc?.NameOfFreightForwarder,
                VesselRottNo = bill.Rotno ?? (doc?.VesselRottNo ?? string.Empty),
                Remarks = bill.Remarks ?? (doc?.Remarks ?? string.Empty),
                ConsoleNo = doc?.ConsoleNo ?? string.Empty,
                DestinationId = bill.Destination ?? string.Empty,
                AgComm = bill.MinimumAgencyCommission ?? doc?.MinimumAgencyCom,
                OnInvVal = bill.OnInvoiceValue ?? doc?.CommOnInvoiceValue,
                Amount = bill.BillAmount,
                SpecialDiscount = bill.SpecialDiscount,
                CreatedAt = bill.Ldate ?? doc?.Ldate,
                UpdatedAt = bill.ModifyDate ?? doc?.ModifyDate,

                InvBdtRate = bill.AssessableRate ?? doc?.AssessableRate,
                InvBdtTotal = bill.AssessableValue ?? doc?.AssessableValue ?? ((bill.InvoiceValue ?? doc?.InvoiceValue ?? 0m) * (bill.AssessableRate ?? doc?.AssessableRate ?? 0m)),
                NoTransport = bill.NumberOfTransport,
                DemarageDay = bill.NumberOfDemerageDay,
                UndertakingNo = bill.UndertakingNo ?? doc?.UndertakingNo,
                ArrivalDate = bill.ArrivalDate.HasValue ? bill.ArrivalDate.Value.ToString("yyyy-MM-dd") : (doc?.Ata.HasValue == true ? doc.Ata.Value.ToString("yyyy-MM-dd") : (doc?.Shiparriveddate.HasValue == true ? doc.Shiparriveddate.Value.ToString("yyyy-MM-dd") : string.Empty)),
                EfrNo = bill.Efrno ?? string.Empty,
                EfrDate = bill.Efrdate.HasValue ? bill.Efrdate.Value.ToString("yyyy-MM-dd") : string.Empty,
                RotNo = bill.Rotno ?? doc?.VesselRottNo ?? string.Empty,
                Hawb = doc?.Hawb ?? string.Empty,
                PackQty = doc?.PackingQuantity,
                PackQtyUnitId = doc?.PackingUnitType ?? string.Empty,
                EtaDeliveryDate = doc?.Eta.HasValue == true ? doc.Eta.Value.ToString("yyyy-MM-dd") : string.Empty,
                ActualDeliveryDate = bill.DeliveryDate.HasValue ? bill.DeliveryDate.Value.ToString("yyyy-MM-dd") : (doc?.DateOfClearence.HasValue == true ? doc.DateOfClearence.Value.ToString("yyyy-MM-dd") : (doc?.Ata.HasValue == true ? doc.Ata.Value.ToString("yyyy-MM-dd") : string.Empty)),
                UnstuffingDate = doc?.UnStuffingLocationDate.HasValue == true ? doc.UnStuffingLocationDate.Value.ToString("yyyy-MM-dd") : string.Empty,
                PlaceOfLoadingId = doc?.PlaceOfLoadingId ?? string.Empty,
                EtdDate = doc?.Etddate.HasValue == true ? doc.Etddate.Value.ToString("yyyy-MM-dd") : string.Empty,
                ShedYardId = doc?.ShedYardId ?? string.Empty,
                FreightChargeId = doc?.FreightCharge ?? string.Empty,
                BranchCode = branchCode,
                BranchName = branchName,
                Itc = bill.Itc,
                Cv = bill.Cv,
                VatCurrAccCf = bill.VatCurrAccCf,
                VatCurrAccTransport = bill.VatCurrAccTransport,
                AdvanceAmount = bill.AdvanceAmount
            };
        }

        public async Task<string> GetNextBillNoAsync(string? prefixId = null)
        {
            string prefixCode = string.IsNullOrWhiteSpace(prefixId) ? "0001" : prefixId.Trim();
            string prefixText = prefixCode == "0001" ? "SLSL" : prefixCode;

            var existingBills = await _billEntryRepository.All().AsNoTracking()
                .Where(b => b.BillNo != null && b.BillNo.StartsWith(prefixText + "_"))
                .Select(b => b.BillNo!)
                .ToListAsync();

            long maxSeq = 0;
            foreach (var bNo in existingBills)
            {
                var idx = bNo.IndexOf('_');
                if (idx >= 0 && idx + 1 < bNo.Length)
                {
                    var numPart = bNo.Substring(idx + 1).Trim();
                    if (long.TryParse(numPart, out long seq))
                    {
                        if (seq > maxSeq) maxSeq = seq;
                    }
                }
            }

            long nextSeq = maxSeq + 1;
            return $"{prefixText}_{nextSeq:D7}";
        }

        public async Task<CommonReturnViewModel> SaveBillAsync(SaveBillRequestDto request, UserInfoViewModel? userInfo)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.JobNo))
            {
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = "Job No is required."
                };
            }

            await _billEntryRepository.BeginTransactionAsync();

            try
            {
                var doc = await _sepDocumentationRepository.All()
                    .FirstOrDefaultAsync(d => d.JobNo == request.JobNo);

                if (doc == null)
                {
                    await _billEntryRepository.RollbackTransactionAsync();
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = $"Job '{request.JobNo}' not found."
                    };
                }

                var now = DateTime.Now;
                string username = userInfo?.Username ?? "System";
                string empId = !string.IsNullOrEmpty(userInfo?.EmployeeId) ? userInfo.EmployeeId : username;
                string companyCode = !string.IsNullOrEmpty(userInfo?.CompanyCode) ? userInfo.CompanyCode : "001";
                string ip = userInfo?.IPAddress ?? string.Empty;
                string mac = userInfo?.MacAddress ?? string.Empty;

                DateTime? billDate = null;
                if (!string.IsNullOrWhiteSpace(request.BillDate))
                {
                    string[] formats = { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy" };
                    if (DateTime.TryParseExact(request.BillDate.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
                    {
                        billDate = parsedDate;
                    }
                    else if (DateTime.TryParse(request.BillDate, out var fallbackDate))
                    {
                        billDate = fallbackDate;
                    }
                }
                billDate ??= now;

                string billNo = request.BillNo?.Trim() ?? string.Empty;

                bool isNewBill = false;
                CfBillEntry? bill = null;
                if (!string.IsNullOrWhiteSpace(billNo))
                {
                    bill = await _billEntryRepository.All()
                        .FirstOrDefaultAsync(b => b.BillNo == billNo);
                }

                if (bill == null)
                {
                    isNewBill = true;
                    // Generate new BillNo if not provided or doesn't exist
                    if (string.IsNullOrWhiteSpace(billNo))
                    {
                        billNo = await GetNextBillNoAsync(request.PrifixId);
                    }

                    bill = new CfBillEntry
                    {
                        BillNo = billNo,
                        PrifixId = !string.IsNullOrWhiteSpace(request.PrifixId) ? request.PrifixId : "0001",
                        BranchCode = !string.IsNullOrWhiteSpace(request.BranchCode) ? request.BranchCode : doc.BranchCode,
                        BillDate = billDate,
                        JobNo = doc.JobNo,
                        ExpenseTypeId = !string.IsNullOrWhiteSpace(request.ShipmentModeId) ? request.ShipmentModeId : doc.ExpenseTypeId,
                        CustomerId = !string.IsNullOrWhiteSpace(request.CustomerId) ? request.CustomerId : doc.CustomerId,
                        Address = doc.CustomerAddress,
                        MaterialDescription = doc.MaterialDescription,
                        Blno = doc.BillNo ?? string.Empty,
                        Bldate = doc.Bldate,
                        Beno = doc.Beno,
                        Bedate = doc.Bedate,
                        Invno = doc.InvoiceNo,
                        Invdate = doc.InvoiceDate,
                        Ipno = doc.Ipno,
                        Ipdate = doc.Ipdate,
                        DocRecvDate = doc.DocReceivedDate,
                        ArrivalDate = doc.Ata ?? doc.Shiparriveddate,
                        DeliveryDate = doc.DateOfClearence,
                        UndertakingNo = doc.UndertakingNo,
                        CompanyCode = companyCode,
                        EmployeeId = empId,
                        MinimumAgencyCommission = request.AgComm,
                        OnInvoiceValue = request.OnInvVal,
                        Remarks = request.Remarks,
                        ContainerNo = doc.ContainerNo,
                        Quantity = doc.Quntity1,
                        QunitTypeId = doc.Unit1,
                        DocWeight = doc.Quntity2,
                        WunitTypeId = doc.Unit2,
                        Lcvalue = request.LcValue ?? doc.Lcvalue,
                        LcurrencyId = !string.IsNullOrWhiteSpace(request.LcValCurrencyId) ? request.LcValCurrencyId : doc.CurrencyId,
                        Destination = request.DestinationId,
                        BillAmount = request.Amount,
                        SpecialDiscount = request.SpecialDiscount,
                        InvoiceCurrencyId = !string.IsNullOrWhiteSpace(request.InvValCurrencyId) ? request.InvValCurrencyId : doc.InvoiceCurrencyId,
                        InvoiceValue = request.InvoiceValue ?? doc.InvoiceValue,
                        AssessableRate = request.AssessableRate ?? doc.AssessableRate,
                        AssessableValue = request.AssessableValue ?? doc.AssessableValue,
                        AdvanceAmount = request.AdvanceAmount,
                        Itc = request.Itc,
                        Cv = request.Cv,
                        VatCurrAccTransport = request.VatCurrAccTransport,
                        VatCurrAccCf = request.VatCurrAccCf,
                        Rotno = doc.VesselRottNo,
                        //BranchCode = !string.IsNullOrWhiteSpace(request.BranchCode) ? request.BranchCode : (doc.BranchCode ?? string.Empty),
                        //Itc = request.Itc,
                        //Cv = request.Cv,
                        //VatCurrAccCf = request.VatCurrAccCf,
                        //VatCurrAccTransport = request.VatCurrAccTransport,
                        //AdvanceAmount = request.AdvanceAmount,
                        Luser = username,
                        Ldate = now,
                        Lip = ip,
                        Lmac = mac
                    };

                    await _billEntryRepository.AddAsync(bill);
                }
                else
                {
                    // Update existing
                    bill.BillDate = billDate;
                    if (!string.IsNullOrWhiteSpace(request.BranchCode)) bill.BranchCode = request.BranchCode;
                    bill.Itc = request.Itc;
                    bill.Cv = request.Cv;
                    bill.VatCurrAccCf = request.VatCurrAccCf;
                    bill.VatCurrAccTransport = request.VatCurrAccTransport;
                    bill.AdvanceAmount = request.AdvanceAmount;
                    if (!string.IsNullOrWhiteSpace(request.ShipmentModeId)) bill.ExpenseTypeId = request.ShipmentModeId;
                    if (!string.IsNullOrWhiteSpace(request.CustomerId)) bill.CustomerId = request.CustomerId;
                    bill.Remarks = request.Remarks;
                    bill.Destination = request.DestinationId;
                    bill.MinimumAgencyCommission = request.AgComm;
                    bill.OnInvoiceValue = request.OnInvVal;
                    bill.BillAmount = request.Amount;
                    bill.SpecialDiscount = request.SpecialDiscount;
                    bill.AdvanceAmount = request.AdvanceAmount;
                    bill.Itc = request.Itc;
                    bill.Cv = request.Cv;
                    bill.VatCurrAccTransport = request.VatCurrAccTransport;
                    bill.VatCurrAccCf = request.VatCurrAccCf;
                    if (request.LcValue.HasValue) bill.Lcvalue = request.LcValue;
                    if (!string.IsNullOrWhiteSpace(request.LcValCurrencyId)) bill.LcurrencyId = request.LcValCurrencyId;
                    if (request.InvoiceValue.HasValue) bill.InvoiceValue = request.InvoiceValue;
                    if (!string.IsNullOrWhiteSpace(request.InvValCurrencyId)) bill.InvoiceCurrencyId = request.InvValCurrencyId;
                    if (request.AssessableRate.HasValue) bill.AssessableRate = request.AssessableRate;
                    if (request.AssessableValue.HasValue) bill.AssessableValue = request.AssessableValue;
                    bill.ModifyDate = now;
                    bill.Luser = username;
                    bill.Lip = ip;
                    bill.Lmac = mac;

                    await _billEntryRepository.UpdateAsync(bill);
                }

                // NOTE: SepDocumentation.BillNo (BL No) update commented out pending supervisor discussion
                // doc.BillNo = billNo;
                // await _sepDocumentationRepository.UpdateAsync(doc);

                // Clear existing child records for this BillNo
                var existingChcs = await _billChcRepository.All()
                    .Where(c => c.BillNo == billNo)
                    .ToListAsync();
                if (existingChcs.Any())
                {
                    await _billChcRepository.DeleteRangeAsync(existingChcs);
                }

                var existingDetails = await _billDetailRepository.All()
                    .Where(d => d.BillNo == billNo)
                    .ToListAsync();
                if (existingDetails.Any())
                {
                    await _billDetailRepository.DeleteRangeAsync(existingDetails);
                }

                // Insert Custom Handling Charges
                if (request.ChcItems != null && request.ChcItems.Any())
                {
                    var chcEntities = request.ChcItems.Select(item => new CfBillEntryDetailsChchead
                    {
                        BillNo = billNo,
                        JobNo = doc.JobNo,
                        Chcid = item.Chcid ?? string.Empty,
                        BillHead = item.BillHead,
                        ChcheadDescription = item.Description,
                        BillAmount = item.BillAmount,
                        IsReceiptable = item.IsReceiptable,
                        CompanyCode = companyCode,
                        EmployeeId = empId,
                        Luser = username,
                        Ldate = now,
                        Lip = ip,
                        Lmac = mac
                    }).ToList();

                    await _billChcRepository.AddRangeAsync(chcEntities);
                }

                // Insert Expense Details
                if (request.ExpenseItems != null && request.ExpenseItems.Any())
                {
                    int detailSeq = 1;
                    var detailEntities = request.ExpenseItems.Select(item => new CfBillEntryDetail
                    {
                        BillDetailsId = (detailSeq++).ToString("D4"),
                        BillNo = billNo,
                        ExpenseHeadId = item.ExpenseHeadId ?? string.Empty,
                        BillHead = item.BillHead,
                        ActualAmount = item.ConfirmAmt,
                        ExpenseBillAmount = item.BillAmt,
                        CompanyCode = companyCode,
                        EmployeeId = empId,
                        Luser = username,
                        Ldate = now,
                        Lip = ip,
                        Lmac = mac
                    }).ToList();

                    await _billDetailRepository.AddRangeAsync(detailEntities);
                }

                await _billEntryRepository.CommitTransactionAsync();

                string finalMessage = "Bill saved successfully.";

                if (isNewBill)
                {
                    decimal billAmt = request.Amount ?? 0m;
                    if (billAmt <= 0)
                    {
                        decimal chcTotal = request.ChcItems?.Sum(x => x.BillAmount ?? 0m) ?? 0m;
                        decimal expTotal = request.ExpenseItems?.Sum(x => x.BillAmt ?? 0m) ?? 0m;
                        billAmt = chcTotal + expTotal;
                    }

                    string effectiveCustomerId = !string.IsNullOrWhiteSpace(request.CustomerId)
                        ? request.CustomerId
                        : doc.CustomerId;

                    var vResult = await CreateJournalVoucherForBillAsync(
                        billNo,
                        billDate.Value,
                        doc.JobNo,
                        effectiveCustomerId,
                        doc.ExpenseTypeId,
                        billAmt,
                        companyCode,
                        userInfo);

                    if (vResult != null && vResult.Success)
                    {
                        finalMessage = $"Bill saved successfully. Journal Voucher '{vResult.Data}' created.";
                    }
                }

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = finalMessage,
                    Data = billNo
                };
            }
            catch (Exception ex)
            {
                await _billEntryRepository.RollbackTransactionAsync();
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = $"Error saving bill: {ex.Message}"
                };
            }
        }

        public async Task<CommonReturnViewModel> DeleteBillsAsync(List<string> billNos, UserInfoViewModel? userInfo)
        {
            if (billNos == null || !billNos.Any())
            {
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = "No bills selected for deletion."
                };
            }

            try
            {
                // 1. Look up any vouchers associated with these bills
                var vouchers = _voucherEntryRepo != null
                    ? await _voucherEntryRepo.All()
                        .Where(v => (v.InvoiceNo != null && billNos.Contains(v.InvoiceNo))
                                 || (v.Reference != null && billNos.Contains(v.Reference)))
                        .ToListAsync()
                    : new List<AccVoucherEntry>();

                if (_voucherPaymentRepo != null && _voucherEntryRepo != null)
                {
                    var paymentVoucherNos = await _voucherPaymentRepo.All()
                        .Where(p => p.InvoiceNo != null && billNos.Contains(p.InvoiceNo))
                        .Select(p => p.VoucherNo)
                        .Distinct()
                        .ToListAsync();

                    if (paymentVoucherNos.Any())
                    {
                        var existingVoucherNos = vouchers.Select(v => v.VoucherNo).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var missingNos = paymentVoucherNos.Where(n => !string.IsNullOrEmpty(n) && !existingVoucherNos.Contains(n)).ToList();
                        if (missingNos.Any())
                        {
                            var extraVouchers = await _voucherEntryRepo.All()
                                .Where(v => missingNos.Contains(v.VoucherNo))
                                .ToListAsync();
                            vouchers.AddRange(extraVouchers);
                        }
                    }
                }

                // 2. Guard: If associated voucher is approved (IsApproved != "N"), block deletion
                var approvedVouchers = vouchers
                    .Where(v => !string.Equals(v.IsApproved, "N", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (approvedVouchers.Any())
                {
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = "Cannot delete: the associated voucher has already been approved."
                    };
                }

                // 3. Dependency check across external tables (ignoring child detail tables and associated voucher tables deleted in this transaction)
                var ignoreTables = new List<string>
                {
                    "CF_BillEntryDetails",
                    "CF_BillEntryDetails_CHCHead",
                    "Acc_VoucherEntry",
                    "Acc_VoucherEntryDetails",
                    "Acc_VoucherInvoicePaymentReceived"
                };

                var dependencyCheck = await _billEntryRepository.CheckDependenciesAsync("BillNo", billNos, ignoreTables: ignoreTables);
                if (!dependencyCheck.CanDelete)
                {
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = dependencyCheck.Message
                    };
                }

                // 4. Begin single atomic transaction
                await _billEntryRepository.BeginTransactionAsync();

                // 4a. Delete associated vouchers and voucher details with audit (where IsApproved == "N")
                if (vouchers.Any())
                {
                    var voucherCodes = vouchers.Select(v => v.VoucherEntryCodeNo).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
                    var voucherNos = vouchers.Select(v => v.VoucherNo).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();

                    // Delete Voucher Details with audit
                    if (_voucherDetailRepo != null && voucherCodes.Any())
                    {
                        var vDetails = await _voucherDetailRepo.All()
                            .Where(d => voucherCodes.Contains(d.VoucherEntryCodeNo))
                            .ToListAsync();
                        if (vDetails.Any())
                        {
                            var detailKeys = vDetails.Select(d => d.AutoId.ToString()).ToList();
                            await _voucherDetailRepo.DeleteWithAuditAsync(detailKeys, keyColumnName: "AutoId", skipDependencyCheck: true);
                        }
                    }

                    // Delete Voucher Invoice Payment Received links
                    if (_voucherPaymentRepo != null)
                    {
                        var vPayments = await _voucherPaymentRepo.All()
                            .Where(p => (p.VoucherNo != null && voucherNos.Contains(p.VoucherNo))
                                     || (p.InvoiceNo != null && billNos.Contains(p.InvoiceNo)))
                            .ToListAsync();
                        if (vPayments.Any())
                        {
                            var paymentKeys = vPayments.Select(p => p.AutoId.ToString()).ToList();
                            await _voucherPaymentRepo.DeleteWithAuditAsync(paymentKeys, keyColumnName: "AutoId", skipDependencyCheck: true);
                        }
                    }

                    // Delete Voucher Entry headers with audit
                    if (_voucherEntryRepo != null)
                    {
                        var vKeys = vouchers.Select(v => v.AutoId.ToString()).ToList();
                        await _voucherEntryRepo.DeleteWithAuditAsync(vKeys, keyColumnName: "AutoId", skipDependencyCheck: true);
                    }
                }

                // 4b. Delete child CHC records and audit (skip referential check on surrogate key Tc)
                var childChcs = await _billChcRepository.All()
                    .Where(c => billNos.Contains(c.BillNo))
                    .ToListAsync();
                if (childChcs.Any())
                {
                    var chcKeys = childChcs.Select(c => c.Tc.ToString()).ToList();
                    await _billChcRepository.DeleteWithAuditAsync(chcKeys, keyColumnName: "Tc", skipDependencyCheck: true);
                }

                // 4c. Delete child details records and audit (skip referential check on surrogate key Tc)
                var childDetails = await _billDetailRepository.All()
                    .Where(d => billNos.Contains(d.BillNo))
                    .ToListAsync();
                if (childDetails.Any())
                {
                    var detailKeys = childDetails.Select(d => d.Tc.ToString()).ToList();
                    await _billDetailRepository.DeleteWithAuditAsync(detailKeys, keyColumnName: "Tc", skipDependencyCheck: true);
                }

                // 4d. Delete parent bills and audit
                var result = await _billEntryRepository.DeleteWithAuditAsync(
                    ids: billNos,
                    keyColumnName: "BillNo",
                    ignoreTables: ignoreTables,
                    skipDependencyCheck: true);

                if (!result.Success)
                {
                    try { await _billEntryRepository.RollbackTransactionAsync(); } catch { }
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = result.Message
                    };
                }

                await _billEntryRepository.CommitTransactionAsync();

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = $"{billNos.Count} bill(s) deleted successfully."
                };
            }
            catch (Exception ex)
            {
                try { await _billEntryRepository.RollbackTransactionAsync(); } catch { }
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = $"Error deleting bills: {ex.Message}"
                };
            }
        }

        public async Task<byte[]> GenerateBillPdfAsync(string billNo)
        {
            if (string.IsNullOrWhiteSpace(billNo))
                return Array.Empty<byte>();

            var bill = await _billEntryRepository.All().AsNoTracking()
                .FirstOrDefaultAsync(b => b.BillNo == billNo);

            if (bill == null)
                return Array.Empty<byte>();

            GCTL.Data.Models.SepDocumentation? doc = null;
            if (!string.IsNullOrEmpty(bill.JobNo))
            {
                doc = await _sepDocumentationRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(d => d.JobNo == bill.JobNo);
            }

            string customerCode = bill.CustomerId ?? doc?.CustomerId ?? string.Empty;
            SalesCustomer? customer = null;
            if (!string.IsNullOrEmpty(customerCode))
            {
                customer = await _customerRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(c => c.CustomerCode == customerCode || c.CustomerId == customerCode);
            }

            // Units lookup
            Dictionary<string, string> unitDict = new();
            if (_unitRepository != null)
            {
                var units = await _unitRepository.All().AsNoTracking().ToListAsync();
                unitDict = units.ToDictionary(u => u.UnitTypId, u => u.UnitTypeName ?? u.ShortName ?? u.UnitTypId);
            }

            // Currency lookup
            Dictionary<string, string> currDict = new();
            if (_currencyRepository != null)
            {
                var currs = await _currencyRepository.All().AsNoTracking().ToListAsync();
                currDict = currs.ToDictionary(c => c.CurrencyId, c => c.ShortName ?? c.CurrencyName ?? c.CurrencyId);
            }

            // Port lookup
            Dictionary<string, string> portDict = new();
            if (_portNameRepository != null)
            {
                var ports = await _portNameRepository.All().AsNoTracking().ToListAsync();
                portDict = ports.ToDictionary(p => p.PortNameId, p => p.PortName ?? p.ShortName ?? p.PortNameId);
            }

            // Customer Name & Address
            string custName = customer?.CustomerName ?? bill.CustomerId ?? doc?.CustomerId ?? string.Empty;
            string custAddress = bill.Address ?? customer?.CustomerAddress ?? doc?.CustomerAddress ?? string.Empty;

            // Formatted units
            string qUnitId = bill.QunitTypeId ?? doc?.Unit1 ?? string.Empty;
            string qUnitName = unitDict.TryGetValue(qUnitId, out var qun) ? qun : qUnitId;
            decimal? qty = bill.Quantity ?? doc?.Quntity1;
            string qtyStr = qty.HasValue ? $"{qty.Value:0.00} {qUnitName}".Trim() : string.Empty;

            string packUnitId = doc?.PackingUnitType ?? string.Empty;
            string packUnitName = unitDict.TryGetValue(packUnitId, out var pun) ? pun : packUnitId;
            decimal? packQty = doc?.PackingQuantity;
            string packQtyStr = packQty.HasValue ? $"{packQty.Value:0.00} {packUnitName}".Trim() : "0.00";

            string wUnitId = bill.WunitTypeId ?? doc?.Unit2 ?? string.Empty;
            string wUnitName = unitDict.TryGetValue(wUnitId, out var wun) ? wun : wUnitId;
            decimal? weight = bill.DocWeight ?? doc?.Quntity2;
            string weightStr = weight.HasValue ? $"{weight.Value:0.00} {wUnitName}".Trim() : string.Empty;

            // Currency name
            string currId = bill.InvoiceCurrencyId ?? doc?.InvoiceCurrencyId ?? "USD";
            string currName = currDict.TryGetValue(currId, out var cn) ? cn : currId;

            // Destination
            string destId = bill.Destination ?? string.Empty;
            string destName = portDict.TryGetValue(destId, out var dn) ? dn : destId;

            // Query CHC items
            var chcItems = await _billChcRepository.All().AsNoTracking()
                .Where(c => c.BillNo == billNo)
                .ToListAsync();

            // Query Detail items
            var detailItems = await _billDetailRepository.All().AsNoTracking()
                .Where(d => d.BillNo == billNo)
                .ToListAsync();

            var heads = await _expHeadRepository.All().AsNoTracking().ToListAsync();
            var headDict = heads.ToDictionary(h => h.ExpenseHeadId, h => h);

            // Categorize items
            var receiptableList = new List<JobBillPrintChargeItem>();
            var nonReceiptableList = new List<JobBillPrintChargeItem>();
            var transportList = new List<JobBillPrintChargeItem>();
            var agencyList = new List<JobBillPrintChargeItem>();

            decimal? commPercent = bill.OnInvoiceValue ?? doc?.CommOnInvoiceValue;
            string percentSuffix = (commPercent.HasValue && commPercent.Value > 0)
                ? $" ({commPercent.Value:0.##}%)"
                : string.Empty;

            // Process CHC items
            foreach (var chc in chcItems)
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

            // Process Detail items
            foreach (var det in detailItems)
            {
                var head = det.BillHead ?? string.Empty;
                decimal amt = det.ExpenseBillAmount ?? det.ActualAmount ?? 0m;
                if (amt == 0 && string.IsNullOrWhiteSpace(head)) continue;

                headDict.TryGetValue(det.ExpenseHeadId ?? string.Empty, out var eh);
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

            // If Agency Commission was set on the bill and not already listed
            decimal agComm = bill.MinimumAgencyCommission ?? 0m;
            if (agComm > 0 && !agencyList.Any())
            {
                agencyList.Add(new JobBillPrintChargeItem { Particulars = $"Agency Commission{percentSuffix}", Amount = agComm });
            }

            decimal recSub = receiptableList.Sum(x => x.Amount);
            decimal nonRecSub = nonReceiptableList.Sum(x => x.Amount);
            decimal transSub = transportList.Sum(x => x.Amount);
            decimal agencySub = agencyList.Sum(x => x.Amount);

            decimal grandTotal = bill.BillAmount ?? (recSub + nonRecSub + transSub + agencySub);
            decimal deductions = bill.SpecialDiscount ?? 0m;
            decimal netDue = grandTotal - deductions;

            var printModel = new JobBillPrintVM
            {
                BillNo = bill.BillNo ?? string.Empty,
                BillDate = bill.BillDate.HasValue ? bill.BillDate.Value.ToString("dd/MM/yyyy") : string.Empty,
                JobNo = bill.JobNo ?? (doc?.JobNo ?? string.Empty),
                CustomerName = custName,
                CustomerAddress = custAddress,
                MaterialDescription = bill.MaterialDescription ?? (doc?.MaterialDescription ?? string.Empty),
                Quantity = qtyStr,
                PackingQuantity = packQtyStr,
                BlNo = bill.Blno ?? (doc?.BillNo ?? string.Empty),
                BlDate = bill.Bldate.HasValue ? bill.Bldate.Value.ToString("dd/MM/yyyy") : (doc?.Bldate.HasValue == true ? doc.Bldate.Value.ToString("dd/MM/yyyy") : string.Empty),
                BeNo = bill.Beno ?? (doc?.Beno ?? string.Empty),
                BeDate = bill.Bedate.HasValue ? bill.Bedate.Value.ToString("dd/MM/yyyy") : (doc?.Bedate.HasValue == true ? doc.Bedate.Value.ToString("dd/MM/yyyy") : string.Empty),
                Weight = weightStr,
                InvoiceNo = bill.Invno ?? (doc?.InvoiceNo ?? string.Empty),
                InvoiceDate = bill.Invdate.HasValue ? bill.Invdate.Value.ToString("dd/MM/yyyy") : (doc?.InvoiceDate.HasValue == true ? doc.InvoiceDate.Value.ToString("dd/MM/yyyy") : string.Empty),
                ExpNo = doc?.ExpNo ?? string.Empty,
                ExpDate = doc?.ExpDate.HasValue == true ? doc.ExpDate.Value.ToString("dd/MM/yyyy") : string.Empty,
                HawbNo = doc?.Hawb ?? string.Empty,
                Destination = destName,
                DocRecvDate = bill.DocRecvDate.HasValue ? bill.DocRecvDate.Value.ToString("dd/MM/yyyy") : (doc?.DocReceivedDate.HasValue == true ? doc.DocReceivedDate.Value.ToString("dd/MM/yyyy") : string.Empty),
                ArrivalDate = bill.ArrivalDate.HasValue ? bill.ArrivalDate.Value.ToString("dd/MM/yyyy") : (doc?.Ata.HasValue == true ? doc.Ata.Value.ToString("dd/MM/yyyy") : string.Empty),
                DeliveryDate = bill.DeliveryDate.HasValue ? bill.DeliveryDate.Value.ToString("dd/MM/yyyy") : (doc?.DateOfClearence.HasValue == true ? doc.DateOfClearence.Value.ToString("dd/MM/yyyy") : string.Empty),
                LcNo = doc?.Lcno ?? (doc?.Lcano ?? string.Empty),
                LcDate = doc?.Lcdate.HasValue == true ? doc.Lcdate.Value.ToString("dd/MM/yyyy") : string.Empty,
                Currency = currName,
                InvoiceValue = bill.InvoiceValue ?? doc?.InvoiceValue,
                AssessableValue = bill.AssessableValue ?? doc?.AssessableValue,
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
                Remarks = bill.Remarks ?? string.Empty,
                InWords = JobBillPdfGenerator.ConvertToWords(netDue)
            };

            return JobBillPdfGenerator.GeneratePdf(printModel);
        }

        #region Auto Journal Voucher Creation for New Bill
        private async Task<CommonReturnViewModel?> CreateJournalVoucherForBillAsync(
            string billNo,
            DateTime billDate,
            string jobNo,
            string customerId,
            string expenseTypeId,
            decimal billAmount,
            string companyCode,
            UserInfoViewModel? userInfo)
        {
            if (billAmount <= 0) return null;

            try
            {
                // 1. Resolve Customer Account (Debit)
                string? customerAccCode = null;
                string? customerName = null;
                string? rawCustomerName = null;

                if (!string.IsNullOrWhiteSpace(customerId))
                {
                    var customer = await _customerRepository.All()
                        .FirstOrDefaultAsync(c => c.CustomerId == customerId);
                    rawCustomerName = customer?.CustomerName;
                    customerName = rawCustomerName ?? customerId;

                    // Match customer in AccGeneralLedger under Trade Receivable (10200100001)
                    var custGl = await _accGeneralLedgerRepository.All()
                        .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == "10200100001"
                                               && (g.GeneralLedgerName.Contains(customerId) || g.GeneralLedgerCodeNo == customerId));

                    if (custGl == null && !string.IsNullOrWhiteSpace(customerName))
                    {
                        custGl = await _accGeneralLedgerRepository.All()
                            .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == "10200100001"
                                                   && g.GeneralLedgerName.Contains(customerName));
                    }

                    if (custGl != null)
                    {
                        customerAccCode = custGl.GeneralLedgerCodeNo;
                        customerName = custGl.GeneralLedgerName;
                    }
                }

                // Fallback customer account if specific GL was not found
                if (string.IsNullOrEmpty(customerAccCode))
                {
                    var fallbackCust = await _accGeneralLedgerRepository.All()
                        .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == "10200100001");
                    if (fallbackCust != null)
                    {
                        customerAccCode = fallbackCust.GeneralLedgerCodeNo;
                        customerName ??= fallbackCust.GeneralLedgerName;
                    }
                }

                // 2. Resolve Service Revenue Account (Credit)
                string? serviceRevenueAccCode = null;
                string? serviceRevenueName = null;
                string shipmentModeName = "Service";

                if (!string.IsNullOrWhiteSpace(expenseTypeId))
                {
                    var expType = await _shipmentModeRepository.All()
                        .FirstOrDefaultAsync(e => e.ExpenseTypeId == expenseTypeId);

                    if (expType != null)
                    {
                        if (!string.IsNullOrWhiteSpace(expType.ExpenseType))
                        {
                            shipmentModeName = expType.ExpenseType;
                        }

                        if (!string.IsNullOrWhiteSpace(expType.RevenueLedgerCodeNo))
                        {
                            serviceRevenueAccCode = expType.RevenueLedgerCodeNo.Trim();

                            var revGl = await _accGeneralLedgerRepository.All()
                                .FirstOrDefaultAsync(g => g.GeneralLedgerCodeNo == serviceRevenueAccCode);
                            serviceRevenueName = revGl?.GeneralLedgerName ?? expType.ExpenseType;
                        }
                    }
                }

                // Fallback revenue account if not mapped
                if (string.IsNullOrEmpty(serviceRevenueAccCode))
                {
                    var fallbackRev = await _accGeneralLedgerRepository.All()
                        .FirstOrDefaultAsync(g => g.GeneralLedgerCodeNo.StartsWith("401") && g.GeneralLedgerName.Contains("Revenue"));
                    if (fallbackRev != null)
                    {
                        serviceRevenueAccCode = fallbackRev.GeneralLedgerCodeNo;
                        serviceRevenueName = fallbackRev.GeneralLedgerName;
                    }
                }

                if (string.IsNullOrEmpty(customerAccCode) || string.IsNullOrEmpty(serviceRevenueAccCode))
                {
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = $"Cannot generate voucher: Missing Account Head mapping (Customer: {customerAccCode ?? "Not found"}, Revenue: {serviceRevenueAccCode ?? "Not found"})."
                    };
                }

                string fy = billDate.Year.ToString();
                string nextVoucherNo = await _voucherEntryService.GetNextVoucherNoAsync("5", fy);

                int? userId = null;
                if (int.TryParse(userInfo?.EmployeeId, out int parsedUserId))
                {
                    userId = parsedUserId;
                }

                string customerDisplayName = rawCustomerName ?? customerName ?? customerId;
                var voucherVM = new VoucherEntryVM
                {
                    VoucherType_Code = "5", // Journal Voucher (JV)
                    VoucherDate = billDate.Date,
                    VoucherNo = nextVoucherNo,
                    CompanyCode = !string.IsNullOrWhiteSpace(companyCode) ? companyCode : "001",
                    Main_CompanyCode = !string.IsNullOrWhiteSpace(companyCode) ? companyCode : "001",
                    BranchCode = "02",
                    FinancialYear = fy,
                    Narration = $"Being {shipmentModeName} provided to {customerDisplayName}. (Bill No: {billNo})",
                    InvoiceNo = billNo,
                    Reference = billNo,
                    IsApproved = "N",
                    Details = new List<VoucherEntryDetailVM>
                    {
                        new VoucherEntryDetailVM
                        {
                            AccCode = customerAccCode,
                            TrType = "Dr",
                            DebitAmount = billAmount,
                            CreditAmount = 0m,
                            Description = $"Customer: {customerName} (Bill No: {billNo})"
                        },
                        new VoucherEntryDetailVM
                        {
                            AccCode = serviceRevenueAccCode,
                            TrType = "Cr",
                            DebitAmount = 0m,
                            CreditAmount = billAmount,
                            Description = $"Revenue: {serviceRevenueName} (Bill No: {billNo})"
                        }
                    }
                };

                return await _voucherEntryService.SaveAsync(voucherVM, userId, userInfo?.IPAddress, userInfo?.MacAddress);
            }
            catch (Exception ex)
            {
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = $"Failed to create voucher for bill {billNo}: {ex.Message}"
                };
            }
        }
        #endregion
    }
}
