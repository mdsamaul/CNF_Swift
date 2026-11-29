using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.OFRPrefix;

namespace GCTL.UI.Core.ViewModels.OFRPrefix
{
    public class OFRPrefixPageViewModel : BaseViewModel
    {
        public OFRPrefixSetupViewModel Setup { get; set; } = new OFRPrefixSetupViewModel();
        public List<OFRPrefixSetupViewModel> OFRPrefixList { get; set; } = new List<OFRPrefixSetupViewModel>();
    }
}
