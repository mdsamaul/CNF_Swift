using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.ClearAndF.BillAdjustment;
using GCTL.Service.BillAdjustment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Logging;

namespace GCTL.UI.Core.Controllers.CNFBill
{
    [Authorize]
    public class BillAdjustmentController : BaseController
    {
        private readonly IBillAdjustmentService _billAdjustmentService;
        private readonly ILogger<BillAdjustmentController> _logger;

        public BillAdjustmentController(
            IBillAdjustmentService billAdjustmentService,
            ILogger<BillAdjustmentController> logger)
        {
            _billAdjustmentService = billAdjustmentService;
            _logger = logger;
        }

        // GET: /BillAdjustment or /BillAdjustment/Index
        [HttpGet]
        [Route("BillAdjustment")]
        [Route("BillAdjustment/Index")]
        public async Task<IActionResult> Index()
        {
            ViewData["Title"] = "Bill Adjustment Entry";
            try
            {
                var heads = await _billAdjustmentService.GetChcHeadsAsync();
                ViewBag.Head = new SelectList(heads.Select(e => new { id = e.ChcId, name = e.ChcHead }), "id", "name");
                ViewBag.ChcHeadsJson = JsonSerializer.Serialize(heads.Select(e => new {
                    chcId = e.ChcId,
                    chcHead = e.ChcHead,
                    description = e.Description,
                    isReceiptable = e.IsReceiptable
                }));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not pre-load charge heads for BillAdjustment/Index.");
                ViewBag.Head = new SelectList(Enumerable.Empty<object>());
                ViewBag.ChcHeadsJson = "[]";
            }
            return View();
        }

        // GET: /BillAdjustment/GetApprovedBills?dateFrom=...&dateTo=...&searchTerm=...
        [HttpGet]
        [Route("BillAdjustment/GetApprovedBills")]
        public async Task<IActionResult> GetApprovedBills(string? dateFrom, string? dateTo, string? searchTerm)
        {
            try
            {
                DateTime? parsedFrom = ParseDate(dateFrom);
                DateTime? parsedTo = ParseDate(dateTo);
                // In C&F bill adjust, bills are loaded across the company without blocking on code mismatches (e.g. '001' vs CompanyName text)
                var bills = await _billAdjustmentService.GetApprovedBillsAsync(parsedFrom, parsedTo, searchTerm, null);
                return Json(new { success = true, data = bills, message = "Approved bills loaded." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"Failed to load approved bills: {ex.Message}" });
            }
        }

        // GET: /BillAdjustment/GetBillDetails?billNo=...
        [HttpGet]
        [Route("BillAdjustment/GetBillDetails")]
        public async Task<IActionResult> GetBillDetails(string billNo)
        {
            if (string.IsNullOrWhiteSpace(billNo))
                return Json(new { success = false, message = "Bill number is required." });

            try
            {
                var data = await _billAdjustmentService.GetBillDetailsByBillNoAsync(billNo);
                if (data == null)
                    return Json(new { success = false, message = $"No information found for Bill No '{billNo}'." });

                return Json(new { success = true, data = data, message = "Bill details loaded successfully." });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"Error loading bill details: {ex.Message}" });
            }
        }

        // GET: /BillAdjustment/GetNextAdjustmentNo?adjustmentType=Credit Note
        [HttpGet]
        [Route("BillAdjustment/GetNextAdjustmentNo")]
        public async Task<IActionResult> GetNextAdjustmentNo(string? adjustmentType)
        {
            try
            {
                var nextNo = await _billAdjustmentService.GetNextAdjustmentNoAsync(adjustmentType ?? "Credit Note");
                return Json(new { success = true, adjustmentNo = nextNo });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // GET: /BillAdjustment/GetChcHeads
        [HttpGet]
        [Route("BillAdjustment/GetChcHeads")]
        public async Task<IActionResult> GetChcHeads()
        {
            try
            {
                var heads = await _billAdjustmentService.GetChcHeadsAsync();
                return Json(new { success = true, data = heads });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST: /BillAdjustment/Save or /BillAdjustment/SaveAdjustment
        [HttpPost]
        [Route("BillAdjustment/Save")]
        [Route("BillAdjustment/SaveAdjustment")]
        public async Task<IActionResult> SaveAdjustment([FromBody] BillAdjustmentSaveRequestDto? model)
        {
            if (model == null)
            {
                // Fallback attempt: read raw JSON stream if ASP.NET Core body deserializer produced null
                try
                {
                    Request.EnableBuffering();
                    if (Request.Body.CanSeek)
                    {
                        Request.Body.Position = 0;
                    }
                    using var reader = new StreamReader(Request.Body, System.Text.Encoding.UTF8, leaveOpen: true);
                    var rawBody = await reader.ReadToEndAsync();
                    if (!string.IsNullOrWhiteSpace(rawBody))
                    {
                        var options = new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true,
                            NumberHandling = JsonNumberHandling.AllowReadingFromString
                        };
                        options.Converters.Add(new StringOrNumberConverter());
                        options.Converters.Add(new FlexibleDateTimeConverter());
                        model = JsonSerializer.Deserialize<BillAdjustmentSaveRequestDto>(rawBody, options);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to deserialize raw request body fallback in SaveAdjustment.");
                }
            }

            if (model == null)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => !string.IsNullOrWhiteSpace(e.ErrorMessage) ? e.ErrorMessage : e.Exception?.Message)
                    .Where(m => !string.IsNullOrWhiteSpace(m))
                    .ToList();

                string errorDetails = errors.Count > 0 
                    ? string.Join("; ", errors) 
                    : "No adjustment data was received by the server. Please check your inputs and try again.";

                return Json(new CommonReturnViewModel
                {
                    Success = false,
                    Message = errorDetails
                });
            }

            if (!ModelState.IsValid)
            {
                var firstError = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .FirstOrDefault(err => !string.IsNullOrWhiteSpace(err)) ?? "Invalid request payload.";

                return Json(new CommonReturnViewModel
                {
                    Success = false,
                    Message = firstError
                });
            }

            try
            {
                // Inject audit & security metadata with safe defaults
                model.CompanyCode = !string.IsNullOrWhiteSpace(LoginInfo?.CompanyCode) ? LoginInfo.CompanyCode : "001";
                model.BranchCode = string.Empty;
                model.EmployeeId = !string.IsNullOrWhiteSpace(LoginInfo?.EmployeeId) ? LoginInfo.EmployeeId : "001";
                model.Luser = LoginInfo?.Username ?? User.Identity?.Name ?? "Admin";
                model.Lip = LoginInfo?.IPAddress ?? HttpContext.Connection.RemoteIpAddress?.ToString() ?? "::1";
                model.Lmac = LoginInfo?.MacAddress ?? string.Empty;

                var result = await _billAdjustmentService.SaveAdjustmentAsync(model);
                return Json(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Exception in SaveAdjustment for BillNo: {BillNo}", model?.BillNo);
                return Json(new CommonReturnViewModel
                {
                    Success = false,
                    Message = $"An error occurred while saving: {ex.Message}"
                });
            }
        }

        // GET: /BillAdjustment/GetDashboardData
        [HttpGet]
        [Route("BillAdjustment/GetDashboardData")]
        public async Task<IActionResult> GetDashboardData(string? dateFrom, string? dateTo, string? branch, string? mode, string? customer)
        {
            try
            {
                DateTime? parsedFrom = ParseDate(dateFrom);
                DateTime? parsedTo = ParseDate(dateTo);
                var response = await _billAdjustmentService.GetDashboardDataAsync(parsedFrom, parsedTo, branch, mode, customer);
                return Json(new
                {
                    success = true,
                    data = response.Rows,
                    rows = response.Rows,
                    kpis = response.KPIs,
                    branches = response.Branches,
                    modes = response.Modes,
                    customers = response.Customers,
                    dashboard = response
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading Bill Adjustment dashboard data.");
                return Json(new { success = false, message = ex.Message });
            }
        }

        private static DateTime? ParseDate(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = input.Trim();

            string[] formats = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "dd-MM-yyyy" };
            if (DateTime.TryParseExact(input, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                return dt;
            }

            if (DateTime.TryParse(input, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fallbackDt))
            {
                return fallbackDt;
            }

            return null;
        }

        // GET: /BillAdjustment/GetBillContext?billNo=...
        [HttpGet]
        [Route("BillAdjustment/GetBillContext")]
        public async Task<IActionResult> GetBillContext(string billNo)
        {
            if (string.IsNullOrWhiteSpace(billNo))
                return Json(new { success = false, message = "Bill No is required." });

            try
            {
                var context = await _billAdjustmentService.GetBillAdjustmentContextAsync(billNo.Trim());
                if (context == null)
                    return Json(new { success = false, message = $"Bill '{billNo}' not found." });

                return Json(new { success = true, data = context });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading Bill Adjustment context for Bill: {BillNo}", billNo);
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST / DELETE: /BillAdjustment/Delete or /BillAdjustment/Delete/{adjustmentNo}
        [HttpPost]
        [HttpDelete]
        [Route("BillAdjustment/Delete/{adjustmentNo}")]
        [Route("BillAdjustment/DeleteAdjustment/{adjustmentNo}")]
        public async Task<IActionResult> DeleteAdjustment(string adjustmentNo)
        {
            try
            {
                var result = await _billAdjustmentService.DeleteAdjustmentAsync(adjustmentNo);
                return Json(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting adjustment: {AdjustmentNo}", adjustmentNo);
                return Json(new CommonReturnViewModel
                {
                    Success = false,
                    Message = ex.Message
                });
            }
        }
    }
}
