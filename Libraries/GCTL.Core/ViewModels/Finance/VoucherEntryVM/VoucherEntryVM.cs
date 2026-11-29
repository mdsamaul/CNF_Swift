using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace GCTL.Core.ViewModels.Finance.VoucherEntryVM
{
    public class VoucherEntryVM
    {
        public decimal? AutoId { get; set; }

        public string? VoucherEntryCodeNo { get; set; }

        [Display(Name = "Voucher No")]
        public string? VoucherNo { get; set; }

        [Required(ErrorMessage = "Voucher Type is required.")]
        [Display(Name = "Voucher Type")]
        public string VoucherType_Code { get; set; } = string.Empty;

        public string? VoucherTypeName { get; set; }
        public string? VoucherTypeShortName { get; set; }
        public string? VoucherTypeFullName { get; set; }

        [Required(ErrorMessage = "Voucher Date is required.")]
        [Display(Name = "Voucher Date")]
        public DateTime VoucherDate { get; set; } = DateTime.Today;

        public string VoucherDateFormatted => VoucherDate.ToString("dd/MM/yyyy");

        public string VoucherDateIso => VoucherDate.ToString("yyyy-MM-dd");

        public string? CompanyCode { get; set; }

        public string? Main_CompanyCode { get; set; }

        public string? CompanyName { get; set; }
        public string? CompanyAddress { get; set; }

        public string? BranchCode { get; set; }

        public string? BranchName { get; set; }

        public string? FinancialYear { get; set; }

        public string? PeriodCodeNo { get; set; }

        public string? CostCenterCodeNo { get; set; }

        [MaxLength(50, ErrorMessage = "Reference cannot exceed 50 characters.")]
        [Display(Name = "Reference / Invoice No")]
        public string? Reference { get; set; }

        [MaxLength(50, ErrorMessage = "Invoice No cannot exceed 50 characters.")]
        public string? InvoiceNo { get; set; }

        [MaxLength(50)]
        [Display(Name = "Job No")]
        public string? JobNo { get; set; }

        [Display(Name = "Entry Date")]
        public DateTime? EntryDate { get; set; }
        public string? EntryDateFormatted => EntryDate?.ToString("dd/MM/yyyy");

        [Display(Name = "Is Checked")]
        public string? IsChecked { get; set; } = "N"; // "Y", "N", "R"

        [Required(ErrorMessage = "Narration is required.")]
        [MaxLength(500, ErrorMessage = "Narration cannot exceed 500 characters.")]
        [Display(Name = "Narration")]
        public string? Narration { get; set; }

        [Display(Name = "Status")]
        public string IsApproved { get; set; } = "Pending Approval"; // "Pending Approval" or "Posted" / "Approved" / "Y"

        public string? EmployeeId { get; set; }
        public string? PreparedBy { get; set; }
        public string? ApprovedBy { get; set; }

        public DateTime? ApprovedDate { get; set; }

        public decimal TotalDebit { get; set; }

        public decimal TotalCredit { get; set; }

        public decimal TotalAmount => TotalDebit > 0 ? TotalDebit : TotalCredit;

        public string? AmountInWords { get; set; }

        public List<VoucherEntryDetailVM> Details { get; set; } = new List<VoucherEntryDetailVM>();
    }
}
