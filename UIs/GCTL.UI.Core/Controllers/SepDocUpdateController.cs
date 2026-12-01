using System;
using System.Globalization;
using GCTL.Core.Data;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.DocumentationReport;
using GCTL.Core.ViewModels.SepDocumentation;
using GCTL.Data.Models;
using GCTL.Service.DocumentationReport;
using GCTL.Service.SepDocumentation;
using GCTL.Service.Update;
using GCTL.UI.Core.Controllers;
using GCTL.UI.Core.Filters;
using GCTL.UI.Core.Helpers;
using GCTL.UI.Core.ViewModels.SepDocUpdate;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace GCTL_App.Controllers
{
    public class SepDocUpdateController : BaseController
    {
        #region CTOR

        private readonly ISepDocumentationService _service;
        private readonly IDocumentationReportService _reportService;
        private readonly IGenericRepository<CfDefExpenseType> _shipmentModeRepository;
        private readonly IGenericRepository<SalesDefPortName> _portNameRepository;
        private readonly IGenericRepository<CaDefCurrency> _currencyRepository;
        private readonly IGenericRepository<RmgProdDefUnitType> _unitRepository;
        private readonly IGenericRepository<CfDefPlaceOfLoading> _placeofLoadingRepository;
        private readonly IGenericRepository<CfDefShedYard> _shedYardRepository;
        private readonly IGenericRepository<SalesDefImporterInfo> _importerInfoRepository;
        private readonly IGenericRepository<RmgDefSupplier>? _supplierRepository;
        private readonly IGenericRepository<SepDocumentation> _documentUploadRepository;
        private readonly IGenericRepository<CoreBranch> _branchRepository;
        private readonly IGenericRepository<SalesDeliveryLocation>? _deliveryLocationRepository;
        private readonly IGenericRepository<SalesDefPortType>? _portTypeRepository;
        private readonly IGenericRepository<CoreExporterInformation>? _exporterRepository;
        private readonly IGenericRepository<CoreImporterInformation>? _coreImporterRepository;
        private readonly IGenericRepository<SalesDefPaymentTerm>? _paymentTermRepository;
        private readonly IGenericRepository<CfShipmentModel>? _shipmentModelRepository;
        private readonly IWebHostEnvironment _webHostEnvironment;

        public SepDocUpdateController(
            ISepDocumentationService service,
            IDocumentationReportService reportService,
            IGenericRepository<CfDefExpenseType> shipmentModeRepository,
            IGenericRepository<SalesDefPortName> portNameRepository,
            IGenericRepository<CaDefCurrency> currencyRepository,
            IGenericRepository<RmgProdDefUnitType> unitRepository,
            IGenericRepository<CfDefPlaceOfLoading> placeofLoadingRepository,
            IGenericRepository<CfDefShedYard> shedYardRepository,
            IGenericRepository<SalesDefImporterInfo> importerInfoRepository,
            IGenericRepository<SepDocumentation> documentUploadRepository,
            IGenericRepository<CoreBranch> branchRepository,
            IWebHostEnvironment webHostEnvironment,
            IGenericRepository<SalesDeliveryLocation>? deliveryLocationRepository = null,
            IGenericRepository<SalesDefPortType>? portTypeRepository = null,
            IGenericRepository<RmgDefSupplier>? supplierRepository = null,
            IGenericRepository<CoreExporterInformation>? exporterRepository = null,
            IGenericRepository<CoreImporterInformation>? coreImporterRepository = null,
            IGenericRepository<SalesDefPaymentTerm>? paymentTermRepository = null,
            IGenericRepository<CfShipmentModel>? shipmentModelRepository = null) : base()
        {
            _service = service;
            _reportService = reportService;
            _shipmentModeRepository = shipmentModeRepository;
            _portNameRepository = portNameRepository;
            _currencyRepository = currencyRepository;
            _unitRepository = unitRepository;
            _placeofLoadingRepository = placeofLoadingRepository;
            _shedYardRepository = shedYardRepository;
            _importerInfoRepository = importerInfoRepository;
            _supplierRepository = supplierRepository;
            _documentUploadRepository = documentUploadRepository;
            _branchRepository = branchRepository;
            _webHostEnvironment = webHostEnvironment;
            _deliveryLocationRepository = deliveryLocationRepository;
            _portTypeRepository = portTypeRepository;
            _exporterRepository = exporterRepository;
            _coreImporterRepository = coreImporterRepository;
            _paymentTermRepository = paymentTermRepository;
            _shipmentModelRepository = shipmentModelRepository;
        }

        #endregion

        #region Index

        [ModulePermission]
        public IActionResult Index()
        {
            ShipmentUpdateSetupViewModel model = new ShipmentUpdateSetupViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            LoadDropdowns();

            return View(model);
        }

        private void LoadDropdowns()
        {
            ViewBag.ShipmentMode = new SelectList(
                _shipmentModeRepository.All()
                    .Where(e => e.IsActive == "Y" && !string.IsNullOrEmpty(e.ExpenseType))
                    .OrderBy(e => e.ExpenseTypeId)
                    .Select(e => new { id = e.ExpenseTypeId, name = e.ExpenseType })
                    .ToList(),
                "id", "name");

            ViewBag.CustomerName = new SelectList(_service.GetCustomers(), "Value", "Text");
            ViewBag.CustomerDeliveryAddress = new SelectList(_service.GetAddresses(), "Value", "Text");

            ViewBag.PortName = new SelectList(
                _portNameRepository.All()
                    .Where(p => !string.IsNullOrEmpty(p.PortName))
                    .OrderBy(p => p.PortName)
                    .Select(e => new { id = e.PortNameId, name = e.PortName })
                    .ToList(),
                "id", "name");

            ViewBag.Currency = new SelectList(
                _currencyRepository.All()
                    .Where(c => !string.IsNullOrEmpty(c.ShortName))
                    .OrderBy(c => c.CurrencyId)
                    .Select(e => new { id = e.CurrencyId, name = e.ShortName })
                    .ToList(),
                "id", "name");

            var dbUnits = _unitRepository.All()
                .Where(u => !string.IsNullOrEmpty(u.UnitTypeName))
                .OrderBy(u => u.UnitTypeName)
                .Select(e => new { id = e.UnitTypId, name = e.UnitTypeName })
                .ToList();
            ViewBag.QuantityUnit = new SelectList(dbUnits, "id", "name");
            ViewBag.WeightUnits = new SelectList(dbUnits, "id", "name");

            ViewBag.PlaceOfLoading = new SelectList(
                _placeofLoadingRepository.All()
                    .Where(p => !string.IsNullOrEmpty(p.PlaceOfLoadingName))
                    .OrderBy(p => p.PlaceOfLoadingName)
                    .Select(e => new { id = e.PlaceOfLoadingId, name = e.PlaceOfLoadingName })
                    .ToList(),
                "id", "name");

            ViewBag.ShedYard = new SelectList(
                _shedYardRepository.All()
                    .Where(s => !string.IsNullOrEmpty(s.ShedYardName))
                    .OrderBy(s => s.ShedYardName)
                    .Select(e => new { id = e.ShedYardId, name = e.ShedYardName })
                    .ToList(),
                "id", "name");

            var supplierList = new List<dynamic>();
            if (_supplierRepository != null)
            {
                var dbSuppliers = _supplierRepository.All().AsNoTracking()
                    .Where(s => !string.IsNullOrEmpty(s.SupplierName))
                    .OrderBy(s => s.SupplierName)
                    .Select(s => new { id = s.SupplierId, name = s.SupplierName })
                    .ToList();
                supplierList.AddRange(dbSuppliers);
            }
            if (_importerInfoRepository != null)
            {
                var dbImporters = _importerInfoRepository.All().AsNoTracking()
                    .Where(i => !string.IsNullOrEmpty(i.Name))
                    .OrderBy(i => i.Name)
                    .Select(e => new { id = e.ImporterId, name = e.Name })
                    .ToList();
                foreach (var imp in dbImporters)
                {
                    if (!supplierList.Any(x => (string)x.id == imp.id || string.Equals((string)x.name, imp.name, StringComparison.OrdinalIgnoreCase)))
                    {
                        supplierList.Add(imp);
                    }
                }
            }
            ViewBag.ImporterName = new SelectList(supplierList, "id", "name");

            ViewBag.FreightCharge = new SelectList(new List<string> { "Prepaid", "Collect" }, null);

            ViewBag.TransportExpenseTypes = new SelectList(
                _shipmentModeRepository.All()
                    .Where(e => e.IsTransportExpense == "Y" && e.IsActive == "Y")
                    .OrderBy(e => e.ExpenseTypeId)
                    .Select(e => new { id = e.ExpenseTypeId, name = e.ExpenseType })
                    .ToList(),
                "id", "name");

            // Shipment Models from CF_ShipmentModel master table
            var shipmentModels = new List<dynamic>();
            if (_shipmentModelRepository != null)
            {
                var dbList = _shipmentModelRepository.All().AsNoTracking()
                    .OrderBy(e => e.ShipmentModelId)
                    .Select(e => new { id = e.ShipmentModelId, name = e.ShipmentModelName })
                    .ToList();
                shipmentModels.AddRange(dbList);
            }

            if (!shipmentModels.Any())
            {
                shipmentModels.Add(new { id = "003", name = "EXE" });
                shipmentModels.Add(new { id = "001", name = "IM4" });
                shipmentModels.Add(new { id = "002", name = "IM7" });
                shipmentModels.Add(new { id = "004", name = "EXNE" });
                shipmentModels.Add(new { id = "005", name = "Local" });
            }

            ViewBag.ShipmentModels = new SelectList(shipmentModels, "id", "name");

            var dbShipmentTypes = _documentUploadRepository.All().AsNoTracking()
                .Where(e => !string.IsNullOrEmpty(e.ContainerLoadingTypeId))
                .Select(e => e.ContainerLoadingTypeId!)
                .Distinct()
                .ToList();
            var allTypes = new List<string> { "LCL", "FCL", "20' FCL", "40' FCL", "40' HC", "Air Cargo" };
            foreach (var t in dbShipmentTypes)
            {
                if (!allTypes.Contains(t, StringComparer.OrdinalIgnoreCase)) allTypes.Add(t);
            }
            ViewBag.ShipmentTypes = new SelectList(allTypes);

            ViewBag.DocumentTypes = new SelectList(new List<dynamic>
            {
                new { id = "0001", name = "0001 - Original" },
                new { id = "0002", name = "0002 - Copy" },
                new { id = "0003", name = "0003 - Commercial Invoice" },
                new { id = "0004", name = "0004 - Bill of Entry" },
                new { id = "0005", name = "0005 - Packing List" },
                new { id = "0006", name = "0006 - Bill of Lading" }
            }, "id", "name");

            ViewBag.TransportExpenseOptions = new SelectList(new List<string> { "No", "Yes" });

            var dbBranches = _branchRepository.All()
                .Where(b => !string.IsNullOrEmpty(b.BranchName))
                .OrderBy(b => b.BranchCode)
                .Select(b => new { id = b.BranchCode, name = b.BranchName.Trim() })
                .ToList();
            if (!dbBranches.Any())
            {
                var fallbackBranches = new List<dynamic>
                {
                    new { id = "01", name = "Head Office" },
                    new { id = "02", name = "Chittagong Office" },
                    new { id = "03", name = "Dhaka Service Office" },
                    new { id = "04", name = "Dhaka EPZ Office" },
                    new { id = "05", name = "Adamjee EPZ Office" },
                    new { id = "06", name = "Cumilla EPZ Office" },
                    new { id = "07", name = "Benapole Office" },
                    new { id = "08", name = "Khulna Office" }
                };
                ViewBag.Branches = new SelectList(fallbackBranches, "id", "name");
            }
            else
            {
                ViewBag.Branches = new SelectList(dbBranches, "id", "name");
            }

            if (_portTypeRepository != null)
            {
                var pTypes = _portTypeRepository.All()
                    .Where(p => !string.IsNullOrEmpty(p.PortType))
                    .OrderBy(p => p.PortId)
                    .Select(p => new { id = p.PortId, name = p.PortType })
                    .ToList();
                ViewBag.PortTypes = new SelectList(pTypes, "id", "name");
            }
            else
            {
                ViewBag.PortTypes = new SelectList(new List<string> { "Sea", "Air", "Land", "ICD", "Pangaon", "EPZ" });
            }

            var canonicalStatuses = new List<string> { "Pending", "In Transit", "Customs Clearance", "Delivered" };
            ViewBag.JobStatuses = new SelectList(canonicalStatuses);

            ViewBag.ContainerSizes = new SelectList(new List<string> { "20' FCL", "40' FCL", "40' HC", "LCL", "Air Cargo" });

            ViewBag.JobNos = new SelectList(
                _documentUploadRepository.All()
                    .Where(e => !string.IsNullOrEmpty(e.JobNo))
                    .OrderByDescending(e => e.Tc)
                    .Select(e => new { id = e.JobNo, name = e.JobNo })
                    .Distinct(), "id", "name");

            // Freight Forwarding Dropdowns
            var shipperList = new List<dynamic>();
            if (_exporterRepository != null)
            {
                var dbExporters = _exporterRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.ExporterName))
                    .OrderBy(x => x.ExporterName)
                    .Select(x => new { id = x.ExporterId, name = x.ExporterName })
                    .ToList();
                shipperList.AddRange(dbExporters);
            }
            if (!shipperList.Any() && _supplierRepository != null)
            {
                var dbSuppliers = _supplierRepository.All().AsNoTracking()
                    .Where(s => !string.IsNullOrEmpty(s.SupplierName))
                    .OrderBy(s => s.SupplierName)
                    .Select(s => new { id = s.SupplierId, name = s.SupplierName })
                    .ToList();
                shipperList.AddRange(dbSuppliers);
            }
            ViewBag.Shippers = new SelectList(shipperList, "id", "name");

            var consigneeList = new List<dynamic>();
            if (_coreImporterRepository != null)
            {
                var dbCoreImporters = _coreImporterRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.ImporterName))
                    .OrderBy(x => x.ImporterName)
                    .Select(x => new { id = x.ImporterId, name = x.ImporterName })
                    .ToList();
                consigneeList.AddRange(dbCoreImporters);
            }
            if (!consigneeList.Any() && _importerInfoRepository != null)
            {
                var dbImporters = _importerInfoRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.Name))
                    .OrderBy(x => x.Name)
                    .Select(x => new { id = x.ImporterId, name = x.Name })
                    .ToList();
                consigneeList.AddRange(dbImporters);
            }
            ViewBag.Consignees = new SelectList(consigneeList, "id", "name");
            ViewBag.NotifyParties = new SelectList(consigneeList, "id", "name");

            var freightTermsList = new List<dynamic>();
            if (_paymentTermRepository != null)
            {
                var dbPaymentTerms = _paymentTermRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.PaymentTermsName))
                    .OrderBy(x => x.PaymentTermsName)
                    .Select(x => new { id = x.PaymentTermsId, name = x.PaymentTermsName })
                    .ToList();
                freightTermsList.AddRange(dbPaymentTerms);
            }
            if (!freightTermsList.Any())
            {
                freightTermsList.AddRange(new[]
                {
                    new { id = "Prepaid", name = "Prepaid" },
                    new { id = "Collect", name = "Collect" },
                    new { id = "Port to Port", name = "Port to Port" },
                    new { id = "Door to Door", name = "Door to Door" }
                });
            }
            ViewBag.FreightTerms = new SelectList(freightTermsList, "id", "name");

            var portNamesList = _portNameRepository.All().AsNoTracking()
                .Where(e => !string.IsNullOrEmpty(e.PortName))
                .OrderBy(e => e.PortName)
                .Select(e => new { id = e.PortNameId, name = e.PortName })
                .ToList();
            ViewBag.PortsOfLoading = new SelectList(portNamesList, "id", "name");
            ViewBag.PortsOfDischarge = new SelectList(portNamesList, "id", "name");
            ViewBag.PortsOfDelivery = new SelectList(portNamesList, "id", "name");
        }

        #endregion

        private static DateTime? ParseFlexibleDate(string? d)
        {
            if (string.IsNullOrWhiteSpace(d)) return null;
            var s = d.Trim();
            if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "MM/dd/yyyy", "yyyy/MM/dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return dt;
            if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out var dt2))
                return dt2;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt3))
                return dt3;
            return null;
        }

        #region Grid / Detail

        [HttpPost]
        public async Task<IActionResult> GetJobs(int pageNumber = 1, int pageSize = 10, string? customerId = null,
            string? shipmentMode = null, string? dateFrom = null, string? dateTo = null, string? searchTerm = null, string sortColumn = "JobNo", string sortOrder = "desc", string? jobStatus = null, string? branch = null, string? portType = null)
        {
            var df = ParseFlexibleDate(dateFrom);
            var dt = ParseFlexibleDate(dateTo);

            SepDocPagedResult<SepDocJobListDto> result;
            try
            {
                result = await _service.GetJobsPagedAsync(pageNumber, pageSize, customerId, shipmentMode, df, dt, searchTerm, jobStatus);
            }
            catch (Exception pagedEx)
            {
                Console.WriteLine($"[SepDocUpdateController] GetJobsPagedAsync error: {pagedEx}");
                result = new SepDocPagedResult<SepDocJobListDto>();
            }

            SepDocDashboardSummaryVM? summary = null;
            try
            {
                summary = await _service.GetDashboardSummaryAsync(df, dt, customerId, shipmentMode, searchTerm, jobStatus);
            }
            catch (Exception sumEx)
            {
                Console.WriteLine($"[SepDocUpdateController] GetDashboardSummaryAsync inside GetJobs error: {sumEx}");
            }

            return Json(new
            {
                data = result.Data,
                recordsTotal = result.TotalRecords,
                recordsFiltered = result.FilteredRecords,
                summary = summary
            });
        }

        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> GetJobDetail(decimal tc)
        {
            try
            {
                var job = await _service.GetJobDetailAsync(tc);
                return Json(job);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SepDocUpdateController] GetJobDetail error (tc={tc}): {ex}");
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        /// <summary>
        /// Returns SEA / AIR (or whatever code you use) for a given shipment mode,
        /// used by the client to toggle which delivery-tracking field group is shown.
        /// </summary>
        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> GetTransportModeType(string shipmentModeId)
        {
            try
            {

                var transportModeTypeId = await _service.GetTransportModeTypeAsync(shipmentModeId);
                return Json(new { success = true, transportModeTypeId });
            }
            catch
            {
                return Json(new { success = false, message = "Error retrieving transport mode" });
            }
        }

        [HttpGet]
        [HttpPost]
        public async Task<IActionResult> GetDashboardSummary(string? dateFrom = null, string? dateTo = null, string? customerId = null, string? shipmentMode = null, string? search = null, string? jobStatus = null, string? branch = null, string? portType = null)
        {
            try
            {
                var df = ParseFlexibleDate(dateFrom);
                var dt = ParseFlexibleDate(dateTo);
                var summary = await _service.GetDashboardSummaryAsync(df, dt, customerId, shipmentMode, search, jobStatus);
                return Json(summary);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SepDocUpdateController] GetDashboardSummary error: {ex}");
                return Json(new SepDocDashboardSummaryVM());
            }
        }

        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> ExportPdf(string? dateFrom = null, string? dateTo = null, string? customerId = null, string? shipmentMode = null, string? search = null, string? jobNo = null, bool preview = false)
        {
            try
            {
                var df = ParseFlexibleDate(dateFrom);
                var dt = ParseFlexibleDate(dateTo);
                var filter = new DocumentationReportFilterVM
                {
                    FromDate = df.HasValue ? df.Value.ToString("dd/MM/yyyy") : "",
                    ToDate = dt.HasValue ? dt.Value.ToString("dd/MM/yyyy") : "",
                    CustomerId = customerId ?? "",
                    ShipmentMode = shipmentMode ?? "",
                    JobNo = jobNo ?? "",
                    Format = "PDF"
                };

                byte[] pdfBytes = await _reportService.GeneratePdfReportAsync(filter);
                string fileName = $"Documentation_Job_Report_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
                if (preview)
                {
                    Response.Headers["Content-Disposition"] = $"inline; filename=\"{fileName}\"";
                    return File(pdfBytes, "application/pdf");
                }
                return File(pdfBytes, "application/pdf", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"An error occurred generating PDF report: {ex.Message}");
            }
        }

        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> ExportExcel(DateTime? dateFrom = null, DateTime? dateTo = null, string? customerId = null, string? shipmentMode = null, string? search = null, string? jobNo = null)
        {
            try
            {
                var filter = new DocumentationReportFilterVM
                {
                    FromDate = dateFrom.HasValue ? dateFrom.Value.ToString("dd/MM/yyyy") : "",
                    ToDate = dateTo.HasValue ? dateTo.Value.ToString("dd/MM/yyyy") : "",
                    CustomerId = customerId ?? "",
                    ShipmentMode = shipmentMode ?? "",
                    JobNo = jobNo ?? "",
                    Format = "Excel"
                };

                byte[] excelBytes = await _reportService.GenerateExcelReportAsync(filter);
                string fileName = $"Documentation_Job_Report_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"An error occurred generating Excel report: {ex.Message}");
            }
        }

        #endregion

        #region Save / Delete
        [HttpPost]
        [ValidateAntiForgeryToken]
        //public async Task<IActionResult> Save(SepDocumentationEntryViewModel model)
        //{
        //    bool isNewRecord = model.Tc == 0;
        //    try
        //    {
        //        var permissionResult = await CheckAddOrEditPermissionAsync(isNewRecord);
        //        if (permissionResult != null)
        //            return permissionResult;

        //        if (!ModelState.IsValid)
        //        {
        //            var errors = ModelState
        //                .Where(x => x.Value.Errors.Count > 0)
        //                .Select(x => new { Field = x.Key, Errors = x.Value.Errors.Select(e => e.ErrorMessage) })
        //                .ToList();

        //            return Json(new { success = false, message = "Please correct the highlighted fields.", errors });
        //        }


        //        model.ToAudit(LoginInfo);
        //        var result = await _service.SaveDocumentationAsync(model, LoginInfo.CompanyCode, LoginInfo?.EmployeeId);

        //        return Json(new { success = result.Success, message = result.Message, data = result.Data });
        //    }
        //    catch (Exception)
        //    {
        //        return Json(ApiResponse.Error(isNewRecord ? AppMessages.SaveFailed : AppMessages.UpdateFailed));
        //    }
        //}
        public async Task<IActionResult> Save(SepDocumentationEntryViewModel model)
        {
            bool isNewRecord = model.Tc == null || model.Tc == 0;
            try
            {
                var permissionResult = await CheckAddOrEditPermissionAsync(isNewRecord);
                if (permissionResult != null)
                    return permissionResult;

                if (!ModelState.IsValid)
                {
                    var errors = ModelState
                        .Where(x => x.Value != null && x.Value.Errors.Count > 0).Select(x => new
                        {
                            Field = x.Key,
                            Errors = x.Value!.Errors
                                .Select(e => e.ErrorMessage)
                        }).ToList();

                    return Json(new
                    {
                        success = false,
                        message = "Please correct the highlighted fields.",
                        errors
                    });
                }

                if (LoginInfo != null)
                {
                    model.ToAudit(LoginInfo);
                }

                var result = await _service.SaveDocumentationAsync(
                    model,
                    LoginInfo?.CompanyCode ?? "001",
                    LoginInfo?.EmployeeId ?? LoginInfo?.Username ?? "Admin");

                return Json(new
                {
                    success = result.Success,
                    message = result.Message,
                    data = result.Data
                });
            }
            catch (Exception)
            {
                return Json(new
                {
                    success = false,
                    message = isNewRecord
                        ? AppMessages.SaveFailed
                        : AppMessages.UpdateFailed
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ModulePermission(PermissionType.Delete)]
        public async Task<IActionResult> DeleteJobs([FromBody] SepDocDeleteRequest request)
        {
            try
            {
                if (request?.Ids == null || request.Ids.Count == 0)
                    return Json(ApiResponse.Error("No records selected"));

                var deleteModel = new DeleteHistoryViewModel();
                if (LoginInfo != null)
                {
                    deleteModel.ToAudit(LoginInfo);
                }

                var result = await _service.DeleteDocumentationAsync(request.Ids, deleteModel);
                return Json(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                return Json(ApiResponse.Error(ex.Message ?? AppMessages.DeleteFailed));
            }
        }

        #endregion

        #region Document Upload  (Document Upload Info tab)

        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> GetJobDetailsForUpload(string jobNo)
        {
            var result = await _service.GetJobDetailsForUploadAsync(jobNo);
            return Json(result);
        }

        [HttpGet]
        [ModulePermission]
        public async Task<IActionResult> GetJobDocuments(string jobNo)
        {
            var result = await _service.GetJobDocumentsAsync(jobNo);
            return Json(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ModulePermission]
        public async Task<IActionResult> UploadDocument(
            [FromForm] string JobNo, 
            [FromForm] string DocumentName,
            [FromForm] string Description, 
            [FromForm] string? DocCode,
            IFormFile? uploadFile)
        {
            var contentRoot = _webHostEnvironment.ContentRootPath ?? Directory.GetCurrentDirectory();

            var request = new SepDocumentUploadRequest
            {
                JobNo = JobNo,
                DocumentName = DocumentName,
                Description = Description,
                DocCode = DocCode,
                UploadFile = uploadFile,
                CompanyCode = LoginInfo?.CompanyCode ?? "001",
                UserId = LoginInfo?.EmployeeId ?? LoginInfo?.Username ?? "Admin",
                IpAddress = HttpContext?.Connection?.RemoteIpAddress?.ToString() ?? "",
                WebRootPath = contentRoot
            };

            var result = await _service.UploadOrUpdateDocumentAsync(request);
            if (result.Success)
                return Json(ApiResponse.Success(result.Message));
            else
                return Json(ApiResponse.Error(result.Message));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ModulePermission(PermissionType.Delete)]
        public async Task<IActionResult> DeleteDocuments([FromBody] SepDocDeleteDocRequest request)
        {
            if (request == null)
                return Json(ApiResponse.Error("Invalid request."));

            request.WebRootPath = _webHostEnvironment.ContentRootPath ?? Directory.GetCurrentDirectory();
            var result = await _service.DeleteDocumentsAsync(request);

            if (result.Success)
                return Json(ApiResponse.Success(result.Message));
            else
                return Json(ApiResponse.Error(result.Message));
        }

        #endregion

        [HttpGet]
        public async Task<IActionResult> GenerateJobNo(string? shipmentModeId, string? branchId = null, string? jobDate = null, string? customerId = null)
        {
            string jobNo;

            if (string.IsNullOrEmpty(shipmentModeId) && string.IsNullOrEmpty(branchId))
            {
                jobNo = await _service.GenerateJobNoWithoutIdAsync();
            }
            else
            {
                jobNo = await _service.GenerateJobNoAsync(shipmentModeId, branchId, jobDate, customerId);
            }

            return Json(jobNo);
        }
        [HttpGet]
        public async Task<IActionResult> CustomerInfo(string customerId)
        {
            if (string.IsNullOrEmpty(customerId))
            {
                return BadRequest("CustomerId is required.");
            }

            var result = await _service.GetCustomerInfoAsync(customerId);

            if (!result.Success)
            {
                return NotFound(result.Message);
            }

            return Json(result);
        }

        #region Quick Add Master Modals

        [HttpPost]
        public async Task<IActionResult> QuickAddDeliveryAddress(string customerId, string locationAddress, string? contactPerson, string? phone, string? email)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(locationAddress))
                    return Json(new { success = false, message = "Delivery address is required." });

                if (_deliveryLocationRepository == null)
                    return Json(new { success = false, message = "Delivery repository not available." });

                var existingCodes = await _deliveryLocationRepository.All().AsNoTracking()
                    .Select(x => x.DeliveryLocationCode)
                    .ToListAsync();
                int maxCode = 0;
                foreach (var c in existingCodes)
                {
                    if (int.TryParse(c, out int num) && num > maxCode) maxCode = num;
                }
                string nextCode = (maxCode + 1).ToString("D8");

                var entity = new SalesDeliveryLocation
                {
                    DeliveryLocationCode = nextCode,
                    CustomerId = customerId ?? "",
                    LocationAddress = locationAddress.Trim(),
                    ContactPerson = contactPerson?.Trim() ?? "",
                    Phone = phone?.Trim() ?? "",
                    Email = email?.Trim() ?? "",
                    DeliveryCode = nextCode
                };

                await _deliveryLocationRepository.AddAsync(entity);
                return Json(new { success = true, id = nextCode, name = entity.LocationAddress });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> QuickAddPortName(string portName, string? shortName, string? portId)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(portName))
                    return Json(new { success = false, message = "Port name is required." });

                var existingIds = await _portNameRepository.All().AsNoTracking()
                    .Select(x => x.PortNameId)
                    .ToListAsync();
                int maxId = 0;
                foreach (var id in existingIds)
                {
                    if (int.TryParse(id, out int num) && num > maxId) maxId = num;
                }
                string nextId = (maxId + 1).ToString("D4");

                var entity = new SalesDefPortName
                {
                    PortNameId = nextId,
                    PortName = portName.Trim(),
                    ShortName = !string.IsNullOrWhiteSpace(shortName) ? shortName.Trim() : portName.Trim(),
                    PortId = portId?.Trim() ?? "0002",
                    Luser = User.Identity?.Name ?? "system",
                    Ldate = DateTime.Now
                };

                await _portNameRepository.AddAsync(entity);
                return Json(new { success = true, id = nextId, name = entity.PortName });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> QuickAddUnitType(string unitTypeName, string? shortName)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(unitTypeName))
                    return Json(new { success = false, message = "Unit type name is required." });

                var existingIds = await _unitRepository.All().AsNoTracking()
                    .Select(x => x.UnitTypId)
                    .ToListAsync();
                int maxId = 0;
                foreach (var id in existingIds)
                {
                    if (int.TryParse(id, out int num) && num > maxId) maxId = num;
                }
                string nextId = (maxId + 1).ToString("D2");

                var entity = new RmgProdDefUnitType
                {
                    UnitTypId = nextId,
                    UnitTypeName = unitTypeName.Trim(),
                    ShortName = !string.IsNullOrWhiteSpace(shortName) ? shortName.Trim() : unitTypeName.Trim(),
                    DecimalPlaces = 2,
                    Luser = User.Identity?.Name ?? "system",
                    Ldate = DateTime.Now
                };

                await _unitRepository.AddAsync(entity);
                return Json(new { success = true, id = nextId, name = entity.UnitTypeName });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> QuickAddImporter(string name, string? shortName, string? address, string? contactPerson, string? phone)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(name))
                    return Json(new { success = false, message = "Supplier/Importer name is required." });

                var existingIds = await _importerInfoRepository.All().AsNoTracking()
                    .Select(x => x.ImporterId)
                    .ToListAsync();
                int maxId = 0;
                foreach (var id in existingIds)
                {
                    if (int.TryParse(id, out int num) && num > maxId) maxId = num;
                }
                string nextId = (maxId + 1).ToString("D2");

                var entity = new SalesDefImporterInfo
                {
                    ImporterId = nextId,
                    Name = name.Trim(),
                    ShortName = !string.IsNullOrWhiteSpace(shortName) ? shortName.Trim() : name.Trim(),
                    Address = address?.Trim() ?? "",
                    ContactPerson = contactPerson?.Trim() ?? "",
                    Phone = phone?.Trim() ?? "",
                    Luser = User.Identity?.Name ?? "system",
                    Ldate = DateTime.Now
                };

                await _importerInfoRepository.AddAsync(entity);
                return Json(new { success = true, id = nextId, name = entity.Name });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetSuppliers()
        {
            var list = new List<dynamic>();
            if (_supplierRepository != null)
            {
                var dbSuppliers = await _supplierRepository.All().AsNoTracking()
                    .Where(s => !string.IsNullOrEmpty(s.SupplierName))
                    .OrderBy(s => s.SupplierName)
                    .Select(s => new { id = s.SupplierId, name = s.SupplierName })
                    .ToListAsync();
                list.AddRange(dbSuppliers);
            }
            if (_importerInfoRepository != null)
            {
                var dbImporters = await _importerInfoRepository.All().AsNoTracking()
                    .Where(i => !string.IsNullOrEmpty(i.Name))
                    .OrderBy(i => i.Name)
                    .Select(e => new { id = e.ImporterId, name = e.Name })
                    .ToListAsync();
                foreach (var imp in dbImporters)
                {
                    if (!list.Any(x => (string)x.id == imp.id || string.Equals((string)x.name, imp.name, StringComparison.OrdinalIgnoreCase)))
                    {
                        list.Add(imp);
                    }
                }
            }
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetPortNames()
        {
            var list = await _portNameRepository.All().AsNoTracking()
                .Where(p => !string.IsNullOrEmpty(p.PortName))
                .OrderBy(p => p.PortName)
                .Select(p => new { id = p.PortNameId, name = p.PortName })
                .ToListAsync();
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetUnitTypes()
        {
            var list = await _unitRepository.All().AsNoTracking()
                .Where(u => !string.IsNullOrEmpty(u.UnitTypeName))
                .OrderBy(u => u.UnitTypeName)
                .Select(u => new { id = u.UnitTypId, name = u.UnitTypeName })
                .ToListAsync();
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetDeliveryAddresses(string? customerId)
        {
            if (_deliveryLocationRepository == null) return Json(new List<dynamic>());
            var query = _deliveryLocationRepository.All().AsNoTracking();
            if (!string.IsNullOrEmpty(customerId))
            {
                query = query.Where(x => x.CustomerId == customerId);
            }
            var list = await query
                .Where(x => !string.IsNullOrEmpty(x.LocationAddress))
                .OrderBy(x => x.LocationAddress)
                .Select(x => new { id = x.DeliveryLocationCode, name = x.LocationAddress })
                .ToListAsync();
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetShippers()
        {
            var list = new List<dynamic>();
            if (_exporterRepository != null)
            {
                var dbExporters = await _exporterRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.ExporterName))
                    .OrderBy(x => x.ExporterName)
                    .Select(x => new { id = x.ExporterId, name = x.ExporterName })
                    .ToListAsync();
                list.AddRange(dbExporters);
            }
            if (!list.Any() && _supplierRepository != null)
            {
                var dbSuppliers = await _supplierRepository.All().AsNoTracking()
                    .Where(s => !string.IsNullOrEmpty(s.SupplierName))
                    .OrderBy(s => s.SupplierName)
                    .Select(s => new { id = s.SupplierId, name = s.SupplierName })
                    .ToListAsync();
                list.AddRange(dbSuppliers);
            }
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetConsignees()
        {
            var list = new List<dynamic>();
            if (_coreImporterRepository != null)
            {
                var dbCoreImporters = await _coreImporterRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.ImporterName))
                    .OrderBy(x => x.ImporterName)
                    .Select(x => new { id = x.ImporterId, name = x.ImporterName })
                    .ToListAsync();
                list.AddRange(dbCoreImporters);
            }
            if (!list.Any() && _importerInfoRepository != null)
            {
                var dbImporters = await _importerInfoRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.Name))
                    .OrderBy(x => x.Name)
                    .Select(x => new { id = x.ImporterId, name = x.Name })
                    .ToListAsync();
                list.AddRange(dbImporters);
            }
            return Json(list);
        }

        [HttpGet]
        public async Task<IActionResult> GetFreightTerms()
        {
            var list = new List<dynamic>();
            if (_paymentTermRepository != null)
            {
                var dbPaymentTerms = await _paymentTermRepository.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.PaymentTermsName))
                    .OrderBy(x => x.PaymentTermsName)
                    .Select(x => new { id = x.PaymentTermsId, name = x.PaymentTermsName })
                    .ToListAsync();
                list.AddRange(dbPaymentTerms);
            }
            if (!list.Any())
            {
                list.AddRange(new[]
                {
                    new { id = "Prepaid", name = "Prepaid" },
                    new { id = "Collect", name = "Collect" },
                    new { id = "Port to Port", name = "Port to Port" },
                    new { id = "Door to Door", name = "Door to Door" }
                });
            }
            return Json(list);
        }

        #endregion
    }
}