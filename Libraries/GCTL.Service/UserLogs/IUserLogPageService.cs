using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.UserLogs;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.UserLogs
{
    public interface IUserLogPageService
    {
        Task<bool> PagePermissionAsync(string accessCode);
        Task<(List<UserLogVM> Data, int TotalRecords, int FilterRecords)> GetPaginatedDataAsync(
            string searchValue, int page, int pageSize, string sortColumn, string sortDirection, List<string>? employeeIds = null);
        Task<List<CommonSelectModel>> GetUserDropdown();
        Task<(List<CommonSelectModel> Data, bool HasMore)> GetUserDropdown(string search, int page, int pageSize = 20);
        Task<UsersResultDto<CommonSelectModel>> GetUsersAsync(PagedClassVM req);
    }
}

