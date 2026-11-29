using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.CustomerHandlingCharge;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Service.Common;
using GCTL.Service.CustomerHandlingCharge;
using GCTL.UI.Core.ViewModels.CustomerHandlingCharge;
using Microsoft.AspNetCore.Mvc;

namespace GCTL.UI.Core.Controllers
{
    public class CustomerHandlingChargeController : BaseController
    {
        #region Service & Repository
        private readonly ICustomerHandlingChargeService _service;
        private readonly ICommonService commonService;
        string strMaxNO = string.Empty;

        public CustomerHandlingChargeController(
            ICustomerHandlingChargeService service,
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

            var model = new CustomerHandlingChargePageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await _service.GetAllAsync();
                model.SetupList = list ?? new List<CustomerHandlingChargeViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "CHCID", "CustomerHandilingCharge", 5);
                var nextSerial = await _service.GetNextSerialNoAsync();

                model.Setup = new CustomerHandlingChargeViewModel
                {
                    Chcid = strMaxNO,
                    SerialNo = nextSerial.ToString(),
                    IsActive = true
                };
            }
            catch (Exception ex)
            {
                model.SetupList = new List<CustomerHandlingChargeViewModel>();
                model.Setup = new CustomerHandlingChargeViewModel();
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
            CustomerHandlingChargeViewModel model = new CustomerHandlingChargeViewModel();
            commonService.FindMaxNo(ref strMaxNO, "CHCID", "CustomerHandilingCharge", 5);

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
                model.Chcid = strMaxNO;
                model.SerialNo = (await _service.GetNextSerialNoAsync()).ToString();
                model.IsActive = true;
            }

            return PartialView($"_{nameof(Setup)}", model);
        }

        #endregion

        #region Post Update 

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(CustomerHandlingChargeViewModel modelVM)
        {
            try
            {
                if (await _service.IsExistAsync(modelVM.Chchead ?? "", modelVM.Chcid ?? ""))
                {
                    return Json(new { isSuccess = false, message = "Head Name already exists!", isDuplicate = true });
                }

                if (!ModelState.IsValid)
                {
                    var errorMessage = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
                    return Json(new { isSuccess = false, message = errorMessage });
                }

                modelVM.ToAudit(LoginInfo, modelVM.Tc > 0);
                modelVM.CompanyCode = LoginInfo?.CompanyCode ?? "001";
                modelVM.EmployeeId = LoginInfo?.EmployeeId ?? "Admin";

                if (modelVM.Tc == 0)
                {
                    var hasSavePermission = await _service.SavePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
                    if (hasSavePermission)
                    {
                        await _service.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.Chcid });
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
                        return Json(new { isSuccess = true, message = "Updated Successfully.", lastCode = modelVM.Chcid });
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
