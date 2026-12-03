using GCTL.Core.DataTables;
using GCTL.Core.ViewModels.ExtraJobMiscellaneous;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.ExtraJobMiscellaneous
{
    public interface IExtraJobMiscellaneousService
    {
        Task<string> GetNextEjmidAsync();
        Task<PaginationResponse<ExtraJobMiscellaneousJobItemVM>> GetJobListAsync(
            PaginationRequest request,
            string customerId = "",
            string expenseTypeId = "");
        Task<PaginationResponse<ExtraJobMiscellaneousListItemVM>> GetSavedListAsync(
            PaginationRequest request,
            string? employeeId);
        Task<ExtraJobMiscellaneousDetailVM?> GetByEjmidAsync(string ejmid);
        Task<(bool Success, string Message, string? Ejmid)> SaveOrUpdateAsync(ExtraJobMiscellaneousSaveVM model);
        Task<(bool Success, string Message)> DeleteBulkAsync(List<string> ejmids);
        Task<List<ExtraJobDropdownItemVM>> GetCustomerOptionsAsync();
        Task<List<ExtraJobDropdownItemVM>> GetExpenseTypeOptionsAsync();
    }
}
