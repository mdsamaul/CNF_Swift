using GCTL.Core.ViewModels.CfDefShedYard;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.CfDefShedYard
{
    public interface ICfDefShedYardService
    {
        Task<List<CfDefShedYardSetupViewModel>> GetAllAsync();
        Task<CfDefShedYardSetupViewModel?> GetByIdAsync(string code);

        Task<bool> SaveAsync(CfDefShedYardSetupViewModel entityVM);
        Task<bool> UpdateAsync(CfDefShedYardSetupViewModel entityVM);

        Task<IEnumerable<CommonSelectModel>> SelectionShedYardAsync();

        Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model);

        Task<bool> IsExistByCodeAsync(string code);
        Task<bool> IsExistAsync(string name);
        Task<bool> IsExistAsync(string name, string code);

        Task<bool> PagePermissionAsync(string accessCode);
        Task<bool> SavePermissionAsync(string accessCode);
        Task<bool> UpdatePermissionAsync(string accessCode);
        Task<bool> DeletePermissionAsync(string accessCode);
    }
}
