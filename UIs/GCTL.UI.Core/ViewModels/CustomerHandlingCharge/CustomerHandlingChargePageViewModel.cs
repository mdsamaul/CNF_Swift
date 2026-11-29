using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.CustomerHandlingCharge;

namespace GCTL.UI.Core.ViewModels.CustomerHandlingCharge
{
    public class CustomerHandlingChargePageViewModel : BaseViewModel
    {
        public CustomerHandlingChargeViewModel Setup { get; set; } = new CustomerHandlingChargeViewModel();
        public List<CustomerHandlingChargeViewModel> SetupList { get; set; } = new List<CustomerHandlingChargeViewModel>();
    }
}
