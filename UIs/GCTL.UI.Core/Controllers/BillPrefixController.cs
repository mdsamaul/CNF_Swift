using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.BillPrefix;
using GCTL.Service.Common;
using GCTL.Service.BillPrefix;
using GCTL.UI.Core.ViewModels.BillPrefix;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.UI.Core.Controllers
{
    public class BillPrefixController : BaseController
    {
        #region Service & Repository
        public readonly IBillPrefixService billPrefixService;
        private readonly ICommonService commonService;
        private string strMaxNO = string.Empty;

        public BillPrefixController(
            IBillPrefixService billPrefixService,
            ICommonService commonService)
        {
            this.billPrefixService = billPrefixService;
            this.commonService = commonService;
        }
        #endregion

        #region Index
        public async Task<IActionResult> Index()
        {
            var hasPermission = await billPrefixService.PagePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new BillPrefixPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await billPrefixService.GetAllAsync();
                model.BillPrefixList = list.Any() ? list : new List<BillPrefixSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "PrifixId", "BillPrefix", 4);

                model.Setup = new BillPrefixSetupViewModel
                {
                    PrifixId = strMaxNO,
                    Tc = 0,
                    Id = 0
                };
            }
            catch (Exception ex)
            {
                model.BillPrefixList = new List<BillPrefixSetupViewModel>();
                model.Setup = new BillPrefixSetupViewModel();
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
            var model = new BillPrefixSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "PrifixId", "BillPrefix", 4);

            if (!string.IsNullOrEmpty(id))
            {
                model = await billPrefixService.GetByIdAsync(id);
                if (model == null)
                {
                    return NotFound();
                }
            }
            else
            {
                model.PrifixId = strMaxNO;
                model.Tc = 0;
                model.Id = 0;
            }

            return PartialView($"_{nameof(Setup)}", model);
        }
        #endregion

        #region Post Setup
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(BillPrefixSetupViewModel modelVM)
        {
            try
            {
                if (await billPrefixService.IsExistAsync(modelVM.PrifixName ?? "", modelVM.PrifixId ?? ""))
                {
                    return Json(new { isSuccess = false, message = "Already Exists!", isDuplicate = true });
                }

                if (!ModelState.IsValid)
                {
                    var errorMessage = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
                    return Json(new { isSuccess = false, message = errorMessage });
                }

                bool isUpdate = modelVM.Tc.HasValue && modelVM.Tc > 0;
                modelVM.ToAudit(LoginInfo, isUpdate);

                if (!isUpdate)
                {
                    var hasSavePermission = await billPrefixService.SavePermissionAsync(LoginInfo.AccessCode);
                    if (hasSavePermission)
                    {
                        await billPrefixService.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.PrifixId });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {
                    var hasUpdatePermission = await billPrefixService.UpdatePermissionAsync(LoginInfo.AccessCode);
                    if (hasUpdatePermission)
                    {
                        await billPrefixService.UpdateAsync(modelVM);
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

            var hasPermission = await billPrefixService.DeletePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            var model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo.CompanyCode;

            var success = await billPrefixService.DeleteTab(ids, model);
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
                var list = await billPrefixService.GetAllAsync() ?? new List<BillPrefixSetupViewModel>();
                return Json(new { data = list });
            }
            catch (Exception ex)
            {
                return Json(new { data = new List<BillPrefixSetupViewModel>(), error = ex.Message });
            }
        }
        #endregion
    }
}
