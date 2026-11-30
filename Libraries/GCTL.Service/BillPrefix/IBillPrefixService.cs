using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.BillPrefix;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.BillPrefix
{
    public interface IBillPrefixService
    {
        Task<List<BillPrefixSetupViewModel>> GetAllAsync();
        Task<BillPrefixSetupViewModel?> GetByIdAsync(string code);

        Task<bool> SaveAsync(BillPrefixSetupViewModel entityVM);
        Task<bool> UpdateAsync(BillPrefixSetupViewModel entityVM);

        Task<IEnumerable<CommonSelectModel>> SelectionBillPrefixAsync();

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
