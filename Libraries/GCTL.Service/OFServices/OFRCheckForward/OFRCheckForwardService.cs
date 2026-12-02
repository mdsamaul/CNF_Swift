using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Accounts;
using GCTL.Core.ViewModels.OFRSection.OFRCheckForward;
using GCTL.Data.Models;
using GCTL.Service.Pagination;
using Microsoft.EntityFrameworkCore;
using Core_ServiceType = GCTL.Data.Models.CoreServiceType;
using Sep_Documentation = GCTL.Data.Models.SepDocumentation;

namespace GCTL.Service.OFServices.OFRCheckForward
{
    public class OFRCheckForwardService : IOFRCheckForwardService
    {
        private readonly IRepository<CfOperationalFundRequisitionEntry> _ofrRepo;
        private readonly IRepository<CfOperationalFundRequisitionDetail> _ofrDetailRepo;
        private readonly IRepository<Sep_Documentation> _docRepo;
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly IRepository<CfDefExpenseType> _shipmentModeRepo;
        private readonly IRepository<CfDefExpenseHead> _expenseHeadRepo;
        private readonly IRepository<Core_ServiceType> _serviceTypeRepo;
        private readonly IRepository<CoreBranch> _branchRepo;
        private readonly IRepository<RmgProdDefUnitType> _unitRepo;
        private readonly IRepository<HrmEmployee> _employeeRepo;

        public OFRCheckForwardService(
            IRepository<CfOperationalFundRequisitionEntry> ofrRepo,
            IRepository<CfOperationalFundRequisitionDetail> ofrDetailRepo,
            IRepository<Sep_Documentation> docRepo,
            IRepository<SalesCustomer> customerRepo,
            IRepository<CfDefExpenseType> shipmentModeRepo,
            IRepository<CfDefExpenseHead> expenseHeadRepo,
            IRepository<Core_ServiceType> serviceTypeRepo,
            IRepository<CoreBranch> branchRepo,
            IRepository<RmgProdDefUnitType> unitRepo,
            IRepository<HrmEmployee> employeeRepo)
        {
            _ofrRepo = ofrRepo;
            _ofrDetailRepo = ofrDetailRepo;
            _docRepo = docRepo;
            _customerRepo = customerRepo;
            _shipmentModeRepo = shipmentModeRepo;
            _expenseHeadRepo = expenseHeadRepo;
            _serviceTypeRepo = serviceTypeRepo;
            _branchRepo = branchRepo;
            _unitRepo = unitRepo;
            _employeeRepo = employeeRepo;
        }

        public async Task<PaginationResponse<OFRCheckForwardTopGridVM>> GetPendingListAsync(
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
                        where string.IsNullOrEmpty(main.CheckForwardApprovalStatus)
                              && string.IsNullOrEmpty(main.ApprovedUser)
                              && main.Tc == _ofrRepo.All().AsNoTracking()
                                  .Where(m => m.Ofrno == main.Ofrno
                                              && string.IsNullOrEmpty(m.CheckForwardApprovalStatus)
                                              && string.IsNullOrEmpty(m.ApprovedUser))
                                  .Max(m => m.Tc)
                              && (doc.IsTransportExpenses != "Yes"
                                  || _ofrRepo.All().Any(t => t.JobNo == doc.JobNo && t.ServiceTypeId == "0003"))
                        select new OFRCheckForwardTopGridVM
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

            if (string.IsNullOrEmpty(request.SortColumn)) request.SortColumn = nameof(OFRCheckForwardTopGridVM.JobDate);
            if (string.IsNullOrEmpty(request.SortOrder)) request.SortOrder = "desc";

            return await PaginationService<OFRCheckForwardTopGridVM>.GetPaginatedData(query, request);
        }

        public async Task<OFRCheckForwardMasterVM?> GetDetailByOfrNoAsync(string ofrNo)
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
                                select new OFRCheckForwardMasterVM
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
                                    ApprovalStatus = ofr.CheckForwardApprovalStatus,
                                    Remarks = ofr.CheckForwardRemarks,
                                    ServiceProvidedBy = ofr.CancelltedServiceProvidedType,
                                    IsReviewed = ofr.CheckForwardIsReviewed == "Y" || ofr.CheckForwardIsReviewed == "1"
                                }).FirstOrDefaultAsync();

            if (master == null) return null;

            var unitIds = new[] { master.QuantityUnit, master.WeightUnit }.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct().ToList();
            if (unitIds.Any())
            {
                var unitMap = await _unitRepo.All().AsNoTracking()
                    .Where(u => unitIds.Contains(u.UnitTypId))
                    .ToDictionaryAsync(u => u.UnitTypId, u => u.ShortName ?? u.UnitTypeName ?? u.UnitTypId);
                if (!string.IsNullOrWhiteSpace(master.QuantityUnit) && unitMap.TryGetValue(master.QuantityUnit, out var qUnit))
                    master.QuantityUnit = qUnit;
                if (!string.IsNullOrWhiteSpace(master.WeightUnit) && unitMap.TryGetValue(master.WeightUnit, out var wUnit))
                    master.WeightUnit = wUnit;
            }

            var rawDetails = await (from d in _ofrDetailRepo.All().AsNoTracking()
                                    join h in _expenseHeadRepo.All().AsNoTracking() on d.ExpenseHeadId equals h.ExpenseHeadId into hG
                                    from h in hG.DefaultIfEmpty()
                                    join s in _serviceTypeRepo.All().AsNoTracking() on (h != null && !string.IsNullOrEmpty(h.ServiceTypeId) ? h.ServiceTypeId : d.ServiceTypeId) equals s.ServiceTypeId into sG
                                    from s in sG.DefaultIfEmpty()
                                    where d.Ofrno == ofrNo
                                    orderby (h != null ? h.ServiceTypeId : d.ServiceTypeId),
                                            (h != null && h.IsReceiptable == "Y" ? 1 : 2),
                                            (h != null ? h.SerialNo : ""),
                                            d.Tc
                                    select new
                                    {
                                        d.Tc,
                                        d.OfrDetailsId,
                                        SerialNo = h != null ? h.SerialNo : "",
                                        ExpenseHeadName = h != null ? h.ExpenseHead : "",
                                        IsReceiptable = h != null ? h.IsReceiptable : "",
                                        d.ServiceTypeId,
                                        ServiceTypeName = s != null ? s.ServiceTypeName : "",
                                        d.ExpenseHeadRemarks,
                                        ReqAmount = d.EstimatedAmount ?? 0m,
                                        ForwardAmount = (d.ForwardAmount.HasValue && d.ForwardAmount.Value > 0)
                                            ? d.ForwardAmount.Value
                                            : (d.EstimatedAmount ?? 0m)
                                    }).ToListAsync();

            if (string.IsNullOrWhiteSpace(master.ServiceProvidedBy))
            {
                var distinctServiceTypes = rawDetails
                    .Select(x => x.ServiceTypeId)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Distinct()
                    .ToList();
                if (distinctServiceTypes.Count == 1)
                {
                    master.ServiceProvidedBy = distinctServiceTypes[0];
                }
            }

            master.Details = rawDetails.Select(d => new OFRCheckForwardDetailVM
            {
                Tc = d.Tc,
                OFRDetailsID = d.OfrDetailsId,
                SerialNo = d.SerialNo,
                ExpenseHeadName = d.ExpenseHeadName,
                IsReceiptable = OFRApprovalQueryHelper.FormatYesNo(d.IsReceiptable),
                ServiceTypeName = d.ServiceTypeName,
                Remarks = d.ExpenseHeadRemarks,
                ReqAmount = d.ReqAmount,
                ForwardAmount = d.ForwardAmount
            }).ToList();

            return master;
        }

        public async Task<CommonReturnViewModel> SaveCheckForwardAsync(OFRCheckForwardSaveVM model, UserInfoViewModel? userInfo)
        {
            if (model == null || string.IsNullOrWhiteSpace(model.OFRNo))
                return new CommonReturnViewModel { Success = false, Message = "Requisition No is required." };

            if (model.ApprovalStatus != "Approved" && model.ApprovalStatus != "Cancelled")
                return new CommonReturnViewModel { Success = false, Message = "Please select Approval Status (Approved or Cancelled)." };

            await _ofrRepo.BeginTransactionAsync();
            try
            {
                var entries = await _ofrRepo.All().Where(x => x.Ofrno == model.OFRNo).ToListAsync();
                if (!entries.Any())
                {
                    await _ofrRepo.RollbackTransactionAsync();
                    return new CommonReturnViewModel { Success = false, Message = "Requisition record not found." };
                }

                string username = userInfo?.Username ?? "System";
                string empId = !string.IsNullOrWhiteSpace(userInfo?.EmployeeId) ? userInfo.EmployeeId : username;
                var now = DateTime.Now;

                foreach (var entry in entries)
                {
                    entry.CheckForwardApprovalStatus = model.ApprovalStatus;
                    entry.CheckForwardApprovalBy = empId;
                    entry.CheckForwardApprovalDateTime = now;
                    entry.CheckForwardRemarks = model.Remarks ?? string.Empty;
                    entry.CheckForwardIsReviewed = model.IsReviewed ? "Y" : "N";
                    if (!string.IsNullOrWhiteSpace(model.ServiceProvidedBy))
                    {
                        entry.CancelltedServiceProvidedType = model.ServiceProvidedBy;
                    }
                }

                await _ofrRepo.UpdateRangeAsync(entries);

                if (model.Details != null && model.Details.Any())
                {
                    var ids = model.Details.Select(d => d.OFRDetailsID).ToHashSet();
                    var dbDetails = await _ofrDetailRepo.All().Where(d => d.Ofrno == model.OFRNo && ids.Contains(d.OfrDetailsId)).ToListAsync();
                    var map = dbDetails.ToDictionary(d => d.OfrDetailsId);

                    foreach (var item in model.Details)
                    {
                        if (map.TryGetValue(item.OFRDetailsID, out var det))
                        {
                            det.ForwardAmount = item.ForwardAmount;
                        }
                    }

                    await _ofrDetailRepo.UpdateRangeAsync(dbDetails);
                }

                await _ofrRepo.CommitTransactionAsync();
                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = $"OFR Check & Forward ({model.ApprovalStatus}) saved successfully."
                };
            }
            catch (Exception ex)
            {
                await _ofrRepo.RollbackTransactionAsync();
                return new CommonReturnViewModel { Success = false, Message = $"Save failed: {ex.Message}" };
            }
        }

        public async Task<PaginationResponse<OFRCheckForwardBottomGridVM>> GetHistoryListAsync(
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
                        join emp in _employeeRepo.All().AsNoTracking() on main.CheckForwardApprovalBy equals emp.EmployeeId into empG
                        from emp in empG.DefaultIfEmpty()
                        where !string.IsNullOrEmpty(main.CheckForwardApprovalStatus)
                              && main.Tc == _ofrRepo.All().AsNoTracking()
                                  .Where(m => m.Ofrno == main.Ofrno && !string.IsNullOrEmpty(m.CheckForwardApprovalStatus))
                                  .Max(m => m.Tc)
                        select new OFRCheckForwardBottomGridVM
                        {
                            TC = main.Tc,
                            OFRNo = main.Ofrno,
                            OFRDate = main.Ofrdate,
                            JobNo = main.JobNo,
                            CustomerName = cust != null ? cust.CustomerName : "",
                            ServiceType = exp != null ? exp.ExpenseType : "",
                            ApprovalStatus = main.CheckForwardApprovalStatus,
                            IsOFREntryReviewed = main.IsReviewed == "Y" ? "Yes" : "No",
                            OFRFinalApprovalStatus = main.OfrfinalApprovalStatus ?? "Pending",
                            Remarks = main.CheckForwardRemarks,
                            IsReviewed = main.CheckForwardIsReviewed == "Y" ? "Yes" : "No",
                            EntryUser = emp != null ? (emp.FirstName + " " + emp.LastName).Trim() : main.CheckForwardApprovalBy,
                            EntryDate = main.CheckForwardApprovalDateTime
                        };

            if (!string.IsNullOrWhiteSpace(statusFilter))
            {
                if (statusFilter == "Approved" || statusFilter == "Cancelled")
                    query = query.Where(x => x.ApprovalStatus == statusFilter);
                else if (statusFilter == "OFR Final Approval Cancelled")
                    query = query.Where(x => x.OFRFinalApprovalStatus == "Cancelled");
                else if (statusFilter == "OFR Final Approval Reviewed")
                    query = query.Where(x => x.OFRFinalApprovalStatus == "Approved");
            }

            var (from, toEnd) = OFRApprovalQueryHelper.ParseDateRange(dateFrom, dateTo);
            if (from.HasValue) query = query.Where(x => x.EntryDate >= from.Value || x.OFRDate >= from.Value);
            if (toEnd.HasValue) query = query.Where(x => x.EntryDate < toEnd.Value || x.OFRDate < toEnd.Value);

            if (string.IsNullOrEmpty(request.SortColumn)) request.SortColumn = nameof(OFRCheckForwardBottomGridVM.TC);
            if (string.IsNullOrEmpty(request.SortOrder)) request.SortOrder = "desc";

            return await PaginationService<OFRCheckForwardBottomGridVM>.GetPaginatedData(query, request);
        }
    }
}
