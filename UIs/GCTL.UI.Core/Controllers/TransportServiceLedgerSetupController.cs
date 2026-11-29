using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.TransportServiceLedgerSetup;
using GCTL.Service.Common;
using GCTL.Service.TransportServiceLedgerSetup;
using GCTL.UI.Core.ViewModels.TransportServiceLedgerSetup;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace GCTL.UI.Core.Controllers
{
    public class TransportServiceLedgerSetupController : BaseController
    {
        #region Service & Repository
        private readonly ITransportServiceLedgerSetupService _service;
        private readonly ICommonService commonService;
        string strMaxNO = string.Empty;

        public TransportServiceLedgerSetupController(
            ITransportServiceLedgerSetupService service,
            ICommonService commonService
        )
        {
            _service = service;
            this.commonService = commonService;
        }

        #endregion

        #region Index

        public async Task<IActionResult> Index()
        {
            var hasPermission = await _service.PagePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new TransportServiceLedgerSetupPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await _service.GetAllAsync();
                model.SetupList = list ?? new List<TransportServiceLedgerSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "TSLSID", "CF_TransportServiceLedgerSetup", 4);

                var serviceTypes = await _service.SelectServiceTypesAsync();
                ViewBag.ServiceTypeCnfDD = new SelectList(serviceTypes, "Code", "Name");
                ViewBag.ServiceTypeTransportDD = new SelectList(serviceTypes, "Code", "Name");

                model.Setup = new TransportServiceLedgerSetupViewModel
                {
                    Tslsid = strMaxNO
                };
            }
            catch (Exception ex)
            {
                model.SetupList = new List<TransportServiceLedgerSetupViewModel>();
                model.Setup = new TransportServiceLedgerSetupViewModel();
                Console.WriteLine("Error: " + ex.Message);
            }

            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView(model);
            }

            return View(model);
        }

        #endregion

        #region Setup

        public async Task<IActionResult> Setup(string id)
        {
            TransportServiceLedgerSetupViewModel model = new TransportServiceLedgerSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "TSLSID", "CF_TransportServiceLedgerSetup", 4);

            var serviceTypes = await _service.SelectServiceTypesAsync();
            ViewBag.ServiceTypeCnfDD = new SelectList(serviceTypes, "Code", "Name");
            ViewBag.ServiceTypeTransportDD = new SelectList(serviceTypes, "Code", "Name");

            if (!string.IsNullOrEmpty(id))
            {
                model = await _service.GetByIdAsync(id);
                if (model == null)
                {
                    return NotFound();
                }
            }
            else
            {
                model.Tslsid = strMaxNO;
            }

            return PartialView($"_{nameof(Setup)}", model);
        }

        #endregion

        #region Post Update 

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(TransportServiceLedgerSetupViewModel modelVM)
        {
            try
            {
                if (await _service.IsExistAsync(modelVM.ExpenseTypeIdCnf ?? "", modelVM.ExpenseTypeIdTransport ?? "", modelVM.Tslsid ?? ""))
                {
                    return Json(new { isSuccess = false, message = "Mapping already exists for these Service Types!", isDuplicate = true });
                }

                if (!ModelState.IsValid)
                {
                    var errorMessage = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
                    return Json(new { isSuccess = false, message = errorMessage });
                }

                modelVM.ToAudit(LoginInfo, modelVM.AutoId > 0);
                modelVM.CompanyCode = LoginInfo?.CompanyCode ?? "001";
                modelVM.EmployeeId = LoginInfo?.EmployeeId ?? "Admin";

                if (modelVM.AutoId == 0)
                {
                    var hasSavePermission = await _service.SavePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
                    if (hasSavePermission)
                    {
                        await _service.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.Tslsid });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {
                    var hasUpdatePermission = await _service.UpdatePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
                    if (hasUpdatePermission)
                    {
                        await _service.UpdateAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Updated Successfully.", lastCode = modelVM.Tslsid });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to update.", noUpdatePermission = true });
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
                return RedirectToAction("Login", "Accounts");
            }
        }

        #endregion

        #region Delete

        [HttpPost]
        public async Task<IActionResult> Delete([FromBody] List<string> ids)
        {
            if (ids == null || ids.Count == 0)
            {
                return BadRequest(new { success = false, message = "No IDs provided for delete." });
            }

            var hasPermission = await _service.DeletePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            DeleteHistoryViewModel model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo?.CompanyCode ?? "001";
            var success = await _service.DeleteTab(ids, model);
            if (success.succses)
            {
                return Json(new { success = true, message = "Deleted Successfully." });
            }
            else
            {
                return Json(new { success = false, message = success.messege });
            }
        }

        #endregion

        #region Table Loading

        [HttpGet]
        public async Task<IActionResult> GetTableData()
        {
            try
            {
                var list = await _service.GetAllAsync();
                return Json(new { data = list });
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        #endregion
    }
}
