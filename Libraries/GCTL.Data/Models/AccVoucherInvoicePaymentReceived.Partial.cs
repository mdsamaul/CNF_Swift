using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace GCTL.Data.Models
{
    public partial class AccVoucherInvoicePaymentReceived
    {
        [NotMapped]
        public string LUser { get => Luser; set => Luser = value; }

        [NotMapped]
        public DateTime? LDate { get => Ldate; set => Ldate = value; }

        [NotMapped]
        public string LIP { get => Lip; set => Lip = value; }

        [NotMapped]
        public string LMAC { get => Lmac; set => Lmac = value; }
    }

    [Obsolete("Use AccVoucherInvoicePaymentReceived instead")]
    public class Acc_VoucherInvoicePaymentReceived : AccVoucherInvoicePaymentReceived
    {
    }
}
