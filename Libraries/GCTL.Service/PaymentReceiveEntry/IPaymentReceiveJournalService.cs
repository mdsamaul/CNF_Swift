using System.Collections.Generic;
using System.Threading.Tasks;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.Finance.VoucherEntryVM;
using GCTL.Core.ViewModels.PaymentReceiveEntry;

namespace GCTL.Service.PaymentReceiveEntry
{
    public interface IPaymentReceiveJournalService
    {
        Task<PaymentValidationResult> ValidatePaymentAsync(PaymentReceiveEntrySetupViewModel model);
        Task<PaymentReceiveJournalPreviewVM> CalculateJournalPreviewAsync(PaymentReceiveEntrySetupViewModel model);
        Task<VoucherEntryVM> BuildJournalVoucherAsync(PaymentReceiveEntrySetupViewModel model, int? userId = null);
        Task<CommonReturnViewModel> PostJournalAsync(PaymentReceiveEntrySetupViewModel model, int? userId = null, string? ip = null, string? mac = null);
        Task<CommonReturnViewModel> DeleteJournalByPaymentReceiveIdAsync(string paymentReceiveId, int? userId = null, DeleteHistoryViewModel? deleteHistory = null);
        Task<string?> GetVoucherNoByPaymentReceiveIdAsync(string paymentReceiveId);
        Task<List<CommonSelectModel>> GetCashBankAccountsAsync(string? paymentModeCode);
    }
}
