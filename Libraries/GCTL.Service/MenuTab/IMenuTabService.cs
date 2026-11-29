using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.MenuTab;

namespace GCTL.Service.MenuTab
{
    public interface IMenuTabService
    {
        Task<CommonReturn> DeleteAccessCodes(List<string> selectedIds);
        CommonReturn DeleteMultipleMenu(List<int> ids);
        Task<CommonReturn> GetAccessCodeMenu(string accessCodeId);
        Task<CommonReturn> GetAccessListTable(string? userType = null);
        Task<string> GetAccessName(string accessCodeId);
        Task<CommonReturn> GetChildByParentId(string parentId);
        Task<CommonReturn> GetGChildByChildId(string childId);
        Task<int> GetOrderCountByParent(string parentId);
        Task<int> GetOrderCountByParentChild(string parentId, string childId);
        Task<int> GetOrderCountByParentChildGchild(string parentId, string childId, string grandChildId);
        Task<CommonReturn> GetParentsList();
        Task<int> GetParentsListCount();
        CommonReturn SaveAccessMenu(MenuAccessDto dto);
        Task<CommonReturn> SaveChangeOrder(List<MenuOrderUpdateDto> orderData);
        Task<CommonReturn> SaveMenu(MenuTabPostViewModel model);
        Task<CommonReturn> UpdateAsync(MenuTabPostViewModel model);
        Task<bool> UpdateMenuOrder(List<MenuOrderUpdateDto> orderedMenus);
       
    }
}
