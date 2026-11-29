using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.CustomerPrefix;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Service.Common;
using GCTL.Service.CustomerPrefix;
using GCTL.UI.Core.ViewModels.CustomerPrefix;
using Microsoft.AspNetCore.Mvc;

namespace GCTL.UI.Core.Controllers
{
    public class CustomerPrefixController : BaseController
    {
        #region Service & Repository
        public readonly ICustomerPrefixService customerPrefixService;
        private readonly ICommonService commonService;
        string strMaxNO = string.Empty;

        public CustomerPrefixController(
            ICustomerPrefixService customerPrefixService, 
            ICommonService commonService
        )
        {
            this.customerPrefixService = customerPrefixService;
            this.commonService = commonService;
        }

        #endregion

        #region Index

        public async Task<IActionResult> Index()
        {
            var hasPermission = await customerPrefixService.PagePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new CustomerPrefixPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await customerPrefixService.GetAllAsync();
                model.CustomerPrefixList = list.Any() ? list : new List<CustomerPrefixSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "CustomerPrifixId", "CF_Def_CustomerPrefix", 4);

                model.Setup = new CustomerPrefixSetupViewModel
                {
                    CustomerPrifixId = strMaxNO
                };
            }
            catch (Exception ex)
            {
                model.CustomerPrefixList = new List<CustomerPrefixSetupViewModel>();
                model.Setup = new CustomerPrefixSetupViewModel();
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
            CustomerPrefixSetupViewModel model = new CustomerPrefixSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "CustomerPrifixId", "CF_Def_CustomerPrefix", 4);

            if (!string.IsNullOrEmpty(id))
            {
                model = await customerPrefixService.GetByIdAsync(id);
                if (model == null)
                {
                    return NotFound();
                }
            }
            else
            {
                model.CustomerPrifixId = strMaxNO;
            }

            return PartialView($"_{nameof(Setup)}", model);
        }

        #endregion

        #region Post Update 

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(CustomerPrefixSetupViewModel modelVM)
        {
            try
            {
                if (await customerPrefixService.IsExistAsync(modelVM.PrifixName, modelVM.CustomerPrifixId))
                {
                    return Json(new { isSuccess = false, message = "Already Exists!", isDuplicate = true });
                }

                if (!ModelState.IsValid)
                {
                    var errorMessage = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
                    return Json(new { isSuccess = false, message = errorMessage });
                }

                modelVM.ToAudit(LoginInfo, modelVM.Tc > 0);
                if (modelVM.Tc == 0 || modelVM.Tc == null)
                {
                    var hasSavePermission = await customerPrefixService.SavePermissionAsync(LoginInfo.AccessCode);
                    if (hasSavePermission)
                    {
                        await customerPrefixService.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.CustomerPrifixId });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {
                    var hasUpdatePermission = await customerPrefixService.UpdatePermissionAsync(LoginInfo.AccessCode);
                    if (hasUpdatePermission)
                    {
                        await customerPrefixService.UpdateAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Updated Successfully.", lastCode = modelVM.CustomerPrifixId });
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

            var hasPermission = await customerPrefixService.DeletePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            DeleteHistoryViewModel model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo.CompanyCode;
            var success = await customerPrefixService.DeleteTab(ids, model);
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

        #region TabeleLodaing

        [HttpGet]
        public async Task<IActionResult> GetTableData()
        {
            try
            {
                var list = await customerPrefixService.GetAllAsync();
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
