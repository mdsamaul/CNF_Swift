using System.Data;
using Dapper;
using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Accounts;
using GCTL.Core.ViewModels.OFRSection.OFRDisburseAccount;
using GCTL.Data.Models;
using GCTL.Service.Pagination;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Core_ServiceType = GCTL.Data.Models.CoreServiceType;
using Sep_Documentation = GCTL.Data.Models.SepDocumentation;

namespace GCTL.Service.OFServices.OFRDisburseAccount
{
    public class OFRDisburseAccountService : IOFRDisburseAccountService
    {
        private readonly IRepository<CfOperationalFundRequisitionEntry> _ofrRepo;
        private readonly IRepository<CfOperationalFundRequisitionDetail> _ofrDetailRepo;
        private readonly IRepository<Sep_Documentation> _docRepo;
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly IRepository<CfDefExpenseType> _shipmentModeRepo;
        private readonly IRepository<CfDefExpenseHead> _expenseHeadRepo;
        private readonly IRepository<Core_ServiceType> _serviceTypeRepo;
        private readonly IRepository<CoreBranch> _branchRepo;
        private readonly IRepository<AccGeneralLedger> _generalLedgerRepo;
        private readonly IRepository<CoreBankAccountInformation> _bankAccountRepo;
        private readonly IRepository<HrmEmployee> _employeeRepo;
        private readonly IRepository<AccVoucherEntry> _voucherRepo;
        private readonly IRepository<RmgProdDefUnitType> _unitRepo;
        private readonly IDbConnection? _dbConnection;

        public OFRDisburseAccountService(
            IRepository<CfOperationalFundRequisitionEntry> ofrRepo,
            IRepository<CfOperationalFundRequisitionDetail> ofrDetailRepo,
            IRepository<Sep_Documentation> docRepo,
            IRepository<SalesCustomer> customerRepo,
            IRepository<CfDefExpenseType> shipmentModeRepo,
            IRepository<CfDefExpenseHead> expenseHeadRepo,
            IRepository<Core_ServiceType> serviceTypeRepo,
            IRepository<CoreBranch> branchRepo,
            IRepository<AccGeneralLedger> generalLedgerRepo,
            IRepository<CoreBankAccountInformation> bankAccountRepo,
            IRepository<HrmEmployee> employeeRepo,
            IRepository<AccVoucherEntry> voucherRepo,
            IRepository<RmgProdDefUnitType> unitRepo,
            IDbConnection? dbConnection = null)
        {
            _ofrRepo = ofrRepo;
            _ofrDetailRepo = ofrDetailRepo;
            _docRepo = docRepo;
            _customerRepo = customerRepo;
            _shipmentModeRepo = shipmentModeRepo;
            _expenseHeadRepo = expenseHeadRepo;
            _serviceTypeRepo = serviceTypeRepo;
            _branchRepo = branchRepo;
            _generalLedgerRepo = generalLedgerRepo;
            _bankAccountRepo = bankAccountRepo;
            _employeeRepo = employeeRepo;
            _voucherRepo = voucherRepo;
            _unitRepo = unitRepo;
            _dbConnection = dbConnection;
        }

        public async Task<PaginationResponse<OFRDisburseAccountTopGridVM>> GetPendingListAsync(
            PaginationRequest request,
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "")
        {
            var query = from main in _ofrRepo.All().AsNoTracking()
                        join doc in _docRepo.All().AsNoTracking() on main.JobNo equals doc.JobNo
                        join cust in _customerRepo.All().AsNoTracking() on doc.CustomerId equals cust.CustomerId into cusG
                        from cust in cusG.DefaultIfEmpty()
                        join exp in _shipmentModeRepo.All().AsNoTracking() on main.ExpenseTypeId equals exp.ExpenseTypeId into shipG
                        from exp in shipG.DefaultIfEmpty()
                        where main.OfrfinalApprovalStatus == "Approved"
                              && string.IsNullOrEmpty(main.OfrdisbursApprovalStatus)
                        select new OFRDisburseAccountTopGridVM
                        {
                            TC = main.Tc,
                            OFRNo = main.Ofrno,
                            OFRDate = main.Ofrdate,
                            JobNo = main.JobNo,
                            JobDate = doc.Date,
                            DocReceivedDate = doc.DocReceivedDate,
                            CustomerID = doc.CustomerId,
                            CustomerName = cust != null ? cust.CustomerName : "",
                            CustomerAddress = cust != null ? cust.CustomerAddress : "",
                            Invoice = doc.InvoiceNo,
                            BENo = doc.Beno,
                            ShipmentModeID = doc.ExpenseTypeId,
                            ShipmentMode = exp != null ? exp.ExpenseType : "",
                            BranchID = doc.BranchCode ?? doc.CompanyCode,
                            PortID = doc.PortNameId,
                            JobStatus = doc.ShipmentStatus
                        };

            var custIds = OFRApprovalQueryHelper.SplitCsv(customerId);
            if (custIds.Length > 0) query = query.Where(x => x.CustomerID != null && custIds.Contains(x.CustomerID));

            var modeIds = OFRApprovalQueryHelper.SplitCsv(shipmentModeId);
            if (modeIds.Length > 0) query = query.Where(x => x.ShipmentModeID != null && modeIds.Contains(x.ShipmentModeID));

            var branchIds = OFRApprovalQueryHelper.SplitCsv(branch);
            if (branchIds.Length > 0) query = query.Where(x => x.BranchID != null && branchIds.Contains(x.BranchID));

            var portIds = OFRApprovalQueryHelper.SplitCsv(port);
            if (portIds.Length > 0) query = query.Where(x => x.PortID != null && portIds.Contains(x.PortID));

            var statuses = OFRApprovalQueryHelper.SplitCsv(jobStatus);
            if (statuses.Length > 0) query = query.Where(x => x.JobStatus != null && statuses.Contains(x.JobStatus));

            var (from, toEnd) = OFRApprovalQueryHelper.ParseDateRange(dateFrom, dateTo);
            if (from.HasValue) query = query.Where(x => x.JobDate >= from.Value);
            if (toEnd.HasValue) query = query.Where(x => x.JobDate < toEnd.Value);

            if (string.IsNullOrEmpty(request.SortColumn)) request.SortColumn = nameof(OFRDisburseAccountTopGridVM.JobDate);
            if (string.IsNullOrEmpty(request.SortOrder)) request.SortOrder = "desc";

            return await PaginationService<OFRDisburseAccountTopGridVM>.GetPaginatedData(query, request);
        }

        public async Task<OFRDisburseAccountMasterVM?> GetDetailByOfrNoAsync(string ofrNo)
        {
            if (string.IsNullOrWhiteSpace(ofrNo)) return null;

            var master = await (from ofr in _ofrRepo.All().AsNoTracking()
                                join doc in _docRepo.All().AsNoTracking() on ofr.JobNo equals doc.JobNo into docG
                                from doc in docG.DefaultIfEmpty()
                                join cust in _customerRepo.All().AsNoTracking() on (doc != null ? doc.CustomerId : ofr.CustomerId) equals cust.CustomerId into custG
                                from cust in custG.DefaultIfEmpty()
                                join expType in _shipmentModeRepo.All().AsNoTracking() on ofr.ExpenseTypeId equals expType.ExpenseTypeId into expG
                                from expType in expG.DefaultIfEmpty()
                                join br in _branchRepo.All().AsNoTracking() on (doc != null ? doc.BranchCode : "") equals br.BranchCode into brG
                                from br in brG.DefaultIfEmpty()
                                where ofr.Ofrno == ofrNo
                                select new OFRDisburseAccountMasterVM
                                {
                                    OFRNo = ofr.Ofrno,
                                    OFRDate = ofr.Ofrdate,
                                    JobNo = ofr.JobNo,
                                    BranchName = br != null ? br.BranchName : (doc != null ? doc.BranchCode : ""),
                                    ServiceType = expType != null ? expType.ExpenseType : "",
                                    ShipmentModeID = ofr.ExpenseTypeId,
                                    CustomerID = cust != null ? cust.CustomerId : (doc != null ? doc.CustomerId : ofr.CustomerId),
                                    CustomerName = cust != null ? cust.CustomerName : "",
                                    MaterialDescription = doc != null ? doc.MaterialDescription : "",
                                    Quantity = doc != null ? doc.Quntity1 : null,
                                    QuantityUnit = doc != null ? doc.Unit1 : "",
                                    Weight = doc != null ? doc.Quntity2 : null,
                                    WeightUnit = doc != null ? doc.Unit2 : "",
                                    InvoiceNo = doc != null ? doc.InvoiceNo : "",
                                    ApprovalStatus = ofr.OfrdisbursApprovalStatus,
                                    DisburseDate = ofr.OfrdisbursDateTime ?? DateTime.Today,
                                    Remarks = ofr.OfrdisbursRemarks,
                                    IsVoucherCheckReviewed = ofr.IsVoucherCheckReviewd == "Y" || ofr.IsVoucherCheckReviewd == "1",
                                    DefaultPaidTo = ofr.EmployeeId
                                }).FirstOrDefaultAsync();

            if (master == null) return null;

            (master.QuantityUnit, master.WeightUnit) = await OFRApprovalQueryHelper.ResolveUnitNamesAsync(_unitRepo, master.QuantityUnit, master.WeightUnit);

            // Match OFR requester EmployeeId to Advance to Employee GL account if applicable
            if (!string.IsNullOrWhiteSpace(master.DefaultPaidTo))
            {
                var emp = await _employeeRepo.All().AsNoTracking()
                    .FirstOrDefaultAsync(e => e.EmployeeId == master.DefaultPaidTo);
                var empName = emp != null ? $"{emp.FirstName} {emp.LastName}".Trim() : string.Empty;

                var glMatch = await _generalLedgerRepo.All().AsNoTracking()
                    .Where(g => (g.SubsidiaryLedgerCodeNo == "10200300004" || g.SubsidiaryLedgerCodeNo == "10200300005")
                                && (g.IsActive == "1" || g.IsActive.ToLower() == "y")
                                && (g.GeneralLedgerName.Contains(master.DefaultPaidTo)
                                    || (!string.IsNullOrEmpty(empName) && g.GeneralLedgerName.Contains(empName))))
                    .Select(g => g.GeneralLedgerCodeNo)
                    .FirstOrDefaultAsync();

                if (!string.IsNullOrEmpty(glMatch))
                {
                    master.DefaultPaidTo = glMatch;
                }
            }

            var details = await (from d in _ofrDetailRepo.All().AsNoTracking()
                                 join h in _expenseHeadRepo.All().AsNoTracking() on d.ExpenseHeadId equals h.ExpenseHeadId into hG
                                 from h in hG.DefaultIfEmpty()
                                 join s in _serviceTypeRepo.All().AsNoTracking() on d.ServiceTypeId equals s.ServiceTypeId into sG
                                 from s in sG.DefaultIfEmpty()
                                 where d.Ofrno == ofrNo
                                 orderby d.Tc
                                 select new OFRDisburseAccountDetailVM
                                 {
                                     Tc = d.Tc,
                                     OFRDetailsID = d.OfrDetailsId,
                                     SerialNo = h != null ? h.SerialNo : "",
                                     ExpenseHeadName = h != null ? h.ExpenseHead : "",
                                     IsReceiptable = h != null ? h.IsReceiptable : "",
                                     ServiceTypeName = s != null ? s.ServiceTypeName : "",
                                     Remarks = d.ExpenseHeadRemarks,
                                     ApprovedAmount = (d.ActualAmount.HasValue && d.ActualAmount.Value > 0)
                                         ? d.ActualAmount.Value
                                         : (d.ForwardAmount ?? (d.EstimatedAmount ?? 0m)),
                                     PaymentMode = string.IsNullOrWhiteSpace(d.DetailsCashBank) ? "Cash" : d.DetailsCashBank,
                                     BankAccount = d.DetailsBankAccount,
                                     PaidAs = string.IsNullOrWhiteSpace(d.PaidAs) ? "01" : d.PaidAs,
                                     PaidTo = string.IsNullOrWhiteSpace(d.PaidTo) ? master.DefaultPaidTo : d.PaidTo
                                 }).ToListAsync();

            foreach (var item in details)
            {
                item.IsReceiptable = OFRApprovalQueryHelper.FormatYesNo(item.IsReceiptable);
            }

            master.Details = details;
            return master;
        }

        public async Task<IEnumerable<SelectListItem>> GetBankAccountOptionsAsync(string paymentMode)
        {
            if (!string.Equals(paymentMode, "Bank", StringComparison.OrdinalIgnoreCase))
            {
                return Enumerable.Empty<SelectListItem>();
            }

            var query = from a in _generalLedgerRepo.All().AsNoTracking()
                        join b in _bankAccountRepo.All().AsNoTracking() on a.GeneralLedgerName equals b.AccountNo
                        where a.SubsidiaryLedgerCodeNo == "10200400003"
                              && (a.IsActive == "1" || a.IsActive.ToLower() == "y")
                        orderby a.GeneralLedgerName
                        select new SelectListItem
                        {
                            Value = a.GeneralLedgerName,
                            Text = $"{a.GeneralLedgerName} - {b.AccountName}"
                        };

            return await query.ToListAsync();
        }

        public async Task<IEnumerable<SelectListItem>> GetPaidToOptionsAsync(string paidAs)
        {
            if (paidAs == "01")
            {
                // Advance to Employees: General Ledger Advance Employee accounts + HRM Employees
                var glEmps = await _generalLedgerRepo.All().AsNoTracking()
                    .Where(e => (e.SubsidiaryLedgerCodeNo == "10200300004" || e.SubsidiaryLedgerCodeNo == "10200300005")
                                && (e.IsActive == "1" || e.IsActive.ToLower() == "y"))
                    .OrderBy(e => e.GeneralLedgerName)
                    .Select(e => new SelectListItem
                    {
                        Value = e.GeneralLedgerCodeNo,
                        Text = $"{e.GeneralLedgerName} ({e.GeneralLedgerCodeNo})"
                    }).ToListAsync();

                if (glEmps.Any()) return glEmps;

                return await _employeeRepo.All().AsNoTracking()
                    .OrderBy(e => e.FirstName)
                    .Select(e => new SelectListItem
                    {
                        Value = e.EmployeeId,
                        Text = $"{e.FirstName} {e.LastName} ({e.EmployeeId})".Trim()
                    }).ToListAsync();
            }

            if (paidAs == "02")
            {
                // Payable / Vendor GL
                return await _generalLedgerRepo.All().AsNoTracking()
                    .Where(e => e.SubsidiaryLedgerCodeNo == "10200300006"
                                && (e.IsActive == "1" || e.IsActive.ToLower() == "y"))
                    .OrderBy(e => e.GeneralLedgerName)
                    .Select(e => new SelectListItem
                    {
                        Value = e.GeneralLedgerCodeNo,
                        Text = $"{e.GeneralLedgerName} ({e.GeneralLedgerCodeNo})"
                    }).ToListAsync();
            }

            if (paidAs == "03")
            {
                return await _employeeRepo.All().AsNoTracking()
                    .OrderBy(e => e.FirstName)
                    .Select(e => new SelectListItem
                    {
                        Value = e.EmployeeId,
                        Text = $"{e.FirstName} {e.LastName} ({e.EmployeeId})".Trim()
                    }).ToListAsync();
            }

            return Enumerable.Empty<SelectListItem>();
        }

        public async Task<CommonReturnViewModel> SaveDisburseAccountAsync(OFRDisburseAccountSaveVM model, UserInfoViewModel? userInfo)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.OFRNo))
                return new CommonReturnViewModel { Success = false, Message = "Requisition No is required." };

            if (model.ApprovalStatus != "Approved" && model.ApprovalStatus != "Cancelled")
                return new CommonReturnViewModel { Success = false, Message = "Please select Approval Status (Approved or Cancelled)." };

            await _ofrRepo.BeginTransactionAsync();
            try
            {
                var entry = await _ofrRepo.All().FirstOrDefaultAsync(x => x.Ofrno == model.OFRNo);
                if (entry == null)
                {
                    await _ofrRepo.RollbackTransactionAsync();
                    return new CommonReturnViewModel { Success = false, Message = "Requisition record not found." };
                }

                string username = userInfo?.Username ?? "System";
                string empId = !string.IsNullOrEmpty(userInfo?.EmployeeId) ? userInfo.EmployeeId : username;
                var disburseDate = model.DisburseDate ?? DateTime.Now;

                string headerCashBank = model.Details?.Select(x => x.PaymentMode).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && x != "None") ?? "Cash";
                string headerBankAccount = headerCashBank == "Cash"
                    ? "Cash"
                    : (model.Details?.Select(x => x.BankAccount).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && x != "Cash") ?? "Cash");

                entry.CashBank = headerCashBank;
                entry.BankAccount = headerBankAccount;
                entry.OfrdisbursApprovalStatus = model.ApprovalStatus;
                entry.OfrdisbursBy = username;
                entry.OfrdisbursDateTime = disburseDate;
                entry.OfrdisbursRemarks = model.Remarks ?? string.Empty;
                entry.DisburseEmployeeId = empId;
                entry.IsVoucherCheckReviewd = model.IsVoucherCheckReviewed ? "Y" : "N";

                if (model.ApprovalStatus == "Approved")
                {
                    entry.ApprovedUser = username;
                    entry.ApprovedDate ??= disburseDate;
                    entry.ApprovedModifyDate = DateTime.Now;
                }

                await _ofrRepo.UpdateAsync(entry);

                if (model.Details != null && model.Details.Any())
                {
                    var ids = model.Details.Select(d => d.OFRDetailsID).ToHashSet();
                    var dbDetails = await _ofrDetailRepo.All().Where(d => d.Ofrno == model.OFRNo && ids.Contains(d.OfrDetailsId)).ToListAsync();
                    var map = dbDetails.ToDictionary(d => d.OfrDetailsId);

                    foreach (var item in model.Details)
                    {
                        if (!map.TryGetValue(item.OFRDetailsID, out var det)) continue;

                        string mode = string.IsNullOrWhiteSpace(item.PaymentMode) ? "Cash" : item.PaymentMode;
                        string? bankAcc = item.BankAccount;

                        if (mode == "Bank" && model.ApprovalStatus == "Approved" && (string.IsNullOrWhiteSpace(bankAcc) || bankAcc == "Cash"))
                        {
                            await _ofrRepo.RollbackTransactionAsync();
                            return new CommonReturnViewModel { Success = false, Message = "Please select Bank Account for all Bank payment rows." };
                        }

                        if (mode == "Cash")
                        {
                            bankAcc = "Cash";
                        }

                        det.DetailsCashBank = mode;
                        det.DetailsBankAccount = bankAcc ?? string.Empty;
                        det.PaidAs = item.PaidAs ?? string.Empty;
                        det.PaidTo = item.PaidTo ?? string.Empty;

                        if (item.PaidAs == "01") det.AdvanceEmployeeId = item.PaidTo;
                        else if (item.PaidAs == "02") det.DueVendorId = item.PaidTo;
                    }

                    await _ofrDetailRepo.UpdateRangeAsync(dbDetails);
                }

                await _ofrRepo.CommitTransactionAsync();

                // Stage 3 Voucher Generation: Triggered only when Approved
                if (model.ApprovalStatus == "Approved" && _dbConnection != null && !string.IsNullOrEmpty(entry.JobNo))
                {
                    try
                    {
                        var parameters = new DynamicParameters();
                        parameters.Add("@JobNo", entry.JobNo, DbType.String);
                        parameters.Add("@LUser", username, DbType.String);

                        if (_dbConnection.State != ConnectionState.Open)
                        {
                            _dbConnection.Open();
                        }

                        await _dbConnection.ExecuteAsync(
                            "dbo.VoucherEntryForOperationalFundRequisitionApprovalF",
                            parameters,
                            commandType: CommandType.StoredProcedure,
                            commandTimeout: 120
                        );

                        GCTL.Service.Finance.VoucherEntry.VoucherEntryService.InvalidateSummaryCache();
                    }
                    catch (Exception vEx)
                    {
                        return new CommonReturnViewModel
                        {
                            Success = true,
                            Message = $"Disbursement saved, but voucher generation logged an error: {vEx.Message}"
                        };
                    }
                }

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = $"OFR Disburse Account ({model.ApprovalStatus}) saved successfully."
                };
            }
            catch (Exception ex)
            {
                await _ofrRepo.RollbackTransactionAsync();
                return new CommonReturnViewModel { Success = false, Message = $"Save failed: {ex.Message}" };
            }
        }

        public async Task<PaginationResponse<OFRDisburseAccountBottomGridVM>> GetHistoryListAsync(
            PaginationRequest request,
            string? statusFilter = null,
            string? dateFrom = null,
            string? dateTo = null)
        {
            var query = from main in _ofrRepo.All().AsNoTracking()
                        join doc in _docRepo.All().AsNoTracking() on main.JobNo equals doc.JobNo into docG
                        from doc in docG.DefaultIfEmpty()
                        join cust in _customerRepo.All().AsNoTracking() on (doc != null ? doc.CustomerId : main.CustomerId) equals cust.CustomerId into custG
                        from cust in custG.DefaultIfEmpty()
                        join exp in _shipmentModeRepo.All().AsNoTracking() on main.ExpenseTypeId equals exp.ExpenseTypeId into shipG
                        from exp in shipG.DefaultIfEmpty()
                        where !string.IsNullOrEmpty(main.OfrdisbursApprovalStatus)
                        select new OFRDisburseAccountBottomGridVM
                        {
                            TC = main.Tc,
                            OFRNo = main.Ofrno,
                            DisburseDate = main.OfrdisbursDateTime,
                            JobNo = main.JobNo,
                            CustomerName = cust != null ? cust.CustomerName : "",
                            ServiceType = exp != null ? exp.ExpenseType : "",
                            ApprovalStatus = main.OfrdisbursApprovalStatus,
                            FinalApprovalReviewed = main.FinalApprovalIsReviewed == "Y" ? "Yes" : "No",
                            AccountantName = main.OfrdisbursBy,
                            VoucherNo = _voucherRepo.All().AsNoTracking()
                                .Where(v => v.InvoiceNo == main.JobNo || v.JobNo == main.JobNo)
                                .OrderByDescending(v => v.AutoId)
                                .Select(v => v.VoucherNo)
                                .FirstOrDefault() ?? "",
                            CheckStatus = _voucherRepo.All().AsNoTracking()
                                .Where(v => v.InvoiceNo == main.JobNo || v.JobNo == main.JobNo)
                                .OrderByDescending(v => v.AutoId)
                                .Select(v => v.IsChecked == "Y" ? "Checked" : "Pending")
                                .FirstOrDefault() ?? "",
                            ReviewNotes = main.OfrdisbursRemarks,
                            IsCheckReviewed = main.IsVoucherCheckReviewd == "Y" ? "Yes" : "No"
                        };

            if (!string.IsNullOrWhiteSpace(statusFilter))
            {
                if (statusFilter == "Approved" || statusFilter == "Cancelled")
                    query = query.Where(x => x.ApprovalStatus == statusFilter);
            }

            var (from, toEnd) = OFRApprovalQueryHelper.ParseDateRange(dateFrom, dateTo);
            if (from.HasValue) query = query.Where(x => x.DisburseDate >= from.Value);
            if (toEnd.HasValue) query = query.Where(x => x.DisburseDate < toEnd.Value);

            if (string.IsNullOrEmpty(request.SortColumn)) request.SortColumn = nameof(OFRDisburseAccountBottomGridVM.TC);
            if (string.IsNullOrEmpty(request.SortOrder)) request.SortOrder = "desc";

            return await PaginationService<OFRDisburseAccountBottomGridVM>.GetPaginatedData(query, request);
        }
    }
}
