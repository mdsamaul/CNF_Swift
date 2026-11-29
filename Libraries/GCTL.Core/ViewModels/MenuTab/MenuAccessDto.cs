using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Core.ViewModels.MenuTab
{
    public class MenuAccessDto
    {
        public string AccessCodeId { get; set; }
        public string AccessCodeName { get; set; }
        public string? UserType { get; set; } = "Employee";
        public List<MenuItemDto> MenuAccessList { get; set; }
    }
}
