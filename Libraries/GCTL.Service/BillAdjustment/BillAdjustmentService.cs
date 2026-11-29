using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using GCTL.Core.Data;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.ClearAndF.BillAdjustment;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace GCTL.Service.BillAdjustment
{
    public class BillAdjustmentService : IBillAdjustmentService
    {
        private readonly IRepository<CfBillAdjustmentEntry> _adjustEntryRepo;
        private readonly IRepository<CfBillAdjustDetail> _adjustDetailRepo;
        private readonly IRepository<CfBillEntry> _billEntryRepo;
        private readonly IRepository<CfBillEntryDetailsChchead> _chcHeadRepo;
        private readonly IRepository<CfBillEntryDetailsChcheadForBillAdjust> _chcHeadAdjustRepo;
        private readonly IRepository<CfBillEntryDetailsForBillAdjust> _expenseAdjustRepo;
        private readonly IRepository<CustomerHandilingCharge> _chcDefRepo;
        private readonly IRepository<FinalBillInfoForBillAdjust> _finalBillRepo;
        private readonly IDbConnection _dbConnection;
        private readonly ILogger<BillAdjustmentService> _logger;

        public BillAdjustmentService(
            IRepository<CfBillAdjustmentEntry> adjustEntryRepo,
            IRepository<CfBillAdjustDetail> adjustDetailRepo,
            IRepository<CfBillEntry> billEntryRepo,
            IRepository<CfBillEntryDetailsChchead> chcHeadRepo,
            IRepository<CfBillEntryDetailsChcheadForBillAdjust> chcHeadAdjustRepo,
            IRepository<CfBillEntryDetailsForBillAdjust> expenseAdjustRepo,
            IRepository<CustomerHandilingCharge> chcDefRepo,
            IRepository<FinalBillInfoForBillAdjust> finalBillRepo,
            IDbConnection dbConnection,
            ILogger<BillAdjustmentService> logger)
        {
            _adjustEntryRepo = adjustEntryRepo;
            _adjustDetailRepo = adjustDetailRepo;
            _billEntryRepo = billEntryRepo;
            _chcHeadRepo = chcHeadRepo;
            _chcHeadAdjustRepo = chcHeadAdjustRepo;
            _expenseAdjustRepo = expenseAdjustRepo;
            _chcDefRepo = chcDefRepo;
            _finalBillRepo = finalBillRepo;
            _dbConnection = dbConnection;
            _logger = logger;
        }

        // =========================================================================
        // 1. Get Approved Bills (Bottom Grid)
        // =========================================================================
        public async Task<List<ApprovedBillListDto>> GetApprovedBillsAsync(
            DateTime? dateFrom, 
            DateTime? dateTo, 
            string? searchTerm = null, 
            string? companyCode = null)
        {
            try
            {
                var parameters = new DynamicParameters();
                parameters.Add("@FromDate", dateFrom, DbType.DateTime);
                parameters.Add("@ToDate", dateTo, DbType.DateTime);
                parameters.Add("@SearchTerm", string.IsNullOrWhiteSpace(searchTerm) ? null : searchTerm.Trim(), DbType.String);
                parameters.Add("@CompanyCode", string.IsNullOrWhiteSpace(companyCode) ? null : companyCode.Trim(), DbType.String);

                try
                {
                    var bills = await _dbConnection.QueryAsync<ApprovedBillListDto>(
                        "dbo.Proc_LoadApprovedBillListForAdjust",
                        parameters,
                        commandType: CommandType.StoredProcedure,
                        commandTimeout: 90
                    );

                    return bills.ToList();
                }
                catch (Exception ex) when (IsProcedureNotFound(ex, "Proc_LoadApprovedBillListForAdjust"))
                {
                    _logger.LogWarning("Stored procedure dbo.Proc_LoadApprovedBillListForAdjust not found in database. Executing direct fallback query.");
                    return await GetApprovedBillsDirectQueryAsync(dateFrom, dateTo, searchTerm, companyCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetApprovedBillsAsync. DateFrom: {From}, DateTo: {To}", dateFrom, dateTo);
                throw;
            }
        }

        private async Task<List<ApprovedBillListDto>> GetApprovedBillsDirectQueryAsync(
            DateTime? dateFrom, 
            DateTime? dateTo, 
            string? searchTerm, 
            string? companyCode)
        {
            var sql = @"
                IF EXISTS (SELECT 1 FROM dbo.FinalBillInfo_ForBillAdjust WITH (NOLOCK))
                BEGIN
                    SELECT DISTINCT
                        fb.BillNo,
                        COALESCE(TRY_CAST(fb.BillDate AS DATETIME), TRY_CONVERT(DATETIME, fb.BillDate, 103), TRY_CONVERT(DATETIME, fb.BillDate, 120)) AS BillDate,
                        ISNULL(fb.JobNo, '')                            AS JobNo,
                        ISNULL(fb.CustomerId, '')                       AS CustomerId,
                        ISNULL(fb.CustomerName, '')                     AS CustomerName,
                        ISNULL(fb.Beno, '')                             AS BeNo,
                        COALESCE(TRY_CAST(fb.DeliveryDate AS DATETIME), TRY_CONVERT(DATETIME, fb.DeliveryDate, 103), TRY_CONVERT(DATETIME, fb.DeliveryDate, 120)) AS DeliveryDate,
                        ISNULL(fb.TotalAmount, 0)                       AS TotalAmount,
                        ISNULL(fb.AdvanceAmount, 0)                     AS AdvanceAmount,
                        (ISNULL(fb.TotalAmount, 0) - ISNULL(fb.AdvanceAmount, 0)) AS NetPayable,
                        ISNULL(fb.ExpenseType, 'Sea Export (CTG)')      AS ServiceType,
                        ISNULL(v.VoucherNo, '')                         AS VoucherNo,
                        ISNULL(adj.AdjustmentType, '')                  AS AdjustmentType,
                        ISNULL(adj.AdjustmentNo, '')                    AS AdjustmentNo,
                        adj.AdjustmentDate                              AS AdjustmentDate
                    FROM dbo.FinalBillInfo_ForBillAdjust fb WITH (NOLOCK)
                    OUTER APPLY (
                        SELECT TOP 1 v.VoucherNo 
                        FROM dbo.Acc_VoucherEntry v WITH (NOLOCK) 
                        WHERE v.InvoiceNo = fb.BillNo 
                        ORDER BY v.autoId DESC
                    ) v
                    OUTER APPLY (
                        SELECT TOP 1 adj.AdjustmentNo, adj.AdjustmentType, adj.AdjustmentDate 
                        FROM dbo.CF_BillAdjustmentEntry adj WITH (NOLOCK) 
                        WHERE adj.BillNo = fb.BillNo 
                        ORDER BY adj.TC DESC
                    ) adj
                    WHERE (@FromDate IS NULL OR COALESCE(TRY_CAST(fb.BillDate AS DATE), TRY_CONVERT(DATE, fb.BillDate, 103), TRY_CONVERT(DATE, fb.BillDate, 105), TRY_CONVERT(DATE, fb.BillDate, 120), TRY_CONVERT(DATE, fb.BillDate, 106)) >= CAST(@FromDate AS DATE))
                      AND (@ToDateExcl IS NULL OR COALESCE(TRY_CAST(fb.BillDate AS DATE), TRY_CONVERT(DATE, fb.BillDate, 103), TRY_CONVERT(DATE, fb.BillDate, 105), TRY_CONVERT(DATE, fb.BillDate, 120), TRY_CONVERT(DATE, fb.BillDate, 106)) < @ToDateExcl)
                      AND (
                            @Search IS NULL 
                            OR fb.BillNo LIKE '%' + @Search + '%'
                            OR fb.JobNo LIKE '%' + @Search + '%'
                            OR fb.CustomerName LIKE '%' + @Search + '%'
                            OR fb.Beno LIKE '%' + @Search + '%'
                          )
                      AND (
                            @CompanyCode IS NULL 
                            OR @CompanyCode = '' 
                            OR fb.CompanyName = @CompanyCode 
                            OR fb.CompanyName LIKE '%' + @CompanyCode + '%'
                          )
                    ORDER BY BillDate DESC, fb.BillNo DESC;
                END
                ELSE
                BEGIN
                    SELECT DISTINCT
                        b.BillNo,
                        b.BillDate                                      AS BillDate,
                        ISNULL(b.JobNo, '')                             AS JobNo,
                        ISNULL(b.CustomerID, '')                        AS CustomerId,
                        ISNULL(c.CustomerName, '')                      AS CustomerName,
                        ISNULL(b.BENo, '')                              AS BeNo,
                        COALESCE(b.DeliveryDate, s.DateOfClearence, b.BEDate, b.DocRecvDate, b.BillDate) AS DeliveryDate,
                        ISNULL(b.BillAmount, 0)                         AS TotalAmount,
                        0.00                                            AS AdvanceAmount,
                        ISNULL(b.BillAmount, 0)                         AS NetPayable,
                        COALESCE(et.ExpenseType, 'Sea Export (CTG)')    AS ServiceType,
                        ISNULL(v.VoucherNo, '')                         AS VoucherNo,
                        ISNULL(adj.AdjustmentType, '')                  AS AdjustmentType,
                        ISNULL(adj.AdjustmentNo, '')                    AS AdjustmentNo,
                        adj.AdjustmentDate                              AS AdjustmentDate
                    FROM dbo.CF_BillEntry b WITH (NOLOCK)
                    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON b.CustomerID = c.CustomerID
                    LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON b.ExpenseTypeID = et.ExpenseTypeID
                    LEFT JOIN dbo.Sep_Documentation s WITH (NOLOCK) ON b.JobNo = s.JobNo
                    OUTER APPLY (
                        SELECT TOP 1 v.VoucherNo 
                        FROM dbo.Acc_VoucherEntry v WITH (NOLOCK) 
                        WHERE v.InvoiceNo = b.BillNo 
                        ORDER BY v.autoId DESC
                    ) v
                    OUTER APPLY (
                        SELECT TOP 1 adj.AdjustmentNo, adj.AdjustmentType, adj.AdjustmentDate 
                        FROM dbo.CF_BillAdjustmentEntry adj WITH (NOLOCK) 
                        WHERE adj.BillNo = b.BillNo 
                        ORDER BY adj.TC DESC
                    ) adj
                    WHERE (@FromDate IS NULL OR CAST(b.BillDate AS DATE) >= CAST(@FromDate AS DATE))
                      AND (@ToDateExcl IS NULL OR CAST(b.BillDate AS DATE) < @ToDateExcl)
                      AND (
                            @Search IS NULL 
                            OR b.BillNo LIKE '%' + @Search + '%'
                            OR b.JobNo LIKE '%' + @Search + '%'
                            OR c.CustomerName LIKE '%' + @Search + '%'
                            OR b.BENo LIKE '%' + @Search + '%'
                          )
                      AND (
                            @CompanyCode IS NULL 
                            OR @CompanyCode = '' 
                            OR b.CompanyCode = @CompanyCode
                          )
                    ORDER BY b.BillDate DESC, b.BillNo DESC;
                END";

            var parameters = new DynamicParameters();
            parameters.Add("@FromDate", dateFrom, DbType.DateTime);
            parameters.Add("@ToDateExcl", dateTo.HasValue ? dateTo.Value.Date.AddDays(1) : (DateTime?)null, DbType.DateTime);
            parameters.Add("@Search", string.IsNullOrWhiteSpace(searchTerm) ? null : searchTerm.Trim(), DbType.String);
            parameters.Add("@CompanyCode", string.IsNullOrWhiteSpace(companyCode) ? null : companyCode.Trim(), DbType.String);

            var bills = await _dbConnection.QueryAsync<ApprovedBillListDto>(
                sql,
                parameters,
                commandType: CommandType.Text,
                commandTimeout: 90
            );

            return bills.ToList();
        }

        // =========================================================================
        // 2. Get Bill Details by BillNo (Header + 2 Grids)
        // =========================================================================
        public async Task<BillAdjustmentScreenDataResponse?> GetBillDetailsByBillNoAsync(string billNo)
        {
            if (string.IsNullOrWhiteSpace(billNo))
                return null;

            try
            {
                var parameters = new DynamicParameters();
                parameters.Add("@BillNo", billNo.Trim(), DbType.String);

                try
                {
                    using var multi = await _dbConnection.QueryMultipleAsync(
                        "dbo.proc_CF_BillInfoF_BillAdjust",
                        parameters,
                        commandType: CommandType.StoredProcedure,
                        commandTimeout: 90
                    );

                    var header = await multi.ReadFirstOrDefaultAsync<BillAdjustmentMasterDto>();
                    if (header == null)
                        return null;

                    // Ensure Section 3.1 values are computed from Bill's original +- previous bill adjustment diffs
                    var s31Totals = await _dbConnection.QueryFirstOrDefaultAsync<dynamic>(@"
                        IF EXISTS (SELECT 1 FROM dbo.CF_BillEntry WITH (NOLOCK) WHERE BillNo = @BillNo)
                        BEGIN
                            SELECT TOP 1
                                (ISNULL(b.ITC, 0) + ISNULL(adj.TotalItcDiff, 0)) AS Itc,
                                (ISNULL(TRY_CAST(b.CV AS DECIMAL(18,2)), 0) + ISNULL(adj.TotalCvDiff, 0)) AS Cv,
                                (ISNULL(b.VatCurrAccCf, 0) + ISNULL(adj.TotalVatCfDiff, 0)) AS VatCurrAccCf,
                                (ISNULL(b.VatCurrAccTransport, 0) + ISNULL(adj.TotalVatTrDiff, 0)) AS VatCurrAccTransport,
                                ISNULL(adj.TotalVatCfDiff, 0) AS VatCurrAccCfAdjust,
                                ISNULL(adj.TotalVatTrDiff, 0) AS VatCurrAccTransportAdjust
                            FROM dbo.CF_BillEntry b WITH (NOLOCK)
                            OUTER APPLY (
                                SELECT 
                                    ISNULL(SUM(a.ItcDiff), 0) AS TotalItcDiff,
                                    ISNULL(SUM(a.CvDiff), 0) AS TotalCvDiff,
                                    ISNULL(SUM(a.VatCurrAccCfDiff), 0) AS TotalVatCfDiff,
                                    ISNULL(SUM(a.VatCurrAccTransportDiff), 0) AS TotalVatTrDiff
                                FROM dbo.CF_BillAdjustmentEntry a WITH (NOLOCK)
                                WHERE a.BillNo = b.BillNo
                            ) adj
                            WHERE b.BillNo = @BillNo;
                        END
                        ELSE
                        BEGIN
                            SELECT TOP 1
                                (ISNULL(fb.ITC, 0) + ISNULL(adj.TotalItcDiff, 0)) AS Itc,
                                (ISNULL(TRY_CAST(fb.CV AS DECIMAL(18,2)), 0) + ISNULL(adj.TotalCvDiff, 0)) AS Cv,
                                (ISNULL(fb.VatCurrAccCf, 0) + ISNULL(adj.TotalVatCfDiff, 0)) AS VatCurrAccCf,
                                (ISNULL(fb.VatCurrAccTransport, 0) + ISNULL(adj.TotalVatTrDiff, 0)) AS VatCurrAccTransport,
                                ISNULL(adj.TotalVatCfDiff, 0) AS VatCurrAccCfAdjust,
                                ISNULL(adj.TotalVatTrDiff, 0) AS VatCurrAccTransportAdjust
                            FROM dbo.FinalBillInfo_ForBillAdjust fb WITH (NOLOCK)
                            OUTER APPLY (
                                SELECT 
                                    ISNULL(SUM(a.ItcDiff), 0) AS TotalItcDiff,
                                    ISNULL(SUM(a.CvDiff), 0) AS TotalCvDiff,
                                    ISNULL(SUM(a.VatCurrAccCfDiff), 0) AS TotalVatCfDiff,
                                    ISNULL(SUM(a.VatCurrAccTransportDiff), 0) AS TotalVatTrDiff
                                FROM dbo.CF_BillAdjustmentEntry a WITH (NOLOCK)
                                WHERE a.BillNo = fb.BillNo
                            ) adj
                            WHERE fb.BillNo = @BillNo;
                        END", new { BillNo = billNo.Trim() });

                    if (s31Totals != null)
                    {
                        header.Itc = (decimal)(s31Totals.Itc ?? 0m);
                        header.Cv = (decimal)(s31Totals.Cv ?? 0m);
                        header.VatCurrAccCf = (decimal)(s31Totals.VatCurrAccCf ?? 0m);
                        header.VatCurrAccTransport = (decimal)(s31Totals.VatCurrAccTransport ?? 0m);
                        header.VatCurrAccCfAdjust = (decimal)(s31Totals.VatCurrAccCfAdjust ?? 0m);
                        header.VatCurrAccTransportAdjust = (decimal)(s31Totals.VatCurrAccTransportAdjust ?? 0m);
                    }

                    var chcCharges = (await multi.ReadAsync<BillAdjustChcDetailDto>()).ToList();
                    var expenseDetails = (await multi.ReadAsync<BillAdjustExpenseDetailDto>()).ToList();

                    if (!chcCharges.Any() || !expenseDetails.Any())
                    {
                        var direct = await GetBillDetailsDirectQueryAsync(billNo.Trim());
                        if (direct != null)
                        {
                            if (!chcCharges.Any() && direct.ChcCharges.Any())
                                chcCharges = direct.ChcCharges;
                            if (!expenseDetails.Any() && direct.ExpenseDetails.Any())
                                expenseDetails = direct.ExpenseDetails;
                        }
                    }

                    return new BillAdjustmentScreenDataResponse
                    {
                        Header = header,
                        ChcCharges = chcCharges,
                        ExpenseDetails = expenseDetails
                    };
                }
                catch (Exception ex) when (IsProcedureNotFound(ex, "proc_CF_BillInfoF_BillAdjust"))
                {
                    _logger.LogWarning("Stored procedure dbo.proc_CF_BillInfoF_BillAdjust not found in database. Executing direct fallback query.");
                    return await GetBillDetailsDirectQueryAsync(billNo.Trim());
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching bill adjustment details for BillNo: {BillNo}", billNo);
                throw;
            }
        }

        private async Task<BillAdjustmentScreenDataResponse?> GetBillDetailsDirectQueryAsync(string billNo)
        {
            var headerSql = @"
                IF EXISTS (SELECT 1 FROM dbo.FinalBillInfo_ForBillAdjust WITH (NOLOCK) WHERE BillNo = @BillNo)
                BEGIN
                    SELECT TOP 1
                        fb.BillNo,
                        'SLSL'                                          AS BillNoPrefix,
                        COALESCE(TRY_CAST(fb.BillDate AS DATETIME), TRY_CONVERT(DATETIME, fb.BillDate, 103), TRY_CONVERT(DATETIME, fb.BillDate, 120)) AS BillDate,
                        ISNULL(fb.JobNo, '')                            AS JobNo,
                        COALESCE(TRY_CAST(fb.BillDate AS DATETIME), TRY_CONVERT(DATETIME, fb.BillDate, 103), TRY_CONVERT(DATETIME, fb.BillDate, 120)) AS JobDate,
                        ISNULL(fb.BranchName, 'Main Branch')            AS Branch,
                        ISNULL(fb.ExpenseType, 'C&F')                   AS ServiceType,
                        ISNULL(fb.CustomerId, '')                       AS CustomerId,
                        ISNULL(fb.CustomerName, '')                     AS CustomerName,
                        ISNULL(fb.CustomerAddress, '')                  AS CustomerAddress,
                        ISNULL(fb.Address, '')                          AS CustomerDeliveryAddress,
                        ISNULL(fb.CustomerName, '')                     AS SupplierName,
                        'Chittagong Port'                               AS PortName,
                        COALESCE(TRY_CAST(fb.DocRecvDate AS DATETIME), TRY_CONVERT(DATETIME, fb.DocRecvDate, 103)) AS DocRecvDate,
                        ISNULL(fb.INVNo, '')                            AS LcNo,
                        0.00                                            AS LcValue,
                        'USD'                                           AS LcCurrency,
                        0.00                                            AS BdtRate,
                        1                                               AS NumberOfTransport,
                        0                                               AS NumberOfDemerageDay,
                        ISNULL(fb.IPNo, '')                             AS IpNo,
                        COALESCE(TRY_CAST(fb.IPDate AS DATETIME), TRY_CONVERT(DATETIME, fb.IPDate, 103)) AS IpDate,
                        ISNULL(fb.UndertakingNo, '')                    AS UndertakingNo,
                        COALESCE(TRY_CAST(fb.ArrivalDate AS DATETIME), TRY_CONVERT(DATETIME, fb.ArrivalDate, 103)) AS ArrivalDate,
                        ISNULL(fb.INVNo, '')                            AS InvNo,
                        COALESCE(TRY_CAST(fb.INVDate AS DATETIME), TRY_CONVERT(DATETIME, fb.INVDate, 103)) AS InvDate,
                        ISNULL(fb.Blno, '')                             AS BlNo,
                        COALESCE(TRY_CAST(fb.BLDate AS DATETIME), TRY_CONVERT(DATETIME, fb.BLDate, 103)) AS BlDate,
                        ISNULL(fb.Beno, '')                             AS BeNo,
                        COALESCE(TRY_CAST(fb.Bedate AS DATETIME), TRY_CONVERT(DATETIME, fb.Bedate, 103)) AS BeDate,
                        ISNULL(fb.EFRNo, '')                            AS EfrNo,
                        COALESCE(TRY_CAST(fb.EFRDate AS DATETIME), TRY_CONVERT(DATETIME, fb.EFRDate, 103)) AS EfrDate,
                        ISNULL(fb.ROTNo, '')                            AS RotNo,
                        ISNULL(fb.OFRNo, '')                            AS PoNo,
                        ISNULL(fb.ContainerNo, '')                      AS ContainerNo,
                        ISNULL(fb.MaterialDescription, '')              AS MaterialDescription,
                        ISNULL(fb.Quantity, 0)                          AS Quantity,
                        'PCS'                                           AS QUnitType,
                        ISNULL(fb.docWeight, 0)                         AS DocWeight,
                        'KG'                                            AS WUnitType,
                        ISNULL(fb.JRSNo, '')                            AS Fwdr,
                        ISNULL(fb.ROTNo, '')                            AS VesselNo,
                        COALESCE(TRY_CAST(fb.ArrivalDate AS DATETIME), TRY_CONVERT(DATETIME, fb.ArrivalDate, 103)) AS EtaDate,
                        COALESCE(TRY_CAST(fb.ArrivalDate AS DATETIME), TRY_CONVERT(DATETIME, fb.ArrivalDate, 103)) AS AtaDate,
                        COALESCE(TRY_CAST(fb.ArrivalDate AS DATETIME), TRY_CONVERT(DATETIME, fb.ArrivalDate, 103)) AS EtbDate,
                        COALESCE(TRY_CAST(fb.ArrivalDate AS DATETIME), TRY_CONVERT(DATETIME, fb.ArrivalDate, 103)) AS AtbDate,
                        COALESCE(TRY_CAST(fb.DeliveryDate AS DATETIME), TRY_CONVERT(DATETIME, fb.DeliveryDate, 103)) AS UnStuffingDate,
                        COALESCE(TRY_CAST(fb.DeliveryDate AS DATETIME), TRY_CONVERT(DATETIME, fb.DeliveryDate, 103)) AS DateOfClearance,
                        ISNULL(fb.JRSNo, '')                            AS ConsoleNo,
                        ISNULL(fb.Destination, '')                      AS Destination,
                        COALESCE(TRY_CAST(fb.DeliveryDate AS DATETIME), TRY_CONVERT(DATETIME, fb.DeliveryDate, 103)) AS DeliveryDate,
                        ISNULL(fb.TotalAmount, 0)                       AS GrossAmount,
                        ISNULL(fb.AdvanceAmount, 0)                     AS AdvanceAmount,
                        (ISNULL(fb.TotalAmount, 0) - ISNULL(fb.AdvanceAmount, 0)) AS NetAmount,
                        ISNULL(fb.TotalCfbillAmount, 0)                 AS TotalCfBillAmount,
                        ISNULL(fb.TotalTransportBillAmount, 0)          AS TotalTransportBillAmount,
                        (ISNULL(fb.ITC, 0) + ISNULL(adjSum.TotalItcDiff, 0)) AS Itc,
                        (ISNULL(TRY_CAST(fb.CV AS DECIMAL(18,2)), 0) + ISNULL(adjSum.TotalCvDiff, 0)) AS Cv,
                        (ISNULL(fb.VatCurrAccTransport, 0) + ISNULL(adjSum.TotalVatTrDiff, 0)) AS VatCurrAccTransport,
                        (ISNULL(fb.VatCurrAccCf, 0) + ISNULL(adjSum.TotalVatCfDiff, 0)) AS VatCurrAccCf,
                        ISNULL(adjSum.TotalVatTrDiff, 0)          AS VatCurrAccTransportAdjust,
                        ISNULL(adjSum.TotalVatCfDiff, 0)          AS VatCurrAccCfAdjust,
                        0.00                                            AS MinimumAgencyCommission,
                        0.00                                            AS OnInvoiceValue,
                        0.00                                            AS AgencyCommissionAmount,
                        0.00                                            AS AssessableRate,
                        0.00                                            AS AssessableValue,
                        0.00                                            AS InvoiceValue,
                        'USD'                                           AS InvoiceCurrency,
                        ISNULL(fb.Terms, '')                            AS Terms,
                        COALESCE(NULLIF(adj.Remarks, ''), fb.Remarks, '') AS Remarks,
                        COALESCE(NULLIF(adj.NotesReasonForCredit, ''), NULLIF(adj.Remarks, ''), fb.Remarks, '') AS NotesReasonForCredit,
                        ISNULL(adj.AdjustmentNo, '')                    AS AdjustmentNo,
                        ISNULL(adj.AdjustmentType, 'Credit Note')       AS AdjustmentType,
                        adj.AdjustmentDate                              AS AdjustmentDate,
                        ISNULL(v.VoucherNo, '')                         AS VoucherNo,
                        COALESCE(TRY_CAST(fb.ProcessDate AS DATETIME), GETDATE()) AS CreationDate,
                        GETDATE()                                       AS LastUpdateDate
                    FROM dbo.FinalBillInfo_ForBillAdjust fb WITH (NOLOCK)
                    OUTER APPLY (
                        SELECT TOP 1 v.VoucherNo 
                        FROM dbo.Acc_VoucherEntry v WITH (NOLOCK) 
                        WHERE v.InvoiceNo = fb.BillNo 
                        ORDER BY v.autoId DESC
                    ) v
                    OUTER APPLY (
                        SELECT TOP 1 adj.AdjustmentNo, adj.AdjustmentType, adj.AdjustmentDate, adj.Remarks, adj.NotesReasonForCredit,
                                     adj.InputTaxCreadit, adj.CustomValue, adj.VatCurrAccCf, adj.VatCurrAccTransport,
                                     adj.ItcDiff, adj.CvDiff, adj.VatCurrAccCfDiff, adj.VatCurrAccTransportDiff
                        FROM dbo.CF_BillAdjustmentEntry adj WITH (NOLOCK) 
                        WHERE adj.BillNo = fb.BillNo 
                        ORDER BY adj.TC DESC
                    ) adj
                    OUTER APPLY (
                        SELECT 
                            ISNULL(SUM(a.ItcDiff), 0) AS TotalItcDiff,
                            ISNULL(SUM(a.CvDiff), 0) AS TotalCvDiff,
                            ISNULL(SUM(a.VatCurrAccCfDiff), 0) AS TotalVatCfDiff,
                            ISNULL(SUM(a.VatCurrAccTransportDiff), 0) AS TotalVatTrDiff
                        FROM dbo.CF_BillAdjustmentEntry a WITH (NOLOCK)
                        WHERE a.BillNo = fb.BillNo
                    ) adjSum
                    WHERE fb.BillNo = @BillNo;
                END
                ELSE
                BEGIN
                    SELECT TOP 1
                        b.BillNo,
                        ISNULL(b.PrifixId, 'SLSL')                      AS BillNoPrefix,
                        b.BillDate                                      AS BillDate,
                        ISNULL(b.JobNo, '')                             AS JobNo,
                        b.BillDate                                      AS JobDate,
                        COALESCE(br.BranchName, comp.CompanyName, 'Head Office (Dhaka)') AS Branch,
                        COALESCE(et.ExpenseType, 'Sea Export (CTG)')    AS ServiceType,
                        ISNULL(b.CustomerID, '')                        AS CustomerId,
                        ISNULL(c.CustomerName, '')                      AS CustomerName,
                        ISNULL(c.CustomerAddress, b.Address)            AS CustomerAddress,
                        ISNULL(b.Address, '')                           AS CustomerDeliveryAddress,
                        ISNULL(c.CustomerName, '')                      AS SupplierName,
                        'Chittagong Port'                               AS PortName,
                        b.DocRecvDate                                   AS DocRecvDate,
                        ISNULL(b.INVNo, '')                             AS LcNo,
                        ISNULL(b.LCValue, 0)                            AS LcValue,
                        ISNULL(b.LCurrencyID, 'USD')                    AS LcCurrency,
                        ISNULL(b.AssessableRate, 0)                     AS BdtRate,
                        ISNULL(b.NumberOfTransport, 1)                  AS NumberOfTransport,
                        ISNULL(b.NumberOfDemerageDay, 0)                AS NumberOfDemerageDay,
                        ISNULL(b.IPNo, '')                              AS IpNo,
                        b.IPDate                                        AS IpDate,
                        ISNULL(b.UndertakingNo, '')                     AS UndertakingNo,
                        b.ArrivalDate                                   AS ArrivalDate,
                        ISNULL(b.INVNo, '')                             AS InvNo,
                        b.INVDate                                       AS InvDate,
                        ISNULL(b.BLNo, '')                              AS BlNo,
                        b.BLDate                                        AS BlDate,
                        ISNULL(b.BENo, '')                              AS BeNo,
                        b.BEDate                                        AS BeDate,
                        ISNULL(b.EFRNo, '')                             AS EfrNo,
                        b.EFRDate                                       AS EfrDate,
                        ISNULL(b.ROTNo, '')                             AS RotNo,
                        ISNULL(b.OFRNo, '')                             AS PoNo,
                        ISNULL(b.ContainerNo, '')                       AS ContainerNo,
                        ISNULL(b.MaterialDescription, '')               AS MaterialDescription,
                        ISNULL(b.Quantity, 0)                           AS Quantity,
                        ISNULL(qu.ShortName, 'PCS')                     AS QUnitType,
                        ISNULL(b.DocWeight, 0)                          AS DocWeight,
                        ISNULL(wu.ShortName, 'KG')                      AS WUnitType,
                        ISNULL(b.JRSNo, '')                             AS Fwdr,
                        ISNULL(b.ROTNo, '')                             AS VesselNo,
                        b.ArrivalDate                                   AS EtaDate,
                        b.ArrivalDate                                   AS AtaDate,
                        b.ArrivalDate                                   AS EtbDate,
                        b.ArrivalDate                                   AS AtbDate,
                        COALESCE(b.DeliveryDate, s.DateOfClearence, b.BEDate, b.DocRecvDate, b.BillDate) AS UnStuffingDate,
                        COALESCE(b.DeliveryDate, s.DateOfClearence, b.BEDate, b.DocRecvDate, b.BillDate) AS DateOfClearance,
                        ISNULL(b.JRSNo, '')                             AS ConsoleNo,
                        ISNULL(b.Destination, '')                       AS Destination,
                        COALESCE(b.DeliveryDate, s.DateOfClearence, b.BEDate, b.DocRecvDate, b.BillDate) AS DeliveryDate,
                        ISNULL(b.BillAmount, 0)                         AS GrossAmount,
                        0.00                                            AS AdvanceAmount,
                        ISNULL(b.BillAmount, 0)                         AS NetAmount,
                        ISNULL(b.BillAmount, 0)                         AS TotalCfBillAmount,
                        0.00                                            AS TotalTransportBillAmount,
                        (ISNULL(b.ITC, 0) + ISNULL(adjSum.TotalItcDiff, 0)) AS Itc,
                        (ISNULL(b.CV, 0) + ISNULL(adjSum.TotalCvDiff, 0))  AS Cv,
                        (ISNULL(b.VatCurrAccTransport, 0) + ISNULL(adjSum.TotalVatTrDiff, 0)) AS VatCurrAccTransport,
                        (ISNULL(b.VatCurrAccCf, 0) + ISNULL(adjSum.TotalVatCfDiff, 0)) AS VatCurrAccCf,
                        ISNULL(adjSum.TotalVatTrDiff, 0)               AS VatCurrAccTransportAdjust,
                        ISNULL(adjSum.TotalVatCfDiff, 0)                AS VatCurrAccCfAdjust,
                        ISNULL(b.MinimumAgencyCommission, 0)            AS MinimumAgencyCommission,
                        ISNULL(b.OnInvoiceValue, 0)                     AS OnInvoiceValue,
                        (ISNULL(b.InvoiceValue, 0) * ISNULL(b.OnInvoiceValue, 0) / 100.0) AS AgencyCommissionAmount,
                        ISNULL(b.AssessableRate, 0)                     AS AssessableRate,
                        ISNULL(b.AssessableValue, 0)                    AS AssessableValue,
                        ISNULL(b.InvoiceValue, 0)                       AS InvoiceValue,
                        ISNULL(b.InvoiceCurrencyID, 'USD')              AS InvoiceCurrency,
                        ISNULL(b.Terms, '')                             AS Terms,
                        COALESCE(NULLIF(adj.Remarks, ''), b.Remarks, '') AS Remarks,
                        COALESCE(NULLIF(adj.NotesReasonForCredit, ''), NULLIF(adj.Remarks, ''), b.Remarks, '') AS NotesReasonForCredit,
                        ISNULL(adj.AdjustmentNo, '')                    AS AdjustmentNo,
                        ISNULL(adj.AdjustmentType, 'Credit Note')       AS AdjustmentType,
                        adj.AdjustmentDate                              AS AdjustmentDate,
                        ISNULL(v.VoucherNo, '')                         AS VoucherNo,
                        b.LDate                                         AS CreationDate,
                        b.ModifyDate                                    AS LastUpdateDate
                    FROM dbo.CF_BillEntry b WITH (NOLOCK)
                    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON b.CustomerID = c.CustomerID
                    LEFT JOIN dbo.Core_Branch br WITH (NOLOCK) ON b.CompanyCode = br.BranchCode
                    LEFT JOIN dbo.Core_Company comp WITH (NOLOCK) ON b.CompanyCode = comp.CompanyCode
                    LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON b.ExpenseTypeID = et.ExpenseTypeID
                    LEFT JOIN dbo.Sep_Documentation s WITH (NOLOCK) ON b.JobNo = s.JobNo
                    LEFT JOIN dbo.RMG_Prod_Def_UnitType qu WITH (NOLOCK) ON b.QUnitTypeID = qu.UnitTypID
                    LEFT JOIN dbo.RMG_Prod_Def_UnitType wu WITH (NOLOCK) ON b.WUnitTypeID = wu.UnitTypID
                    OUTER APPLY (
                        SELECT TOP 1 v.VoucherNo 
                        FROM dbo.Acc_VoucherEntry v WITH (NOLOCK) 
                        WHERE v.InvoiceNo = b.BillNo 
                        ORDER BY v.autoId DESC
                    ) v
                    OUTER APPLY (
                        SELECT TOP 1 adj.AdjustmentNo, adj.AdjustmentType, adj.AdjustmentDate, adj.Remarks, adj.NotesReasonForCredit,
                                     adj.InputTaxCreadit, adj.CustomValue, adj.VatCurrAccCf, adj.VatCurrAccTransport,
                                     adj.ItcDiff, adj.CvDiff, adj.VatCurrAccCfDiff, adj.VatCurrAccTransportDiff
                        FROM dbo.CF_BillAdjustmentEntry adj WITH (NOLOCK) 
                        WHERE adj.BillNo = b.BillNo 
                        ORDER BY adj.TC DESC
                    ) adj
                    OUTER APPLY (
                        SELECT 
                            ISNULL(SUM(a.ItcDiff), 0) AS TotalItcDiff,
                            ISNULL(SUM(a.CvDiff), 0) AS TotalCvDiff,
                            ISNULL(SUM(a.VatCurrAccCfDiff), 0) AS TotalVatCfDiff,
                            ISNULL(SUM(a.VatCurrAccTransportDiff), 0) AS TotalVatTrDiff
                        FROM dbo.CF_BillAdjustmentEntry a WITH (NOLOCK)
                        WHERE a.BillNo = b.BillNo
                    ) adjSum
                    WHERE b.BillNo = @BillNo;
                END";

            var chcSql = @"
                IF EXISTS (
                    SELECT 1 
                    FROM dbo.CF_BillAdjustDetails ad WITH (NOLOCK)
                    JOIN dbo.CF_BillAdjustmentEntry ae WITH (NOLOCK) ON ad.AdjustmentNo = ae.AdjustmentNo
                    WHERE ae.BillNo = @BillNo
                )
                BEGIN
                    SELECT
                        ad.TC                                             AS Tc,
                        ad.CHCID                                          AS ChcId,
                        COALESCE(NULLIF(ad.BillHead, ''), chcDef.CHCHead, ad.CHCID, '') AS BillHead,
                        COALESCE(NULLIF(ad.CHCHeadDescription, ''), chcDef.CHCHeadDescription, '') AS ChcHeadDescription,
                        ISNULL(ad.BillAmount, 0)                          AS Amount,
                        CASE 
                            WHEN ad.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT)
                            WHEN ad.IsReceiptable IN ('N', '0', 'False', 'false') THEN CAST(0 AS BIT)
                            WHEN chcDef.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT)
                            ELSE CAST(0 AS BIT)
                        END                                               AS IsReceiptable
                    FROM dbo.CF_BillAdjustDetails ad WITH (NOLOCK)
                    JOIN dbo.CF_BillAdjustmentEntry ae WITH (NOLOCK) ON ad.AdjustmentNo = ae.AdjustmentNo
                    LEFT JOIN dbo.CustomerHandilingCharge chcDef WITH (NOLOCK) ON ad.CHCID = chcDef.CHCID
                    WHERE ae.BillNo = @BillNo
                      AND ae.AdjustmentNo = (
                          SELECT TOP 1 AdjustmentNo 
                          FROM dbo.CF_BillAdjustmentEntry WITH (NOLOCK) 
                          WHERE BillNo = @BillNo 
                          ORDER BY TC DESC
                      )
                    ORDER BY ad.TC ASC;
                END
                ELSE IF EXISTS (SELECT 1 FROM dbo.CF_BillEntryDetails_CHCHead_ForBillAdjust WITH (NOLOCK) WHERE BillNo = @BillNo)
                BEGIN
                    SELECT
                        chc.Tc,
                        chc.Chcid                                       AS ChcId,
                        ISNULL(chc.BillHead, '')                        AS BillHead,
                        ISNULL(chc.ChcheadDescription, '')              AS ChcHeadDescription,
                        ISNULL(chc.BillAmount, 0)                       AS Amount,
                        CASE WHEN chc.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsReceiptable
                    FROM dbo.CF_BillEntryDetails_CHCHead_ForBillAdjust chc WITH (NOLOCK)
                    WHERE chc.BillNo = @BillNo
                    ORDER BY chc.Tc ASC;
                END
                ELSE
                BEGIN
                    SELECT
                        chc.TC                                          AS Tc,
                        chc.CHCID                                       AS ChcId,
                        COALESCE(NULLIF(chc.BillHead, ''), chcDef.CHCHead, chc.CHCID, '') AS BillHead,
                        COALESCE(NULLIF(chc.CHCHeadDescription, ''), chcDef.CHCHeadDescription, '') AS ChcHeadDescription,
                        ISNULL(chc.BillAmount, 0)                       AS Amount,
                        CASE WHEN chc.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsReceiptable
                    FROM dbo.CF_BillEntryDetails_CHCHead chc WITH (NOLOCK)
                    LEFT JOIN dbo.CustomerHandilingCharge chcDef WITH (NOLOCK) ON chc.CHCID = chcDef.CHCID
                    WHERE chc.BillNo = @BillNo
                    ORDER BY chc.TC ASC;
                END";

            var expenseSql = @"
                IF EXISTS (SELECT 1 FROM dbo.CF_BillEntryDetails_ForBillAdjust WITH (NOLOCK) WHERE BillNo = @BillNo)
                BEGIN
                    SELECT
                        expD.Tc,
                        ISNULL(expD.BillDetailsId, '')                  AS BillDetailsId,
                        expD.BillNo,
                        ISNULL(expD.ExpenseHeadId, '')                  AS ExpenseHeadId,
                        COALESCE(NULLIF(eh.ExpenseHead, ''), NULLIF(expD.BillHead, ''), expD.ExpenseHeadId, '') AS ExpenseHead,
                        ISNULL(expD.EstimatedAmount, 0)                 AS EstimatedAmount,
                        ISNULL(expD.ActualAmount, 0)                    AS ActualAmount,
                        ISNULL(expD.DifferentAmount, 0)                 AS DifferentAmount,
                        CASE WHEN eh.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(1 AS BIT) END AS IsReceiptable
                    FROM dbo.CF_BillEntryDetails_ForBillAdjust expD WITH (NOLOCK)
                    LEFT JOIN dbo.CF_Def_ExpenseHead eh WITH (NOLOCK) ON expD.ExpenseHeadId = eh.ExpenseHeadID
                    WHERE expD.BillNo = @BillNo
                    ORDER BY expD.Tc ASC;
                END
                ELSE
                BEGIN
                    SELECT
                        expD.TC                                         AS Tc,
                        ISNULL(expD.BillDetailsID, '')                  AS BillDetailsId,
                        expD.BillNo,
                        ISNULL(expD.ExpenseHeadID, '')                  AS ExpenseHeadId,
                        COALESCE(NULLIF(eh.ExpenseHead, ''), NULLIF(expD.BillHead, ''), expD.ExpenseHeadID, '') AS ExpenseHead,
                        ISNULL(expD.EstimatedAmount, 0)                 AS EstimatedAmount,
                        ISNULL(expD.ActualAmount, 0)                    AS ActualAmount,
                        ISNULL(expD.DifferentAmount, 0)                 AS DifferentAmount,
                        CASE WHEN eh.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsReceiptable
                    FROM dbo.CF_BillEntryDetails expD WITH (NOLOCK)
                    LEFT JOIN dbo.CF_Def_ExpenseHead eh WITH (NOLOCK) ON expD.ExpenseHeadID = eh.ExpenseHeadID
                    WHERE expD.BillNo = @BillNo
                    ORDER BY expD.TC ASC;
                END";

            var parameters = new { BillNo = billNo };

            var header = await _dbConnection.QueryFirstOrDefaultAsync<BillAdjustmentMasterDto>(headerSql, parameters);
            if (header == null)
                return null;

            var chcCharges = (await _dbConnection.QueryAsync<BillAdjustChcDetailDto>(chcSql, parameters)).ToList();
            if (!chcCharges.Any())
            {
                var fallbackChcSql = @"
                    SELECT 
                        0                                                              AS Tc,
                        chc.CHCID                                                      AS ChcId,
                        chc.CHCHead                                                    AS BillHead,
                        COALESCE(NULLIF(chc.CHCHeadDescription, ''), chc.CHCHead, '')  AS ChcHeadDescription,
                        0.00                                                           AS Amount,
                        CASE WHEN chc.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsReceiptable
                    FROM dbo.CustomerHandilingCharge chc WITH (NOLOCK)
                    ORDER BY chc.CHCHead ASC;";
                chcCharges = (await _dbConnection.QueryAsync<BillAdjustChcDetailDto>(fallbackChcSql, parameters)).ToList();
            }
            var expenseDetails = (await _dbConnection.QueryAsync<BillAdjustExpenseDetailDto>(expenseSql, parameters)).ToList();

            // Fallback: If CF_BillEntryDetails_ForBillAdjust is empty, read expenses from FinalBillInfo_ForBillAdjust
            if (!expenseDetails.Any())
            {
                var fallbackExpSql = @"
                    SELECT
                        TRY_CAST(fb.Slno AS INT)                        AS Tc,
                        fb.BillNo,
                        ISNULL(fb.ExpenseHead, '')                      AS ExpenseHead,
                        TRY_CAST(fb.Amount AS DECIMAL(18,2))            AS ActualAmount,
                        TRY_CAST(fb.Amount AS DECIMAL(18,2))            AS EstimatedAmount,
                        0                                               AS DifferentAmount,
                        CASE WHEN fb.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsReceiptable
                    FROM dbo.FinalBillInfo_ForBillAdjust fb WITH (NOLOCK)
                    WHERE fb.BillNo = @BillNo AND ISNULL(fb.ExpenseHead, '') <> ''
                    ORDER BY TRY_CAST(fb.Slno AS INT) ASC;";

                expenseDetails = (await _dbConnection.QueryAsync<BillAdjustExpenseDetailDto>(fallbackExpSql, parameters)).ToList();
            }

            return new BillAdjustmentScreenDataResponse
            {
                Header = header,
                ChcCharges = chcCharges,
                ExpenseDetails = expenseDetails
            };
        }

        // =========================================================================
        // 3. Save Adjustment (Header + Details + Voucher Posting)
        // =========================================================================
        public async Task<CommonReturnViewModel> SaveAdjustmentAsync(BillAdjustmentSaveRequestDto model)
        {
            var response = new CommonReturnViewModel();

            if (model == null)
            {
                response.Success = false;
                response.Message = "Invalid adjustment data provided.";
                return response;
            }

            if (string.IsNullOrWhiteSpace(model.BillNo))
            {
                response.Success = false;
                response.Message = "Bill No is required.";
                return response;
            }

            if (string.IsNullOrWhiteSpace(model.AdjustmentType))
            {
                response.Success = false;
                response.Message = "Adjustment Type (Credit Note / Debit Note) is required.";
                return response;
            }

            if (string.IsNullOrWhiteSpace(model.CompanyCode))
                model.CompanyCode = "001";
            if (string.IsNullOrWhiteSpace(model.EmployeeId))
                model.EmployeeId = "001";
            if (string.IsNullOrWhiteSpace(model.Luser))
                model.Luser = "Admin";

            if ((model.ChcDetails == null || !model.ChcDetails.Any()) && (model.ExpenseDetails == null || !model.ExpenseDetails.Any()))
            {
                if (model.Lines != null && model.Lines.Any())
                {
                    model.ChcDetails = model.Lines.Select(l => new BillAdjustChcDetailDto
                    {
                        AdjustmentNo = model.AdjustmentNo,
                        ChcId = string.IsNullOrWhiteSpace(l.ChcId) ? l.Hid.ToString() : l.ChcId,
                        BillHead = l.Name,
                        ChcHeadDescription = l.Name,
                        Amount = l.After,
                        IsReceiptable = l.Rec,
                        EmployeeId = model.EmployeeId
                    }).ToList();
                }
                else
                {
                    response.Success = false;
                    response.Message = "Please add at least one Custom Handling Charge or expense item to adjust.";
                    return response;
                }
            }

            await _adjustEntryRepo.BeginTransactionAsync();
            try
            {
                string finalAdjustmentNo = await SaveAdjustmentUsingRepositoryAsync(model);

                if (string.IsNullOrEmpty(finalAdjustmentNo))
                {
                    await _adjustEntryRepo.RollbackTransactionAsync();
                    response.Success = false;
                    response.Message = "Failed to generate or retrieve Adjustment No.";
                    return response;
                }

                // Step A.2: Sync expense detail adjustments if provided
                if (model.ExpenseDetails != null && model.ExpenseDetails.Any())
                {
                    foreach (var exp in model.ExpenseDetails)
                    {
                        if (string.IsNullOrWhiteSpace(exp.BillDetailsId) && string.IsNullOrWhiteSpace(exp.ExpenseHeadId)) continue;

                        try
                        {
                            var existingExp = await _expenseAdjustRepo.All().FirstOrDefaultAsync(e =>
                                e.BillNo == model.BillNo.Trim() &&
                                ((!string.IsNullOrEmpty(exp.BillDetailsId) && e.BillDetailsId == exp.BillDetailsId) ||
                                 (!string.IsNullOrEmpty(exp.ExpenseHeadId) && e.ExpenseHeadId == exp.ExpenseHeadId)));

                            if (existingExp != null)
                            {
                                existingExp.ActualAmount = exp.ActualAmount;
                                existingExp.DifferentAmount = exp.DifferentAmount;
                                existingExp.ModifyDate = DateTime.Now;
                                existingExp.Luser = model.Luser;
                                await _expenseAdjustRepo.UpdateAsync(existingExp);
                            }
                            else
                            {
                                await _expenseAdjustRepo.AddAsync(new CfBillEntryDetailsForBillAdjust
                                {
                                    BillDetailsId = string.IsNullOrWhiteSpace(exp.BillDetailsId) ? "1" : exp.BillDetailsId,
                                    BillNo = model.BillNo.Trim(),
                                    ExpenseHeadId = exp.ExpenseHeadId,
                                    EstimatedAmount = exp.EstimatedAmount,
                                    ActualAmount = exp.ActualAmount,
                                    DifferentAmount = exp.DifferentAmount,
                                    Luser = model.Luser,
                                    Ldate = DateTime.Now,
                                    CompanyCode = model.CompanyCode,
                                    EmployeeId = model.EmployeeId
                                });
                            }
                        }
                        catch (Exception expEx)
                        {
                            _logger.LogWarning(expEx, "Optional expense detail adjustment sync failed for BillNo {BillNo}", model.BillNo);
                        }
                    }
                }

                // TODO: journal entry disabled temporarily
                /*
                // Step B: Trigger Voucher Entry Stored Procedure based on AdjustmentType
                string voucherSpName = model.AdjustmentType.Contains("Credit", StringComparison.OrdinalIgnoreCase)
                    ? "dbo.VoucherEntryforBillAdjust_CreditNote"
                    : "dbo.VoucherEntryforBillAdjust_DebitNote";

                try
                {
                    var voucherParams = new DynamicParameters();
                    voucherParams.Add("@AdjustmentNo", finalAdjustmentNo, DbType.String);
                    voucherParams.Add("@BillNo", model.BillNo.Trim(), DbType.String);
                    voucherParams.Add("@CompanyCode", model.CompanyCode, DbType.String);
                    voucherParams.Add("@EmployeeId", model.EmployeeId, DbType.String);
                    voucherParams.Add("@Luser", model.Luser, DbType.String);

                    await _dbConnection.ExecuteAsync(
                        voucherSpName,
                        voucherParams,
                        commandType: CommandType.StoredProcedure,
                        commandTimeout: 120
                    );
                }
                catch (Exception vEx)
                {
                    _logger.LogWarning(vEx, "Voucher procedure {SpName} could not be executed or does not exist yet. Details: {Message}", voucherSpName, vEx.Message);
                }
                */

                await _adjustEntryRepo.CommitTransactionAsync();

                response.Success = true;
                response.Message = $"Adjustment '{finalAdjustmentNo}' saved successfully.";
                response.Data = new { AdjustmentNo = finalAdjustmentNo };
                return response;
            }
            catch (Exception ex)
            {
                await _adjustEntryRepo.RollbackTransactionAsync();
                _logger.LogError(ex, "Transaction failed in SaveAdjustmentAsync for BillNo: {BillNo}", model.BillNo);
                response.Success = false;
                response.Message = $"Failed to save adjustment: {ex.Message}";
                response.Errors.Add(ex.Message);
                return response;
            }
        }

        private async Task<string> SaveAdjustmentUsingRepositoryAsync(BillAdjustmentSaveRequestDto model)
        {
            string adjustmentNo = model.AdjustmentNo;
            CfBillAdjustmentEntry? existingEntry = null;

            if (!string.IsNullOrWhiteSpace(adjustmentNo) && adjustmentNo != "0")
            {
                existingEntry = await _adjustEntryRepo.All().FirstOrDefaultAsync(a => a.AdjustmentNo == adjustmentNo);
            }

            bool isUpdate = existingEntry != null;

            if (!isUpdate)
            {
                adjustmentNo = await GetNextAdjustmentNoAsync(model.AdjustmentType);
            }

            decimal itcVal = model.InputTaxCreadit ?? model.Lines?.FirstOrDefault(l => l.Hid == 101)?.After ?? 0m;
            decimal itcDiff = model.ItcDiff ?? model.Lines?.FirstOrDefault(l => l.Hid == 101)?.Diff ?? 0m;

            decimal cvVal = model.CustomValue ?? model.Lines?.FirstOrDefault(l => l.Hid == 102)?.After ?? 0m;
            decimal cvDiff = model.CvDiff ?? model.Lines?.FirstOrDefault(l => l.Hid == 102)?.Diff ?? 0m;

            decimal vatCfVal = model.VatCurrAccCf ?? model.Lines?.FirstOrDefault(l => l.Hid == 103)?.After ?? 0m;
            decimal vatCfDiff = model.VatCurrAccCfDiff ?? model.Lines?.FirstOrDefault(l => l.Hid == 103)?.Diff ?? 0m;

            decimal vatTrVal = model.VatCurrAccTransport ?? model.Lines?.FirstOrDefault(l => l.Hid == 104)?.After ?? 0m;
            decimal vatTrDiff = model.VatCurrAccTransportDiff ?? model.Lines?.FirstOrDefault(l => l.Hid == 104)?.Diff ?? 0m;

            if (isUpdate && existingEntry != null)
            {
                existingEntry.AdjustmentType = model.AdjustmentType.Trim();
                existingEntry.AdjustmentDate = model.AdjustmentDate ?? DateTime.Now;
                existingEntry.BillNo = model.BillNo.Trim();
                existingEntry.Remarks = model.Remarks;
                existingEntry.NotesReasonForCredit = model.NotesReasonForCredit;
                existingEntry.InputTaxCreadit = itcVal;
                existingEntry.CustomValue = cvVal;
                existingEntry.VatCurrAccCf = vatCfVal;
                existingEntry.VatCurrAccTransport = vatTrVal;
                existingEntry.ItcDiff = itcDiff;
                existingEntry.CvDiff = cvDiff;
                existingEntry.VatCurrAccCfDiff = vatCfDiff;
                existingEntry.VatCurrAccTransportDiff = vatTrDiff;
                existingEntry.ModifyDate = DateTime.Now;
                existingEntry.Luser = model.Luser;
                existingEntry.Lip = model.Lip;
                existingEntry.Lmac = model.Lmac;
                if (!string.IsNullOrWhiteSpace(model.CompanyCode))
                    existingEntry.CompanyCode = model.CompanyCode;
                if (!string.IsNullOrWhiteSpace(model.EmployeeId))
                    existingEntry.EmployeeId = model.EmployeeId;

                await _adjustEntryRepo.UpdateAsync(existingEntry);

                var prevDetails = await _adjustDetailRepo.All().Where(d => d.AdjustmentNo == adjustmentNo).ToListAsync();
                if (prevDetails.Any())
                {
                    await _adjustDetailRepo.DeleteRangeAsync(prevDetails);
                }
            }
            else
            {
                var newEntry = new CfBillAdjustmentEntry
                {
                    AdjustmentNo = adjustmentNo,
                    AdjustmentType = model.AdjustmentType.Trim(),
                    AdjustmentDate = model.AdjustmentDate ?? DateTime.Now,
                    BillNo = model.BillNo.Trim(),
                    Remarks = model.Remarks,
                    NotesReasonForCredit = model.NotesReasonForCredit,
                    InputTaxCreadit = itcVal,
                    CustomValue = cvVal,
                    VatCurrAccCf = vatCfVal,
                    VatCurrAccTransport = vatTrVal,
                    ItcDiff = itcDiff,
                    CvDiff = cvDiff,
                    VatCurrAccCfDiff = vatCfDiff,
                    VatCurrAccTransportDiff = vatTrDiff,
                    Luser = model.Luser,
                    Ldate = DateTime.Now,
                    Lip = model.Lip,
                    Lmac = model.Lmac,
                    CompanyCode = model.CompanyCode,
                    EmployeeId = model.EmployeeId
                };
                await _adjustEntryRepo.AddAsync(newEntry);
            }

            // Ensure CF_BillEntryDetails_CHCHead_ForBillAdjust has base heads for this Bill
            bool hasBaseHeads = await _chcHeadAdjustRepo.All().AnyAsync(c => c.BillNo == model.BillNo.Trim());
            if (!hasBaseHeads)
            {
                var originalChcHeads = await _chcHeadRepo.All().Where(c => c.BillNo == model.BillNo.Trim()).ToListAsync();
                if (originalChcHeads.Any())
                {
                    var adjustHeads = originalChcHeads.Select(c => new CfBillEntryDetailsChcheadForBillAdjust
                    {
                        BillNo = c.BillNo,
                        JobNo = c.JobNo,
                        Chcid = c.Chcid,
                        BillHead = c.BillHead,
                        ChcheadDescription = c.ChcheadDescription,
                        BillAmount = c.BillAmount,
                        IsReceiptable = c.IsReceiptable,
                        CompanyCode = c.CompanyCode,
                        EmployeeId = c.EmployeeId,
                        Luser = c.Luser,
                        Ldate = DateTime.Now,
                        Lip = c.Lip,
                        Lmac = c.Lmac
                    }).ToList();
                    await _chcHeadAdjustRepo.AddRangeAsync(adjustHeads);
                }
            }

            // Sync CF_BillAdjustDetails and update CF_BillEntryDetails_CHCHead_ForBillAdjust
            var detailsToAdd = new List<CfBillAdjustDetail>();
            if (model.ChcDetails != null)
            {
                foreach (var chc in model.ChcDetails)
                {
                    bool isSection31 = chc.ChcId == "101" || chc.ChcId == "102" || chc.ChcId == "103" || chc.ChcId == "104"
                        || (chc.BillHead != null && (chc.BillHead.StartsWith("ITC", StringComparison.OrdinalIgnoreCase)
                            || chc.BillHead.StartsWith("CV", StringComparison.OrdinalIgnoreCase)
                            || chc.BillHead.StartsWith("VAT Curr", StringComparison.OrdinalIgnoreCase)));

                    detailsToAdd.Add(new CfBillAdjustDetail
                    {
                        AdjustmentNo = adjustmentNo,
                        Chcid = chc.ChcId,
                        BillHead = chc.BillHead,
                        ChcheadDescription = chc.ChcHeadDescription,
                        BillAmount = chc.Amount,
                        IsReceiptable = chc.IsReceiptable ? "Y" : "N",
                        EmployeeId = string.IsNullOrWhiteSpace(chc.EmployeeId) ? model.EmployeeId : chc.EmployeeId
                    });

                    if (chc.BillHead != null && !chc.BillHead.StartsWith("Expense", StringComparison.OrdinalIgnoreCase) && !isSection31)
                    {
                        decimal headNewTotal = chc.ActualAmount.HasValue && chc.ActualAmount.Value > 0 ? chc.ActualAmount.Value : chc.Amount;
                        var existingHead = await _chcHeadAdjustRepo.All().FirstOrDefaultAsync(c => c.BillNo == model.BillNo.Trim() && c.Chcid == chc.ChcId);
                        if (existingHead != null)
                        {
                            existingHead.BillAmount = headNewTotal;
                            existingHead.ModifyDate = DateTime.Now;
                            existingHead.Luser = model.Luser;
                            await _chcHeadAdjustRepo.UpdateAsync(existingHead);
                        }
                        else
                        {
                            await _chcHeadAdjustRepo.AddAsync(new CfBillEntryDetailsChcheadForBillAdjust
                            {
                                BillNo = model.BillNo.Trim(),
                                JobNo = model.BillNo.Trim(),
                                Chcid = chc.ChcId,
                                BillHead = chc.BillHead,
                                ChcheadDescription = chc.ChcHeadDescription,
                                BillAmount = headNewTotal,
                                IsReceiptable = chc.IsReceiptable ? "Y" : "N",
                                CompanyCode = model.CompanyCode,
                                EmployeeId = model.EmployeeId,
                                Luser = model.Luser,
                                Ldate = DateTime.Now,
                                Lip = model.Lip,
                                Lmac = model.Lmac
                            });
                        }
                    }
                }
            }

            // Ensure Section 3.1 deltas are recorded in CF_BillAdjustDetails if not already in ChcDetails
            var section31Items = new[]
            {
                new { Id = "101", Name = "ITC – Input Tax Credit", Diff = itcDiff, Nw = itcVal },
                new { Id = "102", Name = "CV – Customs Value", Diff = cvDiff, Nw = cvVal },
                new { Id = "103", Name = "VAT Curr. Acc on C&F", Diff = vatCfDiff, Nw = vatCfVal },
                new { Id = "104", Name = "VAT Curr. Acc on Transport", Diff = vatTrDiff, Nw = vatTrVal }
            };

            foreach (var s31 in section31Items)
            {
                if (s31.Diff != 0 && (model.ChcDetails == null || !model.ChcDetails.Any(c => c.ChcId == s31.Id)))
                {
                    detailsToAdd.Add(new CfBillAdjustDetail
                    {
                        AdjustmentNo = adjustmentNo,
                        Chcid = s31.Id,
                        BillHead = s31.Name,
                        ChcheadDescription = s31.Name + (s31.Diff > 0 ? " (Debit Note)" : " (Credit Note)"),
                        BillAmount = Math.Abs(s31.Diff),
                        IsReceiptable = "N",
                        EmployeeId = model.EmployeeId
                    });
                }
            }

            if (detailsToAdd.Any())
            {
                await _adjustDetailRepo.AddRangeAsync(detailsToAdd);
            }

            return adjustmentNo;
        }

        public async Task<string> GetNextAdjustmentNoAsync(string adjustmentType)
        {
            string prefix = adjustmentType != null && adjustmentType.Contains("Debit", StringComparison.OrdinalIgnoreCase) ? "DN" : "CN";
            string yearMonth = DateTime.Now.ToString("MMyy");
            string searchPattern = $"{prefix}_{yearMonth}_";

            try
            {
                var adjNos = await _adjustEntryRepo.All()
                    .AsNoTracking()
                    .Where(a => a.AdjustmentNo != null && a.AdjustmentNo.StartsWith(searchPattern))
                    .Select(a => a.AdjustmentNo)
                    .ToListAsync();

                int lastSeq = 0;
                foreach (var no in adjNos)
                {
                    if (!string.IsNullOrWhiteSpace(no) && no.Length >= 6)
                    {
                        var last6 = no.Substring(no.Length - 6);
                        if (int.TryParse(last6, out int seq) && seq > lastSeq)
                        {
                            lastSeq = seq;
                        }
                    }
                }

                return $"{prefix}_{yearMonth}_{(lastSeq + 1):D6}";
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not fetch next sequence for adjustment pattern {Pattern}. Using fallback.", searchPattern);
                return $"{prefix}_{yearMonth}_000001";
            }
        }

        public async Task<List<ChcHeadOptionDto>> GetChcHeadsAsync()
        {
            try
            {
                var list = await _chcDefRepo.All()
                    .AsNoTracking()
                    .OrderBy(c => c.Chchead)
                    .Select(c => new ChcHeadOptionDto
                    {
                        ChcId = c.Chcid,
                        ChcHead = c.Chchead,
                        Description = c.ChcheadDescription ?? string.Empty,
                        IsReceiptable = c.IsReceiptable == "Y" || c.IsReceiptable == "1" || c.IsReceiptable == "True" || c.IsReceiptable == "true"
                    })
                    .ToListAsync();

                return list;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetChcHeadsAsync");
                return new List<ChcHeadOptionDto>();
            }
        }

        // =========================================================================
        // 4. New Single-Screen SPA Implementation (Matching BillAdjustmentEntry.html)
        // =========================================================================
        public async Task<BillAdjustmentDashboardResponse> GetDashboardDataAsync(
            DateTime? dateFrom, 
            DateTime? dateTo, 
            string? branch = null, 
            string? mode = null, 
            string? customer = null)
        {
            EnsureConnectionOpen();

            try
            {
                var from = dateFrom ?? DateTime.Today.AddMonths(-6);
                var to = dateTo ?? DateTime.Today;
                var toExcl = to.Date.AddDays(1);

                var sql = @"
                    SELECT DISTINCT
                        COALESCE(b.BillNo, fb.BillNo) AS BillNo,
                        COALESCE(b.BillDate, TRY_CAST(fb.BillDate AS DATETIME), TRY_CONVERT(DATETIME, fb.BillDate, 103), TRY_CONVERT(DATETIME, fb.BillDate, 120)) AS BillDate,
                        COALESCE(NULLIF(b.JobNo, ''), fb.JobNo, '') AS JobNo,
                        COALESCE(et.ExpenseType, fb.ExpenseType, 'Sea Export (CTG)') AS Mode,
                        COALESCE(c.CustomerName, fb.CustomerName, '') AS CustomerName,
                        COALESCE(br.BranchName, comp.CompanyName, fb.CompanyName, 'Chittagong Office') AS BranchName,
                        COALESCE(b.BillAmount, TRY_CAST(fb.TotalAmount AS DECIMAL(18,2)), 0) AS BillAmount
                    FROM dbo.CF_BillEntry b WITH (NOLOCK)
                    FULL OUTER JOIN dbo.FinalBillInfo_ForBillAdjust fb WITH (NOLOCK) ON b.BillNo = fb.BillNo
                    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON b.CustomerID = c.CustomerID
                    LEFT JOIN dbo.Core_Branch br WITH (NOLOCK) ON b.CompanyCode = br.BranchCode
                    LEFT JOIN dbo.Core_Company comp WITH (NOLOCK) ON b.CompanyCode = comp.CompanyCode
                    LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON b.ExpenseTypeID = et.ExpenseTypeID
                    WHERE (@FromDate IS NULL OR CAST(COALESCE(b.BillDate, TRY_CAST(fb.BillDate AS DATETIME), TRY_CONVERT(DATETIME, fb.BillDate, 103), TRY_CONVERT(DATETIME, fb.BillDate, 120)) AS DATE) >= CAST(@FromDate AS DATE))
                      AND (@ToDateExcl IS NULL OR CAST(COALESCE(b.BillDate, TRY_CAST(fb.BillDate AS DATETIME), TRY_CONVERT(DATETIME, fb.BillDate, 103), TRY_CONVERT(DATETIME, fb.BillDate, 120)) AS DATE) < @ToDateExcl)
                    ORDER BY BillDate DESC, BillNo DESC;";

                var bills = (await _dbConnection.QueryAsync<dynamic>(sql, new { FromDate = from, ToDateExcl = toExcl })).ToList();

                var adjSql = @"
                    SELECT 
                        a.BillNo,
                        a.AdjustmentNo,
                        a.AdjustmentType,
                        a.AdjustmentDate,
                        ISNULL(a.Remarks, '') AS Remarks,
                        ISNULL(a.NotesReasonForCredit, '') AS Reason
                    FROM dbo.CF_BillAdjustmentEntry a WITH (NOLOCK)";
                var allAdjs = (await _dbConnection.QueryAsync<dynamic>(adjSql)).ToList();

                var adjsByBill = allAdjs.GroupBy(a => (string)a.BillNo, StringComparer.OrdinalIgnoreCase)
                                       .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

                var adjDetailsSql = @"
                    SELECT 
                        d.AdjustmentNo,
                        d.BillAmount,
                        d.CHCHeadDescription,
                        d.IsReceiptable
                    FROM dbo.CF_BillAdjustDetails d WITH (NOLOCK)";
                var allAdjDetails = (await _dbConnection.QueryAsync<dynamic>(adjDetailsSql)).ToList();
                var detailsByAdjNo = allAdjDetails.GroupBy(d => (string)d.AdjustmentNo, StringComparer.OrdinalIgnoreCase)
                                                  .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

                // Fetch voucher amounts for exact Debit Note and Credit Note breakdowns
                var voucherSql = @"
                    SELECT 
                        ve.InvoiceNo AS AdjustmentNo,
                        SUM(CASE WHEN ve.PeriodCodeNo = 'Adjusted Bill Debit Note' AND ved.TrType = 'Dr' THEN ved.DebitAmount ELSE 0 END) AS DnAmount,
                        SUM(CASE WHEN ve.PeriodCodeNo = 'Adjusted Bill Credit Note' AND ved.TrType = 'Cr' THEN ved.CreditAmount ELSE 0 END) AS CnAmount
                    FROM dbo.Acc_VoucherEntry ve WITH (NOLOCK)
                    JOIN dbo.Acc_VoucherEntryDetails ved WITH (NOLOCK) ON ve.VoucherEntryCodeNo = ved.VoucherEntryCodeNo
                    WHERE ve.PeriodCodeNo IN ('Adjusted Bill Debit Note', 'Adjusted Bill Credit Note')
                    GROUP BY ve.InvoiceNo";
                var allVouchers = (await _dbConnection.QueryAsync<dynamic>(voucherSql)).ToList();
                var vouchersByAdjNo = allVouchers.ToDictionary(
                    v => (string)v.AdjustmentNo,
                    v => (Dn: (decimal)(v.DnAmount ?? 0m), Cn: (decimal)(v.CnAmount ?? 0m)),
                    StringComparer.OrdinalIgnoreCase);

                var rows = new List<BillAdjustmentGridRowDto>();
                decimal totalDn = 0;
                decimal totalCn = 0;
                int adjustedBillsCount = 0;

                var allBranches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var allModes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var allCustomers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var b in bills)
                {
                    string bNo = (string)b.BillNo;
                    string brName = (string)b.BranchName;
                    string mName = (string)b.Mode;
                    string custName = (string)b.CustomerName;
                    decimal origAmt = (decimal)(b.BillAmount ?? 0m);

                    if (!string.IsNullOrWhiteSpace(brName)) allBranches.Add(brName);
                    if (!string.IsNullOrWhiteSpace(mName)) allModes.Add(mName);
                    if (!string.IsNullOrWhiteSpace(custName)) allCustomers.Add(custName);

                    if (!string.IsNullOrWhiteSpace(branch) && !string.Equals(brName, branch, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.IsNullOrWhiteSpace(mode) && !string.Equals(mName, mode, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.IsNullOrWhiteSpace(customer) && !string.Equals(custName, customer, StringComparison.OrdinalIgnoreCase))
                        continue;

                    decimal billDn = 0;
                    decimal billCn = 0;
                    string lastAdjType = string.Empty;
                    int adjCount = 0;

                    if (adjsByBill.TryGetValue(bNo, out var adjsList) && adjsList.Any())
                    {
                        adjCount = adjsList.Count;
                        adjustedBillsCount++;
                        var lastAdj = adjsList.Last();
                        lastAdjType = (string)lastAdj.AdjustmentType;

                        foreach (var adj in adjsList)
                        {
                            string adjNo = (string)adj.AdjustmentNo;
                            string aType = (string)adj.AdjustmentType;
                            decimal adjDn = 0;
                            decimal adjCn = 0;

                            if (vouchersByAdjNo.TryGetValue(adjNo, out var vAmt) && (vAmt.Dn > 0 || vAmt.Cn > 0))
                            {
                                adjDn = vAmt.Dn;
                                adjCn = vAmt.Cn;
                            }
                            else
                            {
                                bool isDn = aType.Contains("Debit", StringComparison.OrdinalIgnoreCase);
                                bool isCn = aType.Contains("Credit", StringComparison.OrdinalIgnoreCase);

                                if (detailsByAdjNo.TryGetValue(adjNo, out var dList) && dList.Any())
                                {
                                    foreach (var d in dList)
                                    {
                                        string desc = (string)(d.CHCHeadDescription ?? "");
                                        decimal bAmt = (decimal)(d.BillAmount ?? 0m);

                                        if (desc.Contains("Debit Note", StringComparison.OrdinalIgnoreCase))
                                        {
                                            adjDn += bAmt;
                                        }
                                        else if (desc.Contains("Credit Note", StringComparison.OrdinalIgnoreCase))
                                        {
                                            adjCn += bAmt;
                                        }
                                        else if (isDn && !isCn)
                                        {
                                            adjDn += bAmt;
                                        }
                                        else if (isCn && !isDn)
                                        {
                                            adjCn += bAmt;
                                        }
                                        else
                                        {
                                            adjDn += bAmt / 2m;
                                            adjCn += bAmt / 2m;
                                        }
                                    }
                                }
                            }

                            billDn += adjDn;
                            billCn += adjCn;
                        }
                    }

                    decimal adjNet = billDn - billCn;
                    decimal curAmt = origAmt + adjNet;

                    string status = "None";
                    if (billDn > 0 && billCn > 0) status = "DN+CN";
                    else if (billDn > 0) status = "DN";
                    else if (billCn > 0) status = "CN";

                    totalDn += billDn;
                    totalCn += billCn;

                    rows.Add(new BillAdjustmentGridRowDto
                    {
                        BillNo = bNo,
                        BillDate = (DateTime?)b.BillDate,
                        JobNo = (string)b.JobNo,
                        Mode = mName,
                        CustomerName = custName,
                        BranchName = brName,
                        BillAmount = origAmt,
                        AdjustedNet = adjNet,
                        CurrentAmount = curAmt,
                        Status = status,
                        AdjustmentCount = adjCount,
                        LastAdjustmentType = lastAdjType
                    });
                }

                return new BillAdjustmentDashboardResponse
                {
                    KPIs = new BillAdjustmentDashboardKPIsDto
                    {
                        TotalBillsInRange = rows.Count,
                        AdjustedBillsCount = adjustedBillsCount,
                        TotalDebitNotes = totalDn,
                        TotalCreditNotes = totalCn,
                        NetAdjustmentAmount = totalDn - totalCn
                    },
                    Rows = rows,
                    Branches = allBranches.OrderBy(x => x).ToList(),
                    Modes = allModes.OrderBy(x => x).ToList(),
                    Customers = allCustomers.OrderBy(x => x).ToList()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetDashboardDataAsync. DateFrom: {From}, DateTo: {To}", dateFrom, dateTo);
                return new BillAdjustmentDashboardResponse
                {
                    KPIs = new BillAdjustmentDashboardKPIsDto(),
                    Rows = new List<BillAdjustmentGridRowDto>(),
                    Branches = new List<string>(),
                    Modes = new List<string>(),
                    Customers = new List<string>()
                };
            }
        }

        public async Task<BillAdjustmentContextDto?> GetBillAdjustmentContextAsync(string billNo)
        {
            if (string.IsNullOrWhiteSpace(billNo)) return null;
            EnsureConnectionOpen();

            var screenData = await GetBillDetailsByBillNoAsync(billNo.Trim());
            if (screenData == null) return null;

            var result = new BillAdjustmentContextDto
            {
                Header = screenData.Header
            };

            // 1. Available heads master from CustomerHandilingCharge
            var availHeads = await GetChcHeadsAsync();
            result.AvailableHeads = availHeads;

            // 2. Load prior adjustments on this bill
            var histEntities = await _adjustEntryRepo.All()
                .AsNoTracking()
                .Where(a => a.BillNo == billNo.Trim())
                .OrderBy(a => a.AdjustmentDate)
                .ThenBy(a => a.Tc)
                .ToListAsync();

            var histRecords = histEntities.Select(a => new
            {
                AdjustmentNo = a.AdjustmentNo,
                Date = a.AdjustmentDate,
                Type = a.AdjustmentType,
                Mode = a.Remarks ?? string.Empty,
                Reason = !string.IsNullOrWhiteSpace(a.NotesReasonForCredit) ? a.NotesReasonForCredit : (a.Remarks ?? string.Empty)
            }).ToList();

            var adjNos = histRecords.Select(h => h.AdjustmentNo).ToList();
            var histDetails = new List<dynamic>();
            if (adjNos.Any())
            {
                var hDetEntities = await _adjustDetailRepo.All()
                    .AsNoTracking()
                    .Where(d => adjNos.Contains(d.AdjustmentNo))
                    .ToListAsync();

                histDetails = hDetEntities.Select(d => (dynamic)new
                {
                    AdjustmentNo = d.AdjustmentNo,
                    Chcid = d.Chcid,
                    BillHead = d.BillHead,
                    CHCHeadDescription = d.ChcheadDescription,
                    BillAmount = d.BillAmount
                }).ToList();

                // Fetch voucher records to get exact Debit Note & Credit Note breakdown
                var vSql = @"
                    SELECT 
                        ve.InvoiceNo AS AdjustmentNo,
                        ve.PeriodCodeNo,
                        ve.VoucherNo,
                        SUM(CASE WHEN ve.PeriodCodeNo = 'Adjusted Bill Debit Note' AND ved.TrType = 'Dr' THEN ved.DebitAmount ELSE 0 END) AS DnAmount,
                        SUM(CASE WHEN ve.PeriodCodeNo = 'Adjusted Bill Credit Note' AND ved.TrType = 'Cr' THEN ved.CreditAmount ELSE 0 END) AS CnAmount
                    FROM dbo.Acc_VoucherEntry ve WITH (NOLOCK)
                    JOIN dbo.Acc_VoucherEntryDetails ved WITH (NOLOCK) ON ve.VoucherEntryCodeNo = ved.VoucherEntryCodeNo
                    WHERE ve.InvoiceNo IN @AdjNos AND ve.PeriodCodeNo IN ('Adjusted Bill Debit Note', 'Adjusted Bill Credit Note')
                    GROUP BY ve.InvoiceNo, ve.PeriodCodeNo, ve.VoucherNo";
                var vRecords = (await _dbConnection.QueryAsync<dynamic>(vSql, new { AdjNos = adjNos })).ToList();
                var vouchersByAdjNo = vRecords
                    .GroupBy(v => (string)v.AdjustmentNo, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        g => g.Key,
                        g => new
                        {
                            Dn = g.Sum(x => (decimal)(x.DnAmount ?? 0m)),
                            Cn = g.Sum(x => (decimal)(x.CnAmount ?? 0m)),
                            Vouchers = string.Join(" · ", g.Select(x => (string)x.VoucherNo).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
                        },
                        StringComparer.OrdinalIgnoreCase);

                foreach (var h in histRecords)
                {
                    string aNo = (string)h.AdjustmentNo;
                    string aType = (string)h.Type;
                    decimal dn = 0;
                    decimal cn = 0;
                    string vNos = string.Empty;

                    if (vouchersByAdjNo.TryGetValue(aNo, out var vInfo) && (vInfo.Dn > 0 || vInfo.Cn > 0))
                    {
                        dn = vInfo.Dn;
                        cn = vInfo.Cn;
                        vNos = vInfo.Vouchers;
                    }
                    else
                    {
                        var dets = histDetails.Where(d => (string)d.AdjustmentNo == aNo).ToList();
                        bool isDn = aType.Contains("Debit", StringComparison.OrdinalIgnoreCase);
                        bool isCn = aType.Contains("Credit", StringComparison.OrdinalIgnoreCase);

                        if (dets.Any())
                        {
                            foreach (var d in dets)
                            {
                                string desc = (string)(d.CHCHeadDescription ?? "");
                                decimal bAmt = (decimal)(d.BillAmount ?? 0m);

                                if (desc.Contains("Debit Note", StringComparison.OrdinalIgnoreCase))
                                {
                                    dn += bAmt;
                                }
                                else if (desc.Contains("Credit Note", StringComparison.OrdinalIgnoreCase))
                                {
                                    cn += bAmt;
                                }
                                else if (isDn && !isCn)
                                {
                                    dn += bAmt;
                                }
                                else if (isCn && !isDn)
                                {
                                    cn += bAmt;
                                }
                                else
                                {
                                    dn += bAmt / 2m;
                                    cn += bAmt / 2m;
                                }
                            }
                        }
                    }

                    result.History.Add(new BillAdjustmentHistoryDto
                    {
                        AdjustmentNo = aNo,
                        Date = (DateTime?)h.Date,
                        Mode = string.Equals((string)h.Mode, "whole", StringComparison.OrdinalIgnoreCase) ? "whole" : "head",
                        Type = (dn > 0 && cn > 0) ? "DN+CN" : (dn > 0 ? "DN" : "CN"),
                        Dn = dn,
                        Cn = cn,
                        Net = dn - cn,
                        Reason = (string)h.Reason,
                        VoucherNos = vNos
                    });
                }
            }
            else
            {
                foreach (var h in histRecords)
                {
                    string aNo = (string)h.AdjustmentNo;
                    string aType = (string)h.Type;
                    result.History.Add(new BillAdjustmentHistoryDto
                    {
                        AdjustmentNo = aNo,
                        Date = (DateTime?)h.Date,
                        Mode = string.Equals((string)h.Mode, "whole", StringComparison.OrdinalIgnoreCase) ? "whole" : "head",
                        Type = aType.Contains("Debit") && aType.Contains("Credit") ? "DN+CN" : (aType.Contains("Debit") ? "DN" : "CN"),
                        Dn = 0,
                        Cn = 0,
                        Net = 0,
                        Reason = (string)h.Reason
                    });
                }
            }

            // 3. Map CHC Charges (Grouped into Agency Commission, Receiptable, Non-Receiptable, Transport)
            int hidSeq = 1;
            foreach (var chc in screenData.ChcCharges)
            {
                string hName = !string.IsNullOrWhiteSpace(chc.BillHead)
                    ? chc.BillHead
                    : (!string.IsNullOrWhiteSpace(chc.ChcHeadDescription)
                        ? chc.ChcHeadDescription
                        : (availHeads.FirstOrDefault(a => a.ChcId == chc.ChcId)?.ChcHead ?? chc.ChcId ?? ""));

                string gName = "Receiptable";
                if (hName.Contains("Agency", StringComparison.OrdinalIgnoreCase) || hName.Contains("Commission", StringComparison.OrdinalIgnoreCase))
                    gName = "Agency Commission";
                else if (hName.Contains("Transport", StringComparison.OrdinalIgnoreCase))
                    gName = "Transport";
                else if (!chc.IsReceiptable || hName.Contains("Processing", StringComparison.OrdinalIgnoreCase) || hName.Contains("Miscellaneous", StringComparison.OrdinalIgnoreCase))
                    gName = "Non-Receiptable";

                result.ChcRows.Add(new AdjustmentLineDto
                {
                    Hid = hidSeq++,
                    ChcId = chc.ChcId,
                    Name = hName,
                    Group = gName,
                    Rec = chc.IsReceiptable,
                    Before = chc.Amount,
                    After = chc.Amount,
                    Diff = 0
                });
            }

            // Fallback: If no CHC charges exist for this bill, load default master heads from CustomerHandilingCharge (matching JobBillEntry)
            if (!result.ChcRows.Any() && availHeads.Any())
            {
                foreach (var h in availHeads)
                {
                    string hName = !string.IsNullOrWhiteSpace(h.ChcHead) ? h.ChcHead : (!string.IsNullOrWhiteSpace(h.Description) ? h.Description : h.ChcId ?? "");
                    string gName = "Receiptable";
                    if (hName.Contains("Agency", StringComparison.OrdinalIgnoreCase) || hName.Contains("Commission", StringComparison.OrdinalIgnoreCase))
                        gName = "Agency Commission";
                    else if (hName.Contains("Transport", StringComparison.OrdinalIgnoreCase))
                        gName = "Transport";
                    else if (!h.IsReceiptable || hName.Contains("Processing", StringComparison.OrdinalIgnoreCase) || hName.Contains("Miscellaneous", StringComparison.OrdinalIgnoreCase))
                        gName = "Non-Receiptable";

                    result.ChcRows.Add(new AdjustmentLineDto
                    {
                        Hid = hidSeq++,
                        ChcId = h.ChcId,
                        Name = hName,
                        Group = gName,
                        Rec = h.IsReceiptable,
                        Before = 0m,
                        After = 0m,
                        Diff = 0m
                    });
                }
            }

            // 4. Map Tax / Accounting Fields (ITC, CV, VAT on C&F, VAT on Transport)
            result.FieldRows = new List<BillAdjustmentFieldRowDto>
            {
                new() { Hid = 101, FieldCode = "ITC", Name = "ITC – Input Tax Credit", Cur = screenData.Header.Itc, Nw = screenData.Header.Itc },
                new() { Hid = 102, FieldCode = "CV", Name = "CV – Customs Value", Cur = screenData.Header.Cv, Nw = screenData.Header.Cv },
                new() { Hid = 103, FieldCode = "VAT_CF", Name = "VAT Curr. Acc on C&F", Cur = screenData.Header.VatCurrAccCf, Nw = screenData.Header.VatCurrAccCf },
                new() { Hid = 104, FieldCode = "VAT_TR", Name = "VAT Curr. Acc on Transport", Cur = screenData.Header.VatCurrAccTransport, Nw = screenData.Header.VatCurrAccTransport }
            };

            // 5. Map Expenses in Detail with inclusion status (Included in BillNo vs Included in AdjNo vs Available)
            string jobNo = screenData.Header?.JobNo?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(jobNo))
            {
                jobNo = await _dbConnection.ExecuteScalarAsync<string>(
                    "SELECT TOP 1 JobNo FROM dbo.CF_BillEntry WITH (NOLOCK) WHERE BillNo = @BillNo",
                    new { BillNo = billNo.Trim() }) ?? string.Empty;
            }

            // A. Expenses included in previous adjustments on this bill
            var adjExpenseMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (adjNos.Any())
            {
                foreach (var d in histDetails)
                {
                    string hName = (string)(d.BillHead ?? string.Empty);
                    string chId = (string)(d.Chcid ?? string.Empty);
                    string adjNo = (string)(d.AdjustmentNo ?? string.Empty);
                    if (!string.IsNullOrWhiteSpace(hName))
                    {
                        string cleanName = hName.Replace("Expense – ", "", StringComparison.OrdinalIgnoreCase).Replace("Expense - ", "", StringComparison.OrdinalIgnoreCase).Trim();
                        adjExpenseMap[cleanName] = adjNo;
                        adjExpenseMap[hName.Trim()] = adjNo;
                    }
                    if (!string.IsNullOrWhiteSpace(chId))
                    {
                        adjExpenseMap[chId.Trim()] = adjNo;
                    }
                }
            }

            // Also check CF_BillEntryDetails_ForBillAdjust
            var adjExpRows = (await _dbConnection.QueryAsync<dynamic>(
                @"SELECT ISNULL(ExpenseHeadID, '') AS ExpenseHeadId, ISNULL(BillHead, '') AS BillHead, ISNULL(ActualAmount, 0) AS ActualAmount
                  FROM dbo.CF_BillEntryDetails_ForBillAdjust WITH (NOLOCK)
                  WHERE BillNo = @BillNo",
                new { BillNo = billNo.Trim() })).ToList();
            string latestAdjNo = histRecords.Any() ? (string)histRecords.Last().AdjustmentNo : string.Empty;
            var excludedHeads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var excludedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in adjExpRows)
            {
                string ehId = (string)r.ExpenseHeadId;
                string bHead = (string)r.BillHead;
                decimal actAmt = (decimal)r.ActualAmount;

                if (actAmt <= 0)
                {
                    if (!string.IsNullOrWhiteSpace(ehId)) excludedHeads.Add(ehId.Trim());
                    if (!string.IsNullOrWhiteSpace(bHead)) excludedNames.Add(bHead.Trim());
                    if (!string.IsNullOrWhiteSpace(ehId)) adjExpenseMap.Remove(ehId.Trim());
                    if (!string.IsNullOrWhiteSpace(bHead)) adjExpenseMap.Remove(bHead.Trim());
                }
                else if (!string.IsNullOrWhiteSpace(latestAdjNo))
                {
                    if (!string.IsNullOrWhiteSpace(ehId) && !adjExpenseMap.ContainsKey(ehId))
                        adjExpenseMap[ehId] = latestAdjNo;
                    if (!string.IsNullOrWhiteSpace(bHead) && !adjExpenseMap.ContainsKey(bHead))
                        adjExpenseMap[bHead] = latestAdjNo;
                }
            }

            // B. Expenses included in the bill entry page (CF_BillEntryDetails)
            var billedExpRows = (await _dbConnection.QueryAsync<dynamic>(
                @"SELECT 
                    ISNULL(expD.ExpenseHeadID, '') AS ExpenseHeadId,
                    COALESCE(NULLIF(eh.ExpenseHead, ''), NULLIF(expD.BillHead, ''), expD.ExpenseHeadID, '') AS ExpenseHead,
                    ISNULL(expD.ActualAmount, ISNULL(expD.ExpenseBillAmount, ISNULL(expD.EstimatedAmount, 0))) AS Amount,
                    CASE WHEN eh.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(1 AS BIT) END AS IsReceiptable
                  FROM dbo.CF_BillEntryDetails expD WITH (NOLOCK)
                  LEFT JOIN dbo.CF_Def_ExpenseHead eh WITH (NOLOCK) ON expD.ExpenseHeadID = eh.ExpenseHeadID
                  WHERE expD.BillNo = @BillNo",
                new { BillNo = billNo.Trim() })).ToList();

            var billedHeadSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var billedNameSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in billedExpRows)
            {
                string bId = (string)b.ExpenseHeadId;
                string bName = (string)b.ExpenseHead;
                if (!string.IsNullOrWhiteSpace(bId)) billedHeadSet.Add(bId.Trim());
                if (!string.IsNullOrWhiteSpace(bName)) billedNameSet.Add(bName.Trim());
            }

            // Also check FinalBillInfo_ForBillAdjust
            var finalExpRows = (await _dbConnection.QueryAsync<dynamic>(
                @"SELECT ISNULL(ExpenseHead, '') AS ExpenseHead, ISNULL(TRY_CAST(Amount AS DECIMAL(18,2)), 0) AS Amount
                  FROM dbo.FinalBillInfo_ForBillAdjust WITH (NOLOCK)
                  WHERE BillNo = @BillNo AND ISNULL(ExpenseHead, '') <> ''",
                new { BillNo = billNo.Trim() })).ToList();
            foreach (var f in finalExpRows)
            {
                string fName = (string)f.ExpenseHead;
                if (!string.IsNullOrWhiteSpace(fName)) billedNameSet.Add(fName.Trim());
            }

            // C. Job OFR Expenses (unbilled expenses available to include)
            var ofrExpenses = new List<dynamic>();
            if (!string.IsNullOrWhiteSpace(jobNo))
            {
                string ofrSql = @"
                    SELECT 
                        ISNULL(fr.ExpenseHeadId, '') AS ExpenseHeadId,
                        COALESCE(NULLIF(eh.ExpenseHead, ''), fr.ExpenseHeadId, '') AS ExpenseHead,
                        ISNULL(fr.ActualAmount, ISNULL(fr.EstimatedAmount, 0)) AS Amount,
                        CASE WHEN eh.IsReceiptable IN ('Y', '1', 'True', 'true') THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS IsReceiptable
                    FROM dbo.CF_OperationalFundRequisitionDetails fr WITH (NOLOCK)
                    LEFT JOIN dbo.CF_Def_ExpenseHead eh WITH (NOLOCK) ON fr.ExpenseHeadId = eh.ExpenseHeadID
                    WHERE fr.JobNo = @JobNo AND ISNULL(fr.ExpenseHeadId, '') <> ''";
                ofrExpenses = (await _dbConnection.QueryAsync<dynamic>(ofrSql, new { JobNo = jobNo })).ToList();
            }

            // D. Combine and resolve status
            var uniqueExpenses = new Dictionary<string, (string Id, string Name, bool Rec, decimal Amount)>(StringComparer.OrdinalIgnoreCase);

            foreach (var exp in screenData.ExpenseDetails)
            {
                string key = !string.IsNullOrWhiteSpace(exp.ExpenseHead) ? exp.ExpenseHead.Trim() : exp.ExpenseHeadId.Trim();
                if (!string.IsNullOrWhiteSpace(key) && !uniqueExpenses.ContainsKey(key))
                {
                    uniqueExpenses[key] = (exp.ExpenseHeadId, exp.ExpenseHead, exp.IsReceiptable, exp.ActualAmount > 0 ? exp.ActualAmount : exp.EstimatedAmount);
                }
            }

            foreach (var b in billedExpRows)
            {
                string bName = (string)b.ExpenseHead;
                string bId = (string)b.ExpenseHeadId;
                decimal bAmt = (decimal)b.Amount;
                bool bRec = (bool)b.IsReceiptable;
                string key = !string.IsNullOrWhiteSpace(bName) ? bName.Trim() : bId.Trim();
                if (!string.IsNullOrWhiteSpace(key) && !uniqueExpenses.ContainsKey(key))
                {
                    uniqueExpenses[key] = (bId, bName, bRec, bAmt);
                }
            }

            foreach (var o in ofrExpenses)
            {
                string oName = (string)o.ExpenseHead;
                string oId = (string)o.ExpenseHeadId;
                decimal oAmt = (decimal)o.Amount;
                bool oRec = (bool)o.IsReceiptable;
                string key = !string.IsNullOrWhiteSpace(oName) ? oName.Trim() : oId.Trim();
                if (!string.IsNullOrWhiteSpace(key) && !uniqueExpenses.ContainsKey(key))
                {
                    uniqueExpenses[key] = (oId, oName, oRec, oAmt);
                }
            }

            int eidSeq = 201;
            foreach (var kvp in uniqueExpenses)
            {
                var item = kvp.Value;
                string expId = item.Id ?? string.Empty;
                string expName = item.Name ?? string.Empty;

                string doneStatus = string.Empty;

                // Priority 1: Included in prior adjustment
                if (!string.IsNullOrWhiteSpace(expId) && adjExpenseMap.TryGetValue(expId, out var foundAdjId))
                {
                    doneStatus = foundAdjId;
                }
                else if (!string.IsNullOrWhiteSpace(expName) && adjExpenseMap.TryGetValue(expName, out var foundAdjName))
                {
                    doneStatus = foundAdjName;
                }
                // Priority 2: Included in original bill entry page (and not excluded in prior adjustment)
                else if (!excludedHeads.Contains(expId) && !excludedNames.Contains(expName) &&
                         ((!string.IsNullOrWhiteSpace(expId) && billedHeadSet.Contains(expId)) ||
                          (!string.IsNullOrWhiteSpace(expName) && billedNameSet.Contains(expName))))
                {
                    doneStatus = billNo.Trim();
                }

                result.ExpenseRows.Add(new BillAdjustmentExpenseRowDto
                {
                    Eid = eidSeq++,
                    ExpenseId = expId,
                    Name = expName,
                    Rec = item.Rec,
                    Amount = item.Amount,
                    Done = doneStatus,
                    Incl = false
                });
            }

            return result;
        }

        public async Task<CommonReturnViewModel> DeleteAdjustmentAsync(string adjustmentNo)
        {
            var response = new CommonReturnViewModel();
            if (string.IsNullOrWhiteSpace(adjustmentNo))
            {
                response.Success = false;
                response.Message = "Adjustment No is required.";
                return response;
            }

            await _adjustEntryRepo.BeginTransactionAsync();
            try
            {
                var details = await _adjustDetailRepo.All()
                    .Where(d => d.AdjustmentNo == adjustmentNo)
                    .ToListAsync();
                if (details.Any())
                {
                    await _adjustDetailRepo.DeleteRangeAsync(details);
                }

                var entry = await _adjustEntryRepo.All()
                    .FirstOrDefaultAsync(a => a.AdjustmentNo == adjustmentNo);
                if (entry != null)
                {
                    await _adjustEntryRepo.DeleteAsync(entry);
                }

                EnsureConnectionOpen();
                var vCodes = (await _dbConnection.QueryAsync<string>(
                    "SELECT VoucherEntryCodeNo FROM dbo.Acc_VoucherEntry WHERE InvoiceNo = @AdjustmentNo",
                    new { AdjustmentNo = adjustmentNo })).ToList();

                if (vCodes.Any())
                {
                    await _dbConnection.ExecuteAsync(
                        "DELETE FROM dbo.Acc_VoucherEntryDetails WHERE VoucherEntryCodeNo IN @Codes",
                        new { Codes = vCodes });

                    await _dbConnection.ExecuteAsync(
                        "DELETE FROM dbo.Acc_VoucherEntry WHERE VoucherEntryCodeNo IN @Codes",
                        new { Codes = vCodes });
                }

                await _adjustEntryRepo.CommitTransactionAsync();
                response.Success = true;
                response.Message = $"Adjustment '{adjustmentNo}' deleted successfully.";
                return response;
            }
            catch (Exception ex)
            {
                await _adjustEntryRepo.RollbackTransactionAsync();
                _logger.LogError(ex, "Error deleting adjustment {AdjustmentNo}", adjustmentNo);
                response.Success = false;
                response.Message = $"Failed to delete adjustment: {ex.Message}";
                return response;
            }
        }

        private static bool IsProcedureNotFound(Exception ex, string procedureName)
        {
            if (ex == null) return false;
            var msg = ex.Message;
            return msg.Contains("Could not find stored procedure", StringComparison.OrdinalIgnoreCase) ||
                   msg.Contains(procedureName, StringComparison.OrdinalIgnoreCase);
        }

        private void EnsureConnectionOpen()
        {
            if (_dbConnection.State != ConnectionState.Open)
            {
                _dbConnection.Open();
            }
        }
    }
}
