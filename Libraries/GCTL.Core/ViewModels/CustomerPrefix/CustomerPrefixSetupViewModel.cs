using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Core.ViewModels.CustomerPrefix
{
    public class CustomerPrefixSetupViewModel : BaseViewModel
    {
        public int? Tc { get; set; }
        [Required]
        public string CustomerPrifixId { get; set; }
        [Required]
        public string PrifixName { get; set; }

        public string? ShortName { get; set; }
    }
}
