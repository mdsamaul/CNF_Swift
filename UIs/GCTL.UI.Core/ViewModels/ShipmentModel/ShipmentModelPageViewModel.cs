using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.ShipmentModel;
using System.Collections.Generic;

namespace GCTL.UI.Core.ViewModels.ShipmentModel
{
    public class ShipmentModelPageViewModel : BaseViewModel
    {
        public ShipmentModelSetupViewModel Setup { get; set; } = new ShipmentModelSetupViewModel();
        public List<ShipmentModelSetupViewModel> ShipmentModelList { get; set; } = new List<ShipmentModelSetupViewModel>();
    }
}
