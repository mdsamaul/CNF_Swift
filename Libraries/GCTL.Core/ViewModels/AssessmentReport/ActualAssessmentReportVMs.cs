using System;
using System.Collections.Generic;

namespace GCTL.Core.ViewModels.AssessmentReport
{
    public class ActualAssessmentReportFilterVM
    {
        public string? DateFrom { get; set; }
        public string? DateTo { get; set; }
        public string? DateRange { get; set; }
        public string? ModeOfShipment { get; set; }
        public string? TypeOfDoc { get; set; }
        public string? CustomerId { get; set; }
        public string? ImporterName { get; set; }
        public string? JobNo { get; set; }
        public string? SearchTerm { get; set; }
        public string? SelectedTCs { get; set; }
        public string? Format { get; set; } = "Preview"; // Preview, PDF, Excel, CSV

        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public string SortColumn { get; set; } = "Date";
        public string SortOrder { get; set; } = "DESC";
    }

    public class ActualAssessmentReportItemVM
    {
        public decimal TC { get; set; }
        public DateTime? Date { get; set; }
        public string DateFormatted => Date.HasValue ? Date.Value.ToString("dd/MM/yyyy") : "-";

        public string JobNo { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string ImporterName { get; set; } = string.Empty;
        public string ModeOfShipment { get; set; } = string.Empty;
        public string TypeOfDoc { get; set; } = string.Empty;

        public string InvoiceNo { get; set; } = string.Empty;
        public decimal InvoiceValueUSD { get; set; }
        public string InvoiceValueUSDFormatted => InvoiceValueUSD > 0 ? InvoiceValueUSD.ToString("N2") : "-";

        public DateTime? BLDate { get; set; }
        public string BLDateFormatted => BLDate.HasValue ? BLDate.Value.ToString("dd/MM/yyyy") : "-";

        public string AssessmentNo { get; set; } = string.Empty;
        public decimal AssessableRateBDT { get; set; }
        public string AssessableRateBDTFormatted => AssessableRateBDT > 0 ? AssessableRateBDT.ToString("N2") : "-";

        public decimal AssessableValueBDT { get; set; }
        public string AssessableValueBDTFormatted => AssessableValueBDT > 0 ? AssessableValueBDT.ToString("N2") : "-";
    }

    public class ActualAssessmentReportSummaryVM
    {
        public int TotalRecords { get; set; }
        public decimal TotalInvoiceUSD { get; set; }
        public decimal TotalAssessmentBDT { get; set; }
        public string TotalInvoiceUSDFormatted => TotalInvoiceUSD.ToString("N2");
        public string TotalAssessmentBDTFormatted => TotalAssessmentBDT.ToString("N2");
    }

    public class ActualAssessmentReportResultVM
    {
        public List<ActualAssessmentReportItemVM> Items { get; set; } = new();
        public ActualAssessmentReportSummaryVM Summary { get; set; } = new();
        public int TotalCount { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
    }
}
