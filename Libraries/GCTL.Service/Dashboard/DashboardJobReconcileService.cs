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
    public class DashboardJobReconcileService : IDashboardJobReconcileService
    {
        private readonly string _connectionString;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

        public DashboardJobReconcileService(IConfiguration configuration,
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
        public async Task<DashboardJobReconcileDTO> GetJobReconcileDataAsync(DashboardFilterDTO filter)
        {
            filter ??= new DashboardFilterDTO();
            Func<Task<DashboardJobReconcileDTO>> load = () => Task.Run(async () =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var r = await LoadJobReconcileDataAsync(filter);
                Console.WriteLine($"[DashboardJobReconcileService] SP in {sw.ElapsedMilliseconds} ms");
                return r;
            });
            if (_cache == null) return await load();

            var key = string.Join("|", "DashRecon", filter.FromDate?.ToString("yyyyMMdd"), filter.ToDate?.ToString("yyyyMMdd"),
                filter.BranchCode?.Trim(), filter.ShipmentMode?.Trim(), filter.Port?.Trim(), filter.CustomerID?.Trim(), filter.JobStatus?.Trim());
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                return new Lazy<Task<DashboardJobReconcileDTO>>(load, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            try { return await lazy.Value; }
            catch { _cache.Remove(key); throw; }
        }

        private async Task<DashboardJobReconcileDTO> LoadJobReconcileDataAsync(DashboardFilterDTO filter)
        {
            var result = new DashboardJobReconcileDTO();

            await using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            var parameters = new DynamicParameters();
            parameters.Add("@FromDate", filter.FromDate, DbType.Date);
            parameters.Add("@ToDate", filter.ToDate, DbType.Date);
            parameters.Add("@BranchCode", filter.BranchCode ?? string.Empty, DbType.String);
            parameters.Add("@ShipmentMode", filter.ShipmentMode ?? string.Empty, DbType.String);
            parameters.Add("@Port", filter.Port ?? string.Empty, DbType.String);
            parameters.Add("@CustomerID", filter.CustomerID ?? string.Empty, DbType.String);
            parameters.Add("@JobStatus", filter.JobStatus ?? string.Empty, DbType.String);

            using var multi = await conn.QueryMultipleAsync(
                "dbo.SP_Dashboard_JobReconcile",
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: 300);

            // 1. KPIs & Minis
            result.KPIs = (await multi.ReadFirstOrDefaultAsync<DashboardJobReconcileKPIs>()) ?? new DashboardJobReconcileKPIs();

            // 2. Top Expense Heads
            result.TopExpenseHeads = (await multi.ReadAsync<DashboardJobReconcileExpenseHead>()).ToList();

            // 3. GP% Distribution
            result.GPBrackets = (await multi.ReadFirstOrDefaultAsync<DashboardJobReconcileGPBracket>()) ?? new DashboardJobReconcileGPBracket();

            // 4. Customer-wise Revenue, Expense & Profit
            result.TopCustomers = (await multi.ReadAsync<DashboardJobReconcileCustomer>()).ToList();

            // 5. Main Reconcile Rows
            result.ReconcileList = (await multi.ReadAsync<DashboardJobReconcileRow>()).ToList();

            return result;
        }
    }
}
