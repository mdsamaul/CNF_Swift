using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GCTL.Core.DataTables;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.DeliveryPlanInfo;
using GCTL.Service.BranchesTypeInfo;
using GCTL.Service.DeliveryPlanInfo;
using GCTL.Service.PortName;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GCTL.UI.Core.Controllers
{
    [Authorize]
    public class DeliveryPlanInfoController : BaseController
    {
        private readonly IDeliveryPlanInfoService _service;
        private readonly IBranchTypeInfoService _branchService;
        private readonly IPortNameService _portService;

        public DeliveryPlanInfoController(
            IDeliveryPlanInfoService service,
            IBranchTypeInfoService branchService,
            IPortNameService portService) : base()
        {
            _service = service;
            _branchService = branchService;
            _portService = portService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewBag.NextDeliveryPlanId = await _service.GenerateNextDeliveryPlanIdAsync();
            return View();
        }

        #region Top Grid: Pending Job Entry List (OperationFund style)
        [HttpPost]
        public async Task<IActionResult> GetAllJobList(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 5,
            string searchTerm = "",
            string sortColumn = "JobDate",
            string sortOrder = "desc",
            string customerid = "",
            string shipmentmodeid = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "")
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

                var result = await _service.GetPendingJobsAsync(
                    request, customerid, shipmentmodeid, dateFrom, dateTo, branch, port, jobStatus);

                var hasData = result.Data?.Any() == true;
                return Ok(new
                {
                    draw,
                    data = hasData ? result.Data : new List<DeliveryPlanJobItemVM>(),
                    recordsTotal = result.TotalCount,
                    recordsFiltered = hasData ? result.FilteredCount : 0
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "An error occurred loading jobs.", error = ex.Message });
            }
        }
        #endregion

        #region Job Header & Next ID
        [HttpGet]
        public async Task<IActionResult> GetJobHeader(string jobNo)
        {
            var data = await _service.GetJobHeaderAsync(jobNo);
            return Json(data);
        }

        [HttpGet]
        public async Task<IActionResult> GetNextDeliveryPlanId()
        {
            var id = await _service.GenerateNextDeliveryPlanIdAsync();
            return Json(new { deliveryPlanId = id });
        }
        #endregion

        #region Bottom Grid & CRUD
        [HttpPost]
        public async Task<IActionResult> GetDeliveryPlans(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
            string searchTerm = "",
            string sortColumn = "Tc",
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

                var result = await _service.GetDeliveryPlansAsync(request);
                var hasData = result.Data?.Any() == true;

                return Ok(new
                {
                    draw,
                    data = hasData ? result.Data : new List<DeliveryPlanGridItemVM>(),
                    recordsTotal = result.TotalCount,
                    recordsFiltered = hasData ? result.FilteredCount : 0
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "An error occurred loading delivery plans.", error = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetById(string deliveryPlanId)
        {
            var data = await _service.GetByDeliveryPlanIdAsync(deliveryPlanId);
            if (data == null)
                return NotFound(new { success = false, message = "Delivery Plan not found." });

            return Json(data);
        }

        [HttpPost]
        public async Task<IActionResult> Save([FromBody] DeliveryPlanSetupVM model)
        {
            try
            {
                if (model == null)
                    return BadRequest(new { success = false, message = "Invalid request payload." });

                model.ToAudit(LoginInfo);
                var (success, message, planId) = await _service.SaveAsync(model);
                return Ok(new { success, message, deliveryPlanId = planId });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Error saving Delivery Plan.", error = ex.Message });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Delete([FromBody] List<string> deliveryPlanIds)
        {
            try
            {
                var audit = new DeliveryPlanSetupVM();
                audit.ToAudit(LoginInfo);
                var (success, message) = await _service.DeleteAsync(deliveryPlanIds, audit.Luser, audit.Lip);
                return Ok(new { success, message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Error deleting Delivery Plan.", error = ex.Message });
            }
        }
        #endregion

        #region Filter Dropdowns (Matching OperationFund)
        [HttpGet]
        public async Task<IActionResult> GetBranchDD()
        {
            var branches = await _branchService.GetCompanieBranchSelections();
            return Json(branches);
        }

        [HttpGet]
        public async Task<IActionResult> GetPortDD()
        {
            var ports = await _portService.SelectionPortNameAsync();
            return Json(ports);
        }

        [HttpGet]
        public async Task<IActionResult> GetCustomerDD()
        {
            var customers = await _service.GetCustomerDropdownAsync();
            return Json(customers);
        }

        [HttpGet]
        public async Task<IActionResult> GetShipmentModeDD()
        {
            var modes = await _service.GetShipmentModeDropdownAsync();
            return Json(modes);
        }
        #endregion
    }
}
