using GCTL.Core.Helpers;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.ShipmentModel;
using GCTL.Service.Common;
using GCTL.Service.ShipmentModel;
using GCTL.UI.Core.ViewModels.ShipmentModel;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.UI.Core.Controllers
{
    public class ShipmentModelController : BaseController
    {
        #region Service & Repository
        public readonly IShipmentModelService shipmentModelService;
        private readonly ICommonService commonService;
        private string strMaxNO = string.Empty;

        public ShipmentModelController(
            IShipmentModelService shipmentModelService,
            ICommonService commonService)
        {
            this.shipmentModelService = shipmentModelService;
            this.commonService = commonService;
        }
        #endregion

        #region Index
        public async Task<IActionResult> Index()
        {
            var hasPermission = await shipmentModelService.PagePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return RedirectToAction("Login", "Accounts");
            }

            var model = new ShipmentModelPageViewModel
            {
                PageUrl = Url.Action(nameof(Index))
            };

            try
            {
                var list = await shipmentModelService.GetAllAsync();
                model.ShipmentModelList = list ?? new List<ShipmentModelSetupViewModel>();

                commonService.FindMaxNo(ref strMaxNO, "ShipmentModelId", "CF_ShipmentModel", 3);

                model.Setup = new ShipmentModelSetupViewModel
                {
                    ShipmentModelId = strMaxNO,
                    AutoId = 0,
                    Id = 0
                };
            }
            catch (Exception ex)
            {
                model.ShipmentModelList = new List<ShipmentModelSetupViewModel>();
                model.Setup = new ShipmentModelSetupViewModel();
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
            var model = new ShipmentModelSetupViewModel();
            commonService.FindMaxNo(ref strMaxNO, "ShipmentModelId", "CF_ShipmentModel", 3);

            if (!string.IsNullOrEmpty(id))
            {
                model = await shipmentModelService.GetByIdAsync(id);
                if (model == null)
                {
                    return NotFound();
                }
            }
            else
            {
                model.ShipmentModelId = strMaxNO;
                model.AutoId = 0;
                model.Id = 0;
            }

            return PartialView($"_{nameof(Setup)}", model);
        }
        #endregion

        #region Post Setup
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Setup(ShipmentModelSetupViewModel modelVM)
        {
            try
            {
                if (await shipmentModelService.IsExistAsync(modelVM.ShipmentModelName ?? "", modelVM.ShipmentModelId ?? ""))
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
                    var hasSavePermission = await shipmentModelService.SavePermissionAsync(LoginInfo.AccessCode);
                    if (hasSavePermission)
                    {
                        await shipmentModelService.SaveAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Saved Successfully.", lastCode = modelVM.ShipmentModelId });
                    }
                    else
                    {
                        return Json(new { isSuccess = false, message = "You have no access to save.", noSavePermission = true });
                    }
                }
                else
                {
                    var hasUpdatePermission = await shipmentModelService.UpdatePermissionAsync(LoginInfo.AccessCode);
                    if (hasUpdatePermission)
                    {
                        await shipmentModelService.UpdateAsync(modelVM);
                        return Json(new { isSuccess = true, message = "Updated Successfully.", lastCode = modelVM.ShipmentModelId });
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

            var hasPermission = await shipmentModelService.DeletePermissionAsync(LoginInfo.AccessCode);
            if (!hasPermission)
            {
                return Json(new { success = false, message = "You have no access." });
            }

            var model = new DeleteHistoryViewModel();
            model.ToAudit(LoginInfo);
            model.CompanyCode = LoginInfo.CompanyCode;

            var success = await shipmentModelService.DeleteTab(ids, model);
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
                var list = await shipmentModelService.GetAllAsync() ?? new List<ShipmentModelSetupViewModel>();
                return Json(new { data = list });
            }
            catch (Exception ex)
            {
                return Json(new { data = new List<ShipmentModelSetupViewModel>(), error = ex.Message });
            }
        }
        #endregion
    }
}
