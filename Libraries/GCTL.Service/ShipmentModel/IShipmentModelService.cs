using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.ShipmentModel;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.ShipmentModel
{
    public interface IShipmentModelService
    {
        Task<List<ShipmentModelSetupViewModel>> GetAllAsync();
        Task<ShipmentModelSetupViewModel?> GetByIdAsync(string code);

        Task<bool> SaveAsync(ShipmentModelSetupViewModel entityVM);
        Task<bool> UpdateAsync(ShipmentModelSetupViewModel entityVM);

        Task<IEnumerable<CommonSelectModel>> SelectionShipmentModelAsync();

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
