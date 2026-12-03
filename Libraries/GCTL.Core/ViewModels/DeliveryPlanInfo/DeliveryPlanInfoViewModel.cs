using System;
using System.Collections.Generic;
using GCTL.Core.ViewModels;

namespace GCTL.Core.ViewModels.DeliveryPlanInfo
{
    public class DeliveryPlanJobItemVM
    {
        public decimal Tc { get; set; }
        public string JobNo { get; set; } = string.Empty;
        public string ConsoleNo { get; set; } = string.Empty;
        public DateTime? JobDate { get; set; }
        public string ShipmentModeID { get; set; } = string.Empty;
        public string ShipmentMode { get; set; } = string.Empty;
        public string CustomerID { get; set; } = string.Empty;
        public string Customer { get; set; } = string.Empty;
        public string CustomerAddress { get; set; } = string.Empty;
        public DateTime? DocReceivedDate { get; set; }
        public string Invoice { get; set; } = string.Empty;
        public string Beno { get; set; } = string.Empty;
        public string BranchID { get; set; } = string.Empty;
        public string PortID { get; set; } = string.Empty;
        public string JobStatus { get; set; } = string.Empty;
    }

    public class DeliveryPlanJobHeaderVM
    {
        public string JobNo { get; set; } = string.Empty;
        public string ConsoleNo { get; set; } = string.Empty;
        public string ShipmentMode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerAddress { get; set; } = string.Empty;
        public string LcValue { get; set; } = string.Empty;
        public string InvoiceNo { get; set; } = string.Empty;
        public string MaterialDescription { get; set; } = string.Empty;
        public string Qty { get; set; } = string.Empty;
        public string Weight { get; set; } = string.Empty;
        public string EtaDate { get; set; } = string.Empty;
        public string AtaDate { get; set; } = string.Empty;
        public string EtbDate { get; set; } = string.Empty;
        public string AtbDate { get; set; } = string.Empty;
        public string UnStuffingDate { get; set; } = string.Empty;
        public string DateOfClearance { get; set; } = string.Empty;
        public string JobRemarks { get; set; } = string.Empty;
        public string OfrNo { get; set; } = string.Empty;
    }

    public class DeliveryPlanGridItemVM
    {
        public decimal Tc { get; set; }
        public string DeliveryPlanId { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public string ConsoleNumber { get; set; } = string.Empty;
        public DateTime? DeliveryDateTime { get; set; }
        public string DeliveryDateTimeText { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
    }

    public class DeliveryPlanSetupVM : BaseViewModel
    {
        public decimal Tc { get; set; }
        public string DeliveryPlanId { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public List<string> JobNos { get; set; } = new();
        public string ConsoleNumber { get; set; } = string.Empty;
        public string DeliveryDateTime { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
        public string CreationDateText { get; set; } = string.Empty;
        public string LastUpdateDateText { get; set; } = string.Empty;
        public DeliveryPlanJobHeaderVM? JobHeader { get; set; }
    }
}
