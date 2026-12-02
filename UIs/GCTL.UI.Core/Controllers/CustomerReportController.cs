using GCTL.Core.Data;
using GCTL.Core.ViewModels.CustomerReport;
using GCTL.Data.Models;
using GCTL.Service.CustomerReport;
using GCTL.UI.Core.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace GCTL.UI.Core.Controllers
{
    public class CustomerReportController : BaseController
    {
        #region Fields & Constructor
        private readonly ICustomerReportService _customerReportService;
        private readonly IRepository<SalesCustomer> caDefCustomerRepository;

        public CustomerReportController(
            ICustomerReportService customerReportService,
            IRepository<SalesCustomer> caDefCustomerRepository)
        {
            _customerReportService = customerReportService;
            this.caDefCustomerRepository = caDefCustomerRepository;
        }

        #endregion

        #region Index View

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var hasPermission = await _customerReportService.PagePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            await PopulateDropdowns();

            var gridModel = new GridModel
            {
                GridId = "customerReportTable",
                AjaxUrl = Url.Action("GetData", "CustomerReport"),
                AjaxMethod = "POST",
                ServerSide = false,
                Bordered = true,
                CheckAllId = "chkSelectAllCustomers",
                CheckboxClass = "chk-customer-item",
                CheckColumnData = "customerId",
                Compact = true,
                CustomGridWrapper = false,
                DefaultPageLength = 10,
                Hover = true,
                ShowCheckbox = true,
                ShowRowNumbers = false,
                ShowSearchBox = true,
                ShowPagination = true,
                Striped = true,
                Columns = new List<GridColumn>
                {
                    new() { Data = "customerId",    Header = "Customer ID",    Width = "6%",  Align = "center", RenderFn = "renderCustomerId" },
                    new() { Data = "name",          Header = "Name",           Width = "15%", Align = "left",   RenderFn = "renderAlignLeft" },
                    new() { Data = "address",       Header = "Address",        Width = "20%", Align = "left",   RenderFn = "renderAlignLeft" },
                    new() { Data = "phone",         Header = "Phone",          Width = "6%",  Align = "center" },
                    new() { Data = "fax",           Header = "Fax",            Width = "6%",  Align = "center" },
                    new() { Data = "email",         Header = "Email",          Width = "12%", Align = "center" },
                    new() { Data = "photo",         Header = "Photo",          Width = "5%",  Align = "center", RenderFn = "renderPhoto", Sortable = false },
                    new() { Data = "contactPerson", Header = "Contact Person", Width = "25%", Align = "left",   RenderFn = "renderContactPerson" }
                }

            };

            return View(gridModel);
        }

        private async Task PopulateDropdowns()
        {
            try
            {
                var customers = (await caDefCustomerRepository.GetAllAsync())?.ToList() ?? new List<SalesCustomer>();
                var customerList = customers
                    .Where(x => !string.IsNullOrWhiteSpace(x.CustomerId) && !string.IsNullOrWhiteSpace(x.CustomerName))
                    .OrderBy(x => x.CustomerName)
                    .Select(x => new SelectListItem
                    {
                        Value = x.CustomerId,
                        Text = x.CustomerName
                    })
                    .ToList();
                ViewBag.Customers = new SelectList(customerList, "Value", "Text");

                var customerTypeList = new List<SelectListItem>
                {
                    new SelectListItem { Value = "1", Text = "In House" },
                    new SelectListItem { Value = "0", Text = "General" }
                };

                var extraTypes = customers
                    .Where(x => !string.IsNullOrWhiteSpace(x.CustomerType))
                    .Select(x => x.CustomerType.Trim())
                    .Distinct()
                    .Where(t => t != "0" && t != "1")
                    .OrderBy(t => t)
                    .Select(t => new SelectListItem { Value = t, Text = t });

                customerTypeList.AddRange(extraTypes);

                ViewBag.CustomerTypes = new SelectList(customerTypeList, "Value", "Text");

                ViewBag.ExportFormats = new SelectList(new List<SelectListItem>
                {
                    new SelectListItem { Value = "", Text = "Select Exp. Format" },
                    new SelectListItem { Value = "Preview", Text = "Preview" },
                    new SelectListItem { Value = "PDF", Text = "PDF" },
                    new SelectListItem { Value = "Excel", Text = "Excel" },
                    new SelectListItem { Value = "CSV", Text = "CSV" }
                }, "Value", "Text");
            }
            catch
            {
                ViewBag.Customers = new SelectList(new List<string>());
                ViewBag.CustomerTypes = new SelectList(new List<string>());
                ViewBag.ExportFormats = new SelectList(new List<string>());
            }
        }

        #endregion

        #region AJAX Data Endpoint

        [HttpPost]
        public async Task<IActionResult> GetData(CustomerReportFilterDto? filter)
        {
            try
            {
                if (filter == null || (filter.CustomerId == null && filter.CustomerTypeId == null))
                {
                    if (Request.HasJsonContentType())
                    {
                        filter = await Request.ReadFromJsonAsync<CustomerReportFilterDto>();
                    }
                }
                filter ??= new CustomerReportFilterDto();

                if (Request.HasFormContentType)
                {
                    var form = Request.Form;
                    if ((filter.CustomerId == null || !filter.CustomerId.Any()) && form.TryGetValue("customerId", out var cIds))
                    {
                        filter.CustomerId = cIds.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                    }
                    if ((filter.CustomerTypeId == null || !filter.CustomerTypeId.Any()) && form.TryGetValue("customerTypeId", out var ctIds))
                    {
                        filter.CustomerTypeId = ctIds.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                    }
                }

                // grid er jonno binary bytes lagbe na, shudhu URL
                var data = await _customerReportService.GetCustomerReportDataAsync(filter, loadBinaryContent: false);

                int total = data.Count;

                var typeCounts = data
                    .Where(x => !string.IsNullOrWhiteSpace(x.CustomerTypeId))
                    .GroupBy(x => x.CustomerTypeId.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

                // exact match ("10" er jonno "1" match korbe na)
                int inHouse = typeCounts.TryGetValue("1", out var ih) ? ih : 0;
                int general = typeCounts.TryGetValue("0", out var gn) ? gn : 0;

                var responseData = data.Select((d, idx) => new
                {
                    sn = idx + 1,
                    customerId = d.CustomerId,
                    name = d.CustomerName,
                    address = d.CustomerAddress,
                    phone = d.Phone,
                    fax = d.Fax,
                    email = d.Email,
                    photo = d.PhotoUrl,   // base64 ar pathano hobe na
                    contactPerson = d.ContactPerson,
                    designation = d.Designation,
                    customerType = d.CustomerType,
                    companyCode = d.CompanyCode,
                    companyName = d.CompanyName,
                    companyAddress1 = d.CompanyAddress1
                });

                return Json(new
                {
                    success = true,
                    total,
                    inHouse,
                    general,
                    customerType = typeCounts.Count,
                    typeCounts,
                    data = responseData
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = ex.Message,
                    total = 0,
                    inHouse = 0,
                    general = 0,
                    customerType = 0,
                    data = new List<object>()
                });
            }
        }

        // Customer Type select korle customer dropdown e oi type er customer load hobe
        [HttpGet]
        public async Task<IActionResult> GetCustomersByType([FromQuery] List<string>? customerTypeId)
        {
            var items = await _customerReportService.GetCustomerLookupAsync(customerTypeId);
            return Json(items.Select(x => new { value = x.Value, text = x.Text }));
        }

        #endregion

        #region Preview PDF (Inline stream for browser iframe)

        [HttpGet]
        public async Task<IActionResult> PreviewPdf([FromQuery] CustomerReportFilterDto filter)
        {
            try
            {
                filter ??= new CustomerReportFilterDto();

                if (Request.Query.TryGetValue("SelectedCustomerIds", out var selIds) && (filter.SelectedCustomerIds == null || !filter.SelectedCustomerIds.Any()))
                {
                    filter.SelectedCustomerIds = selIds.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                }

                var bytes = await _customerReportService.GeneratePdfReportAsync(filter);
                return File(bytes, "application/pdf");
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Error generating PreviewPdf in CustomerReportController");
                return BadRequest(new { message = ex.Message });
            }
        }

        #endregion

        #region Export Action

        [HttpGet]
        public async Task<IActionResult> Export([FromQuery] CustomerReportFilterDto filter, [FromQuery] string exportFormat = "PDF")
        {
            try
            {
                filter ??= new CustomerReportFilterDto();

                if (string.IsNullOrWhiteSpace(exportFormat))
                {
                    exportFormat = "PDF";
                }

                if (Request.Query.TryGetValue("SelectedCustomerIds", out var selIds) && (filter.SelectedCustomerIds == null || !filter.SelectedCustomerIds.Any()))
                {
                    filter.SelectedCustomerIds = selIds.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                }

                var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                if (string.Equals(exportFormat, "Excel", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = await _customerReportService.GenerateExcelReportAsync(filter);
                    return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"CustomerReport_{timestamp}.xlsx");
                }
                else if (string.Equals(exportFormat, "CSV", StringComparison.OrdinalIgnoreCase))
                {
                    var bytes = await _customerReportService.GenerateCsvReportAsync(filter);
                    return File(bytes, "text/csv; charset=utf-8", $"CustomerReport_{timestamp}.csv");
                }
                else
                {
                    // Default fallback to PDF
                    var bytes = await _customerReportService.GeneratePdfReportAsync(filter);
                    return File(bytes, "application/pdf", $"CustomerReport_{timestamp}.pdf");
                }
            }
            catch (Exception ex)
            {
                return BadRequest($"Report export failed: {ex.Message}");
            }
        }

        #endregion

    }
}
