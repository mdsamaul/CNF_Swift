using GCTL.Core.ViewModels.AssessmentReport;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.AssessmentReport
{
    public interface IActualAssessmentReportService
    {
        Task<ActualAssessmentReportResultVM> GetGridDataAsync(ActualAssessmentReportFilterVM filter);
        Task<List<ActualAssessmentReportItemVM>> GetAllForExportAsync(ActualAssessmentReportFilterVM filter);
        Task<byte[]> GeneratePdfReportAsync(ActualAssessmentReportFilterVM filter);
        Task<byte[]> GenerateExcelReportAsync(ActualAssessmentReportFilterVM filter);
        Task<byte[]> GenerateCsvReportAsync(ActualAssessmentReportFilterVM filter);
    }
}
