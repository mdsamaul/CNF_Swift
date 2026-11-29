using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Core.ViewModels.CustomerHandlingCharge
{
    public class CustomerHandlingChargeViewModel : BaseViewModel
    {
        public decimal Tc { get; set; }

        public string? Chcid { get; set; }

        [Required(ErrorMessage = "Head Name is required")]
        public string? Chchead { get; set; }

        public string? ChcheadDescription { get; set; }

        public string? ShortName { get; set; }

        [Required(ErrorMessage = "Serial No is required")]
        public string? SerialNo { get; set; }

        public string? IsReceiptable { get; set; }

        public bool IsReceiptableExpense { get; set; }

        public bool IsActive { get; set; } = true;

        public string IsActiveText => IsActive ? "Yes" : "No";

        public string? ExpenseTypeId { get; set; }

        public string? CompanyCode { get; set; }

        public string? EmployeeId { get; set; }
    }
}
