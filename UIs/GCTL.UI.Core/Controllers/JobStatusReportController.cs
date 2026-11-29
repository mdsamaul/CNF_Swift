using GCTL.Core.ViewModels.JobStatusReport;
using GCTL.Service.CustomerRelationshipManagement.AddSalesCustomer;
using GCTL.Service.JobStatusReport;
using GCTL.Service.PortType;
using GCTL.Service.ShipmentMode;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.UI.Core.Controllers
{
    public class JobStatusReportController : BaseController
    {
        private readonly IJobStatusReportService _reportService;
        private readonly IShipmentMode _shipmentMode;
        private readonly IPortTypeService _portTypeService;
        private readonly ISalesCustomerService _customerService;

        public JobStatusReportController(
            IJobStatusReportService reportService,
            IShipmentMode shipmentMode,
            IPortTypeService portTypeService,
            ISalesCustomerService customerService) : base()
        {
            _reportService = reportService;
            _shipmentMode = shipmentMode;
            _portTypeService = portTypeService;
            _customerService = customerService;
        }

        #region Index View
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            await PopulateDropdowns();
            return View();
        }

        private async Task PopulateDropdowns()
        {
            try
            {
                var rawShipmentModes = await _shipmentMode.GetAllExpenseTypesAsync();
                var shipmentModes = rawShipmentModes?
                    .Where(x => !string.IsNullOrWhiteSpace(x.ExpenseTypeID) && !string.IsNullOrWhiteSpace(x.ExpenseType))
                    .ToList() ?? new();
                ViewBag.ShipmentModes = new SelectList(shipmentModes, "ExpenseTypeID", "ExpenseType");
                ViewBag.ShipmentModeList = shipmentModes;

                var rawPortTypes = await _portTypeService.SelectionPortTypeAsync();
                var portTypes = rawPortTypes?
                    .Where(x => !string.IsNullOrWhiteSpace(x.Code) && !string.IsNullOrWhiteSpace(x.Name))
                    .ToList();
                ViewBag.PortTypes = new SelectList(portTypes ?? Enumerable.Empty<GCTL.Core.ViewModels.Common.CommonSelectModel>(), "Code", "Name");

                var branches = await _reportService.GetBranchesAsync();
                ViewBag.Branches = new SelectList(branches ?? new(), "Code", "Name");

                var customers = await _customerService.SelectionCustomerAsync();
                var custList = customers?.Where(x => !string.IsNullOrWhiteSpace(x.Code) && !string.IsNullOrWhiteSpace(x.Name)).ToList() ?? new();
                ViewBag.Customers = new SelectList(custList, "Code", "Name");
                ViewBag.DefaultCustomerId = "";

                ViewBag.JobStatuses = new SelectList(new List<SelectListItem>
                {
                    new SelectListItem { Value = "", Text = "Job Status" },
                    new SelectListItem { Value = "Pending", Text = "Pending" },
                    new SelectListItem { Value = "In Transit", Text = "In Transit" },
                    new SelectListItem { Value = "Delivered", Text = "Delivered" }
                }, "Value", "Text");

                ViewBag.ExportFormats = new SelectList(new List<SelectListItem>
                {
                    new SelectListItem { Value = "", Text = "Select Exp. Format" },
                    new SelectListItem { Value = "PDF", Text = "PDF" },
                    new SelectListItem { Value = "Excel", Text = "Excel" },
                    new SelectListItem { Value = "CSV", Text = "CSV" }
                }, "Value", "Text");
            }
            catch
            {
                ViewBag.ShipmentModes = new SelectList(new List<string>());
                ViewBag.ShipmentModeList = new List<GCTL.Core.ViewModels.ShipmentModeVM>();
                ViewBag.PortTypes = new SelectList(new List<string>());
                ViewBag.Branches = new SelectList(new List<string>());
                ViewBag.Customers = new SelectList(new List<string>());
                ViewBag.JobStatuses = new SelectList(new List<string>());
                ViewBag.ExportFormats = new SelectList(new List<string>());
            }
        }
        #endregion

        #region AJAX Data Endpoint (Parallel Execution in Milliseconds)
        [HttpPost]
        public async Task<IActionResult> GetData([FromBody] JobStatusReportFilterVM filter)
        {
            try
            {
                filter ??= new JobStatusReportFilterVM();

                string activeMode = (filter.ActiveTab ?? "").Trim();
                string shipmentModeVal = (filter.ShipmentMode ?? "").Trim();

                // Accurately determine whether Sea or Air is requested (selected ShipmentMode takes priority over ActiveTab)
                bool isAirMode = await ResolveIsAirModeAsync(shipmentModeVal, activeMode);

                activeMode = isAirMode ? "Air" : "Sea";

                // Translate ShipmentMode if "Air" or "Sea" is selected
                string actualShipmentTypeId = "";
                if (!string.Equals(shipmentModeVal, "Air", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(shipmentModeVal, "Sea", StringComparison.OrdinalIgnoreCase))
                {
                    actualShipmentTypeId = shipmentModeVal;
                }

                var baseFilter = new JobStatusReportFilterVM
                {
                    FromDate = filter.FromDate,
                    ToDate = filter.ToDate,
                    BranchCode = filter.BranchCode,
                    CustomerId = filter.CustomerId,
                    ShipmentMode = actualShipmentTypeId,
                    PortType = filter.PortType,
                    ActiveTab = activeMode,
                    ReportOption = filter.ReportOption,
                    JobStatus = ""
                };

                List<SeaJobReportItemDTO> allSea = new();
                List<AirJobReportItemDTO> allAir = new();

                // When ShipmentMode is cleared (All Modes), fetch both Air and Sea so KPI counters match /Dashboard
                bool isAllModes = string.IsNullOrWhiteSpace(actualShipmentTypeId)
                    && !string.Equals(shipmentModeVal, "Air", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(shipmentModeVal, "Sea", StringComparison.OrdinalIgnoreCase);

                if (isAllModes)
                {
                    var airTask = _reportService.GetAirJobsAsync(baseFilter);
                    var seaTask = _reportService.GetSeaJobsAsync(baseFilter);
                    await Task.WhenAll(airTask, seaTask);
                    allAir = airTask.Result;
                    allSea = seaTask.Result;
                }
                else if (isAirMode)
                {
                    allAir = await _reportService.GetAirJobsAsync(baseFilter);
                }
                else
                {
                    allSea = await _reportService.GetSeaJobsAsync(baseFilter);
                }

                // Instant in-memory calculation of counters across all matching jobs
                int totalCount = allAir.Count + allSea.Count;
                int pendingCount = allAir.Count(x => x.StatusClass == "pending") + allSea.Count(x => x.StatusClass == "pending");
                int transitCount = allAir.Count(x => x.StatusClass == "transit") + allSea.Count(x => x.StatusClass == "transit");
                int deliveredCount = allAir.Count(x => x.StatusClass == "delivered") + allSea.Count(x => x.StatusClass == "delivered");

                // Filter by JobStatus if requested
                var seaJobs = allSea;
                var airJobs = allAir;
                string status = (filter.JobStatus ?? "").Trim().ToLower();

                if (!string.IsNullOrWhiteSpace(status))
                {
                    string? targetClass = status.Contains("pend") ? "pending"
                        : status.Contains("transit") ? "transit"
                        : status.Contains("deliver") ? "delivered"
                        : null;

                    if (targetClass != null)
                    {
                        if (allAir.Count > 0) airJobs = allAir.Where(x => x.StatusClass == targetClass).ToList();
                        if (allSea.Count > 0) seaJobs = allSea.Where(x => x.StatusClass == targetClass).ToList();
                    }
                }

                for (int i = 0; i < airJobs.Count; i++) airJobs[i].SlNo = i + 1;
                for (int i = 0; i < seaJobs.Count; i++) seaJobs[i].SlNo = i + 1;

                return Json(new
                {
                    success = true,
                    mode = activeMode,
                    total = totalCount,
                    pending = pendingCount,
                    transit = transitCount,
                    delivered = deliveredCount,
                    seaData = seaJobs,
                    airData = airJobs,
                    rawSeaData = allSea,
                    rawAirData = allAir,
                    airCount = allAir.Count,
                    seaCount = allSea.Count
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    mode = "Air",
                    message = ex.Message,
                    total = 0,
                    pending = 0,
                    transit = 0,
                    delivered = 0,
                    seaData = new List<SeaJobReportItemDTO>(),
                    airData = new List<AirJobReportItemDTO>()
                });
            }
        }
        #endregion

        #region Export Action
        [HttpGet]
        public async Task<IActionResult> Export([FromQuery] JobStatusReportFilterVM filter, [FromQuery] string exportFormat = "PDF", [FromQuery] bool download = false)
        {
            try
            {
                filter ??= new JobStatusReportFilterVM();
                string activeMode = (filter.ActiveTab ?? "").Trim();
                string shipmentModeVal = (filter.ShipmentMode ?? "").Trim();

                bool isAirMode = await ResolveIsAirModeAsync(shipmentModeVal, activeMode);

                filter.ActiveTab = isAirMode ? "Air" : "Sea";

                if (string.Equals(shipmentModeVal, "Air", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(shipmentModeVal, "Sea", StringComparison.OrdinalIgnoreCase))
                {
                    filter.ShipmentMode = "";
                }

                if (string.Equals(exportFormat, "Excel", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = await _reportService.ExportCachedAsync(filter, "Excel");
                    string fileName = $"JobStatusReport_{filter.ActiveTab}_{DateTime.Now:yyyyMMddHHmmss}.xlsx";
                    return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
                }
                else if (string.Equals(exportFormat, "CSV", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = await _reportService.ExportCachedAsync(filter, "CSV");
                    string fileName = $"JobStatusReport_{filter.ActiveTab}_{DateTime.Now:yyyyMMddHHmmss}.csv";
                    return File(bytes, "text/csv; charset=utf-8", fileName);
                }
                else
                {
                    // Default fallback to PDF
                    var bytes = await _reportService.ExportCachedAsync(filter, "PDF");
                    string fileName = $"JobStatusReport_{filter.ActiveTab}_{DateTime.Now:yyyyMMddHHmmss}.pdf";
                    if (!download)
                    {
                        Response.Headers["Content-Disposition"] = $"inline; filename=\"{fileName}\"";
                        return File(bytes, "application/pdf");
                    }
                    return File(bytes, "application/pdf", fileName);
                }
            }
            catch (Exception ex)
            {
                return BadRequest($"Report export failed: {ex.Message}");
            }
        }

        [HttpGet]
        public async Task<IActionResult> PreviewPdf([FromQuery] JobStatusReportFilterVM filter)
        {
            return await Export(filter, "PDF", download: false);
        }

        private async Task<bool> ResolveIsAirModeAsync(string shipmentModeVal, string activeMode)
        {
            if (!string.IsNullOrWhiteSpace(shipmentModeVal))
            {
                if (string.Equals(shipmentModeVal, "Air", StringComparison.OrdinalIgnoreCase))
                    return true;
                if (string.Equals(shipmentModeVal, "Sea", StringComparison.OrdinalIgnoreCase))
                    return false;

                try
                {
                    var modes = await _shipmentMode.GetAllExpenseTypesAsync();
                    var matched = modes?.FirstOrDefault(x =>
                        string.Equals((x.ExpenseTypeID ?? "").Trim(), shipmentModeVal, StringComparison.OrdinalIgnoreCase));

                    if (matched != null)
                    {
                        var transportId = (matched.transportModeTypeId ?? "").Trim();
                        if (transportId == "001") return true;
                        if (transportId == "002") return false;
                    }
                }
                catch
                {
                    // Fall back to known ID check if lookup fails
                }

                if (shipmentModeVal == "0001" || shipmentModeVal == "0002" || shipmentModeVal == "0003")
                    return true;

                return false;
            }

            if (string.Equals(activeMode, "Sea", StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }
        #endregion

    }
}
