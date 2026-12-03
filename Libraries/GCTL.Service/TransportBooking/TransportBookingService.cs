using GCTL.Core.Data;
using GCTL.Core.ViewModels.TransportBooking;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.Service.TransportBooking
{
    public class TransportBookingService : ITransportBookingService
    {
        private readonly IGenericRepository<CfTransportBooking> _bookingRepo;
        private readonly IGenericRepository<CfTransportBookingDetail> _bookingDetailRepo;
        private readonly IGenericRepository<TempCfTransportBookingDetail> _tempDetailRepo;
        private readonly IGenericRepository<TempUpdateCfTransportBookingDetail> _tempUpdateDetailRepo;
        private readonly IGenericRepository<GCTL.Data.Models.SepDocumentation> _sepDocRepo;
        private readonly IGenericRepository<CfDeliveryPlan> _deliveryPlanRepo;
        private readonly IGenericRepository<CfDeliveryPlanDetail> _deliveryPlanDetailRepo;
        private readonly IGenericRepository<SalesCustomer> _customerRepo;
        private readonly IGenericRepository<GCTL.Data.Models.CoreServiceType> _serviceTypeRepo;
        private readonly IGenericRepository<SalesDefVehicleType> _vehicleTypeRepo;
        private readonly IGenericRepository<SalesDefVehicle> _vehicleRepo;
        private readonly IGenericRepository<CoreVendorInformation> _vendorRepo;
        private readonly IGenericRepository<VendorBranchInfo> _vendorBranchRepo;
        private readonly IGenericRepository<RmgProdDefUnitType> _unitRepo;

        public TransportBookingService(
            IGenericRepository<CfTransportBooking> bookingRepo,
            IGenericRepository<CfTransportBookingDetail> bookingDetailRepo,
            IGenericRepository<TempCfTransportBookingDetail> tempDetailRepo,
            IGenericRepository<TempUpdateCfTransportBookingDetail> tempUpdateDetailRepo,
            IGenericRepository<GCTL.Data.Models.SepDocumentation> sepDocRepo,
            IGenericRepository<CfDeliveryPlan> deliveryPlanRepo,
            IGenericRepository<CfDeliveryPlanDetail> deliveryPlanDetailRepo,
            IGenericRepository<SalesCustomer> customerRepo,
            IGenericRepository<GCTL.Data.Models.CoreServiceType> serviceTypeRepo,
            IGenericRepository<SalesDefVehicleType> vehicleTypeRepo,
            IGenericRepository<SalesDefVehicle> vehicleRepo,
            IGenericRepository<CoreVendorInformation> vendorRepo,
            IGenericRepository<VendorBranchInfo> vendorBranchRepo,
            IGenericRepository<RmgProdDefUnitType> unitRepo)
        {
            _bookingRepo = bookingRepo;
            _bookingDetailRepo = bookingDetailRepo;
            _tempDetailRepo = tempDetailRepo;
            _tempUpdateDetailRepo = tempUpdateDetailRepo;
            _sepDocRepo = sepDocRepo;
            _deliveryPlanRepo = deliveryPlanRepo;
            _deliveryPlanDetailRepo = deliveryPlanDetailRepo;
            _customerRepo = customerRepo;
            _serviceTypeRepo = serviceTypeRepo;
            _vehicleTypeRepo = vehicleTypeRepo;
            _vehicleRepo = vehicleRepo;
            _vendorRepo = vendorRepo;
            _vendorBranchRepo = vendorBranchRepo;
            _unitRepo = unitRepo;
        }

        private static DateTime? CombineDateAndTime(string? dateStr, string? timeStr)
        {
            if (string.IsNullOrWhiteSpace(dateStr)) return null;

            string[] dateFormats = { "dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy", "dd-MM-yyyy", "dd/MM/yyyy HH:mm", "dd/MM/yyyy hh:mm tt" };
            if (!DateTime.TryParseExact(dateStr.Trim(), dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var datePart))
            {
                if (!DateTime.TryParse(dateStr.Trim(), out datePart))
                    return null;
            }

            if (string.IsNullOrWhiteSpace(timeStr))
                return datePart;

            string[] timeFormats = { "hh:mm tt", "h:mm tt", "HH:mm", "H:mm", "HH:mm:ss", "hh:mm:ss tt" };
            if (DateTime.TryParseExact(timeStr.Trim(), timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var timePart))
            {
                return datePart.Date.Add(timePart.TimeOfDay);
            }
            if (TimeSpan.TryParse(timeStr.Trim(), out var ts))
            {
                return datePart.Date.Add(ts);
            }

            return datePart;
        }

        private static (string DateStr, string TimeStr) SplitDateTime(DateTime? dt)
        {
            if (!dt.HasValue) return (string.Empty, string.Empty);
            return (dt.Value.ToString("dd/MM/yyyy"), dt.Value.ToString("hh:mm:ss tt"));
        }

        public async Task<TransportBookingDashboardDto> GetDashboardStatsAsync()
        {
            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);

            var bookingsQuery = _bookingRepo.All().AsNoTracking();
            var detailsQuery = _bookingDetailRepo.All().AsNoTracking();

            var totalBookings = await bookingsQuery.CountAsync();
            var todayBookings = await bookingsQuery.CountAsync(b => b.BookingDateTime >= today && b.BookingDateTime < tomorrow);

            var totalCost = await detailsQuery.SumAsync(d => (decimal?)d.TransportCost) ?? 0m;
            var todayCost = await (
                from d in detailsQuery
                join b in bookingsQuery on d.TransportBookingId equals b.TransportBookingId
                where b.BookingDateTime >= today && b.BookingDateTime < tomorrow
                select (decimal?)d.TransportCost
            ).SumAsync() ?? 0m;

            var swiftCount = await detailsQuery.CountAsync(d => d.OwnHairTransport == "Swift");
            var hireCount = await detailsQuery.CountAsync(d => d.OwnHairTransport == "Hire");

            var pendingJobs = await _sepDocRepo.All().AsNoTracking()
                .CountAsync(j => !bookingsQuery.Any(b => b.JobNo == j.JobNo));

            return new TransportBookingDashboardDto
            {
                TodayBookings = todayBookings,
                TotalBookings = totalBookings,
                PendingJobs = pendingJobs,
                TodayTransportCost = todayCost,
                TotalTransportCost = totalCost,
                SwiftCount = swiftCount,
                HireCount = hireCount
            };
        }

        public async Task<PagedResult<TransportBookingJobListDto>> GetJobsPagedAsync(
            int page,
            int pageSize,
            string? customerId,
            string? serviceTypeId,
            DateTime? dateFrom,
            DateTime? dateTo,
            string? search,
            string? sortColumn,
            string? sortDir)
        {
            var baseQuery = _sepDocRepo.All().AsNoTracking();
            var totalCount = await baseQuery.CountAsync();

            bool hasFilter = false;
            var query = baseQuery;

            if (!string.IsNullOrWhiteSpace(customerId))
            {
                hasFilter = true;
                query = query.Where(d => d.CustomerId == customerId);
            }

            if (!string.IsNullOrWhiteSpace(serviceTypeId))
            {
                hasFilter = true;
                query = query.Where(d => d.ExpenseTypeId == serviceTypeId);
            }

            if (dateFrom.HasValue)
            {
                hasFilter = true;
                var fromDate = dateFrom.Value.Date;
                query = query.Where(d => d.Date >= fromDate);
            }

            if (dateTo.HasValue)
            {
                hasFilter = true;
                var endOfDay = dateTo.Value.Date.AddDays(1);
                query = query.Where(d => d.Date < endOfDay);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                hasFilter = true;
                var s = search.Trim();
                var matchingCustIds = await _customerRepo.All().AsNoTracking()
                    .Where(c => c.CustomerName != null && c.CustomerName.Contains(s))
                    .Select(c => c.CustomerId)
                    .ToListAsync();

                var matchingStIds = await _serviceTypeRepo.All().AsNoTracking()
                    .Where(st => st.ServiceTypeName != null && st.ServiceTypeName.Contains(s))
                    .Select(st => st.ServiceTypeId)
                    .ToListAsync();

                query = query.Where(d =>
                    (d.JobNo != null && d.JobNo.Contains(s)) ||
                    (d.ConsoleNo != null && d.ConsoleNo.Contains(s)) ||
                    (d.CustomerId != null && matchingCustIds.Contains(d.CustomerId)) ||
                    (d.ExpenseTypeId != null && matchingStIds.Contains(d.ExpenseTypeId)));
            }

            var filteredCount = hasFilter ? await query.CountAsync() : totalCount;

            bool desc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);
            query = (sortColumn?.ToLower()) switch
            {
                "jobno" => desc ? query.OrderByDescending(d => d.JobNo) : query.OrderBy(d => d.JobNo),
                "consolenumber" => desc ? query.OrderByDescending(d => d.ConsoleNo) : query.OrderBy(d => d.ConsoleNo),
                _ => desc ? query.OrderByDescending(d => d.Date).ThenByDescending(d => d.Tc) : query.OrderBy(d => d.Date).ThenBy(d => d.Tc)
            };

            var pageDocs = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(d => new
                {
                    Id = (int)d.Tc,
                    JobNo = d.JobNo ?? "",
                    d.Date,
                    ConsoleNo = d.ConsoleNo ?? "",
                    CustomerId = d.CustomerId ?? "",
                    ServiceTypeId = d.ExpenseTypeId ?? ""
                })
                .ToListAsync();

            var jobNos = pageDocs.Select(x => x.JobNo).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var custIds = pageDocs.Select(x => x.CustomerId).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
            var stIds = pageDocs.Select(x => x.ServiceTypeId).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();

            var dpMap = jobNos.Any()
                ? (await _deliveryPlanRepo.All().AsNoTracking()
                    .Where(p => jobNos.Contains(p.JobNo))
                    .Select(p => new { p.JobNo, p.DeliveryDateTime, p.ConsoleNumber, p.Ofrno, p.DeliveryPlanId })
                    .ToListAsync())
                    .GroupBy(p => p.JobNo)
                    .ToDictionary(g => g.Key, g =>
                    {
                        var first = g.First();
                        return (first.DeliveryDateTime, first.ConsoleNumber, first.Ofrno, first.DeliveryPlanId);
                    })
                : new Dictionary<string, (DateTime? DeliveryDateTime, string? ConsoleNumber, string? Ofrno, string? DeliveryPlanId)>();

            var custMap = custIds.Any()
                ? await _customerRepo.All().AsNoTracking()
                    .Where(c => custIds.Contains(c.CustomerId))
                    .ToDictionaryAsync(c => c.CustomerId, c => c.CustomerName ?? "")
                : new Dictionary<string, string>();

            var stMap = stIds.Any()
                ? await _serviceTypeRepo.All().AsNoTracking()
                    .Where(st => stIds.Contains(st.ServiceTypeId))
                    .ToDictionaryAsync(st => st.ServiceTypeId, st => st.ServiceTypeName ?? "")
                : new Dictionary<string, string>();

            return new PagedResult<TransportBookingJobListDto>
            {
                TotalCount = totalCount,
                FilteredCount = filteredCount,
                Data = pageDocs.Select(d =>
                {
                    bool hasDp = dpMap.TryGetValue(d.JobNo, out var dp);
                    DateTime? delDt = hasDp && dp.DeliveryDateTime.HasValue ? dp.DeliveryDateTime : d.Date;
                    string consoleNo = hasDp && !string.IsNullOrEmpty(dp.ConsoleNumber) ? dp.ConsoleNumber : d.ConsoleNo;
                    custMap.TryGetValue(d.CustomerId, out var custName);
                    stMap.TryGetValue(d.ServiceTypeId, out var stName);

                    return new TransportBookingJobListDto
                    {
                        Id = d.Id,
                        JobNo = d.JobNo,
                        DeliveryDateTime = delDt,
                        DeliveryDateTimeFormatted = delDt.HasValue ? delDt.Value.ToString("dd/MM/yyyy") : "",
                        ConsoleNumber = consoleNo,
                        CustomerId = d.CustomerId,
                        CustomerName = custName ?? "",
                        ServiceTypeId = d.ServiceTypeId,
                        ServiceTypeName = stName ?? "",
                        Ofrno = hasDp ? (dp.Ofrno ?? "") : "",
                        DeliveryPlanId = hasDp ? (dp.DeliveryPlanId ?? "") : ""
                    };
                }).ToList()
            };
        }

        public async Task<TransportBookingJobDetailDto?> GetJobDetailsAsync(string jobNo)
        {
            if (string.IsNullOrWhiteSpace(jobNo)) return null;

            var doc = await _sepDocRepo.All().AsNoTracking()
                .FirstOrDefaultAsync(d => d.JobNo == jobNo);
            if (doc == null) return null;

            var dp = await _deliveryPlanRepo.All().AsNoTracking()
                .FirstOrDefaultAsync(p => p.JobNo == jobNo);

            var dpDetails = dp != null
                ? await _deliveryPlanDetailRepo.All().AsNoTracking()
                    .Where(d => d.DeliveryPlanId == dp.DeliveryPlanId)
                    .ToListAsync()
                : new List<CfDeliveryPlanDetail>();

            var customer = !string.IsNullOrEmpty(doc.CustomerId)
                ? await _customerRepo.All().AsNoTracking().FirstOrDefaultAsync(c => c.CustomerId == doc.CustomerId)
                : null;

            var serviceType = !string.IsNullOrEmpty(doc.ExpenseTypeId)
                ? await _serviceTypeRepo.All().AsNoTracking().FirstOrDefaultAsync(s => s.ServiceTypeId == doc.ExpenseTypeId)
                : null;

            return new TransportBookingJobDetailDto
            {
                JobNo = doc.JobNo ?? "",
                JobDateFormatted = doc.Date.HasValue ? doc.Date.Value.ToString("dd/MM/yyyy") : "",
                CustomerId = doc.CustomerId ?? "",
                CustomerName = customer?.CustomerName ?? "",
                CustomerAddress = !string.IsNullOrWhiteSpace(doc.CustomerAddress) ? doc.CustomerAddress : (customer?.CustomerAddress ?? ""),
                DeliveryDateTimeFormatted = dp?.DeliveryDateTime.HasValue == true
                    ? dp.DeliveryDateTime.Value.ToString("dd/MM/yyyy hh:mm tt")
                    : (doc.Date.HasValue ? doc.Date.Value.ToString("dd/MM/yyyy") : ""),
                ServiceTypeId = doc.ExpenseTypeId ?? "",
                ServiceTypeName = serviceType?.ServiceTypeName ?? "",
                Quantity = doc.Quntity1,
                Unit1 = doc.Unit1 ?? "",
                Weight = doc.Quntity2,
                Unit2 = doc.Unit2 ?? "",
                ConsoleNumber = !string.IsNullOrEmpty(dp?.ConsoleNumber) ? dp.ConsoleNumber : (doc.ConsoleNo ?? ""),
                Remarks = !string.IsNullOrEmpty(dp?.Remarks) ? dp.Remarks : (doc.Remarks ?? ""),
                Ofrno = dp?.Ofrno ?? "",
                DeliveryPlanId = dp?.DeliveryPlanId ?? "",
                PlaceOfLoadingId = doc.PlaceOfLoadingId ?? "",
                DeliveryLocationCode = doc.DeliveryLocationCode ?? "",
                NumberOfTransport = dpDetails.Sum(x => x.NumberOfTransport ?? 0),
                VehicleTypeId = dpDetails.FirstOrDefault()?.VehicleTypeId ?? ""
            };
        }

        public async Task<string> GetNextBookingNoAsync()
        {
            var lastId = await _bookingRepo.All().AsNoTracking()
                .OrderByDescending(x => x.Tc)
                .Select(x => x.TransportBookingId)
                .FirstOrDefaultAsync();

            if (!string.IsNullOrWhiteSpace(lastId) && int.TryParse(lastId, out int num))
            {
                return (num + 1).ToString("D5");
            }

            var count = await _bookingRepo.All().AsNoTracking().CountAsync();
            return (count + 1).ToString("D5");
        }

        public async Task<List<TransportBookingDetailItemDto>> GetTempDetailsAsync(string employeeId, bool isEdit)
        {
            var vehicleTypes = await _vehicleTypeRepo.All().AsNoTracking().ToDictionaryAsync(x => x.VehicleTypeId, x => x.VehicleType ?? "");
            var vendors = await _vendorRepo.All().AsNoTracking().ToDictionaryAsync(x => x.VendorId, x => x.Name ?? "");
            var branches = await _vendorBranchRepo.All().AsNoTracking().ToDictionaryAsync(x => x.VendorBranchId, x => x.LocationAddress ?? "");
            var units = await _unitRepo.All().AsNoTracking().ToDictionaryAsync(x => x.UnitTypId, x => x.UnitTypeName ?? "");

            if (isEdit)
            {
                var rows = await _tempUpdateDetailRepo.All().AsNoTracking()
                    .Where(x => x.EmployeeId == employeeId)
                    .OrderBy(x => x.Tc)
                    .ToListAsync();

                return rows.Select(r => MapDetailToDto(
                    r.Tc, r.TransportBookingDetailsId, r.TransportBookingId,
                    r.Quntity1, r.Unit1, r.Quntity2, r.Unit2,
                    r.VehicleTypeId, r.OwnHairTransport, r.VehicleNo,
                    r.VendorId, r.VendorBranchId, r.DriverName, r.DriverPhone,
                    r.TransportCost, r.Miscellaneous, r.Demurrage, r.AdvancedPayment,
                    r.LpdemuRate, r.UnlPdemuRate, r.LpstorageRate, r.UnlPstorageRate,
                    r.OverWeight, r.OverWeightUnitTypeId, r.OwunitCost, r.OwunitCostUnitTypeId,
                    r.LpdemuNoDays, r.ChallanNo, r.ChallanDateTime, r.ChallanInfo,
                    r.JobNo, r.CustomerId, r.Ofrno, r.DeliveryPlanId, r.ConsoleNumber,
                    r.TransArriDt, r.LoadingDt, r.DepDt, r.DelPointArriDt, r.DelUnloadingDt, r.DelDepDt,
                    vehicleTypes, vendors, branches, units)).ToList();
            }
            else
            {
                var rows = await _tempDetailRepo.All().AsNoTracking()
                    .Where(x => x.EmployeeId == employeeId)
                    .OrderBy(x => x.Tc)
                    .ToListAsync();

                return rows.Select(r => MapDetailToDto(
                    r.Tc, r.TransportBookingDetailsId, r.TransportBookingId,
                    r.Quntity1, r.Unit1, r.Quntity2, r.Unit2,
                    r.VehicleTypeId, r.OwnHairTransport, r.VehicleNo,
                    r.VendorId, r.VendorBranchId, r.DriverName, r.DriverPhone,
                    r.TransportCost, r.Miscellaneous, r.Demurrage, r.AdvancedPayment,
                    r.LpdemuRate, r.UnlPdemuRate, r.LpstorageRate, r.UnlPstorageRate,
                    r.OverWeight, r.OverWeightUnitTypeId, r.OwunitCost, r.OwunitCostUnitTypeId,
                    r.LpdemuNoDays, r.ChallanNo, r.ChallanDateTime, r.ChallanInfo,
                    r.JobNo, r.CustomerId, r.Ofrno, r.DeliveryPlanId, r.ConsoleNumber,
                    r.TransArriDt, r.LoadingDt, r.DepDt, r.DelPointArriDt, r.DelUnloadingDt, r.DelDepDt,
                    vehicleTypes, vendors, branches, units)).ToList();
            }
        }

        private static TransportBookingDetailItemDto MapDetailToDto(
            decimal tc, string detailsId, string bookingId,
            decimal? qty1, string? unit1, decimal? qty2, string? unit2,
            string? vehicleTypeId, string? ownHire, string? vehicleNo,
            string? vendorId, string? branchId, string? driverName, string? driverPhone,
            decimal transportCost, decimal? misc, decimal? demurrage, decimal advance,
            decimal lpDemuRate, decimal unlDemuRate, decimal lpStorRate, decimal unlStorRate,
            decimal overWeight, string? owUnit, decimal owUnitCost, string? owCostUnit,
            string? days, string? challanNo, DateTime? challanDt, string? challanInfo,
            string? jobNo, string? customerId, string? ofrno, string? deliveryPlanId, string? consoleNo,
            DateTime? transArri, DateTime? loading, DateTime? dep, DateTime? delPointArri, DateTime? delUnload, DateTime? delDep,
            Dictionary<string, string> vehicleTypes, Dictionary<string, string> vendors,
            Dictionary<string, string> branches, Dictionary<string, string> units)
        {
            var (cDate, cTime) = SplitDateTime(challanDt);
            return new TransportBookingDetailItemDto
            {
                Tc = tc,
                TransportBookingDetailsId = detailsId ?? "",
                TransportBookingId = bookingId ?? "",
                Quntity1 = qty1,
                Unit1 = unit1 ?? "",
                Unit1Name = !string.IsNullOrEmpty(unit1) && units.TryGetValue(unit1, out var u1) ? u1 : "",
                Quntity2 = qty2,
                Unit2 = unit2 ?? "",
                Unit2Name = !string.IsNullOrEmpty(unit2) && units.TryGetValue(unit2, out var u2) ? u2 : "",
                VehicleTypeId = vehicleTypeId ?? "",
                VehicleTypeName = !string.IsNullOrEmpty(vehicleTypeId) && vehicleTypes.TryGetValue(vehicleTypeId, out var vt) ? vt : "",
                OwnHairTransport = ownHire ?? "Swift",
                VehicleNo = vehicleNo ?? "",
                VendorId = vendorId ?? "",
                VendorName = !string.IsNullOrEmpty(vendorId) && vendors.TryGetValue(vendorId, out var v) ? v : "",
                VendorBranchId = branchId ?? "",
                VendorBranchName = !string.IsNullOrEmpty(branchId) && branches.TryGetValue(branchId, out var vb) ? vb : "",
                DriverName = driverName ?? "",
                DriverPhone = driverPhone ?? "",
                TransportCost = transportCost,
                Miscellaneous = misc,
                Demurrage = demurrage,
                AdvancedPayment = advance,
                LpdemuRate = lpDemuRate,
                UnlPdemuRate = unlDemuRate,
                LpstorageRate = lpStorRate,
                UnlPstorageRate = unlStorRate,
                OverWeight = overWeight,
                OverWeightUnitTypeId = owUnit ?? "",
                OwunitCost = owUnitCost,
                OwunitCostUnitTypeId = owCostUnit ?? "",
                Days = days ?? "",
                ChallanNo = challanNo ?? "",
                ChallanDate = cDate,
                ChallanTime = cTime,
                ChallanDateTimeFormatted = challanDt.HasValue ? challanDt.Value.ToString("dd/MM/yyyy hh:mm tt") : "",
                ChallanInfo = challanInfo ?? "",
                JobNo = jobNo ?? "",
                CustomerId = customerId ?? "",
                Ofrno = ofrno ?? "",
                DeliveryPlanId = deliveryPlanId ?? "",
                ConsoleNumber = consoleNo ?? "",
                TransArriDt = transArri?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                LoadingDt = loading?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                DepDt = dep?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                DelPointArriDt = delPointArri?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                DelUnloadingDt = delUnload?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                DelDepDt = delDep?.ToString("dd/MM/yyyy hh:mm tt") ?? ""
            };
        }

        public async Task<(bool Success, string Message, TransportBookingDetailItemDto? Item)> AddTempDetailAsync(
            TransportBookingDetailItemDto dto,
            string userId,
            string companyCode,
            string employeeId,
            string ip,
            string mac,
            bool isEdit)
        {
            var challanDt = CombineDateAndTime(dto.ChallanDate, dto.ChallanTime);
            var detailId = string.IsNullOrWhiteSpace(dto.TransportBookingDetailsId)
                ? Guid.NewGuid().ToString("N").Substring(0, 12).ToUpper()
                : dto.TransportBookingDetailsId;

            if (isEdit)
            {
                var entity = new TempUpdateCfTransportBookingDetail
                {
                    TransportBookingDetailsId = detailId,
                    TransportBookingId = dto.TransportBookingId ?? "",
                    VehicleTypeId = dto.VehicleTypeId ?? "",
                    VehicleNo = dto.VehicleNo ?? "",
                    VendorId = dto.VendorId ?? "",
                    VendorBranchId = dto.VendorBranchId ?? "",
                    DriverName = dto.DriverName ?? "",
                    DriverPhone = dto.DriverPhone ?? "",
                    TransportCost = dto.TransportCost,
                    AdvancedPayment = dto.AdvancedPayment,
                    ChallanNo = dto.ChallanNo ?? "",
                    ChallanDateTime = challanDt,
                    ChallanInfo = dto.ChallanInfo ?? "",
                    JobNo = dto.JobNo ?? "",
                    CustomerId = dto.CustomerId ?? "",
                    Ofrno = dto.Ofrno ?? "",
                    DeliveryPlanId = dto.DeliveryPlanId ?? "",
                    Demurrage = dto.Demurrage ?? 0m,
                    Miscellaneous = dto.Miscellaneous ?? 0m,
                    OwnHairTransport = dto.OwnHairTransport ?? "Swift",
                    LpdemuRate = dto.LpdemuRate,
                    LpdemuNoDays = dto.Days ?? "0",
                    UnlPdemuRate = dto.UnlPdemuRate,
                    UnlPdemuNoDays = dto.Days ?? "0",
                    LpstorageRate = dto.LpstorageRate,
                    LpstorageNoDays = dto.Days ?? "0",
                    UnlPstorageRate = dto.UnlPstorageRate,
                    UnlPstorageNoDays = dto.Days ?? "0",
                    OverWeight = dto.OverWeight,
                    OverWeightUnitTypeId = dto.OverWeightUnitTypeId ?? "",
                    OwunitCost = dto.OwunitCost,
                    OwunitCostUnitTypeId = dto.OwunitCostUnitTypeId ?? "",
                    ConsoleNumber = dto.ConsoleNumber ?? "",
                    Quntity1 = dto.Quntity1,
                    Unit1 = dto.Unit1 ?? "",
                    Quntity2 = dto.Quntity2,
                    Unit2 = dto.Unit2 ?? "",
                    Luser = userId,
                    Ldate = DateTime.Now,
                    Lip = ip ?? "",
                    Lmac = mac ?? "",
                    CompanyCode = companyCode,
                    EmployeeId = employeeId
                };
                await _tempUpdateDetailRepo.AddAsync(entity);
                dto.Tc = entity.Tc;
            }
            else
            {
                var entity = new TempCfTransportBookingDetail
                {
                    TransportBookingDetailsId = detailId,
                    TransportBookingId = dto.TransportBookingId ?? "",
                    VehicleTypeId = dto.VehicleTypeId ?? "",
                    VehicleNo = dto.VehicleNo ?? "",
                    VendorId = dto.VendorId ?? "",
                    VendorBranchId = dto.VendorBranchId ?? "",
                    DriverName = dto.DriverName ?? "",
                    DriverPhone = dto.DriverPhone ?? "",
                    TransportCost = dto.TransportCost,
                    AdvancedPayment = dto.AdvancedPayment,
                    ChallanNo = dto.ChallanNo ?? "",
                    ChallanDateTime = challanDt,
                    ChallanInfo = dto.ChallanInfo ?? "",
                    JobNo = dto.JobNo ?? "",
                    CustomerId = dto.CustomerId ?? "",
                    Ofrno = dto.Ofrno ?? "",
                    DeliveryPlanId = dto.DeliveryPlanId ?? "",
                    Demurrage = dto.Demurrage ?? 0m,
                    Miscellaneous = dto.Miscellaneous ?? 0m,
                    OwnHairTransport = dto.OwnHairTransport ?? "Swift",
                    LpdemuRate = dto.LpdemuRate,
                    LpdemuNoDays = dto.Days ?? "0",
                    UnlPdemuRate = dto.UnlPdemuRate,
                    UnlPdemuNoDays = dto.Days ?? "0",
                    LpstorageRate = dto.LpstorageRate,
                    LpstorageNoDays = dto.Days ?? "0",
                    UnlPstorageRate = dto.UnlPstorageRate,
                    UnlPstorageNoDays = dto.Days ?? "0",
                    OverWeight = dto.OverWeight,
                    OverWeightUnitTypeId = dto.OverWeightUnitTypeId ?? "",
                    OwunitCost = dto.OwunitCost,
                    OwunitCostUnitTypeId = dto.OwunitCostUnitTypeId ?? "",
                    ConsoleNumber = dto.ConsoleNumber ?? "",
                    Quntity1 = dto.Quntity1,
                    Unit1 = dto.Unit1 ?? "",
                    Quntity2 = dto.Quntity2,
                    Unit2 = dto.Unit2 ?? "",
                    Luser = userId,
                    Ldate = DateTime.Now,
                    Lip = ip ?? "",
                    Lmac = mac ?? "",
                    CompanyCode = companyCode,
                    EmployeeId = employeeId
                };
                await _tempDetailRepo.AddAsync(entity);
                dto.Tc = entity.Tc;
            }

            return (true, "Added to transport list.", dto);
        }

        public async Task<(bool Success, string Message)> UpdateTempDetailAsync(
            decimal tc,
            TransportBookingDetailItemDto dto,
            string userId,
            bool isEdit)
        {
            var challanDt = CombineDateAndTime(dto.ChallanDate, dto.ChallanTime);
            if (isEdit)
            {
                var entity = await _tempUpdateDetailRepo.All().FirstOrDefaultAsync(x => x.Tc == tc);
                if (entity == null) return (false, "Item not found.");

                entity.VehicleTypeId = dto.VehicleTypeId ?? "";
                entity.VehicleNo = dto.VehicleNo ?? "";
                entity.VendorId = dto.VendorId ?? "";
                entity.VendorBranchId = dto.VendorBranchId ?? "";
                entity.DriverName = dto.DriverName ?? "";
                entity.DriverPhone = dto.DriverPhone ?? "";
                entity.TransportCost = dto.TransportCost;
                entity.AdvancedPayment = dto.AdvancedPayment;
                entity.ChallanNo = dto.ChallanNo ?? "";
                entity.ChallanDateTime = challanDt;
                entity.ChallanInfo = dto.ChallanInfo ?? "";
                entity.Demurrage = dto.Demurrage ?? 0m;
                entity.Miscellaneous = dto.Miscellaneous ?? 0m;
                entity.OwnHairTransport = dto.OwnHairTransport ?? "Swift";
                entity.LpdemuRate = dto.LpdemuRate;
                entity.LpdemuNoDays = dto.Days ?? "0";
                entity.UnlPdemuRate = dto.UnlPdemuRate;
                entity.UnlPdemuNoDays = dto.Days ?? "0";
                entity.LpstorageRate = dto.LpstorageRate;
                entity.LpstorageNoDays = dto.Days ?? "0";
                entity.UnlPstorageRate = dto.UnlPstorageRate;
                entity.UnlPstorageNoDays = dto.Days ?? "0";
                entity.OverWeight = dto.OverWeight;
                entity.OverWeightUnitTypeId = dto.OverWeightUnitTypeId ?? "";
                entity.OwunitCost = dto.OwunitCost;
                entity.OwunitCostUnitTypeId = dto.OwunitCostUnitTypeId ?? "";
                entity.Quntity1 = dto.Quntity1;
                entity.Unit1 = dto.Unit1 ?? "";
                entity.Quntity2 = dto.Quntity2;
                entity.Unit2 = dto.Unit2 ?? "";
                entity.ModifyDate = DateTime.Now;
                await _tempUpdateDetailRepo.UpdateAsync(entity);
            }
            else
            {
                var entity = await _tempDetailRepo.All().FirstOrDefaultAsync(x => x.Tc == tc);
                if (entity == null) return (false, "Item not found.");

                entity.VehicleTypeId = dto.VehicleTypeId ?? "";
                entity.VehicleNo = dto.VehicleNo ?? "";
                entity.VendorId = dto.VendorId ?? "";
                entity.VendorBranchId = dto.VendorBranchId ?? "";
                entity.DriverName = dto.DriverName ?? "";
                entity.DriverPhone = dto.DriverPhone ?? "";
                entity.TransportCost = dto.TransportCost;
                entity.AdvancedPayment = dto.AdvancedPayment;
                entity.ChallanNo = dto.ChallanNo ?? "";
                entity.ChallanDateTime = challanDt;
                entity.ChallanInfo = dto.ChallanInfo ?? "";
                entity.Demurrage = dto.Demurrage ?? 0m;
                entity.Miscellaneous = dto.Miscellaneous ?? 0m;
                entity.OwnHairTransport = dto.OwnHairTransport ?? "Swift";
                entity.LpdemuRate = dto.LpdemuRate;
                entity.LpdemuNoDays = dto.Days ?? "0";
                entity.UnlPdemuRate = dto.UnlPdemuRate;
                entity.UnlPdemuNoDays = dto.Days ?? "0";
                entity.LpstorageRate = dto.LpstorageRate;
                entity.LpstorageNoDays = dto.Days ?? "0";
                entity.UnlPstorageRate = dto.UnlPstorageRate;
                entity.UnlPstorageNoDays = dto.Days ?? "0";
                entity.OverWeight = dto.OverWeight;
                entity.OverWeightUnitTypeId = dto.OverWeightUnitTypeId ?? "";
                entity.OwunitCost = dto.OwunitCost;
                entity.OwunitCostUnitTypeId = dto.OwunitCostUnitTypeId ?? "";
                entity.Quntity1 = dto.Quntity1;
                entity.Unit1 = dto.Unit1 ?? "";
                entity.Quntity2 = dto.Quntity2;
                entity.Unit2 = dto.Unit2 ?? "";
                entity.ModifyDate = DateTime.Now;
                await _tempDetailRepo.UpdateAsync(entity);
            }

            return (true, "Updated transport item.");
        }

        public async Task<(bool Success, string Message)> DeleteTempDetailAsync(decimal tc, bool isEdit)
        {
            if (isEdit)
            {
                var entity = await _tempUpdateDetailRepo.All().FirstOrDefaultAsync(x => x.Tc == tc);
                if (entity != null) await _tempUpdateDetailRepo.DeleteAsync(entity);
            }
            else
            {
                var entity = await _tempDetailRepo.All().FirstOrDefaultAsync(x => x.Tc == tc);
                if (entity != null) await _tempDetailRepo.DeleteAsync(entity);
            }
            return (true, "Removed item.");
        }

        public async Task ClearTempDetailsAsync(string employeeId, bool isEdit)
        {
            if (isEdit)
            {
                var items = await _tempUpdateDetailRepo.All().Where(x => x.EmployeeId == employeeId).ToListAsync();
                if (items.Any()) await _tempUpdateDetailRepo.DeleteRangeAsync(items);
            }
            else
            {
                var items = await _tempDetailRepo.All().Where(x => x.EmployeeId == employeeId).ToListAsync();
                if (items.Any()) await _tempDetailRepo.DeleteRangeAsync(items);
            }
        }

        public async Task<(bool Success, string Message, string? BookingId)> SaveBookingAsync(
            TransportBookingSaveRequest req,
            string userId,
            string companyCode,
            string employeeId,
            string ip,
            string mac)
        {
            if (string.IsNullOrWhiteSpace(req.JobNo))
                return (false, "Please select a Job from Job Entry Lists.", null);

            var bookingDt = CombineDateAndTime(req.BookingDate, req.BookingTime) ?? DateTime.Now;
            var transArri = CombineDateAndTime(req.TransArriDate, req.TransArriTime);
            var loading = CombineDateAndTime(req.LoadingDate, req.LoadingTime);
            var dep = CombineDateAndTime(req.DepDate, req.DepTime);
            var delPointArri = CombineDateAndTime(req.DelPointArriDate, req.DelPointArriTime);
            var delUnload = CombineDateAndTime(req.DelUnloadingDate, req.DelUnloadingTime);
            var delDep = CombineDateAndTime(req.DelDepDate, req.DelDepTime);

            string bookingId = string.IsNullOrWhiteSpace(req.TransportBookingId)
                ? await GetNextBookingNoAsync()
                : req.TransportBookingId.Trim();

            var existing = await _bookingRepo.All().FirstOrDefaultAsync(x => x.TransportBookingId == bookingId);

            if (existing == null)
            {
                var tempRows = await _tempDetailRepo.All().Where(x => x.EmployeeId == employeeId).ToListAsync();
                if (!tempRows.Any())
                    return (false, "Please add at least one Transport Booking Detail before saving.", null);

                var master = new CfTransportBooking
                {
                    TransportBookingId = bookingId,
                    BookingDateTime = bookingDt,
                    TransArriDt = transArri,
                    LoadingDt = loading,
                    DepDt = dep,
                    DelPointArriDt = delPointArri,
                    DelUnloadingDt = delUnload,
                    DelDepDt = delDep,
                    Remarks = req.Remarks ?? "",
                    JobNo = req.JobNo ?? "",
                    CustomerId = req.CustomerId ?? "",
                    Ofrno = req.Ofrno ?? "",
                    DeliveryPlanId = req.DeliveryPlanId ?? "",
                    ConsoleNumber = req.ConsoleNumber ?? "",
                    Luser = userId,
                    Ldate = DateTime.Now,
                    Lip = ip ?? "",
                    Lmac = mac ?? "",
                    CompanyCode = companyCode,
                    EmployeeId = employeeId
                };

                await _bookingRepo.AddAsync(master);

                var detailsToInsert = tempRows.Select(t => new CfTransportBookingDetail
                {
                    TransportBookingDetailsId = string.IsNullOrWhiteSpace(t.TransportBookingDetailsId)
                        ? Guid.NewGuid().ToString("N").Substring(0, 12).ToUpper()
                        : t.TransportBookingDetailsId,
                    TransportBookingId = bookingId,
                    VehicleTypeId = t.VehicleTypeId ?? "",
                    VehicleNo = t.VehicleNo ?? "",
                    VendorId = t.VendorId ?? "",
                    VendorBranchId = t.VendorBranchId ?? "",
                    DriverName = t.DriverName ?? "",
                    DriverPhone = t.DriverPhone ?? "",
                    TransportCost = t.TransportCost,
                    AdvancedPayment = t.AdvancedPayment,
                    ChallanNo = t.ChallanNo ?? "",
                    ChallanDateTime = t.ChallanDateTime,
                    ChallanInfo = t.ChallanInfo ?? "",
                    JobNo = req.JobNo ?? "",
                    CustomerId = req.CustomerId ?? "",
                    Ofrno = req.Ofrno ?? "",
                    DeliveryPlanId = req.DeliveryPlanId ?? "",
                    Demurrage = t.Demurrage ?? 0m,
                    Miscellaneous = t.Miscellaneous ?? 0m,
                    OwnHairTransport = t.OwnHairTransport ?? "Swift",
                    LpdemuRate = t.LpdemuRate,
                    LpdemuNoDays = t.LpdemuNoDays ?? "0",
                    UnlPdemuRate = t.UnlPdemuRate,
                    UnlPdemuNoDays = t.UnlPdemuNoDays ?? "0",
                    LpstorageRate = t.LpstorageRate,
                    LpstorageNoDays = t.LpstorageNoDays ?? "0",
                    UnlPstorageRate = t.UnlPstorageRate,
                    UnlPstorageNoDays = t.UnlPstorageNoDays ?? "0",
                    OverWeight = t.OverWeight,
                    OverWeightUnitTypeId = t.OverWeightUnitTypeId ?? "",
                    OwunitCost = t.OwunitCost,
                    OwunitCostUnitTypeId = t.OwunitCostUnitTypeId ?? "",
                    TransArriDt = transArri,
                    LoadingDt = loading,
                    DepDt = dep,
                    DelPointArriDt = delPointArri,
                    DelUnloadingDt = delUnload,
                    DelDepDt = delDep,
                    ConsoleNumber = req.ConsoleNumber ?? "",
                    Quntity1 = t.Quntity1,
                    Unit1 = t.Unit1 ?? "",
                    Quntity2 = t.Quntity2,
                    Unit2 = t.Unit2 ?? "",
                    Luser = userId,
                    Ldate = DateTime.Now,
                    Lip = ip ?? "",
                    Lmac = mac ?? "",
                    CompanyCode = companyCode,
                    EmployeeId = employeeId
                }).ToList();

                await _bookingDetailRepo.AddRangeAsync(detailsToInsert);
                await _tempDetailRepo.DeleteRangeAsync(tempRows);

                return (true, "Transport Booking saved successfully.", bookingId);
            }
            else
            {
                var tempRows = await _tempUpdateDetailRepo.All().Where(x => x.EmployeeId == employeeId).ToListAsync();
                if (!tempRows.Any())
                    return (false, "Please keep at least one Transport Booking Detail before updating.", null);

                existing.BookingDateTime = bookingDt;
                existing.TransArriDt = transArri;
                existing.LoadingDt = loading;
                existing.DepDt = dep;
                existing.DelPointArriDt = delPointArri;
                existing.DelUnloadingDt = delUnload;
                existing.DelDepDt = delDep;
                existing.Remarks = req.Remarks ?? "";
                existing.JobNo = req.JobNo ?? "";
                existing.CustomerId = req.CustomerId ?? "";
                existing.Ofrno = req.Ofrno ?? "";
                existing.DeliveryPlanId = req.DeliveryPlanId ?? "";
                existing.ConsoleNumber = req.ConsoleNumber ?? "";
                existing.ModifyDate = DateTime.Now;

                await _bookingRepo.UpdateAsync(existing);

                var oldDetails = await _bookingDetailRepo.All()
                    .Where(x => x.TransportBookingId == bookingId)
                    .ToListAsync();
                if (oldDetails.Any())
                    await _bookingDetailRepo.DeleteRangeAsync(oldDetails);

                var detailsToInsert = tempRows.Select(t => new CfTransportBookingDetail
                {
                    TransportBookingDetailsId = string.IsNullOrWhiteSpace(t.TransportBookingDetailsId)
                        ? Guid.NewGuid().ToString("N").Substring(0, 12).ToUpper()
                        : t.TransportBookingDetailsId,
                    TransportBookingId = bookingId,
                    VehicleTypeId = t.VehicleTypeId ?? "",
                    VehicleNo = t.VehicleNo ?? "",
                    VendorId = t.VendorId ?? "",
                    VendorBranchId = t.VendorBranchId ?? "",
                    DriverName = t.DriverName ?? "",
                    DriverPhone = t.DriverPhone ?? "",
                    TransportCost = t.TransportCost,
                    AdvancedPayment = t.AdvancedPayment,
                    ChallanNo = t.ChallanNo ?? "",
                    ChallanDateTime = t.ChallanDateTime,
                    ChallanInfo = t.ChallanInfo ?? "",
                    JobNo = req.JobNo ?? "",
                    CustomerId = req.CustomerId ?? "",
                    Ofrno = req.Ofrno ?? "",
                    DeliveryPlanId = req.DeliveryPlanId ?? "",
                    Demurrage = t.Demurrage ?? 0m,
                    Miscellaneous = t.Miscellaneous ?? 0m,
                    OwnHairTransport = t.OwnHairTransport ?? "Swift",
                    LpdemuRate = t.LpdemuRate,
                    LpdemuNoDays = t.LpdemuNoDays ?? "0",
                    UnlPdemuRate = t.UnlPdemuRate,
                    UnlPdemuNoDays = t.UnlPdemuNoDays ?? "0",
                    LpstorageRate = t.LpstorageRate,
                    LpstorageNoDays = t.LpstorageNoDays ?? "0",
                    UnlPstorageRate = t.UnlPstorageRate,
                    UnlPstorageNoDays = t.UnlPstorageNoDays ?? "0",
                    OverWeight = t.OverWeight,
                    OverWeightUnitTypeId = t.OverWeightUnitTypeId ?? "",
                    OwunitCost = t.OwunitCost,
                    OwunitCostUnitTypeId = t.OwunitCostUnitTypeId ?? "",
                    TransArriDt = transArri,
                    LoadingDt = loading,
                    DepDt = dep,
                    DelPointArriDt = delPointArri,
                    DelUnloadingDt = delUnload,
                    DelDepDt = delDep,
                    ConsoleNumber = req.ConsoleNumber ?? "",
                    Quntity1 = t.Quntity1,
                    Unit1 = t.Unit1 ?? "",
                    Quntity2 = t.Quntity2,
                    Unit2 = t.Unit2 ?? "",
                    Luser = userId,
                    Ldate = existing.Ldate ?? DateTime.Now,
                    Lip = ip ?? "",
                    Lmac = mac ?? "",
                    ModifyDate = DateTime.Now,
                    CompanyCode = companyCode,
                    EmployeeId = employeeId
                }).ToList();

                await _bookingDetailRepo.AddRangeAsync(detailsToInsert);
                await _tempUpdateDetailRepo.DeleteRangeAsync(tempRows);

                return (true, "Transport Booking updated successfully.", bookingId);
            }
        }

        public async Task<TransportBookingMasterDto?> GetBookingByIdAsync(string bookingId, string employeeId)
        {
            var booking = await _bookingRepo.All().AsNoTracking()
                .FirstOrDefaultAsync(x => x.TransportBookingId == bookingId);
            if (booking == null) return null;

            await ClearTempDetailsAsync(employeeId, true);

            var details = await _bookingDetailRepo.All().AsNoTracking()
                .Where(x => x.TransportBookingId == bookingId)
                .ToListAsync();

            if (details.Any())
            {
                var tempUpdates = details.Select(d => new TempUpdateCfTransportBookingDetail
                {
                    TransportBookingDetailsId = d.TransportBookingDetailsId,
                    TransportBookingId = d.TransportBookingId,
                    VehicleTypeId = d.VehicleTypeId,
                    VehicleNo = d.VehicleNo,
                    VendorId = d.VendorId,
                    VendorBranchId = d.VendorBranchId,
                    DriverName = d.DriverName,
                    DriverPhone = d.DriverPhone,
                    TransportCost = d.TransportCost,
                    AdvancedPayment = d.AdvancedPayment,
                    ChallanNo = d.ChallanNo,
                    ChallanDateTime = d.ChallanDateTime,
                    ChallanInfo = d.ChallanInfo,
                    JobNo = d.JobNo,
                    CustomerId = d.CustomerId,
                    Ofrno = d.Ofrno,
                    DeliveryPlanId = d.DeliveryPlanId,
                    Demurrage = d.Demurrage,
                    Miscellaneous = d.Miscellaneous,
                    OwnHairTransport = d.OwnHairTransport,
                    LpdemuRate = d.LpdemuRate,
                    LpdemuNoDays = d.LpdemuNoDays,
                    UnlPdemuRate = d.UnlPdemuRate,
                    UnlPdemuNoDays = d.UnlPdemuNoDays,
                    LpstorageRate = d.LpstorageRate,
                    LpstorageNoDays = d.LpstorageNoDays,
                    UnlPstorageRate = d.UnlPstorageRate,
                    UnlPstorageNoDays = d.UnlPstorageNoDays,
                    OverWeight = d.OverWeight,
                    OverWeightUnitTypeId = d.OverWeightUnitTypeId,
                    OwunitCost = d.OwunitCost,
                    OwunitCostUnitTypeId = d.OwunitCostUnitTypeId,
                    TransArriDt = d.TransArriDt,
                    LoadingDt = d.LoadingDt,
                    DepDt = d.DepDt,
                    DelPointArriDt = d.DelPointArriDt,
                    DelUnloadingDt = d.DelUnloadingDt,
                    DelDepDt = d.DelDepDt,
                    Luser = d.Luser,
                    Ldate = d.Ldate,
                    Lip = d.Lip,
                    Lmac = d.Lmac,
                    ModifyDate = d.ModifyDate,
                    CompanyCode = d.CompanyCode,
                    EmployeeId = employeeId,
                    ConsoleNumber = d.ConsoleNumber,
                    Quntity1 = d.Quntity1,
                    Unit1 = d.Unit1,
                    Quntity2 = d.Quntity2,
                    Unit2 = d.Unit2
                }).ToList();

                await _tempUpdateDetailRepo.AddRangeAsync(tempUpdates);
            }

            var (bDate, bTime) = SplitDateTime(booking.BookingDateTime);
            var (taDate, taTime) = SplitDateTime(booking.TransArriDt);
            var (ldDate, ldTime) = SplitDateTime(booking.LoadingDt);
            var (dpDate, dpTime) = SplitDateTime(booking.DepDt);
            var (daDate, daTime) = SplitDateTime(booking.DelPointArriDt);
            var (duDate, duTime) = SplitDateTime(booking.DelUnloadingDt);
            var (ddDate, ddTime) = SplitDateTime(booking.DelDepDt);

            return new TransportBookingMasterDto
            {
                TransportBookingId = booking.TransportBookingId,
                BookingDate = bDate,
                BookingTime = bTime,
                JobNo = booking.JobNo ?? "",
                CustomerId = booking.CustomerId ?? "",
                Ofrno = booking.Ofrno ?? "",
                DeliveryPlanId = booking.DeliveryPlanId ?? "",
                ConsoleNumber = booking.ConsoleNumber ?? "",
                Remarks = booking.Remarks ?? "",
                TransArriDate = taDate,
                TransArriTime = taTime,
                LoadingDate = ldDate,
                LoadingTime = ldTime,
                DepDate = dpDate,
                DepTime = dpTime,
                DelPointArriDate = daDate,
                DelPointArriTime = daTime,
                DelUnloadingDate = duDate,
                DelUnloadingTime = duTime,
                DelDepDate = ddDate,
                DelDepTime = ddTime,
                CreationDateFormatted = booking.Ldate?.ToString("dd/MM/yyyy") ?? "",
                LastUpdateDateFormatted = booking.ModifyDate?.ToString("dd/MM/yyyy") ?? "",
                JobInfo = await GetJobDetailsAsync(booking.JobNo)
            };
        }

        public async Task<(bool Success, string Message)> DeleteBookingsAsync(List<string> bookingIds)
        {
            if (bookingIds == null || !bookingIds.Any())
                return (false, "No bookings selected.");

            var details = await _bookingDetailRepo.All()
                .Where(x => bookingIds.Contains(x.TransportBookingId))
                .ToListAsync();
            if (details.Any())
                await _bookingDetailRepo.DeleteRangeAsync(details);

            var masters = await _bookingRepo.All()
                .Where(x => bookingIds.Contains(x.TransportBookingId))
                .ToListAsync();
            if (masters.Any())
                await _bookingRepo.DeleteRangeAsync(masters);

            return (true, "Selected Transport Booking(s) deleted.");
        }

        public async Task<PagedResult<TransportBookingListDto>> GetBookingsPagedAsync(
            int page,
            int pageSize,
            string? search,
            string? sortColumn,
            string? sortDir)
        {
            var baseQuery = _bookingRepo.All().AsNoTracking();
            var totalCount = await baseQuery.CountAsync();

            bool hasSearch = !string.IsNullOrWhiteSpace(search);
            var query = baseQuery;

            if (hasSearch)
            {
                var s = search!.Trim();
                var matchingCustIds = await _customerRepo.All().AsNoTracking()
                    .Where(c => c.CustomerName != null && c.CustomerName.Contains(s))
                    .Select(c => c.CustomerId)
                    .ToListAsync();

                query = query.Where(b =>
                    b.TransportBookingId.Contains(s) ||
                    b.JobNo.Contains(s) ||
                    (b.ConsoleNumber != null && b.ConsoleNumber.Contains(s)) ||
                    matchingCustIds.Contains(b.CustomerId));
            }

            var filteredCount = hasSearch ? await query.CountAsync() : totalCount;

            bool desc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);
            query = (sortColumn?.ToLower()) switch
            {
                "transportbookingid" => desc ? query.OrderByDescending(x => x.TransportBookingId) : query.OrderBy(x => x.TransportBookingId),
                "jobno" => desc ? query.OrderByDescending(x => x.JobNo) : query.OrderBy(x => x.JobNo),
                "consolenumber" => desc ? query.OrderByDescending(x => x.ConsoleNumber) : query.OrderBy(x => x.ConsoleNumber),
                _ => desc ? query.OrderByDescending(x => x.BookingDateTime).ThenByDescending(x => x.Tc) : query.OrderBy(x => x.BookingDateTime).ThenBy(x => x.Tc)
            };

            var items = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(b => new
                {
                    b.Tc,
                    b.TransportBookingId,
                    b.JobNo,
                    ConsoleNumber = b.ConsoleNumber ?? "",
                    b.CustomerId,
                    b.BookingDateTime,
                    b.TransArriDt,
                    b.DepDt,
                    b.DelUnloadingDt
                })
                .ToListAsync();

            var bookingIds = items.Select(i => i.TransportBookingId).ToList();
            var custIds = items.Select(i => i.CustomerId).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();

            var custMap = custIds.Any()
                ? await _customerRepo.All().AsNoTracking()
                    .Where(c => custIds.Contains(c.CustomerId))
                    .ToDictionaryAsync(c => c.CustomerId, c => c.CustomerName ?? "")
                : new Dictionary<string, string>();

            var detailAggs = bookingIds.Any()
                ? (await _bookingDetailRepo.All().AsNoTracking()
                    .Where(d => bookingIds.Contains(d.TransportBookingId))
                    .GroupBy(d => d.TransportBookingId)
                    .Select(g => new { BookingId = g.Key, Count = g.Count(), Cost = g.Sum(x => x.TransportCost) })
                    .ToListAsync())
                    .ToDictionary(x => x.BookingId, x => (x.Count, x.Cost))
                : new Dictionary<string, (int Count, decimal Cost)>();

            return new PagedResult<TransportBookingListDto>
            {
                TotalCount = totalCount,
                FilteredCount = filteredCount,
                Data = items.Select(x =>
                {
                    bool hasAgg = detailAggs.TryGetValue(x.TransportBookingId, out var agg);
                    custMap.TryGetValue(x.CustomerId, out var custName);
                    return new TransportBookingListDto
                    {
                        Tc = x.Tc,
                        TransportBookingId = x.TransportBookingId,
                        JobNo = x.JobNo,
                        ConsoleNumber = x.ConsoleNumber,
                        CustomerName = custName ?? "",
                        BookingDateTime = x.BookingDateTime,
                        BookingDateTimeFormatted = x.BookingDateTime.ToString("dd/MM/yyyy hh:mm tt"),
                        TransArriDtFormatted = x.TransArriDt?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                        DepDtFormatted = x.DepDt?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                        DelUnloadingDtFormatted = x.DelUnloadingDt?.ToString("dd/MM/yyyy hh:mm tt") ?? "",
                        VehicleCount = hasAgg ? agg.Count : 0,
                        TotalCost = hasAgg ? agg.Cost : 0m
                    };
                }).ToList()
            };
        }

        public async Task<List<object>> GetVehiclesAsync(string? vehicleTypeId, string? vendorId, string? ownHire)
        {
            var q = _vehicleRepo.All().AsNoTracking();
            if (!string.IsNullOrWhiteSpace(vehicleTypeId))
                q = q.Where(x => x.VehicleTypeId == vehicleTypeId);

            if (string.Equals(ownHire, "Hire", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(vendorId))
                q = q.Where(x => x.VendorId == vendorId);

            return await q
                .OrderBy(x => x.VehicleNo)
                .Select(x => (object)new { code = x.VehicleNo, id = x.VehicleNo, name = x.VehicleNo })
                .ToListAsync();
        }

        public async Task<List<object>> GetVendorBranchesAsync(string? vendorId)
        {
            var q = _vendorBranchRepo.All().AsNoTracking();
            if (!string.IsNullOrWhiteSpace(vendorId))
                q = q.Where(x => x.VendorId == vendorId);

            return await q
                .OrderBy(x => x.LocationAddress)
                .Select(x => (object)new { code = x.VendorBranchId, id = x.VendorBranchId, name = x.LocationAddress })
                .ToListAsync();
        }
    }
}
