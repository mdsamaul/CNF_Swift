using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.JobNoPrefix;
using GCTL.Service.Common;
using GCTL.Service.JobNoPrefix;
using GCTL.UI.Core.ViewModels.JobNoPrefix;
using Microsoft.AspNetCore.Mvc;

namespace GCTL.UI.Core.Controllers
{
    public class JobNoPrefixController : BaseController
    {
        #region Service & Repository
        public readonly IJobNoPrefixService jobNoPrefixService;
        private readonly ICommonService commonService;
        string strMaxNO = string.Empty;

        public JobNoPrefixController(
            IJobNoPrefixService jobNoPrefixService, 
            ICommonService commonService
        )
        {
            this.jobNoPrefixService = jobNoPrefixService;
            this.commonService = commonService;
        }

        #endregion

        #region Index

        public async Task<IActionResult> Index()
        {
            var hasPermission = await jobNoPrefixService.PagePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new JobNoPrefixPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await jobNoPrefixService.GetAllAsync();
                model.JobNoPrefixList = list.Any() ? list : new List<JobNoPrefixSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "PrifixId", "Sales_Def_Prefix", 4);

                model.Setup = new JobNoPrefixSetupViewModel
                {
                    PrifixId = strMaxNO
                };
            }
            catch (Exception ex)
            {
                model.JobNoPrefixList = new List<JobNoPrefixSetupViewModel>();
                model.Setup = new JobNoPrefixSetupViewModel();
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
            JobNoPrefixSetupViewModel model = new JobNoPrefixSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "PrifixId", "Sales_Def_Prefix", 4);

            if (!string.IsNullOrEmpty(id))
            {
                model = await jobNoPrefixService.GetByIdAsync(id);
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
        public async Task<IActionResult> Setup(JobNoPrefixSetupViewModel modelVM)
        {
            try
            {
                if (await jobNoPrefixService.IsExistAsync(modelVM.PrifixName, modelVM.PrifixId))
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
                    var hasSavePermission = await jobNoPrefixService.SavePermissionAsync(LoginInfo.AccessCode);
                    if (hasSavePermission)
                    {
                        await jobNoPrefixService.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.PrifixId });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {
                    var hasUpdatePermission = await jobNoPrefixService.UpdatePermissionAsync(LoginInfo.AccessCode);
                    if (hasUpdatePermission)
                    {
                        await jobNoPrefixService.UpdateAsync(modelVM);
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

            var hasPermission = await jobNoPrefixService.DeletePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            DeleteHistoryViewModel model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo.CompanyCode;
            var success = await jobNoPrefixService.DeleteTab(ids, model);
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
                var list = await jobNoPrefixService.GetAllAsync();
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
