using System.ComponentModel.DataAnnotations;

namespace GCTL.Core.ViewModels.CfDefShedYard
{
    public class CfDefShedYardSetupViewModel : BaseViewModel
    {
        public int? AutoId { get; set; }

        public string? ShedYardId { get; set; }

        [Required(ErrorMessage = "Shed/Yard Name is required")]
        [Display(Name = "Shed/Yard Name")]
        public string? ShedYardName { get; set; }

        [Display(Name = "Short Name")]
        public string? ShortName { get; set; }
    }
}
