using System;
using System.Collections.Generic;

namespace GCTL.Core.ViewModels.TransportBooking
{
    public class TransportBookingDashboardDto
    {
        public int TodayBookings { get; set; }
        public int TotalBookings { get; set; }
        public int PendingJobs { get; set; }
        public decimal TodayTransportCost { get; set; }
        public decimal TotalTransportCost { get; set; }
        public int SwiftCount { get; set; }
        public int HireCount { get; set; }
    }

    public class TransportBookingJobListDto
    {
        public int Id { get; set; }
        public string JobNo { get; set; } = string.Empty;
        public DateTime? DeliveryDateTime { get; set; }
        public string DeliveryDateTimeFormatted { get; set; } = string.Empty;
        public string ConsoleNumber { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string ServiceTypeId { get; set; } = string.Empty;
        public string ServiceTypeName { get; set; } = string.Empty;
        public string Ofrno { get; set; } = string.Empty;
        public string DeliveryPlanId { get; set; } = string.Empty;
    }

    public class TransportBookingJobDetailDto
    {
        public string JobNo { get; set; } = string.Empty;
        public string JobDateFormatted { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerAddress { get; set; } = string.Empty;
        public string DeliveryDateTimeFormatted { get; set; } = string.Empty;
        public string ServiceTypeId { get; set; } = string.Empty;
        public string ServiceTypeName { get; set; } = string.Empty;
        public decimal? Quantity { get; set; }
        public string Unit1 { get; set; } = string.Empty;
        public decimal? Weight { get; set; }
        public string Unit2 { get; set; } = string.Empty;
        public string ConsoleNumber { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
        public string Ofrno { get; set; } = string.Empty;
        public string DeliveryPlanId { get; set; } = string.Empty;
        public string PlaceOfLoadingId { get; set; } = string.Empty;
        public string DeliveryLocationCode { get; set; } = string.Empty;
        public int NumberOfTransport { get; set; }
        public string VehicleTypeId { get; set; } = string.Empty;
    }

    public class TransportBookingDetailItemDto
    {
        public decimal Tc { get; set; }
        public string TransportBookingDetailsId { get; set; } = string.Empty;
        public string TransportBookingId { get; set; } = string.Empty;
        public decimal? Quntity1 { get; set; }
        public string Unit1 { get; set; } = string.Empty;
        public string Unit1Name { get; set; } = string.Empty;
        public decimal? Quntity2 { get; set; }
        public string Unit2 { get; set; } = string.Empty;
        public string Unit2Name { get; set; } = string.Empty;
        public string VehicleTypeId { get; set; } = string.Empty;
        public string VehicleTypeName { get; set; } = string.Empty;
        public string OwnHairTransport { get; set; } = "Swift";
        public string VehicleNo { get; set; } = string.Empty;
        public string VendorId { get; set; } = string.Empty;
        public string VendorName { get; set; } = string.Empty;
        public string VendorBranchId { get; set; } = string.Empty;
        public string VendorBranchName { get; set; } = string.Empty;
        public string DriverName { get; set; } = string.Empty;
        public string DriverPhone { get; set; } = string.Empty;
        public decimal TransportCost { get; set; }
        public decimal? Miscellaneous { get; set; }
        public decimal? Demurrage { get; set; }
        public decimal AdvancedPayment { get; set; }
        public decimal LpdemuRate { get; set; }
        public decimal UnlPdemuRate { get; set; }
        public decimal LpstorageRate { get; set; }
        public decimal UnlPstorageRate { get; set; }
        public decimal OverWeight { get; set; }
        public string OverWeightUnitTypeId { get; set; } = string.Empty;
        public decimal OwunitCost { get; set; }
        public string OwunitCostUnitTypeId { get; set; } = string.Empty;
        public string Days { get; set; } = string.Empty;
        public string ChallanNo { get; set; } = string.Empty;
        public string ChallanDate { get; set; } = string.Empty;
        public string ChallanTime { get; set; } = string.Empty;
        public string ChallanDateTimeFormatted { get; set; } = string.Empty;
        public string ChallanInfo { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public string Ofrno { get; set; } = string.Empty;
        public string DeliveryPlanId { get; set; } = string.Empty;
        public string ConsoleNumber { get; set; } = string.Empty;
        public string TransArriDt { get; set; } = string.Empty;
        public string LoadingDt { get; set; } = string.Empty;
        public string DepDt { get; set; } = string.Empty;
        public string DelPointArriDt { get; set; } = string.Empty;
        public string DelUnloadingDt { get; set; } = string.Empty;
        public string DelDepDt { get; set; } = string.Empty;
    }

    public class TransportBookingSaveRequest
    {
        public string TransportBookingId { get; set; } = string.Empty;
        public string BookingDate { get; set; } = string.Empty;
        public string BookingTime { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public string Ofrno { get; set; } = string.Empty;
        public string DeliveryPlanId { get; set; } = string.Empty;
        public string ConsoleNumber { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;

        public string TransArriDate { get; set; } = string.Empty;
        public string TransArriTime { get; set; } = string.Empty;
        public string LoadingDate { get; set; } = string.Empty;
        public string LoadingTime { get; set; } = string.Empty;
        public string DepDate { get; set; } = string.Empty;
        public string DepTime { get; set; } = string.Empty;
        public string DelPointArriDate { get; set; } = string.Empty;
        public string DelPointArriTime { get; set; } = string.Empty;
        public string DelUnloadingDate { get; set; } = string.Empty;
        public string DelUnloadingTime { get; set; } = string.Empty;
        public string DelDepDate { get; set; } = string.Empty;
        public string DelDepTime { get; set; } = string.Empty;

        public bool IsEdit { get; set; }
    }

    public class TransportBookingMasterDto
    {
        public string TransportBookingId { get; set; } = string.Empty;
        public string BookingDate { get; set; } = string.Empty;
        public string BookingTime { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public string Ofrno { get; set; } = string.Empty;
        public string DeliveryPlanId { get; set; } = string.Empty;
        public string ConsoleNumber { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;

        public string TransArriDate { get; set; } = string.Empty;
        public string TransArriTime { get; set; } = string.Empty;
        public string LoadingDate { get; set; } = string.Empty;
        public string LoadingTime { get; set; } = string.Empty;
        public string DepDate { get; set; } = string.Empty;
        public string DepTime { get; set; } = string.Empty;
        public string DelPointArriDate { get; set; } = string.Empty;
        public string DelPointArriTime { get; set; } = string.Empty;
        public string DelUnloadingDate { get; set; } = string.Empty;
        public string DelUnloadingTime { get; set; } = string.Empty;
        public string DelDepDate { get; set; } = string.Empty;
        public string DelDepTime { get; set; } = string.Empty;

        public string CreationDateFormatted { get; set; } = string.Empty;
        public string LastUpdateDateFormatted { get; set; } = string.Empty;

        public TransportBookingJobDetailDto? JobInfo { get; set; }
    }

    public class TransportBookingListDto
    {
        public decimal Tc { get; set; }
        public string TransportBookingId { get; set; } = string.Empty;
        public string JobNo { get; set; } = string.Empty;
        public string ConsoleNumber { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public DateTime BookingDateTime { get; set; }
        public string BookingDateTimeFormatted { get; set; } = string.Empty;
        public string TransArriDtFormatted { get; set; } = string.Empty;
        public string DepDtFormatted { get; set; } = string.Empty;
        public string DelUnloadingDtFormatted { get; set; } = string.Empty;
        public int VehicleCount { get; set; }
        public decimal TotalCost { get; set; }
    }

    public class PagedResult<T>
    {
        public int TotalCount { get; set; }
        public int FilteredCount { get; set; }
        public List<T> Data { get; set; } = new List<T>();
    }
}
