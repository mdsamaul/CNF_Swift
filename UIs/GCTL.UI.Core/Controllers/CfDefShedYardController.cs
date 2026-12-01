using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.CfDefShedYard;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Service.CfDefShedYard;
using GCTL.Service.Common;
using GCTL.UI.Core.ViewModels.CfDefShedYard;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.UI.Core.Controllers
{
    public class CfDefShedYardController : BaseController
    {
        #region Service & Repository
        public readonly ICfDefShedYardService shedYardService;
        private readonly ICommonService commonService;
        private string strMaxNO = string.Empty;

        public CfDefShedYardController(
            ICfDefShedYardService shedYardService,
            ICommonService commonService)
        {
            this.shedYardService = shedYardService;
            this.commonService = commonService;
        }
        #endregion

        #region Index
        public async Task<IActionResult> Index()
        {
            var hasPermission = await shedYardService.PagePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new CfDefShedYardPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await shedYardService.GetAllAsync();
                model.ShedYardList = list.Any() ? list : new List<CfDefShedYardSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "ShedYardID", "CF_Def_ShedYard", 4);

                model.Setup = new CfDefShedYardSetupViewModel
                {
                    ShedYardId = strMaxNO,
                    AutoId = 0,
                    Id = 0
                };
            }
            catch (Exception ex)
            {
                model.ShedYardList = new List<CfDefShedYardSetupViewModel>();
                model.Setup = new CfDefShedYardSetupViewModel();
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
            var model = new CfDefShedYardSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "ShedYardID", "CF_Def_ShedYard", 4);

            if (!string.IsNullOrEmpty(id))
            {
                model = await shedYardService.GetByIdAsync(id);
                if (model == null)
                {
                    return NotFound();
                }
            }
            else
            {
                model.ShedYardId = strMaxNO;
                model.AutoId = 0;
                model.Id = 0;
            }

            return PartialView($"_{nameof(Setup)}", model);
        }
        #endregion

        #region Post Setup
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(CfDefShedYardSetupViewModel modelVM)
        {
            try
            {
                if (await shedYardService.IsExistAsync(modelVM.ShedYardName ?? "", modelVM.ShedYardId ?? ""))
                {
                    return Json(new { isSuccess = false, message = "Already Exists!", isDuplicate = true });
                }

                if (!ModelState.IsValid)
                {
                    var errorMessage = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
                    return Json(new { isSuccess = false, message = errorMessage });
                }

                bool isUpdate = modelVM.AutoId.HasValue && modelVM.AutoId > 0;
                modelVM.ToAudit(LoginInfo, isUpdate);

                if (!isUpdate)
                {
                    var hasSavePermission = await shedYardService.SavePermissionAsync(LoginInfo.AccessCode);
                    if (hasSavePermission)
                    {
                        await shedYardService.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.ShedYardId });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {
                    var hasUpdatePermission = await shedYardService.UpdatePermissionAsync(LoginInfo.AccessCode);
                    if (hasUpdatePermission)
                    {
                        await shedYardService.UpdateAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Updated Successfully.", lastCode = modelVM.ShedYardId });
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
                return Json(new { isSuccess = false, message = "An error occurred while saving." });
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

            var hasPermission = await shedYardService.DeletePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            var model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo.CompanyCode;

            var success = await shedYardService.DeleteTab(ids, model);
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

        #region GetTableData
        [HttpGet]
        public async Task<IActionResult> GetTableData()
        {
            try
            {
                var list = await shedYardService.GetAllAsync() ?? new List<CfDefShedYardSetupViewModel>();
                return Json(new { data = list });
            }
            catch (Exception ex)
            {
                return Json(new { data = new List<CfDefShedYardSetupViewModel>(), error = ex.Message });
            }
        }
        #endregion
    }
}
