using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.OFRSection.OFRApproval;
using GCTL.Core.ViewModels.OFRSection.OFRCheckForward;
using GCTL.Core.ViewModels.OFRSection.OFRDisburseAccount;
using GCTL.Core.ViewModels.OFRSection.OFRFinalApproval;
using GCTL.Service.OFRApproval;
using GCTL.Service.OFServices.OFRCheckForward;
using GCTL.Service.OFServices.OFRDisburseAccount;
using GCTL.Service.OFServices.OFRFinalApproval;
using GCTL.Service.Permissions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Core_ServiceType = GCTL.Data.Models.CoreServiceType;

namespace GCTL.UI.Core.Controllers
{
    public class OFRApprovalController : BaseController
    {
        #region Service
        private readonly IOFRApproval _service;
        private readonly IOFRCheckForwardService _checkForwardService;
        private readonly IOFRFinalApprovalService _finalApprovalService;
        private readonly IOFRDisburseAccountService _disburseAccountService;
        private readonly IPermissionService? _permissionService;
        private readonly IRepository<Core_ServiceType>? _serviceTypeRepo;

        public OFRApprovalController(
            IOFRApproval service,
            IOFRCheckForwardService checkForwardService,
            IOFRFinalApprovalService finalApprovalService,
            IOFRDisburseAccountService disburseAccountService,
            IPermissionService? permissionService = null,
            IRepository<Core_ServiceType>? serviceTypeRepo = null)
        {
            _service = service;
            _checkForwardService = checkForwardService;
            _finalApprovalService = finalApprovalService;
            _disburseAccountService = disburseAccountService;
            _permissionService = permissionService;
            _serviceTypeRepo = serviceTypeRepo;
        }
        #endregion

        #region Permission Helpers
        private bool IsAdminUser()
        {
            var userRole = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
            var username = User.Identity?.Name;
            return string.Equals(userRole, "Admin", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(username, "admin", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(username, "frabbi", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<bool> HasStagePermissionAsync(string stageControllerKey)
        {
            if (IsAdminUser()) return true;
            var accessCode = LoginInfo?.AccessCode ?? User.FindFirst("AccessCode")?.Value;
            if (_permissionService == null || string.IsNullOrWhiteSpace(accessCode)) return false;

            return await _permissionService.HasPagePermissionByControllerAsync(accessCode, stageControllerKey);
        }

        private async Task<bool> HasStageSavePermissionAsync(string stageControllerKey)
        {
            if (IsAdminUser()) return true;
            var accessCode = LoginInfo?.AccessCode ?? User.FindFirst("AccessCode")?.Value;
            if (_permissionService == null || string.IsNullOrWhiteSpace(accessCode)) return false;

            var canAdd = await _permissionService.HasAddPermissionByControllerAsync(accessCode, stageControllerKey);
            var canEdit = await _permissionService.HasEditPermissionByControllerAsync(accessCode, stageControllerKey);
            return canAdd || canEdit;
        }
        #endregion

        #region View Page
        public async Task<IActionResult> Index()
        {
            ViewBag.CanCheckForward = await HasStagePermissionAsync("OFRCheckForward");
            ViewBag.CanFinalApproval = await HasStagePermissionAsync("OFRFinalApproval");
            ViewBag.CanDisburseAccount = await HasStagePermissionAsync("OFRDisburseAccount");

            var serviceTypes = _serviceTypeRepo != null
                ? await _serviceTypeRepo.All().AsNoTracking()
                    .OrderBy(s => s.ServiceTypeName)
                    .Select(s => new SelectListItem { Value = s.ServiceTypeId, Text = s.ServiceTypeName })
                    .ToListAsync()
                : new List<SelectListItem>();
            ViewBag.ServiceProvidedByList = serviceTypes;

            ViewBag.BankAccounts = await _disburseAccountService.GetBankAccountOptionsAsync("Bank");

            return View();
        }
        #endregion

        #region Get All Requisition List for Top Grid
        [HttpPost]
        public async Task<IActionResult> GetAllRequisitionList(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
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

                var result = await _service.GetAllRequisition(request, customerid, shipmentmodeid, dateFrom, dateTo, branch, port, jobStatus);
                var hasData = result.Data?.Any() == true;

                return Ok(new
                {
                    draw,
                    data = hasData ? result.Data : new List<OFRApprovalTopGridVM>(),
                    recordsTotal = result.TotalCount,
                    recordsFiltered = hasData ? result.FilteredCount : 0
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "An Error Occurred.", error = ex.Message });
            }
        }
        #endregion

        #region Get All Requisition List for Bottom Grid
        [HttpPost]
        public async Task<IActionResult> GetAllRequisitionForTopGrid(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
            string searchTerm = "",
            string sortColumn = "OFRNo",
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
                var result = await _service.AllRequisitionforBottomGrid(request);
                var hasData = result.Data?.Any() == true;

                return Ok(new
                {
                    draw,
                    data = hasData ? result.Data : new List<OFRApprovalBottomGridVM>(),
                    recordsTotal = result.TotalCount,
                    recordsFiltered = hasData ? result.FilteredCount : 0
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "An Error Occurred.", error = ex.Message });
            }
        }
        #endregion
        //11241
        //11267

        #region When Click Radion Button Then Load Data Input field
        //[HttpGet]
        //public async Task<IActionResult> GetrequisitionData(string jobno)
        //{
        //    int? currentUserID = await GetCurrentEmployeeIdAsync();

        //    var data = await _service.GetRequisitionMasterByJobNo(jobno);
        //    return Json(data);
        //}
        [HttpGet]
        public async Task<IActionResult> GetRequisitionDataWithDetails(string jobno)
        {
            try
            {
                var masterData = await _service.GetRequisitionMasterByJobNo(jobno);

                if (masterData == null)
                {
                    return Json(new { success = false, message = "No requisition found for this job number" });
                }

                // Copy details to temp table
                bool detailsCopied = await _service.CopyDetailsToTmp(jobno, LoginInfo.Username);

                if (!detailsCopied)
                {
                    return Json(new
                    {
                        success = false,
                        message = "Master data found but no details available",
                        masterData = masterData
                    });
                }

                return Json(new
                {
                    success = true,
                    masterData = masterData,
                    message = "Data loaded successfully"
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
        #endregion

        #region Get All Tmp Details
        [HttpGet]
        public async Task<IActionResult> GetAllTmpDetails(string jobNo)
        {
            try
            {
                var data = await _service.GetAllTmpAsync(jobNo, LoginInfo.Username);

                if (data == null) data = new List<OFRApprovalDetailsVM>();

                return Ok(data);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Error while fetching data.", error = ex.Message });
            }
        }

        #endregion

        #region Bank Account Dropdown
        public async Task<IActionResult> BankAccountDD(string value)
        {
            var data = await _service.GetBankAccount(value);
            return Json(data);
        }
        #endregion

        #region Approve Estimate Amount
        [HttpPost]
        public async Task<IActionResult> SaveApproval([FromBody] List<OFRApprovalDetailsSaveVM> model)
        {
            //int? Approveduser = await GetCurrentEmployeeIdAsync();
            if (model == null || !model.Any())
            {
                return BadRequest(new
                {
                    success = false,
                    message = "No approval data received"
                });
            }

            var result = await _service.SaveApprovalAsync(model, LoginInfo.Username);

            if (!result)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Approve Failed"
                });
            }

            return Ok(new
            {
                success = true,
                message = "Approved  Successfully"
            });
        }
        #endregion

        #region When Click Edit Button Then Load Data Input field
        [HttpGet]
        public async Task<IActionResult> EditButtonClicked(string ofrNo, string jobno, BaseViewModel model)
        {
            try
            {
                OFRApprovalMasterVM? masterData = null;
                bool detailsCopied = false;

                if (!string.IsNullOrEmpty(ofrNo))
                {
                    masterData = await _service.GetRequisitionInputDataByOFRNo(ofrNo);
                    if (masterData == null)
                    {
                        return Json(new { success = false, message = "No requisition found for this OFR No" });
                    }
                    detailsCopied = await _service.CopyDetailsToTmpTableByOFRNo(ofrNo, LoginInfo.Username, model);
                }
                else if (!string.IsNullOrEmpty(jobno))
                {
                    masterData = await _service.GetRequisitionInputData(jobno);
                    if (masterData == null)
                    {
                        return Json(new { success = false, message = "No requisition found for this job no" });
                    }
                    detailsCopied = await _service.CopyDetailsToTmpTable(jobno, LoginInfo.Username, model);
                }
                else
                {
                    return Json(new { success = false, message = "Invalid request parameters" });
                }

                if (!detailsCopied)
                {
                    return Json(new
                    {
                        success = false,
                        message = "Master data found but no details available",
                        masterData = masterData
                    });
                }

                return Json(new
                {
                    success = true,
                    masterData = masterData,
                    message = "Data loaded successfully"
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
        #endregion

        #region Stage 1: OFR Check & Forward
        [HttpPost]
        public async Task<IActionResult> GetCheckForwardPending(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 5,
            string searchTerm = "",
            string sortColumn = "JobDate",
            string sortOrder = "desc",
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "")
        {
            if (!await HasStagePermissionAsync("OFRCheckForward"))
                return Forbid();

            var request = new PaginationRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                SearchTerm = searchTerm,
                SortColumn = sortColumn,
                SortOrder = sortOrder
            };

            var result = await _checkForwardService.GetPendingListAsync(
                request, customerId, shipmentModeId, dateFrom, dateTo, branch, port, jobStatus);

            var hasData = result.Data?.Any() == true;
            return Ok(new
            {
                draw,
                data = hasData ? result.Data : new List<OFRCheckForwardTopGridVM>(),
                recordsTotal = result.TotalCount,
                recordsFiltered = hasData ? result.FilteredCount : 0
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetCheckForwardDetail(string ofrNo)
        {
            if (!await HasStagePermissionAsync("OFRCheckForward"))
                return Forbid();

            var data = await _checkForwardService.GetDetailByOfrNoAsync(ofrNo);
            if (data == null)
                return Json(new { success = false, message = "Requisition not found." });

            return Json(new { success = true, data });
        }

        [HttpPost]
        public async Task<IActionResult> SaveCheckForward([FromBody] OFRCheckForwardSaveVM model)
        {
            if (!await HasStageSavePermissionAsync("OFRCheckForward"))
                return Json(new { success = false, message = "You do not have permission to save Check & Forward." });

            var result = await _checkForwardService.SaveCheckForwardAsync(model, LoginInfo);
            return Json(new { success = result.Success, message = result.Message });
        }

        [HttpPost]
        public async Task<IActionResult> GetCheckForwardHistory(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
            string searchTerm = "",
            string sortColumn = "TC",
            string sortOrder = "desc",
            string? statusFilter = null,
            string? dateFrom = null,
            string? dateTo = null)
        {
            if (!await HasStagePermissionAsync("OFRCheckForward"))
                return Forbid();

            var request = new PaginationRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                SearchTerm = searchTerm,
                SortColumn = sortColumn,
                SortOrder = sortOrder
            };

            var result = await _checkForwardService.GetHistoryListAsync(request, statusFilter, dateFrom, dateTo);
            var hasData = result.Data?.Any() == true;
            return Ok(new
            {
                draw,
                data = hasData ? result.Data : new List<OFRCheckForwardBottomGridVM>(),
                recordsTotal = result.TotalCount,
                recordsFiltered = hasData ? result.FilteredCount : 0
            });
        }
        #endregion

        #region Stage 2: OFR Final Approval
        [HttpPost]
        public async Task<IActionResult> GetFinalApprovalPending(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 5,
            string searchTerm = "",
            string sortColumn = "JobDate",
            string sortOrder = "desc",
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "")
        {
            if (!await HasStagePermissionAsync("OFRFinalApproval"))
                return Forbid();

            var request = new PaginationRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                SearchTerm = searchTerm,
                SortColumn = sortColumn,
                SortOrder = sortOrder
            };

            var result = await _finalApprovalService.GetPendingListAsync(
                request, customerId, shipmentModeId, dateFrom, dateTo, branch, port, jobStatus);

            var hasData = result.Data?.Any() == true;
            return Ok(new
            {
                draw,
                data = hasData ? result.Data : new List<OFRFinalApprovalTopGridVM>(),
                recordsTotal = result.TotalCount,
                recordsFiltered = hasData ? result.FilteredCount : 0
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetFinalApprovalDetail(string ofrNo)
        {
            if (!await HasStagePermissionAsync("OFRFinalApproval"))
                return Forbid();

            var data = await _finalApprovalService.GetDetailByOfrNoAsync(ofrNo);
            if (data == null)
                return Json(new { success = false, message = "Requisition not found." });

            return Json(new { success = true, data });
        }

        [HttpPost]
        public async Task<IActionResult> SaveFinalApproval([FromBody] OFRFinalApprovalSaveVM model)
        {
            if (!await HasStageSavePermissionAsync("OFRFinalApproval"))
                return Json(new { success = false, message = "You do not have permission to save Final Approval." });

            var result = await _finalApprovalService.SaveFinalApprovalAsync(model, LoginInfo);
            return Json(new { success = result.Success, message = result.Message });
        }

        [HttpPost]
        public async Task<IActionResult> GetFinalApprovalHistory(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
            string searchTerm = "",
            string sortColumn = "TC",
            string sortOrder = "desc",
            string? statusFilter = null,
            string? dateFrom = null,
            string? dateTo = null)
        {
            if (!await HasStagePermissionAsync("OFRFinalApproval"))
                return Forbid();

            var request = new PaginationRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                SearchTerm = searchTerm,
                SortColumn = sortColumn,
                SortOrder = sortOrder
            };

            var result = await _finalApprovalService.GetHistoryListAsync(request, statusFilter, dateFrom, dateTo);
            var hasData = result.Data?.Any() == true;
            return Ok(new
            {
                draw,
                data = hasData ? result.Data : new List<OFRFinalApprovalBottomGridVM>(),
                recordsTotal = result.TotalCount,
                recordsFiltered = hasData ? result.FilteredCount : 0
            });
        }
        #endregion

        #region Stage 3: OFR Disburse Account
        [HttpPost]
        public async Task<IActionResult> GetDisbursePending(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 5,
            string searchTerm = "",
            string sortColumn = "JobDate",
            string sortOrder = "desc",
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "")
        {
            if (!await HasStagePermissionAsync("OFRDisburseAccount"))
                return Forbid();

            var request = new PaginationRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                SearchTerm = searchTerm,
                SortColumn = sortColumn,
                SortOrder = sortOrder
            };

            var result = await _disburseAccountService.GetPendingListAsync(
                request, customerId, shipmentModeId, dateFrom, dateTo, branch, port, jobStatus);

            var hasData = result.Data?.Any() == true;
            return Ok(new
            {
                draw,
                data = hasData ? result.Data : new List<OFRDisburseAccountTopGridVM>(),
                recordsTotal = result.TotalCount,
                recordsFiltered = hasData ? result.FilteredCount : 0
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetDisburseDetail(string ofrNo)
        {
            if (!await HasStagePermissionAsync("OFRDisburseAccount"))
                return Forbid();

            var data = await _disburseAccountService.GetDetailByOfrNoAsync(ofrNo);
            if (data == null)
                return Json(new { success = false, message = "Requisition not found." });

            return Json(new { success = true, data });
        }

        [HttpGet]
        public async Task<IActionResult> GetPaidToOptions(string paidAs)
        {
            var options = await _disburseAccountService.GetPaidToOptionsAsync(paidAs);
            return Json(options);
        }

        [HttpPost]
        public async Task<IActionResult> SaveDisburseAccount([FromBody] OFRDisburseAccountSaveVM model)
        {
            if (!await HasStageSavePermissionAsync("OFRDisburseAccount"))
                return Json(new { success = false, message = "You do not have permission to save Disbursement." });

            var result = await _disburseAccountService.SaveDisburseAccountAsync(model, LoginInfo);
            return Json(new { success = result.Success, message = result.Message });
        }

        [HttpPost]
        public async Task<IActionResult> GetDisburseHistory(
            int draw = 1,
            int pageNumber = 1,
            int pageSize = 10,
            string searchTerm = "",
            string sortColumn = "TC",
            string sortOrder = "desc",
            string? statusFilter = null,
            string? dateFrom = null,
            string? dateTo = null)
        {
            if (!await HasStagePermissionAsync("OFRDisburseAccount"))
                return Forbid();

            var request = new PaginationRequest
            {
                PageNumber = pageNumber,
                PageSize = pageSize,
                SearchTerm = searchTerm,
                SortColumn = sortColumn,
                SortOrder = sortOrder
            };

            var result = await _disburseAccountService.GetHistoryListAsync(request, statusFilter, dateFrom, dateTo);
            var hasData = result.Data?.Any() == true;
            return Ok(new
            {
                draw,
                data = hasData ? result.Data : new List<OFRDisburseAccountBottomGridVM>(),
                recordsTotal = result.TotalCount,
                recordsFiltered = hasData ? result.FilteredCount : 0
            });
        }
        #endregion
    }
}
