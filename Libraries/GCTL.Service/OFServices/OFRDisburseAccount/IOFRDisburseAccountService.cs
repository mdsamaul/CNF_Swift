using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Accounts;
using GCTL.Core.ViewModels.OFRSection.OFRDisburseAccount;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace GCTL.Service.OFServices.OFRDisburseAccount
{
    public interface IOFRDisburseAccountService
    {
        Task<PaginationResponse<OFRDisburseAccountTopGridVM>> GetPendingListAsync(
            PaginationRequest request,
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "");

        Task<OFRDisburseAccountMasterVM?> GetDetailByOfrNoAsync(string ofrNo);

        Task<IEnumerable<SelectListItem>> GetBankAccountOptionsAsync(string paymentMode);

        Task<IEnumerable<SelectListItem>> GetPaidToOptionsAsync(string paidAs);

        Task<CommonReturnViewModel> SaveDisburseAccountAsync(OFRDisburseAccountSaveVM model, UserInfoViewModel? userInfo);

        Task<PaginationResponse<OFRDisburseAccountBottomGridVM>> GetHistoryListAsync(
            PaginationRequest request,
            string? statusFilter = null,
            string? dateFrom = null,
            string? dateTo = null);
    }
}
