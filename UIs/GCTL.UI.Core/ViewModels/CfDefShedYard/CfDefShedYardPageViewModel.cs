using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.CfDefShedYard;
using System.Collections.Generic;

namespace GCTL.UI.Core.ViewModels.CfDefShedYard
{
    public class CfDefShedYardPageViewModel : BaseViewModel
    {
        public CfDefShedYardSetupViewModel Setup { get; set; } = new CfDefShedYardSetupViewModel();
        public List<CfDefShedYardSetupViewModel> ShedYardList { get; set; } = new List<CfDefShedYardSetupViewModel>();
    }
}
