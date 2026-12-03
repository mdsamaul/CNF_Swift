using GCTL.Core.Data;
using GCTL.Core.ViewModels.TransportBooking;
using GCTL.Data.Models;
using GCTL.Service.TransportBooking;
using GCTL.UI.Core.Filters;
using GCTL.UI.Core.ViewModels.TransportBooking;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.UI.Core.Controllers
{
    public class TransportBookingController : BaseController
    {
        private readonly ITransportBookingService _service;
        private readonly IGenericRepository<SalesCustomer> _customerRepo;
        private readonly IGenericRepository<CoreServiceType> _serviceTypeRepo;
        private readonly IGenericRepository<RmgProdDefUnitType> _unitRepo;
        private readonly IGenericRepository<SalesDefVehicleType> _vehicleTypeRepo;
        private readonly IGenericRepository<SalesDefVehicle> _vehicleRepo;
        private readonly IGenericRepository<CoreVendorInformation> _vendorRepo;
        private readonly IGenericRepository<VendorBranchInfo> _vendorBranchRepo;
        private readonly IGenericRepository<CfDefPlaceOfLoading> _placeOfLoadingRepo;
        private readonly IGenericRepository<SalesDeliveryLocation> _deliveryLocationRepo;

        public TransportBookingController(
            ITransportBookingService service,
            IGenericRepository<SalesCustomer> customerRepo,
            IGenericRepository<CoreServiceType> serviceTypeRepo,
            IGenericRepository<RmgProdDefUnitType> unitRepo,
            IGenericRepository<SalesDefVehicleType> vehicleTypeRepo,
            IGenericRepository<SalesDefVehicle> vehicleRepo,
            IGenericRepository<CoreVendorInformation> vendorRepo,
            IGenericRepository<VendorBranchInfo> vendorBranchRepo,
            IGenericRepository<CfDefPlaceOfLoading> placeOfLoadingRepo,
            IGenericRepository<SalesDeliveryLocation> deliveryLocationRepo)
        {
            _service = service;
            _customerRepo = customerRepo;
            _serviceTypeRepo = serviceTypeRepo;
            _unitRepo = unitRepo;
            _vehicleTypeRepo = vehicleTypeRepo;
            _vehicleRepo = vehicleRepo;
            _vendorRepo = vendorRepo;
            _vendorBranchRepo = vendorBranchRepo;
            _placeOfLoadingRepo = placeOfLoadingRepo;
            _deliveryLocationRepo = deliveryLocationRepo;
        }

        [ModulePermission]
        public async Task<IActionResult> Index()
        {
            var model = new TransportBookingSetupViewModel
            {
                PageUrl = Url.Action(nameof(Index)),
                Dashboard = await _service.GetDashboardStatsAsync(),
                NextBookingNo = await _service.GetNextBookingNoAsync()
            };

            ViewBag.CustomerList = new SelectList(
                await _customerRepo.All().AsNoTracking()
                    .OrderBy(c => c.CustomerName)
                    .Select(c => new { id = c.CustomerId, name = c.CustomerName })
                    .ToListAsync(),
                "id", "name");

            ViewBag.ServiceTypeList = new SelectList(
                await _serviceTypeRepo.All().AsNoTracking()
                    .OrderBy(s => s.ServiceTypeName)
                    .Select(s => new { id = s.ServiceTypeId, name = s.ServiceTypeName })
                    .ToListAsync(),
                "id", "name");

            ViewBag.UnitList = new SelectList(
                await _unitRepo.All().AsNoTracking()
                    .OrderBy(u => u.UnitTypeName)
                    .Select(u => new { id = u.UnitTypId, name = u.UnitTypeName })
                    .ToListAsync(),
                "id", "name");

            ViewBag.VehicleTypeList = new SelectList(
                await _vehicleTypeRepo.All().AsNoTracking()
                    .OrderBy(v => v.VehicleType)
                    .Select(v => new { id = v.VehicleTypeId, name = v.VehicleType })
                    .ToListAsync(),
                "id", "name");

            ViewBag.VehicleList = new SelectList(
                await _vehicleRepo.All().AsNoTracking()
                    .OrderBy(v => v.VehicleNo)
                    .Select(v => new { id = v.VehicleNo, name = v.VehicleNo })
                    .ToListAsync(),
                "id", "name");

            ViewBag.VendorList = new SelectList(
                await _vendorRepo.All().AsNoTracking()
                    .OrderBy(v => v.Name)
                    .Select(v => new { id = v.VendorId, name = v.Name })
                    .ToListAsync(),
                "id", "name");

            ViewBag.VendorBranchList = new SelectList(
                await _vendorBranchRepo.All().AsNoTracking()
                    .OrderBy(b => b.LocationAddress)
                    .Select(b => new { id = b.VendorBranchId, name = b.LocationAddress })
                    .ToListAsync(),
                "id", "name");

            ViewBag.PlaceOfLoadingList = new SelectList(
                await _placeOfLoadingRepo.All().AsNoTracking()
                    .OrderBy(p => p.PlaceOfLoadingName)
                    .Select(p => new { id = p.PlaceOfLoadingId, name = p.PlaceOfLoadingName })
                    .ToListAsync(),
                "id", "name");

            ViewBag.DeliveryLocationList = new SelectList(
                await _deliveryLocationRepo.All().AsNoTracking()
                    .OrderBy(d => d.LocationAddress)
                    .Select(d => new { id = d.DeliveryLocationCode, name = d.LocationAddress })
                    .ToListAsync(),
                "id", "name");

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> GetDashboardStats()
        {
            var stats = await _service.GetDashboardStatsAsync();
            return Json(stats);
        }

        [HttpPost]
        public async Task<IActionResult> GetJobs(
            int draw,
            int start,
            int length,
            string? customerId,
            string? serviceTypeId,
            DateTime? dateFrom,
            DateTime? dateTo,
            string? searchTerm)
        {
            int page = length > 0 ? (start / length) + 1 : 1;
            int pageSize = length > 0 ? length : 10;

            var sortColIndex = Request.Form["order[0][column]"].FirstOrDefault();
            var sortDir = Request.Form["order[0][dir]"].FirstOrDefault() ?? "desc";
            var sortColName = !string.IsNullOrEmpty(sortColIndex)
                ? Request.Form[$"columns[{sortColIndex}][data]"].FirstOrDefault()
                : "deliveryDateTime";

            var searchVal = !string.IsNullOrWhiteSpace(searchTerm)
                ? searchTerm
                : Request.Form["search[value]"].FirstOrDefault();

            var result = await _service.GetJobsPagedAsync(
                page, pageSize, customerId, serviceTypeId, dateFrom, dateTo, searchVal, sortColName, sortDir);

            return Json(new
            {
                draw,
                recordsTotal = result.TotalCount,
                recordsFiltered = result.FilteredCount,
                data = result.Data
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetJobDetails(string jobNo)
        {
            var detail = await _service.GetJobDetailsAsync(jobNo);
            if (detail == null) return NotFound();
            return Json(detail);
        }

        [HttpGet]
        public async Task<IActionResult> GetNextBookingNo()
        {
            var next = await _service.GetNextBookingNoAsync();
            return Json(new { bookingNo = next });
        }

        [HttpGet]
        public async Task<IActionResult> GetTempDetails(bool isEdit = false)
        {
            var empId = LoginInfo?.EmployeeId ?? "001";
            var items = await _service.GetTempDetailsAsync(empId, isEdit);
            return Json(new { data = items });
        }

        [HttpPost]
        public async Task<IActionResult> AddTempDetail([FromBody] TransportBookingDetailItemDto dto, [FromQuery] bool isEdit = false)
        {
            var userId = LoginInfo?.Username ?? User.Identity?.Name ?? "admin";
            var company = LoginInfo?.CompanyCode ?? "001";
            var empId = LoginInfo?.EmployeeId ?? "001";
            var ip = LoginInfo?.IPAddress ?? "";
            var mac = LoginInfo?.MacAddress ?? "";

            var res = await _service.AddTempDetailAsync(dto, userId, company, empId, ip, mac, isEdit);
            return Json(new { success = res.Success, message = res.Message, item = res.Item });
        }

        [HttpPost]
        public async Task<IActionResult> UpdateTempDetail([FromQuery] decimal tc, [FromBody] TransportBookingDetailItemDto dto, [FromQuery] bool isEdit = false)
        {
            var userId = LoginInfo?.Username ?? User.Identity?.Name ?? "admin";
            var res = await _service.UpdateTempDetailAsync(tc, dto, userId, isEdit);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteTempDetail(decimal tc, bool isEdit = false)
        {
            var res = await _service.DeleteTempDetailAsync(tc, isEdit);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        public async Task<IActionResult> ClearTempDetails(bool isEdit = false)
        {
            var empId = LoginInfo?.EmployeeId ?? "001";
            await _service.ClearTempDetailsAsync(empId, isEdit);
            return Json(new { success = true });
        }

        [HttpPost]
        public async Task<IActionResult> SaveBooking([FromBody] TransportBookingSaveRequest req)
        {
            var userId = LoginInfo?.Username ?? User.Identity?.Name ?? "admin";
            var company = LoginInfo?.CompanyCode ?? "001";
            var empId = LoginInfo?.EmployeeId ?? "001";
            var ip = LoginInfo?.IPAddress ?? "";
            var mac = LoginInfo?.MacAddress ?? "";

            var res = await _service.SaveBookingAsync(req, userId, company, empId, ip, mac);
            return Json(new { success = res.Success, message = res.Message, bookingId = res.BookingId });
        }

        [HttpGet]
        public async Task<IActionResult> GetBookingById(string bookingId)
        {
            var empId = LoginInfo?.EmployeeId ?? "001";
            var data = await _service.GetBookingByIdAsync(bookingId, empId);
            if (data == null) return NotFound();
            return Json(data);
        }

        [HttpPost]
        public async Task<IActionResult> DeleteBookings([FromBody] List<string> bookingIds)
        {
            var res = await _service.DeleteBookingsAsync(bookingIds);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        public async Task<IActionResult> GetBookings(int draw, int start, int length, string? searchTerm)
        {
            int page = length > 0 ? (start / length) + 1 : 1;
            int pageSize = length > 0 ? length : 10;

            var sortColIndex = Request.Form["order[0][column]"].FirstOrDefault();
            var sortDir = Request.Form["order[0][dir]"].FirstOrDefault() ?? "desc";
            var sortColName = !string.IsNullOrEmpty(sortColIndex)
                ? Request.Form[$"columns[{sortColIndex}][data]"].FirstOrDefault()
                : "bookingDateTime";

            var searchVal = !string.IsNullOrWhiteSpace(searchTerm)
                ? searchTerm
                : Request.Form["search[value]"].FirstOrDefault();

            var result = await _service.GetBookingsPagedAsync(page, pageSize, searchVal, sortColName, sortDir);
            return Json(new
            {
                draw,
                recordsTotal = result.TotalCount,
                recordsFiltered = result.FilteredCount,
                data = result.Data
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetVehicles(string? vehicleTypeId, string? vendorId, string? ownHire)
        {
            var list = await _service.GetVehiclesAsync(vehicleTypeId, vendorId, ownHire);
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetVendorBranches(string? vendorId)
        {
            var list = await _service.GetVendorBranchesAsync(vendorId);
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetDeliveryLocations()
        {
            var list = await _deliveryLocationRepo.All().AsNoTracking()
                .OrderBy(d => d.LocationAddress)
                .Select(d => new { code = d.DeliveryLocationCode, id = d.DeliveryLocationCode, name = d.LocationAddress })
                .ToListAsync();
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetVendors()
        {
            var list = await _vendorRepo.All().AsNoTracking()
                .OrderBy(v => v.Name)
                .Select(v => new { code = v.VendorId, id = v.VendorId, name = v.Name })
                .ToListAsync();
            return Json(list);
        }
    }
}
