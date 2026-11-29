using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.CustomerPrefix;

namespace GCTL.UI.Core.ViewModels.CustomerPrefix
{
    public class CustomerPrefixPageViewModel : BaseViewModel
    {
        public CustomerPrefixSetupViewModel Setup { get; set; } = new CustomerPrefixSetupViewModel();
        public List<CustomerPrefixSetupViewModel> CustomerPrefixList { get; set; } = new List<CustomerPrefixSetupViewModel>();
    }
}
