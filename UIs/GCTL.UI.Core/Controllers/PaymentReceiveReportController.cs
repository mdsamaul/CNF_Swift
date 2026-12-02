using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using GCTL.Core.ViewModels.PaymentReceiveReport;
using GCTL.Service.PaymentReceiveReport;
using GCTL.UI.Core.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace GCTL.UI.Core.Controllers
{
    public class PaymentReceiveReportController : BaseController
    {
        private readonly IPaymentReceiveReportService _paymentReceiveService;

        public PaymentReceiveReportController(IPaymentReceiveReportService paymentReceiveService) : base()
        {
            _paymentReceiveService = paymentReceiveService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            try
            {
                var vm = await _paymentReceiveService.GetFilterOptionsAsync();
                ViewBag.CustomerTypes = vm.CustomerTypes;
                ViewBag.Districts = vm.Districts;
                ViewBag.Thanas = vm.Thanas;
                ViewBag.Employees = vm.Employees;
                ViewBag.PaymentTypes = vm.PaymentTypes;
                ViewBag.PaymentModes = vm.PaymentModes;
                ViewBag.PaymentStatuses = vm.PaymentStatuses;
                ViewBag.ExportFormats = new SelectList(new List<string> { "Preview", "PDF", "Excel" });
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Error initializing PaymentReceiveReport Index");
                ViewBag.CustomerTypes = new List<SelectListItem>();
                ViewBag.Districts = new List<SelectListItem>();
                ViewBag.Thanas = new List<SelectListItem>();
                ViewBag.Employees = new List<SelectListItem>();
                ViewBag.PaymentTypes = new List<SelectListItem>();
                ViewBag.PaymentModes = new List<SelectListItem>();
                ViewBag.PaymentStatuses = new List<SelectListItem>();
                ViewBag.ExportFormats = new SelectList(new List<string> { "Preview", "PDF", "Excel" });
            }

            var gridModel = CreateGridModel(Url.Action("GetGridData", "PaymentReceiveReport")!);
            return View(gridModel);
        }

        [HttpPost]
        public async Task<IActionResult> GetGridData(PaymentReceiveReportFilter filter)
        {
            int draw = 1;
            try
            {
                filter ??= new PaymentReceiveReportFilter();
                int start = 0;
                int length = 10;
                string searchTerm = string.Empty;
                string sortColumn = string.Empty;
                string sortDir = "desc";

                if (Request.HasFormContentType)
                {
                    var form = Request.Form;
                    if (!string.IsNullOrEmpty(form["fromDate"])) filter.FromDate = form["fromDate"];
                    if (!string.IsNullOrEmpty(form["toDate"])) filter.ToDate = form["toDate"];
                    if (!string.IsNullOrEmpty(form["customerTypeId"])) filter.CustomerTypeId = form["customerTypeId"];
                    if (!string.IsNullOrEmpty(form["district"])) filter.District = form["district"];
                    if (!string.IsNullOrEmpty(form["employeeId"])) filter.EmployeeId = form["employeeId"];
                    if (!string.IsNullOrEmpty(form["paymentTypeId"])) filter.PaymentTypeId = form["paymentTypeId"];
                    if (!string.IsNullOrEmpty(form["paymentModeId"])) filter.PaymentModeId = form["paymentModeId"];
                    if (!string.IsNullOrEmpty(form["paymentStatus"])) filter.PaymentStatus = form["paymentStatus"];
                    if (!string.IsNullOrEmpty(form["selectedPaymentReceiveNos"])) filter.SelectedPaymentReceiveNos = form["selectedPaymentReceiveNos"];

                    if (int.TryParse(form["draw"], out int d)) draw = d;
                    if (int.TryParse(form["start"], out int s) && s >= 0) start = s;
                    if (int.TryParse(form["length"], out int l)) length = l;

                    searchTerm = !string.IsNullOrWhiteSpace(form["searchTerm"])
                        ? form["searchTerm"].ToString().Trim()
                        : form["search[value]"].ToString().Trim();

                    var orderColIdx = form["order[0][column]"].ToString();
                    var orderDir = form["order[0][dir]"].ToString();
                    if (!string.IsNullOrWhiteSpace(form["sortColumn"]))
                        sortColumn = form["sortColumn"].ToString().Trim();
                    else if (!string.IsNullOrWhiteSpace(orderColIdx))
                        sortColumn = form[$"columns[{orderColIdx}][data]"].ToString().Trim();

                    if (!string.IsNullOrWhiteSpace(form["sortOrder"]))
                        sortDir = form["sortOrder"].ToString().Trim();
                    else if (!string.IsNullOrWhiteSpace(orderDir))
                        sortDir = orderDir.Trim();
                }

                var (items, summary) = await _paymentReceiveService.GetGridDataAsync(filter);
                var allItems = items ?? new List<PaymentReceiveReportItemDTO>();
                int recordsTotal = allItems.Count;

                // Server-side Search
                IEnumerable<PaymentReceiveReportItemDTO> query = allItems;
                bool hasSearch = !string.IsNullOrWhiteSpace(searchTerm);
                if (hasSearch)
                {
                    var term = searchTerm;
                    query = query.Where(x =>
                        (x.PaymentReceiveNo?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.PaymentReceiveDate?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.CustomerID?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.Customer?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.CustomerType?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.BillingAddress?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.Employee?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.InvoiceNoList?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.PaymentType?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.PaymentMode?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.ChequeNo?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.DepositBankAccount?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (x.PaymentStatus?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        x.PaymentAmount.ToString("F2", CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase));
                }

                var filteredList = query.ToList();
                int recordsFiltered = filteredList.Count;

                // Recompute Summary when search box filters rows
                if (hasSearch)
                {
                    summary = new PaymentReceiveReportSummaryDTO
                    {
                        TotalTransactions = filteredList.Count,
                        TotalReceivedAmount = filteredList.Sum(x => x.PaymentAmount),
                        TotalBankFee = filteredList.Sum(x => x.BankFeeOnlineCharge),
                        RegularAmount = filteredList.Where(x => (x.PaymentType ?? "").IndexOf("Regular", StringComparison.OrdinalIgnoreCase) >= 0).Sum(x => x.PaymentAmount),
                        AdvanceAmount = filteredList.Where(x => (x.PaymentType ?? "").IndexOf("Advance", StringComparison.OrdinalIgnoreCase) >= 0).Sum(x => x.PaymentAmount)
                    };
                }

                // Server-side Sorting
                if (!string.IsNullOrWhiteSpace(sortColumn))
                {
                    bool isDesc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);
                    static DateTime ParseDmy(string? d) =>
                        DateTime.TryParseExact(d?.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                            ? dt
                            : DateTime.MinValue;

                    filteredList = sortColumn.ToLowerInvariant() switch
                    {
                        "paymentreceiveno" => isDesc ? filteredList.OrderByDescending(x => x.PaymentReceiveNo).ToList() : filteredList.OrderBy(x => x.PaymentReceiveNo).ToList(),
                        "paymentreceivedate" => isDesc ? filteredList.OrderByDescending(x => ParseDmy(x.PaymentReceiveDate)).ToList() : filteredList.OrderBy(x => ParseDmy(x.PaymentReceiveDate)).ToList(),
                        "customerid" => isDesc ? filteredList.OrderByDescending(x => x.CustomerID).ToList() : filteredList.OrderBy(x => x.CustomerID).ToList(),
                        "customer" => isDesc ? filteredList.OrderByDescending(x => x.Customer).ToList() : filteredList.OrderBy(x => x.Customer).ToList(),
                        "customertype" => isDesc ? filteredList.OrderByDescending(x => x.CustomerType).ToList() : filteredList.OrderBy(x => x.CustomerType).ToList(),
                        "billingaddress" => isDesc ? filteredList.OrderByDescending(x => x.BillingAddress).ToList() : filteredList.OrderBy(x => x.BillingAddress).ToList(),
                        "employee" => isDesc ? filteredList.OrderByDescending(x => x.Employee).ToList() : filteredList.OrderBy(x => x.Employee).ToList(),
                        "invoicenolist" => isDesc ? filteredList.OrderByDescending(x => x.InvoiceNoList).ToList() : filteredList.OrderBy(x => x.InvoiceNoList).ToList(),
                        "paymenttype" => isDesc ? filteredList.OrderByDescending(x => x.PaymentType).ToList() : filteredList.OrderBy(x => x.PaymentType).ToList(),
                        "paymentmode" => isDesc ? filteredList.OrderByDescending(x => x.PaymentMode).ToList() : filteredList.OrderBy(x => x.PaymentMode).ToList(),
                        "paymentamount" => isDesc ? filteredList.OrderByDescending(x => x.PaymentAmount).ToList() : filteredList.OrderBy(x => x.PaymentAmount).ToList(),
                        "bankfeeonlinecharge" => isDesc ? filteredList.OrderByDescending(x => x.BankFeeOnlineCharge).ToList() : filteredList.OrderBy(x => x.BankFeeOnlineCharge).ToList(),
                        "chequeno" => isDesc ? filteredList.OrderByDescending(x => x.ChequeNo).ToList() : filteredList.OrderBy(x => x.ChequeNo).ToList(),
                        "chequedate" => isDesc ? filteredList.OrderByDescending(x => ParseDmy(x.ChequeDate)).ToList() : filteredList.OrderBy(x => ParseDmy(x.ChequeDate)).ToList(),
                        "depositbankaccount" => isDesc ? filteredList.OrderByDescending(x => x.DepositBankAccount).ToList() : filteredList.OrderBy(x => x.DepositBankAccount).ToList(),
                        "maturitydate" => isDesc ? filteredList.OrderByDescending(x => ParseDmy(x.MaturityDate)).ToList() : filteredList.OrderBy(x => ParseDmy(x.MaturityDate)).ToList(),
                        "paymentstatus" => isDesc ? filteredList.OrderByDescending(x => x.PaymentStatus).ToList() : filteredList.OrderBy(x => x.PaymentStatus).ToList(),
                        _ => filteredList
                    };
                }

                // Server-side Pagination (-1 means All)
                var pagedData = length > 0
                    ? filteredList.Skip(start).Take(length).ToList()
                    : filteredList;

                return Json(new
                {
                    draw,
                    recordsTotal,
                    recordsFiltered,
                    data = pagedData,
                    summary = summary ?? new PaymentReceiveReportSummaryDTO()
                });
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Error fetching grid data in PaymentReceiveReportController");
                return Json(new
                {
                    draw,
                    recordsTotal = 0,
                    recordsFiltered = 0,
                    data = new List<PaymentReceiveReportItemDTO>(),
                    summary = new PaymentReceiveReportSummaryDTO()
                });
            }
        }

        [HttpGet]
        public async Task<IActionResult> PreviewPdf([FromQuery] PaymentReceiveReportFilter filter)
        {
            try
            {
                var pdfBytes = await _paymentReceiveService.GeneratePdfReportAsync(filter);
                return File(pdfBytes, "application/pdf");
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Error generating PreviewPdf in PaymentReceiveReportController");
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> Export([FromQuery] PaymentReceiveReportFilter filter, [FromQuery] string format)
        {
            try
            {
                if (string.Equals(format, "excel", StringComparison.OrdinalIgnoreCase))
                {
                    var excelBytes = await _paymentReceiveService.ExportExcelAsync(filter);
                    string fileName = $"PaymentReceiveReport_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";
                    return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
                }

                var pdfBytes = await _paymentReceiveService.GeneratePdfReportAsync(filter);
                string pdfFileName = $"PaymentReceiveReport_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";
                return File(pdfBytes, "application/pdf", pdfFileName);
            }
            catch (Exception ex)
            {
                Serilog.Log.Error(ex, "Error exporting file in PaymentReceiveReportController");
                return BadRequest(new { message = ex.Message });
            }
        }

        private GridModel CreateGridModel(string loadUrl)
        {
            return new GridModel
            {
                GridId = "paymentReceiveReportTable",
                AjaxUrl = loadUrl,
                AjaxMethod = "POST",
                ServerSide = true,
                PageLengths = new[] { 5, 10, 25, 100, -1 },
                DefaultPageLength = 10,
                Bordered = true,
                Hover = true,
                ShowCheckbox = true,
                CheckAllId = "chkSelectAllPayments",
                CheckboxClass = "chk-payment-item",
                CheckColumnData = "paymentReceiveNo",
                ShowPagination = true,
                ShowSearchBox = true,
                ShowRowNumbers = false,
                ShowSkeletonLoading = false,
                Striped = true,
                FooterHtml = "<tfoot><tr><th colspan=\"11\" class=\"text-end fw-bold\">Total:</th><th id=\"footerPaymentAmount\" class=\"text-end fw-bold\">0.00</th><th id=\"footerBankFee\" class=\"text-end fw-bold\">0.00</th><th colspan=\"5\"></th></tr></tfoot>",
                Columns = new List<GridColumn>
                {
                    new GridColumn { Data = "paymentReceiveNo", Header = "Payment Receive No.", Width = "110px", Align = "center", SortField = "PaymentReceiveNo" },
                    new GridColumn { Data = "paymentReceiveDate", Header = "Date", Width = "75px", Align = "center", SortField = "PaymentReceiveDate" },
                    new GridColumn { Data = "customerID", Header = "Customer ID", Width = "80px", Align = "center", SortField = "CustomerID" },
                    new GridColumn { Data = "customer", Header = "Customer", Width = "150px", Align = "left", SortField = "Customer" },
                    new GridColumn { Data = "customerType", Header = "Customer Type", Width = "90px", Align = "center", SortField = "CustomerType" },
                    new GridColumn { Data = "billingAddress", Header = "Billing Address", Width = "160px", Align = "left", SortField = "BillingAddress" },
                    new GridColumn { Data = "employee", Header = "Employee", Width = "110px", Align = "left", SortField = "Employee" },
                    new GridColumn { Data = "invoiceNoList", Header = "Invoice No./List", Width = "130px", Align = "left", SortField = "InvoiceNoList", RenderFn = "renderInvoiceList" },
                    new GridColumn { Data = "paymentType", Header = "Payment Type", Width = "85px", Align = "center", SortField = "PaymentType" },
                    new GridColumn { Data = "paymentMode", Header = "Payment Mode", Width = "85px", Align = "center", SortField = "PaymentMode" },
                    new GridColumn { Data = "paymentAmount", Header = "Payment Amount", Width = "95px", Align = "right", SortField = "PaymentAmount", RenderFn = "formatCurrency" },
                    new GridColumn { Data = "bankFeeOnlineCharge", Header = "Bank Fee", Width = "75px", Align = "right", SortField = "BankFeeOnlineCharge", RenderFn = "formatCurrency" },
                    new GridColumn { Data = "chequeNo", Header = "Cheque No.", Width = "80px", Align = "center", SortField = "ChequeNo" },
                    new GridColumn { Data = "chequeDate", Header = "Cheque Date", Width = "75px", Align = "center", SortField = "ChequeDate" },
                    new GridColumn { Data = "depositBankAccount", Header = "Deposit Bank A/C", Width = "150px", Align = "left", SortField = "DepositBankAccount" },
                    new GridColumn { Data = "maturityDate", Header = "Maturity Date", Width = "75px", Align = "center", SortField = "MaturityDate" },
                    new GridColumn { Data = "paymentStatus", Header = "Status", Width = "80px", Align = "center", SortField = "PaymentStatus", RenderFn = "renderPaymentStatus" }
                }
            };
        }
    }
}

