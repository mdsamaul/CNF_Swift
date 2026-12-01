using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Accounts;
using GCTL.Core.ViewModels.OFRSection.OFRCheckForward;

namespace GCTL.Service.OFServices.OFRCheckForward
{
    public interface IOFRCheckForwardService
    {
        Task<PaginationResponse<OFRCheckForwardTopGridVM>> GetPendingListAsync(
            PaginationRequest request,
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "");

        Task<OFRCheckForwardMasterVM?> GetDetailByOfrNoAsync(string ofrNo);

        Task<CommonReturnViewModel> SaveCheckForwardAsync(OFRCheckForwardSaveVM model, UserInfoViewModel? userInfo);

        Task<PaginationResponse<OFRCheckForwardBottomGridVM>> GetHistoryListAsync(
            PaginationRequest request,
            string? statusFilter = null,
            string? dateFrom = null,
            string? dateTo = null);
    }
}
