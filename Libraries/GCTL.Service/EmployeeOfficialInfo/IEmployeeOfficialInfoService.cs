using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.HrmEmployeeOfficialInfo;

namespace GCTL.Service.EmployeeOfficialInfo
{
    public interface IEmployeeOfficialInfoService
    {
        #region Permissions
        Task<bool> PagePermissionAsync(string accessCode);
        Task<bool> SavePermissionAsync(string accessCode);
        Task<bool> UpdatePermissionAsync(string accessCode);
        Task<bool> DeletePermissionAsync(string accessCode);
        #endregion

        #region CRUD
        Task<List<HrmEmployeeOfficialInfoSetupViewModel>> GetAllAsync();
        Task<List<HrmEmployeeOfficialInfoSetupViewModel>> GetByEmployeeAsync(string employeeId);
        Task<HrmEmployeeOfficialInfoSetupViewModel> GetByIdAsync(string code);
        Task<bool> SaveAsync(HrmEmployeeOfficialInfoSetupViewModel model);
        Task<bool> UpdateAsync(HrmEmployeeOfficialInfoSetupViewModel model);
        Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model);

        Task<List<HolidayWeekenderOFFDto>> GetHolidayAndWeekendAsync(int year);
        #endregion

        #region Others
        Task<HrmEmployeeOfficialInfoSetupViewModel> GetEmployeeDetailsByCode(string code);
        Task<bool> IsExistsByCode(string code);
        IEnumerable<CommonSelectModel> EmployeeSelection();
        #endregion

    }
}
