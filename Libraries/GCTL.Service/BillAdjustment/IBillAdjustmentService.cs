using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.ClearAndF.BillAdjustment;

namespace GCTL.Service.BillAdjustment
{
    public interface IBillAdjustmentService
    {
        // Legacy / Compatibility endpoints
        Task<List<ApprovedBillListDto>> GetApprovedBillsAsync(DateTime? dateFrom, DateTime? dateTo, string? searchTerm = null, string? companyCode = null);
        Task<BillAdjustmentScreenDataResponse?> GetBillDetailsByBillNoAsync(string billNo);
        Task<CommonReturnViewModel> SaveAdjustmentAsync(BillAdjustmentSaveRequestDto model);
        Task<string> GetNextAdjustmentNoAsync(string adjustmentType);
        Task<List<ChcHeadOptionDto>> GetChcHeadsAsync();

        // New Single-Screen SPA endpoints (matching BillAdjustmentEntry.html)
        Task<BillAdjustmentDashboardResponse> GetDashboardDataAsync(DateTime? dateFrom, DateTime? dateTo, string? branch = null, string? mode = null, string? customer = null);
        Task<BillAdjustmentContextDto?> GetBillAdjustmentContextAsync(string billNo);
        Task<CommonReturnViewModel> DeleteAdjustmentAsync(string adjustmentNo);
    }
}
