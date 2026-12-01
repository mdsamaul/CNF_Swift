using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.BillPrefix;
using System.Collections.Generic;

namespace GCTL.UI.Core.ViewModels.BillPrefix
{
    public class BillPrefixPageViewModel : BaseViewModel
    {
        public BillPrefixSetupViewModel Setup { get; set; } = new BillPrefixSetupViewModel();
        public List<BillPrefixSetupViewModel> BillPrefixList { get; set; } = new List<BillPrefixSetupViewModel>();
    }
}
