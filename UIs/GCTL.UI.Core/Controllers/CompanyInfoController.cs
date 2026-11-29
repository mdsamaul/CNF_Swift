using GCTL.Core.Data;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.CompanyInfo;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.CompanyInfo;
using GCTL.UI.Core.ViewModels.CompanyInfo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace GCTL.UI.Core.Controllers
{
    public class CompanyInfoController : BaseController
    {
        #region Service & Repository
        public readonly ICompanyInfoSupService companyInfoService;
        private readonly IRepository<InvDefCompanyFor> companyforrep;
        private readonly IRepository<CaDefCountry> cadefcountry;
        private readonly ICommonService commonService;
        string strMaxNO = string.Empty;

        public CompanyInfoController(
            ICompanyInfoSupService companyInfoService,
            IRepository<InvDefCompanyFor> companyforrep,
            IRepository<CaDefCountry> cadefcountry, 
            ICommonService commonService
            
            )
        {
            this.companyInfoService = companyInfoService;
            this.companyforrep = companyforrep;
            this.cadefcountry = cadefcountry;
            this.commonService = commonService;
        }

        #endregion

        #region Index
        public async Task<IActionResult> Index()
        {
            var hasPermission = await companyInfoService.PagePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new CompanyInfoPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {

                var list = await companyInfoService.GetAllAsync();
                model.CompanyInfoList = list ?? new List<CompanyInfoSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "CompanyID", "Inv_Def_CompanyInfo", 3);

                ViewBag.CompanyForDD = new SelectList(companyforrep.All(), "CompanyForId", "CompanyForName");
                ViewBag.CountryDD = new SelectList(cadefcountry.All(), "CountryId", "CountryName");


                model.Setup = new CompanyInfoSetupViewModel
                {
                    CompanyId = strMaxNO
                };

            }
            catch (Exception ex)
            {

                model.CompanyInfoList = new List<CompanyInfoSetupViewModel>();
                model.Setup = new CompanyInfoSetupViewModel();
                Console.WriteLine("Error" + ex.Message);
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
            CompanyInfoSetupViewModel model = new CompanyInfoSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "CompanyID", "Inv_Def_CompanyInfo", 3);

            if (!string.IsNullOrEmpty(id))
            {
                var existing = await companyInfoService.GetByIdAsync(id);
                if (existing == null)
                {
                    return NotFound();
                }
                model = existing;
            }
            else
            {

                model.CompanyId = strMaxNO;
            }

            ViewBag.CompanyForDD = new SelectList(companyforrep.All(), "CompanyForId", "CompanyForName", model.CompanyForId);
            ViewBag.CountryDD = new SelectList(cadefcountry.All(), "CountryId", "CountryName", model.CountryId);

            return PartialView($"_{nameof(Setup)}", model);
        }

        #endregion

        #region Post Update 

        [HttpPost]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> Setup(CompanyInfoSetupViewModel modelVM)
        {
            try
            {

                if (modelVM.Tc == 0 || modelVM.Tc == null)
                {
                    if (await companyInfoService.IsExistAsync(modelVM.CompanyName ?? string.Empty, modelVM.CompanyId))
                    {
                        return Json(new { isSuccess = false, message = $"Already Exists!", isDuplicate = true });
                    }
                }
                else
                {
                    if (await companyInfoService.IsExistAsync(modelVM.CompanyName ?? string.Empty, modelVM.CompanyId))
                    {
                        return Json(new { isSuccess = false, message = $"Already Exists!", isDuplicate = true });
                    }
                }

                if (!ModelState.IsValid)
                {

                    var errorMessage = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage;
                    return Json(new { isSuccess = false, message = errorMessage });
                }

                if (LoginInfo != null)
                {
                    modelVM.ToAudit(LoginInfo, (modelVM.Tc ?? 0) > 0);
                    modelVM.CompanyCode = LoginInfo.CompanyCode;
                }

                if (modelVM.Tc == 0 || modelVM.Tc == null)
                {
                    var hasSavePermission = await companyInfoService.SavePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
                    if (hasSavePermission)
                    {
                        await companyInfoService.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.CompanyId });

                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {

                    var hasUpdatePermission = await companyInfoService.UpdatePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
                    if (hasUpdatePermission)
                    {
                        await companyInfoService.UpdateAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Updated Successfully.", lastCode = modelVM.CompanyId });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to update.", noUpdatePermission = true });
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error:{ex.Message}");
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

            var hasPermission = await companyInfoService.DeletePermissionAsync(LoginInfo?.AccessCode ?? string.Empty);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            DeleteHistoryViewModel model = new DeleteHistoryViewModel();
            if (LoginInfo != null)
            {
                model.ToAudit(LoginInfo);
                model.CompanyCode = LoginInfo.CompanyCode;
            }

            var success = await companyInfoService.DeleteTab(ids, model);
            if (success.succses)
            {
                return Json(new { success = true, message = "Deleted Successfully." });
            }
            else
            {
                return Json(new { success = false, message = success.messege});
            }
        }

        #endregion

        #region TabeleLodaing

        [HttpGet]
        public async Task<IActionResult> GetTableData()
        {
            try
            {
                var list = await companyInfoService.GetAllAsync() ?? new List<CompanyInfoSetupViewModel>();
                return Json(new { data = list });
            }
            catch (Exception ex)
            {
                return Json(new { data = new List<CompanyInfoSetupViewModel>(), error = ex.Message });
            }
        }

        #endregion

        #region Chake Degian

        //public IActionResult Index()
        //{
        //    CompanyInfoPageViewModel model = new CompanyInfoPageViewModel
        //    {
        //        Setup = new CompanyInfoSetupViewModel()
        //    };
        //    return View(model);
        //}

        #endregion

    }
}
