using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.JobNoPrefix;

namespace GCTL.UI.Core.ViewModels.JobNoPrefix
{
    public class JobNoPrefixPageViewModel : BaseViewModel
    {
        public JobNoPrefixSetupViewModel Setup { get; set; } = new JobNoPrefixSetupViewModel();
        public List<JobNoPrefixSetupViewModel> JobNoPrefixList { get; set; } = new List<JobNoPrefixSetupViewModel>();
    }
}
