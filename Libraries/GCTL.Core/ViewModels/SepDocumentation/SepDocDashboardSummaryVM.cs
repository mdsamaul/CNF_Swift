using System;
using System.Collections.Generic;

namespace GCTL.Core.ViewModels.SepDocumentation
{
    public class SepDocDashboardSummaryVM
    {
        public int TotalJobs { get; set; }
        public int PendingJobs { get; set; }
        public int InTransitJobs { get; set; }
        public int ClearanceJobs { get; set; }
        public int DeliveredJobs { get; set; }
        public int DocsPendingJobs { get; set; }
        public int ArrivalsNext7Days { get; set; }
        public double AvgClearanceDays { get; set; }
        public double OnTimeDeliveryRate { get; set; }
        public decimal TotalInvoiceValueBDT { get; set; }
        public string TotalInvoiceValueFormatted { get; set; } = "BDT 0";

        // Aliases for frontend flexibility
        public int PendingCount { get => PendingJobs; set => PendingJobs = value; }
        public int InTransitCount { get => InTransitJobs; set => InTransitJobs = value; }
        public int DeliveredCount { get => DeliveredJobs; set => DeliveredJobs = value; }
        public int DocsPendingCount { get => DocsPendingJobs; set => DocsPendingJobs = value; }
        public int UpcomingArrivalsCount { get => ArrivalsNext7Days; set => ArrivalsNext7Days = value; }

        public List<ModeBreakdownItemDto> ModeBreakdown { get; set; } = new();
        public List<StatusBreakdownItemDto> StatusBreakdown { get; set; } = new();
        public List<UpcomingArrivalItemDto> UpcomingArrivals { get; set; } = new();
    }

    public class ModeBreakdownItemDto
    {
        public string? ShipmentModeId { get; set; }
        public string? ModeId { get => ShipmentModeId; set => ShipmentModeId = value; }
        public string ShipmentMode { get; set; } = "";
        public string ModeName { get => ShipmentMode; set => ShipmentMode = value; }
        public int JobCount { get; set; }
        public int Count { get => JobCount; set => JobCount = value; }
        public decimal TotalBdtValue { get; set; }
        public double Percentage { get; set; }
    }

    public class StatusBreakdownItemDto
    {
        public string StatusName { get; set; } = "";
        public int JobCount { get; set; }
        public int Count { get => JobCount; set => JobCount = value; }
        public double Percentage { get; set; }
        public string Color { get; set; } = "#1d5fb4";
        public string ColorHex { get => Color; set => Color = value; }
    }

    public class UpcomingArrivalItemDto
    {
        public decimal Tc { get; set; }
        public string JobNo { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string ShipmentMode { get; set; } = "";
        public string Mode { get => ShipmentMode; set => ShipmentMode = value; }
        public DateTime? Eta { get; set; }
        public DateTime? ArrivalDate { get => Eta; set => Eta = value; }
        public string EtaFormatted { get; set; } = "";
        public string ArrivalDateFormatted { get => EtaFormatted; set => EtaFormatted = value; }
        public string PortName { get; set; } = "";
        public string Port { get => PortName; set => PortName = value; }
        public int DaysLeft { get; set; }
    }
}
