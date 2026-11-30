using System.Data;
using System.Globalization;
using ClosedXML.Excel;
using Dapper;
using GCTL.Core.DataTables;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using QuestPDF.Fluent;
using GCTL.Service.ShipmentMode;
using GCTL.Service.CustomerRelationshipManagement.AddSalesCustomer;
using GCTL.Core.ViewModels.Common;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace GCTL.Service.GPAnalysisReport
{
    public class GPAnalysisReportService : IGPAnalysisReportService
    {

        #region Private Fields
        private static readonly SemaphoreSlim _loadLock = new(1, 1);
        private readonly string _connectionString;
        private readonly IMemoryCache? _cache;
        private readonly IShipmentMode? _shipmentModeService;
        private readonly ISalesCustomerService? _customerService;
        private readonly Microsoft.AspNetCore.Hosting.IWebHostEnvironment? _webHostEnvironment;
        private byte[]? _logoBytes;
        private bool _logoLoaded;

        public GPAnalysisReportService(
            IConfiguration configuration, 
            IMemoryCache? cache = null,
            IShipmentMode? shipmentModeService = null,
            ISalesCustomerService? customerService = null,
            Microsoft.AspNetCore.Hosting.IWebHostEnvironment? env = null)
        {
            _connectionString = configuration.GetConnectionString("connection") 
                ?? throw new InvalidOperationException("Connection string 'connection' not found.");
            _cache = cache;
            _shipmentModeService = shipmentModeService;
            _customerService = customerService;
            _webHostEnvironment = env;
        }

        #endregion

        #region Helper Method to Load Logo Bytes (Same as CustomerReport)

        private readonly object _logoLock = new();

        private byte[]? GetLogoBytes()
        {
            lock (_logoLock)
            {
                return LoadLogoBytesUnsafe();
            }
        }

        private byte[]? LoadLogoBytesUnsafe()
        {
            if (_logoLoaded) return _logoBytes;
            _logoLoaded = true;

            try
            {
                var candidatePaths = new List<string?>
                {
                    _webHostEnvironment?.WebRootPath != null ? Path.Combine(_webHostEnvironment.WebRootPath, "images", "swift-wX200.png") : null,
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot", "images", "swift-wX200.png"),
                    Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "images", "swift-wX200.png"),
                    Path.Combine(Directory.GetCurrentDirectory(), "..", "UIs", "GCTL.UI.Core", "wwwroot", "images", "swift-wX200.png"),
                    @"D:\Project\GCTL.Framework\UIs\GCTL.UI.Core\wwwroot\images\swift-wX200.png",
                    @"D:\GCTL\GCTL\Project\CNF\GCTL.Framework\UIs\GCTL.UI.Core\wwwroot\images\swift-wX200.png"
                };

                foreach (var path in candidatePaths)
                {
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        _logoBytes = File.ReadAllBytes(path);
                        break;
                    }
                }
            }
            catch
            {
                // Fallback gracefully without throwing
            }

            return _logoBytes;
        }
        #endregion

        #region Get Filter Options for Shipment Modes and Customers

        public async Task<GPAnalysisReportFilterOptionsDTO> GetFilterOptionsAsync()
        {
            var result = new GPAnalysisReportFilterOptionsDTO();

            try
            {
                using var connection = new SqlConnection(_connectionString);
                var branches = (await connection.QueryAsync<dynamic>(
                    "SELECT BranchCode, BranchName FROM Core_Branch WHERE BranchCode IS NOT NULL ORDER BY BranchName")).ToList();
                result.Branches = branches
                    .Select(b => new CommonSelectModel
                    {
                        Code = (string)(b.BranchCode ?? ""),
                        Name = (string)(b.BranchName ?? b.BranchCode ?? "")
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"GPAnalysisReportService.GetFilterOptionsAsync - Branches error: {ex.Message}");
            }

            try
            {
                if (_shipmentModeService != null)
                {
                    var modes = await _shipmentModeService.GetAllExpenseTypesAsync();
                    result.ShipmentModes = modes
                        .Where(m => !string.IsNullOrEmpty(m.ExpenseTypeID))
                        .Select(m => new CommonSelectModel
                        {
                            Code = m.ExpenseTypeID,
                            Name = m.ExpenseType ?? m.ExpenseTypeID
                        })
                        .ToList();
                }
                else
                {
                    using var connection = new SqlConnection(_connectionString);
                    var modes = (await connection.QueryAsync<dynamic>(
                        "SELECT ExpenseTypeID AS Code, ExpenseType AS Name FROM Core_ExpenseType WHERE IsActive = 1 ORDER BY ExpenseType"
                    )).Select(m => new CommonSelectModel
                    {
                        Code = (string)m.Code,
                        Name = (string)m.Name
                    }).ToList();
                    result.ShipmentModes = modes;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"GPAnalysisReportService.GetFilterOptionsAsync - ShipmentModes error: {ex.Message}");
            }

            try
            {
                if (_customerService != null)
                {
                    var customers = await _customerService.SelectionCustomerAsync();
                    result.Customers = customers
                        .Where(c => !string.IsNullOrEmpty(c.Code))
                        .Select(c => new CommonSelectModel
                        {
                            Code = c.Code,
                            Name = c.Name ?? c.Code
                        })
                        .ToList();
                }
                else
                {
                    using var connection = new SqlConnection(_connectionString);
                    var customers = (await connection.QueryAsync<dynamic>(
                        "SELECT CustomerCode AS Code, CustomerName AS Name FROM Sales_Customer WHERE IsActive = 1 ORDER BY CustomerName"
                    )).Select(c => new CommonSelectModel
                    {
                        Code = (string)c.Code,
                        Name = (string)c.Name
                    }).ToList();
                    result.Customers = customers;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"GPAnalysisReportService.GetFilterOptionsAsync - Customers error: {ex.Message}");
            }

            return result;
        }

        #endregion

        #region Export Report (PDF/Excel/CVS)

        public async Task<(byte[] FileBytes, string ContentType, string FileName)> ExportReportAsync(GPAnalysisReportFilter filter, string exportFormat)
        {
            filter ??= new GPAnalysisReportFilter();
            exportFormat = (exportFormat ?? "PDF").Trim();

            // Warm data cache first so parallel generators don't each hit the SP
            await ExecuteStoredProcedureAsync(filter);

            if (string.Equals(exportFormat, "Excel", StringComparison.OrdinalIgnoreCase))
            {
                // Pre-build the PDF on another core so a following Preview/Download is instant
                WarmInBackground(filter, "PDF");
                var excelBytes = await GetOrBuildFileAsync(filter, "Excel");
                return (excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "GP_Analysis_Report_.xlsx");
            }
            else if (string.Equals(exportFormat, "CSV", StringComparison.OrdinalIgnoreCase))
            {
                var csvBytes = await GetOrBuildFileAsync(filter, "CSV");
                return (csvBytes, "text/csv; charset=utf-8", "GP_Analysis_Report_.csv");
            }
            else
            {
                // Pre-build the Excel on another core while the PDF renders (preview modal offers Excel download)
                WarmInBackground(filter, "Excel");
                var pdfBytes = await GetOrBuildFileAsync(filter, "PDF");
                return (pdfBytes, "application/pdf", "GP_Analysis_Report_.pdf");
            }
        }

        private static string BuildFileCacheKey(GPAnalysisReportFilter f, string format) =>
            $"GPAnalysis_FILE_{format}_{f.DateUse}_{f.FromDate}_{f.ToDate}_{f.BranchCode}_{f.ShipmentMode}_{f.CustomerId}_{f.SelectedBillNos}";

        /// <summary>
        /// Builds (or returns cached) report bytes. Concurrent requests for the same file share one build,
        /// and the build runs on a thread-pool thread so PDF and Excel can render on separate cores.
        /// </summary>
        private Task<byte[]> GetOrBuildFileAsync(GPAnalysisReportFilter filter, string format)
        {
            var key = BuildFileCacheKey(filter, format);
            Func<Task<byte[]>> build = format switch
            {
                "Excel" => () => Task.Run(() => GenerateExcelReportAsync(filter)),
                "CSV" => () => Task.Run(() => GenerateCsvReportAsync(filter)),
                _ => () => Task.Run(() => GeneratePdfReportAsync(filter))
            };

            if (_cache == null) return build();

            var lazy = _cache.GetOrCreate(key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                return new Lazy<Task<byte[]>>(build, LazyThreadSafetyMode.ExecutionAndPublication);
            })!;

            var task = lazy.Value;
            // Don't keep failed builds in cache
            task.ContinueWith(_ => _cache.Remove(key), TaskContinuationOptions.OnlyOnFaulted);
            return task;
        }

        private void WarmInBackground(GPAnalysisReportFilter filter, string format)
        {
            if (_cache == null) return;
            var copy = new GPAnalysisReportFilter
            {
                ShipmentMode = filter.ShipmentMode,
                CustomerId = filter.CustomerId,
                BranchCode = filter.BranchCode,
                SelectedBillNos = filter.SelectedBillNos,
                DateUse = filter.DateUse,
                FromDate = filter.FromDate,
                ToDate = filter.ToDate
            };
            _ = GetOrBuildFileAsync(copy, format).ContinueWith(t =>
                Console.WriteLine($"[GPAnalysisReportService] background {format} build failed: {t.Exception?.GetBaseException().Message}"),
                TaskContinuationOptions.OnlyOnFaulted);
        }

        #endregion

        #region Date Parsing Helper

        private (DateTime fromDate, DateTime toDate, string dateUse) ParseDates(GPAnalysisReportFilter filter)
        {
            string dateUse = "Y";
            // Default FromDate to 3 months ago (Last 3 Months) so default load matches the Quick Range default
            DateTime now = DateTime.Now;
            DateTime fromDate = now.Date.AddMonths(-3);
            DateTime toDate = now.Date;

            string[] formats = { "dd/MM/yyyy", "dd-MM-yyyy", "yyyy-MM-dd", "yyyy/MM/dd", "MM/dd/yyyy", "d/M/yyyy" };

            if (!string.IsNullOrWhiteSpace(filter.FromDate))
            {
                if (DateTime.TryParseExact(filter.FromDate.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fDate) ||
                    DateTime.TryParse(filter.FromDate.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out fDate))
                {
                    fromDate = fDate.Date;
                }
            }

            if (!string.IsNullOrWhiteSpace(filter.ToDate))
            {
                if (DateTime.TryParseExact(filter.ToDate.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var tDate) ||
                    DateTime.TryParse(filter.ToDate.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out tDate))
                {
                    toDate = tDate.Date;
                }
            }

            if (fromDate > toDate)
            {
                fromDate = toDate;
            }

            if (!string.IsNullOrEmpty(filter.DateUse))
            {
                dateUse = filter.DateUse;
            }

            return (fromDate, toDate, dateUse);
        }

        #endregion

        #region Execute Stored Procedure and In-Memory Filtering

        private async Task<List<GPAnalysisReportDTO>> ExecuteStoredProcedureAsync(GPAnalysisReportFilter filter)
        {
            var (fromDate, toDate, dateUse) = ParseDates(filter);

            var customerIds = (filter.CustomerId ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var shipmentModes = (filter.ShipmentMode ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var branchCodes = (filter.BranchCode ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string baseCacheKey = $"GPAnalysedReport2_BASE_{dateUse}_{fromDate:yyyyMMdd}_{toDate:yyyyMMdd}";

            List<GPAnalysisReportDTO>? baseRows = null;
            if (_cache != null && _cache.TryGetValue(baseCacheKey, out List<GPAnalysisReportDTO>? cached) && cached != null)
            {
                baseRows = cached;
            }

            if (baseRows == null)
            {
                await _loadLock.WaitAsync();
                try
                {
                    if (_cache == null || !_cache.TryGetValue(baseCacheKey, out baseRows) || baseRows == null)
                    {
                        using var connection = new SqlConnection(_connectionString);
                        var parameters = new DynamicParameters();
                        parameters.Add("@ShipmentMode", string.Empty);
                        parameters.Add("@CustomerID", string.Empty);
                        parameters.Add("@DateUse", dateUse);
                        parameters.Add("@FromDate", fromDate, DbType.Date);
                        parameters.Add("@ToDate", toDate, DbType.Date);

                        baseRows = (await connection.QueryAsync<GPAnalysisReportDTO>(
                            "GPAnalysedReport2", parameters, commandType: CommandType.StoredProcedure, commandTimeout: 300)).ToList();

                        // Populate BranchCode for cached rows from Documentation & Employee
                        try
                        {
                            var jobNos = baseRows.Where(r => !string.IsNullOrEmpty(r.JobNo)).Select(r => r.JobNo!).Distinct().ToList();
                            if (jobNos.Count > 0)
                            {
                                var branchMapSql = @"
                                    SELECT d.JobNo, ISNULL(e.BranchCode, '01') AS BranchCode
                                    FROM Sep_Documentation d WITH (NOLOCK)
                                    LEFT JOIN HRM_Employee e WITH (NOLOCK) ON d.EmployeeID = e.EmployeeId
                                    WHERE d.JobNo IN @JobNos";

                                // Chunk under SQL Server's 2100-parameter limit and run chunks in parallel connections
                                using var gate = new SemaphoreSlim(Math.Max(2, Environment.ProcessorCount));
                                var chunkTasks = jobNos.Chunk(2000).Select(async chunk =>
                                {
                                    await gate.WaitAsync();
                                    try
                                    {
                                        using var conn = new SqlConnection(_connectionString);
                                        return (await conn.QueryAsync<dynamic>(branchMapSql, new { JobNos = chunk }, commandTimeout: 300)).ToList();
                                    }
                                    finally { gate.Release(); }
                                }).ToList();
                                var branchMapList = (await Task.WhenAll(chunkTasks)).SelectMany(x => x).ToList();
                                var branchDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                foreach (var b in branchMapList)
                                {
                                    string jn = (string)(b.JobNo ?? "");
                                    string bc = (string)(b.BranchCode ?? "");
                                    if (!string.IsNullOrEmpty(jn) && !branchDict.ContainsKey(jn))
                                    {
                                        branchDict[jn] = bc;
                                    }
                                }

                                foreach (var row in baseRows)
                                {
                                    if (!string.IsNullOrEmpty(row.JobNo) && branchDict.TryGetValue(row.JobNo.Trim(), out var bc))
                                    {
                                        row.BranchCode = bc;
                                    }
                                    else
                                    {
                                        row.BranchCode = "01";
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[GPAnalysisReportService - BranchCode Mapping Error]: {ex.Message}");
                        }

                        _cache?.Set(baseCacheKey, baseRows, TimeSpan.FromMinutes(1));
                    }
                }
                finally { _loadLock.Release(); }
            }

            // Work on a copy of the cached list
            var rows = baseRows.ToList();

            // 1. In-memory filter for Customer (supports single and multiple)
            if (customerIds.Count > 0)
            {
                var custSet = new HashSet<string>(customerIds, StringComparer.OrdinalIgnoreCase);
                rows = rows.Where(r => 
                    (!string.IsNullOrEmpty(r.CustomerID) && custSet.Contains(r.CustomerID.Trim())) ||
                    (!string.IsNullOrEmpty(r.CustomerName) && custSet.Contains(r.CustomerName.Trim()))
                ).ToList();
            }

            // 2. In-memory filter for Shipment Mode (supports single and multiple)
            if (shipmentModes.Count > 0)
            {
                var modeSet = new HashSet<string>(shipmentModes, StringComparer.OrdinalIgnoreCase);
                if (_shipmentModeService != null)
                {
                    try
                    {
                        var allModes = await _shipmentModeService.GetAllExpenseTypesAsync();
                        foreach (var m in allModes)
                        {
                            if (!string.IsNullOrEmpty(m.ExpenseTypeID) && modeSet.Contains(m.ExpenseTypeID.Trim()))
                            {
                                if (!string.IsNullOrWhiteSpace(m.ExpenseType)) modeSet.Add(m.ExpenseType.Trim());
                            }
                            else if (!string.IsNullOrEmpty(m.ExpenseType) && modeSet.Contains(m.ExpenseType.Trim()))
                            {
                                if (!string.IsNullOrWhiteSpace(m.ExpenseTypeID)) modeSet.Add(m.ExpenseTypeID.Trim());
                            }
                        }
                    }
                    catch { }
                }

                rows = rows.Where(r => 
                    (!string.IsNullOrEmpty(r.ExpenseTypeID) && modeSet.Contains(r.ExpenseTypeID.Trim())) ||
                    (!string.IsNullOrEmpty(r.ExpenseType) && modeSet.Contains(r.ExpenseType.Trim()))
                ).ToList();
            }

            // 3. In-memory filter for Branch (supports single and multiple)
            if (branchCodes.Count > 0)
            {
                var branchSet = new HashSet<string>(branchCodes, StringComparer.OrdinalIgnoreCase);
                rows = rows.Where(r => !string.IsNullOrEmpty(r.BranchCode) && branchSet.Contains(r.BranchCode.Trim())).ToList();
            }

            // 4. In-memory filter for User-Selected Bills (Checkbox selection)
            if (!string.IsNullOrWhiteSpace(filter.SelectedBillNos))
            {
                var selectedBills = filter.SelectedBillNos
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                if (selectedBills.Count > 0)
                {
                    rows = rows.Where(r => !string.IsNullOrEmpty(r.BillNo) && selectedBills.Contains(r.BillNo.Trim())).ToList();
                }
            }

            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].SlNo = i + 1;
                if (rows[i].TotalBill == 0 && rows[i].TotalBilling != 0)
                {
                    rows[i].TotalBill = rows[i].TotalBilling;
                }
            }

            return rows;
        }

        #endregion

        #region Grid Data Retrieval with Filtering, Sorting, and Pagination

        public async Task<PaginationResponse<GPAnalysisReportDTO>> GetGridDataAsync(GPAnalysisReportFilter filter)
        {
            try
            {
                var allRows = await ExecuteStoredProcedureAsync(filter);

                var query = allRows.AsEnumerable();

                if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
                {
                    var term = filter.SearchTerm.Trim().ToLower();
                    query = query.Where(r =>
                        (r.BillNo != null && r.BillNo.ToLower().Contains(term)) ||
                        (r.JobNo != null && r.JobNo.ToLower().Contains(term)) ||
                        (r.CustomerName != null && r.CustomerName.ToLower().Contains(term)) ||
                        (r.ExpenseType != null && r.ExpenseType.ToLower().Contains(term)) ||
                        (r.BillDate != null && r.BillDate.ToLower().Contains(term))
                    );
                }

                if (!string.IsNullOrWhiteSpace(filter.SortColumn))
                {
                    bool isDesc = string.Equals(filter.SortOrder, "desc", StringComparison.OrdinalIgnoreCase);
                    query = filter.SortColumn.ToLower() switch
                    {
                        "billdate" => isDesc ? query.OrderByDescending(r => r.BillDate) : query.OrderBy(r => r.BillDate),
                        "billno" => isDesc ? query.OrderByDescending(r => r.BillNo) : query.OrderBy(r => r.BillNo),
                        "totalbill" or "totalbilling" => isDesc ? query.OrderByDescending(r => r.TotalBilling) : query.OrderBy(r => r.TotalBilling),
                        "customername" => isDesc ? query.OrderByDescending(r => r.CustomerName) : query.OrderBy(r => r.CustomerName),
                        "billingcommission" => isDesc ? query.OrderByDescending(r => r.BillingCommission) : query.OrderBy(r => r.BillingCommission),
                        "othersbill" => isDesc ? query.OrderByDescending(r => r.OthersBill) : query.OrderBy(r => r.OthersBill),
                        "totalcnfbilling" => isDesc ? query.OrderByDescending(r => r.TotalCNFBilling) : query.OrderBy(r => r.TotalCNFBilling),
                        "billingtransportbill" => isDesc ? query.OrderByDescending(r => r.BillingTransportBill) : query.OrderBy(r => r.BillingTransportBill),
                        "cnfcosting" => isDesc ? query.OrderByDescending(r => r.CNFCosting) : query.OrderBy(r => r.CNFCosting),
                        "costingtransport" => isDesc ? query.OrderByDescending(r => r.CostingTransport) : query.OrderBy(r => r.CostingTransport),
                        "totalcosting" => isDesc ? query.OrderByDescending(r => r.TotalCosting) : query.OrderBy(r => r.TotalCosting),
                        "cnfgp" => isDesc ? query.OrderByDescending(r => r.CNFGP) : query.OrderBy(r => r.CNFGP),
                        "transportgp" => isDesc ? query.OrderByDescending(r => r.TransportGP) : query.OrderBy(r => r.TransportGP),
                        "totalgp" => isDesc ? query.OrderByDescending(r => r.TotalGP) : query.OrderBy(r => r.TotalGP),
                        _ => query
                    };
                }

                int totalRecords = allRows.Count;
                int filteredRecords = query.Count();

                int pageSize = filter.Length ?? 10;
                int startIndex = filter.Start ?? 0;

                List<GPAnalysisReportDTO> pagedData;
                if (pageSize == -1)
                {
                    pagedData = query.ToList();
                }
                else
                {
                    pagedData = query.Skip(startIndex).Take(pageSize).ToList();
                }

                for (int i = 0; i < pagedData.Count; i++)
                {
                    pagedData[i].SlNo = startIndex + i + 1;
                    if (pagedData[i].TotalBill == 0 && pagedData[i].TotalBilling != 0)
                    {
                        pagedData[i].TotalBill = pagedData[i].TotalBilling;
                    }

                    if (pagedData[i].CNFGPPercent == "0.00%" || pagedData[i].CNFGPPercent == "0.00" || pagedData[i].CNFGPPercent == "0%")
                        pagedData[i].CNFGPPercent = "0";
                    if (pagedData[i].TransportGPPercent == "0.00%" || pagedData[i].TransportGPPercent == "0.00" || pagedData[i].TransportGPPercent == "0%")
                        pagedData[i].TransportGPPercent = "0";
                    if (pagedData[i].TotalGPPercent == "0.00%" || pagedData[i].TotalGPPercent == "0.00" || pagedData[i].TotalGPPercent == "0%")
                        pagedData[i].TotalGPPercent = "0";
                }

                return new PaginationResponse<GPAnalysisReportDTO>
                {
                    Data = pagedData,
                    TotalCount = totalRecords,
                    FilteredCount = filteredRecords
                };
            }
            catch (Exception)
            {

                throw;
            }
        }

        #endregion

        #region Summary Calculation

        public async Task<GPAnalysisReportSummaryDTO> GetSummaryAsync(GPAnalysisReportFilter filter)
        {
            var allRows = await ExecuteStoredProcedureAsync(filter);

            int totalBills = allRows.Count;
            decimal netBillValue = allRows.Sum(r => r.TotalBilling);
            decimal totalCosting = allRows.Sum(r => r.TotalCosting);
            decimal profit = allRows.Sum(r => r.TotalGP);
            string gpPercent = (netBillValue > 0 && profit != 0) 
                ? $"{(profit * 100 / netBillValue):F2}%" 
                : "0";

            return new GPAnalysisReportSummaryDTO
            {
                TotalBills = totalBills,
                NetBillValue = netBillValue,
                TotalCosting = totalCosting,
                Profit = profit,
                GPPercent = gpPercent
            };
        }

        #endregion

        #region PDF Report Generation (QuestPDF)

        private static string FormatPdfAmt(decimal value) =>
            value == 0 ? "0" : value.ToString("N2", CultureInfo.InvariantCulture);

        private static string FormatPdfPct(string? pct)
        {
            if (string.IsNullOrWhiteSpace(pct) || pct == "0.00%" || pct == "0.00" || pct == "0%" || pct == "0")
                return "0";
            return pct;
        }

        private static string FormatCalcPct(decimal numerator, decimal denominator)
        {
            if (denominator <= 0 || numerator == 0) return "0";
            decimal pct = numerator * 100 / denominator;
            return pct == 0 ? "0" : $"{pct:F2}%";
        }

        private async Task<(string CompanyName, string CompanyAddress)> GetCompanyInfoAsync(string? branchCode = null)
        {
            try
            {
                using var conn = new SqlConnection(_connectionString);
                var comp = await conn.QueryFirstOrDefaultAsync<dynamic>(
                    "SELECT TOP 1 CompanyName, Address1, Address2, City, Country FROM Core_Company");

                string compName = comp?.CompanyName ?? "Swift Logistic Services Ltd";
                string addr = string.Join(", ", new[] { (string?)comp?.Address1, (string?)comp?.Address2, (string?)comp?.City, (string?)comp?.Country }.Where(x => !string.IsNullOrWhiteSpace(x)));

                if (!string.IsNullOrWhiteSpace(branchCode) && !branchCode.Equals("ALL", StringComparison.OrdinalIgnoreCase))
                {
                    var branch = await conn.QueryFirstOrDefaultAsync<dynamic>(
                        "SELECT BranchName, Address FROM Core_Branch WHERE BranchCode = @BranchCode", new { BranchCode = branchCode });
                    if (branch != null && !string.IsNullOrWhiteSpace((string?)branch.Address))
                    {
                        addr = (string)branch.Address;
                    }
                }

                if (string.IsNullOrWhiteSpace(addr))
                {
                    addr = "21, Hazaribagh, Dhaka-1209";
                }

                return (compName, addr);
            }
            catch
            {
                return ("Swift Logistic Services Ltd", "21, Hazaribagh, Dhaka-1209");
            }
        }

        public async Task<byte[]> GeneratePdfReportAsync(GPAnalysisReportFilter filter)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            var data = await ExecuteStoredProcedureAsync(filter);

            var customerGroups = data
                .GroupBy(x => string.IsNullOrWhiteSpace(x.CustomerName) ? "Unknown Customer" : x.CustomerName.Trim())
                .OrderBy(g => g.Key)
                .ToList();

            string dateRangeStr = !string.IsNullOrWhiteSpace(filter.FromDate) && !string.IsNullOrWhiteSpace(filter.ToDate)
                ? $"{filter.FromDate} - {filter.ToDate}" : "All Dates";

            var logoBytes = GetLogoBytes();
            var (companyName, companyAddress) = await GetCompanyInfoAsync(filter.BranchCode);

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Margin(10);
                    page.Size(PageSizes.A4.Landscape());

                    page.Header().Column(headerCol =>
                    {
                        headerCol.Item().Row(row =>
                        {
                            // Left slot: logo (same as CustomerReport)
                            if (logoBytes != null && logoBytes.Length > 0)
                            {
                                row.ConstantItem(75).AlignTop().Image(logoBytes).FitArea();
                            }

                            // Center: company name / address / report title / date
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().AlignCenter().Text(companyName).FontSize(13).Bold();
                                c.Item().AlignCenter().Text(companyAddress).FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                                c.Item().AlignCenter().Text("GP Analysis Report").FontSize(10.5f).Bold().Underline();
                                c.Item().AlignCenter().PaddingTop(3f).Text($"Date : {dateRangeStr}").FontSize(8f).SemiBold();
                            });

                            // Right slot: empty, same width as logo, to keep center visually aligned
                            if (logoBytes != null && logoBytes.Length > 0)
                            {
                                row.ConstantItem(75);
                            }
                        });
                        headerCol.Item().PaddingBottom(4);
                    });

                    page.Content().Column(col =>
                    {
                        if (customerGroups.Count == 0)
                        {
                            col.Item().Padding(20).AlignCenter().Text("No records found for the selected criteria.").FontSize(9).Italic();
                            return;
                        }

                        foreach (var group in customerGroups)
                        {
                            col.Item().Table(table =>
                            {
                                table.ColumnsDefinition(cols =>
                                {
                                    cols.RelativeColumn(0.8f); // 1. SN.
                                    cols.RelativeColumn(1.5f); // 2. Billing Date
                                    cols.RelativeColumn(2.2f); // 3. Bill No
                                    cols.RelativeColumn(1.7f); // 4. Total Bill
                                    cols.RelativeColumn(1.6f); // 5. Comm.
                                    cols.RelativeColumn(1.5f); // 6. Others
                                    cols.RelativeColumn(1.7f); // 7. TOT (C&F)
                                    cols.RelativeColumn(1.4f); // 8. Transport
                                    cols.RelativeColumn(1.7f); // 9. TOT Bill
                                    cols.RelativeColumn(1.7f); // 10. Rece
                                    cols.RelativeColumn(1.6f); // 11. NON Rece
                                    cols.RelativeColumn(1.7f); // 12. TOT Cost
                                    cols.RelativeColumn(1.2f); // 13. Swift
                                    cols.RelativeColumn(1.4f); // 14. Hair
                                    cols.RelativeColumn(1.4f); // 15. TOT
                                    cols.RelativeColumn(1.7f); // 16. TOT Cost
                                    cols.RelativeColumn(1.6f); // 17. C & F
                                    cols.RelativeColumn(1.5f); // 18. TRANS
                                    cols.RelativeColumn(1.6f); // 19. TOT
                                    cols.RelativeColumn(1.5f); // 20. C & F %
                                    cols.RelativeColumn(1.0f); // 21. TRANS %
                                    cols.RelativeColumn(1.5f); // 22. G. GP %
                                });

                                table.Header(header =>
                                {
                                    // Customer Header: repeats automatically on every new page where this customer's table continues
                                    header.Cell().Row(1).Column(1).ColumnSpan(22).ShowEntire().PaddingTop(4).PaddingBottom(2)
                                        .Text($"Customer: {group.Key}").FontSize(8f).Bold();

                                    // Header Row 1 (Tier 1)
                                    header.Cell().Row(2).Column(1).RowSpan(3).Element(HCell).Text("SN.");
                                    header.Cell().Row(2).Column(2).RowSpan(3).Element(HCell).Text("Billing\nDate");
                                    header.Cell().Row(2).Column(3).RowSpan(3).Element(HCell).Text("Bill No");
                                    header.Cell().Row(2).Column(4).RowSpan(3).Element(HCell).Text("Total Bill\n   (BDT)");
                                    header.Cell().Row(2).Column(5).ColumnSpan(5).Element(HCell).Text("Billing");
                                    header.Cell().Row(2).Column(10).ColumnSpan(7).Element(HCell).Text("Costing");
                                    header.Cell().Row(2).Column(17).ColumnSpan(6).Element(HCell).Text("PNL");

                                    // Header Row 2 (Tier 2)
                                    header.Cell().Row(3).Column(5).ColumnSpan(3).Element(HCell).Text("C & F");
                                    header.Cell().Row(3).Column(8).RowSpan(2).Element(HCell).Text("Transport");
                                    header.Cell().Row(3).Column(9).RowSpan(2).Element(HCell).Text("TOT Bill");
                                    header.Cell().Row(3).Column(10).ColumnSpan(3).Element(HCell).Text("C & F Cost");
                                    header.Cell().Row(3).Column(13).ColumnSpan(3).Element(HCell).Text("Transport Cost");
                                    header.Cell().Row(3).Column(16).RowSpan(2).Element(HCell).Text("TOT Cost");
                                    header.Cell().Row(3).Column(17).ColumnSpan(3).Element(HCell).Text("GP");
                                    header.Cell().Row(3).Column(20).ColumnSpan(3).Element(HCell).Text("GP%");

                                    // Header Row 3 (Tier 3)
                                    header.Cell().Row(4).Column(5).Element(HCell).Text("Comm.");
                                    header.Cell().Row(4).Column(6).Element(HCell).Text("Others");
                                    header.Cell().Row(4).Column(7).Element(HCell).Text("TOT");
                                    header.Cell().Row(4).Column(10).Element(HCell).Text("Rece");
                                    header.Cell().Row(4).Column(11).Element(HCell).Text("NON Rece");
                                    header.Cell().Row(4).Column(12).Element(HCell).Text("TOT Cost");
                                    header.Cell().Row(4).Column(13).Element(HCell).Text("Swift");
                                    header.Cell().Row(4).Column(14).Element(HCell).Text("Hair");
                                    header.Cell().Row(4).Column(15).Element(HCell).Text("TOT");
                                    header.Cell().Row(4).Column(17).Element(HCell).Text("C & F");
                                    header.Cell().Row(4).Column(18).Element(HCell).Text("TRANS");
                                    header.Cell().Row(4).Column(19).Element(HCell).Text("TOT");
                                    header.Cell().Row(4).Column(20).Element(HCell).Text("C & F");
                                    header.Cell().Row(4).Column(21).Element(HCell).Text("TRANS");
                                    header.Cell().Row(4).Column(22).Element(HCell).Text("G. GP");
                                });

                                // Data Rows
                                int sl = 1;
                                foreach (var r in group)
                                {
                                    table.Cell().Element(DCell).AlignCenter().Text(sl++.ToString());
                                    table.Cell().Element(DCell).AlignCenter().Text(r.BillDate ?? "");
                                    table.Cell().Element(DCell).AlignLeft().Text(r.BillNo ?? "");
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.TotalBill));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.BillingCommission));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.OthersBill));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.TotalCNFBilling));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.BillingTransportBill));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.TotalBilling));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.CostingReceptableAmount));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.CostingNonReceptableAmount));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.CNFCosting));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.CostingSwiftTransportAmount));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.CostingHairTransportAmount));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.CostingTransport));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.TotalCosting));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.CNFGP));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.TransportGP));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfAmt(r.TotalGP));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfPct(r.CNFGPPercent));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfPct(r.TransportGPPercent));
                                    table.Cell().Element(DCell).AlignRight().Text(FormatPdfPct(r.TotalGPPercent));
                                }

                                // Customer Subtotal Row
                                var cTotalBill = group.Sum(x => x.TotalBill);
                                var cComm = group.Sum(x => x.BillingCommission);
                                var cOthers = group.Sum(x => x.OthersBill);
                                var cTotCnf = group.Sum(x => x.TotalCNFBilling);
                                var cTransBill = group.Sum(x => x.BillingTransportBill);
                                var cTotBill = group.Sum(x => x.TotalBilling);
                                var cCostRece = group.Sum(x => x.CostingReceptableAmount);
                                var cCostNonRece = group.Sum(x => x.CostingNonReceptableAmount);
                                var cCnfCosting = group.Sum(x => x.CNFCosting);
                                var cCostSwift = group.Sum(x => x.CostingSwiftTransportAmount);
                                var cCostHair = group.Sum(x => x.CostingHairTransportAmount);
                                var cCostTrans = group.Sum(x => x.CostingTransport);
                                var cTotCost = group.Sum(x => x.TotalCosting);
                                var cCnfGp = group.Sum(x => x.CNFGP);
                                var cTransGp = group.Sum(x => x.TransportGP);
                                var cTotGp = group.Sum(x => x.TotalGP);
                                string cCnfGpPct = FormatCalcPct(cCnfGp, cTotCnf);
                                string cTransGpPct = FormatCalcPct(cTransGp, cTransBill);
                                string cTotGpPct = FormatCalcPct(cTotGp, cTotBill);

                                table.Cell().ColumnSpan(3).Element(SubtotalCell).AlignRight().Text("Sub Total:").Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cTotalBill)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cComm)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cOthers)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cTotCnf)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cTransBill)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cTotBill)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cCostRece)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cCostNonRece)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cCnfCosting)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cCostSwift)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cCostHair)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cCostTrans)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cTotCost)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cCnfGp)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cTransGp)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(FormatPdfAmt(cTotGp)).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(cCnfGpPct).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(cTransGpPct).Bold();
                                table.Cell().Element(SubtotalCell).AlignRight().Text(cTotGpPct).Bold();
                            });
                        }

                        // Grand Total Table
                        if (data.Count > 0)
                        {
                            var gTotalBill = data.Sum(x => x.TotalBill);
                            var gComm = data.Sum(x => x.BillingCommission);
                            var gOthers = data.Sum(x => x.OthersBill);
                            var gTotCnf = data.Sum(x => x.TotalCNFBilling);
                            var gTransBill = data.Sum(x => x.BillingTransportBill);
                            var gTotBill = data.Sum(x => x.TotalBilling);
                            var gCostRece = data.Sum(x => x.CostingReceptableAmount);
                            var gCostNonRece = data.Sum(x => x.CostingNonReceptableAmount);
                            var gCnfCosting = data.Sum(x => x.CNFCosting);
                            var gCostSwift = data.Sum(x => x.CostingSwiftTransportAmount);
                            var gCostHair = data.Sum(x => x.CostingHairTransportAmount);
                            var gCostTrans = data.Sum(x => x.CostingTransport);
                            var gTotCost = data.Sum(x => x.TotalCosting);
                            var gCnfGp = data.Sum(x => x.CNFGP);
                            var gTransGp = data.Sum(x => x.TransportGP);
                            var gTotGp = data.Sum(x => x.TotalGP);
                            string gCnfGpPct = FormatCalcPct(gCnfGp, gTotCnf);
                            string gTransGpPct = FormatCalcPct(gTransGp, gTransBill);
                            string gTotGpPct = FormatCalcPct(gTotGp, gTotBill);

                            col.Item().PaddingTop(6).Table(table =>
                            {
                                table.ColumnsDefinition(cols =>
                                {
                                    cols.RelativeColumn(0.8f); // 1. SN.
                                    cols.RelativeColumn(1.5f); // 2. Billing Date
                                    cols.RelativeColumn(2.2f); // 3. Bill No
                                    cols.RelativeColumn(1.7f); // 4. Total Bill
                                    cols.RelativeColumn(1.6f); // 5. Comm.
                                    cols.RelativeColumn(1.5f); // 6. Others
                                    cols.RelativeColumn(1.7f); // 7. TOT (C&F)
                                    cols.RelativeColumn(1.4f); // 8. Transport
                                    cols.RelativeColumn(1.7f); // 9. TOT Bill
                                    cols.RelativeColumn(1.7f); // 10. Rece
                                    cols.RelativeColumn(1.6f); // 11. NON Rece
                                    cols.RelativeColumn(1.7f); // 12. TOT Cost
                                    cols.RelativeColumn(1.2f); // 13. Swift
                                    cols.RelativeColumn(1.4f); // 14. Hair
                                    cols.RelativeColumn(1.4f); // 15. TOT
                                    cols.RelativeColumn(1.7f); // 16. TOT Cost
                                    cols.RelativeColumn(1.6f); // 17. C & F
                                    cols.RelativeColumn(1.5f); // 18. TRANS
                                    cols.RelativeColumn(1.6f); // 19. TOT
                                    cols.RelativeColumn(1.5f); // 20. C & F %
                                    cols.RelativeColumn(1.0f); // 21. TRANS %
                                    cols.RelativeColumn(1.5f); // 22. G. GP %
                                });
                                
                                table.Cell().ColumnSpan(3).Element(GrandTotalCell).AlignRight().Text("Grand Total:").Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gTotalBill)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gComm)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gOthers)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gTotCnf)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gTransBill)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gTotBill)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gCostRece)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gCostNonRece)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gCnfCosting)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gCostSwift)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gCostHair)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gCostTrans)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gTotCost)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gCnfGp)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gTransGp)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(FormatPdfAmt(gTotGp)).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(gCnfGpPct).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(gTransGpPct).Bold();
                                table.Cell().Element(GrandTotalCell).AlignRight().Text(gTotGpPct).Bold();
                            });
                        }
                    });

                    page.Footer().Row(r =>
                    {
                        r.RelativeItem().Text($"Print Date : {DateTime.Now:d/M/yyyy HH:mm:ss}").FontSize(6.5f);
                        r.RelativeItem().AlignCenter().Text($"GCTL Infosys – C&F System").FontSize(6.5f);
                        r.RelativeItem().AlignRight().Text(t =>
                        {
                            t.Span("Page ").FontSize(6.5f);
                            t.CurrentPageNumber().FontSize(6.5f);
                            t.Span(" of ").FontSize(6.5f);
                            t.TotalPages().FontSize(6.5f);
                        });
                    });
                });
            });

            return doc.GeneratePdf();
        }

        private static IContainer HCell(IContainer container) =>
            container.ShowEntire()
                     .Border(0.4f).BorderColor(Colors.Grey.Lighten2)
                   //.Background(Colors.Grey.Lighten4)
                     .PaddingVertical(2.5f).PaddingHorizontal(1)
                     .AlignCenter().AlignMiddle()
                     .DefaultTextStyle(x => x.FontSize(5.7f).Bold().FontColor(Colors.Black));

        private static IContainer DCell(IContainer container) =>
            container.ShowEntire()
                     .Border(0.3f).BorderColor(Colors.Grey.Lighten2)
                     .PaddingVertical(2.5f).PaddingHorizontal(1).PaddingRight(1.5f)
                     .AlignMiddle()
                     .DefaultTextStyle(x => x.FontSize(5.7f).FontColor(Colors.Black));

        private static IContainer SubtotalCell(IContainer container) =>
            container.ShowEntire()
                     .Border(0.4f).BorderColor(Colors.Grey.Lighten2)
                   //.Background(Colors.Grey.Lighten3)
                     .PaddingVertical(1.5f).PaddingHorizontal(1).PaddingRight(1.5f)
                     .AlignMiddle()
                     .DefaultTextStyle(x => x.FontSize(5.7f).Bold().FontColor(Colors.Black));

        private static IContainer GrandTotalCell(IContainer container) =>
            container.ShowEntire()
                     .Border(0.5f).BorderColor(Colors.Grey.Lighten2)
                   //.Background(Colors.Grey.Lighten2)
                     .PaddingVertical(1.8f).PaddingHorizontal(1).PaddingRight(1.5f)
                     .AlignMiddle()
                     .DefaultTextStyle(x => x.FontSize(5.7f).Bold().FontColor(Colors.Black));

        #endregion

        #region Excel Report Generation (ClosedXML)

        public async Task<byte[]> GenerateExcelReportAsync(GPAnalysisReportFilter filter)
        {
            var data = await ExecuteStoredProcedureAsync(filter);

            var customerGroups = data
                .GroupBy(x => string.IsNullOrWhiteSpace(x.CustomerName) ? "Unknown Customer" : x.CustomerName.Trim())
                .OrderBy(g => g.Key)
                .ToList();

            string dateRangeStr = !string.IsNullOrWhiteSpace(filter.FromDate) && !string.IsNullOrWhiteSpace(filter.ToDate)
                ? $"{filter.FromDate} - {filter.ToDate}" : "All Dates";

            var (companyName, companyAddress) = await GetCompanyInfoAsync(filter.BranchCode);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("GP Analysis Report");

            // Page title block
            ws.Cell(1, 1).Value = companyName;
            ws.Range(1, 1, 1, 22).Merge().Style.Font.Bold = true;
            ws.Range(1, 1, 1, 22).Style.Font.FontSize = 14;
            ws.Range(1, 1, 1, 22).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(2, 1).Value = companyAddress;
            ws.Range(2, 1, 2, 22).Merge().Style.Font.FontSize = 10;
            ws.Range(2, 1, 2, 22).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(3, 1).Value = "GP Analysis Report";
            ws.Range(3, 1, 3, 22).Merge().Style.Font.Bold = true;
            ws.Range(3, 1, 3, 22).Style.Font.FontSize = 12;
            ws.Range(3, 1, 3, 22).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(4, 1).Value = $"Date : {dateRangeStr}";
            ws.Range(4, 1, 4, 22).Merge().Style.Font.Bold = true;
            ws.Range(4, 1, 4, 22).Style.Font.FontSize = 10;
            ws.Range(4, 1, 4, 22).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            // Embed logo at top-left (same as CustomerReport)
            var logoBytes = GetLogoBytes();
            if (logoBytes != null && logoBytes.Length > 0)
            {
                ws.Row(1).Height = 20;
                ws.Row(2).Height = 16;
                ws.Row(3).Height = 18;

                try
                {
                    using var logoStream = new MemoryStream(logoBytes);
                    var logoPicture = ws.AddPicture(logoStream)
                        .MoveTo(ws.Cell(1, 1), 4, 14);
                    logoPicture.Width = 90;
                    logoPicture.Height = 32;
                }
                catch
                {
                    // Fallback gracefully without throwing if the image can't be embedded
                }
            }

            int rowIdx = 6;

            foreach (var group in customerGroups)
            {
                // Customer row
                ws.Cell(rowIdx, 1).Value = $"Customer: {group.Key}";
                var custRange = ws.Range(rowIdx, 1, rowIdx, 22);
                custRange.Merge();
                custRange.Style.Font.Bold = true;
                custRange.Style.Font.FontSize = 11;
              //  custRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
                custRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                rowIdx++;

                // Table 3-tier header
                int h1 = rowIdx;
                int h2 = rowIdx + 1;
                int h3 = rowIdx + 2;

                ws.Range(h1, 1, h3, 1).Merge().Value = "SN.";
                ws.Range(h1, 2, h3, 2).Merge().Value = "Billing Date";
                ws.Range(h1, 3, h3, 3).Merge().Value = "Bill No";
                ws.Range(h1, 4, h3, 4).Merge().Value = "Total Bill (BDT)";

                ws.Range(h1, 5, h1, 9).Merge().Value = "Billing";
                ws.Range(h1, 10, h1, 16).Merge().Value = "Costing";
                ws.Range(h1, 17, h1, 22).Merge().Value = "PNL";

                ws.Range(h2, 5, h2, 7).Merge().Value = "C & F";
                ws.Range(h2, 8, h3, 8).Merge().Value = "Transport";
                ws.Range(h2, 9, h3, 9).Merge().Value = "TOT Bill";

                ws.Range(h2, 10, h2, 12).Merge().Value = "C & F Cost";
                ws.Range(h2, 13, h2, 15).Merge().Value = "Transport Cost";
                ws.Range(h2, 16, h3, 16).Merge().Value = "TOT Cost";

                ws.Range(h2, 17, h2, 19).Merge().Value = "GP";
                ws.Range(h2, 20, h2, 22).Merge().Value = "GP%";

                ws.Cell(h3, 5).Value = "Comm.";
                ws.Cell(h3, 6).Value = "Others";
                ws.Cell(h3, 7).Value = "TOT";
                ws.Cell(h3, 10).Value = "Rece";
                ws.Cell(h3, 11).Value = "NON Rece";
                ws.Cell(h3, 12).Value = "TOT Cost";
                ws.Cell(h3, 13).Value = "Swift";
                ws.Cell(h3, 14).Value = "Hair";
                ws.Cell(h3, 15).Value = "TOT";
                ws.Cell(h3, 17).Value = "C & F";
                ws.Cell(h3, 18).Value = "TRANS";
                ws.Cell(h3, 19).Value = "TOT";
                ws.Cell(h3, 20).Value = "C & F";
                ws.Cell(h3, 21).Value = "TRANS";
                ws.Cell(h3, 22).Value = "G. GP";

                var headerRange = ws.Range(h1, 1, h3, 22);
                headerRange.Style.Font.Bold = true;
                headerRange.Style.Font.FontSize = 9;
                headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
               // headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

                rowIdx += 3;

                // Data rows
                int sl = 1;
                int dataStartRow = rowIdx;
                foreach (var r in group)
                {
                    ws.Cell(rowIdx, 1).Value = sl++;
                    ws.Cell(rowIdx, 2).Value = r.BillDate;
                    ws.Cell(rowIdx, 3).Value = r.BillNo;

                    SetNum(ws.Cell(rowIdx, 4), r.TotalBill);
                    SetNum(ws.Cell(rowIdx, 5), r.BillingCommission);
                    SetNum(ws.Cell(rowIdx, 6), r.OthersBill);
                    SetNum(ws.Cell(rowIdx, 7), r.TotalCNFBilling);
                    SetNum(ws.Cell(rowIdx, 8), r.BillingTransportBill);
                    SetNum(ws.Cell(rowIdx, 9), r.TotalBilling);
                    SetNum(ws.Cell(rowIdx, 10), r.CostingReceptableAmount);
                    SetNum(ws.Cell(rowIdx, 11), r.CostingNonReceptableAmount);
                    SetNum(ws.Cell(rowIdx, 12), r.CNFCosting);
                    SetNum(ws.Cell(rowIdx, 13), r.CostingSwiftTransportAmount);
                    SetNum(ws.Cell(rowIdx, 14), r.CostingHairTransportAmount);
                    SetNum(ws.Cell(rowIdx, 15), r.CostingTransport);
                    SetNum(ws.Cell(rowIdx, 16), r.TotalCosting);
                    SetNum(ws.Cell(rowIdx, 17), r.CNFGP);
                    SetNum(ws.Cell(rowIdx, 18), r.TransportGP);
                    SetNum(ws.Cell(rowIdx, 19), r.TotalGP);

                    ws.Cell(rowIdx, 20).Value = FormatPdfPct(r.CNFGPPercent);
                    ws.Cell(rowIdx, 21).Value = FormatPdfPct(r.TransportGPPercent);
                    ws.Cell(rowIdx, 22).Value = FormatPdfPct(r.TotalGPPercent);

                    rowIdx++;
                }

                // Style the whole data block at once (much faster than per-row/per-cell styling)
                if (rowIdx > dataStartRow)
                {
                    int dataEndRow = rowIdx - 1;
                    var dataRange = ws.Range(dataStartRow, 1, dataEndRow, 22);
                    dataRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    dataRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
                    dataRange.Style.Font.FontSize = 8.5;
                    ws.Range(dataStartRow, 1, dataEndRow, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    ws.Range(dataStartRow, 3, dataEndRow, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                    ws.Range(dataStartRow, 20, dataEndRow, 22).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }

                // Customer Subtotal
                var subRange = ws.Range(rowIdx, 1, rowIdx, 3);
                subRange.Merge().Value = "Customer Total:";
                subRange.Style.Font.Bold = true;
                subRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                var cTotalBill = group.Sum(x => x.TotalBill);
                var cComm = group.Sum(x => x.BillingCommission);
                var cOthers = group.Sum(x => x.OthersBill);
                var cTotCnf = group.Sum(x => x.TotalCNFBilling);
                var cTransBill = group.Sum(x => x.BillingTransportBill);
                var cTotBill = group.Sum(x => x.TotalBilling);
                var cCostRece = group.Sum(x => x.CostingReceptableAmount);
                var cCostNonRece = group.Sum(x => x.CostingNonReceptableAmount);
                var cCnfCosting = group.Sum(x => x.CNFCosting);
                var cCostSwift = group.Sum(x => x.CostingSwiftTransportAmount);
                var cCostHair = group.Sum(x => x.CostingHairTransportAmount);
                var cCostTrans = group.Sum(x => x.CostingTransport);
                var cTotCost = group.Sum(x => x.TotalCosting);
                var cCnfGp = group.Sum(x => x.CNFGP);
                var cTransGp = group.Sum(x => x.TransportGP);
                var cTotGp = group.Sum(x => x.TotalGP);
                string cCnfGpPct = FormatCalcPct(cCnfGp, cTotCnf);
                string cTransGpPct = FormatCalcPct(cTransGp, cTransBill);
                string cTotGpPct = FormatCalcPct(cTotGp, cTotBill);

                SetNum(ws.Cell(rowIdx, 4), cTotalBill);
                SetNum(ws.Cell(rowIdx, 5), cComm);
                SetNum(ws.Cell(rowIdx, 6), cOthers);
                SetNum(ws.Cell(rowIdx, 7), cTotCnf);
                SetNum(ws.Cell(rowIdx, 8), cTransBill);
                SetNum(ws.Cell(rowIdx, 9), cTotBill);
                SetNum(ws.Cell(rowIdx, 10), cCostRece);
                SetNum(ws.Cell(rowIdx, 11), cCostNonRece);
                SetNum(ws.Cell(rowIdx, 12), cCnfCosting);
                SetNum(ws.Cell(rowIdx, 13), cCostSwift);
                SetNum(ws.Cell(rowIdx, 14), cCostHair);
                SetNum(ws.Cell(rowIdx, 15), cCostTrans);
                SetNum(ws.Cell(rowIdx, 16), cTotCost);
                SetNum(ws.Cell(rowIdx, 17), cCnfGp);
                SetNum(ws.Cell(rowIdx, 18), cTransGp);
                SetNum(ws.Cell(rowIdx, 19), cTotGp);

                ws.Cell(rowIdx, 20).Value = cCnfGpPct;
                ws.Cell(rowIdx, 20).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(rowIdx, 21).Value = cTransGpPct;
                ws.Cell(rowIdx, 21).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(rowIdx, 22).Value = cTotGpPct;
                ws.Cell(rowIdx, 22).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                var subRowRange = ws.Range(rowIdx, 1, rowIdx, 22);
                subRowRange.Style.Font.Bold = true;
                subRowRange.Style.Font.FontSize = 9;
               // subRowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
                subRowRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                subRowRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

                rowIdx += 2;
            }

            // Grand Total Row
            if (data.Count > 0)
            {
                var gRange = ws.Range(rowIdx, 1, rowIdx, 3);
                gRange.Merge().Value = "Grand Total:";
                gRange.Style.Font.Bold = true;
                gRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                var gTotalBill = data.Sum(x => x.TotalBill);
                var gComm = data.Sum(x => x.BillingCommission);
                var gOthers = data.Sum(x => x.OthersBill);
                var gTotCnf = data.Sum(x => x.TotalCNFBilling);
                var gTransBill = data.Sum(x => x.BillingTransportBill);
                var gTotBill = data.Sum(x => x.TotalBilling);
                var gCostRece = data.Sum(x => x.CostingReceptableAmount);
                var gCostNonRece = data.Sum(x => x.CostingNonReceptableAmount);
                var gCnfCosting = data.Sum(x => x.CNFCosting);
                var gCostSwift = data.Sum(x => x.CostingSwiftTransportAmount);
                var gCostHair = data.Sum(x => x.CostingHairTransportAmount);
                var gCostTrans = data.Sum(x => x.CostingTransport);
                var gTotCost = data.Sum(x => x.TotalCosting);
                var gCnfGp = data.Sum(x => x.CNFGP);
                var gTransGp = data.Sum(x => x.TransportGP);
                var gTotGp = data.Sum(x => x.TotalGP);
                string gCnfGpPct = FormatCalcPct(gCnfGp, gTotCnf);
                string gTransGpPct = FormatCalcPct(gTransGp, gTransBill);
                string gTotGpPct = FormatCalcPct(gTotGp, gTotBill);

                SetNum(ws.Cell(rowIdx, 4), gTotalBill);
                SetNum(ws.Cell(rowIdx, 5), gComm);
                SetNum(ws.Cell(rowIdx, 6), gOthers);
                SetNum(ws.Cell(rowIdx, 7), gTotCnf);
                SetNum(ws.Cell(rowIdx, 8), gTransBill);
                SetNum(ws.Cell(rowIdx, 9), gTotBill);
                SetNum(ws.Cell(rowIdx, 10), gCostRece);
                SetNum(ws.Cell(rowIdx, 11), gCostNonRece);
                SetNum(ws.Cell(rowIdx, 12), gCnfCosting);
                SetNum(ws.Cell(rowIdx, 13), gCostSwift);
                SetNum(ws.Cell(rowIdx, 14), gCostHair);
                SetNum(ws.Cell(rowIdx, 15), gCostTrans);
                SetNum(ws.Cell(rowIdx, 16), gTotCost);
                SetNum(ws.Cell(rowIdx, 17), gCnfGp);
                SetNum(ws.Cell(rowIdx, 18), gTransGp);
                SetNum(ws.Cell(rowIdx, 19), gTotGp);

                ws.Cell(rowIdx, 20).Value = gCnfGpPct;
                ws.Cell(rowIdx, 20).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(rowIdx, 21).Value = gTransGpPct;
                ws.Cell(rowIdx, 21).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(rowIdx, 22).Value = gTotGpPct;
                ws.Cell(rowIdx, 22).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                var gRowRange = ws.Range(rowIdx, 1, rowIdx, 22);
                gRowRange.Style.Font.Bold = true;
                gRowRange.Style.Font.FontSize = 9.5;
               // gRowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#CBD5E1");
                gRowRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                gRowRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            }

            // Column widths (explicit; AdjustToContents is skewed by merged title/customer rows)
            ws.Column(1).Width = 6;    // SN.
            ws.Column(2).Width = 11;   // Billing Date
            ws.Column(3).Width = 24;   // Bill No
            ws.Column(4).Width = 13;   // Total Bill (BDT)

            // Billing
            ws.Column(5).Width = 12;   // Comm.
            ws.Column(6).Width = 13;   // Others
            ws.Column(7).Width = 13;   // C&F TOT
            ws.Column(8).Width = 10;   // Transport
            ws.Column(9).Width = 13;   // TOT Bill

            // Costing
            ws.Column(10).Width = 12;  // Rece
            ws.Column(11).Width = 12;  // NON Rece
            ws.Column(12).Width = 13;  // C&F TOT Cost
            ws.Column(13).Width = 8;  // Swift
            ws.Column(14).Width = 11;  // Hair
            ws.Column(15).Width = 11;  // Transport TOT
            ws.Column(16).Width = 13;  // TOT Cost

            // PNL
            ws.Column(17).Width = 13;  // GP C&F
            ws.Column(18).Width = 10;  // GP TRANS
            ws.Column(19).Width = 12;  // GP TOT
            ws.Column(20).Width = 7;  // GP% C&F
            ws.Column(21).Width = 7;  // GP% TRANS 
            ws.Column(22).Width = 7;  // G. GP%

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return ms.ToArray();
        }

        private static void SetNum(IXLCell cell, decimal value)
        {
            if (value == 0)
            {
                cell.Value = 0;
                cell.Style.NumberFormat.Format = "0";
            }
            else
            {
                cell.Value = value;
                cell.Style.NumberFormat.Format = "#,##0.00;(#,##0.00);0";
            }
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }

        #endregion

        #region CSV Report Generation

        public async Task<byte[]> GenerateCsvReportAsync(GPAnalysisReportFilter filter)
        {
            filter ??= new GPAnalysisReportFilter();
            var data = await ExecuteStoredProcedureAsync(filter);
            var (companyName, companyAddress) = await GetCompanyInfoAsync(filter.BranchCode);

            using var memoryStream = new MemoryStream();
            using (var writer = new StreamWriter(memoryStream, new System.Text.UTF8Encoding(true)))
            {
                await WriteGpAnalysisCsvAsync(writer, data, filter, companyName, companyAddress);
                await writer.FlushAsync();
            }
            return memoryStream.ToArray();
        }

        private static string PadCenter(string text, int width)
        {
            text ??= "";
            if (text.Length >= width) return text;
            int total = width - text.Length;
            int left = total / 2;
            int right = total - left;
            return new string(' ', left) + text + new string(' ', right);
        }

        private static string PadLeftAligned(string text, int width)
        {
            text ??= "";
            string padded = " " + text;
            if (padded.Length >= width) return padded;
            return padded.PadRight(width);
        }

        private static string PadRightAligned(string text, int width)
        {
            text ??= "";
            string padded = text + " ";
            if (padded.Length >= width) return padded;
            return padded.PadLeft(width);
        }

        private static string FormatCsvCell(string? text, int colIdx, int width, bool isHeader = false)
        {
            text = (text ?? "").Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ").Trim();
            if (isHeader)
            {
                return PadCenter(text, width);
            }

            // colIdx 0: SN -> Center
            // colIdx 1: Billing Date -> Center
            // colIdx 2: Bill No -> Left
            // colIdx 3..18: Amounts -> Right
            // colIdx 19..21: Percentages -> Right
            if (colIdx == 0 || colIdx == 1)
            {
                return PadCenter(text, width);
            }
            else if (colIdx == 2)
            {
                return PadLeftAligned(text, width);
            }
            else
            {
                return PadRightAligned(text, width);
            }
        }

        private static string BuildCenteredCsvHeaderRow(string text, int totalCols, int totalTableWidth)
        {
            string centered = PadCenter(text, totalTableWidth);
            return $"{EscapeCsv(centered)}{new string(',', totalCols - 1)}";
        }

        private static string BuildCustomerCsvRow(string customerTitle, int totalCols)
        {
            return $"{EscapeCsv(customerTitle)}{new string(',', totalCols - 1)}";
        }

        private static string FormatAmt(decimal value) => value == 0 ? "0" : value.ToString("#,##0.00", CultureInfo.InvariantCulture);

        private static async Task WriteGpAnalysisCsvAsync(StreamWriter writer, List<GPAnalysisReportDTO> data, GPAnalysisReportFilter filter, string companyName, string companyAddress)
        {
            var headers = new[]
            {
                "SN.", "Billing Date", "Bill No", "Total Bill (BDT)",
                "Comm.", "Others", "C&F TOT", "Transport Bill", "TOT Bill",
                "Rece", "NON Rece", "C&F TOT Cost", "Swift", "Hair", "Transport TOT Cost", "TOT Cost",
                "GP C&F", "GP TRANS", "GP TOT", "GP% C&F", "GP% TRANS", "G. GP%"
            };

            int totalCols = headers.Length;
            int[] colWidths = new int[totalCols];

            for (int c = 0; c < totalCols; c++)
            {
                colWidths[c] = headers[c].Length;
            }

            var customerGroups = data
                .GroupBy(x => string.IsNullOrWhiteSpace(x.CustomerName) ? "Unknown Customer" : x.CustomerName.Trim())
                .OrderBy(g => g.Key)
                .ToList();

            var preparedGroups = new List<(string CustomerName, int Count, List<string[]> Rows, string[] SubTotalRow)>();

            foreach (var group in customerGroups)
            {
                var groupRows = new List<string[]>();
                int sl = 1;
                foreach (var r in group)
                {
                    var row = new[]
                    {
                        (sl++).ToString(),
                        r.BillDate ?? "",
                        r.BillNo ?? "",
                        FormatAmt(r.TotalBill),
                        FormatAmt(r.BillingCommission),
                        FormatAmt(r.OthersBill),
                        FormatAmt(r.TotalCNFBilling),
                        FormatAmt(r.BillingTransportBill),
                        FormatAmt(r.TotalBilling),
                        FormatAmt(r.CostingReceptableAmount),
                        FormatAmt(r.CostingNonReceptableAmount),
                        FormatAmt(r.CNFCosting),
                        FormatAmt(r.CostingSwiftTransportAmount),
                        FormatAmt(r.CostingHairTransportAmount),
                        FormatAmt(r.CostingTransport),
                        FormatAmt(r.TotalCosting),
                        FormatAmt(r.CNFGP),
                        FormatAmt(r.TransportGP),
                        FormatAmt(r.TotalGP),
                        FormatPdfPct(r.CNFGPPercent),
                        FormatPdfPct(r.TransportGPPercent),
                        FormatPdfPct(r.TotalGPPercent)
                    };

                    for (int c = 0; c < totalCols; c++)
                    {
                        string cleanVal = (row[c] ?? "").Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ").Trim();
                        row[c] = cleanVal;
                        if (cleanVal.Length > colWidths[c])
                        {
                            colWidths[c] = cleanVal.Length;
                        }
                    }

                    groupRows.Add(row);
                }

                // Customer subtotals
                var cTotalBill = group.Sum(x => x.TotalBill);
                var cComm = group.Sum(x => x.BillingCommission);
                var cOthers = group.Sum(x => x.OthersBill);
                var cTotCnf = group.Sum(x => x.TotalCNFBilling);
                var cTransBill = group.Sum(x => x.BillingTransportBill);
                var cTotBill = group.Sum(x => x.TotalBilling);
                var cCostRece = group.Sum(x => x.CostingReceptableAmount);
                var cCostNonRece = group.Sum(x => x.CostingNonReceptableAmount);
                var cCnfCosting = group.Sum(x => x.CNFCosting);
                var cCostSwift = group.Sum(x => x.CostingSwiftTransportAmount);
                var cCostHair = group.Sum(x => x.CostingHairTransportAmount);
                var cCostTrans = group.Sum(x => x.CostingTransport);
                var cTotCost = group.Sum(x => x.TotalCosting);
                var cCnfGp = group.Sum(x => x.CNFGP);
                var cTransGp = group.Sum(x => x.TransportGP);
                var cTotGp = group.Sum(x => x.TotalGP);
                string cCnfGpPct = FormatCalcPct(cCnfGp, cTotCnf);
                string cTransGpPct = FormatCalcPct(cTransGp, cTransBill);
                string cTotGpPct = FormatCalcPct(cTotGp, cTotBill);

                var subTotalRow = new[]
                {
                    "Customer Total:",
                    "",
                    "",
                    FormatAmt(cTotalBill),
                    FormatAmt(cComm),
                    FormatAmt(cOthers),
                    FormatAmt(cTotCnf),
                    FormatAmt(cTransBill),
                    FormatAmt(cTotBill),
                    FormatAmt(cCostRece),
                    FormatAmt(cCostNonRece),
                    FormatAmt(cCnfCosting),
                    FormatAmt(cCostSwift),
                    FormatAmt(cCostHair),
                    FormatAmt(cCostTrans),
                    FormatAmt(cTotCost),
                    FormatAmt(cCnfGp),
                    FormatAmt(cTransGp),
                    FormatAmt(cTotGp),
                    cCnfGpPct,
                    cTransGpPct,
                    cTotGpPct
                };

                for (int c = 0; c < totalCols; c++)
                {
                    string cleanVal = (subTotalRow[c] ?? "").Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ").Trim();
                    subTotalRow[c] = cleanVal;
                    if (cleanVal.Length > colWidths[c])
                    {
                        colWidths[c] = cleanVal.Length;
                    }
                }

                preparedGroups.Add((group.Key, group.Count(), groupRows, subTotalRow));
            }

            // Grand totals
            var gTotalBill = data.Sum(x => x.TotalBill);
            var gComm = data.Sum(x => x.BillingCommission);
            var gOthers = data.Sum(x => x.OthersBill);
            var gTotCnf = data.Sum(x => x.TotalCNFBilling);
            var gTransBill = data.Sum(x => x.BillingTransportBill);
            var gTotBill = data.Sum(x => x.TotalBilling);
            var gCostRece = data.Sum(x => x.CostingReceptableAmount);
            var gCostNonRece = data.Sum(x => x.CostingNonReceptableAmount);
            var gCnfCosting = data.Sum(x => x.CNFCosting);
            var gCostSwift = data.Sum(x => x.CostingSwiftTransportAmount);
            var gCostHair = data.Sum(x => x.CostingHairTransportAmount);
            var gCostTrans = data.Sum(x => x.CostingTransport);
            var gTotCost = data.Sum(x => x.TotalCosting);
            var gCnfGp = data.Sum(x => x.CNFGP);
            var gTransGp = data.Sum(x => x.TransportGP);
            var gTotGp = data.Sum(x => x.TotalGP);
            string gCnfGpPct = FormatCalcPct(gCnfGp, gTotCnf);
            string gTransGpPct = FormatCalcPct(gTransGp, gTransBill);
            string gTotGpPct = FormatCalcPct(gTotGp, gTotBill);

            var grandTotalRow = new[]
            {
                "Grand Total:",
                "",
                "",
                FormatAmt(gTotalBill),
                FormatAmt(gComm),
                FormatAmt(gOthers),
                FormatAmt(gTotCnf),
                FormatAmt(gTransBill),
                FormatAmt(gTotBill),
                FormatAmt(gCostRece),
                FormatAmt(gCostNonRece),
                FormatAmt(gCnfCosting),
                FormatAmt(gCostSwift),
                FormatAmt(gCostHair),
                FormatAmt(gCostTrans),
                FormatAmt(gTotCost),
                FormatAmt(gCnfGp),
                FormatAmt(gTransGp),
                FormatAmt(gTotGp),
                gCnfGpPct,
                gTransGpPct,
                gTotGpPct
            };

            for (int c = 0; c < totalCols; c++)
            {
                string cleanVal = (grandTotalRow[c] ?? "").Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " ").Trim();
                grandTotalRow[c] = cleanVal;
                if (cleanVal.Length > colWidths[c])
                {
                    colWidths[c] = cleanVal.Length;
                }
            }

            int[] minColWidths = new int[]
            {
                8,  // 0: SN.
                14, // 1: Billing Date
                30, // 2: Bill No
                18, // 3: Total Bill (BDT)
                14, // 4: Comm.
                14, // 5: Others
                16, // 6: C&F TOT
                16, // 7: Transport Bill
                18, // 8: TOT Bill
                14, // 9: Rece
                14, // 10: NON Rece
                16, // 11: C&F TOT Cost
                14, // 12: Swift
                14, // 13: Hair
                18, // 14: Transport TOT Cost
                18, // 15: TOT Cost
                16, // 16: GP C&F
                16, // 17: GP TRANS
                18, // 18: GP TOT
                12, // 19: GP% C&F
                12, // 20: GP% TRANS
                12  // 21: G. GP%
            };

            for (int c = 0; c < totalCols; c++)
            {
                colWidths[c] = Math.Max(minColWidths[c], colWidths[c] + 2);
            }

            int totalTableWidth = colWidths.Sum() + (totalCols - 1);

            // Centered Company & Report Headers (same as JobStatusReport)
            await writer.WriteLineAsync(BuildCenteredCsvHeaderRow(companyName, totalCols, totalTableWidth));
            if (!string.IsNullOrWhiteSpace(companyAddress))
            {
                await writer.WriteLineAsync(BuildCenteredCsvHeaderRow(companyAddress, totalCols, totalTableWidth));
            }
            await writer.WriteLineAsync(BuildCenteredCsvHeaderRow("GP Analysis Report", totalCols, totalTableWidth));

            string dateRangeStr = !string.IsNullOrWhiteSpace(filter.FromDate) && !string.IsNullOrWhiteSpace(filter.ToDate)
                ? $"Date Range: {filter.FromDate} to {filter.ToDate}" : "Date Range: Current Month";
            await writer.WriteLineAsync(BuildCenteredCsvHeaderRow(dateRangeStr, totalCols, totalTableWidth));
            await writer.WriteLineAsync(new string(',', totalCols - 1)); // Blank row

            if (preparedGroups.Count == 0)
            {
                var paddedHeaders = headers.Select((h, i) => EscapeCsv(FormatCsvCell(h, i, colWidths[i], isHeader: true)));
                await writer.WriteLineAsync(string.Join(",", paddedHeaders));
                await writer.WriteLineAsync($"\"No GP Analysis records found.\"{new string(',', totalCols - 1)}");
                return;
            }

            foreach (var group in preparedGroups)
            {
                // Customer row
                await writer.WriteLineAsync(BuildCustomerCsvRow($"CUSTOMER: {group.CustomerName.ToUpper()}  [Total Bills: {group.Count}]", totalCols));

                // Headers
                var paddedHeaders = headers.Select((h, i) => EscapeCsv(FormatCsvCell(h, i, colWidths[i], isHeader: true)));
                await writer.WriteLineAsync(string.Join(",", paddedHeaders));

                // Data rows
                foreach (var row in group.Rows)
                {
                    var formattedCells = row.Select((val, i) => EscapeCsv(FormatCsvCell(val, i, colWidths[i], isHeader: false)));
                    await writer.WriteLineAsync(string.Join(",", formattedCells));
                }

                // Customer Subtotal row
                var formattedSubTotal = group.SubTotalRow.Select((val, i) => 
                    EscapeCsv(i < 3 ? (i == 0 ? PadRightAligned(val, colWidths[i]) : "") : FormatCsvCell(val, i, colWidths[i], isHeader: false))
                );
                await writer.WriteLineAsync(string.Join(",", formattedSubTotal));

                // Blank line between customer groups
                await writer.WriteLineAsync(new string(',', totalCols - 1));
            }

            // Grand Total row
            var formattedGrandTotal = grandTotalRow.Select((val, i) => 
                EscapeCsv(i < 3 ? (i == 0 ? PadRightAligned(val, colWidths[i]) : "") : FormatCsvCell(val, i, colWidths[i], isHeader: false))
            );
            await writer.WriteLineAsync(string.Join(",", formattedGrandTotal));
        }

        private static string EscapeCsv(string? val)
        {
            if (string.IsNullOrEmpty(val)) return "";
            val = val.Replace("\"", "\"\"");
            return $"\"{val}\"";
        }

        #endregion

    }
}