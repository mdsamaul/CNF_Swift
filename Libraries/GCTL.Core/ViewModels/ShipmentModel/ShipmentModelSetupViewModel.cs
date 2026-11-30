using System;
using System.ComponentModel.DataAnnotations;

namespace GCTL.Core.ViewModels.ShipmentModel
{
    public class ShipmentModelSetupViewModel : BaseViewModel
    {
        public decimal? AutoId { get; set; }

        public string? ShipmentModelId { get; set; }

        [Required(ErrorMessage = "Shipment Model is required")]
        [Display(Name = "Shipment Model")]
        public string? ShipmentModelName { get; set; }

        public string? CompanyCode { get; set; }
        public string? EmployeeId { get; set; }
    }
}
