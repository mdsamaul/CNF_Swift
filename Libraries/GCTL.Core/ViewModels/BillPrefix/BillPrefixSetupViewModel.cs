using System.ComponentModel.DataAnnotations;

namespace GCTL.Core.ViewModels.BillPrefix
{
    public class BillPrefixSetupViewModel : BaseViewModel
    {
        public int? Tc { get; set; }

        public string? PrifixId { get; set; }

        [Required(ErrorMessage = "Prefix Name is required")]
        [Display(Name = "Prefix Name")]
        public string? PrifixName { get; set; }

        public string? ShortName { get; set; }
    }
}
