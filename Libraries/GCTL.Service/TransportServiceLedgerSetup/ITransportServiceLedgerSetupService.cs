using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.TransportServiceLedgerSetup;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.TransportServiceLedgerSetup
{
    public interface ITransportServiceLedgerSetupService
    {
        Task<List<TransportServiceLedgerSetupViewModel>> GetAllAsync();
        Task<TransportServiceLedgerSetupViewModel> GetByIdAsync(string id);

        Task<bool> SaveAsync(TransportServiceLedgerSetupViewModel entityVM);
        Task<bool> UpdateAsync(TransportServiceLedgerSetupViewModel entityVM);

        Task<IEnumerable<CommonSelectModel>> SelectServiceTypesAsync();

        Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model);

        Task<bool> IsExistAsync(string cnfId, string transportId, string currentTslsid);

        Task<bool> PagePermissionAsync(string accessCode);
        Task<bool> SavePermissionAsync(string accessCode);
        Task<bool> UpdatePermissionAsync(string accessCode);
        Task<bool> DeletePermissionAsync(string accessCode);
    }
}
