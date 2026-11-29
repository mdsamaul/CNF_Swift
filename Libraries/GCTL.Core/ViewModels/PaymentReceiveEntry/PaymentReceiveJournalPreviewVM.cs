using System;
using System.Collections.Generic;

namespace GCTL.Core.ViewModels.PaymentReceiveEntry
{
    public class PaymentReceiveJournalPreviewVM
    {
        public bool Success { get; set; } = true;
        public string? Message { get; set; }

        public string VoucherTypeCode { get; set; } = string.Empty;
        public string VoucherTypeName { get; set; } = string.Empty;
        public string? VoucherNo { get; set; }
        public DateTime VoucherDate { get; set; } = DateTime.Today;
        public string VoucherDateFormatted => VoucherDate.ToString("dd/MM/yyyy");

        public string? PaymentReceiveId { get; set; }
        public string? CustomerId { get; set; }
        public string? CustomerName { get; set; }
        public string? PaymentModeName { get; set; }
        public string? Narration { get; set; }
        public string? Reference { get; set; }
        public string? InvoiceNoList { get; set; }

        public decimal InvoiceSettledAmount { get; set; }
        public decimal CustomerAdvanceAmount { get; set; }
        public decimal AITAmount { get; set; }
        public string? AITChallanNo { get; set; }
        public decimal BankChargeAmount { get; set; }
        public decimal NetCashBankReceived { get; set; }

        public decimal TotalDebit { get; set; }
        public decimal TotalCredit { get; set; }
        public decimal Difference => Math.Round(TotalDebit - TotalCredit, 2);
        public bool IsBalanced => Math.Abs(Difference) == 0;

        public List<PaymentReceiveJournalLineVM> Lines { get; set; } = new List<PaymentReceiveJournalLineVM>();
        public List<PaymentReceiveInvoiceItem> InvoiceAllocations { get; set; } = new List<PaymentReceiveInvoiceItem>();
    }

    public class PaymentReceiveJournalLineVM
    {
        public string AccCode { get; set; } = string.Empty;
        public string AccountHeadName { get; set; } = string.Empty;
        public string? AccountHierarchy { get; set; }
        public string TrType { get; set; } = "Dr"; // "Dr" or "Cr"
        public decimal DebitAmount { get; set; }
        public decimal CreditAmount { get; set; }
        public string? Description { get; set; }
        public bool IsCashOrBank { get; set; }
    }
}
