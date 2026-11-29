using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.OFRPrefix;
using GCTL.Service.Common;
using GCTL.Service.OFRPrefix;
using GCTL.UI.Core.ViewModels.OFRPrefix;
using Microsoft.AspNetCore.Mvc;

namespace GCTL.UI.Core.Controllers
{
    public class OFRPrefixController : BaseController
    {
        #region Service & Repository
        public readonly IOFRPrefixService ofrPrefixService;
        private readonly ICommonService commonService;
        string strMaxNO = string.Empty;

        public OFRPrefixController(
            IOFRPrefixService ofrPrefixService, 
            ICommonService commonService
        )
        {
            this.ofrPrefixService = ofrPrefixService;
            this.commonService = commonService;
        }

        #endregion

        #region Index

        public async Task<IActionResult> Index()
        {
            var hasPermission = await ofrPrefixService.PagePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new OFRPrefixPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await ofrPrefixService.GetAllAsync();
                model.OFRPrefixList = list.Any() ? list : new List<OFRPrefixSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "PrifixId", "Sales_Def_OFRPrefix", 4);

                model.Setup = new OFRPrefixSetupViewModel
                {
                    PrifixId = strMaxNO
                };
            }
            catch (Exception ex)
            {
                model.OFRPrefixList = new List<OFRPrefixSetupViewModel>();
                model.Setup = new OFRPrefixSetupViewModel();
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
            OFRPrefixSetupViewModel model = new OFRPrefixSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "PrifixId", "Sales_Def_OFRPrefix", 4);

            if (!string.IsNullOrEmpty(id))
            {
                model = await ofrPrefixService.GetByIdAsync(id);
                if (model == null)
                {
                    return NotFound();
                }
            }
            else
            {
                model.PrifixId = strMaxNO;
            }

            return PartialView($"_{nameof(Setup)}", model);
        }

        #endregion

        #region Post Update 

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(OFRPrefixSetupViewModel modelVM)
        {
            try
            {
                if (await ofrPrefixService.IsExistAsync(modelVM.PrifixName, modelVM.PrifixId))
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
                    var hasSavePermission = await ofrPrefixService.SavePermissionAsync(LoginInfo.AccessCode);
                    if (hasSavePermission)
                    {
                        await ofrPrefixService.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.PrifixId });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {
                    var hasUpdatePermission = await ofrPrefixService.UpdatePermissionAsync(LoginInfo.AccessCode);
                    if (hasUpdatePermission)
                    {
                        await ofrPrefixService.UpdateAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Updated Successfully.", lastCode = modelVM.PrifixId });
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

            var hasPermission = await ofrPrefixService.DeletePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            DeleteHistoryViewModel model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo.CompanyCode;
            var success = await ofrPrefixService.DeleteTab(ids, model);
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
                var list = await ofrPrefixService.GetAllAsync();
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
