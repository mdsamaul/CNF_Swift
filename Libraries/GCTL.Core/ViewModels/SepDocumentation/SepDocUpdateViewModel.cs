using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace GCTL.Core.ViewModels.SepDocumentation
{
    /// <summary>
    /// Top-level page model for the Documentation/Job Entry + Document Upload Info screen.
    /// </summary>
    public class SepDocumentationSetupViewModel
    {
        public string? PageTitle { get; set; }
        public string? Breadcrumb { get; set; }
        public string? PageUrl { get; set; }
    }

    /// <summary>
    /// Full entry/edit model - posted from the "Documentation/Job Entry" tab.
    /// Mirrors columns of dbo.Sep_Documentation.
    /// </summary>
    public class SepDocumentationEntryViewModel :BaseViewModel
    {
        public decimal? Tc { get; set; }               // 0 = new
        public string? JobNo { get; set; }
        public string? PrifixId { get; set; }
        public string? IsCustomJobNo { get; set; }
        public string? ShipmentModeId { get; set; }     // ExpenseTypeID (drives Sea/Air group)
        public string? TransportModeTypeId { get; set; } // "SEA" / "AIR" - resolved server-side too
        public DateTime? Date { get; set; }             // Job Date
        public string? CustomerId { get; set; }
        public string? CustomerAddress { get; set; }
        public string? DeliveryLocationCode { get; set; } // Customer Delivery Address
        public string? PortId { get; set; }
        public string? PortNameId { get; set; }
        public DateTime? DocReceivedDate { get; set; }

        public string? ExpNo { get; set; }
        public DateTime? ExpDate { get; set; }
        public string? LCNo { get; set; }
        public DateTime? LCDate { get; set; }
        public decimal? LCValue { get; set; }
        public string? CurrencyId { get; set; }
        public decimal? BDTRate { get; set; }
        public string? IPNo { get; set; }
        public DateTime? IPDate { get; set; }
        public string? ImporterID { get; set; }
        public string? ExporterID { get; set; }
        public string? InvoiceNo { get; set; }
        public DateTime? InvoiceDate { get; set; }
        public decimal? InvoiceValue { get; set; }
        public string? InvoiceCurrencyID { get; set; }
        public decimal? AssessableRate { get; set; }
        public decimal? AssessableValue { get; set; }
        public string? BLNo { get; set; }
        public DateTime? BLDate { get; set; }
        public string? ContainerNo { get; set; }
        public string? ContainerSize { get; set; }
        public string? MaterialDescription { get; set; }
        public decimal? Quntity1 { get; set; }
        public string? Unit1 { get; set; }
        public decimal? Quntity2 { get; set; }
        public string? Unit2 { get; set; }
        public string? FWDR_ShippingAgent { get; set; }
        public string? NameOfFreightForwarder { get; set; }
        public string? PhoneNo { get; set; }
        public string? VesselRottNo { get; set; }
        public string? VesselName { get; set; }
        public string? PlaceOfLoadingID { get; set; }
        public string? ShedYardID { get; set; }
        public string? HAWB { get; set; }
        public string? MAWB { get; set; }
        public string? AssessmentNo { get; set; }
        public string? RNo { get; set; }
        public string? ClientStationwiseSLNo { get; set; }
        public string? FreightCharge { get; set; }
        public string? LCANo { get; set; }
        public string? Term { get; set; }
        public string? Remarks { get; set; }

        // ---------- Shared Sea + Air delivery-tracking fields ----------
        public DateTime? ETDDate { get; set; }
        public DateTime? ETACTGPORT { get; set; }
        public DateTime? DocsBankSignDate { get; set; }
        public string? BENo { get; set; }
        public DateTime? BEDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }   // -> ATA

        // ---------- Sea-only fields ----------
        public DateTime? FinalIgmRecDate { get; set; }
        public DateTime? ShipArrivedDate { get; set; }      // -> SHIPARRIVEDDATE
        public DateTime? UnstuffDischargeDate { get; set; } // -> Un_StuffingLocationDate
        public DateTime? EstimatedDeliveryDate { get; set; } // -> ETA

        // ---------- Air-only fields ----------
        public DateTime? FlightArrivalDate { get; set; }    // -> ATB (reused)
        public DateTime? ArrivalNoticeDate { get; set; }

        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public DateTime? DocumentHandoverDate { get; set; }
        public DateTime? CargoHandoverDate { get; set; }
        public string? UndertakingNo { get; set; }
        public string? PONo { get; set; }
        public string? ShipmentStatus { get; set; }
        public string? SupplierId { get; set; }
        public string? VehicleId { get; set; }
        public string? Vehicle { get; set; }
        public string? Vendor { get; set; }
        public string? DocumentationId { get; set; }
        public string? ConsoleNo { get; set; }
        public string? DocumentTypeId { get; set; }
        public string? CustomerID_Importer { get; set; }
        public string? DepotID { get; set; }
        public string? BookingConfirmationReference { get; set; }
        public string? PackingUnitType { get; set; }
        public decimal? TransportCost { get; set; }
        public bool? IsEdit { get; set; }
        public decimal? MinimumAgencyCom { get; set; }
        public decimal? CommOnInvoiceValue { get; set; }
        public decimal? PackingQuantity { get; set; }

        // ---------- Service Type Dynamic & Operational Fields ----------
        public string? IsTransportExpenses { get; set; }
        public string? ExpenseTypeIdTransport { get; set; }
        public string? ShipmentModelId { get; set; }
        public string? ShipmentModel { get => ShipmentModelId; set => ShipmentModelId = value; }
        public string? ContainerLoadingTypeId { get; set; }
        public string? ShipmentType { get => ContainerLoadingTypeId; set => ContainerLoadingTypeId = value; }
        public DateTime? Etb { get; set; }
        public DateTime? Atb { get; set; }
        public DateTime? DateOfClearence { get; set; }
        public DateTime? UnStuffingLocationDate { get; set; }
        public decimal? LcRate { get; set; }
        public decimal? LcBdtValue { get; set; }

        // ---------- UI / Modal Field Aliases & Helpers ----------
        public string? JobStatus { get => ShipmentStatus; set => ShipmentStatus = value; }
        public string? BranchCode { get; set; }
        public string? Branch { get => BranchCode; set => BranchCode = value; }
        public string? PortType { get; set; }
        public string? RotNo { get => VesselRottNo; set => VesselRottNo = value; }
        public DateTime? RotDate { get; set; }
        public string? BbNo { get => BENo; set => BENo = value; }
        public DateTime? BbDate { get => BEDate; set => BEDate = value; }
        public string? ExchangeRate { get => AssessableRate?.ToString(); set { if (decimal.TryParse(value, out var r)) AssessableRate = r; } }
        public string? ValueInBdt { get => AssessableValue?.ToString(); set { if (decimal.TryParse(value, out var v)) AssessableValue = v; } }
        public string? GrossWeight { get => Quntity2?.ToString(); set { if (decimal.TryParse(value, out var w)) Quntity2 = w; } }
        public string? GrossWeightUnit { get => Unit2; set => Unit2 = value; }
        public string? Quantity { get => Quntity1?.ToString(); set { if (decimal.TryParse(value, out var q)) Quntity1 = q; } }
        public string? QuantityUnit { get => Unit1; set => Unit1 = value; }
        public string? IsReceiptableExpense { get; set; }
        public DateTime? Eta { get => ETACTGPORT ?? EstimatedDeliveryDate; set { ETACTGPORT = value; EstimatedDeliveryDate = value; } }
        public DateTime? DueDate { get => EstimatedDeliveryDate; set => EstimatedDeliveryDate = value; }
        public DateTime? Etd { get => ETDDate; set => ETDDate = value; }
        public DateTime? DocBank { get => DocsBankSignDate; set => DocsBankSignDate = value; }
        public string? RrNo { get => RNo; set => RNo = value; }
        public string? Shed { get => ShedYardID; set => ShedYardID = value; }
        public string? HawbMawb { get => !string.IsNullOrEmpty(HAWB) ? HAWB : MAWB; set { HAWB = value; MAWB = value; } }
        public string? AssessNo { get => AssessmentNo; set => AssessmentNo = value; }
        public string? RiNo { get => ClientStationwiseSLNo; set => ClientStationwiseSLNo = value; }
        public string? Fwdr { get => FWDR_ShippingAgent; set => FWDR_ShippingAgent = value; }
        public string? LoadPlace { get => PlaceOfLoadingID; set => PlaceOfLoadingID = value; }

        // ---------- Freight Forwarding (FF) Fields ----------
        public string? FfshipperCode { get; set; }
        public string? FfconsigneeCodeImporter { get; set; }
        public string? FfconsigneeCodeExporter { get; set; }
        public string? FfnotifyPartyCode { get; set; }
        public string? FffrieightTermsCode { get; set; }
        public string? Ffpolcode { get; set; }
        public string? Ffpodcode { get; set; }
        public string? FfpodeliverCode { get; set; }
        public string? FfgrossWeight { get; set; }
        public string? FfgrossWeightUnit { get; set; }
        public string? Ffcbm { get; set; }
        public string? Ffmawb { get; set; }
        public string? Ffhawb { get; set; }
        public DateTime? Ffhawbdate { get; set; }
        public DateTime? FfdepartureDate { get; set; }
        public DateTime? FfarrivalDate { get; set; }
        public string? Ffcommodity { get; set; }
        public string? FfcarrierName { get; set; }
        public string? Ffetd { get; set; }

        // FF Field Aliases for UI / Form binding (JsonIgnore on case-insensitive duplicates to prevent System.Text.Json collision)
        public string? FfShipper { get => FfshipperCode; set => FfshipperCode = value; }
        public string? FfConsignee { get => FfconsigneeCodeImporter; set => FfconsigneeCodeImporter = value; }
        public string? FfNotifyParty { get => FfnotifyPartyCode; set => FfnotifyPartyCode = value; }
        public string? FfFreightTerms { get => FffrieightTermsCode; set => FffrieightTermsCode = value; }
        public string? FfPol { get => Ffpolcode; set => Ffpolcode = value; }
        public string? FfPod { get => Ffpodcode; set => Ffpodcode = value; }
        public string? FfPodeliver { get => FfpodeliverCode; set => FfpodeliverCode = value; }
        [JsonIgnore] public string? FfGrossWeight { get => FfgrossWeight; set => FfgrossWeight = value; }
        [JsonIgnore] public string? FfGrossWeightUnit { get => FfgrossWeightUnit; set => FfgrossWeightUnit = value; }
        [JsonIgnore] public string? FfCbm { get => Ffcbm; set => Ffcbm = value; }
        [JsonIgnore] public string? FfMawb { get => Ffmawb; set => Ffmawb = value; }
        [JsonIgnore] public string? FfHawb { get => Ffhawb; set => Ffhawb = value; }
        [JsonIgnore] public DateTime? FfHawbDate { get => Ffhawbdate; set => Ffhawbdate = value; }
        [JsonIgnore] public DateTime? FfDepartureDate { get => FfdepartureDate; set => FfdepartureDate = value; }
        [JsonIgnore] public DateTime? FfArrivalDate { get => FfarrivalDate; set => FfarrivalDate = value; }
        [JsonIgnore] public string? FfCommodity { get => Ffcommodity; set => Ffcommodity = value; }
        [JsonIgnore] public string? FfCarrierName { get => FfcarrierName; set => FfcarrierName = value; }
        [JsonIgnore] public string? FfEtd { get => Ffetd; set => Ffetd = value; }
    }

    public class SepDocJobListDto
    {
        public decimal Tc { get; set; }
        public string? JobNo { get; set; }
        public DateTime? JobDate { get; set; }
        public string? JobDateFormatted { get; set; }
        public string CustomerId { get; set; } = "";
        public string ShipmentModeId { get; set; } = "";
        public string? CustomerName { get; set; }
        public string? CustomerAddress { get; set; }
        public string? ShipmentMode { get; set; }
        public DateTime? DocReceivedDate { get; set; }
        public string? DocReceivedDateFormatted { get; set; }
        public decimal? LCValue { get; set; }
        public string? JobStatus { get; set; }
        public string? PortName { get; set; }
        public int DocCount { get; set; }
        public DateTime? Eta { get; set; }
        public string? EtaFormatted { get; set; }
        public decimal? InvoiceValue { get; set; }
        public decimal? BdtRate { get; set; }
        public decimal? TotalBdtValue { get; set; }
        public string? TotalBdtValueFormatted { get; set; }
        public string? CurrencyName { get; set; }
        public string? PortType { get; set; }
        public decimal? Weight { get; set; }
        public string? WeightUnit { get; set; }

        // Detail fields for expandable row
        public string? LcNo { get; set; }
        public string? InvoiceNo { get; set; }
        public string? BillNo { get; set; }
        public string? ContainerNo { get; set; }
        public string? ContainerSize { get; set; }
        public string? MaterialDescription { get; set; }
        public decimal? Quantity1 { get; set; }
        public string? Unit1 { get; set; }
        public decimal? Quantity2 { get; set; }
        public string? Unit2 { get; set; }
        public string? VesselName { get; set; }
        public string? DeliveryLocationCode { get; set; }
        public string? BranchCode { get; set; }
        public DateTime? EstimatedDeliveryDate { get; set; }
        public DateTime? ActualDeliveryDate { get; set; }
        public string? IsReceiptableExpense { get; set; }
        public string? Remarks { get; set; }
    }

    public class SepDocPagedResult<T>
    {
        public List<T> Data { get; set; } = new List<T>();
        public int TotalRecords { get; set; }
        public int FilteredRecords { get; set; }
    }

    public class SepDocDeleteRequest
    {
        public List<decimal> Ids { get; set; } = new List<decimal>();
    }
}