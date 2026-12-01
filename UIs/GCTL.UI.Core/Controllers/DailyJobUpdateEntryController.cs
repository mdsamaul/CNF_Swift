using GCTL.Core.Data;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.Update;
using GCTL.Data.Models;
using GCTL.Service.DailyJobUpdateEntry;
using GCTL.Service.SepDocumentation;
using GCTL.Service.Update;
using GCTL.UI.Core.Filters;
using GCTL.UI.Core.Helpers;
using GCTL.UI.Core.ViewModels.DailyJobUpdateEntry;
using GCTL.UI.Core.ViewModels.SepDocUpdate;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GCTL.UI.Core.Controllers
{
    public class DailyJobUpdateEntryController : BaseController
    {
        #region CTOR

        private readonly IDailyJobUpdateEntryService _jobService;

        private readonly IGenericRepository<CfDefExpenseType> _shipmentModeRepository;
        private readonly IGenericRepository<SalesDefPortName> _portNameRepository;
        private readonly IGenericRepository<CaDefCurrency> _currencyRepository;
        private readonly IGenericRepository<RmgProdDefUnitType> _unitRepository;
        private readonly IGenericRepository<CfDefPlaceOfLoading> _placeofLoadingRepository;
        private readonly IGenericRepository<CfDefShedYard> _shedYardRepository;
        private readonly IGenericRepository<CfDefExpenseType> _shipmentStatusRepository;
        private readonly IGenericRepository<SalesDefImporterInfo> _importerInfoRepository;
        private readonly IGenericRepository<SepDocumentation> _sepDocumentionRepository;
        private readonly IGenericRepository<SalesDefShipmentStatusInfo> shipmentStatusRepo;
        private readonly IGenericRepository<SalesCustomer> _customerRepository;
        private readonly IGenericRepository<Country> _countryRepository;
        private readonly IGenericRepository<SalesContactPerson> _contactPersionRepository;
        private readonly IGenericRepository<SalesDefPaymentTerm>? _paymentTermRepository;
        private readonly ISepDocumentationService _service;

        public DailyJobUpdateEntryController(IDailyJobUpdateEntryService jobService, IGenericRepository<CfDefExpenseType> shipmentModeRepository, IGenericRepository<SalesDefPortName> portNameRepository, IGenericRepository<CaDefCurrency> currencyRepository, IGenericRepository<RmgProdDefUnitType> unitRepository, IGenericRepository<CfDefPlaceOfLoading> placeofLoadingRepository, IGenericRepository<CfDefShedYard> shedYardRepository, IGenericRepository<CfDefExpenseType> shipmentStatusRepository, IGenericRepository<SalesDefImporterInfo> importerInfoRepository, IGenericRepository<SepDocumentation> sepDocumentionRepository, IGenericRepository<SalesDefShipmentStatusInfo> shipmentStatusRepo, IGenericRepository<SalesCustomer> customerRepository, IGenericRepository<Country> countryRepository, IGenericRepository<SalesContactPerson> contactPersionRepository, ISepDocumentationService service, IGenericRepository<SalesDefPaymentTerm>? paymentTermRepository = null) : base()
        {
            _jobService = jobService;
            _shipmentModeRepository = shipmentModeRepository;
            _portNameRepository = portNameRepository;
            _currencyRepository = currencyRepository;
            _unitRepository = unitRepository;
            _placeofLoadingRepository = placeofLoadingRepository;
            _shedYardRepository = shedYardRepository;
            _shipmentStatusRepository = shipmentStatusRepository;
            _importerInfoRepository = importerInfoRepository;
            _sepDocumentionRepository = sepDocumentionRepository;
            this.shipmentStatusRepo = shipmentStatusRepo;
            _customerRepository = customerRepository;
            _countryRepository = countryRepository;
            _contactPersionRepository = contactPersionRepository;
            _service = service;
            _paymentTermRepository = paymentTermRepository;
        }
        #endregion

        #region Index
        [ModulePermission]
        public async Task<IActionResult> Index()
        {

            DailyJobUpdateEntrySetupViewModel model = new DailyJobUpdateEntrySetupViewModel()
            {
                PageUrl = Url.Action(nameof(Index))
            };

            ViewBag.ShipmentMode = new SelectList(_shipmentModeRepository.All().Select(e => new { id = e.ExpenseTypeId, name = e.ExpenseType }), "id", "name");
            ViewBag.CustomerName = new SelectList(_service.GetCustomers(), "Value", "Text");
            ViewBag.CustomerDeliveryAddress = new SelectList(_service.GetAddresses(), "Value", "Text");
            ViewBag.PortName = new SelectList(_portNameRepository.All().Select(e => new { id = e.PortNameId, name = e.PortName }), "id", "name");
            ViewBag.CurrencyForLC = new SelectList(_currencyRepository.All().Select(e => new { id = e.CurrencyId, name = e.CurrencyName }), "id", "name");
            ViewBag.CurrencyForInvoice = new SelectList(_currencyRepository.All().Select(e => new { id = e.CurrencyId, name = e.CurrencyName }), "id", "name");
            ViewBag.QuantityUnit = new SelectList(_unitRepository.All().Select(e => new { id = e.UnitTypId, name = e.UnitTypeName }), "id", "name");
            ViewBag.WeightUnit = new SelectList(_unitRepository.All().Select(e => new { id = e.UnitTypId, name = e.UnitTypeName }), "id", "name");
            ViewBag.PlaceOfLoading = new SelectList(_placeofLoadingRepository.All().Select(e => new { id = e.PlaceOfLoadingId, name = e.PlaceOfLoadingName }), "id", "name");
            ViewBag.ShedYard = new SelectList(_shedYardRepository.All().Select(e => new { id = e.ShedYardId, name = e.ShedYardName }), "id", "name");
            ViewBag.ShipmentStatus = new SelectList(_shipmentStatusRepository.All().Select(e => new { id = e.ExpenseTypeId, name = e.ExpenseType }), "id", "name");
            ViewBag.ImporterName = new SelectList(_importerInfoRepository.All().Select(e => new { id = e.ImporterId, name = e.Name }), "id", "name");
            var freightList = new List<dynamic>
            {
                new { id = "Prepaid", name = "Prepaid" },
                new { id = "Collect", name = "Collect" }
            };
            if (_paymentTermRepository != null)
            {
                var dbTerms = _paymentTermRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.PaymentTermsName))
                    .OrderBy(x => x.PaymentTermsName)
                    .Select(x => new { id = x.PaymentTermsName, name = x.PaymentTermsName })
                    .ToList();
                foreach (var t in dbTerms)
                {
                    if (!freightList.Any(f => string.Equals((string)f.name, t.name, StringComparison.OrdinalIgnoreCase)))
                        freightList.Add(t);
                }
            }
            ViewBag.FreightCharge = new SelectList(freightList, "id", "name");

            ViewBag.CountryList = new SelectList(_countryRepository.All().Select(e => new { id = e.CountryCode, name = e.CountryName }), "id", "name");
            ViewBag.CustomerList = new SelectList(_customerRepository.All().Select(e => new { id = e.CustomerCode, name = e.CustomerName }), "id", "name");
            ViewBag.ContactP = new SelectList(_contactPersionRepository.All().Select(e => new { id = e.Cpid, name = e.ContactPersonName }), "id", "name");
            var canonicalShipStatuses = new List<dynamic>
            {
                new { id = "01", name = "Pending (Doc Received)" },
                new { id = "02", name = "In Transit" },
                new { id = "03", name = "Customs Clearance" },
                new { id = "04", name = "Delivered" }
            };
            ViewBag.shipStatus = new SelectList(canonicalShipStatuses, "id", "name");

            // Server-side initial grid render
            var jobResult = await _jobService.GetJobsPagedAsync(1, 5, null, null, null, null, null);

            var columnAlignments = new Dictionary<string, string>
            {
                { "JobNo", "center" },
                { "Shipment Mode", "center" },
                { "Job Date", "center" },
                { "Customer Name", "left" },
                { "Doc Received Date", "center" }
            };

            var columnWidths = new Dictionary<string, string>
            {
                { "SelectAll", "50px" },
                { "JobNo", "1%" },
                { "Shipment Mode", "140px" },
                { "Job Date", "110px" },
                { "Customer Name", "auto" },
                { "Doc Received Date", "140px" }
            };

            model.DynamicGrid = GridBuilder.BuildGrid(
                data: jobResult.Data,
                totalRecords: jobResult.TotalRecords,
                currentPage: 1,
                pageSize: 5,
                headers: new List<string> { "JobNo", "Shipment Mode", "Job Date", "Customer Name", "Doc Received Date" },
                rowMapper: item => new Dictionary<string, object?>
                {
                    { "JobNo", item.JobNo },
                    { "Shipment Mode", item.ShipmentMode },
                    { "Job Date", item.JobDateFormatted ?? item.JobDateText },
                    { "Customer Name", item.CustomerName },
                    { "Doc Received Date", item.DocReceivedDateFormatted ?? item.DocReceivedDateText }
                },
                ajaxUrl: Url.Action("GetJobsGrid", "DailyJobUpdateEntry") ?? "/DailyJobUpdateEntry/GetJobsGrid",
                primaryKey: "JobNo",
                hasCheckbox: true,
                actionUrlPattern: "/DailyJobUpdateEntry/GetJobDetail/{id}",
                gridId: "dailyJobGridContainer",
                columnAlignments: columnAlignments,
                columnWidths: columnWidths
            );

            return View(model);
        }

        #endregion

        [HttpGet]
        public async Task<IActionResult> GetJobsGrid(int page = 1, int pageSize = 5, string? searchTerm = null, string? customerId = null, string? shipmentMode = null, DateTime? dateFrom = null, DateTime? dateTo = null)
        {
            var result = await _jobService.GetJobsPagedAsync(page, pageSize, customerId, shipmentMode, dateFrom, dateTo, searchTerm);

            var columnAlignments = new Dictionary<string, string>
            {
                { "JobNo", "center" },
                { "Shipment Mode", "center" },
                { "Job Date", "center" },
                { "Customer Name", "left" },
                { "Doc Received Date", "center" }
            };

            var columnWidths = new Dictionary<string, string>
            {
                { "SelectAll", "50px" },
                { "JobNo", "1%" },
                { "Shipment Mode", "140px" },
                { "Job Date", "110px" },
                { "Customer Name", "auto" },
                { "Doc Received Date", "140px" }
            };

            var gridModel = GridBuilder.BuildGrid(
                data: result.Data,
                totalRecords: result.TotalRecords,
                currentPage: page,
                pageSize: pageSize,
                headers: new List<string> { "JobNo", "Shipment Mode", "Job Date", "Customer Name", "Doc Received Date" },
                rowMapper: item => new Dictionary<string, object?>
                {
                    { "JobNo", item.JobNo },
                    { "Shipment Mode", item.ShipmentMode },
                    { "Job Date", item.JobDateFormatted ?? item.JobDateText },
                    { "Customer Name", item.CustomerName },
                    { "Doc Received Date", item.DocReceivedDateFormatted ?? item.DocReceivedDateText }
                },
                ajaxUrl: Url.Action("GetJobsGrid", "DailyJobUpdateEntry") ?? "/DailyJobUpdateEntry/GetJobsGrid",
                primaryKey: "JobNo",
                hasCheckbox: true,
                actionUrlPattern: "/DailyJobUpdateEntry/GetJobDetail/{id}",
                gridId: "dailyJobGridContainer",
                columnAlignments: columnAlignments,
                columnWidths: columnWidths
            );

            return PartialView("_DynamicGrid", gridModel);
        }

        private static DateTime? ParseFlexibleDate(string? d)
        {
            if (string.IsNullOrWhiteSpace(d)) return null;
            var s = d.Trim();
            if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy", "yyyy/MM/dd" },
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
                return dt;
            if (DateTime.TryParse(s, System.Globalization.CultureInfo.CurrentCulture, System.Globalization.DateTimeStyles.None, out var dt2))
                return dt2;
            return null;
        }

        [HttpPost]
        [ModulePermission]
        public async Task<IActionResult> GetJobs(int pageNumber = 1, int pageSize = 5, string? customerId = null, string? shipmentMode = null, string? dateFrom = null, string? dateTo = null, string? searchTerm = null, string sortColumn = "JobNo", string sortOrder = "desc")
        {
            var df = ParseFlexibleDate(dateFrom);
            var dt = ParseFlexibleDate(dateTo);
            var result = await _jobService.GetJobsPagedAsync(pageNumber, pageSize, customerId, shipmentMode, df, dt, searchTerm);

            return Json(new
            {
                data = result.Data,
                recordsTotal = result.TotalRecords,
                recordsFiltered = result.FilteredRecords
            });
        }

        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> GetJobDetail(int id)
        {
            var job = await _jobService.GetJobDetailAsync(id);
            return Json(job);
        }


        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> GetJobDetails(string jobNo, decimal id)
        {
            var jobTop = await _jobService.GetJobTopDetailsAsync(jobNo);
            var jobBottom = await _jobService.GetJobBottomDetailsAsync(jobNo, id);

            // Anonymous object হিসেবে JSON রিটার্ন করা হবে
            return Ok(new { jobTop, jobBottom });
        }




        [HttpPost]
        [ModulePermission]
        public async Task<IActionResult> GetJobStatuses(int pageNumber = 1, int pageSize = 10, string? searchTerm = null, string? customerCode = null, DateTime? fromDate = null, DateTime? toDate = null, string sortColumn = "JobNo", string sortOrder = "desc")
        {
            var result = await _jobService.GetJobStatusesPagedAsync(
                pageNumber,
                pageSize,
                searchTerm,
                customerCode,
                fromDate,
                toDate);

            return Json(new
            {
                data = result.Data,
                recordsTotal = result.TotalRecords, // Might need to check if result has TotalRecords, if not we'll use FilteredRecords
                recordsFiltered = result.FilteredRecords
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ShipmentUpdateViewModel model)
        {
            bool isNewRecord = model.AutoId == 0;
            try
            {

                var permissionResult = await CheckAddOrEditPermissionAsync(isNewRecord);
                if (permissionResult != null)
                    return permissionResult;

                if (!ModelState.IsValid)
                    return Json(ApiResponse.Error("Please correct the highlighted fields."));

                if (LoginInfo != null)
                {
                    model.ToAudit(LoginInfo);
                }

                string company = LoginInfo?.CompanyCode ?? "001";
                var result = await _jobService.UpdateJobs(model, company);

                if (!result.Success)
                    return Json(ApiResponse.Error(result.Message ?? (isNewRecord ? AppMessages.SaveFailed : AppMessages.UpdateFailed)));

                var successMessage = isNewRecord ? AppMessages.SaveSuccess : AppMessages.UpdateSuccess;
                return Json(ApiResponse.Success(successMessage, result));
            }
            catch (Exception)
            {
                return Json(ApiResponse.Error(isNewRecord ? AppMessages.SaveFailed : AppMessages.UpdateFailed));
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [ModulePermission(PermissionType.Delete)]
        public async Task<IActionResult> DeleteJobs([FromBody] DeleteJobsRequest request)
        {
            try
            {
                if (request?.Ids == null || request.Ids.Count == 0)
                    return Json(ApiResponse.Error("No records selected"));

                var result = await _jobService.DeleteJobs(request.Ids);
                return Json(ApiResponse.Success(AppMessages.DeleteSuccess, result));
            }
            catch (Exception ex)
            {
                return Json(ApiResponse.Error(AppMessages.DeleteFailed));
            }
        }
        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> GetJobTimeline(string jobNo)
        {
            var timeline = await _jobService.GetJobTimelineAsync(jobNo);
            return Json(timeline);
        }

        #region Master Modal Reload & Quick Add

        [HttpGet]
        public async Task<IActionResult> GetPlaceOfLoadingList()
        {
            var list = await _placeofLoadingRepository.All().AsNoTracking()
                .Where(p => !string.IsNullOrEmpty(p.PlaceOfLoadingName))
                .OrderBy(p => p.PlaceOfLoadingName)
                .Select(p => new { id = p.PlaceOfLoadingId, name = p.PlaceOfLoadingName })
                .ToListAsync();
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetShedYardList()
        {
            var list = await _shedYardRepository.All().AsNoTracking()
                .Where(s => !string.IsNullOrEmpty(s.ShedYardName))
                .OrderBy(s => s.ShedYardName)
                .Select(s => new { id = s.ShedYardId, name = s.ShedYardName })
                .ToListAsync();
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetFreightChargeList()
        {
            var list = new List<dynamic>
            {
                new { id = "Prepaid", name = "Prepaid" },
                new { id = "Collect", name = "Collect" }
            };
            if (_paymentTermRepository != null)
            {
                var dbTerms = await _paymentTermRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.PaymentTermsName))
                    .OrderBy(x => x.PaymentTermsName)
                    .Select(x => new { id = x.PaymentTermsName, name = x.PaymentTermsName })
                    .ToListAsync();
                foreach (var t in dbTerms)
                {
                    if (!list.Any(f => string.Equals((string)f.name, t.name, StringComparison.OrdinalIgnoreCase)))
                        list.Add(t);
                }
            }
            return Json(list);
        }

        [HttpPost]
        public async Task<IActionResult> QuickAddShedYard(string shedYardName, string? shortName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(shedYardName))
                    return Json(new { success = false, message = "Shed / Yard name is required." });

                var trimmedName = shedYardName.Trim();
                var exists = await _shedYardRepository.All().AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ShedYardName != null && x.ShedYardName.ToLower() == trimmedName.ToLower());
                if (exists != null)
                    return Json(new { success = false, message = "This Shed / Yard already exists." });

                var existingIds = await _shedYardRepository.All().AsNoTracking()
                    .Select(x => x.ShedYardId)
                    .ToListAsync();
                int maxId = 0;
                foreach (var id in existingIds)
                {
                    if (int.TryParse(id, out int num) && num > maxId) maxId = num;
                }
                string nextId = (maxId + 1).ToString("D3");

                var entity = new CfDefShedYard
                {
                    ShedYardId = nextId,
                    ShedYardName = trimmedName,
                    ShortName = !string.IsNullOrWhiteSpace(shortName) ? shortName.Trim() : trimmedName,
                    Luser = User.Identity?.Name ?? "system",
                    Ldate = DateTime.Now
                };

                await _shedYardRepository.AddAsync(entity);
                return Json(new { success = true, id = nextId, name = entity.ShedYardName });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        #endregion
    }
}
