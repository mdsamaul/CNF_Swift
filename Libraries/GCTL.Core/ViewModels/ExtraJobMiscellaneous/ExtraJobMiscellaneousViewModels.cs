using System;
using System.Collections.Generic;

namespace GCTL.Core.ViewModels.ExtraJobMiscellaneous
{
    public class ExtraJobMiscellaneousRowItemVM
    {
        public string JobNo { get; set; } = string.Empty;
        public decimal? EpzcustomHandaling { get; set; }
        public decimal? LoadingUnloadingBill { get; set; }
    }

    public class ExtraJobMiscellaneousSaveVM : BaseViewModel
    {
        public decimal? Tc { get; set; }
        public string? Ejmid { get; set; }
        public string? Ejmdate { get; set; }
        public string? JobNo { get; set; }
        public List<string>? JobNos { get; set; }
        public List<ExtraJobMiscellaneousRowItemVM>? Items { get; set; }
        public string? Epzname { get; set; }
        public decimal? EpzcustomHandaling { get; set; }
        public decimal? LoadingUnloadingBill { get; set; }
        public string? CompanyCode { get; set; }
        public string? EmployeeId { get; set; }
    }

    public class ExtraJobMiscellaneousJobItemVM
    {
        public string JobNo { get; set; } = string.Empty;
        public string? CustomerName { get; set; }
        public string? ExpenseType { get; set; }
        public string? Quantity { get; set; }
        public string? Weight { get; set; }
    }

    public class ExtraJobMiscellaneousListItemVM
    {
        public decimal Tc { get; set; }
        public string Ejmid { get; set; } = string.Empty;
        public DateTime? Ejmdate { get; set; }
        public string? EjmdateDisplay { get; set; }
        public string? Epzname { get; set; }
        public string? JobNo { get; set; }
        public decimal? EpzcustomHandaling { get; set; }
        public decimal? LoadingUnloadingBill { get; set; }
        public string? CustomerName { get; set; }
        public string? ExpenseType { get; set; }
    }

    public class ExtraJobMiscellaneousDetailVM
    {
        public decimal Tc { get; set; }
        public string Ejmid { get; set; } = string.Empty;
        public string? Ejmdate { get; set; }
        public string? JobNo { get; set; }
        public string? CustomerName { get; set; }
        public string? ExpenseType { get; set; }
        public string? Quantity { get; set; }
        public string? Weight { get; set; }
        public string? Epzname { get; set; }
        public decimal? EpzcustomHandaling { get; set; }
        public decimal? LoadingUnloadingBill { get; set; }
        public string? LdateDisplay { get; set; }
        public string? ModifyDateDisplay { get; set; }
    }

    public class ExtraJobDropdownItemVM
    {
        public string Value { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }
}
