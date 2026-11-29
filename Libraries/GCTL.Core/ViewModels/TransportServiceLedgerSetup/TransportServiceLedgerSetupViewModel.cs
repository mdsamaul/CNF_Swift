using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Core.ViewModels.TransportServiceLedgerSetup
{
    public class TransportServiceLedgerSetupViewModel : BaseViewModel
    {
        public decimal AutoId { get; set; }

        public string? Tslsid { get; set; }

        [Required(ErrorMessage = "Please select Service Type (CNF)")]
        public string? ExpenseTypeIdCnf { get; set; }

        public string? ServiceTypeCnfName { get; set; }

        [Required(ErrorMessage = "Please select Service Type (Transport)")]
        public string? ExpenseTypeIdTransport { get; set; }

        public string? ServiceTypeTransportName { get; set; }

        public string? CompanyCode { get; set; }

        public string? EmployeeId { get; set; }
    }
}
