using GCTL.Core.DataTables;

namespace GCTL.Core.ViewModels.OFRSection.OFRFinalApproval
{
    public class OFRFinalApprovalTopGridVM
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

    public class OFRFinalApprovalMasterVM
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
        public string? Remarks { get; set; }
        public bool IsReviewed { get; set; }
        public List<OFRFinalApprovalDetailVM> Details { get; set; } = new();
    }

    public class OFRFinalApprovalDetailVM
    {
        public decimal Tc { get; set; }
        public string OFRDetailsID { get; set; } = string.Empty;
        public string? SerialNo { get; set; }
        public string? ExpenseHeadName { get; set; }
        public string? IsReceiptable { get; set; }
        public string? ServiceTypeName { get; set; }
        public string? Remarks { get; set; }
        public decimal ReqAmount { get; set; }
        public decimal ForwardAmount { get; set; }
        public decimal ApprovedAmount { get; set; }
    }

    public class OFRFinalApprovalSaveVM
    {
        public string OFRNo { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public string ApprovalStatus { get; set; } = string.Empty; // "Approved" or "Cancelled"
        public string? Remarks { get; set; }
        public bool IsReviewed { get; set; }
        public List<OFRFinalApprovalDetailSaveItem> Details { get; set; } = new();
    }

    public class OFRFinalApprovalDetailSaveItem
    {
        public string OFRDetailsID { get; set; } = string.Empty;
        public decimal ApprovedAmount { get; set; }
    }

    public class OFRFinalApprovalBottomGridVM
    {
        public decimal TC { get; set; }
        [Searchable] public string? OFRNo { get; set; }
        [Searchable] public DateTime? OFRDate { get; set; }
        [Searchable] public string JobNo { get; set; } = string.Empty;
        [Searchable] public string? CustomerName { get; set; }
        [Searchable] public string? ServiceType { get; set; }
        [Searchable] public string? ApprovalStatus { get; set; }
        public string? CheckForwardReviewed { get; set; }
        [Searchable] public string? OFRDisburseStatus { get; set; }
        [Searchable] public string? Remarks { get; set; }
        public string? IsReviewed { get; set; }
        [Searchable] public string? EntryUser { get; set; }
        public DateTime? EntryDate { get; set; }
    }
}
