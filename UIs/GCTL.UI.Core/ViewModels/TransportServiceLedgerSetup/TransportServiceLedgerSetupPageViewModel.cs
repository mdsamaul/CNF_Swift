using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.TransportServiceLedgerSetup;

namespace GCTL.UI.Core.ViewModels.TransportServiceLedgerSetup
{
    public class TransportServiceLedgerSetupPageViewModel : BaseViewModel
    {
        public TransportServiceLedgerSetupViewModel Setup { get; set; } = new TransportServiceLedgerSetupViewModel();
        public List<TransportServiceLedgerSetupViewModel> SetupList { get; set; } = new List<TransportServiceLedgerSetupViewModel>();
    }
}
