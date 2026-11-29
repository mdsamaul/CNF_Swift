using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.JobStatusReport;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.JobStatusReport
{
    public interface IJobStatusReportService
    {
        Task<List<CommonSelectModel>> GetBranchesAsync();
        Task<JobStatusSummaryDTO> GetSummaryAsync(string? customerId, string? shipmentModeId = null, string? branchCode = null);
        Task<List<SeaJobReportItemDTO>> GetSeaJobsAsync(JobStatusReportFilterVM filter);
        Task<List<AirJobReportItemDTO>> GetAirJobsAsync(JobStatusReportFilterVM filter);
        Task<byte[]> GenerateExcelReportAsync(JobStatusReportFilterVM filter);
        Task<byte[]> GeneratePdfReportAsync(JobStatusReportFilterVM filter);
        Task<byte[]> GenerateCsvReportAsync(JobStatusReportFilterVM filter);
        Task<byte[]> ExportCachedAsync(JobStatusReportFilterVM filter, string exportFormat);
    }
}
