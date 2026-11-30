using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Finance.GeneralLedgerReport;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using QuestPDF.Fluent;

namespace GCTL.Service.Finance.GeneralLedgerReport
{
    public class GeneralLedgerReportService : IGeneralLedgerReportService
    {
        private readonly GCTL_ERP_DBContext _context;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan DataCacheDuration = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan FileCacheDuration = TimeSpan.FromMinutes(1);

        public GeneralLedgerReportService(GCTL_ERP_DBContext context, Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _context = context;
            _cache = cache;
        }

        #region Cache helpers
        private static string ReportKey(GeneralLedgerReportFilterVM f)
        {
            var codes = new List<string>();
            if (f.GeneralLedgerCodeNos != null) codes.AddRange(f.GeneralLedgerCodeNos.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()));
            if (!string.IsNullOrWhiteSpace(f.GeneralLedgerCodeNo)) codes.Add(f.GeneralLedgerCodeNo.Trim());
            var codeKey = string.Join(",", codes.SelectMany(c => c.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                .Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase));
            return string.Join("|", "GLReport", f.CompanyCode?.Trim(), f.BranchCode?.Trim(), codeKey,
                f.FromDate?.ToString("yyyyMMdd"), f.ToDate?.ToString("yyyyMMdd"));
        }

        /// <summary>
        /// Cached per filter for 5 minutes: grid, PDF and Excel share one load. Concurrent identical
        /// requests share the in-flight load. (No Task.Run: the load uses the scoped DbContext.)
        /// The returned report is treated as read-only by all callers.
        /// </summary>
        public async Task<GeneralLedgerReportVM> GetLedgerReportAsync(GeneralLedgerReportFilterVM filter)
        {
            filter ??= new GeneralLedgerReportFilterVM();
            if (_cache == null) return await LoadLedgerReportAsync(filter);

            var key = ReportKey(filter);
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = DataCacheDuration;
                return new Lazy<Task<GeneralLedgerReportVM>>(async () =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var r = await LoadLedgerReportAsync(filter);
                    Console.WriteLine($"[GeneralLedgerReportService] report loaded ({r.Items?.Count ?? 0} rows) in {sw.ElapsedMilliseconds} ms");
                    return r;
                }, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;

            try
            {
                return await lazy.Value;
            }
            catch
            {
                _cache.Remove(key);
                throw;
            }
        }

        private Task<byte[]> GetOrBuildFileAsync(GeneralLedgerReportVM data, GeneralLedgerReportFilterVM filter, string format)
        {
            // Pure CPU work on already-loaded data => safe on another core
            Func<Task<byte[]>> build = format == "EXCEL"
                ? () => Task.Run(() => BuildExcelAsync(data))
                : () => Task.Run(() => new GeneralLedgerPdf(data).GeneratePdf());
            if (_cache == null) return build();

            var key = "FILE|" + format + "|" + ReportKey(filter);
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = FileCacheDuration;
                return new Lazy<Task<byte[]>>(build, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            var task = lazy.Value;
            task.ContinueWith(_ => _cache.Remove(key), TaskContinuationOptions.OnlyOnFaulted);
            return task;
        }

        private async Task<byte[]> ExportCachedAsync(GeneralLedgerReportFilterVM filter, string format)
        {
            filter ??= new GeneralLedgerReportFilterVM();
            var data = await GetLedgerReportAsync(filter);

            // Pre-build the other format on another core so the next click is instant
            var other = format == "PDF" ? "EXCEL" : "PDF";
            if (_cache != null)
            {
                _ = GetOrBuildFileAsync(data, filter, other).ContinueWith(t =>
                    Console.WriteLine($"[GeneralLedgerReportService] background {other} build failed: {t.Exception?.GetBaseException().Message}"),
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bytes = await GetOrBuildFileAsync(data, filter, format);
            Console.WriteLine($"[GeneralLedgerReportService] {format} ready in {sw.ElapsedMilliseconds} ms ({bytes.Length / 1024} KB)");
            return bytes;
        }
        #endregion

        public async Task<List<CommonSelectVM>> GetCompaniesAsync()
        {
            try
            {
                return await _context.CoreCompanies
                    .OrderBy(o => o.CompanyName)
                    .Select(o => new CommonSelectVM
                    {
                        Id = 1,
                        Code = o.CompanyCode,
                        Name = o.CompanyName
                    })
                    .ToListAsync();
            }
            catch
            {
                return new List<CommonSelectVM>
                {
                    new() { Id = 1, Code = "001", Name = "Swift Logistic Services Ltd" }
                };
            }
        }

        public async Task<List<CommonSelectVM>> GetBranchesAsync(string? companyCode = null)
        {
            try
            {
                var query = _context.CoreBranches.AsQueryable();
                if (!string.IsNullOrEmpty(companyCode) && companyCode != "0" && companyCode != "All")
                {
                    query = query.Where(b => b.CompanyCode == companyCode);
                }

                return await query
                    .OrderBy(b => b.BranchName)
                    .Select(b => new CommonSelectVM
                    {
                        Id = (int)b.AutoId,
                        Code = b.BranchCode,
                        Name = b.BranchName
                    })
                    .ToListAsync();
            }
            catch
            {
                return new List<CommonSelectVM>();
            }
        }

        public async Task<List<CommonSelectVM>> GetAccountHeadsAsync()
        {
            var groups = new Dictionary<string, string>();
            var controls = new Dictionary<string, string>();
            var subsidiaries = new Dictionary<string, string>();

            try { groups = await _context.AccGroupLedgers.AsNoTracking().ToDictionaryAsync(x => x.GroupLedgerCodeNo, x => x.GroupLedgerName); } catch { }
            try { controls = await _context.AccControlLedgers.AsNoTracking().ToDictionaryAsync(x => x.ControlLedgerCodeNo, x => x.ControlLedgerName); } catch { }
            try { subsidiaries = await _context.AccSubsidiaryLedgers.AsNoTracking().ToDictionaryAsync(x => x.SubsidiaryLedgerCodeNo ?? x.SusidiaryLedgerCodeNo ?? string.Empty, x => x.SubsidiaryLedgerName); } catch { }

            var (resolveGlName, _) = await GetGlNameResolversAsync();

            var gls = await _context.AccGeneralLedgers
                .Where(g => (g.IsActive == null || g.IsActive == "1" || g.IsActive == "Y"))
                .OrderBy(g => g.GeneralLedgerCodeNo)
                .AsNoTracking()
                .ToListAsync();

            return gls.Select(g =>
            {
                string grpName = g.GroupLedgerCodeNo != null && groups.TryGetValue(g.GroupLedgerCodeNo, out var gn) ? gn : "";
                string ctlName = g.ControlLedgerCodeNo != null && controls.TryGetValue(g.ControlLedgerCodeNo, out var cn) ? cn : "";
                string subName = g.SubsidiaryLedgerCodeNo != null && subsidiaries.TryGetValue(g.SubsidiaryLedgerCodeNo, out var sn) ? sn : "";

                string groupLabel;
                if (!string.IsNullOrEmpty(subName) && !string.IsNullOrEmpty(grpName))
                {
                    if (subName.IndexOf("Trade Receivable", StringComparison.OrdinalIgnoreCase) >= 0 || subName.IndexOf("Customer", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        groupLabel = $"{grpName} › {subName} (Customers)";
                    }
                    else if (subName.IndexOf("Trade Payable", StringComparison.OrdinalIgnoreCase) >= 0 || subName.IndexOf("Supplier", StringComparison.OrdinalIgnoreCase) >= 0 || subName.IndexOf("Trade Creditors", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        groupLabel = $"{grpName} › {subName} (Suppliers)";
                    }
                    else
                    {
                        groupLabel = $"{grpName} › {subName}";
                    }
                }
                else if (!string.IsNullOrEmpty(grpName) && !string.IsNullOrEmpty(ctlName))
                {
                    groupLabel = $"{grpName} › {ctlName}";
                }
                else
                {
                    groupLabel = !string.IsNullOrEmpty(grpName) ? grpName : (!string.IsNullOrEmpty(ctlName) ? ctlName : "General");
                }

                var resolvedName = resolveGlName(g.GeneralLedgerName);

                return new CommonSelectVM
                {
                    Code = g.GeneralLedgerCodeNo,
                    Name = g.GeneralLedgerCodeNo + " – " + resolvedName,
                    GroupName = groupLabel
                };
            }).ToList();
        }

        private async Task<GeneralLedgerReportVM> LoadLedgerReportAsync(GeneralLedgerReportFilterVM filter)
        {
            var report = new GeneralLedgerReportVM();
            filter ??= new GeneralLedgerReportFilterVM();

            // Set Date Defaults to Last 3 Months
            var now = DateTime.Today;
            var defaultFrom = now.AddMonths(-3);
            report.FromDate = (filter.FromDate.HasValue && filter.FromDate.Value.Year > 1900)
                ? filter.FromDate.Value
                : defaultFrom;
            report.ToDate = (filter.ToDate.HasValue && filter.ToDate.Value.Year > 1900)
                ? filter.ToDate.Value
                : now;

            // 1. Gather all requested account codes / names
            var reqCodes = new List<string>();
            if (filter.GeneralLedgerCodeNos != null && filter.GeneralLedgerCodeNos.Any())
            {
                foreach (var c in filter.GeneralLedgerCodeNos)
                {
                    if (!string.IsNullOrWhiteSpace(c) && !c.Equals("All", StringComparison.OrdinalIgnoreCase))
                    {
                        var parts = c.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                        foreach (var p in parts)
                        {
                            var tp = p.Trim();
                            if (!string.IsNullOrEmpty(tp) && !tp.Equals("All", StringComparison.OrdinalIgnoreCase) && !reqCodes.Contains(tp))
                                reqCodes.Add(tp);
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(filter.GeneralLedgerCodeNo) && !filter.GeneralLedgerCodeNo.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var parts = filter.GeneralLedgerCodeNo.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var p in parts)
                {
                    var tp = p.Trim();
                    if (!string.IsNullOrEmpty(tp) && !tp.Equals("All", StringComparison.OrdinalIgnoreCase) && !reqCodes.Contains(tp))
                        reqCodes.Add(tp);
                }
            }

            bool isAllAccounts = !reqCodes.Any();

            var glAccounts = await _context.AccGeneralLedgers
                .AsNoTracking()
                .Where(g => isAllAccounts
                    ? ((g.IsActive == null || g.IsActive == "1" || g.IsActive == "Y"))
                    : (reqCodes.Contains(g.GeneralLedgerCodeNo) || (!string.IsNullOrEmpty(g.GeneralLedgerName) && reqCodes.Contains(g.GeneralLedgerName))))
                .ToListAsync();

            if (!glAccounts.Any())
            {
                var fallback = await _context.AccGeneralLedgers.AsNoTracking().OrderBy(g => g.GeneralLedgerCodeNo).FirstOrDefaultAsync();
                if (fallback != null) glAccounts.Add(fallback);
            }

            if (!glAccounts.Any())
            {
                return report;
            }

            var (resolveGlName, _) = await GetGlNameResolversAsync();

            var allGls = await _context.AccGeneralLedgers.AsNoTracking().ToListAsync();
            var allScls = await _context.AccSubControlLedgers.AsNoTracking().ToListAsync();
            var allSubs = await _context.AccSubsidiaryLedgers.AsNoTracking().ToListAsync();
            var allSubSubs = await _context.AccSubSubsidiaryLedgers.AsNoTracking().ToListAsync();

            var glDict = allGls.ToDictionary(g => g.GeneralLedgerCodeNo, StringComparer.OrdinalIgnoreCase);
            var sclDict = allScls.ToDictionary(s => s.SubControlLedgerCodeNo, s => s.SubControlLedgerName, StringComparer.OrdinalIgnoreCase);
            var subDict = allSubs.ToDictionary(s => s.SubsidiaryLedgerCodeNo ?? s.SusidiaryLedgerCodeNo ?? "", s => s.SubsidiaryLedgerName, StringComparer.OrdinalIgnoreCase);
            var subSubDict = allSubSubs.ToDictionary(s => s.SubSusidiaryLedgerCodeNo, StringComparer.OrdinalIgnoreCase);

            string ResolveCounterHead(string? accCode, string? description)
            {
                if (string.IsNullOrWhiteSpace(accCode)) return resolveGlName(description);
                var trimmedCode = accCode.Trim();

                if (subSubDict.TryGetValue(trimmedCode, out var ss))
                {
                    string ssName = resolveGlName(ss.SubSubsidiaryLedgerName);
                    if (!string.IsNullOrEmpty(ss.SubsidiaryLedgerCodeNo) && subDict.TryGetValue(ss.SubsidiaryLedgerCodeNo, out var parentSubName) && !string.Equals(parentSubName, ssName, StringComparison.OrdinalIgnoreCase))
                    {
                        return $"{ssName}({parentSubName})";
                    }
                    if (!string.IsNullOrEmpty(ss.SubsidiaryLedgerCodeNo) && glDict.TryGetValue(ss.SubsidiaryLedgerCodeNo, out var parentGl) && !string.Equals(parentGl.GeneralLedgerName, ssName, StringComparison.OrdinalIgnoreCase))
                    {
                        return $"{ssName}({parentGl.GeneralLedgerName})";
                    }
                    return ssName;
                }

                if (glDict.TryGetValue(trimmedCode, out var gl))
                {
                    string glName = resolveGlName(gl.GeneralLedgerName);
                    if (!string.IsNullOrEmpty(gl.SubControlLedgerCodeNo) && sclDict.TryGetValue(gl.SubControlLedgerCodeNo, out var sclName) && !string.Equals(sclName, glName, StringComparison.OrdinalIgnoreCase))
                    {
                        return $"{glName}({sclName})";
                    }
                    if (!string.IsNullOrEmpty(gl.SubsidiaryLedgerCodeNo) && subDict.TryGetValue(gl.SubsidiaryLedgerCodeNo, out var sn) && !string.Equals(sn, glName, StringComparison.OrdinalIgnoreCase))
                    {
                        return $"{glName}({sn})";
                    }
                    return glName;
                }

                var resolved = resolveGlName(description);
                if (!string.IsNullOrWhiteSpace(resolved)) return resolved;

                return description ?? trimmedCode;
            }

            var allCodes = glAccounts.Select(g => g.GeneralLedgerCodeNo).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            var allRawNames = glAccounts.Where(g => !string.IsNullOrEmpty(g.GeneralLedgerName)).Select(g => g.GeneralLedgerName!.Trim()).Distinct().ToList();
            var allSearchCodes = allCodes.Concat(allRawNames).Distinct().ToList();

            var accLabelMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in glAccounts)
            {
                var resolved = resolveGlName(g.GeneralLedgerName);
                if (!string.IsNullOrEmpty(g.GeneralLedgerCodeNo))
                    accLabelMap[g.GeneralLedgerCodeNo] = resolved;
                if (!string.IsNullOrEmpty(g.GeneralLedgerName))
                    accLabelMap[g.GeneralLedgerName.Trim()] = resolved;
            }

            if (isAllAccounts)
            {
                report.AccountCode = "ALL";
                report.AccountName = "All Account Heads";
                report.HierarchyPath = "All Accounts";
            }
            else if (glAccounts.Count == 1)
            {
                var single = glAccounts[0];
                report.AccountCode = single.GeneralLedgerCodeNo;
                report.AccountName = resolveGlName(single.GeneralLedgerName);

                // Build Breadcrumb Path
                var pathParts = new List<string>();
                try
                {
                    if (!string.IsNullOrEmpty(single.GroupLedgerCodeNo))
                    {
                        var g = await _context.AccGroupLedgers.AsNoTracking().FirstOrDefaultAsync(x => x.GroupLedgerCodeNo == single.GroupLedgerCodeNo);
                        if (g != null) pathParts.Add($"{g.GroupLedgerCodeNo}-{g.GroupLedgerName}");
                    }
                    if (!string.IsNullOrEmpty(single.ControlLedgerCodeNo))
                    {
                        var c = await _context.AccControlLedgers.AsNoTracking().FirstOrDefaultAsync(x => x.ControlLedgerCodeNo == single.ControlLedgerCodeNo);
                        if (c != null) pathParts.Add($"{c.ControlLedgerCodeNo}-{c.ControlLedgerName}");
                    }
                    if (!string.IsNullOrEmpty(single.SubControlLedgerCodeNo))
                    {
                        var sc = await _context.AccSubControlLedgers.AsNoTracking().FirstOrDefaultAsync(x => x.SubControlLedgerCodeNo == single.SubControlLedgerCodeNo);
                        if (sc != null) pathParts.Add($"{sc.SubControlLedgerCodeNo}-{sc.SubControlLedgerName}");
                    }
                    if (!string.IsNullOrEmpty(single.SubsidiaryLedgerCodeNo))
                    {
                        var ss = await _context.AccSubsidiaryLedgers.AsNoTracking().FirstOrDefaultAsync(x => x.SubsidiaryLedgerCodeNo == single.SubsidiaryLedgerCodeNo);
                        if (ss != null) pathParts.Add($"{ss.SubsidiaryLedgerCodeNo}-{ss.SubsidiaryLedgerName}");
                    }
                }
                catch { }
                report.HierarchyPath = string.Join(" › ", pathParts);
            }
            else
            {
                report.AccountCode = string.Join(", ", allCodes);
                report.AccountName = $"{glAccounts.Count} Accounts Selected";
                report.HierarchyPath = string.Join("; ", glAccounts.Select(g => $"{g.GeneralLedgerCodeNo} – {resolveGlName(g.GeneralLedgerName)}"));
            }

            // Company & Branch Names
            if (!string.IsNullOrEmpty(filter.CompanyCode) && filter.CompanyCode != "0" && filter.CompanyCode != "All")
            {
                var comp = await _context.CoreCompanies.AsNoTracking().FirstOrDefaultAsync(c => c.CompanyCode == filter.CompanyCode);
                report.CompanyName = comp?.CompanyName ?? "All Companies";
            }
            else
            {
                var defaultComp = await _context.CoreCompanies.AsNoTracking().FirstOrDefaultAsync();
                report.CompanyName = defaultComp?.CompanyName ?? "Swift Logistic Services Ltd";
            }

            if (!string.IsNullOrEmpty(filter.BranchCode) && filter.BranchCode != "All")
            {
                var br = await _context.CoreBranches.AsNoTracking().FirstOrDefaultAsync(b => b.BranchCode == filter.BranchCode);
                report.BranchName = br?.BranchName ?? filter.BranchCode;
            }
            else
            {
                report.BranchName = "All Branches";
            }

            // 1. Initial Opening Balance from Acc_Company_Opening_Balance
            var obQuery = _context.AccCompanyOpeningBalances
                .AsNoTracking()
                .Where(ob => ob.DeletedAt == null);

            if (!isAllAccounts)
            {
                obQuery = obQuery.Where(ob => allSearchCodes.Contains(ob.GeneralLedgerCodeNo) 
                                           || allSearchCodes.Contains(ob.SubSusidiaryLedgerCodeNo));
            }

            if (!string.IsNullOrEmpty(filter.CompanyCode) && filter.CompanyCode != "0" && filter.CompanyCode != "All")
            {
                var comp = filter.CompanyCode;
                var compTrim = comp.TrimStart('0');
                obQuery = obQuery.Where(ob => ob.MainCompanyCode == comp || ob.CompanyCode == comp || ob.MainCompanyCode == compTrim || ob.CompanyCode == compTrim);
            }

            if (!string.IsNullOrEmpty(filter.BranchCode) && filter.BranchCode != "All")
            {
                var br = filter.BranchCode;
                var brTrim = br.TrimStart('0');
                obQuery = obQuery.Where(ob => ob.BranchCode == br || ob.BranchCode == brTrim);
            }

            var obList = await obQuery.ToListAsync();

            // Store initial opening balances grouped by account code
            var initialOpByAcc = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var ob in obList)
            {
                var code = (!string.IsNullOrWhiteSpace(ob.GeneralLedgerCodeNo) 
                    ? ob.GeneralLedgerCodeNo 
                    : ob.SubSusidiaryLedgerCodeNo)?.Trim();
                if (string.IsNullOrEmpty(code)) continue;

                decimal amt = ob.OpeningBalance ?? 0m;
                var tr = (ob.TrType ?? "").Trim().ToLowerInvariant();
                decimal sign = (tr == "credit" || tr == "cr" || tr == "c") ? -1m : 1m;
                if (!initialOpByAcc.ContainsKey(code)) initialOpByAcc[code] = 0m;
                initialOpByAcc[code] += amt * sign;
            }

            // 2. Pre-period voucher transactions (VoucherDate < report.FromDate)
            var preVoucherQuery = from d in _context.AccVoucherEntryDetails
                                  join v in _context.AccVoucherEntries on d.VoucherEntryCodeNo equals v.VoucherEntryCodeNo
                                  where (isAllAccounts || allSearchCodes.Contains(d.AccCode)) &&
                                        v.VoucherDate < report.FromDate.Date &&
                                        ((v.IsActive == null || v.IsActive == "1" || v.IsActive == "Y")) &&
                                        (v.IsApproved == "1" || v.IsApproved == "Y" || v.IsApproved == "Approved")
                                  select new { d, v };

            if (!string.IsNullOrEmpty(filter.CompanyCode) && filter.CompanyCode != "0" && filter.CompanyCode != "All")
            {
                var comp = filter.CompanyCode;
                var compTrim = comp.TrimStart('0');
                preVoucherQuery = preVoucherQuery.Where(x => x.v.MainCompanyCode == comp || x.v.CompanyCode == comp || x.v.MainCompanyCode == compTrim || x.v.CompanyCode == compTrim);
            }

            if (!string.IsNullOrEmpty(filter.BranchCode) && filter.BranchCode != "All")
            {
                var br = filter.BranchCode;
                var brTrim = br.TrimStart('0');
                preVoucherQuery = preVoucherQuery.Where(x => x.v.BranchCode == br || x.v.BranchCode == brTrim);
            }

            Dictionary<string, (decimal Debit, decimal Credit)> preByAcc = null;

            if (!isAllAccounts && glAccounts.Count <= 1)
            {
                // Single account: Net opening balance
                decimal singleInitialOp = initialOpByAcc.Values.Sum();

                var preVoucherSummary = await preVoucherQuery
                    .GroupBy(_ => 1)
                    .Select(g => new
                    {
                        TotalDebit = g.Sum(x => x.d.DebitAmount ?? 0m),
                        TotalCredit = g.Sum(x => x.d.CreditAmount ?? 0m)
                    })
                    .FirstOrDefaultAsync();

                decimal preVoucherNet = preVoucherSummary != null
                    ? preVoucherSummary.TotalDebit - preVoucherSummary.TotalCredit
                    : 0m;

                report.OpeningBalance = singleInitialOp + preVoucherNet;
                report.OpeningBalanceFormatted = FormatDrCr(report.OpeningBalance);
            }
            else
            {
                // Multi-account / All accounts: Aggregate full gross opening balance across accounts
                var preVoucherList = await preVoucherQuery
                    .Where(x => !string.IsNullOrEmpty(x.d.AccCode))
                    .GroupBy(x => x.d.AccCode)
                    .Select(g => new
                    {
                        AccCode = g.Key.Trim(),
                        Debit = g.Sum(x => x.d.DebitAmount ?? 0m),
                        Credit = g.Sum(x => x.d.CreditAmount ?? 0m)
                    })
                    .ToListAsync();

                preByAcc = preVoucherList.ToDictionary(
                    x => x.AccCode,
                    x => (x.Debit, x.Credit),
                    StringComparer.OrdinalIgnoreCase
                );

                var allAccountsSet = new HashSet<string>(initialOpByAcc.Keys, StringComparer.OrdinalIgnoreCase);
                allAccountsSet.UnionWith(preByAcc.Keys);

                decimal totalOpDr = 0m;
                decimal totalOpCr = 0m;

                foreach (var acc in allAccountsSet)
                {
                    initialOpByAcc.TryGetValue(acc, out var initAmt);
                    preByAcc.TryGetValue(acc, out var pre);
                    decimal net = initAmt + (pre.Debit - pre.Credit);
                    if (net > 0) totalOpDr += net;
                    else if (net < 0) totalOpCr += -net;
                }

                report.OpeningBalance = Math.Max(totalOpDr, totalOpCr);
                report.OpeningBalanceFormatted = FormatDrCr(report.OpeningBalance);
            }

            // 3. Transactions in period (report.FromDate <= VoucherDate <= report.ToDate)
            var toDateEndOfDay = report.ToDate.Date.AddDays(1).AddTicks(-1);

            var periodQuery = from d in _context.AccVoucherEntryDetails
                              join v in _context.AccVoucherEntries on d.VoucherEntryCodeNo equals v.VoucherEntryCodeNo
                              where (isAllAccounts || allSearchCodes.Contains(d.AccCode)) &&
                                    v.VoucherDate >= report.FromDate.Date &&
                                    v.VoucherDate <= toDateEndOfDay &&
                                    ((v.IsActive == null || v.IsActive == "1" || v.IsActive == "Y")) &&
                                    (v.IsApproved == "1" || v.IsApproved == "Y" || v.IsApproved == "Approved")
                              select new { d, v };

            if (!string.IsNullOrEmpty(filter.CompanyCode) && filter.CompanyCode != "0" && filter.CompanyCode != "All")
            {
                var comp = filter.CompanyCode;
                var compTrim = comp.TrimStart('0');
                periodQuery = periodQuery.Where(x => x.v.MainCompanyCode == comp || x.v.CompanyCode == comp || x.v.MainCompanyCode == compTrim || x.v.CompanyCode == compTrim);
            }

            if (!string.IsNullOrEmpty(filter.BranchCode) && filter.BranchCode != "All")
            {
                var br = filter.BranchCode;
                var brTrim = br.TrimStart('0');
                periodQuery = periodQuery.Where(x => x.v.BranchCode == br || x.v.BranchCode == brTrim);
            }

            var txRawList = await periodQuery
                .OrderBy(x => x.v.VoucherDate)
                .ThenBy(x => x.v.VoucherNo)
                .ThenBy(x => x.d.AutoId)
                .Select(x => new
                {
                    VoucherEntryCodeNo = x.v.VoucherEntryCodeNo,
                    Date = x.v.VoucherDate,
                    VoucherNo = x.v.VoucherNo,
                    VoucherType = x.v.VoucherTypeCode,
                    InvoiceNo = x.v.InvoiceNo,
                    AccCode = x.d.AccCode,
                    TrType = x.d.TrType,
                    Narration = !string.IsNullOrWhiteSpace(x.v.Narration) ? x.v.Narration : x.d.Description,
                    Debit = x.d.DebitAmount ?? 0m,
                    Credit = x.d.CreditAmount ?? 0m
                })
                .AsNoTracking()
                .ToListAsync();

            var voucherCodes = txRawList.Select(x => x.VoucherEntryCodeNo).Distinct().ToList();
            var allVoucherDetails = await _context.AccVoucherEntryDetails
                .AsNoTracking()
                .Where(d => voucherCodes.Contains(d.VoucherEntryCodeNo))
                .Select(d => new
                {
                    d.VoucherEntryCodeNo,
                    d.AccCode,
                    d.TrType,
                    d.Description
                })
                .ToListAsync();

            var opposingLookup = allVoucherDetails
                .GroupBy(d => (d.VoucherEntryCodeNo, (d.TrType ?? "").Trim().ToUpperInvariant()))
                .ToDictionary(g => g.Key, g => g.First());

            decimal runningBal = report.OpeningBalance;
            decimal totalDebit = 0m;
            decimal totalCredit = 0m;

            report.Items = new List<GeneralLedgerItemVM>(txRawList.Count);

            foreach (var tx in txRawList)
            {
                runningBal += (tx.Debit - tx.Credit);
                totalDebit += tx.Debit;
                totalCredit += tx.Credit;

                var narration = tx.Narration;
                if ((isAllAccounts || glAccounts.Count > 1) && !string.IsNullOrEmpty(tx.AccCode))
                {
                    var label = accLabelMap.TryGetValue(tx.AccCode, out var lbl) ? lbl : resolveGlName(tx.AccCode);
                    narration = string.IsNullOrEmpty(narration) ? $"[{label}]" : $"[{label}] {narration}";
                }

                string oppTr = (tx.TrType ?? "").Trim().ToUpperInvariant() == "DR" ? "CR" : "DR";
                string counterHead = "";
                if (opposingLookup.TryGetValue((tx.VoucherEntryCodeNo, oppTr), out var opp))
                {
                    counterHead = ResolveCounterHead(opp.AccCode, opp.Description);
                }

                report.Items.Add(new GeneralLedgerItemVM
                {
                    Date = tx.Date,
                    VoucherNo = tx.VoucherNo,
                    VoucherType = tx.VoucherType,
                    InvoiceNo = tx.InvoiceNo,
                    Narration = narration,
                    CounterHead = counterHead,
                    Debit = tx.Debit,
                    Credit = tx.Credit,
                    RunningBalance = runningBal
                });
            }

            report.TotalDebit = totalDebit;
            report.TotalCredit = totalCredit;

            if (!isAllAccounts && glAccounts.Count <= 1)
            {
                report.ClosingBalance = runningBal;
                report.ClosingBalanceFormatted = FormatDrCr(report.ClosingBalance);
            }
            else
            {
                // Multi-account / All accounts: Aggregate full gross closing balance across accounts
                var periodByAcc = txRawList
                    .Where(x => !string.IsNullOrEmpty(x.AccCode))
                    .GroupBy(x => x.AccCode)
                    .ToDictionary(
                        g => g.Key.Trim(),
                        g => (Debit: g.Sum(x => x.Debit), Credit: g.Sum(x => x.Credit)),
                        StringComparer.OrdinalIgnoreCase
                    );

                var allAccountsSet = new HashSet<string>(initialOpByAcc.Keys, StringComparer.OrdinalIgnoreCase);
                if (preByAcc != null) allAccountsSet.UnionWith(preByAcc.Keys);
                allAccountsSet.UnionWith(periodByAcc.Keys);

                decimal totalClDr = 0m;
                decimal totalClCr = 0m;

                foreach (var acc in allAccountsSet)
                {
                    initialOpByAcc.TryGetValue(acc, out var initAmt);
                    decimal preNet = 0m;
                    if (preByAcc != null && preByAcc.TryGetValue(acc, out var pre))
                    {
                        preNet = pre.Debit - pre.Credit;
                    }
                    decimal perNet = 0m;
                    if (periodByAcc.TryGetValue(acc, out var per))
                    {
                        perNet = per.Debit - per.Credit;
                    }

                    decimal net = initAmt + preNet + perNet;
                    if (net > 0) totalClDr += net;
                    else if (net < 0) totalClCr += -net;
                }

                report.ClosingBalance = Math.Max(totalClDr, totalClCr);
                report.ClosingBalanceFormatted = FormatDrCr(report.ClosingBalance);
            }

            return report;
        }

        public Task<byte[]> ExportExcelAsync(GeneralLedgerReportFilterVM filter) => ExportCachedAsync(filter, "EXCEL");

        private async Task<byte[]> BuildExcelAsync(GeneralLedgerReportVM data)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var package = new ExcelPackage();
            var ws = package.Workbook.Worksheets.Add("General Ledger");

            // Title Header
            ws.Cells["A1:H1"].Merge = true;
            ws.Cells["A1"].Value = data.CompanyName;
            ws.Cells["A1"].Style.Font.Size = 16;
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A2:H2"].Merge = true;
            ws.Cells["A2"].Value = "GENERAL LEDGER REPORT";
            ws.Cells["A2"].Style.Font.Size = 13;
            ws.Cells["A2"].Style.Font.Bold = true;
            ws.Cells["A2"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A3:H3"].Merge = true;
            ws.Cells["A3"].Value = $"Period: {data.PeriodFormatted}  |  Branch: {data.BranchName}";
            ws.Cells["A3"].Style.Font.Size = 10;
            ws.Cells["A3"].Style.Font.Italic = true;
            ws.Cells["A3"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            // Account Meta
            ws.Cells["A5"].Value = "Account Head:";
            ws.Cells["A5"].Style.Font.Bold = true;
            ws.Cells["B5:E5"].Merge = true;
            ws.Cells["B5"].Value = $"{data.AccountCode} - {data.AccountName}";

            ws.Cells["F5"].Value = "Opening Balance:";
            ws.Cells["F5"].Style.Font.Bold = true;
            ws.Cells["G5:H5"].Merge = true;
            ws.Cells["G5"].Value = data.OpeningBalanceFormatted;
            ws.Cells["G5"].Style.Font.Bold = true;

            ws.Cells["A6"].Value = "Hierarchy:";
            ws.Cells["A6"].Style.Font.Bold = true;
            ws.Cells["B6:H6"].Merge = true;
            ws.Cells["B6"].Value = data.HierarchyPath;

            // Table Column Headers
            int row = 8;
            string[] headers = { "Date", "Voucher No", "Inv-Cha.", "Narration", "Counter Head", "Debit (৳)", "Credit (৳)", "Balance (৳)" };
            for (int i = 0; i < headers.Length; i++)
            {
                ws.Cells[row, i + 1].Value = headers[i];
            }

            using (var rng = ws.Cells[row, 1, row, headers.Length])
            {
                rng.Style.Font.Bold = true;
                rng.Style.Fill.PatternType = ExcelFillStyle.Solid;
                rng.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(14, 90, 74));
                rng.Style.Font.Color.SetColor(System.Drawing.Color.White);
                rng.Style.HorizontalAlignment = ExcelHorizontalAlignment.Left;
            }
            ws.Cells[row, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;

            // Opening Balance Row
            row++;
            ws.Cells[row, 1].Value = data.FromDateFormatted;
            ws.Cells[row, 4].Value = "Balance Forward";
            ws.Cells[row, 4].Style.Font.Bold = true;
            if (data.OpeningBalance > 0)
                ws.Cells[row, 6].Value = data.OpeningBalance.ToString("N2");
            else if (data.OpeningBalance < 0)
                ws.Cells[row, 7].Value = Math.Abs(data.OpeningBalance).ToString("N2");
            ws.Cells[row, 8].Value = data.OpeningBalanceFormatted;
            ws.Cells[row, 8].Style.Font.Bold = true;
            ws.Cells[row, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            using (var rng = ws.Cells[row, 1, row, 8])
            {
                rng.Style.Fill.PatternType = ExcelFillStyle.Solid;
                rng.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(241, 245, 242));
            }

            // Transaction Data Rows
            foreach (var item in data.Items)
            {
                row++;
                ws.Cells[row, 1].Value = item.DateFormatted;
                ws.Cells[row, 2].Value = item.VoucherNo;
                ws.Cells[row, 3].Value = item.InvoiceNo ?? "";
                ws.Cells[row, 4].Value = item.Narration;
                ws.Cells[row, 5].Value = item.CounterHead ?? "";
                ws.Cells[row, 6].Value = item.Debit > 0 ? item.Debit.ToString("N2") : "0.00";
                ws.Cells[row, 7].Value = item.Credit > 0 ? item.Credit.ToString("N2") : "0.00";
                ws.Cells[row, 8].Value = item.RunningBalanceFormatted;
            }
            // Right-align the amount columns for all transaction rows at once
            if (data.Items != null && data.Items.Count > 0)
            {
                ws.Cells[row - data.Items.Count + 1, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;
            }

            // Total / Closing Row
            row++;
            ws.Cells[row, 1, row, 5].Merge = true;
            ws.Cells[row, 1].Value = "Total";
            var totDr = data.TotalDebit + (data.OpeningBalance > 0 ? data.OpeningBalance : 0);
            var totCr = data.TotalCredit + (data.OpeningBalance < 0 ? Math.Abs(data.OpeningBalance) : 0);
            ws.Cells[row, 6].Value = totDr.ToString("N2");
            ws.Cells[row, 7].Value = totCr.ToString("N2");
            ws.Cells[row, 8].Value = data.ClosingBalanceFormatted;

            using (var rng = ws.Cells[row, 1, row, 8])
            {
                rng.Style.Font.Bold = true;
                rng.Style.Fill.PatternType = ExcelFillStyle.Solid;
                rng.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(241, 245, 242));
                rng.Style.Border.Top.Style = ExcelBorderStyle.Medium;
                rng.Style.Border.Bottom.Style = ExcelBorderStyle.Double;
            }
            ws.Cells[row, 6, row, 8].Style.HorizontalAlignment = ExcelHorizontalAlignment.Right;

            // Fixed widths (AutoFitColumns measures every cell; slow for long ledgers)
            double[] widths = { 12, 18, 14, 50, 32, 16, 16, 20 };
            for (int i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];
            ws.Column(4).Style.WrapText = true;
            return await package.GetAsByteArrayAsync();
        }

        public Task<byte[]> GeneratePdfAsync(GeneralLedgerReportFilterVM filter) => ExportCachedAsync(filter, "PDF");

        private async Task<(Func<string?, string> resolveName, Func<string?, string?> resolveShortName)> GetGlNameResolversAsync()
        {
            var custLookup = new Dictionary<string, (string Name, string? Short)>(StringComparer.OrdinalIgnoreCase);
            var bankLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var expLookup = new Dictionary<string, (string Name, string? Short)>(StringComparer.OrdinalIgnoreCase);
            var supLookup = new Dictionary<string, (string Name, string? Short)>(StringComparer.OrdinalIgnoreCase);

            try
            {
                var customers = await _context.SalesCustomers
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.CustomerId))
                    .Select(x => new { x.CustomerId, x.CustomerName, x.ShortName })
                    .ToListAsync();
                foreach (var c in customers)
                {
                    var id = c.CustomerId.Trim();
                    var disp = !string.IsNullOrWhiteSpace(c.CustomerName)
                        ? $"{c.CustomerName.Trim()} ({id})"
                        : id;
                    custLookup[id] = (disp, c.ShortName);
                }
            }
            catch { /* best-effort */ }

            try
            {
                var banks = await _context.CoreBankAccountInformations
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.AccountNo))
                    .Select(x => new { x.AccountNo, x.AccountName })
                    .ToListAsync();
                foreach (var b in banks)
                {
                    var no = b.AccountNo.Trim();
                    var disp = !string.IsNullOrWhiteSpace(b.AccountName)
                        ? $"{b.AccountName.Trim()} ({no})"
                        : no;
                    bankLookup[no] = disp;
                }
            }
            catch { /* best-effort */ }

            try
            {
                var expHeads = await _context.CfDefExpenseHeads
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.ExpenseHeadId))
                    .Select(x => new { x.ExpenseHeadId, x.ExpenseHead, x.ShortName })
                    .ToListAsync();
                foreach (var e in expHeads)
                {
                    var id = e.ExpenseHeadId.Trim();
                    var disp = !string.IsNullOrWhiteSpace(e.ExpenseHead)
                        ? $"{e.ExpenseHead.Trim()} ({id})"
                        : id;
                    expLookup[id] = (disp, e.ShortName);
                }
            }
            catch { /* best-effort */ }

            try
            {
                var suppliers = await _context.RmgDefSuppliers
                    .AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.SupplierId))
                    .Select(x => new { x.SupplierId, x.SupplierName, x.SupplierCode })
                    .ToListAsync();
                foreach (var s in suppliers)
                {
                    var id = s.SupplierId.Trim();
                    var disp = !string.IsNullOrWhiteSpace(s.SupplierName)
                        ? $"{s.SupplierName.Trim()} ({id})"
                        : id;
                    supLookup[id] = (disp, s.SupplierCode);
                }
            }
            catch { /* best-effort */ }

            string ResolveName(string? rawName)
            {
                if (string.IsNullOrWhiteSpace(rawName)) return string.Empty;
                var trimmed = rawName.Trim();

                if (custLookup.TryGetValue(trimmed, out var c)) return c.Name;
                if (bankLookup.TryGetValue(trimmed, out var b)) return b;
                if (expLookup.TryGetValue(trimmed, out var e)) return e.Name;
                if (supLookup.TryGetValue(trimmed, out var s)) return s.Name;

                var openIdx = trimmed.LastIndexOf('(');
                var closeIdx = trimmed.LastIndexOf(')');
                if (openIdx >= 0 && closeIdx > openIdx)
                {
                    var inside = trimmed.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
                    if (custLookup.TryGetValue(inside, out var c2)) return c2.Name;
                    if (bankLookup.TryGetValue(inside, out var b2)) return b2;
                    if (expLookup.TryGetValue(inside, out var e2)) return e2.Name;
                    if (supLookup.TryGetValue(inside, out var s2)) return s2.Name;
                }

                return trimmed;
            }

            string? ResolveShort(string? rawName)
            {
                if (string.IsNullOrWhiteSpace(rawName)) return null;
                var trimmed = rawName.Trim();

                if (custLookup.TryGetValue(trimmed, out var c)) return c.Short;
                if (expLookup.TryGetValue(trimmed, out var e)) return e.Short;
                if (supLookup.TryGetValue(trimmed, out var s)) return s.Short;

                var openIdx = trimmed.LastIndexOf('(');
                var closeIdx = trimmed.LastIndexOf(')');
                if (openIdx >= 0 && closeIdx > openIdx)
                {
                    var inside = trimmed.Substring(openIdx + 1, closeIdx - openIdx - 1).Trim();
                    if (custLookup.TryGetValue(inside, out var c2)) return c2.Short;
                    if (expLookup.TryGetValue(inside, out var e2)) return e2.Short;
                    if (supLookup.TryGetValue(inside, out var s2)) return s2.Short;
                }

                return null;
            }

            return (ResolveName, ResolveShort);
        }

        private static string FormatDrCr(decimal amount)
        {
            decimal rounded = Math.Round(amount, 2);
            if (Math.Abs(rounded) < 0.005m)
                return "0.00";

            if (rounded > 0)
                return rounded.ToString("N2") + " Dr";

            return Math.Abs(rounded).ToString("N2") + " Cr";
        }
    }
}
