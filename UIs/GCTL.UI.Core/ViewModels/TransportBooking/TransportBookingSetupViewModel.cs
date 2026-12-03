using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.TransportBooking;

namespace GCTL.UI.Core.ViewModels.TransportBooking
{
    public class TransportBookingSetupViewModel : BaseViewModel
    {
        public TransportBookingDashboardDto Dashboard { get; set; } = new TransportBookingDashboardDto();
        public string NextBookingNo { get; set; } = "00001";
    }
}
