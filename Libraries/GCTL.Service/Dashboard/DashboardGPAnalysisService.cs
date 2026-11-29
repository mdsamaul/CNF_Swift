using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using GCTL.Core.ViewModels.Dashboard;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GCTL.Service.Dashboard
{
    public class DashboardGPAnalysisService : IDashboardGPAnalysisService
    {
        private readonly string _connectionString;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

        public DashboardGPAnalysisService(IConfiguration configuration,
            Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _cache = cache;
            _connectionString = configuration.GetConnectionString("connection")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string not found.");
        }

        /// <summary>
        /// Cached per filter for 1 minute: switching tabs / refreshing reuses one SP run, and concurrent
        /// identical requests share it. Own SqlConnection => the load safely runs on a worker thread.
        /// </summary>
        public async Task<DashboardGPAnalysisDTO> GetGPAnalysisDataAsync(DashboardFilterDTO filter)
        {
            filter ??= new DashboardFilterDTO();
            Func<Task<DashboardGPAnalysisDTO>> load = () => Task.Run(async () =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var r = await LoadGPAnalysisDataAsync(filter);
                Console.WriteLine($"[DashboardGPAnalysisService] SP_Dashboard_GPAnalysis in {sw.ElapsedMilliseconds} ms");
                return r;
            });
            if (_cache == null) return await load();

            // Only the fields this SP actually uses are in the key
            var key = string.Join("|", "DashGP", filter.FromDate?.ToString("yyyyMMdd"), filter.ToDate?.ToString("yyyyMMdd"),
                filter.BranchCode?.Trim(), filter.ShipmentMode?.Trim(), filter.CustomerID?.Trim());
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                return new Lazy<Task<DashboardGPAnalysisDTO>>(load, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            try { return await lazy.Value; }
            catch { _cache.Remove(key); throw; }
        }

        private async Task<DashboardGPAnalysisDTO> LoadGPAnalysisDataAsync(DashboardFilterDTO filter)
        {
            var result = new DashboardGPAnalysisDTO();

            await using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            var parameters = new DynamicParameters();
            parameters.Add("@FromDate", filter.FromDate, DbType.Date);
            parameters.Add("@ToDate", filter.ToDate, DbType.Date);
            parameters.Add("@BranchCode", filter.BranchCode ?? string.Empty, DbType.String);
            parameters.Add("@ShipmentMode", filter.ShipmentMode ?? string.Empty, DbType.String);
            parameters.Add("@CustomerID", filter.CustomerID ?? string.Empty, DbType.String);

            using var multi = await conn.QueryMultipleAsync(
                "dbo.SP_Dashboard_GPAnalysis",
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: 300);

            // 1. KPIs
            result.KPIs = (await multi.ReadFirstOrDefaultAsync<DashboardGPAnalysisKPIs>()) ?? new DashboardGPAnalysisKPIs();

            // 2. Cost Compositions
            result.CostCompositions = (await multi.ReadAsync<DashboardGPCostComposition>()).ToList();

            // 3. Mode Margins
            result.ModeMargins = (await multi.ReadAsync<DashboardGPModeMargin>()).ToList();

            // 4. Billing vs Costing
            result.BillingVsCostings = (await multi.ReadAsync<DashboardGPBillingVsCosting>()).ToList();

            // 5. Monthly Trend
            result.MonthlyTrends = (await multi.ReadAsync<DashboardGPMonthlyTrend>()).ToList();

            // 6. Top Customers
            result.TopCustomers = (await multi.ReadAsync<DashboardGPTopCustomer>()).ToList();

            // 7. Detail Grid
            result.GPList = (await multi.ReadAsync<DashboardGPRow>()).ToList();

            return result;
        }
    }
}
