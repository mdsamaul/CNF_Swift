using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.JobWiseReconcileStatement;
using GCTL.Data.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace GCTL.Service.JobWiseReconcileStatement
{
    public class JobWiseReconcileStatementService : IJobWiseReconcileStatementService
    {
        #region Private Fields
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly IRepository<CfDefExpenseType> _shipmentModeRepo;
        private readonly IRepository<CfBillEntry> _billEntryRepo;
        private readonly string _connectionString;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;
        private static readonly TimeSpan DataCacheDuration = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan FileCacheDuration = TimeSpan.FromMinutes(1);
        #endregion

        #region Constructor
        public JobWiseReconcileStatementService(
            IRepository<SalesCustomer> customerRepo,
            IRepository<CfDefExpenseType> shipmentModeRepo,
            IRepository<CfBillEntry> billEntryRepo,
            IConfiguration configuration,
            Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _cache = cache;
            _customerRepo = customerRepo;
            _shipmentModeRepo = shipmentModeRepo;
            _billEntryRepo = billEntryRepo;
            _connectionString = configuration.GetConnectionString("connection")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? string.Empty;
        }
        #endregion

        #region Filter Options & Cascading
        public async Task<JobWiseReconcileFilterOptionsVM> GetFilterOptionsAsync()
        {
            var vm = new JobWiseReconcileFilterOptionsVM();

            try
            {
                vm.ShipmentModes = await _shipmentModeRepo.All()
                    .Where(x => !string.IsNullOrEmpty(x.ExpenseTypeId) && !string.IsNullOrEmpty(x.ExpenseType))
                    .OrderBy(x => x.ExpenseTypeId)
                    .Select(x => new CommonSelectModel
                    {
                        Code = x.ExpenseTypeId,
                        Name = x.ExpenseType
                    })
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching ShipmentModes: {ex.Message}");
            }

            try
            {
                vm.Customers = await _customerRepo.All()
                    .Where(x => !string.IsNullOrEmpty(x.CustomerId) && !string.IsNullOrEmpty(x.CustomerName))
                    .OrderBy(x => x.CustomerId)
                    .Select(x => new CommonSelectModel
                    {
                        Code = x.CustomerId,
                        Name = x.CustomerName
                    })
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching Customers: {ex.Message}");
            }

            try
            {
                vm.JobNos = await _billEntryRepo.All()
                    .Where(x => !string.IsNullOrEmpty(x.JobNo))
                    .Select(x => x.JobNo)
                    .Distinct()
                    .OrderByDescending(x => x)
                    .Take(100)
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching default JobNos: {ex.Message}");
            }

            return vm;
        }

        public async Task<List<string>> GetJobNosAsync(string? expenseTypeId, string? customerId, string? fromDate, string? toDate)
        {
            try
            {
                var query = _billEntryRepo.All().Where(x => !string.IsNullOrEmpty(x.JobNo));

                if (!string.IsNullOrWhiteSpace(expenseTypeId))
                {
                    query = query.Where(x => x.ExpenseTypeId == expenseTypeId.Trim());
                }

                if (!string.IsNullOrWhiteSpace(customerId))
                {
                    query = query.Where(x => x.CustomerId == customerId.Trim());
                }

                var dFrom = ParseDate(fromDate);
                if (dFrom.HasValue)
                {
                    query = query.Where(x => x.BillDate >= dFrom.Value);
                }

                var dTo = ParseDate(toDate);
                if (dTo.HasValue)
                {
                    var dToInclusive = dTo.Value.Date.AddDays(1).AddTicks(-1);
                    query = query.Where(x => x.BillDate <= dToInclusive);
                }

                return await query
                    .Select(x => x.JobNo)
                    .Distinct()
                    .OrderByDescending(x => x)
                    .Take(200)
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetJobNosAsync: {ex.Message}");
                return new List<string>();
            }
        }
        #endregion

        #region Report Data Execution
        private static string DataKey(JobWiseReconcileStatementFilterVM f)
        {
            var from = ParseDate(f.FromDate) ?? DateTime.Today.AddMonths(-3);
            var to = ParseDate(f.ToDate) ?? DateTime.Today;
            return string.Join("|", "JobWiseReconcile", f.ExpenseTypeId?.Trim(), from.ToString("yyyyMMdd"), to.ToString("yyyyMMdd"),
                f.CustomerId?.Trim(), f.JobNo?.Trim());
        }

        /// <summary>
        /// Cached: grid reloads and Excel export with the same filter reuse one SP run for 5 minutes;
        /// concurrent requests share the same in-flight load. Results are read-only after build.
        /// </summary>
        public async Task<JobWiseReconcileReportResultVM> GetReportDataAsync(JobWiseReconcileStatementFilterVM filter)
        {
            filter ??= new JobWiseReconcileStatementFilterVM();
            var copy = new JobWiseReconcileStatementFilterVM
            {
                ExpenseTypeId = filter.ExpenseTypeId,
                FromDate = filter.FromDate,
                ToDate = filter.ToDate,
                CustomerId = filter.CustomerId,
                JobNo = filter.JobNo
            };
            if (_cache == null) return await LoadReportDataAsync(copy);

            var key = DataKey(copy);
            var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = DataCacheDuration;
                return new Lazy<Task<JobWiseReconcileReportResultVM>>(() => Task.Run(() => LoadReportDataAsync(copy)),
                    System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
            })!;

            try
            {
                var result = await lazy.Value;
                if (result.Headers.Count == 0) _cache.Remove(key); // don't hold on to failed/empty loads
                return result;
            }
            catch
            {
                _cache.Remove(key);
                throw;
            }
        }

        private async Task<JobWiseReconcileReportResultVM> LoadReportDataAsync(JobWiseReconcileStatementFilterVM filter)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new JobWiseReconcileReportResultVM();

            try
            {
                await using var conn = new SqlConnection(_connectionString);
                await conn.OpenAsync();

                var fromDate = ParseDate(filter.FromDate) ?? DateTime.Today.AddMonths(-3);
                var toDate = ParseDate(filter.ToDate) ?? DateTime.Today;

                SqlCommand CreateCmd(string procName)
                {
                    var c = conn.CreateCommand();
                    c.CommandText = procName;
                    c.CommandType = CommandType.StoredProcedure;
                    c.CommandTimeout = 300;
                    c.Parameters.Add(new SqlParameter("@ExpenseTypeID", SqlDbType.NVarChar, -1) { Value = (object?)filter.ExpenseTypeId ?? DBNull.Value });
                    c.Parameters.Add(new SqlParameter("@FromDate", SqlDbType.DateTime) { Value = fromDate });
                    c.Parameters.Add(new SqlParameter("@ToDate", SqlDbType.DateTime) { Value = toDate });
                    c.Parameters.Add(new SqlParameter("@CustomerId", SqlDbType.NVarChar, -1) { Value = (object?)filter.CustomerId ?? DBNull.Value });
                    c.Parameters.Add(new SqlParameter("@JobNo", SqlDbType.NVarChar, -1) { Value = (object?)filter.JobNo ?? DBNull.Value });
                    return c;
                }

                try
                {
                    // Fast path: SP returns long-format rows; pivoted directly in C# into the report result
                    // without intermediate DataTable allocations.
                    await using var cmd = CreateCmd("dbo.Rpt_Proc_JobwiseReconcileStatementLong");
                    await using var reader = await cmd.ExecuteReaderAsync();
                    result = await BuildReportResultFromLongSpAsync(reader);
                }
                catch (SqlException ex) when (ex.Number == 2812) // stored procedure not found -> fallback to old pivot SP
                {
                    await using var cmd = CreateCmd("dbo.Rpt_Proc_JobwiseReconcileStatementActual");
                    await using var reader = await cmd.ExecuteReaderAsync();
                    var dt = new DataTable();
                    dt.Load(reader);
                    result = LoadReportDataFromDataTable(dt);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error executing JobWiseReconcile report: {ex.Message}");
            }

            Console.WriteLine($"[JobWiseReconcileStatementService] {result.Rows.Count} job(s) x {result.Headers.Count} column(s) in {sw.ElapsedMilliseconds} ms");
            return result;
        }

        /// <summary>
        /// Reads the 3 result sets from Rpt_Proc_JobwiseReconcileStatementLong directly and builds
        /// the report result with zero intermediate DataTable overhead and direct decimal arithmetic.
        /// RS1 = HeadId, ExpenseHead (column order)
        /// RS2 = GroupId, JobNo, CustomerName, BillAmount (row order)
        /// RS3 = GroupId, HeadId, Amount
        /// </summary>
        private static async Task<JobWiseReconcileReportResultVM> BuildReportResultFromLongSpAsync(SqlDataReader reader)
        {
            var result = new JobWiseReconcileReportResultVM();

            // RS1: expense heads in column order
            var headIndex = new Dictionary<int, int>();
            var headNames = new List<string>();
            while (await reader.ReadAsync())
            {
                headIndex[reader.GetInt32(0)] = headNames.Count;
                headNames.Add(reader.GetString(1));
            }

            // RS2: one row per job group, already ordered by BillAmount DESC
            await reader.NextResultAsync();
            var groupIds = new List<int>();
            var jobNos = new List<string>();
            var customers = new List<string>();
            var billAmounts = new List<decimal>();
            while (await reader.ReadAsync())
            {
                groupIds.Add(reader.GetInt32(0));
                jobNos.Add(reader.IsDBNull(1) ? string.Empty : reader.GetString(1));
                customers.Add(reader.IsDBNull(2) ? string.Empty : reader.GetString(2));
                billAmounts.Add(reader.IsDBNull(3) ? 0m : reader.GetDecimal(3));
            }

            int rowCount = groupIds.Count;
            int headCount = headNames.Count;

            // RS3: cell amounts
            await reader.NextResultAsync();
            var groupRow = new Dictionary<int, int>(rowCount);
            for (int i = 0; i < rowCount; i++) groupRow[groupIds[i]] = i;
            var cells = new decimal?[rowCount, headCount];
            while (await reader.ReadAsync())
            {
                if (groupRow.TryGetValue(reader.GetInt32(0), out int r) && headIndex.TryGetValue(reader.GetInt32(1), out int c))
                {
                    cells[r, c] = reader.IsDBNull(2) ? null : reader.GetDecimal(2);
                }
            }

            // Define Headers
            result.Headers.Add("JobNo");
            result.Headers.Add("CustomerName");
            result.Headers.Add("BillAmount");
            foreach (var h in headNames)
            {
                result.Headers.Add(h);
                result.ExpenseHeadColumns.Add(h);
            }
            result.Headers.Add("TotalExpense");
            result.Headers.Add("Profit");

            var colSums = new Dictionary<string, decimal>(result.Headers.Count);
            foreach (var h in result.Headers) colSums[h] = 0m;

            decimal totalRevenue = 0m;
            decimal totalExpense = 0m;
            decimal netProfit = 0m;

            result.Rows = new List<Dictionary<string, object>>(rowCount);

            for (int r = 0; r < rowCount; r++)
            {
                var rowDict = new Dictionary<string, object>(headCount + 5);
                rowDict["JobNo"] = jobNos[r];
                rowDict["CustomerName"] = customers[r];
                decimal bAmt = billAmounts[r];
                rowDict["BillAmount"] = bAmt;
                colSums["BillAmount"] += bAmt;
                totalRevenue += bAmt;

                decimal rowExpense = 0m;
                for (int c = 0; c < headCount; c++)
                {
                    var v = cells[r, c];
                    if (v.HasValue)
                    {
                        decimal amt = v.Value;
                        rowDict[headNames[c]] = amt;
                        colSums[headNames[c]] += amt;
                        rowExpense += amt;
                    }
                    else
                    {
                        rowDict[headNames[c]] = null!;
                    }
                }

                rowDict["TotalExpense"] = rowExpense;
                colSums["TotalExpense"] += rowExpense;
                totalExpense += rowExpense;

                decimal profit = bAmt - rowExpense;
                rowDict["Profit"] = profit;
                colSums["Profit"] += profit;
                netProfit += profit;

                result.Rows.Add(rowDict);
            }

            result.Summary.TotalJobs = rowCount;
            result.Summary.TotalRevenue = totalRevenue;
            result.Summary.TotalExpense = totalExpense;
            result.Summary.NetProfit = netProfit;
            result.Summary.GpMargin = totalRevenue > 0 ? Math.Round(netProfit * 100m / totalRevenue, 2) : 0m;
            result.Summary.ColumnTotals = colSums;

            return result;
        }

        private static JobWiseReconcileReportResultVM LoadReportDataFromDataTable(DataTable dt)
        {
            var result = new JobWiseReconcileReportResultVM();
            if (dt.Columns.Count == 0) return result;

            foreach (DataColumn col in dt.Columns)
            {
                result.Headers.Add(col.ColumnName);
                if (!string.Equals(col.ColumnName, "JobNo", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(col.ColumnName, "CustomerName", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(col.ColumnName, "BillAmount", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(col.ColumnName, "Revenue/ Total Bill", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(col.ColumnName, "TotalExpense", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(col.ColumnName, "Profit", StringComparison.OrdinalIgnoreCase))
                {
                    result.ExpenseHeadColumns.Add(col.ColumnName);
                }
            }

            decimal totalRevenue = 0m;
            decimal totalExpense = 0m;
            decimal netProfit = 0m;
            var colSums = new Dictionary<string, decimal>();
            foreach (var h in result.Headers) colSums[h] = 0m;

            foreach (DataRow row in dt.Rows)
            {
                var rowDict = new Dictionary<string, object>();
                foreach (DataColumn col in dt.Columns)
                {
                    var val = row[col];
                    if (val == DBNull.Value)
                    {
                        rowDict[col.ColumnName] = null!;
                    }
                    else
                    {
                        rowDict[col.ColumnName] = val;
                        if (val is decimal decVal) colSums[col.ColumnName] += decVal;
                        else if (decimal.TryParse(val.ToString(), out decimal numVal)) colSums[col.ColumnName] += numVal;
                    }
                }

                if (rowDict.TryGetValue("BillAmount", out var bAmtObj) && bAmtObj != null)
                {
                    if (bAmtObj is decimal bDec) totalRevenue += bDec;
                    else if (decimal.TryParse(bAmtObj.ToString(), out decimal bAmt)) totalRevenue += bAmt;
                }
                else if (rowDict.TryGetValue("Revenue/ Total Bill", out var revObj) && revObj != null)
                {
                    if (revObj is decimal rDec) totalRevenue += rDec;
                    else if (decimal.TryParse(revObj.ToString(), out decimal rev)) totalRevenue += rev;
                }

                if (rowDict.TryGetValue("TotalExpense", out var tExpObj) && tExpObj != null)
                {
                    if (tExpObj is decimal tDec) totalExpense += tDec;
                    else if (decimal.TryParse(tExpObj.ToString(), out decimal tExp)) totalExpense += tExp;
                }

                if (rowDict.TryGetValue("Profit", out var prfObj) && prfObj != null)
                {
                    if (prfObj is decimal pDec) netProfit += pDec;
                    else if (decimal.TryParse(prfObj.ToString(), out decimal prf)) netProfit += prf;
                }

                result.Rows.Add(rowDict);
            }

            result.Summary.TotalJobs = result.Rows.Count;
            result.Summary.TotalRevenue = totalRevenue;
            result.Summary.TotalExpense = totalExpense;
            result.Summary.NetProfit = netProfit;
            result.Summary.GpMargin = totalRevenue > 0 ? Math.Round(netProfit * 100m / totalRevenue, 2) : 0m;
            result.Summary.ColumnTotals = colSums;
            return result;
        }
        #endregion

        #region Export Excel (.xls HTML & .xlsx ClosedXML)
        public async Task<(byte[] FileBytes, string ContentType, string FileName)> ExportExcelAsync(JobWiseReconcileStatementFilterVM filter)
        {
            filter ??= new JobWiseReconcileStatementFilterVM();
            var data = await GetReportDataAsync(filter);
            string timeStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

            var fromDate = ParseDate(filter.FromDate) ?? DateTime.Today.AddMonths(-3);
            var toDate = ParseDate(filter.ToDate) ?? DateTime.Today;
            string periodStr = $"Period From:{fromDate:dd/MM/yyyy} To {toDate:dd/MM/yyyy}";

            byte[] xlsxBytes;
            if (_cache == null)
            {
                xlsxBytes = await Task.Run(() => GenerateClosedXmlExcel(data, periodStr));
            }
            else
            {
                // Same filter within 5 minutes => cached file, no rebuild. Build runs on a worker thread.
                var key = "XLSX|" + DataKey(filter);
                var lazy = Microsoft.Extensions.Caching.Memory.CacheExtensions.GetOrCreate(_cache, key, entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = FileCacheDuration;
                    return new Lazy<Task<byte[]>>(() => Task.Run(() => GenerateClosedXmlExcel(data, periodStr)),
                        System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
                })!;
                try { xlsxBytes = await lazy.Value; }
                catch { _cache.Remove(key); throw; }
            }

            return (xlsxBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"JobWiseReconcileStatement_{timeStamp}.xlsx");
        }

        /// <summary>
        /// Called after the grid loads: pre-builds the Excel on a background core so the Export click is instant.
        /// </summary>
        public void WarmExcelInBackground(JobWiseReconcileStatementFilterVM filter)
        {
            if (_cache == null || filter == null) return;
            var copy = new JobWiseReconcileStatementFilterVM
            {
                ExpenseTypeId = filter.ExpenseTypeId,
                FromDate = filter.FromDate,
                ToDate = filter.ToDate,
                CustomerId = filter.CustomerId,
                JobNo = filter.JobNo
            };
            _ = Task.Run(() => ExportExcelAsync(copy)).ContinueWith(t =>
                Console.WriteLine($"[JobWiseReconcileStatementService] background Excel build failed: {t.Exception?.GetBaseException().Message}"),
                TaskContinuationOptions.OnlyOnFaulted);
        }

        private static byte[] GenerateHtmlExcel(JobWiseReconcileReportResultVM data, string periodStr)
        {
            int totalCols = Math.Max(data.Headers.Count, 5);
            var sb = new StringBuilder();

            sb.Append("<style>.textmode { } </style>");
            sb.Append("<table style='border-collapse: collapse;display: block;width:100%;table-layout: auto !important;border: Thin solid rgb(236,236,236);' id='tableId' runat='server' class='List table table-bordered table-striped table-hover'>");

            // Title Rows
            sb.Append("<tr style='border: Thin solid rgb(236,236,236);'>");
            sb.Append($"<td colspan='{totalCols}' style='border: Thin solid rgb(236,236,236);text-align:center; font-weight:bold; font-size:17px'>FORMOSA LOGISTICS LTD (C&F)</td>");
            sb.Append("</tr>");

            sb.Append("<tr style='border: Thin solid rgb(236,236,236);'>");
            sb.Append($"<td colspan='{totalCols}' style='border: Thin solid rgb(236,236,236);text-align:center; font-weight:bold; font-size:16px'>JOB NUMBER WISE RECONCILE STATEMENT(Actual)</td>");
            sb.Append("</tr>");

            sb.Append("<tr style='border: Thin solid rgb(236,236,236);'>");
            sb.Append($"<td colspan='{totalCols}' style='border: Thin solid rgb(236,236,236);text-align:center; font-weight:bold; font-size:15px'>{periodStr}</td>");
            sb.Append("</tr>");

            // Header Row
            sb.Append("<tr style='border: Thin solid rgb(236,236,236);'>");
            foreach (var col in data.Headers)
            {
                string headerName = col;
                if (string.Equals(col, "BillAmount", StringComparison.OrdinalIgnoreCase))
                {
                    headerName = "Revenue/ Total Bill";
                }
                else if (string.Equals(col, "JobNo", StringComparison.OrdinalIgnoreCase))
                {
                    headerName = "Job No.";
                }
                else if (string.Equals(col, "CustomerName", StringComparison.OrdinalIgnoreCase))
                {
                    headerName = "Customer Name";
                }

                sb.Append($"<td style='border: Thin solid rgb(236,236,236);text-align:center;font-weight:bold; font-size:13px;vertical-align : middle;width:120px;'>{headerName}</td>");
            }
            sb.Append("</tr>");

            // Data Rows
            foreach (var row in data.Rows)
            {
                sb.Append("<tr style='border: Thin solid rgb(236,236,236);'>");
                foreach (var col in data.Headers)
                {
                    row.TryGetValue(col, out var val);
                    bool isJobOrCustomer = string.Equals(col, "JobNo", StringComparison.OrdinalIgnoreCase) ||
                                          string.Equals(col, "CustomerName", StringComparison.OrdinalIgnoreCase);

                    if (isJobOrCustomer)
                    {
                        sb.Append($"<td style='text-align:center; border: Thin solid rgb(236,236,236);font-size:13px'>{val ?? ""}</td>");
                    }
                    else
                    {
                        if (val != null && decimal.TryParse(val.ToString(), out decimal decVal) && decVal != 0)
                        {
                            sb.Append($"<td style='text-align:right;border: Thin solid rgb(236,236,236); font-size:12px;mso-number-format:\\#\\,\\#\\#0\\.00;'>{decVal:0.00}</td>");
                        }
                        else
                        {
                            sb.Append("<td style='text-align:right;border: Thin solid rgb(236,236,236); font-size:12px;mso-number-format:\\#\\,\\#\\#0\\.00;'></td>");
                        }
                    }
                }
                sb.Append("</tr>");
            }

            // Total Row
            if (data.Rows.Count > 0)
            {
                sb.Append("<tr style='border: Thin solid rgb(236,236,236);font-weight:bold;background-color:#f1f5f9;'>");
                for (int i = 0; i < data.Headers.Count; i++)
                {
                    var col = data.Headers[i];
                    if (i == 0)
                    {
                        sb.Append("<td style='text-align:center;border: Thin solid rgb(236,236,236);font-size:13px;font-weight:bold;'>TOTAL</td>");
                    }
                    else if (string.Equals(col, "CustomerName", StringComparison.OrdinalIgnoreCase))
                    {
                        sb.Append("<td style='border: Thin solid rgb(236,236,236);'></td>");
                    }
                    else
                    {
                        data.Summary.ColumnTotals.TryGetValue(col, out decimal totalVal);
                        sb.Append($"<td style='text-align:right;border: Thin solid rgb(236,236,236);font-size:12px;font-weight:bold;mso-number-format:\\#\\,\\#\\#0\\.00;'>{totalVal:0.00}</td>");
                    }
                }
                sb.Append("</tr>");
            }

            sb.Append("</table>");

            // Encode with UTF-8 preamble for proper Excel character display
            var preamble = Encoding.UTF8.GetPreamble();
            var contentBytes = Encoding.UTF8.GetBytes(sb.ToString());
            var result = new byte[preamble.Length + contentBytes.Length];
            Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
            Buffer.BlockCopy(contentBytes, 0, result, preamble.Length, contentBytes.Length);
            return result;
        }

        private static byte[] GenerateClosedXmlExcel(JobWiseReconcileReportResultVM data, string periodStr)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Job Wise Reconcile");
            ws.ShowGridLines = true;

            int colCount = Math.Max(data.Headers.Count, 5);

            // Title Rows
            ws.Cell(1, 1).Value = "FORMOSA LOGISTICS LTD (C&F)";
            ws.Range(1, 1, 1, colCount).Merge().Style.Font.Bold = true;
            ws.Range(1, 1, 1, colCount).Style.Font.FontSize = 15;
            ws.Range(1, 1, 1, colCount).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(2, 1).Value = "JOB NUMBER WISE RECONCILE STATEMENT(Actual)";
            ws.Range(2, 1, 2, colCount).Merge().Style.Font.Bold = true;
            ws.Range(2, 1, 2, colCount).Style.Font.FontSize = 13;
            ws.Range(2, 1, 2, colCount).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            ws.Cell(3, 1).Value = periodStr;
            ws.Range(3, 1, 3, colCount).Merge().Style.Font.Bold = true;
            ws.Range(3, 1, 3, colCount).Style.Font.FontSize = 11;
            ws.Range(3, 1, 3, colCount).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            // Header Row & Column-Level Styles (pre-configuring columns is 100x faster than per-cell formatting)
            int headerRowIdx = 4;
            var isTextCol = new bool[data.Headers.Count];
            for (int c = 0; c < data.Headers.Count; c++)
            {
                string headerName = data.Headers[c];
                bool isText = string.Equals(headerName, "JobNo", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(headerName, "CustomerName", StringComparison.OrdinalIgnoreCase);
                isTextCol[c] = isText;

                string displayHeader = headerName;
                if (string.Equals(headerName, "BillAmount", StringComparison.OrdinalIgnoreCase))
                    displayHeader = "Revenue/ Total Bill";
                else if (string.Equals(headerName, "JobNo", StringComparison.OrdinalIgnoreCase))
                    displayHeader = "Job No.";
                else if (string.Equals(headerName, "CustomerName", StringComparison.OrdinalIgnoreCase))
                    displayHeader = "Customer Name";
                else if (string.Equals(headerName, "TotalExpense", StringComparison.OrdinalIgnoreCase))
                    displayHeader = "Total Expense";
                else if (string.Equals(headerName, "Profit", StringComparison.OrdinalIgnoreCase))
                    displayHeader = "Gross Profit";

                var cell = ws.Cell(headerRowIdx, c + 1);
                cell.Value = displayHeader;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontSize = 11;
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#D1D5DB");

                var col = ws.Column(c + 1);
                if (isText)
                {
                    col.Style.Alignment.Horizontal = string.Equals(headerName, "CustomerName", StringComparison.OrdinalIgnoreCase)
                        ? XLAlignmentHorizontalValues.Left
                        : XLAlignmentHorizontalValues.Center;
                    col.Width = string.Equals(headerName, "CustomerName", StringComparison.OrdinalIgnoreCase) ? 40 : 20;
                }
                else
                {
                    col.Style.NumberFormat.Format = "#,##0.00";
                    col.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                    col.Width = Math.Clamp(displayHeader.Length + 4, 14, 28);
                }
            }
            ws.Row(headerRowIdx).Style.Alignment.WrapText = true;

            // Data Rows (direct typed assignment)
            int currentRow = 5;
            int colTotal = data.Headers.Count;
            foreach (var row in data.Rows)
            {
                for (int c = 0; c < colTotal; c++)
                {
                    if (row.TryGetValue(data.Headers[c], out var val) && val != null)
                    {
                        if (isTextCol[c])
                        {
                            ws.Cell(currentRow, c + 1).Value = val.ToString() ?? "";
                        }
                        else if (val is decimal decVal)
                        {
                            if (decVal != 0) ws.Cell(currentRow, c + 1).Value = decVal;
                        }
                        else if (decimal.TryParse(val.ToString(), out decimal parsedVal) && parsedVal != 0)
                        {
                            ws.Cell(currentRow, c + 1).Value = parsedVal;
                        }
                    }
                }
                currentRow++;
            }

            // Total Row
            if (data.Rows.Count > 0)
            {
                for (int c = 0; c < data.Headers.Count; c++)
                {
                    var col = data.Headers[c];
                    var cell = ws.Cell(currentRow, c + 1);

                    if (c == 0)
                    {
                        cell.Value = "TOTAL";
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                    else if (isTextCol[c])
                    {
                        cell.Value = "";
                    }
                    else
                    {
                        data.Summary.ColumnTotals.TryGetValue(col, out decimal totalVal);
                        cell.Value = totalVal;
                    }

                    cell.Style.Font.Bold = true;
                    cell.Style.Font.FontSize = 10;
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
                    cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                    cell.Style.Border.BottomBorder = XLBorderStyleValues.Double;
                    cell.Style.Border.TopBorderColor = XLColor.FromHtml("#CBD5E1");
                    cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#CBD5E1");
                }
            }

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return ms.ToArray();
        }

        private static DateTime? ParseDate(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;

            var formats = new[] { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy", "MM/dd/yyyy" };
            if (DateTime.TryParseExact(input.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            {
                return dt;
            }
            if (DateTime.TryParse(input.Trim(), out dt))
            {
                return dt;
            }
            return null;
        }
        #endregion
    }
}
