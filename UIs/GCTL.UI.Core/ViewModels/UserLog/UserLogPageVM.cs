using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.UserLogs;

namespace GCTL.UI.Core.ViewModels.UserLog
{
    public class UserLogPageVM : BaseViewModel
    {
        public UserLogVM Setup { get; set; } = new UserLogVM();
    }
}

