using System.Data;
using Dapper;
using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.OFRSection.OFRAdjustApproval;
using GCTL.Data.Models;
using GCTL.Service.Pagination;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

using Sep_Documentation = GCTL.Data.Models.SepDocumentation;
using Core_ServiceType = GCTL.Data.Models.CoreServiceType;

namespace GCTL.Service.OFRAdjustApproval
{
    public class OFRAdjustApprovalService : AppService<CfOperationalFundRequisitionEntry>, IOFRAdjustApproval
    {
        #region Service
        private readonly IRepository<CfOperationalFundRequisitionEntry> _repository;
        private readonly IRepository<CfOperationalFundRequisitionDetail> _details;
        private readonly IRepository<CfOperationalFundRequisitionDetailsTemp> _Tmpdetails;
        private readonly IRepository<CfDefExpenseType> _shipmentmode;
        private readonly IRepository<SalesCustomer> _customer;
        private readonly IRepository<Sep_Documentation> _documentation;
        private readonly IRepository<CfDefExpenseHead> _accountsHead;
        private readonly IRepository<Core_ServiceType> _serviceType;
        private readonly IRepository<AccGeneralLedger> _generalLedger;
        private readonly IRepository<CoreBankAccountInformation> _bankAccountInfo;
        private readonly IRepository<Sep_Documentation> _sepDocumentation;
        private readonly IDbConnection? _dbConnection;

        public OFRAdjustApprovalService
            (
                IRepository<CfOperationalFundRequisitionEntry> genericRepository,
                IRepository<CfOperationalFundRequisitionEntry> repository,
                IRepository<CfDefExpenseType> shipmentmode,
                IRepository<SalesCustomer> customer,
                IRepository<Sep_Documentation> documentation,
                IRepository<CfOperationalFundRequisitionDetail> details,
                IRepository<CfDefExpenseHead> accountsHead,
                IRepository<Core_ServiceType> serviceType,
                IRepository<CfOperationalFundRequisitionDetailsTemp> tmpdetails,
                IRepository<AccGeneralLedger> generalLedger,
                IRepository<CoreBankAccountInformation> bankAccountInfo,
                IRepository<Sep_Documentation> sepDocumentation,
                IDbConnection? dbConnection = null
            ) : base(genericRepository)
        {
            _repository = repository;
            _shipmentmode = shipmentmode;
            _customer = customer;
            _documentation = documentation;
            _details = details;
            _accountsHead = accountsHead;
            _serviceType = serviceType;
            _Tmpdetails = tmpdetails;
            _generalLedger = generalLedger;
            _bankAccountInfo = bankAccountInfo;
            _sepDocumentation = sepDocumentation;
            _dbConnection = dbConnection;
        }
        #endregion

        #region Grid Section

        #region Get All Requisition for Bottom Grid
        public async Task<PaginationResponse<OFRAdjustApprovalBottomGridVM>> AllRequisitionforBottomGrid(PaginationRequest request)
        {
            var query = (from main in _repository.All().AsNoTracking()
                        join doc in _documentation.All().AsNoTracking()
                            on main.JobNo equals doc.JobNo
                        join cust in _customer.All().AsNoTracking()
                            on doc.CustomerId equals cust.CustomerId into cusG
                        from cust in cusG.DefaultIfEmpty()
                        join exp in _shipmentmode.All().AsNoTracking()
                            on main.ExpenseTypeId equals exp.ExpenseTypeId into shipG
                        from exp in shipG.DefaultIfEmpty()
                        where !string.IsNullOrEmpty(main.BillAdjustApprovalUser)
                        select new OFRAdjustApprovalBottomGridVM
                        {
                            TC = main.Tc,
                            OFRNo = main.Ofrno,
                            OFRDate = main.Ofrdate,
                            JobNo = main.JobNo,
                            CustomerID = cust != null ? cust.CustomerId : "",
                            CustomerName = cust != null ? cust.CustomerName : "",
                            BillingAddress = cust != null ? cust.CustomerAddress : "",
                            ShipmentModeID = exp != null ? exp.ExpenseTypeId : "",
                            ShipmentMode = exp != null ? exp.ExpenseType : ""
                        }).AsNoTracking();

            if (string.IsNullOrEmpty(request.SortColumn))
                request.SortColumn = nameof(OFRAdjustApprovalBottomGridVM.OFRNo);
            if (string.IsNullOrEmpty(request.SortOrder))
                request.SortOrder = "desc";

            return await PaginationService<OFRAdjustApprovalBottomGridVM>.GetPaginatedData(query, request);
        }
        #endregion

        #region Get All Requisition Entry in Top Grid
        public async Task<PaginationResponse<OFRAdjustApprovalTopGridVM>> GetAllRequisition(PaginationRequest request, string customerid = "", string shipmentmodeid = "", string? dateFrom = null, string? dateTo = null, string branch = "", string port = "", string status = "")
        {
            var query = (from main in _repository.All().AsNoTracking()
                        join doc in _documentation.All().AsNoTracking()
                            on main.JobNo equals doc.JobNo
                        join cust in _customer.All().AsNoTracking()
                            on doc.CustomerId equals cust.CustomerId into cusG
                        from cust in cusG.DefaultIfEmpty()
                        join exp in _shipmentmode.All().AsNoTracking()
                            on main.ExpenseTypeId equals exp.ExpenseTypeId into shipG
                        from exp in shipG.DefaultIfEmpty()
                        where string.IsNullOrEmpty(main.BillAdjustApprovalUser)
                              && _details.All().Any(det => det.JobNo == main.JobNo && !string.IsNullOrEmpty(det.AdjustUser))
                        select new OFRAdjustApprovalTopGridVM
                        {
                            TC = main.Tc,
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
                            BranchID = doc.CompanyCode,
                            PortID = doc.PortNameId,
                            JobStatus = doc.ShipmentStatus
                        }).AsNoTracking();

            // Filtering with Customer ID (supports single or comma-separated multi-select)
            if (!string.IsNullOrEmpty(customerid))
            {
                var custIds = customerid.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (custIds.Length == 1)
                    query = query.Where(x => x.CustomerID == custIds[0]);
                else if (custIds.Length > 1)
                    query = query.Where(x => custIds.Contains(x.CustomerID));
            }

            // Filtering with Shipment Mode (supports single or comma-separated multi-select)
            if (!string.IsNullOrEmpty(shipmentmodeid))
            {
                var modeIds = shipmentmodeid.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (modeIds.Length == 1)
                    query = query.Where(x => x.ShipmentModeID == modeIds[0]);
                else if (modeIds.Length > 1)
                    query = query.Where(x => modeIds.Contains(x.ShipmentModeID));
            }

            // Filtering with Branch (supports single or comma-separated multi-select)
            if (!string.IsNullOrEmpty(branch))
            {
                var branchIds = branch.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (branchIds.Length == 1)
                    query = query.Where(x => x.BranchID == branchIds[0]);
                else if (branchIds.Length > 1)
                    query = query.Where(x => branchIds.Contains(x.BranchID));
            }

            // Filtering with Port (supports single or comma-separated multi-select)
            if (!string.IsNullOrEmpty(port))
            {
                var portIds = port.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (portIds.Length == 1)
                    query = query.Where(x => x.PortID == portIds[0]);
                else if (portIds.Length > 1)
                    query = query.Where(x => portIds.Contains(x.PortID));
            }

            // Filtering with Status (supports single or comma-separated multi-select)
            if (!string.IsNullOrEmpty(status))
            {
                var statuses = status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (statuses.Length == 1)
                    query = query.Where(x => x.JobStatus == statuses[0]);
                else if (statuses.Length > 1)
                    query = query.Where(x => statuses.Contains(x.JobStatus));
            }

            var formats = new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "d-M-yyyy", "dd-MM-yyyy" };
            if (!string.IsNullOrWhiteSpace(dateFrom) && DateTime.TryParseExact(dateFrom.Trim(), formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var fromDate))
                query = query.Where(x => x.JobDate >= fromDate);

            if (!string.IsNullOrWhiteSpace(dateTo) && DateTime.TryParseExact(dateTo.Trim(), formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var toDate))
            {
                var toDateEnd = toDate.Date.AddDays(1);
                query = query.Where(x => x.JobDate < toDateEnd);
            }

            if (string.IsNullOrEmpty(request.SortColumn))
                request.SortColumn = nameof(OFRAdjustApprovalTopGridVM.JobDate);
            if (string.IsNullOrEmpty(request.SortOrder))
                request.SortOrder = "desc";

            return await PaginationService<OFRAdjustApprovalTopGridVM>.GetPaginatedData(query, request);
        }
        #endregion
        #endregion

        #region When User Checked on radio then fill input fields and Details data Copied to Tmp Details
        #region Get Requisition Info in Input fields
        public async Task<OFRAdjustApprovalMasterVM> GetRequisitionMasterByJobNo(string jobNo)
        {
            var query = from ofr in _repository.All()
                        join doc in _documentation.All() on ofr.JobNo equals doc.JobNo
                        join cust in _customer.All() on doc.CustomerId equals cust.CustomerId into custGroup
                        from cust in custGroup.DefaultIfEmpty()
                        join expType in _shipmentmode.All() on ofr.ExpenseTypeId equals expType.ExpenseTypeId into expTypeGroup
                        from expType in expTypeGroup.DefaultIfEmpty()
                        where ofr.JobNo == jobNo
                        select new OFRAdjustApprovalMasterVM
                        {
                            OFRNo = ofr.Ofrno,
                            JobNo = ofr.JobNo,
                            OFRDate = ofr.Ofrdate,
                            CustomerID = cust != null ? cust.CustomerId : "",
                            CustomerName = cust != null ? cust.CustomerName : "",
                            InvoiceNo = doc.InvoiceNo,
                            Quantity = doc.Quntity1,
                            ShipmentModeID = expType != null ? expType.ExpenseTypeId : "",
                            ShipmentMode = expType != null ? expType.ExpenseType : "",
                            LCValue = doc.Lcvalue,
                            MaterialDescription = doc.MaterialDescription,
                            Weight = doc.Quntity2
                        };

            return await query.FirstOrDefaultAsync();
        }

        public async Task<OFRAdjustApprovalMasterVM> GetRequisitionMasterByOFRNo(string ofrNo)
        {
            var query = from ofr in _repository.All()
                        join doc in _documentation.All() on ofr.JobNo equals doc.JobNo
                        join cust in _customer.All() on doc.CustomerId equals cust.CustomerId into custGroup
                        from cust in custGroup.DefaultIfEmpty()
                        join expType in _shipmentmode.All() on ofr.ExpenseTypeId equals expType.ExpenseTypeId into expTypeGroup
                        from expType in expTypeGroup.DefaultIfEmpty()
                        where ofr.Ofrno == ofrNo
                        select new OFRAdjustApprovalMasterVM
                        {
                            OFRNo = ofr.Ofrno,
                            JobNo = ofr.JobNo,
                            OFRDate = ofr.Ofrdate,
                            CustomerID = cust != null ? cust.CustomerId : "",
                            CustomerName = cust != null ? cust.CustomerName : "",
                            InvoiceNo = doc.InvoiceNo,
                            Quantity = doc.Quntity1,
                            ShipmentModeID = expType != null ? expType.ExpenseTypeId : "",
                            ShipmentMode = expType != null ? expType.ExpenseType : "",
                            LCValue = doc.Lcvalue,
                            MaterialDescription = doc.MaterialDescription,
                            Weight = doc.Quntity2
                        };

            return await query.FirstOrDefaultAsync();
        }
        #endregion

        #region Get Requisition Details into Tmp Details
        public async Task<bool> CopyDetailsToTmp(string jobNo, string? currentUserId, BaseViewModel model)
        {
            var details = await _details.All().Where(d => d.JobNo == jobNo).ToListAsync();

            if (!details.Any()) return false;

            // Map to temporary table (use the Temp model)
            var tmpDetails = details.Select(d => new CfOperationalFundRequisitionDetailsTemp
            {
                OfrDetailsId = d.OfrDetailsId,
                Ofrno = d.Ofrno,
                JobNo = d.JobNo,
                ExpenseHeadId = d.ExpenseHeadId,
                ServiceTypeId = d.ServiceTypeId,
                EstimatedAmount = d.EstimatedAmount,
                ActualAmount = d.ActualAmount,
                DifferentAmount = d.DifferentAmount,
                BillAdjustAmount = d.BillAdjustAmount,
                Luser = currentUserId,
                Ldate = DateTime.Now,
                Lmac = model.Lmac,
                Lip = model.Lip,
                CompanyCode = d.CompanyCode,
                EmployeeId = currentUserId,
                ExpenseHeadRemarks = d.ExpenseHeadRemarks
            }).ToList();

            if (tmpDetails == null || !tmpDetails.Any())
            {
                throw new InvalidOperationException("Failed to map details to temporary table");
            }
            await _Tmpdetails.AddRangeAsync(tmpDetails);
            return true;
        }

        public async Task<bool> CopyDetailsToTmpByOFRNo(string ofrNo, string? currentUserId, BaseViewModel model)
        {
            var details = await _details.All().Where(d => d.Ofrno == ofrNo).ToListAsync();

            if (!details.Any()) return false;

            var existingTmp = await _Tmpdetails.All()
                .Where(x => x.Luser == currentUserId)
                .ToListAsync();

            if (existingTmp.Any())
                await _Tmpdetails.DeleteRangeAsync(existingTmp);

            var tmpDetails = details.Select(d => new CfOperationalFundRequisitionDetailsTemp
            {
                OfrDetailsId = d.OfrDetailsId,
                Ofrno = d.Ofrno,
                JobNo = d.JobNo,
                ExpenseHeadId = d.ExpenseHeadId,
                ServiceTypeId = d.ServiceTypeId,
                EstimatedAmount = d.EstimatedAmount,
                ActualAmount = d.ActualAmount,
                DifferentAmount = d.DifferentAmount,
                BillAdjustAmount = d.BillAdjustAmount,
                Luser = currentUserId,
                Ldate = DateTime.Now,
                Lmac = model.Lmac,
                Lip = model.Lip,
                CompanyCode = d.CompanyCode,
                EmployeeId = currentUserId,
                ExpenseHeadRemarks = d.ExpenseHeadRemarks
            }).ToList();

            if (tmpDetails == null || !tmpDetails.Any())
            {
                throw new InvalidOperationException("Failed to map details to temporary table");
            }
            await _Tmpdetails.AddRangeAsync(tmpDetails);
            return true;
        }
        #endregion
        #endregion

        #region Get All Tmp Details
        public async Task<List<OFRAdjustApprovalDetailsVM>> GetDetailsWithCashBank(string jobno, string? userId)
        {
            var result = await (from tmp in _Tmpdetails.All()
                                join head in _accountsHead.All()
                                    on tmp.ExpenseHeadId equals head.ExpenseHeadId
                                join serv in _serviceType.All()
                                    on tmp.ServiceTypeId equals serv.ServiceTypeId
                                join ofrDet in _details.All()   // Original table for Cash/Bank
                                    on tmp.OfrDetailsId equals ofrDet.OfrDetailsId
                                where tmp.Luser == userId && tmp.JobNo == jobno
                                orderby tmp.Tc
                                select new OFRAdjustApprovalDetailsVM
                                {
                                    Tc = tmp.Tc,
                                    OFRDetailsID = tmp.OfrDetailsId,
                                    SerialNo = head.SerialNo,
                                    AccountHeadName = head.ExpenseHead,
                                    IsReceivetable = head.IsReceiptable,
                                    ServiceTypeName = serv.ServiceTypeName,
                                    Amount = tmp.EstimatedAmount,
                                    ApprovalAmount = tmp.ActualAmount,
                                    AdjustAmount = tmp.BillAdjustAmount,
                                    DiffentAmount = tmp.DifferentAmount,
                                    Remark = tmp.ExpenseHeadRemarks,
                                    CashBank = !string.IsNullOrEmpty(ofrDet.AdjustDetailsCashBank)
                                        ? ofrDet.AdjustDetailsCashBank
                                        : (!string.IsNullOrEmpty(ofrDet.DetailsCashBank) ? ofrDet.DetailsCashBank : "Cash"),
                                    BankAccount = !string.IsNullOrEmpty(ofrDet.AdjustDetailsCashBank)
                                        ? ofrDet.AdjustDetailsBankAccount
                                        : ofrDet.DetailsBankAccount
                                }).ToListAsync();

            return result;
        }
        #endregion

        #region Bank Account Dropdown
        public async Task<IEnumerable<SelectListItem>> GetBankAccount(string value)
        {
            if (string.Equals(value, "Cash", StringComparison.OrdinalIgnoreCase))
            {
                return Enumerable.Empty<SelectListItem>();
            }

            if (value == "Employee" || value == "10200300004")
            {
                return await _generalLedger.All()
                    .Where(e => e.SubsidiaryLedgerCodeNo == "10200300004" && (e.IsActive == "1" || e.IsActive.ToLower() == "y"))
                    .Select(e => new SelectListItem
                    {
                        Value = e.GeneralLedgerCodeNo,
                        Text = e.GeneralLedgerName
                    }).ToListAsync();
            }

            var query = from a in _generalLedger.All()
                        join b in _bankAccountInfo.All()
                            on a.GeneralLedgerName equals b.AccountNo
                        where (a.SubsidiaryLedgerCodeNo == "10200400003" || a.SubsidiaryLedgerCodeNo == value)
                              && (a.IsActive == "1" || a.IsActive.ToLower() == "y")
                        select new SelectListItem
                        {
                            Value = a.GeneralLedgerName,
                            Text = a.GeneralLedgerName + " - " + b.AccountName
                        };

            return await query.ToListAsync();
        }
        #endregion

        #region Approval Adjust Amount Update
        public async Task<bool> SaveAdjustApprovalAsync(List<OFRAdjustApprovalDetailsSaveVM> model, string? Approveduser)
        {
            if (model == null || !model.Any()) return false;

            await _repository.BeginTransactionAsync();

            try
            {
                string ofrNo = model.First().OFRNo;

                // ENTRY (HEADER) UPDATE
                var entry = await _repository.All().FirstOrDefaultAsync(x => x.Ofrno == ofrNo);

                if (entry == null) throw new Exception("OFR Entry not found");

                // Header-level Cash/Bank
                string headerCashBank = model.Select(x => x.CashBank).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "Cash";
                string headerBankAccount = headerCashBank == "Cash"
                    ? "Cash"
                    : (model.Select(x => x.BankAcount).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && x != "Cash") ?? "Cash");

                entry.CashBank2 = headerCashBank;
                entry.BankAccount2 = headerBankAccount;
                entry.BillAdjustApprovalUser = Approveduser;
                entry.BillAdjustApproveDate = DateTime.Now;

                await _repository.UpdateAsync(entry);

                // DETAILS UPDATE (BATCH LOAD & UPDATE: 1 query, 1 save instead of N individual roundtrips)
                var detailIds = model.Select(x => x.OFR_DetailsID).ToHashSet();
                var detailsList = await _details.All()
                    .Where(x => detailIds.Contains(x.OfrDetailsId) && x.Ofrno == ofrNo)
                    .ToListAsync();
                var detailsMap = detailsList.ToDictionary(x => x.OfrDetailsId);

                foreach (var item in model)
                {
                    if (item.OFR_DetailsID != null && detailsMap.TryGetValue(item.OFR_DetailsID, out var details))
                    {
                        // Validation: confirm amount cannot be negative
                        if (item.ConfirmAmount < 0)
                        {
                            await _repository.RollbackTransactionAsync();
                            return false;
                        }

                        string cb = string.IsNullOrWhiteSpace(item.CashBank) ? "Cash" : item.CashBank;
                        string ba = item.BankAcount;

                        // Validation: if Bank or Employee selected, bank account cannot be empty or "Cash"
                        if (cb == "Bank" || cb == "Employee")
                        {
                            if (string.IsNullOrWhiteSpace(ba) || ba == "Cash")
                            {
                                await _repository.RollbackTransactionAsync();
                                return false;
                            }
                        }
                        else if (cb == "Cash")
                        {
                            ba = "Cash";
                        }

                        details.AdjustApprovalAmount = item.ConfirmAmount;
                        details.DifferentAmount2 = item.DifferentAmount;

                        // Row-wise Cash / Bank
                        details.AdjustDetailsCashBank = cb;
                        details.AdjustDetailsBankAccount = ba;
                        details.AdjustUser = Approveduser;
                    }
                }

                if (detailsList.Any())
                {
                    await _details.UpdateRangeAsync(detailsList);
                }

                // TEMP DATA CLEANUP - BATCH DELETE (1 command instead of loop)
                var tmpToDelete = await _Tmpdetails.All()
                    .Where(x => x.Ofrno == ofrNo && x.Luser == Approveduser)
                    .ToListAsync();

                if (tmpToDelete.Any())
                {
                    await _Tmpdetails.DeleteRangeAsync(tmpToDelete);
                }

                await _repository.CommitTransactionAsync();

                // VOUCHER TRIGGER: Generate Single JV for Bill Adjustment Approval
                if (_dbConnection != null && entry != null && !string.IsNullOrEmpty(entry.JobNo))
                {
                    try
                    {
                        var parameters = new DynamicParameters();
                        parameters.Add("@JobNo", entry.JobNo, DbType.String);
                        parameters.Add("@LUser", Approveduser ?? "admin", DbType.String);

                        if (_dbConnection.State != ConnectionState.Open)
                        {
                            _dbConnection.Open();
                        }

                        await _dbConnection.ExecuteAsync(
                            "dbo.VoucherEntryforAdjustApprovalF",
                            parameters,
                            commandType: CommandType.StoredProcedure,
                            commandTimeout: 120
                        );

                        GCTL.Service.Finance.VoucherEntry.VoucherEntryService.InvalidateSummaryCache();
                    }
                    catch (Exception vEx)
                    {
                        Console.WriteLine($"[OFRAdjustApproval] Voucher generation failed for Job {entry.JobNo}: {vEx.Message}");
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                await _repository.RollbackTransactionAsync();
                Console.WriteLine("SaveAdjustApproval Failed: " + ex.Message);
                return false;
            }
        }
        #endregion
    }
}
