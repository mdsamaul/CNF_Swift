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
    public class DashboardBillEntryService : IDashboardBillEntryService
    {
        private readonly string _connectionString;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

        public DashboardBillEntryService(IConfiguration configuration,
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
        public async Task<DashboardBillEntryDTO> GetBillEntryDataAsync(DashboardFilterDTO filter)
        {
            filter ??= new DashboardFilterDTO();
            Func<Task<DashboardBillEntryDTO>> load = () => Task.Run(async () =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var r = await LoadBillEntryDataAsync(filter);
                Console.WriteLine($"[DashboardBillEntryService] SP_Dashboard_BillEntry in {sw.ElapsedMilliseconds} ms");
                return r;
            });
            if (_cache == null) return await load();

            var key = string.Join("|", "DashBillEntry", filter.FromDate?.ToString("yyyyMMdd"), filter.ToDate?.ToString("yyyyMMdd"),
                filter.BranchCode?.Trim(), filter.ShipmentMode?.Trim(), filter.Port?.Trim(), filter.CustomerID?.Trim(), filter.JobStatus?.Trim());
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                return new Lazy<Task<DashboardBillEntryDTO>>(load, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            try { return await lazy.Value; }
            catch { _cache.Remove(key); throw; }
        }

        private async Task<DashboardBillEntryDTO> LoadBillEntryDataAsync(DashboardFilterDTO filter)
        {
            var result = new DashboardBillEntryDTO();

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
                "dbo.SP_Dashboard_BillEntry",
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: 300);

            // 1. KPIs
            result.KPIs = (await multi.ReadFirstOrDefaultAsync<DashboardBillEntryKPIs>()) ?? new DashboardBillEntryKPIs();

            // 2. Service Compositions
            result.ServiceValueCompositions = (await multi.ReadAsync<DashboardBillEntryServiceComp>()).ToList();

            // 3. Mode Billings
            result.ModeBillings = (await multi.ReadAsync<DashboardBillEntryModeBilling>()).ToList();

            // 4. Collection Statuses
            result.CollectionStatuses = (await multi.ReadAsync<DashboardBillEntryCollectionStatus>()).ToList();

            // 5. Monthly Trend
            result.MonthlyTrends = (await multi.ReadAsync<DashboardBillEntryMonthlyTrend>()).ToList();

            // 6. Top Customers
            result.TopCustomers = (await multi.ReadAsync<DashboardBillEntryTopCustomer>()).ToList();

            // 7. Bill List
            result.BillList = (await multi.ReadAsync<DashboardBillEntryRow>()).ToList();

            return result;
        }
    }
}
