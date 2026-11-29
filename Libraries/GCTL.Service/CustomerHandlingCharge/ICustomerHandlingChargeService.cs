using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.CustomerHandlingCharge;
using GCTL.Core.ViewModels.DeleteHistories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.CustomerHandlingCharge
{
    public interface ICustomerHandlingChargeService
    {
        Task<List<CustomerHandlingChargeViewModel>> GetAllAsync();
        Task<CustomerHandlingChargeViewModel> GetByIdAsync(string id);

        Task<bool> SaveAsync(CustomerHandlingChargeViewModel entityVM);
        Task<bool> UpdateAsync(CustomerHandlingChargeViewModel entityVM);

        Task<int> GetNextSerialNoAsync();

        Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model);

        Task<bool> IsExistAsync(string headName, string currentChcid);

        Task<bool> PagePermissionAsync(string accessCode);
        Task<bool> SavePermissionAsync(string accessCode);
        Task<bool> UpdatePermissionAsync(string accessCode);
        Task<bool> DeletePermissionAsync(string accessCode);
    }
}
