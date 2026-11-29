using AutoMapper;
using GCTL.Core.Data;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.BranchesTypeInfo;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Data.Models;
using GCTL.Service.BranchesTypeInfo;
using GCTL.Service.Common;
using GCTL.UI.Core.ViewModels.BranchesTypeInfo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;


namespace GCTL.UI.Core.Controllers
{
    public class BranchesTypeInfoController : BaseController
    {
        private readonly IBranchTypeInfoService branchTypeInfoService;
        private readonly ICommonService commonService;
        private readonly IMapper mapper;
        private readonly IRepository<CoreCompany> _coreCompany;
        
        string strMaxNO = "";

        public BranchesTypeInfoController(
            IBranchTypeInfoService branchTypeInfoService,
            ICommonService commonService,
            IMapper mapper, IRepository<CoreCompany> coreCompany
        )
        {
            this.branchTypeInfoService = branchTypeInfoService;
            this.commonService = commonService;
            this.mapper = mapper;
            _coreCompany = coreCompany;
            
        }

        public IActionResult Index()
        {
            BranchTypePageViewModel model = new BranchTypePageViewModel()
            {
                PageUrl = Url.Action(nameof(Index)),
                
            };
            commonService.FindMaxNo(ref strMaxNO, "BranchCode", "Core_Branch", 2);
            model.Setup = new BranchTypeSetupViewModel
            {
                BranchCode = strMaxNO,
            };

            var comapanies = branchTypeInfoService.DropSelection();
            string selectedCompanyCode = !string.IsNullOrWhiteSpace(LoginInfo.CompanyCode) 
                ? LoginInfo.CompanyCode 
                : (comapanies.FirstOrDefault()?.Code ?? "001");
            model.Setup.CompanyCode = selectedCompanyCode;
            ViewBag.CompanyCodeDD = new SelectList(comapanies, "Code", "Name", selectedCompanyCode);
            
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView(model);
            }

            return View(model);
        }

        public ActionResult Details(string id)
        {
            BranchTypeSetupViewModel model = new BranchTypeSetupViewModel();
            var result = branchTypeInfoService.GetBranchTypeSetupView(id);
            if (result == null)
            {
                return NotFound();
            }

            model = mapper.Map<BranchTypeSetupViewModel>(result);
            model.Code = id;

            var comapanies = branchTypeInfoService.DropSelection();
            ViewBag.CompanyCodeDD = new SelectList(comapanies, "Code", "Name", model.CompanyCode);

            return View(model);
        }


        public IActionResult Setup(string id)
        {
            BranchTypeSetupViewModel model = new BranchTypeSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "BranchCode", "Core_Branch", 2);
            var result = branchTypeInfoService.GetBranchTypeSetupView(id);
            var comapanies = branchTypeInfoService.DropSelection();
            if (result != null)
            {
                model = mapper.Map<BranchTypeSetupViewModel>(result);
                model.Code = id;
            }
            else
            {
                model.BranchCode = strMaxNO;
                model.CompanyCode = !string.IsNullOrWhiteSpace(LoginInfo.CompanyCode)
                    ? LoginInfo.CompanyCode
                    : (comapanies.FirstOrDefault()?.Code ?? "001");
            }
            ViewBag.CompanyCodeDD = new SelectList(comapanies, "Code", "Name", model.CompanyCode);
            return PartialView($"_{nameof(Setup)}", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Setup(BranchTypeSetupViewModel model)
        {
            if (branchTypeInfoService.IsBranchTypeInfoExist(model.BranchName, model.CompanyCode, model.BranchCode))
            {
                return Json(new { isSuccess = false, message = "Already Exists" });
            }

            if (ModelState.IsValid)
            {
                if (branchTypeInfoService.IsBranchTypeInfoExistByCode(model.BranchCode))
                {
                    var hasPermission = branchTypeInfoService.UpdatePermission(LoginInfo.AccessCode);
                    if (hasPermission)
                    {
                        CoreBranch branchTypeSetupViewModel = branchTypeInfoService.GetBranch(model.BranchCode) ?? new CoreBranch();
                        model.ToAudit(LoginInfo, model.Id > 0);
                        mapper.Map(model, branchTypeSetupViewModel);
                        branchTypeInfoService.SaveBranchTypeInfo(branchTypeSetupViewModel);
                        return Json(new { isSuccess = true, message = "Saved Successfully", lastCode = model.BranchCode });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access" });
                    }
                }
                else
                {
                    var hasPermission = branchTypeInfoService.SavePermission(LoginInfo.AccessCode);
                    if (hasPermission)
                    {
                        CoreBranch branchTypeSetupViewModel = branchTypeInfoService.GetBranch(model.BranchCode) ?? new CoreBranch();
                        model.ToAudit(LoginInfo, model.Id > 0);
                        mapper.Map(model, branchTypeSetupViewModel);
                        branchTypeInfoService.SaveBranchTypeInfo( branchTypeSetupViewModel);
                        return Json(new { isSuccess = true, message = "Saved Successfully", lastCode = model.BranchCode });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access" });
                    }
                }
            }

            return Json(new { success = false, message = ModelState.Values.FirstOrDefault()?.Errors.FirstOrDefault()?.ErrorMessage });
        }

        public async Task<ActionResult> Grid(string CompanyCode)
        {       
            var resutl = await branchTypeInfoService.GetCompaniess(CompanyCode);
            return Json(new { data = resutl });
        }

        [HttpPost]
        public async Task<ActionResult> Delete(string id)
        {
            var hasPermission = branchTypeInfoService.DeletePermission(LoginInfo.AccessCode);

            if (!hasPermission)
            {
               return Json(new { success = false, message = "You have no access" });
            }
            if (string.IsNullOrWhiteSpace(id))
            {
                return Json(new { success = false, message = "No IDs provided" });
            }

            var results = new List<(bool success, bool refSuccess, string message)>();

            var ids = id.Split(",", StringSplitOptions.RemoveEmptyEntries)

                 .Select(x => x.Trim())
                 .ToList();
            DeleteHistoryViewModel model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo.CompanyCode;

            var result = await branchTypeInfoService.DeleteBranchTypeInfo(ids, model);

            results.Add(result);

            // Aggregate outcome

            bool overallSuccess = results.All(r => r.success);

            bool refSuccess = results.All(r => r.refSuccess);

            string combinedMessage = overallSuccess

                ? "Delete Successfully"

                : string.Join("; ", results.Where(r => !r.success).Select(r => r.message));

            return Json(new { success = overallSuccess, message = combinedMessage, refSuccess = refSuccess });

        }
    }
}
