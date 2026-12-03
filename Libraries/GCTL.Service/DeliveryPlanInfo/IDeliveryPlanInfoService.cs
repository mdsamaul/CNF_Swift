using System.Collections.Generic;
using System.Threading.Tasks;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels.DeliveryPlanInfo;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace GCTL.Service.DeliveryPlanInfo
{
    public interface IDeliveryPlanInfoService
    {
        Task<PaginationResponse<DeliveryPlanJobItemVM>> GetPendingJobsAsync(
            PaginationRequest request,
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "");

        Task<DeliveryPlanJobHeaderVM?> GetJobHeaderAsync(string jobNo);

        Task<string> GenerateNextDeliveryPlanIdAsync();

        Task<PaginationResponse<DeliveryPlanGridItemVM>> GetDeliveryPlansAsync(PaginationRequest request);

        Task<DeliveryPlanSetupVM?> GetByDeliveryPlanIdAsync(string deliveryPlanId);

        Task<(bool Success, string Message, string? DeliveryPlanId)> SaveAsync(DeliveryPlanSetupVM model);

        Task<(bool Success, string Message)> DeleteAsync(List<string> deliveryPlanIds, string? deletedBy, string? ip);

        Task<List<SelectListItem>> GetCustomerDropdownAsync();

        Task<List<SelectListItem>> GetShipmentModeDropdownAsync();
    }
}
