using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using GCTL.Core.ViewModels.Dashboard;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace GCTL.Service.Dashboard
{
    public class DashboardOverviewService : IDashboardOverviewService
    {
        private readonly string _connectionString;
        private readonly IWebHostEnvironment? _webHostEnvironment;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

        public DashboardOverviewService(IConfiguration configuration, IWebHostEnvironment? webHostEnvironment = null,
            Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _cache = cache;
            _connectionString = configuration.GetConnectionString("connection")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string not found.");
            _webHostEnvironment = webHostEnvironment;
        }

        #region Cache (1 minute) + parallel PDF/Excel
        private static string DataKey(DashboardFilterDTO f) =>
            string.Join("|", "DashOverview", f.FromDate?.ToString("yyyyMMdd"), f.ToDate?.ToString("yyyyMMdd"),
                f.BranchCode?.Trim(), f.ShipmentMode?.Trim(), f.Port?.Trim(), f.CustomerID?.Trim(), f.JobStatus?.Trim());

        private async Task<T> GetCachedAsync<T>(string key, Func<Task<T>> load)
        {
            if (_cache == null) return await load();
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = CacheDuration;
                return new Lazy<Task<T>>(load, System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;
            try { return await lazy.Value; }
            catch { _cache.Remove(key); throw; }
        }

        /// <summary>
        /// Cached per filter for 1 minute: tab switches, refreshes and exports reuse one SP run.
        /// Uses its own SqlConnection, so the load can safely run on a worker thread.
        /// </summary>
        public Task<DashboardOverviewDTO> GetOverviewDataAsync(DashboardFilterDTO filter)
        {
            filter ??= new DashboardFilterDTO();
            return GetCachedAsync(DataKey(filter), () => Task.Run(async () =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var r = await LoadOverviewDataAsync(filter);
                Console.WriteLine($"[DashboardOverviewService] SP_Dashboard_Overview in {sw.ElapsedMilliseconds} ms");
                return r;
            }));
        }

        private Task<byte[]> GetOrBuildFileAsync(DashboardOverviewDTO data, DashboardFilterDTO filter, string printUser, string format)
            => GetCachedAsync("FILE|" + format + "|" + printUser + "|" + DataKey(filter), () => format == "EXCEL"
                ? Task.Run(() => DashboardOverviewExcelGenerator.Generate(data, filter, printUser, _webHostEnvironment))
                : Task.Run(() => DashboardOverviewPdfGenerator.Generate(data, filter, printUser, _webHostEnvironment)));

        private async Task<byte[]> ExportCachedAsync(DashboardFilterDTO filter, string printUser, string format)
        {
            filter ??= new DashboardFilterDTO();
            printUser ??= string.Empty;
            var data = await GetOverviewDataAsync(filter);

            // Pre-build the other format on another core so the next download is instant
            var other = format == "PDF" ? "EXCEL" : "PDF";
            if (_cache != null)
            {
                _ = GetOrBuildFileAsync(data, filter, printUser, other).ContinueWith(t =>
                    Console.WriteLine($"[DashboardOverviewService] background {other} build failed: {t.Exception?.GetBaseException().Message}"),
                    TaskContinuationOptions.OnlyOnFaulted);
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bytes = await GetOrBuildFileAsync(data, filter, printUser, format);
            Console.WriteLine($"[DashboardOverviewService] {format} ready in {sw.ElapsedMilliseconds} ms ({bytes.Length / 1024} KB)");
            return bytes;
        }
        #endregion

        private async Task<DashboardOverviewDTO> LoadOverviewDataAsync(DashboardFilterDTO filter)
        {
            var result = new DashboardOverviewDTO();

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
                "dbo.SP_Dashboard_Overview",
                parameters,
                commandType: CommandType.StoredProcedure,
                commandTimeout: 300);

            // 1. KPIs
            result.KPIs = (await multi.ReadFirstOrDefaultAsync<DashboardOverviewKPIs>()) ?? new DashboardOverviewKPIs();

            // 2. Monthly Trend
            result.MonthlyTrends = (await multi.ReadAsync<DashboardOverviewMonthlyTrend>()).ToList();

            // 3. Status Share
            result.StatusShares = (await multi.ReadAsync<DashboardOverviewStatusShare>()).ToList();

            // 4. Top Customers
            result.TopCustomers = (await multi.ReadAsync<DashboardOverviewTopCustomer>()).ToList();

            // 5. Ageing Brackets
            result.AgeingBrackets = (await multi.ReadFirstOrDefaultAsync<DashboardOverviewAgeingBrackets>()) ?? new DashboardOverviewAgeingBrackets();

            // 6. Requisition Breakdown
            result.RequisitionBreakdowns = (await multi.ReadAsync<DashboardOverviewReqBreakdown>()).ToList();

            // 7. Overdue Bills
            result.OverdueBills = (await multi.ReadAsync<DashboardOverviewOverdueBill>()).ToList();

            // 8. Upcoming Arrivals
            result.UpcomingArrivals = (await multi.ReadAsync<DashboardOverviewUpcomingArrival>()).ToList();

            return result;
        }

        public Task<byte[]> GeneratePdfReportAsync(DashboardFilterDTO filter, string printUser = "")
            => ExportCachedAsync(filter, printUser, "PDF");

        public Task<byte[]> GenerateExcelReportAsync(DashboardFilterDTO filter, string printUser = "")
            => ExportCachedAsync(filter, printUser, "EXCEL");
    }
}
