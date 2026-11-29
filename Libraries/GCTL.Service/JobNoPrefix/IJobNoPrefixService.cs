using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.JobNoPrefix;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.JobNoPrefix
{
    public interface IJobNoPrefixService
    {
        Task<List<JobNoPrefixSetupViewModel>> GetAllAsync();
        Task<JobNoPrefixSetupViewModel> GetByIdAsync(string code);

        Task<bool> SaveAsync(JobNoPrefixSetupViewModel entityVM);
        Task<bool> UpdateAsync(JobNoPrefixSetupViewModel entityVM);

        Task<IEnumerable<CommonSelectModel>> SelectionJobNoPrefixAsync();

        Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model);

        Task<bool> IsExistByCodeAsync(string code);
        Task<bool> IsExistAsync(string name);
        Task<bool> IsExistAsync(string name, string typeCode);

        Task<bool> PagePermissionAsync(string accessCode);
        Task<bool> SavePermissionAsync(string accessCode);
        Task<bool> UpdatePermissionAsync(string accessCode);
        Task<bool> DeletePermissionAsync(string accessCode);
    }
}
