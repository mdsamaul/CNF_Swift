using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Data.Models;
using GCTL.Service.Pagination;

namespace GCTL.Service.ShipmentMode
{
    public interface IShipmentMode
    {
        Task<List<ShipmentModeVM>> GetAllAsync();
        Task<ShipmentModeVM> GetByIdAsync(int id);
        Task<bool> SaveAsync(ShipmentModeVM model);
        Task<bool> UpdateAsync(ShipmentModeVM model);
        Task<bool> DeleteAsync(int id);
        Task<bool> IsExistAsync(int id);
        Task<PaginationResponse<ShipmentModeVM>> GetPaginatedAsync(PaginationRequest request);
        Task<string> GetLastUnitAsync();
        Task<bool> BulkDeleteAsync(List<int> ids);
        Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model);
        Task<bool> IsDuplicateAsync(ShipmentModeVM model);
        Task<List<ShipmentModeVM>> GetAllExpenseTypesAsync();
        Task<List<ShipmentModeVM>> GetShipmentModeDetailsAsync(string transportModeTypeId);

        #region Permission all type
        Task<bool> PagePermissionAsync(string accessCode);
        Task<bool> SavePermissionAsync(string accessCode);
        Task<bool> UpdatePermissionAsync(string accessCode);
        Task<bool> DeletePermissionAsync(string accessCode);
        Task<List<string>> GetPermittedTabsAsync(string accessCode);
        #endregion
    }
}
