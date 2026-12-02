using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Accounts;
using GCTL.Core.ViewModels.OFRSection.OFRFinalApproval;

namespace GCTL.Service.OFServices.OFRFinalApproval
{
    public interface IOFRFinalApprovalService
    {
        Task<PaginationResponse<OFRFinalApprovalTopGridVM>> GetPendingListAsync(
            PaginationRequest request,
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "");

        Task<OFRFinalApprovalMasterVM?> GetDetailByOfrNoAsync(string ofrNo);

        Task<CommonReturnViewModel> SaveFinalApprovalAsync(OFRFinalApprovalSaveVM model, UserInfoViewModel? userInfo);

        Task<PaginationResponse<OFRFinalApprovalBottomGridVM>> GetHistoryListAsync(
            PaginationRequest request,
            string? statusFilter = null,
            string? dateFrom = null,
            string? dateTo = null);
    }
}
