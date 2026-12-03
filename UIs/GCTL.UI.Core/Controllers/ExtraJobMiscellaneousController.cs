using GCTL.Core.DataTables;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.ExtraJobMiscellaneous;
using GCTL.Service.ExtraJobMiscellaneous;
using GCTL.UI.Core.Filters;
using GCTL.UI.Core.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace GCTL.UI.Core.Controllers
{
    [Authorize]
    public class ExtraJobMiscellaneousController : BaseController
    {
        private readonly IExtraJobMiscellaneousService _service;

        public ExtraJobMiscellaneousController(IExtraJobMiscellaneousService service)
        {
            _service = service;
        }

        [ModulePermission]
        public async Task<IActionResult> Index()
        {
            ViewBag.NextEjmid = await _service.GetNextEjmidAsync();
            ViewBag.CreationDate = DateTime.Now.ToString("dd/MM/yyyy");
            ViewBag.Customers = new SelectList(await _service.GetCustomerOptionsAsync(), "Value", "Text");
            ViewBag.ExpenseTypes = new SelectList(await _service.GetExpenseTypeOptionsAsync(), "Value", "Text");
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetNextId()
        {
            var nextId = await _service.GetNextEjmidAsync();
            return Ok(new { ejmid = nextId, creationDate = DateTime.Now.ToString("dd/MM/yyyy") });
        }

        [HttpPost]
        public async Task<IActionResult> GetJobList(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
            string searchTerm = "",
            string sortColumn = "",
            string sortOrder = "desc",
            string customerId = "",
            string expenseTypeId = "")
        {
            try
            {
                var request = new PaginationRequest
                {
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    SearchTerm = searchTerm,
                    SortColumn = sortColumn,
                    SortOrder = sortOrder
                };

                var result = await _service.GetJobListAsync(request, customerId, expenseTypeId);
                return Ok(new
                {
                    draw,
                    data = result.Data ?? new List<ExtraJobMiscellaneousJobItemVM>(),
                    recordsTotal = result.TotalCount,
                    recordsFiltered = result.FilteredCount
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Failed to load job list.", error = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> GetSavedList(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
            string searchTerm = "",
            string sortColumn = "tc",
            string sortOrder = "desc")
        {
            try
            {
                var request = new PaginationRequest
                {
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    SearchTerm = searchTerm,
                    SortColumn = sortColumn,
                    SortOrder = sortOrder
                };

                var result = await _service.GetSavedListAsync(request, LoginInfo?.EmployeeId);
                return Ok(new
                {
                    draw,
                    data = result.Data ?? new List<ExtraJobMiscellaneousListItemVM>(),
                    recordsTotal = result.TotalCount,
                    recordsFiltered = result.FilteredCount
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Failed to load saved records.", error = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetById(string ejmid)
        {
            if (string.IsNullOrWhiteSpace(ejmid))
                return BadRequest(new { message = "EJMID is required." });

            var detail = await _service.GetByEjmidAsync(ejmid);
            if (detail == null)
                return NotFound(new { message = "Record not found." });

            return Ok(detail);
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] ExtraJobMiscellaneousSaveVM model)
        {
            try
            {
                if (model == null)
                    return BadRequest(new { success = false, message = "Invalid request data." });

                model.ToAudit(LoginInfo);
                model.CompanyCode = LoginInfo?.CompanyCode ?? "001";
                model.EmployeeId = LoginInfo?.EmployeeId ?? string.Empty;

                var result = await _service.SaveOrUpdateAsync(model);
                return Ok(new { success = result.Success, message = result.Message, ejmid = result.Ejmid });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = $"Save failed: {ex.Message}" });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Delete([FromBody] List<string> ejmids)
        {
            try
            {
                var result = await _service.DeleteBulkAsync(ejmids);
                return Ok(new { success = result.Success, message = result.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = $"Delete failed: {ex.Message}" });
            }
        }
    }
}
