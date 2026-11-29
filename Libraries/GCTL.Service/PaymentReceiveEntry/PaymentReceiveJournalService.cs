using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.Finance.VoucherEntryVM;
using GCTL.Core.ViewModels.PaymentReceiveEntry;
using GCTL.Data.Models;
using GCTL.Service.Finance.VoucherEntry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace GCTL.Service.PaymentReceiveEntry
{
    public class PaymentReceiveJournalService : IPaymentReceiveJournalService
    {
        private readonly GCTL_ERP_DBContext _context;
        private readonly IVoucherEntryService _voucherEntryService;
        private readonly IMemoryCache _memoryCache;

        // Standard Chart of Accounts constants
        public const string BankChargeAccCode = "3030020000100001"; // Bank Charges & Commission
        public const string AITAccCode = "1020030000100001";        // Advance Income Tax Payment
        public const string TradeReceivableSubsidiaryCode = "10200100001"; // Trade Receivable
        public const string CustomerAdvanceSubsidiaryCode = "20301000001";  // Customer Advance
        public const string CashInHandSubsidiaryCode = "10200400001";       // Cash In Hand
        public const string CashHoSubsidiaryCode = "10200400002";           // Cash Account - H/O
        public const string BankAccountSubsidiaryCode = "10200400003";      // Bank Account

        public PaymentReceiveJournalService(
            GCTL_ERP_DBContext context,
            IVoucherEntryService voucherEntryService,
            IMemoryCache memoryCache)
        {
            _context = context;
            _voucherEntryService = voucherEntryService;
            _memoryCache = memoryCache;
        }

        #region Validation
        public async Task<PaymentValidationResult> ValidatePaymentAsync(PaymentReceiveEntrySetupViewModel model)
        {
            var result = new PaymentValidationResult();

            if (model == null)
            {
                result.AddError("Payment model cannot be null.");
                return result;
            }

            // 1. Customer Selection
            if (string.IsNullOrWhiteSpace(model.CustomerId))
            {
                result.AddError("Customer is required. Please select a Customer.");
            }
            else
            {
                var custExists = await _context.SalesCustomers
                    .AsNoTracking()
                    .AnyAsync(c => c.CustomerId == model.CustomerId.Trim());
                if (!custExists)
                {
                    result.AddError($"Customer ID '{model.CustomerId}' was not found in the customer database.");
                }
            }

            // 2. Payment Amount
            decimal paymentAmount = model.Amount ?? 0m;
            if (paymentAmount <= 0m)
            {
                result.AddError("Payment Amount must be greater than zero.");
            }

            // 3. AIT validation
            decimal ait = model.AIT ?? 0m;
            if (ait < 0m)
            {
                result.AddError("AIT amount cannot be negative.");
            }
            else if (ait > 0m && string.IsNullOrWhiteSpace(model.AITChallanNo))
            {
                result.AddError("AIT Challan No. is mandatory when an AIT amount is entered.");
            }

            // 4. Bank Fee / Online Charge validation
            decimal bankCharge = model.BankFeeOnlineCharge ?? 0m;
            if (bankCharge < 0m)
            {
                result.AddError("Bank fee / online charge cannot be negative.");
            }

            string mode = model.PaymentModeCode?.Trim() ?? "001";
            bool isCash = mode == "001" || mode.Equals("Cash", StringComparison.OrdinalIgnoreCase);
            if (isCash && bankCharge > 0m)
            {
                result.AddError("Bank fee / online charge cannot be applied to Cash payments.");
            }

            if (!string.IsNullOrWhiteSpace(model.PaymentModeCode))
            {
                var validMode = await _context.SalesDefPaymentModes
                    .AsNoTracking()
                    .AnyAsync(m => m.PaymentModeId == model.PaymentModeCode.Trim() || m.PaymentModeName == model.PaymentModeCode.Trim());
                if (!validMode && mode != "001" && mode != "002" && mode != "003" && mode != "004")
                {
                    result.AddError($"Invalid Payment Mode '{model.PaymentModeCode}'.");
                }
            }

            // 5. Total deductions cap
            if (ait + bankCharge >= paymentAmount && paymentAmount > 0m)
            {
                result.AddError($"Total deductions (AIT: ৳{ait:N2} + Bank Charge: ৳{bankCharge:N2} = ৳{(ait + bankCharge):N2}) cannot exceed or equal the Payment Amount (৳{paymentAmount:N2}).");
            }

            // 6. Invoice allocation & over-allocation validation
            var (invoices, settledAmount) = ExtractInvoices(model, paymentAmount);

            if (invoices.Any() && !string.IsNullOrWhiteSpace(model.CustomerId))
            {
                var customerDueDict = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    var conn = _context.Database.GetDbConnection();
                    if (conn.State != ConnectionState.Open)
                        await conn.OpenAsync();

                    var dues = (await Dapper.SqlMapper.QueryAsync<CustomerDueInvoiceViewModel>(
                        conn,
                        "prc_GetCustomerDueInvoiceList",
                        new { CustomerId = model.CustomerId.Trim() },
                        commandType: CommandType.StoredProcedure
                    )).ToList();

                    foreach (var d in dues)
                    {
                        if (!string.IsNullOrWhiteSpace(d.BillNo))
                        {
                            customerDueDict[d.BillNo.Trim()] = d.Due ?? 0m;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ValidatePaymentAsync] Notice: Due invoice SP lookup: {ex.Message}");
                }

                foreach (var inv in invoices)
                {
                    if (inv.Amount <= 0m)
                    {
                        result.AddError($"Allocated amount for invoice '{inv.InvoiceNo}' must be greater than zero.");
                    }
                    else if (customerDueDict.TryGetValue(inv.InvoiceNo.Trim(), out decimal outstandingDue))
                    {
                        if (inv.Amount > outstandingDue + 0.01m)
                        {
                            result.AddError($"Allocated amount (৳{inv.Amount:N2}) for invoice '{inv.InvoiceNo}' exceeds its outstanding due (৳{outstandingDue:N2}).");
                        }
                    }
                }
            }

            // 7. Duplicate posting and approval protection check
            if (!string.IsNullOrWhiteSpace(model.PaymentReceiveId))
            {
                var existingVoucher = await _context.AccVoucherEntries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.Reference == model.PaymentReceiveId && v.IsActive != "0");

                if (existingVoucher != null &&
                    !string.Equals(existingVoucher.IsApproved, "N", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(existingVoucher.IsApproved, "Pending Approval", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(existingVoucher.IsApproved))
                {
                    result.AddError($"Associated voucher '{existingVoucher.VoucherNo}' has already been approved and cannot be modified or re-posted.");
                }
            }

            return result;
        }
        #endregion

        #region Preview Journal
        public async Task<PaymentReceiveJournalPreviewVM> CalculateJournalPreviewAsync(PaymentReceiveEntrySetupViewModel model)
        {
            var preview = new PaymentReceiveJournalPreviewVM
            {
                PaymentReceiveId = model.PaymentReceiveId,
                CustomerId = model.CustomerId,
                CustomerName = model.CustomerName,
                VoucherDate = model.PaymentReceiveDate ?? DateTime.Today
            };

            var validation = await ValidatePaymentAsync(model);
            if (!validation.IsValid)
            {
                preview.Success = false;
                preview.Message = string.Join(" ", validation.Errors);
                return preview;
            }

            try
            {
                var voucherVM = await BuildJournalVoucherAsync(model);

                preview.VoucherTypeCode = voucherVM.VoucherType_Code;
                preview.VoucherTypeName = voucherVM.VoucherTypeName ?? (voucherVM.VoucherType_Code == "3" ? "Cash Receipt Voucher" : "Bank Receipt Voucher");
                preview.VoucherNo = voucherVM.VoucherNo;
                preview.VoucherDate = voucherVM.VoucherDate;
                preview.Narration = voucherVM.Narration;
                preview.Reference = voucherVM.Reference;
                preview.InvoiceNoList = voucherVM.InvoiceNo;

                decimal ait = Math.Max(0, model.AIT ?? 0m);
                decimal bankCharge = Math.Max(0, model.BankFeeOnlineCharge ?? 0m);
                decimal totalPay = Math.Max(0, model.Amount ?? 0m);

                var (invoices, settledAmount) = ExtractInvoices(model, totalPay);
                decimal advance = totalPay > settledAmount ? (totalPay - settledAmount) : 0m;
                decimal netReceived = Math.Max(0, totalPay - ait - bankCharge);

                preview.InvoiceSettledAmount = settledAmount;
                preview.CustomerAdvanceAmount = advance;
                preview.AITAmount = ait;
                preview.AITChallanNo = model.AITChallanNo;
                preview.BankChargeAmount = bankCharge;
                preview.NetCashBankReceived = netReceived;
                preview.InvoiceAllocations = invoices;

                var (accountDict, _) = await GetAccountResolutionDictsAsync();

                foreach (var line in voucherVM.Details)
                {
                    string accName = line.AccName ?? string.Empty;
                    string hierarchy = string.Empty;

                    if (accountDict.TryGetValue(line.AccCode, out var accInfo))
                    {
                        if (string.IsNullOrWhiteSpace(accName)) accName = accInfo.Name;
                        hierarchy = accInfo.Hierarchy;
                    }

                    preview.Lines.Add(new PaymentReceiveJournalLineVM
                    {
                        AccCode = line.AccCode,
                        AccountHeadName = accName,
                        AccountHierarchy = hierarchy,
                        TrType = line.TrType,
                        DebitAmount = line.DebitAmount ?? 0m,
                        CreditAmount = line.CreditAmount ?? 0m,
                        Description = line.Description,
                        IsCashOrBank = line.IsCash || line.IsBank
                    });
                }

                preview.TotalDebit = voucherVM.TotalDebit;
                preview.TotalCredit = voucherVM.TotalCredit;
                preview.Success = true;
            }
            catch (Exception ex)
            {
                preview.Success = false;
                preview.Message = ex.Message;
            }

            return preview;
        }
        #endregion

        #region Build Journal Voucher
        public async Task<VoucherEntryVM> BuildJournalVoucherAsync(PaymentReceiveEntrySetupViewModel model, int? userId = null)
        {
            if (string.IsNullOrWhiteSpace(model.CustomerId))
            {
                throw new InvalidOperationException("Customer must be selected before generating journal entry.");
            }

            decimal totalPayment = model.Amount ?? 0m;
            if (totalPayment <= 0)
            {
                throw new InvalidOperationException("Payment Amount must be greater than zero.");
            }

            decimal ait = Math.Max(0, model.AIT ?? 0m);
            decimal bankCharge = Math.Max(0, model.BankFeeOnlineCharge ?? 0m);

            if (ait + bankCharge > totalPayment)
            {
                throw new InvalidOperationException($"Total deductions (AIT: ৳{ait:N2} + Bank Charge: ৳{bankCharge:N2} = ৳{(ait + bankCharge):N2}) cannot exceed the payment amount (৳{totalPayment:N2}).");
            }

            // 1. Determine Payment Mode & Voucher Type
            string mode = model.PaymentModeCode?.Trim() ?? "001";
            bool isCash = mode == "001" || mode.Equals("Cash", StringComparison.OrdinalIgnoreCase);
            string voucherTypeCode = isCash ? "3" : "1"; // 3 = CRV (Cash Receipt), 1 = BRV (Bank Receipt)
            string voucherTypeName = isCash ? "Cash Receipt Voucher" : "Bank Receipt Voucher";

            // 2. Resolve Cash/Bank Account (Debit)
            var (cashOrBankAccCode, cashOrBankName) = await ResolveCashOrBankAccountAsync(model, isCash);

            // 3. Resolve Customer Trade Receivable Account (Credit)
            string customerRawName = model.CustomerName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(customerRawName) && !string.IsNullOrWhiteSpace(model.CustomerId))
            {
                var custDb = await _context.SalesCustomers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.CustomerId == model.CustomerId.Trim());
                if (custDb != null && !string.IsNullOrWhiteSpace(custDb.CustomerName))
                {
                    customerRawName = custDb.CustomerName.Trim();
                }
            }

            var (customerTradeAccCode, resolvedCustomerName) = await ResolveCustomerTradeReceivableAccountAsync(model.CustomerId, customerRawName, userId);

            // Format customer as Name (ID), e.g. "Xin Chang (CUS0000010)"
            string baseCustName = !string.IsNullOrWhiteSpace(customerRawName) ? customerRawName : resolvedCustomerName;
            string customerDisplayName;
            if (!string.IsNullOrWhiteSpace(baseCustName) && !string.IsNullOrWhiteSpace(model.CustomerId))
            {
                customerDisplayName = baseCustName.Contains($"({model.CustomerId})") || baseCustName.Contains(model.CustomerId)
                    ? baseCustName
                    : $"{baseCustName} ({model.CustomerId.Trim()})";
            }
            else if (!string.IsNullOrWhiteSpace(baseCustName))
            {
                customerDisplayName = baseCustName;
            }
            else if (!string.IsNullOrWhiteSpace(model.CustomerId))
            {
                customerDisplayName = model.CustomerId.Trim();
            }
            else
            {
                customerDisplayName = "customer";
            }

            // 4. Extract Invoices and calculate Settled vs Advance Amounts
            var (invoices, settledAmount) = ExtractInvoices(model, totalPayment);
            decimal customerAdvance = totalPayment > settledAmount ? (totalPayment - settledAmount) : 0m;

            // Resolve Customer Advance Account if advance exists
            string? customerAdvanceAccCode = null;
            if (customerAdvance > 0)
            {
                customerAdvanceAccCode = await ResolveCustomerAdvanceAccountAsync(model.CustomerId, customerDisplayName, userId);
            }

            // 5. Calculate Net Cash/Bank Received
            // Universal Formula:
            // NetReceived = Settled + Advance - AIT - BankCharge = TotalPayment - AIT - BankCharge
            decimal netCashBankReceived = totalPayment - ait - bankCharge;

            // 6. Build Journal Lines
            var lines = new List<VoucherEntryDetailVM>();

            // Line 1: Cash / Bank Account (Dr)
            lines.Add(new VoucherEntryDetailVM
            {
                AccCode = cashOrBankAccCode,
                AccName = cashOrBankName,
                TrType = "Dr",
                DebitAmount = Math.Round(netCashBankReceived, 2),
                CreditAmount = 0m,
                Description = $"{cashOrBankName} (MR No: {model.MrNo ?? model.PaymentReceiveId})",
                IsCash = isCash,
                IsBank = !isCash
            });

            // Line 2: Advance Income Tax Payment (Dr) - if applicable
            if (ait > 0)
            {
                string challanDesc = !string.IsNullOrWhiteSpace(model.AITChallanNo) ? $" (Challan: {model.AITChallanNo.Trim()})" : "";
                lines.Add(new VoucherEntryDetailVM
                {
                    AccCode = AITAccCode,
                    AccName = "Advance Income Tax Payment",
                    TrType = "Dr",
                    DebitAmount = Math.Round(ait, 2),
                    CreditAmount = 0m,
                    Description = $"AIT Deduction{challanDesc}"
                });
            }

            // Line 3: Bank Charges & Commission (Dr) - if applicable
            if (bankCharge > 0)
            {
                lines.Add(new VoucherEntryDetailVM
                {
                    AccCode = BankChargeAccCode,
                    AccName = "Bank Charges & Commission",
                    TrType = "Dr",
                    DebitAmount = Math.Round(bankCharge, 2),
                    CreditAmount = 0m,
                    Description = $"Bank Online Charge (MR No: {model.MrNo ?? model.PaymentReceiveId})"
                });
            }

            // Line 4: Trade Receivable - Customer (Cr) - for settled invoice amount
            var invoiceNos = invoices.Select(x => x.InvoiceNo).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            if (settledAmount > 0)
            {
                string invoiceListStr = invoiceNos.Any() ? string.Join(", ", invoiceNos) : (model.AgainstBillList ?? string.Empty);
                lines.Add(new VoucherEntryDetailVM
                {
                    AccCode = customerTradeAccCode,
                    AccName = customerDisplayName,
                    TrType = "Cr",
                    DebitAmount = 0m,
                    CreditAmount = Math.Round(settledAmount, 2),
                    Description = $"Customer: {customerDisplayName}" + (!string.IsNullOrWhiteSpace(invoiceListStr) ? $" against {invoiceListStr}" : "")
                });
            }

            // Line 5: Customer Advance - Customer (Cr) - for excess amount paid
            if (customerAdvance > 0)
            {
                lines.Add(new VoucherEntryDetailVM
                {
                    AccCode = customerAdvanceAccCode!,
                    AccName = $"Customer Advance - {customerDisplayName}",
                    TrType = "Cr",
                    DebitAmount = 0m,
                    CreditAmount = Math.Round(customerAdvance, 2),
                    Description = $"Customer Advance: {customerDisplayName}"
                });
            }

            // 7. MANDATORY DEBIT = CREDIT VALIDATION
            decimal totalDebit = lines.Sum(x => x.DebitAmount ?? 0m);
            decimal totalCredit = lines.Sum(x => x.CreditAmount ?? 0m);
            decimal diff = Math.Round(totalDebit - totalCredit, 2);

            if (Math.Abs(diff) > 0.00m)
            {
                throw new InvalidOperationException($"Debit and Credit mismatch detected! Total Debit = ৳{totalDebit:N2}, Total Credit = ৳{totalCredit:N2}, Difference = ৳{diff:N2}. Journal posting aborted.");
            }

            // 8. Generate Narration
            string dynamicNarration = GenerateNarration(customerDisplayName, invoiceNos, ait, model.AITChallanNo, bankCharge, customerAdvance);

            // 9. Prepare Voucher Header VM
            DateTime voucherDate = (model.PaymentReceiveDate ?? DateTime.Today).Date;
            string fy = GetFinancialYear(voucherDate);

            // Check if voucher already exists for this PaymentReceiveId
            string voucherNo = string.Empty;
            string voucherCodeNo = string.Empty;
            if (!string.IsNullOrWhiteSpace(model.PaymentReceiveId))
            {
                var existingVoucher = await _context.AccVoucherEntries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.Reference == model.PaymentReceiveId && v.IsActive != "0");
                if (existingVoucher != null)
                {
                    voucherNo = existingVoucher.VoucherNo;
                    voucherCodeNo = existingVoucher.VoucherEntryCodeNo;
                }
            }

            if (string.IsNullOrEmpty(voucherNo))
            {
                voucherNo = await _voucherEntryService.GetNextVoucherNoAsync(voucherTypeCode, fy);
            }

            string branchCode = !string.IsNullOrWhiteSpace(model.BranchCode) ? model.BranchCode : "01";
            if (!string.IsNullOrWhiteSpace(model.EmployeeId))
            {
                try
                {
                    var emp = await _context.HrmEmployees.AsNoTracking().FirstOrDefaultAsync(e => e.EmployeeId == model.EmployeeId);
                    if (emp != null && !string.IsNullOrWhiteSpace(emp.BranchCode))
                    {
                        branchCode = emp.BranchCode;
                    }
                }
                catch { }
            }

            var voucherVM = new VoucherEntryVM
            {
                VoucherType_Code = voucherTypeCode,
                VoucherTypeName = voucherTypeName,
                VoucherNo = voucherNo,
                VoucherEntryCodeNo = voucherCodeNo,
                VoucherDate = voucherDate,
                FinancialYear = fy,
                CompanyCode = !string.IsNullOrWhiteSpace(model.CompanyCode) ? model.CompanyCode : "001",
                Main_CompanyCode = !string.IsNullOrWhiteSpace(model.CompanyCode) ? model.CompanyCode : "001",
                BranchCode = branchCode,
                EmployeeId = model.EmployeeId,
                Narration = dynamicNarration,
                Reference = model.PaymentReceiveId ?? string.Empty,
                InvoiceNo = invoiceNos.Any() ? string.Join(", ", invoiceNos) : (model.AgainstBillList ?? string.Empty),
                IsApproved = "Pending Approval",
                TotalDebit = totalDebit,
                TotalCredit = totalCredit,
                Details = lines
            };

            return voucherVM;
        }
        #endregion

        #region Post Journal
        public async Task<CommonReturnViewModel> PostJournalAsync(
            PaymentReceiveEntrySetupViewModel model,
            int? userId = null,
            string? ip = null,
            string? mac = null)
        {
            try
            {
                var validation = await ValidatePaymentAsync(model);
                if (!validation.IsValid)
                {
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = string.Join(" | ", validation.Errors)
                    };
                }

                var voucherVM = await BuildJournalVoucherAsync(model, userId);

                // Check again for duplicate posting
                if (!string.IsNullOrWhiteSpace(model.PaymentReceiveId))
                {
                    var existingVoucher = await _context.AccVoucherEntries
                        .AsNoTracking()
                        .FirstOrDefaultAsync(v => v.Reference == model.PaymentReceiveId && v.IsActive != "0");

                    if (existingVoucher != null)
                    {
                        voucherVM.VoucherNo = existingVoucher.VoucherNo;
                        voucherVM.VoucherEntryCodeNo = existingVoucher.VoucherEntryCodeNo;
                    }
                }

                // Call core VoucherEntryService to save header and details atomically
                var result = await _voucherEntryService.SaveAsync(voucherVM, userId, ip, mac);
                if (!result.Success)
                {
                    return result;
                }

                // Insert/Update Acc_VoucherInvoicePaymentReceived for each settled invoice
                var (invoices, _) = ExtractInvoices(model, model.Amount ?? 0m);
                if (invoices.Any() && !string.IsNullOrWhiteSpace(voucherVM.VoucherNo))
                {
                    try
                    {
                        var existingInvoicePayments = await _context.AccVoucherInvoicePaymentReceiveds
                            .Where(x => x.VoucherNo == voucherVM.VoucherNo)
                            .ToListAsync();

                        if (existingInvoicePayments.Any())
                        {
                            _context.AccVoucherInvoicePaymentReceiveds.RemoveRange(existingInvoicePayments);
                        }

                        foreach (var inv in invoices)
                        {
                            if (!string.IsNullOrWhiteSpace(inv.InvoiceNo) && inv.Amount > 0)
                            {
                                _context.AccVoucherInvoicePaymentReceiveds.Add(new AccVoucherInvoicePaymentReceived
                                {
                                    VoucherNo = voucherVM.VoucherNo,
                                    InvoiceNo = inv.InvoiceNo.Trim(),
                                    Amount = inv.Amount,
                                    IsActive = "Y",
                                    Luser = userId?.ToString(),
                                    Ldate = DateTime.Now,
                                    Lip = ip,
                                    Lmac = mac
                                });
                            }
                        }

                        await _context.SaveChangesAsync();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[PaymentReceiveJournalService] Warning: Could not save invoice breakdown: {ex.Message}");
                    }
                }

                // Invalidate Voucher Summary Cache so VoucherEntry dashboard KPI updates instantly
                VoucherEntryService.InvalidateSummaryCache();

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = $"Journal {voucherVM.VoucherNo} posted successfully.",
                    Data = voucherVM.VoucherNo
                };
            }
            catch (Exception ex)
            {
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = $"Journal posting failed: {ex.Message}"
                };
            }
        }
        #endregion

        #region Delete Journal
        public async Task<CommonReturnViewModel> DeleteJournalByPaymentReceiveIdAsync(
            string paymentReceiveId,
            int? userId = null,
            DeleteHistoryViewModel? deleteHistory = null)
        {
            if (string.IsNullOrWhiteSpace(paymentReceiveId))
            {
                return new CommonReturnViewModel { Success = false, Message = "Payment Receive ID is required." };
            }

            try
            {
                var voucher = await _context.AccVoucherEntries
                    .FirstOrDefaultAsync(v => v.Reference == paymentReceiveId && v.IsActive != "0");

                if (voucher == null)
                {
                    return new CommonReturnViewModel { Success = true, Message = "No associated voucher found to delete." };
                }

                if (!string.Equals(voucher.IsApproved, "N", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(voucher.IsApproved, "Pending Approval", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(voucher.IsApproved))
                {
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = $"Cannot delete: Associated voucher {voucher.VoucherNo} has already been approved."
                    };
                }

                var delResult = await _voucherEntryService.DeleteAsync(voucher.VoucherEntryCodeNo, deleteHistory, userId);
                if (delResult.Success)
                {
                    VoucherEntryService.InvalidateSummaryCache();
                }
                return delResult;
            }
            catch (Exception ex)
            {
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = $"Error deleting associated journal: {ex.Message}"
                };
            }
        }

        public async Task<string?> GetVoucherNoByPaymentReceiveIdAsync(string paymentReceiveId)
        {
            if (string.IsNullOrWhiteSpace(paymentReceiveId)) return null;

            return await _context.AccVoucherEntries
                .Where(v => v.Reference == paymentReceiveId && v.IsActive != "0")
                .Select(v => v.VoucherNo)
                .FirstOrDefaultAsync();
        }

        public async Task<List<CommonSelectModel>> GetCashBankAccountsAsync(string? paymentModeCode)
        {
            string mode = paymentModeCode?.Trim() ?? "001";
            bool isCash = mode == "001" || mode.Equals("Cash", StringComparison.OrdinalIgnoreCase);

            if (isCash)
            {
                return await _context.AccGeneralLedgers
                    .AsNoTracking()
                    .Where(g => (g.SubsidiaryLedgerCodeNo == CashInHandSubsidiaryCode || g.SubsidiaryLedgerCodeNo == CashHoSubsidiaryCode)
                             && ((g.IsActive == "1" || g.IsActive == "Y" || g.IsActive == null)))
                    .OrderBy(g => g.GeneralLedgerCodeNo)
                    .Select(g => new CommonSelectModel
                    {
                        Code = g.GeneralLedgerCodeNo,
                        Name = $"{g.GeneralLedgerName} ({g.GeneralLedgerCodeNo})"
                    })
                    .ToListAsync();
            }
            else
            {
                var bankGLs = await _context.AccGeneralLedgers
                    .AsNoTracking()
                    .Where(g => g.SubsidiaryLedgerCodeNo == BankAccountSubsidiaryCode
                             && ((g.IsActive == "1" || g.IsActive == "Y" || g.IsActive == null)))
                    .OrderBy(g => g.GeneralLedgerCodeNo)
                    .ToListAsync();

                var coreBanks = await _context.CoreBankAccountInformations
                    .AsNoTracking()
                    .ToListAsync();

                var bankMasters = await _context.SalesDefBankInfos
                    .AsNoTracking()
                    .ToListAsync();

                var bankMasterDict = bankMasters
                    .Where(b => !string.IsNullOrWhiteSpace(b.BankId))
                    .GroupBy(b => b.BankId.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First().BankName?.Trim() ?? string.Empty, StringComparer.OrdinalIgnoreCase);

                var list = new List<CommonSelectModel>();
                foreach (var b in bankGLs)
                {
                    var matchCore = coreBanks.FirstOrDefault(x =>
                        string.Equals(x.AccountNo?.Trim(), b.GeneralLedgerName?.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(x.AccInfoId?.Trim(), b.GeneralLedgerName?.Trim(), StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(x.AccountNo?.Trim(), b.GeneralLedgerCodeNo?.Trim(), StringComparison.OrdinalIgnoreCase));

                    string displayName;
                    if (matchCore != null)
                    {
                        string bankNamePrefix = (!string.IsNullOrWhiteSpace(matchCore.BankId) && bankMasterDict.TryGetValue(matchCore.BankId.Trim(), out var bName) && !string.IsNullOrWhiteSpace(bName))
                            ? $"{bName} - "
                            : "";
                        displayName = $"{bankNamePrefix}{matchCore.AccountName} ({matchCore.AccountNo}) - {b.GeneralLedgerCodeNo}";
                    }
                    else
                    {
                        displayName = $"{b.GeneralLedgerName} ({b.GeneralLedgerCodeNo})";
                    }

                    list.Add(new CommonSelectModel
                    {
                        Code = b.GeneralLedgerCodeNo,
                        Name = displayName
                    });
                }
                return list;
            }
        }
        #endregion

        #region Resolution Helpers
        private async Task<(string AccCode, string DisplayName)> ResolveCustomerTradeReceivableAccountAsync(
            string customerId,
            string? fallbackName,
            int? userId)
        {
            var custGl = await _context.AccGeneralLedgers
                .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == TradeReceivableSubsidiaryCode
                                       && (g.GeneralLedgerName == customerId || g.GeneralLedgerName.Contains($"({customerId})") || g.GeneralLedgerCodeNo == customerId));

            if (custGl == null && !string.IsNullOrWhiteSpace(fallbackName))
            {
                custGl = await _context.AccGeneralLedgers
                    .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == TradeReceivableSubsidiaryCode
                                           && g.GeneralLedgerName.Contains(fallbackName));
            }

            if (custGl != null)
            {
                string displayName = !string.IsNullOrWhiteSpace(fallbackName) ? fallbackName : custGl.GeneralLedgerName;
                return (custGl.GeneralLedgerCodeNo, displayName);
            }

            // Fallback to first available Trade Receivable GL if not configured
            var fallback = await _context.AccGeneralLedgers
                .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == TradeReceivableSubsidiaryCode);

            if (fallback != null)
            {
                return (fallback.GeneralLedgerCodeNo, fallbackName ?? fallback.GeneralLedgerName);
            }

            throw new InvalidOperationException($"Trade Receivable account head not found for Customer {customerId}.");
        }

        private async Task<string> ResolveCustomerAdvanceAccountAsync(
            string customerId,
            string customerDisplayName,
            int? userId)
        {
            var advGl = await _context.AccGeneralLedgers
                .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == CustomerAdvanceSubsidiaryCode
                                       && (g.GeneralLedgerName == customerId || g.GeneralLedgerName.Contains($"({customerId})") || g.GeneralLedgerCodeNo == customerId));

            if (advGl == null && !string.IsNullOrWhiteSpace(customerDisplayName))
            {
                advGl = await _context.AccGeneralLedgers
                    .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == CustomerAdvanceSubsidiaryCode
                                           && g.GeneralLedgerName.Contains(customerDisplayName));
            }

            if (advGl != null)
            {
                return advGl.GeneralLedgerCodeNo;
            }

            // If not found, dynamically provision customer advance under 20301000001
            try
            {
                var existingCodes = await _context.AccGeneralLedgers
                    .Where(g => g.SubsidiaryLedgerCodeNo == CustomerAdvanceSubsidiaryCode)
                    .Select(g => g.GeneralLedgerCodeNo)
                    .ToListAsync();

                int nextSeq = 1;
                foreach (var code in existingCodes)
                {
                    if (code != null && code.Length >= 5 && int.TryParse(code.Substring(code.Length - 5), out int seq))
                    {
                        if (seq >= nextSeq) nextSeq = seq + 1;
                    }
                }

                string nextCode = $"{CustomerAdvanceSubsidiaryCode}{nextSeq:D5}";
                var newAdvGl = new AccGeneralLedger
                {
                    GroupLedgerCodeNo = "2",
                    ControlLedgerCodeNo = "203",
                    SubControlLedgerCodeNo = "203010",
                    SubsidiaryLedgerCodeNo = CustomerAdvanceSubsidiaryCode,
                    GeneralLedgerCodeNo = nextCode,
                    GeneralLedgerName = customerId,
                    ShortName = customerDisplayName.Length > 50 ? customerDisplayName.Substring(0, 50) : customerDisplayName,
                    OpeningBalance = 0,
                    TrType = "CR",
                    OpeningDate = DateTime.Today,
                    IsActive = "Y",
                    Luser = userId?.ToString(),
                    Ldate = DateTime.Now
                };

                _context.AccGeneralLedgers.Add(newAdvGl);
                await _context.SaveChangesAsync();

                return newAdvGl.GeneralLedgerCodeNo;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PaymentReceiveJournalService] Notice: Auto-provisioning Customer Advance account: {ex.Message}");
                // Fallback to primary 2030100000100001
                return $"{CustomerAdvanceSubsidiaryCode}00001";
            }
        }

        private async Task<(string AccCode, string AccName)> ResolveCashOrBankAccountAsync(
            PaymentReceiveEntrySetupViewModel model,
            bool isCash)
        {
            if (isCash)
            {
                // Check if specific cash account passed in DepositedACNo
                if (!string.IsNullOrWhiteSpace(model.DepositedACNo))
                {
                    var matchGl = await _context.AccGeneralLedgers
                        .FirstOrDefaultAsync(g => (g.SubsidiaryLedgerCodeNo == CashInHandSubsidiaryCode || g.SubsidiaryLedgerCodeNo == CashHoSubsidiaryCode)
                                               && (g.GeneralLedgerCodeNo == model.DepositedACNo || g.GeneralLedgerName == model.DepositedACNo));
                    if (matchGl != null)
                    {
                        return (matchGl.GeneralLedgerCodeNo, matchGl.GeneralLedgerName);
                    }
                }

                // Default Cash Account
                var defCash = await _context.AccGeneralLedgers
                    .FirstOrDefaultAsync(g => (g.SubsidiaryLedgerCodeNo == CashInHandSubsidiaryCode || g.SubsidiaryLedgerCodeNo == CashHoSubsidiaryCode)
                                           && ((g.IsActive == "1" || g.IsActive == "Y" || g.IsActive == null)));

                if (defCash != null)
                {
                    return (defCash.GeneralLedgerCodeNo, defCash.GeneralLedgerName);
                }

                return ("1020040000100001", "Cash In Hand");
            }
            else
            {
                // Non-cash: Bank Account
                if (!string.IsNullOrWhiteSpace(model.DepositedACNo))
                {
                    var matchGl = await _context.AccGeneralLedgers
                        .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == BankAccountSubsidiaryCode
                                               && (g.GeneralLedgerCodeNo == model.DepositedACNo || g.GeneralLedgerName == model.DepositedACNo));
                    if (matchGl != null)
                    {
                        return (matchGl.GeneralLedgerCodeNo, matchGl.GeneralLedgerName);
                    }

                    // Check by Bank Account Number in Core_BankAccountInformation
                    var bankInfo = await _context.CoreBankAccountInformations
                        .FirstOrDefaultAsync(b => b.AccountNo == model.DepositedACNo);
                    if (bankInfo != null)
                    {
                        var bankGl = await _context.AccGeneralLedgers
                            .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == BankAccountSubsidiaryCode
                                                   && (g.GeneralLedgerName == bankInfo.AccountNo || g.GeneralLedgerName.Contains(bankInfo.AccountNo)));
                        if (bankGl != null)
                        {
                            return (bankGl.GeneralLedgerCodeNo, $"{bankInfo.AccountName} ({bankInfo.AccountNo})");
                        }
                    }
                }

                // Default Bank Account
                var defBank = await _context.AccGeneralLedgers
                    .FirstOrDefaultAsync(g => g.SubsidiaryLedgerCodeNo == BankAccountSubsidiaryCode
                                           && ((g.IsActive == "1" || g.IsActive == "Y" || g.IsActive == null)));

                if (defBank != null)
                {
                    return (defBank.GeneralLedgerCodeNo, defBank.GeneralLedgerName);
                }

                return ("1020040000300001", "Bank A/C");
            }
        }

        private (List<PaymentReceiveInvoiceItem> Invoices, decimal SettledAmount) ExtractInvoices(
            PaymentReceiveEntrySetupViewModel model,
            decimal totalPayment)
        {
            var invoiceItems = new List<PaymentReceiveInvoiceItem>();

            if (!string.IsNullOrWhiteSpace(model.SelectedInvoicesJson))
            {
                try
                {
                    var parsed = JsonSerializer.Deserialize<List<PaymentReceiveInvoiceItem>>(model.SelectedInvoicesJson, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                    if (parsed != null && parsed.Any())
                    {
                        invoiceItems.AddRange(parsed.Where(x => !string.IsNullOrWhiteSpace(x.InvoiceNo) && x.Amount > 0));
                    }
                }
                catch { }
            }

            if (invoiceItems.Count == 0 && model.InvoiceItems != null && model.InvoiceItems.Any())
            {
                invoiceItems.AddRange(model.InvoiceItems.Where(x => !string.IsNullOrWhiteSpace(x.InvoiceNo) && x.Amount > 0));
            }

            if (invoiceItems.Count == 0 && !string.IsNullOrWhiteSpace(model.AgainstBillList))
            {
                var bills = model.AgainstBillList.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(b => b.Trim())
                    .Where(b => !string.IsNullOrWhiteSpace(b))
                    .Distinct()
                    .ToList();

                if (bills.Any())
                {
                    decimal perBill = totalPayment / bills.Count;
                    foreach (var b in bills)
                    {
                        invoiceItems.Add(new PaymentReceiveInvoiceItem
                        {
                            InvoiceNo = b,
                            Amount = Math.Round(perBill, 2)
                        });
                    }
                }
            }

            decimal totalSettled = invoiceItems.Sum(x => x.Amount);

            // Cap settled amount at totalPayment
            if (totalSettled > totalPayment)
            {
                totalSettled = totalPayment;
            }

            return (invoiceItems, totalSettled);
        }

        private string GenerateNarration(
            string customerName,
            List<string> invoiceNos,
            decimal ait,
            string? challanNo,
            decimal bankCharge,
            decimal advance)
        {
            string cust = string.IsNullOrWhiteSpace(customerName) ? "customer" : customerName.Trim();
            string invList = invoiceNos.Any()
                ? (invoiceNos.Count == 1 ? $"invoice {invoiceNos[0]}" : $"invoices {string.Join(", ", invoiceNos)}")
                : string.Empty;

            // Pure advance scenario (no invoices selected)
            if (!invoiceNos.Any())
            {
                return $"Received advance payment from {cust} for future C&F services.";
            }

            // Scenario 5: Both AIT and Bank Charge (with or without excess advance)
            if (ait > 0 && bankCharge > 0)
            {
                string ch = !string.IsNullOrWhiteSpace(challanNo) ? $" as per {challanNo.Trim()}" : "";
                string adv = advance > 0 ? " and excess amount received as advance for future C&F services" : "";
                return $"Received payment from {cust} against {invList}, net of AIT{ch}, and bank online charge deducted by bank{adv}.";
            }

            // Scenario 4: AIT deduction only
            if (ait > 0)
            {
                string ch = !string.IsNullOrWhiteSpace(challanNo) ? $" as per {challanNo.Trim()}" : "";
                string adv = advance > 0 ? " and excess amount received as advance for future C&F services" : "";
                return $"Received payment from {cust} against {invList}, net of AIT{ch}{adv}.";
            }

            // Scenario 3: Bank charge only
            if (bankCharge > 0)
            {
                string adv = advance > 0 ? " and excess amount received as advance for future C&F services" : "";
                return $"Received payment from {cust} against {invList} and bank online charge deducted by bank{adv}.";
            }

            // Scenario 2: Customer Advance / Overpayment only
            if (advance > 0)
            {
                return $"Received payment from {cust} against {invList} and excess amount received as advance for future C&F services.";
            }

            // Scenario 1: Normal payment against bills/invoices
            return $"Received payment from {cust} against {invList}.";
        }

        private static string GetFinancialYear(DateTime date)
        {
            int year = date.Month >= 7 ? date.Year : date.Year - 1;
            return $"{year}-{year + 1}";
        }

        private async Task<(Dictionary<string, (string Name, string Hierarchy)> Dict, List<AccGeneralLedger> Raw)> GetAccountResolutionDictsAsync()
        {
            var gls = await _context.AccGeneralLedgers
                .Where(x => (x.IsActive == null || x.IsActive == "1" || x.IsActive == "Y"))
                .AsNoTracking()
                .ToListAsync();

            var ssls = await _context.AccSubsidiaryLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubsidiaryLedgerCodeNo, x => x.SubsidiaryLedgerName);
            var scs = await _context.AccSubControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubControlLedgerCodeNo, x => x.SubControlLedgerName);
            var ctl = await _context.AccControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.ControlLedgerCodeNo, x => x.ControlLedgerName);
            var grp = await _context.AccGroupLedgers.AsNoTracking().ToDictionaryAsync(x => x.GroupLedgerCodeNo, x => x.GroupLedgerName);

            var dict = new Dictionary<string, (string Name, string Hierarchy)>(StringComparer.OrdinalIgnoreCase);

            foreach (var gl in gls)
            {
                var hierarchyList = new List<string>();
                if (!string.IsNullOrWhiteSpace(gl.GroupLedgerCodeNo) && grp.TryGetValue(gl.GroupLedgerCodeNo, out var gName))
                    hierarchyList.Add(gName);
                if (!string.IsNullOrWhiteSpace(gl.ControlLedgerCodeNo) && ctl.TryGetValue(gl.ControlLedgerCodeNo, out var cName))
                    hierarchyList.Add(cName);
                if (!string.IsNullOrWhiteSpace(gl.SubControlLedgerCodeNo) && scs.TryGetValue(gl.SubControlLedgerCodeNo, out var scName))
                    hierarchyList.Add(scName);
                if (!string.IsNullOrWhiteSpace(gl.SubsidiaryLedgerCodeNo) && ssls.TryGetValue(gl.SubsidiaryLedgerCodeNo, out var slName))
                    hierarchyList.Add(slName);

                dict[gl.GeneralLedgerCodeNo] = (gl.GeneralLedgerName, string.Join(" > ", hierarchyList));
            }

            return (dict, gls);
        }
        #endregion
    }
}
