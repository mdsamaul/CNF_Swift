using System;
using System.ComponentModel.DataAnnotations.Schema;

namespace GCTL.Data.Models
{
    public partial class AccGeneralLedger
    {
        [NotMapped]
        public string SubSusidiaryLedgerCodeNo
        {
            get => GeneralLedgerCodeNo ?? SubsidiaryLedgerCodeNo;
            set { if (string.IsNullOrEmpty(GeneralLedgerCodeNo)) GeneralLedgerCodeNo = value; }
        }

        [NotMapped]
        public string SubSubsidiaryLedgerCodeNo
        {
            get => GeneralLedgerCodeNo ?? SubsidiaryLedgerCodeNo;
            set { if (string.IsNullOrEmpty(GeneralLedgerCodeNo)) GeneralLedgerCodeNo = value; }
        }

        [NotMapped]
        public string SubSubsidiaryLedgerName
        {
            get => GeneralLedgerName;
            set => GeneralLedgerName = value;
        }
    }

    [Obsolete("AccSubSubsidiaryLedger does not exist in DB; use AccGeneralLedger instead.")]
    public class AccSubSubsidiaryLedger : AccGeneralLedger
    {
    }
}
