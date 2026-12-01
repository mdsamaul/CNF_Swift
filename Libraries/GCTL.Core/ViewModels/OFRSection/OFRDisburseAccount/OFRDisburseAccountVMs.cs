using GCTL.Core.DataTables;

namespace GCTL.Core.ViewModels.OFRSection.OFRDisburseAccount
{
    public class OFRDisburseAccountTopGridVM
    {
        public decimal TC { get; set; }
        [Searchable] public string? OFRNo { get; set; }
        [Searchable] public DateTime? OFRDate { get; set; }
        [Searchable] public string JobNo { get; set; } = string.Empty;
        [Searchable] public DateTime? JobDate { get; set; }
        [Searchable] public DateTime? DocReceivedDate { get; set; }
        public string? CustomerID { get; set; }
        [Searchable] public string? CustomerName { get; set; }
        [Searchable] public string? CustomerAddress { get; set; }
        [Searchable] public string? Invoice { get; set; }
        [Searchable] public string? BENo { get; set; }
        public string? ShipmentModeID { get; set; }
        [Searchable] public string? ShipmentMode { get; set; }
        public string? BranchID { get; set; }
        public string? PortID { get; set; }
        public string? JobStatus { get; set; }
    }

    public class OFRDisburseAccountMasterVM
    {
        public string OFRNo { get; set; } = string.Empty;
        public DateTime? OFRDate { get; set; }
        public string JobNo { get; set; } = string.Empty;
        public string? BranchName { get; set; }
        public string? ServiceType { get; set; }
        public string? ShipmentModeID { get; set; }
        public string? CustomerID { get; set; }
        public string? CustomerName { get; set; }
        public string? MaterialDescription { get; set; }
        public decimal? Quantity { get; set; }
        public string? QuantityUnit { get; set; }
        public decimal? Weight { get; set; }
        public string? WeightUnit { get; set; }
        public string? InvoiceNo { get; set; }
        public string? ApprovalStatus { get; set; }
        public DateTime? DisburseDate { get; set; }
        public string? Remarks { get; set; }
        public bool IsVoucherCheckReviewed { get; set; }
        public string? DefaultPaidTo { get; set; }
        public List<OFRDisburseAccountDetailVM> Details { get; set; } = new();
    }

    public class OFRDisburseAccountDetailVM
    {
        public decimal Tc { get; set; }
        public string OFRDetailsID { get; set; } = string.Empty;
        public string? SerialNo { get; set; }
        public string? ExpenseHeadName { get; set; }
        public string? IsReceiptable { get; set; }
        public string? ServiceTypeName { get; set; }
        public string? Remarks { get; set; }
        public decimal ApprovedAmount { get; set; }
        public string PaymentMode { get; set; } = "Cash"; // None, Cash, Bank
        public string? BankAccount { get; set; }
        public string? PaidAs { get; set; } // 01=Advance to Employees, 02=Vendor/Payable, 03=Other
        public string? PaidTo { get; set; }
    }

    public class OFRDisburseAccountSaveVM
    {
        public string OFRNo { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public string ApprovalStatus { get; set; } = string.Empty; // "Approved" or "Cancelled"
        public DateTime? DisburseDate { get; set; }
        public string? Remarks { get; set; }
        public bool IsVoucherCheckReviewed { get; set; }
        public List<OFRDisburseAccountDetailSaveItem> Details { get; set; } = new();
    }

    public class OFRDisburseAccountDetailSaveItem
    {
        public string OFRDetailsID { get; set; } = string.Empty;
        public string PaymentMode { get; set; } = "Cash";
        public string? BankAccount { get; set; }
        public string? PaidAs { get; set; }
        public string? PaidTo { get; set; }
    }

    public class OFRDisburseAccountBottomGridVM
    {
        public decimal TC { get; set; }
        [Searchable] public string? OFRNo { get; set; }
        public DateTime? DisburseDate { get; set; }
        [Searchable] public string JobNo { get; set; } = string.Empty;
        [Searchable] public string? CustomerName { get; set; }
        [Searchable] public string? ServiceType { get; set; }
        [Searchable] public string? ApprovalStatus { get; set; }
        public string? FinalApprovalReviewed { get; set; }
        [Searchable] public string? AccountantName { get; set; }
        [Searchable] public string? VoucherNo { get; set; }
        public string? CheckStatus { get; set; }
        public string? ReviewNotes { get; set; }
        public string? IsCheckReviewed { get; set; }
    }
}
