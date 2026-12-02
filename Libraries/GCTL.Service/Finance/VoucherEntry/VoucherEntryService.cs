using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Finance.VoucherEntryVM;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;

using System.Threading;
using Microsoft.Extensions.Caching.Memory;
using GCTL.Service.DeleteHistories;
using GCTL.Core.ViewModels.DeleteHistories;

namespace GCTL.Service.Finance.VoucherEntry
{
    public class VoucherEntryService : IVoucherEntryService
    {
        private static int _summaryCacheVersion = 0;
        public static void InvalidateSummaryCache() => Interlocked.Increment(ref _summaryCacheVersion);

        private readonly GCTL_ERP_DBContext _context;
        private readonly IDbConnection _dbConnection;
        private readonly IMemoryCache _memoryCache;
        private readonly IDeleteHistoryService _deleteHistoryService;

        public VoucherEntryService(
            GCTL_ERP_DBContext context,
            IDbConnection dbConnection,
            IMemoryCache memoryCache,
            IDeleteHistoryService deleteHistoryService)
        {
            _context = context;
            _dbConnection = dbConnection;
            _memoryCache = memoryCache;
            _deleteHistoryService = deleteHistoryService;
        }

        #region Get All (Filtered, Sorted, Paginated + KPI Summary via Stored Procedure)
        public async Task<VoucherEntryListResultVM> GetAllAsync(VoucherEntryFilterVM filter)
        {
            var result = new VoucherEntryListResultVM
            {
                PageNumber = filter.PageNumber < 1 ? 1 : filter.PageNumber,
                PageSize = filter.PageSize < 1 ? 10 : filter.PageSize
            };

            try
            {
                var parameters = new DynamicParameters();
                string? vTypeParam = string.IsNullOrWhiteSpace(filter.VoucherType) ? null : filter.VoucherType.Trim();
                string? statusParam = string.IsNullOrWhiteSpace(filter.Status) ? null : filter.Status.Trim();
                string? searchParam = string.IsNullOrWhiteSpace(filter.SearchTerm) ? null : filter.SearchTerm.Trim();

                string branchParam = string.IsNullOrWhiteSpace(filter.BranchCode) ? "" : filter.BranchCode.Trim();
                string compParam = string.IsNullOrWhiteSpace(filter.CompanyCode) ? "" : filter.CompanyCode.Trim();

                string fromStr = filter.FromDate?.ToString("yyyyMMdd") ?? "";
                string toStr = filter.ToDate?.ToString("yyyyMMdd") ?? "";
                string summaryCacheKey = $"VchSummary_{_summaryCacheVersion}_{branchParam}_{compParam}_{fromStr}_{toStr}_{vTypeParam}_{statusParam}_{searchParam}";
                bool hasCachedSummary = _memoryCache.TryGetValue(summaryCacheKey, out VoucherEntrySummaryVM? cachedSummary) && cachedSummary != null;

                // Page 1 always retrieves fresh real-time summary from DB so dashboard KPI cards update immediately
                if (result.PageNumber == 1)
                {
                    hasCachedSummary = false;
                }

                parameters.Add("@FromDate", filter.FromDate?.Date);
                parameters.Add("@ToDate", filter.ToDate?.Date);
                parameters.Add("@VoucherType", vTypeParam);
                parameters.Add("@Status", statusParam);
                parameters.Add("@SearchTerm", searchParam);
                parameters.Add("@BranchCode", string.IsNullOrEmpty(branchParam) ? null : branchParam);
                parameters.Add("@CompanyCode", string.IsNullOrEmpty(compParam) ? null : compParam);
                parameters.Add("@PageNumber", result.PageNumber);
                parameters.Add("@PageSize", result.PageSize);
                parameters.Add("@SortColumn", filter.SortColumn ?? "VoucherDate");
                parameters.Add("@SortOrder", filter.SortOrder ?? "DESC");
                parameters.Add("@SkipSummary", hasCachedSummary ? 1 : 0);

                using var multi = await _dbConnection.QueryMultipleAsync("dbo.sp_GetVoucherList", parameters, commandType: CommandType.StoredProcedure, commandTimeout: 120);

                var pagedRows = (await multi.ReadAsync<dynamic>()).ToList();
                var summaryRow = await multi.ReadFirstOrDefaultAsync<dynamic>();

                static decimal ToDecimal(object? val) => val == null || val is DBNull ? 0m : Convert.ToDecimal(val);
                static int ToInt(object? val) => val == null || val is DBNull ? 0 : Convert.ToInt32(val);
                static string ToStringSafe(object? val) => val == null || val is DBNull ? string.Empty : Convert.ToString(val)!;
                static DateTime ToDateTime(object? val) => val == null || val is DBNull ? DateTime.Today : Convert.ToDateTime(val);

                if (hasCachedSummary && cachedSummary != null)
                {
                    result.Summary = cachedSummary;
                    result.TotalCount = cachedSummary.TotalVouchers;
                }
                else if (summaryRow != null)
                {
                    var sDict = (IDictionary<string, object>)summaryRow;
                    result.TotalCount = ToInt(sDict.TryGetValue("TotalVouchers", out var tv) ? tv : 0);
                    result.Summary.TotalVouchers = result.TotalCount;
                    result.Summary.VouchersToday = ToInt(sDict.TryGetValue("VouchersToday", out var vtd) ? vtd : 0);
                    result.Summary.VouchersThisMonth = ToInt(sDict.TryGetValue("VouchersThisMonth", out var vtm) ? vtm : 0);
                    result.Summary.TotalDebit = ToDecimal(sDict.TryGetValue("TotalDebit", out var td) ? td : 0);
                    result.Summary.TotalCredit = result.Summary.TotalDebit;
                    result.Summary.CashBalance = ToDecimal(sDict.TryGetValue("CashBalance", out var cb) ? cb : 0);
                    result.Summary.BankBalance = ToDecimal(sDict.TryGetValue("BankBalance", out var bb) ? bb : 0);
                    result.Summary.BrvCount = ToInt(sDict.TryGetValue("BrvCount", out var brvc) ? brvc : 0);
                    result.Summary.BrvAmount = ToDecimal(sDict.TryGetValue("BrvAmount", out var brva) ? brva : 0);
                    result.Summary.BpvCount = ToInt(sDict.TryGetValue("BpvCount", out var bpvc) ? bpvc : 0);
                    result.Summary.BpvAmount = ToDecimal(sDict.TryGetValue("BpvAmount", out var bpva) ? bpva : 0);
                    result.Summary.CrvCount = ToInt(sDict.TryGetValue("CrvCount", out var crvc) ? crvc : 0);
                    result.Summary.CrvAmount = ToDecimal(sDict.TryGetValue("CrvAmount", out var crva) ? crva : 0);
                    result.Summary.CpvCount = ToInt(sDict.TryGetValue("CpvCount", out var cpvc) ? cpvc : 0);
                    result.Summary.CpvAmount = ToDecimal(sDict.TryGetValue("CpvAmount", out var cpva) ? cpva : 0);
                    result.Summary.JvCount = ToInt(sDict.TryGetValue("JvCount", out var jvc) ? jvc : 0);
                    result.Summary.JvAmount = ToDecimal(sDict.TryGetValue("JvAmount", out var jva) ? jva : 0);
                    result.Summary.CvCount = ToInt(sDict.TryGetValue("CvCount", out var cvc) ? cvc : 0);
                    result.Summary.CvAmount = ToDecimal(sDict.TryGetValue("CvAmount", out var cva) ? cva : 0);

                    _memoryCache.Set(summaryCacheKey, result.Summary, TimeSpan.FromSeconds(30));
                }

                foreach (var row in pagedRows)
                {
                    var rDict = (IDictionary<string, object>)row;
                    string vTypeCode = ToStringSafe(rDict.TryGetValue("VoucherType_Code", out var vtc) ? vtc : null);
                    string vTypeShortName = ToStringSafe(rDict.TryGetValue("VoucherTypeShortName", out var vtsn) ? vtsn : null);
                    string vTypeFullName = ToStringSafe(rDict.TryGetValue("VoucherTypeFullName", out var vtfn) ? vtfn : null);
                    string vTypeName = ToStringSafe(rDict.TryGetValue("VoucherTypeName", out var vtn) ? vtn : null);
                    if (string.IsNullOrEmpty(vTypeShortName)) vTypeShortName = !string.IsNullOrEmpty(vTypeName) ? vTypeName : vTypeCode;
                    if (string.IsNullOrEmpty(vTypeFullName)) vTypeFullName = GetVoucherTypeName(vTypeCode);
                    if (string.IsNullOrEmpty(vTypeName)) vTypeName = vTypeShortName;

                    decimal totalAmt = ToDecimal(rDict.TryGetValue("TotalAmount", out var ta) ? ta : 0);
                    string bName = ToStringSafe(rDict.TryGetValue("BranchName", out var bn) ? bn : null);
                    if (string.IsNullOrEmpty(bName)) bName = "Head Office";
                    string status = ToStringSafe(rDict.TryGetValue("IsApproved", out var ia) ? ia : null);
                    if (string.IsNullOrEmpty(status)) status = "Pending Approval";

                    string jobNo = ToStringSafe(rDict.TryGetValue("JobNo", out var jn) ? jn : null);
                    string prepBy = ToStringSafe(rDict.TryGetValue("PreparedBy", out var pb) ? pb : null);
                    string isChk = ToStringSafe(rDict.TryGetValue("IsChecked", out var ic) ? ic : null);
                    DateTime? entryDate = rDict.TryGetValue("EntryDate", out var ed) && ed != null && !(ed is DBNull) ? Convert.ToDateTime(ed) : null;

                    var vm = new VoucherEntryVM
                    {
                        AutoId = rDict.TryGetValue("autoId", out var aid) && aid != null && !(aid is DBNull) ? Convert.ToDecimal(aid) : null,
                        VoucherEntryCodeNo = ToStringSafe(rDict.TryGetValue("VoucherEntryCodeNo", out var vcn) ? vcn : null),
                        VoucherNo = ToStringSafe(rDict.TryGetValue("VoucherNo", out var vn) ? vn : null),
                        VoucherType_Code = vTypeCode,
                        VoucherTypeName = vTypeName,
                        VoucherTypeShortName = vTypeShortName,
                        VoucherTypeFullName = vTypeFullName,
                        VoucherDate = ToDateTime(rDict.TryGetValue("VoucherDate", out var vd) ? vd : null),
                        CompanyCode = ToStringSafe(rDict.TryGetValue("CompanyCode", out var cc) ? cc : null),
                        Main_CompanyCode = ToStringSafe(rDict.TryGetValue("Main_CompanyCode", out var mcc) ? mcc : null),
                        BranchCode = ToStringSafe(rDict.TryGetValue("BranchCode", out var bc) ? bc : null),
                        BranchName = bName,
                        FinancialYear = ToStringSafe(rDict.TryGetValue("FinancialYear", out var fy) ? fy : null),
                        Reference = ToStringSafe(rDict.TryGetValue("Reference", out var rf) ? rf : null),
                        InvoiceNo = ToStringSafe(rDict.TryGetValue("InvoiceNo", out var inv) ? inv : null),
                        JobNo = jobNo,
                        PreparedBy = prepBy,
                        EntryDate = entryDate,
                        IsChecked = isChk,
                        Narration = ToStringSafe(rDict.TryGetValue("Narration", out var nr) ? nr : null),
                        IsApproved = status,
                        TotalDebit = totalAmt,
                        TotalCredit = totalAmt
                    };
                    result.Items.Add(vm);
                }

                return result;
            }
            catch (Exception ex)
            {
                return result;
            }
        }
        #endregion

        #region Get By Id
        public async Task<CommonReturnViewModel> GetByIdAsync(string voucherEntryCodeNo)
        {
            var res = new CommonReturnViewModel();
            try
            {
                var entity = await _context.AccVoucherEntries
                    .Where(x => (x.IsActive == null || x.IsActive != "0") && (x.VoucherEntryCodeNo == voucherEntryCodeNo || x.VoucherNo == voucherEntryCodeNo))
                    .AsNoTracking()
                    .FirstOrDefaultAsync();

                if (entity == null)
                {
                    res.Success = false;
                    res.Message = "Voucher not found.";
                    return res;
                }

                var details = await _context.AccVoucherEntryDetails
                    .Where(d => d.VoucherEntryCodeNo == entity.VoucherEntryCodeNo && (d.IsActive == null || d.IsActive != "0"))
                    .OrderBy(d => d.AutoId)
                    .AsNoTracking()
                    .ToListAsync();

                var accountDict = await GetAccountDictAsync();
                var (custs, exps, banks, sups) = await GetMasterResolutionDictsAsync();

                var cashCodes = await GetCashAccountCodesAsync();
                var bankCodes = await GetBankAccountCodesAsync();

                decimal debit = details.Sum(d => d.DebitAmount ?? 0m);
                decimal credit = details.Sum(d => d.CreditAmount ?? 0m);

                string companyName = "BAY SCHOOL & COLLEGE";
                string companyAddress = "";
                if (!string.IsNullOrWhiteSpace(entity.CompanyCode))
                {
                    var comp = await _context.CoreCompanies.FirstOrDefaultAsync(c => c.CompanyCode == entity.CompanyCode);
                    if (comp != null)
                    {
                        if (!string.IsNullOrWhiteSpace(comp.CompanyName)) companyName = comp.CompanyName;
                        var parts = new List<string>();
                        if (!string.IsNullOrWhiteSpace(comp.Address1)) parts.Add(comp.Address1);
                        if (!string.IsNullOrWhiteSpace(comp.Phone1)) parts.Add($"Phone: {comp.Phone1}");
                        if (!string.IsNullOrWhiteSpace(comp.Email)) parts.Add($"Email: {comp.Email}");
                        companyAddress = string.Join(" ", parts);
                    }
                }

                string branchName = "Head Office";
                if (!string.IsNullOrWhiteSpace(entity.BranchCode))
                {
                    var br = await _context.CoreBranches.FirstOrDefaultAsync(b => b.BranchCode == entity.BranchCode);
                    if (br != null && !string.IsNullOrWhiteSpace(br.BranchName)) branchName = br.BranchName;
                }

                string preparedBy = entity.Luser?.Trim() ?? "";
                if (!string.IsNullOrWhiteSpace(preparedBy))
                {
                    try
                    {
                        var resolvedName = await GetUserFullNameAsync(preparedBy, preparedBy);
                        if (!string.IsNullOrWhiteSpace(resolvedName))
                        {
                            preparedBy = resolvedName;
                        }
                    }
                    catch { }
                }

                var vType = await _context.AccVoucherTypes.FirstOrDefaultAsync(t => t.VoucherTypeCode == entity.VoucherTypeCode);

                var vm = new VoucherEntryVM
                {
                    AutoId = entity.AutoId,
                    VoucherEntryCodeNo = entity.VoucherEntryCodeNo,
                    VoucherNo = entity.VoucherNo,
                    VoucherType_Code = entity.VoucherTypeCode,
                    VoucherTypeShortName = vType?.VoucherTypeName ?? entity.VoucherTypeCode,
                    VoucherTypeFullName = vType?.Description ?? vType?.VoucherTypeName ?? GetVoucherTypeName(entity.VoucherTypeCode),
                    VoucherTypeName = vType?.Description ?? vType?.VoucherTypeName ?? GetVoucherTypeName(entity.VoucherTypeCode),
                    VoucherDate = entity.VoucherDate,
                    CompanyCode = entity.CompanyCode,
                    Main_CompanyCode = entity.MainCompanyCode,
                    CompanyName = companyName,
                    CompanyAddress = companyAddress,
                    BranchCode = entity.BranchCode,
                    BranchName = branchName,
                    FinancialYear = entity.FinancialYear,
                    Reference = entity.Reference,
                    InvoiceNo = !string.IsNullOrWhiteSpace(entity.InvoiceNo) ? entity.InvoiceNo : (!string.IsNullOrWhiteSpace(entity.Reference) ? entity.Reference : ExtractJobNo(entity.Narration)),
                    JobNo = entity.JobNo,
                    EntryDate = entity.Ldate,
                    IsChecked = entity.IsChecked,
                    Narration = entity.Narration,
                    IsApproved = string.IsNullOrWhiteSpace(entity.IsApproved) ? "N" : entity.IsApproved,
                    PreparedBy = preparedBy,
                    ApprovedBy = entity.ApprovedBy,
                    ApprovedDate = entity.ApprovedDate,
                    TotalDebit = debit,
                    TotalCredit = credit,
                    AmountInWords = NumberToWordsHelper.ConvertToTakaWords(debit),
                    Details = details.Select(d =>
                    {
                        var accKey = d.AccCode?.Trim() ?? "";
                        accountDict.TryGetValue(accKey, out var accInfo);
                        string resolvedAccName = !string.IsNullOrWhiteSpace(accInfo.Name) 
                            ? accInfo.Name 
                            : (!string.IsNullOrWhiteSpace(d.Description) ? d.Description.Trim() : accKey);

                        resolvedAccName = ResolveAccountDisplayName(resolvedAccName, accKey, custs, exps, banks, sups);

                        string? lineDesc = d.Description?.Trim();
                        var narr = (entity.Narration ?? "").Trim();
                        if (!string.IsNullOrWhiteSpace(lineDesc) && !string.IsNullOrWhiteSpace(narr))
                        {
                            if (string.Equals(lineDesc, narr, StringComparison.OrdinalIgnoreCase) ||
                                (narr.Length >= 200 && lineDesc == narr.Substring(0, 200)) ||
                                narr.StartsWith(lineDesc, StringComparison.OrdinalIgnoreCase))
                            {
                                lineDesc = string.Empty;
                            }
                        }

                        if (string.IsNullOrWhiteSpace(lineDesc))
                        {
                            lineDesc = resolvedAccName;
                        }

                        DateTime? resolvedChequeDate = d.ChequeDate;
                        if (resolvedChequeDate.HasValue && resolvedChequeDate.Value.Year <= 1950)
                        {
                            resolvedChequeDate = null;
                        }

                        return new VoucherEntryDetailVM
                        {
                            AutoId = d.AutoId,
                            VoucherEntryDetailsCodeNo = d.VoucherEntryDetailsCodeNo,
                            VoucherEntryCodeNo = d.VoucherEntryCodeNo,
                            AccCode = d.AccCode,
                            AccName = resolvedAccName,
                            AccountPath = accInfo.Hierarchy,
                            TrType = d.TrType,
                            Description = lineDesc ?? string.Empty,
                            DebitAmount = d.DebitAmount ?? 0m,
                            CreditAmount = d.CreditAmount ?? 0m,
                            ChequeNo = d.ChequeNo,
                            ChequeDate = resolvedChequeDate,
                            BankName = d.BankName,
                            Branch = d.Branch,
                            IsCash = cashCodes.Contains(d.AccCode),
                            IsBank = bankCodes.Contains(d.AccCode)
                        };
                    }).ToList()
                };

                res.Success = true;
                res.Data = vm;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = ex.Message;
            }

            return res;
        }

        public async Task<CommonReturnViewModel> GetByVoucherNoAsync(string voucherNo)
        {
            return await GetByIdAsync(voucherNo);
        }

        public async Task<CommonReturnViewModel> GetVoucherPrintAsync(string voucherEntryCodeNo)
        {
            return await GetByIdAsync(voucherEntryCodeNo);
        }
        #endregion

        #region Save (Add or Update)
        public async Task<CommonReturnViewModel> SaveAsync(VoucherEntryVM model, int? userId = null, string? ip = null, string? mac = null)
        {
            var res = new CommonReturnViewModel();

            try
            {
                if (string.IsNullOrWhiteSpace(model.VoucherType_Code))
                {
                    res.Success = false;
                    res.Message = "Please select a Voucher Type.";
                    return res;
                }

                if (string.IsNullOrWhiteSpace(model.Narration))
                {
                    res.Success = false;
                    res.Message = "Narration is required.";
                    return res;
                }

                if (model.Details != null)
                {
                    for (int i = 0; i < model.Details.Count; i++)
                    {
                        var d = model.Details[i];
                        decimal dr = d.DebitAmount ?? 0m;
                        decimal cr = d.CreditAmount ?? 0m;
                        if ((dr > 0 || cr > 0) && string.IsNullOrWhiteSpace(d.AccCode))
                        {
                            res.Success = false;
                            res.Message = $"Please select an Account Head for Line {i + 1}.";
                            return res;
                        }
                    }
                }

                var validLines = model.Details?
                    .Where(x => !string.IsNullOrWhiteSpace(x.AccCode) && ((x.DebitAmount ?? 0) > 0 || (x.CreditAmount ?? 0) > 0))
                    .ToList() ?? new List<VoucherEntryDetailVM>();

                if (validLines.Count < 2)
                {
                    res.Success = false;
                    res.Message = "A voucher requires at least two transaction lines.";
                    return res;
                }

                decimal totalDebit = Math.Round(validLines.Sum(x => x.DebitAmount ?? 0m), 2);
                decimal totalCredit = Math.Round(validLines.Sum(x => x.CreditAmount ?? 0m), 2);

                if (totalDebit <= 0m)
                {
                    res.Success = false;
                    res.Message = "Total Debit and Credit amount must be greater than zero.";
                    return res;
                }

                if (totalDebit != totalCredit)
                {
                    res.Success = false;
                    res.Message = $"Debit (৳{totalDebit:N2}) and Credit (৳{totalCredit:N2}) must be equal.";
                    return res;
                }

                var cashCodes = await GetCashAccountCodesAsync();
                var bankCodes = await GetBankAccountCodesAsync();
                var accountDict = await GetAccountDictAsync();

                Func<string?, bool> isBankAcc = code =>
                {
                    if (string.IsNullOrWhiteSpace(code)) return false;
                    code = code.Trim();
                    if (bankCodes.Contains(code)) return true;
                    if (accountDict.TryGetValue(code, out var info))
                    {
                        return info.Hierarchy.Contains("Bank", StringComparison.OrdinalIgnoreCase) ||
                               info.Name.Contains("Bank", StringComparison.OrdinalIgnoreCase) ||
                               info.Name.Contains("DBBL", StringComparison.OrdinalIgnoreCase);
                    }
                    return false;
                };

                Func<string?, bool> isCashAcc = code =>
                {
                    if (string.IsNullOrWhiteSpace(code)) return false;
                    code = code.Trim();
                    if (cashCodes.Contains(code)) return true;
                    if (accountDict.TryGetValue(code, out var info))
                    {
                        return info.Hierarchy.Contains("Cash", StringComparison.OrdinalIgnoreCase) ||
                               info.Name.Contains("Cash", StringComparison.OrdinalIgnoreCase);
                    }
                    return false;
                };

                bool hasBankDr = validLines.Any(x => isBankAcc(x.AccCode) && (x.DebitAmount ?? 0) > 0);
                bool hasBankCr = validLines.Any(x => isBankAcc(x.AccCode) && (x.CreditAmount ?? 0) > 0);
                bool hasCashDr = validLines.Any(x => isCashAcc(x.AccCode) && (x.DebitAmount ?? 0) > 0);
                bool hasCashCr = validLines.Any(x => isCashAcc(x.AccCode) && (x.CreditAmount ?? 0) > 0);
                bool anyCashBank = validLines.Any(x => isCashAcc(x.AccCode) || isBankAcc(x.AccCode));
                bool allCashBank = validLines.All(x => isCashAcc(x.AccCode) || isBankAcc(x.AccCode));

                var vType = await _context.AccVoucherTypes
                    .FirstOrDefaultAsync(t => t.VoucherTypeCode == model.VoucherType_Code || t.VoucherTypeName == model.VoucherType_Code || t.Prefix == model.VoucherType_Code);

                string dbTypeCode = vType?.VoucherTypeCode ?? model.VoucherType_Code;
                string typeShort = (vType?.VoucherTypeName ?? vType?.Prefix ?? model.VoucherType_Code).ToUpper();

                switch (typeShort)
                {
                    case "BRV":
                        if (!hasBankDr)
                        {
                            res.Success = false;
                            res.Message = "Bank Receipt Voucher (BRV) requires a Bank account on the Debit side.";
                            return res;
                        }
                        break;
                    case "BPV":
                        if (!hasBankCr)
                        {
                            res.Success = false;
                            res.Message = "Bank Payment Voucher (BPV) requires a Bank account on the Credit side.";
                            return res;
                        }
                        break;
                    case "CRV":
                        if (!hasCashDr)
                        {
                            res.Success = false;
                            res.Message = "Cash Receipt Voucher (CRV) requires a Cash account on the Debit side.";
                            return res;
                        }
                        break;
                    case "CPV":
                        if (!hasCashCr)
                        {
                            res.Success = false;
                            res.Message = "Cash Payment Voucher (CPV) requires a Cash account on the Credit side.";
                            return res;
                        }
                        break;
                    case "CV":
                        if (!allCashBank)
                        {
                            res.Success = false;
                            res.Message = "Contra Voucher (CV) can only contain Cash and Bank accounts.";
                            return res;
                        }
                        break;
                    case "JV":
                        if (anyCashBank)
                        {
                            res.Success = false;
                            res.Message = "Journal Voucher (JV) cannot contain Cash or Bank accounts.";
                            return res;
                        }
                        break;
                }

                using var transaction = await _context.Database.BeginTransactionAsync();

                var existing = !string.IsNullOrWhiteSpace(model.VoucherEntryCodeNo)
                    ? await _context.AccVoucherEntries
                        .FirstOrDefaultAsync(x => x.VoucherEntryCodeNo == model.VoucherEntryCodeNo || x.VoucherNo == model.VoucherNo)
                    : (!string.IsNullOrWhiteSpace(model.VoucherNo)
                        ? await _context.AccVoucherEntries
                            .FirstOrDefaultAsync(x => x.VoucherNo == model.VoucherNo)
                        : null);

                if (existing != null)
                {
                    existing.VoucherDate = model.VoucherDate.Date;
                    existing.PeriodCodeNo = model.VoucherDate.Month.ToString("D2");
                    existing.Narration = model.Narration.Trim();
                    existing.Reference = model.Reference;
                    existing.InvoiceNo = !string.IsNullOrWhiteSpace(model.InvoiceNo) ? model.InvoiceNo : model.Reference;
                    if (!string.IsNullOrWhiteSpace(model.JobNo)) existing.JobNo = model.JobNo;
                    if (!string.IsNullOrWhiteSpace(model.IsChecked)) existing.IsChecked = model.IsChecked;
                    existing.BranchCode = model.BranchCode;
                    existing.CompanyCode = model.CompanyCode ?? model.Main_CompanyCode ?? "1";
                    existing.MainCompanyCode = model.Main_CompanyCode ?? model.CompanyCode ?? "1";
                    existing.FinancialYear = model.FinancialYear ?? GetFinancialYear(model.VoucherDate);
                    if (existing.IsApproved != "Posted" && existing.IsApproved != "Y" && existing.IsApproved != "Approved")
                    {
                        existing.IsApproved = "Pending Approval";
                    }
                    if (!string.IsNullOrWhiteSpace(model.EmployeeId))
                    {
                        existing.UserInfoEmployeeId = model.EmployeeId;
                    }
                    existing.ModifyDate = DateTime.Now;
                    existing.Luser = userId?.ToString();
                    existing.Lip = ip;
                    existing.Lmac = mac;

                    await _context.AccVoucherEntryDetails
                        .Where(x => x.VoucherEntryCodeNo == existing.VoucherEntryCodeNo)
                        .ExecuteDeleteAsync();

                    var detailsToAdd = new List<AccVoucherEntryDetail>();
                    int lineIdx = 1;
                    foreach (var line in validLines)
                    {
                        decimal dr = line.DebitAmount ?? 0m;
                        decimal cr = line.CreditAmount ?? 0m;
                        string trType = dr > 0 ? "Dr" : "Cr";

                        string desc = !string.IsNullOrWhiteSpace(line.Description)
                            ? line.Description.Trim()
                            : (accountDict.TryGetValue(line.AccCode ?? "", out var acc) ? acc.Name : model.Narration.Trim());
                        if (desc.Length > 200) desc = desc.Substring(0, 200);

                        string? chqNo = line.ChequeNo?.Trim();
                        if (chqNo != null && chqNo.Length > 100) chqNo = chqNo.Substring(0, 100);

                        string? bankName = line.BankName?.Trim();
                        if (bankName != null && bankName.Length > 100) bankName = bankName.Substring(0, 100);

                        string? branch = line.Branch?.Trim();
                        if (branch != null && branch.Length > 100) branch = branch.Substring(0, 100);

                        detailsToAdd.Add(new AccVoucherEntryDetail
                        {
                            VoucherEntryDetailsCodeNo = $"{existing.VoucherEntryCodeNo}-{lineIdx:D3}",
                            VoucherEntryCodeNo = existing.VoucherEntryCodeNo,
                            AccCode = line.AccCode,
                            TrType = trType,
                            Description = desc,
                            DebitAmount = dr,
                            CreditAmount = cr,
                            ChequeNo = chqNo,
                            ChequeDate = line.ChequeDate,
                            BankName = bankName,
                            Branch = branch,
                            IsActive = "Y",
                            Luser = userId?.ToString(),
                            Ldate = DateTime.Now,
                            Lip = ip,
                            Lmac = mac
                        });
                        lineIdx++;
                    }
                    _context.AccVoucherEntryDetails.AddRange(detailsToAdd);

                    if (!string.IsNullOrWhiteSpace(model.InvoiceNo))
                    {
                        var existPay = await _context.Acc_VoucherInvoicePaymentReceived
                            .FirstOrDefaultAsync(p => p.VoucherNo == existing.VoucherNo);
                        if (existPay != null)
                        {
                            existPay.InvoiceNo = model.InvoiceNo;
                            existPay.Amount = totalDebit;
                            existPay.ModifyDate = DateTime.Now;
                            existPay.Luser = userId?.ToString();
                            existPay.Lip = ip;
                            existPay.Lmac = mac;
                        }
                        else
                        {
                            _context.Acc_VoucherInvoicePaymentReceived.Add(new Acc_VoucherInvoicePaymentReceived
                            {
                                VoucherNo = existing.VoucherNo,
                                InvoiceNo = model.InvoiceNo,
                                Amount = totalDebit,
                                IsActive = "Y",
                                LUser = userId?.ToString(),
                                LDate = DateTime.Now,
                                LIP = ip,
                                LMAC = mac
                            });
                        }
                    }

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    InvalidateSummaryCache();

                    res.Success = true;
                    res.Message = $"Voucher {existing.VoucherNo} updated successfully.";
                    res.Data = existing.VoucherNo;
                }
                else
                {
                    string fy = model.FinancialYear ?? GetFinancialYear(model.VoucherDate);
                    string voucherNo = await GetNextVoucherNoAsync(model.VoucherType_Code, fy);
                    string voucherCodeNo = await GetNextVoucherCodeNoAsync(fy);

                    var newVoucher = new AccVoucherEntry
                    {
                        VoucherEntryCodeNo = voucherCodeNo,
                        VoucherNo = voucherNo,
                        VoucherTypeCode = dbTypeCode,
                        VoucherDate = model.VoucherDate.Date,
                        CostCenterCodeNo = "0",
                        PeriodCodeNo = model.VoucherDate.Month.ToString("D2"),
                        FinancialYear = fy,
                        Narration = model.Narration.Trim(),
                        Reference = model.Reference,
                        InvoiceNo = !string.IsNullOrWhiteSpace(model.InvoiceNo) ? model.InvoiceNo : model.Reference,
                        JobNo = model.JobNo,
                        IsChecked = !string.IsNullOrWhiteSpace(model.IsChecked) ? model.IsChecked : "N",
                        BranchCode = model.BranchCode ?? "1",
                        CompanyCode = model.CompanyCode ?? model.Main_CompanyCode ?? "1",
                        MainCompanyCode = model.Main_CompanyCode ?? model.CompanyCode ?? "1",
                        UserInfoEmployeeId = model.EmployeeId ?? userId?.ToString(),
                        IsApproved = !string.IsNullOrWhiteSpace(model.IsApproved) ? model.IsApproved : "Pending Approval",
                        IsActive = "Y",
                        Luser = userId?.ToString(),
                        Ldate = DateTime.Now,
                        Lip = ip,
                        Lmac = mac
                    };

                    _context.AccVoucherEntries.Add(newVoucher);

                    var newDetailsToAdd = new List<AccVoucherEntryDetail>();
                    int lineIdx = 1;
                    foreach (var line in validLines)
                    {
                        decimal dr = line.DebitAmount ?? 0m;
                        decimal cr = line.CreditAmount ?? 0m;
                        string trType = dr > 0 ? "Dr" : "Cr";

                        string desc = !string.IsNullOrWhiteSpace(line.Description)
                            ? line.Description.Trim()
                            : (accountDict.TryGetValue(line.AccCode ?? "", out var acc) ? acc.Name : model.Narration.Trim());
                        if (desc.Length > 200) desc = desc.Substring(0, 200);

                        string? chqNo = line.ChequeNo?.Trim();
                        if (chqNo != null && chqNo.Length > 100) chqNo = chqNo.Substring(0, 100);

                        string? bankName = line.BankName?.Trim();
                        if (bankName != null && bankName.Length > 100) bankName = bankName.Substring(0, 100);

                        string? branch = line.Branch?.Trim();
                        if (branch != null && branch.Length > 100) branch = branch.Substring(0, 100);

                        newDetailsToAdd.Add(new AccVoucherEntryDetail
                        {
                            VoucherEntryDetailsCodeNo = $"{voucherCodeNo}-{lineIdx:D3}",
                            VoucherEntryCodeNo = voucherCodeNo,
                            AccCode = line.AccCode,
                            TrType = trType,
                            Description = desc,
                            DebitAmount = dr,
                            CreditAmount = cr,
                            ChequeNo = chqNo,
                            ChequeDate = line.ChequeDate,
                            BankName = bankName,
                            Branch = branch,
                            IsActive = "Y",
                            Luser = userId?.ToString(),
                            Ldate = DateTime.Now,
                            Lip = ip,
                            Lmac = mac
                        });
                        lineIdx++;
                    }
                    _context.AccVoucherEntryDetails.AddRange(newDetailsToAdd);

                    if (!string.IsNullOrWhiteSpace(model.InvoiceNo))
                    {
                        _context.Acc_VoucherInvoicePaymentReceived.Add(new Acc_VoucherInvoicePaymentReceived
                        {
                            VoucherNo = voucherNo,
                            InvoiceNo = model.InvoiceNo,
                            Amount = totalDebit,
                            IsActive = "Y",
                            LUser = userId?.ToString(),
                            LDate = DateTime.Now,
                            LIP = ip,
                            LMAC = mac
                        });
                    }

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    InvalidateSummaryCache();

                    res.Success = true;
                    res.Message = $"Voucher {voucherNo} created successfully.";
                    res.Data = voucherNo;
                }
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = ex.InnerException != null ? $"{ex.Message} ({ex.InnerException.Message})" : ex.Message;
            }

            return res;
        }
        #endregion

        #region Post / Approve Voucher
        public async Task<CommonReturnViewModel> PostAsync(string voucherEntryCodeNo, int? userId = null)
        {
            var res = new CommonReturnViewModel();
            if (string.IsNullOrWhiteSpace(voucherEntryCodeNo))
            {
                res.Success = false;
                res.Message = "Invalid voucher ID.";
                return res;
            }

            try
            {
                var voucher = await _context.AccVoucherEntries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.VoucherEntryCodeNo == voucherEntryCodeNo || x.VoucherNo == voucherEntryCodeNo);

                if (voucher == null)
                {
                    res.Success = false;
                    res.Message = "Voucher not found.";
                    return res;
                }

                const string sql = @"
                    UPDATE Acc_VoucherEntry 
                    SET IsApproved = 'Posted', 
                        ApprovedBy = @user, 
                        ApprovedDate = GETDATE(), 
                        ModifyDate = GETDATE() 
                    WHERE VoucherEntryCodeNo = @vCode OR VoucherNo = @vNo;
                ";

                if (_dbConnection.State != ConnectionState.Open)
                {
                    _dbConnection.Open();
                }

                await _dbConnection.ExecuteAsync(sql, new
                {
                    user = userId?.ToString(),
                    vCode = voucher.VoucherEntryCodeNo,
                    vNo = voucher.VoucherNo
                });

                InvalidateSummaryCache();

                res.Success = true;
                res.Message = $"Voucher {voucher.VoucherNo} approved and posted.";
                res.Data = voucher.VoucherNo;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = ex.InnerException != null ? $"{ex.Message} ({ex.InnerException.Message})" : ex.Message;
            }

            return res;
        }
        #endregion

        #region Delete Voucher (Soft Delete with Dependency Check & DeleteHistory)
        public async Task<CommonReturnViewModel> DeleteAsync(string voucherEntryCodeNo, DeleteHistoryViewModel? model = null, int? userId = null)
        {
            var res = new CommonReturnViewModel();
            if (string.IsNullOrWhiteSpace(voucherEntryCodeNo))
            {
                res.Success = false;
                res.Message = "Invalid voucher ID.";
                return res;
            }

            try
            {
                var voucher = await _context.AccVoucherEntries
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.VoucherEntryCodeNo == voucherEntryCodeNo || x.VoucherNo == voucherEntryCodeNo);

                if (voucher == null)
                {
                    res.Success = false;
                    res.Message = "Voucher not found.";
                    return res;
                }

                string vNo = voucher.VoucherNo;
                string vCode = voucher.VoucherEntryCodeNo;

                // 1. Check if voucher is approved/posted
                if (string.Equals(voucher.IsApproved?.Trim(), "Y", StringComparison.OrdinalIgnoreCase))
                {
                    res.Success = false;
                    res.Message = $"Voucher {vNo} is already approved/posted and cannot be deleted.";
                    return res;
                }

                // 2. Reference Dependency Check (ignore voucher's own children: Details, InvoicePayment, and fast view)
                var alternateColumn = new List<string> { "VoucherNo", "VoucherEntryCodeNo" };
                var ignoreTables = new List<string> 
                { 
                    "Acc_VoucherEntryDetails", 
                    "Acc_VoucherEntryDetailsTemp", 
                    "Acc_VoucherInvoicePaymentReceived", 
                    "vw_Acc_VoucherSummary_Fast" 
                };
                var dependencyCheck = await _deleteHistoryService.CheckDependenciesAsync(
                    "Acc_VoucherEntry",
                    "VoucherEntryCodeNo",
                    new List<string> { vCode, vNo },
                    alternateColumn,
                    ignoreTables
                );

                if (!dependencyCheck.CanDelete)
                {
                    res.Success = false;
                    res.Message = dependencyCheck.Message ?? $"Voucher {vNo} cannot be deleted because it is referenced in other records.";
                    return res;
                }

                // 3. Step 1: Retrieve details, soft-delete them first, and log into DeleteHistory
                var details = await _context.AccVoucherEntryDetails
                    .AsNoTracking()
                    .Where(x => x.VoucherEntryCodeNo == vCode && x.IsActive != "0")
                    .ToListAsync();

                // Retrieve linked invoice payments if any to also log into DeleteHistory
                var invoicePayments = await _context.AccVoucherInvoicePaymentReceiveds
                    .AsNoTracking()
                    .Where(x => x.VoucherNo == vNo && x.IsActive != "0")
                    .ToListAsync();

                if (_dbConnection.State != ConnectionState.Open)
                {
                    _dbConnection.Open();
                }

                // Delete details first
                const string sqlDeleteDetails = @"
                    UPDATE Acc_VoucherEntryDetails 
                    SET IsActive = '0', ModifyDate = GETDATE() 
                    WHERE VoucherEntryCodeNo = @vCode;
                ";
                await _dbConnection.ExecuteAsync(sqlDeleteDetails, new { vCode });

                // Save details to DeleteHistory
                if (model != null && details.Any())
                {
                    var detailsModel = new DeleteHistoryViewModel
                    {
                        CompanyCode = model.CompanyCode,
                        tableName = "Acc_VoucherEntryDetails",
                        Luser = model.Luser,
                        Lip = model.Lip,
                        Lmac = model.Lmac,
                        Ldate = model.Ldate,
                        ModifyDate = model.ModifyDate,
                        UserInfoEmployeeId = model.UserInfoEmployeeId,
                        UserCompany = model.UserCompany
                    };
                    await _deleteHistoryService.LogDeletedRecordsAsync(details, detailsModel);
                }

                // 4. Step 2: Delete linked invoice payments and save into DeleteHistory
                if (invoicePayments.Any())
                {
                    const string sqlDeleteInvoicePayments = @"
                        UPDATE Acc_VoucherInvoicePaymentReceived 
                        SET IsActive = '0', ModifyDate = GETDATE() 
                        WHERE VoucherNo = @vNo;
                    ";
                    await _dbConnection.ExecuteAsync(sqlDeleteInvoicePayments, new { vNo });

                    if (model != null)
                    {
                        var invModel = new DeleteHistoryViewModel
                        {
                            CompanyCode = model.CompanyCode,
                            tableName = "Acc_VoucherInvoicePaymentReceived",
                            Luser = model.Luser,
                            Lip = model.Lip,
                            Lmac = model.Lmac,
                            Ldate = model.Ldate,
                            ModifyDate = model.ModifyDate,
                            UserInfoEmployeeId = model.UserInfoEmployeeId,
                            UserCompany = model.UserCompany
                        };
                        await _deleteHistoryService.LogDeletedRecordsAsync(invoicePayments, invModel);
                    }
                }

                // 5. Step 3: Delete master voucher, then log voucher into DeleteHistory
                const string sqlDeleteMaster = @"
                    UPDATE Acc_VoucherEntry 
                    SET IsActive = '0', ModifyDate = GETDATE() 
                    WHERE VoucherEntryCodeNo = @vCode OR VoucherNo = @vNo;
                ";
                await _dbConnection.ExecuteAsync(sqlDeleteMaster, new { vCode, vNo });
                InvalidateSummaryCache();

                // Save master voucher to DeleteHistory
                if (model != null)
                {
                    var masterModel = new DeleteHistoryViewModel
                    {
                        CompanyCode = model.CompanyCode,
                        tableName = "Acc_VoucherEntry",
                        Luser = model.Luser,
                        Lip = model.Lip,
                        Lmac = model.Lmac,
                        Ldate = model.Ldate,
                        ModifyDate = model.ModifyDate,
                        UserInfoEmployeeId = model.UserInfoEmployeeId,
                        UserCompany = model.UserCompany
                    };
                    await _deleteHistoryService.LogDeletedRecordsAsync(new List<AccVoucherEntry> { voucher }, masterModel);
                }

                res.Success = true;
                res.Message = $"Voucher {vNo} deleted successfully.";
                res.Data = vNo;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = ex.InnerException != null ? $"{ex.Message} ({ex.InnerException.Message})" : ex.Message;
            }

            return res;
        }

        public async Task<CommonReturnViewModel> BulkDeleteAsync(List<string> ids, DeleteHistoryViewModel? model = null, int? userId = null)
        {
            var res = new CommonReturnViewModel();
            if (ids == null || !ids.Any())
            {
                res.Success = false;
                res.Message = "No vouchers selected for deletion.";
                return res;
            }

            int successCount = 0;
            var errors = new List<string>();

            foreach (var id in ids)
            {
                var delRes = await DeleteAsync(id, model, userId);
                if (delRes.Success)
                {
                    successCount++;
                }
                else
                {
                    errors.Add(delRes.Message);
                }
            }

            res.Success = successCount > 0;
            res.Message = errors.Any() && successCount == 0
                ? string.Join("; ", errors)
                : $"{successCount} of {ids.Count} vouchers deleted." + (errors.Any() ? $" (Errors: {string.Join("; ", errors)})" : "");
            return res;
        }
        #endregion

        #region Dropdowns
        public async Task<VoucherDropdownsVM> GetDropdownsAsync()
        {
            var cacheKey = "VoucherEntry_DropdownsVM_v3";
            if (_memoryCache.TryGetValue(cacheKey, out VoucherDropdownsVM? cached) && cached != null)
            {
                return cached;
            }

            var vm = new VoucherDropdownsVM();
            try
            {
                vm.Companies = await _context.CoreCompanies
                    .OrderBy(x => x.CompanyName)
                    .Select(x => new VoucherDropdownItemVM
                    {
                        Id = 1,
                        Code = x.CompanyCode,
                        Name = x.CompanyName
                    })
                    .ToListAsync();

                vm.Branches = await _context.CoreBranches
                    .OrderBy(x => x.BranchName)
                    .Select(x => new VoucherDropdownItemVM
                    {
                        Id = (int)x.AutoId,
                        Code = x.BranchCode,
                        Name = x.BranchName
                    })
                    .ToListAsync();

                vm.FinancialYears = await _context.AccFinancialYears
                    .OrderByDescending(x => x.FinancialCodeNo)
                    .Select(x => new VoucherDropdownStringItemVM
                    {
                        Code = x.FinancialCodeNo,
                        Name = x.Name
                    })
                    .ToListAsync();

                var dbTypes = await _context.AccVoucherTypes
                    .OrderBy(x => x.VoucherTypeCode)
                    .Select(x => new VoucherTypeDropdownVM
                    {
                        Code = x.VoucherTypeCode,
                        TypeName = x.VoucherTypeName,
                        Name = x.Description,
                        Prefix = x.Prefix
                    })
                    .ToListAsync();

                if (dbTypes.Any())
                {
                    vm.VoucherTypes = dbTypes;
                }
                else
                {
                    vm.VoucherTypes = new List<VoucherTypeDropdownVM>
                    {
                        new VoucherTypeDropdownVM { Code = "1", TypeName = "BRV", Name = "Bank Receipt Voucher", Prefix = "BRV" },
                        new VoucherTypeDropdownVM { Code = "2", TypeName = "BPV", Name = "Bank Payment Voucher", Prefix = "BPV" },
                        new VoucherTypeDropdownVM { Code = "3", TypeName = "CRV", Name = "Cash Receipt Voucher", Prefix = "CRV" },
                        new VoucherTypeDropdownVM { Code = "4", TypeName = "CPV", Name = "Cash Payment Voucher", Prefix = "CPV" },
                        new VoucherTypeDropdownVM { Code = "5", TypeName = "JV", Name = "Journal Voucher", Prefix = "JV" },
                        new VoucherTypeDropdownVM { Code = "6", TypeName = "CV", Name = "Contra Voucher", Prefix = "CV" }
                    };
                }

                var cashCodes = await GetCashAccountCodesAsync();
                var bankCodes = await GetBankAccountCodesAsync();

                var groups = await _context.AccGroupLedgers.AsNoTracking().ToDictionaryAsync(x => x.GroupLedgerCodeNo, x => x.GroupLedgerName);
                var controls = await _context.AccControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.ControlLedgerCodeNo, x => x.ControlLedgerName);
                var subControls = await _context.AccSubControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubControlLedgerCodeNo, x => x.SubControlLedgerName);
                var (customers, expenseHeads, bankAccounts, suppliers) = await GetMasterResolutionDictsAsync();

                var subSubs = await _context.AccSubsidiaryLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubsidiaryLedgerCodeNo, x => x.SubsidiaryLedgerName);

                var gls = await _context.AccGeneralLedgers
                    .Where(gl => gl.IsActive == null || gl.IsActive != "0")
                    .OrderBy(gl => gl.GeneralLedgerCodeNo)
                    .AsNoTracking()
                    .ToListAsync();

                vm.AccountHeads = gls.Select(gl =>
                {
                    string grpName = gl.GroupLedgerCodeNo != null && groups.TryGetValue(gl.GroupLedgerCodeNo, out var gn) ? gn : "";
                    string ctlName = gl.ControlLedgerCodeNo != null && controls.TryGetValue(gl.ControlLedgerCodeNo, out var cn) ? cn : "";
                    string sctlName = gl.SubControlLedgerCodeNo != null && subControls.TryGetValue(gl.SubControlLedgerCodeNo, out var scn) ? scn : "";
                    string ssName = gl.SubsidiaryLedgerCodeNo != null && subSubs.TryGetValue(gl.SubsidiaryLedgerCodeNo, out var ssn) ? ssn : "";

                    string resolvedName = ResolveAccountDisplayName(gl.GeneralLedgerName, gl.GeneralLedgerCodeNo, customers, expenseHeads, bankAccounts, suppliers);

                    var parts = new List<string>();
                    var p1 = FormatLayer(gl.GroupLedgerCodeNo, grpName);
                    if (!string.IsNullOrEmpty(p1)) parts.Add(p1);

                    var p2 = FormatLayer(gl.ControlLedgerCodeNo, ctlName);
                    if (!string.IsNullOrEmpty(p2)) parts.Add(p2);

                    var p3 = FormatLayer(gl.SubControlLedgerCodeNo, sctlName);
                    if (!string.IsNullOrEmpty(p3)) parts.Add(p3);

                    var p4 = FormatLayer(gl.SubsidiaryLedgerCodeNo, ssName);
                    if (!string.IsNullOrEmpty(p4)) parts.Add(p4);

                    string hierarchyPath = string.Join(" > ", parts);

                    return new VoucherAccountHeadDropdownVM
                    {
                        Code = gl.GeneralLedgerCodeNo,
                        Name = resolvedName,
                        GroupName = $"{grpName} - {ctlName}",
                        HierarchyPath = hierarchyPath,
                        DefaultTrType = (gl.GroupLedgerCodeNo == "1" || gl.GroupLedgerCodeNo == "4") ? "Dr" : "Cr",
                        SubsidiaryLedgerCodeNo = gl.SubsidiaryLedgerCodeNo ?? string.Empty,
                        IsCash = cashCodes.Contains(gl.GeneralLedgerCodeNo) ||
                                 (gl.SubsidiaryLedgerCodeNo == "10200400001" || gl.SubsidiaryLedgerCodeNo == "10200400002" || gl.SubsidiaryLedgerCodeNo == "10200200001") ||
                                 (resolvedName.Contains("Cash")),
                        IsBank = bankCodes.Contains(gl.GeneralLedgerCodeNo) ||
                                 (gl.SubsidiaryLedgerCodeNo == "10200400003" || gl.SubsidiaryLedgerCodeNo == "10200400004" || gl.SubsidiaryLedgerCodeNo == "10200200002") ||
                                 (resolvedName.Contains("Bank")) ||
                                 (resolvedName.Contains("DBBL")) ||
                                 (resolvedName.Contains("FDR"))
                    };
                }).ToList();

                _memoryCache.Set(cacheKey, vm, TimeSpan.FromMinutes(30));
            }
            catch { }

            return vm;
        }
        #endregion

        #region Next Voucher No & Code
        public async Task<string> GetNextVoucherNoAsync(string voucherTypeCode, string? financialYear = null)
        {
            try
            {
                string type = string.IsNullOrWhiteSpace(voucherTypeCode) ? "1" : voucherTypeCode.Trim();
                string year = "2026";
                if (!string.IsNullOrWhiteSpace(financialYear) && financialYear.Length >= 4)
                {
                    year = financialYear.Substring(0, 4);
                }
                else
                {
                    year = DateTime.Today.Year.ToString();
                }

                var vType = await _context.AccVoucherTypes
                    .FirstOrDefaultAsync(t => t.VoucherTypeCode == type || t.VoucherTypeName == type || t.Prefix == type);

                string prefix = (!string.IsNullOrWhiteSpace(vType?.Prefix))
                    ? vType.Prefix
                    : (!string.IsNullOrWhiteSpace(vType?.VoucherTypeName) ? vType.VoucherTypeName : type);

                int padding = (vType != null && vType.Padding > 1) ? (int)vType.Padding : 6;
                int startNum = (vType != null && vType.StartingNumber > 0) ? (int)vType.StartingNumber : 1;

                string pattern = $"{prefix}-{year}-%";
                var lastNo = await _context.AccVoucherEntries
                    .Where(x => EF.Functions.Like(x.VoucherNo, pattern))
                    .OrderByDescending(x => x.VoucherNo)
                    .Select(x => x.VoucherNo)
                    .FirstOrDefaultAsync();

                int nextSeq = startNum;
                if (!string.IsNullOrWhiteSpace(lastNo))
                {
                    var parts = lastNo.Split('-');
                    if (parts.Length >= 3 && int.TryParse(parts[2], out int seq))
                    {
                        nextSeq = Math.Max(startNum, seq + 1);
                    }
                }

                return $"{prefix}-{year}-{nextSeq.ToString(new string('0', padding))}";
            }
            catch
            {
                return $"{voucherTypeCode}-{DateTime.Today.Year}-000001";
            }
        }

        private async Task<string> GetNextVoucherCodeNoAsync(string? financialYear = null)
        {
            string year = "2026";
            if (!string.IsNullOrWhiteSpace(financialYear) && financialYear.Length >= 4)
            {
                year = financialYear.Substring(0, 4);
            }
            else
            {
                year = DateTime.Today.Year.ToString();
            }

            string pattern = $"VCH-{year}-%";
            var lastCode = await _context.AccVoucherEntries
                .Where(x => EF.Functions.Like(x.VoucherEntryCodeNo, pattern))
                .OrderByDescending(x => x.VoucherEntryCodeNo)
                .Select(x => x.VoucherEntryCodeNo)
                .FirstOrDefaultAsync();

            int nextSeq = 1;
            if (!string.IsNullOrWhiteSpace(lastCode))
            {
                var parts = lastCode.Split('-');
                if (parts.Length >= 3 && int.TryParse(parts[2], out int seq))
                {
                    nextSeq = seq + 1;
                }
            }

            return $"VCH-{year}-{nextSeq:D6}";
        }
        #endregion

        #region GetUserFullNameAsync
        public async Task<string> GetUserFullNameAsync(string? userId, string? userName)
        {
            if (string.IsNullOrWhiteSpace(userId) && string.IsNullOrWhiteSpace(userName))
                return string.Empty;

            string cacheKey = $"UserFullName_{userId}_{userName}";
            if (_memoryCache.TryGetValue(cacheKey, out string? cachedName) && cachedName != null)
            {
                return cachedName;
            }

            try
            {
                const string query1 = @"
SELECT TOP 1
    COALESCE(
        NULLIF(RTRIM(LTRIM(ISNULL(e.FirstName, '') + ' ' + ISNULL(e.LastName, ''))), ''),
        NULLIF(RTRIM(LTRIM(ISNULL(u.FirstName, '') + ' ' + ISNULL(u.LastName, ''))), ''),
        NULLIF(RTRIM(LTRIM(u.Username)), '')
    ) AS ResolvedFullName
FROM Core_UserInfo u
LEFT JOIN HRM_Employee e ON e.EmployeeID = u.EmployeeID
WHERE (@UserId IS NOT NULL AND CAST(u.ID AS VARCHAR(50)) = @UserId)
   OR (@UserName IS NOT NULL AND (u.Username = @UserName OR u.OffEmail = @UserName OR u.PerEmail = @UserName));
";
                var name = await _dbConnection.QueryFirstOrDefaultAsync<string>(query1, new { UserId = userId, UserName = userName });
                if (!string.IsNullOrWhiteSpace(name))
                {
                    var trimmed = name.Trim();
                    _memoryCache.Set(cacheKey, trimmed, TimeSpan.FromHours(1));
                    return trimmed;
                }

                const string query2 = @"
SELECT TOP 1
    COALESCE(
        NULLIF(RTRIM(LTRIM(ISNULL(e.FirstName, '') + ' ' + ISNULL(e.LastName, ''))), ''),
        NULLIF(RTRIM(LTRIM(u.FullName)), ''),
        NULLIF(RTRIM(LTRIM(u.UserName)), '')
    ) AS ResolvedFullName
FROM AspNetUsers u
LEFT JOIN HRM_Employee e ON e.EmployeeID = u.EmployeeId
WHERE (@UserId IS NOT NULL AND u.Id = @UserId)
   OR (@UserName IS NOT NULL AND (u.UserName = @UserName OR u.Email = @UserName));
";
                name = await _dbConnection.QueryFirstOrDefaultAsync<string>(query2, new { UserId = userId, UserName = userName });
                if (!string.IsNullOrWhiteSpace(name))
                {
                    var trimmed = name.Trim();
                    _memoryCache.Set(cacheKey, trimmed, TimeSpan.FromHours(1));
                    return trimmed;
                }
            }
            catch { }

            return userName ?? userId ?? string.Empty;
        }
        #endregion

        #region Helper Methods
        private async Task<(Dictionary<string, string> Customers, Dictionary<string, string> ExpenseHeads, Dictionary<string, string> BankAccounts, Dictionary<string, string> Suppliers)> GetMasterResolutionDictsAsync()
        {
            return await _memoryCache.GetOrCreateAsync("Voucher_MasterResolutionDicts_v2", async entry =>
            {
                entry.SlidingExpiration = TimeSpan.FromMinutes(30);

                var custList = await _context.SalesCustomers.AsNoTracking()
                    .Where(c => !string.IsNullOrEmpty(c.CustomerId)).ToListAsync();
                var custDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in custList)
                {
                    if (!string.IsNullOrWhiteSpace(c.CustomerId))
                        custDict[c.CustomerId.Trim()] = c.CustomerName != null ? c.CustomerName.Trim() : c.CustomerId.Trim();
                }

                var expList = await _context.CfDefExpenseHeads.AsNoTracking()
                    .Where(e => !string.IsNullOrEmpty(e.ExpenseHeadId)).ToListAsync();
                var expDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in expList)
                {
                    if (!string.IsNullOrWhiteSpace(e.ExpenseHeadId))
                        expDict[e.ExpenseHeadId.Trim()] = e.ExpenseHead != null ? e.ExpenseHead.Trim() : e.ExpenseHeadId.Trim();
                }

                var bankList = await _context.CoreBankAccountInformations.AsNoTracking()
                    .Where(b => !string.IsNullOrEmpty(b.AccountNo)).ToListAsync();
                var bankDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var b in bankList)
                {
                    if (!string.IsNullOrWhiteSpace(b.AccountNo))
                        bankDict[b.AccountNo.Trim()] = b.AccountName != null ? b.AccountName.Trim() : b.AccountNo.Trim();
                }

                var supList = await _context.RmgDefSuppliers.AsNoTracking()
                    .Where(s => !string.IsNullOrEmpty(s.SupplierId)).ToListAsync();
                var supDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var s in supList)
                {
                    if (!string.IsNullOrWhiteSpace(s.SupplierId))
                        supDict[s.SupplierId.Trim()] = s.SupplierName != null ? s.SupplierName.Trim() : s.SupplierId.Trim();
                }

                return (custDict, expDict, bankDict, supDict);
            });
        }

        private static string ResolveAccountDisplayName(
            string? rawName,
            string? code,
            Dictionary<string, string> customers,
            Dictionary<string, string> expenseHeads,
            Dictionary<string, string> bankAccounts,
            Dictionary<string, string> suppliers)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                rawName = code ?? string.Empty;
            }

            rawName = rawName.Trim();

            // Support both direct ID and parenthesized ID e.g. "Name (ID)" matching sp_GetChartOfAccountsReport
            string idToLookup = rawName;
            if (rawName.Contains("(") && rawName.EndsWith(")"))
            {
                int start = rawName.LastIndexOf('(');
                int end = rawName.LastIndexOf(')');
                if (start >= 0 && end > start)
                {
                    idToLookup = rawName.Substring(start + 1, end - start - 1).Trim();
                }
            }

            // 1. Customer
            if (customers.TryGetValue(idToLookup, out var custName) && !string.IsNullOrWhiteSpace(custName))
            {
                return $"{custName.Trim()} ({idToLookup})";
            }

            // 2. Bank Account
            if (bankAccounts.TryGetValue(idToLookup, out var bankName) && !string.IsNullOrWhiteSpace(bankName))
            {
                return $"{bankName.Trim()} ({idToLookup})";
            }

            // 3. Expense Head
            if (expenseHeads.TryGetValue(idToLookup, out var expHead) && !string.IsNullOrWhiteSpace(expHead))
            {
                return $"{expHead.Trim()} ({idToLookup})";
            }

            if (int.TryParse(idToLookup, out int expNum))
            {
                string padded = expNum.ToString("D3");
                if (expenseHeads.TryGetValue(padded, out var expHeadPadded) && !string.IsNullOrWhiteSpace(expHeadPadded))
                {
                    return $"{expHeadPadded.Trim()} ({padded})";
                }
                string unpadded = expNum.ToString();
                if (expenseHeads.TryGetValue(unpadded, out var expHeadUnpadded) && !string.IsNullOrWhiteSpace(expHeadUnpadded))
                {
                    return $"{expHeadUnpadded.Trim()} ({idToLookup})";
                }
            }

            // 4. Supplier (matches RMG_Def_Supplier in sp_GetChartOfAccountsReport)
            if (suppliers.TryGetValue(idToLookup, out var supName) && !string.IsNullOrWhiteSpace(supName))
            {
                return $"{supName.Trim()} ({idToLookup})";
            }

            return rawName;
        }

        private async Task<Dictionary<string, (string Name, string Hierarchy)>> GetAccountDictAsync()
        {
            return await _memoryCache.GetOrCreateAsync("Voucher_AccountDict_v2", async entry =>
            {
                entry.SlidingExpiration = TimeSpan.FromMinutes(30);

                var groups = await _context.AccGroupLedgers.AsNoTracking().ToDictionaryAsync(x => x.GroupLedgerCodeNo, x => x.GroupLedgerName);
                var controls = await _context.AccControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.ControlLedgerCodeNo, x => x.ControlLedgerName);
                var subControls = await _context.AccSubControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubControlLedgerCodeNo, x => x.SubControlLedgerName);
                var subSubs = await _context.AccSubsidiaryLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubsidiaryLedgerCodeNo, x => x.SubsidiaryLedgerName);

                var (customers, expenseHeads, bankAccounts, suppliers) = await GetMasterResolutionDictsAsync();

                var glList = await _context.AccGeneralLedgers
                    .AsNoTracking()
                    .ToListAsync();

                var accountDict = new Dictionary<string, (string Name, string Hierarchy)>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in glList)
                {
                    if (!string.IsNullOrWhiteSpace(g.GeneralLedgerCodeNo))
                    {
                        var key = g.GeneralLedgerCodeNo.Trim();
                        var resolvedName = ResolveAccountDisplayName(g.GeneralLedgerName, key, customers, expenseHeads, bankAccounts, suppliers);
                        var parts = new List<string>();
                        var p1 = FormatLayer(g.GroupLedgerCodeNo, g.GroupLedgerCodeNo != null && groups.TryGetValue(g.GroupLedgerCodeNo, out var grpN) ? grpN : "");
                        if (!string.IsNullOrEmpty(p1)) parts.Add(p1);

                        var p2 = FormatLayer(g.ControlLedgerCodeNo, g.ControlLedgerCodeNo != null && controls.TryGetValue(g.ControlLedgerCodeNo, out var ctlN) ? ctlN : "");
                        if (!string.IsNullOrEmpty(p2)) parts.Add(p2);

                        var p3 = FormatLayer(g.SubControlLedgerCodeNo, g.SubControlLedgerCodeNo != null && subControls.TryGetValue(g.SubControlLedgerCodeNo, out var sctlN) ? sctlN : "");
                        if (!string.IsNullOrEmpty(p3)) parts.Add(p3);

                        var p4 = FormatLayer(g.SubsidiaryLedgerCodeNo, g.SubsidiaryLedgerCodeNo != null && subSubs.TryGetValue(g.SubsidiaryLedgerCodeNo, out var ssN) ? ssN : "");
                        if (!string.IsNullOrEmpty(p4)) parts.Add(p4);

                        var hier = string.Join(" > ", parts);
                        accountDict[key] = (resolvedName, hier);

                        if (!string.IsNullOrWhiteSpace(g.GeneralLedgerName))
                        {
                            var rawKey = g.GeneralLedgerName.Trim();
                            if (!accountDict.ContainsKey(rawKey))
                            {
                                accountDict[rawKey] = (resolvedName, hier);
                            }
                        }
                    }
                }

                var allSubSubs = await _context.AccSubsidiaryLedgers.AsNoTracking().ToListAsync();
                foreach (var ss in allSubSubs)
                {
                    if (!string.IsNullOrWhiteSpace(ss.SubsidiaryLedgerCodeNo))
                    {
                        var key = ss.SubsidiaryLedgerCodeNo.Trim();
                        if (!accountDict.ContainsKey(key))
                        {
                            accountDict[key] = (ss.SubsidiaryLedgerName?.Trim() ?? key, ss.SubsidiaryLedgerName?.Trim() ?? key);
                        }
                    }
                }

                return accountDict;
            }) ?? new Dictionary<string, (string Name, string Hierarchy)>(StringComparer.OrdinalIgnoreCase);
        }

        private async Task<HashSet<string>> GetCashAccountCodesAsync()
        {
            return await _memoryCache.GetOrCreateAsync("Voucher_CashAccountCodes", async entry =>
            {
                entry.SlidingExpiration = TimeSpan.FromMinutes(30);
                var codes = await _context.AccGeneralLedgers
                    .Where(x => (x.IsActive == null || x.IsActive == "1" || x.IsActive == "Y" || x.IsActive == "y" || (x.IsActive != "0" && x.IsActive != "N" && x.IsActive != "n")) &&
                                (x.SubsidiaryLedgerCodeNo == "10200400001" ||
                                 x.SubsidiaryLedgerCodeNo == "10200400002" ||
                                 x.SubsidiaryLedgerCodeNo == "10200200001" ||
                                 x.GeneralLedgerName.Contains("Cash in Hand") ||
                                 x.GeneralLedgerName.Contains("Cash")))
                    .Select(x => x.GeneralLedgerCodeNo)
                    .ToListAsync();

                return codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
            }) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private async Task<HashSet<string>> GetBankAccountCodesAsync()
        {
            return await _memoryCache.GetOrCreateAsync("Voucher_BankAccountCodes", async entry =>
            {
                entry.SlidingExpiration = TimeSpan.FromMinutes(30);
                var codes = await _context.AccGeneralLedgers
                    .Where(x => (x.IsActive == null || x.IsActive == "1" || x.IsActive == "Y" || x.IsActive == "y" || (x.IsActive != "0" && x.IsActive != "N" && x.IsActive != "n")) &&
                                (x.SubsidiaryLedgerCodeNo == "10200400003" ||
                                 x.SubsidiaryLedgerCodeNo == "10200400004" ||
                                 x.SubsidiaryLedgerCodeNo == "10200200002" ||
                                 x.GeneralLedgerName.Contains("Bank Account") ||
                                 x.GeneralLedgerName.Contains("Bank") ||
                                 x.GeneralLedgerName.Contains("DBBL") ||
                                 x.GeneralLedgerName.Contains("FDR")))
                    .Select(x => x.GeneralLedgerCodeNo)
                    .ToListAsync();

                try
                {
                    var bankAccounts = await _context.CoreBankAccountInformations
                        .Where(b => !string.IsNullOrEmpty(b.AccountNo))
                        .Select(b => b.AccountNo.Trim())
                        .ToListAsync();

                    if (bankAccounts.Any())
                    {
                        var moreCodes = await _context.AccGeneralLedgers
                            .Where(x => bankAccounts.Contains(x.GeneralLedgerName.Trim()))
                            .Select(x => x.GeneralLedgerCodeNo)
                            .ToListAsync();
                        codes.AddRange(moreCodes);
                    }
                }
                catch { }

                return codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
            }) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private static string GetVoucherTypeName(string code)
        {
            return (code?.ToUpper()) switch
            {
                "1" or "BRV" => "Bank Receipt Voucher",
                "2" or "BPV" => "Bank Payment Voucher",
                "3" or "CRV" => "Cash Receipt Voucher",
                "4" or "CPV" => "Cash Payment Voucher",
                "5" or "JV" => "Journal Voucher",
                "6" or "CV" => "Contra Voucher",
                _ => code ?? "Voucher"
            };
        }

        private static string GetFinancialYear(DateTime date)
        {
            int year = date.Month >= 7 ? date.Year : date.Year - 1;
            return $"{year}-{year + 1}";
        }

        private static string ExtractJobNo(string? narration)
        {
            if (string.IsNullOrWhiteSpace(narration)) return string.Empty;
            var m = System.Text.RegularExpressions.Regex.Match(narration, @"\((?:Job No:\s*)?([A-Za-z0-9_\-\/]+)\)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : string.Empty;
        }

        private static string FormatLayer(string? code, string? name)
        {
            code = (code ?? "").Trim();
            name = (name ?? "").Trim();
            if (string.IsNullOrEmpty(code)) return name;
            if (string.IsNullOrEmpty(name)) return code;
            if (name.StartsWith(code + "-", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith(code + " -", StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
            return $"{code}-{name}";
        }
        #endregion

        #region Export PDF (QuestPDF)
        public async Task<byte[]> GeneratePdfAsync(VoucherEntryFilterVM filter)
        {
            filter ??= new VoucherEntryFilterVM();
            filter.PageNumber = 1;
            filter.PageSize = 100000;

            var result = await GetAllAsync(filter);

            string companyName = "Greenfield International School";
            try
            {
                var comp = await _context.CoreCompanies.FirstOrDefaultAsync();
                if (comp != null && !string.IsNullOrWhiteSpace(comp.CompanyName))
                {
                    companyName = comp.CompanyName;
                }
            }
            catch { }

            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

            var model = new VoucherEntryListPdfModel
            {
                CompanyName = companyName,
                ReportTitle = "Voucher List",
                FromDate = filter.FromDate,
                ToDate = filter.ToDate,
                Items = result?.Items ?? new List<VoucherEntryVM>()
            };

            var document = new VoucherEntryListPdf(model);
            return document.GeneratePdf();
        }
        #endregion
    }
}
