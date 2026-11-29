using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using GCTL.Core.ViewModels.Dashboard;
using GCTL.Core.ViewModels.Finance.BalanceSheet;
using GCTL.Service.Finance.BalanceSheet;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GCTL.Service.Dashboard
{
    public class DashboardAccountsService : IDashboardAccountsService
    {
        private readonly string _connectionString;
        private readonly IBalanceSheetService _balanceSheetService;

        public DashboardAccountsService(IConfiguration configuration, IBalanceSheetService balanceSheetService)
        {
            _connectionString = configuration.GetConnectionString("connection")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string not found.");
            _balanceSheetService = balanceSheetService;
        }

        public async Task<DashboardAccountsDTO> GetAccountsDataAsync(DashboardFilterDTO filter)
        {
            var result = new DashboardAccountsDTO();

            await using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            var parameters = new DynamicParameters();
            parameters.Add("@FromDate", filter.FromDate, DbType.Date);
            parameters.Add("@ToDate", filter.ToDate, DbType.Date);
            parameters.Add("@BranchCode", filter.BranchCode ?? string.Empty, DbType.String);

            using var multi = await conn.QueryMultipleAsync(
                "dbo.SP_Dashboard_AccountsSummary",
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: 60);

            // 1. KPIs
            result.KPIs = (await multi.ReadFirstOrDefaultAsync<DashboardAccountsKPIs>()) ?? new DashboardAccountsKPIs();

            // 2. Account Compositions
            result.AccountCompositions = (await multi.ReadAsync<DashboardAccountsBalanceComp>()).ToList();

            // 3. Monthly Cash Flow
            result.MonthlyCashFlows = (await multi.ReadAsync<DashboardAccountsMonthlyCashFlow>()).ToList();

            // 4. Accounts List
            result.AccountsList = (await multi.ReadAsync<DashboardCashBankAccountRow>()).ToList();

            try
            {
                result.BalanceSheet = await GetBalanceSheetDataAsync(filter);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error retrieving balance sheet in accounts: {ex.Message}");
            }

            return result;
        }

        public async Task<DashboardBalanceSheetDTO> GetBalanceSheetDataAsync(DashboardFilterDTO filter)
        {
            var result = new DashboardBalanceSheetDTO();
            filter ??= new DashboardFilterDTO();

            var today = DateTime.Today;
            var fromDate = filter.FromDate ?? today.AddMonths(-3);
            var toDate = filter.ToDate ?? today;
            var compCode = string.IsNullOrWhiteSpace(filter.CompanyCode) ? "001" : filter.CompanyCode;
            var branchCode = string.IsNullOrWhiteSpace(filter.BranchCode) || filter.BranchCode == "All" ? string.Empty : filter.BranchCode;

            var bsFilter = new BalanceSheetFilterVM
            {
                CompanyCode = compCode,
                BranchCode = branchCode,
                FromDate = fromDate,
                ToDate = toDate
            };

            var bsReport = await _balanceSheetService.GetBalanceSheetAsync(bsFilter);
            if (bsReport == null) return result;

            var assets = bsReport.AssetsItems ?? new List<BalanceSheetItemVM>();
            var eqLiab = bsReport.EquitiesAndLiabilitiesItems ?? new List<BalanceSheetItemVM>();

            // Calculate KPIs
            decimal nca = assets.Where(x => x.Level == 2 && (x.Code ?? "").StartsWith("101")).Sum(x => x.Amount);
            if (nca == 0) nca = assets.Where(x => x.Level == 3 && (x.Code ?? "").StartsWith("101")).Sum(x => x.Amount);

            decimal ca = assets.Where(x => x.Level == 2 && (x.Code ?? "").StartsWith("102")).Sum(x => x.Amount);
            if (ca == 0) ca = assets.Where(x => x.Level == 3 && (x.Code ?? "").StartsWith("102")).Sum(x => x.Amount);

            decimal totalAssets = bsReport.TotalAssets != 0 ? bsReport.TotalAssets : (nca + ca);

            decimal profit = bsReport.CurrentPeriodSurplus;
            decimal eqBase = eqLiab.Where(x => x.Level == 2 && (x.Code ?? "").StartsWith("201")).Sum(x => x.Amount);
            decimal ncl = eqLiab.Where(x => x.Level == 2 && (x.Code ?? "").StartsWith("202")).Sum(x => x.Amount);
            decimal cl = eqLiab.Where(x => x.Level == 2 && (x.Code ?? "").StartsWith("203")).Sum(x => x.Amount);

            decimal totalLiab = bsReport.TotalLiabilities != 0 ? bsReport.TotalLiabilities : (ncl + cl);
            decimal totalEq = bsReport.TotalEquity != 0 ? bsReport.TotalEquity : (eqBase + profit);
            decimal workingCapital = ca - cl;
            string currentRatio = cl != 0 ? Math.Round(ca / cl, 2).ToString("0.00") + " : 1" : "–";

            result.KPIs = new DashboardBalanceSheetKPIs
            {
                TotalAssets = totalAssets,
                NonCurrentAssets = nca,
                CurrentAssets = ca,
                TotalLiabilities = totalLiab,
                NonCurrentLiabilities = ncl,
                CurrentLiabilities = cl,
                TotalEquity = totalEq,
                ProfitOrLoss = profit,
                WorkingCapital = workingCapital,
                CurrentRatio = currentRatio
            };

            decimal P(decimal v) => totalAssets != 0 ? Math.Round((Math.Abs(v) / Math.Abs(totalAssets)) * 100m, 2) : 0m;

            // Build Rows EXACTLY MATCHING BalanceSheet/Index
            var rows = new List<DashboardBalanceSheetRowDTO>();

            // 1. Assets
            rows.Add(new DashboardBalanceSheetRowDTO { Label = "Assets", Kind = "head", Level = 1, IsTotal = false });
            foreach (var item in assets)
            {
                rows.Add(new DashboardBalanceSheetRowDTO
                {
                    Label = item.DisplayText,
                    Amt = item.Amount,
                    Pct = P(item.Amount),
                    Kind = item.Level == 2 ? "sub" : "item",
                    Level = item.Level,
                    Code = item.Code,
                    IsTotal = false
                });
            }
            rows.Add(new DashboardBalanceSheetRowDTO
            {
                Label = "Total Assets",
                Amt = bsReport.TotalAssetsAmount != 0 ? bsReport.TotalAssetsAmount : totalAssets,
                Pct = 100m,
                Kind = "total",
                Level = 1,
                IsTotal = true
            });

            // 2. Equities & Liabilities
            rows.Add(new DashboardBalanceSheetRowDTO { Label = "Equities & Liabilities", Kind = "head", Level = 1, IsTotal = false });
            foreach (var item in eqLiab)
            {
                rows.Add(new DashboardBalanceSheetRowDTO
                {
                    Label = item.DisplayText,
                    Amt = item.Amount,
                    Pct = P(item.Amount),
                    Kind = item.Level == 2 ? "sub" : "item",
                    Level = item.Level,
                    Code = item.Code,
                    IsTotal = false,
                    IsHighlighted = item.IsHighlighted
                });
            }
            rows.Add(new DashboardBalanceSheetRowDTO
            {
                Label = "Total Equities & Liabilities",
                Amt = bsReport.TotalEquitiesAndLiabilitiesAmount != 0 ? bsReport.TotalEquitiesAndLiabilitiesAmount : (totalEq + totalLiab),
                Pct = 100m,
                Kind = "total",
                Level = 1,
                IsTotal = true
            });

            result.Rows = rows;

            // 3. Charts Data
            var assetGroups = assets.Where(x => x.Level == 3 && Math.Abs(x.Amount) > 0).ToList();
            if (assetGroups.Any())
            {
                result.AssetsComposition = assetGroups
                    .OrderByDescending(x => Math.Abs(x.Amount))
                    .Take(7)
                    .Select(x => new DashboardChartSliceDTO { Label = x.Name, Amount = Math.Abs(x.Amount) })
                    .ToList();
            }
            else
            {
                result.AssetsComposition = new List<DashboardChartSliceDTO>
                {
                    new() { Label = "Non-Current Assets", Amount = Math.Abs(nca) },
                    new() { Label = "Current Assets", Amount = Math.Abs(ca) }
                };
            }

            var liabGroups = eqLiab.Where(x => x.Level == 3 && Math.Abs(x.Amount) > 0).ToList();
            if (liabGroups.Any())
            {
                result.EquityLiabilitiesComposition = liabGroups
                    .OrderByDescending(x => Math.Abs(x.Amount))
                    .Take(7)
                    .Select(x => new DashboardChartSliceDTO { Label = x.Name, Amount = Math.Abs(x.Amount) })
                    .ToList();
            }
            else
            {
                result.EquityLiabilitiesComposition = new List<DashboardChartSliceDTO>
                {
                    new() { Label = "Total Equity", Amount = Math.Abs(totalEq) },
                    new() { Label = "Current Liabilities", Amount = Math.Abs(cl) }
                };
            }

            return result;
        }
    }
}
