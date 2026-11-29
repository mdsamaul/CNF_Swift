CREATE OR ALTER PROCEDURE [dbo].[SP_Rpt_CashFlowStatement]
    @Main_CompanyCode NVARCHAR(50) = NULL,
    @BranchCode       NVARCHAR(50) = NULL,
    @FromDate         DATETIME     = NULL,
    @ToDate           DATETIME     = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

    -- Defaults: 3 months
    IF @FromDate IS NULL
        SET @FromDate = DATEADD(MONTH, -3, CAST(GETDATE() AS DATE));
    IF @ToDate IS NULL
        SET @ToDate = CAST(GETDATE() AS DATE);

    DECLARE @FromDateOnly DATE = CAST(@FromDate AS DATE);
    DECLARE @ToDateOnly   DATE = CAST(@ToDate AS DATE);
    DECLARE @ToDateExcl   DATE = DATEADD(DAY, 1, @ToDateOnly);

    SET @Main_CompanyCode = LTRIM(RTRIM(ISNULL(@Main_CompanyCode, '')));
    SET @BranchCode       = LTRIM(RTRIM(ISNULL(@BranchCode, '')));
    IF @BranchCode = 'All' OR @BranchCode = '0' SET @BranchCode = '';
    IF @Main_CompanyCode = 'All' OR @Main_CompanyCode = '0' SET @Main_CompanyCode = '';

    -- Pad/normalize company and branch for indexing
    DECLARE @CompCodeNorm NVARCHAR(50) = @Main_CompanyCode;
    IF LEN(@CompCodeNorm) = 1 SET @CompCodeNorm = '00' + @CompCodeNorm;
    ELSE IF LEN(@CompCodeNorm) = 2 SET @CompCodeNorm = '0' + @CompCodeNorm;

    DECLARE @BranchCodeNorm NVARCHAR(50) = @BranchCode;
    IF LEN(@BranchCodeNorm) = 1 SET @BranchCodeNorm = '0' + @BranchCodeNorm;

    ------------------------------------------------------------------------------------------
    -- 1. Identify ALL Cash & Bank Ledgers (SubControl 102004 - Cash & Cash Equivalent)
    ------------------------------------------------------------------------------------------
    CREATE TABLE #CashBankLedgers (
        AccCode NVARCHAR(50) COLLATE DATABASE_DEFAULT PRIMARY KEY
    );

    INSERT INTO #CashBankLedgers (AccCode)
    SELECT DISTINCT code
    FROM (
        -- General Ledgers under Cash & Cash Equivalent
        SELECT gl.GeneralLedgerCodeNo AS code
        FROM dbo.Acc_GeneralLedger gl WITH (NOLOCK)
        WHERE gl.SubControlLedgerCodeNo = '102004'
           OR gl.GeneralLedgerCodeNo LIKE '102004%'
           OR gl.SubsidiaryLedgerCodeNo LIKE '102004%'
        UNION
        -- Sub-Subsidiary Ledgers under Cash & Cash Equivalent
        SELECT ssl.SubSubsidiaryLedgerCodeNo
        FROM dbo.Acc_SubSubsidiaryLedger ssl WITH (NOLOCK)
        WHERE ssl.SubControlLedgerCodeNo = '102004'
           OR ssl.SubSubsidiaryLedgerCodeNo LIKE '102004%'
        UNION
        -- Fallback: any account named Cash in Hand / Cash Account
        SELECT gl.GeneralLedgerCodeNo
        FROM dbo.Acc_GeneralLedger gl WITH (NOLOCK)
        WHERE gl.GeneralLedgerName LIKE '%Cash in Hand%'
           OR gl.GeneralLedgerName LIKE '%Cash Account%'
    ) t;

    ------------------------------------------------------------------------------------------
    -- 2. Calculate Opening Cash & Bank Balance before @FromDateOnly
    ------------------------------------------------------------------------------------------
    -- 2.1 From Opening Balance Setup Table (acc code stored in SubSusidiaryLedgerCodeNo)
    DECLARE @TotalOB DECIMAL(18, 2) = 0;

    SELECT @TotalOB = ISNULL(SUM(
        CASE 
            WHEN ob.TrType IN ('Debit', 'Dr', 'DR', 'D') THEN ISNULL(ob.OpeningBalance, 0)
            ELSE -ISNULL(ob.OpeningBalance, 0)
        END
    ), 0)
    FROM dbo.Acc_Company_Opening_Balance ob WITH (NOLOCK)
    INNER JOIN #CashBankLedgers cbl 
        ON COALESCE(NULLIF(ob.GeneralLedgerCodeNo, ''), ob.SubSusidiaryLedgerCodeNo) = cbl.AccCode
    WHERE ob.DeletedAt IS NULL
      AND (@Main_CompanyCode = '' OR ob.Main_CompanyCode = @Main_CompanyCode OR ob.CompanyCode = @Main_CompanyCode OR ob.CompanyCode = @CompCodeNorm)
      AND (@BranchCode = ''       OR ob.BranchCode       = @BranchCode       OR ob.BranchCode       = @BranchCodeNorm)
    OPTION (RECOMPILE);

    -- 2.2 From Vouchers prior to @FromDateOnly on Cash/Bank accounts
    DECLARE @PriorNetMovement DECIMAL(18, 2) = 0;

    SELECT @PriorNetMovement = ISNULL(SUM(ISNULL(vd.DebitAmount, 0) - ISNULL(vd.CreditAmount, 0)), 0)
    FROM dbo.Acc_VoucherEntry v WITH (NOLOCK)
    INNER JOIN dbo.Acc_VoucherEntryDetails vd WITH (NOLOCK) 
        ON v.VoucherEntryCodeNo = vd.VoucherEntryCodeNo
    INNER JOIN #CashBankLedgers cbl 
        ON vd.AccCode = cbl.AccCode
    WHERE v.VoucherDate < @FromDateOnly
      AND (v.IsApproved IN ('Y', '1', 'Approved', 'Posted') OR v.IsApproved IS NULL)
      AND (v.IsActive IS NULL OR v.IsActive IN ('1', 'Y', 'True'))
      AND (@Main_CompanyCode = '' OR v.Main_CompanyCode = @Main_CompanyCode OR v.CompanyCode = @Main_CompanyCode OR v.CompanyCode = @CompCodeNorm)
      AND (@BranchCode = ''       OR v.BranchCode       = @BranchCode       OR v.BranchCode       = @BranchCodeNorm)
    OPTION (RECOMPILE);

    DECLARE @OpeningCash DECIMAL(18, 2) = @TotalOB + @PriorNetMovement;

    ------------------------------------------------------------------------------------------
    -- 3. Identify Posted Vouchers involving Cash & Bank in the specified period
    ------------------------------------------------------------------------------------------
    CREATE TABLE #CashInvolvingVouchers (
        VoucherEntryCodeNo NVARCHAR(50) COLLATE DATABASE_DEFAULT PRIMARY KEY
    );

    INSERT INTO #CashInvolvingVouchers (VoucherEntryCodeNo)
    SELECT DISTINCT v.VoucherEntryCodeNo
    FROM dbo.Acc_VoucherEntry v WITH (NOLOCK)
    INNER JOIN dbo.Acc_VoucherEntryDetails vd WITH (NOLOCK) 
        ON v.VoucherEntryCodeNo = vd.VoucherEntryCodeNo
    INNER JOIN #CashBankLedgers cbl 
        ON vd.AccCode = cbl.AccCode
    WHERE v.VoucherDate >= @FromDateOnly 
      AND v.VoucherDate <  @ToDateExcl
      AND (v.IsApproved IN ('Y', '1', 'Approved', 'Posted') OR v.IsApproved IS NULL)
      AND (v.IsActive IS NULL OR v.IsActive IN ('1', 'Y', 'True'))
      AND (@Main_CompanyCode = '' OR v.Main_CompanyCode = @Main_CompanyCode OR v.CompanyCode = @Main_CompanyCode OR v.CompanyCode = @CompCodeNorm)
      AND (@BranchCode = ''       OR v.BranchCode       = @BranchCode       OR v.BranchCode       = @BranchCodeNorm)
    OPTION (RECOMPILE);

    -- Period Net Cash Movement on Cash & Bank accounts directly
    DECLARE @PeriodNetMovement DECIMAL(18, 2) = 0;

    SELECT @PeriodNetMovement = ISNULL(SUM(ISNULL(vd.DebitAmount, 0) - ISNULL(vd.CreditAmount, 0)), 0)
    FROM dbo.Acc_VoucherEntry v WITH (NOLOCK)
    INNER JOIN dbo.Acc_VoucherEntryDetails vd WITH (NOLOCK) 
        ON v.VoucherEntryCodeNo = vd.VoucherEntryCodeNo
    INNER JOIN #CashBankLedgers cbl 
        ON vd.AccCode = cbl.AccCode
    WHERE v.VoucherDate >= @FromDateOnly 
      AND v.VoucherDate <  @ToDateExcl
      AND (v.IsApproved IN ('Y', '1', 'Approved', 'Posted') OR v.IsApproved IS NULL)
      AND (v.IsActive IS NULL OR v.IsActive IN ('1', 'Y', 'True'))
      AND (@Main_CompanyCode = '' OR v.Main_CompanyCode = @Main_CompanyCode OR v.CompanyCode = @Main_CompanyCode OR v.CompanyCode = @CompCodeNorm)
      AND (@BranchCode = ''       OR v.BranchCode       = @BranchCode       OR v.BranchCode       = @BranchCodeNorm)
    OPTION (RECOMPILE);

    ------------------------------------------------------------------------------------------
    -- 4. Calculate Net Cash Impact on Non-Cash Counterpart Accounts & Classify Activities
    ------------------------------------------------------------------------------------------
    CREATE TABLE #GroupedActivityItems (
        ActivityType            NVARCHAR(50),
        ActivityOrder           INT,
        GeneralLedgerCodeNo     NVARCHAR(50),
        GeneralLedgerName       NVARCHAR(300),
        SubSubsidiaryLedgerName NVARCHAR(200),
        Receipts                DECIMAL(18, 2),
        Payments                DECIMAL(18, 2),
        NetAmount               DECIMAL(18, 2),
        DisplayLabel            NVARCHAR(350)
    );

    SELECT
        vd.AccCode,
        SUM(ISNULL(vd.CreditAmount, 0) - ISNULL(vd.DebitAmount, 0)) AS Net
    INTO #Acc
    FROM #CashInvolvingVouchers civ
    INNER JOIN dbo.Acc_VoucherEntryDetails vd WITH (NOLOCK)
        ON vd.VoucherEntryCodeNo = civ.VoucherEntryCodeNo
    WHERE NOT EXISTS (SELECT 1 FROM #CashBankLedgers cbl WHERE cbl.AccCode = vd.AccCode)
    GROUP BY vd.AccCode
    HAVING ABS(SUM(ISNULL(vd.CreditAmount, 0) - ISNULL(vd.DebitAmount, 0))) >= 0.005;

    INSERT INTO #GroupedActivityItems (
        ActivityType,
        ActivityOrder,
        GeneralLedgerCodeNo,
        GeneralLedgerName,
        SubSubsidiaryLedgerName,
        Receipts,
        Payments,
        NetAmount,
        DisplayLabel
    )
    SELECT
        CASE 
            -- Investing: 101 Non-Current Assets (PPE, Intangibles)
            WHEN COALESCE(gl.ControlLedgerCodeNo, ssl.ControlLedgerCodeNo, SUBSTRING(a.AccCode, 1, 3)) = '101'
                THEN 'Investing'
            -- Financing: 201 Equity, 202 Non-Current Liabilities (Loans)
            WHEN COALESCE(gl.ControlLedgerCodeNo, ssl.ControlLedgerCodeNo, SUBSTRING(a.AccCode, 1, 3)) IN ('201', '202')
                THEN 'Financing'
            -- Operating: 3 (Expenses), 4 (Incomes), 102 (Current Assets excl Cash), 203 (Current Liabilities)
            ELSE 'Operating'
        END AS ActivityType,
        CASE 
            WHEN COALESCE(gl.ControlLedgerCodeNo, ssl.ControlLedgerCodeNo, SUBSTRING(a.AccCode, 1, 3)) = '101'
                THEN 2
            WHEN COALESCE(gl.ControlLedgerCodeNo, ssl.ControlLedgerCodeNo, SUBSTRING(a.AccCode, 1, 3)) IN ('201', '202')
                THEN 3
            ELSE 1
        END AS ActivityOrder,
        a.AccCode AS GeneralLedgerCodeNo,
        -- Human-readable name with (code)
        COALESCE(
            CASE 
                WHEN c.CustomerID IS NOT NULL THEN CONCAT(c.CustomerName, ' (', c.CustomerID, ')')
                WHEN s.SupplierID IS NOT NULL THEN CONCAT(s.SupplierName, ' (', s.SupplierID, ')')
                WHEN b.AccountNO IS NOT NULL THEN CONCAT(b.AccountName, ' (', b.AccountNO, ')')
                WHEN ex.ExpenseHeadID IS NOT NULL THEN CONCAT(ex.ExpenseHead, ' (', ex.ExpenseHeadID, ')')
                WHEN d.DivisionCode IS NOT NULL THEN CONCAT(d.DivisionName, ' (', d.DivisionCode, ')')
            END,
            NULLIF(gl.GeneralLedgerName, ''),
            ssl.SubSubsidiaryLedgerName,
            a.AccCode
        ) AS GeneralLedgerName,
        COALESCE(scl.SubControlLedgerName, ssl.SubSubsidiaryLedgerName, 'General Activity') AS SubSubsidiaryLedgerName,
        CASE WHEN a.Net >= 0 THEN a.Net ELSE 0 END AS Receipts,
        CASE WHEN a.Net <  0 THEN ABS(a.Net) ELSE 0 END AS Payments,
        a.Net AS NetAmount,
        CASE 
            WHEN a.Net >= 0 THEN 'Receipts from ' + COALESCE(
                CASE 
                    WHEN c.CustomerID IS NOT NULL THEN CONCAT(c.CustomerName, ' (', c.CustomerID, ')')
                    WHEN s.SupplierID IS NOT NULL THEN CONCAT(s.SupplierName, ' (', s.SupplierID, ')')
                    WHEN b.AccountNO IS NOT NULL THEN CONCAT(b.AccountName, ' (', b.AccountNO, ')')
                    WHEN ex.ExpenseHeadID IS NOT NULL THEN CONCAT(ex.ExpenseHead, ' (', ex.ExpenseHeadID, ')')
                    WHEN d.DivisionCode IS NOT NULL THEN CONCAT(d.DivisionName, ' (', d.DivisionCode, ')')
                END,
                NULLIF(gl.GeneralLedgerName, ''),
                ssl.SubSubsidiaryLedgerName,
                a.AccCode
            )
            ELSE 'Payments for ' + COALESCE(
                CASE 
                    WHEN c.CustomerID IS NOT NULL THEN CONCAT(c.CustomerName, ' (', c.CustomerID, ')')
                    WHEN s.SupplierID IS NOT NULL THEN CONCAT(s.SupplierName, ' (', s.SupplierID, ')')
                    WHEN b.AccountNO IS NOT NULL THEN CONCAT(b.AccountName, ' (', b.AccountNO, ')')
                    WHEN ex.ExpenseHeadID IS NOT NULL THEN CONCAT(ex.ExpenseHead, ' (', ex.ExpenseHeadID, ')')
                    WHEN d.DivisionCode IS NOT NULL THEN CONCAT(d.DivisionName, ' (', d.DivisionCode, ')')
                END,
                NULLIF(gl.GeneralLedgerName, ''),
                ssl.SubSubsidiaryLedgerName,
                a.AccCode
            )
        END AS DisplayLabel
    FROM #Acc a
    LEFT JOIN dbo.Acc_GeneralLedger gl WITH (NOLOCK)
        ON gl.GeneralLedgerCodeNo = a.AccCode
    LEFT JOIN dbo.Acc_SubSubsidiaryLedger ssl WITH (NOLOCK)
        ON ssl.SubSubsidiaryLedgerCodeNo = COALESCE(gl.SubsidiaryLedgerCodeNo, a.AccCode)
    LEFT JOIN dbo.Acc_SubControlLedger scl WITH (NOLOCK)
        ON scl.SubControlLedgerCodeNo = COALESCE(gl.SubControlLedgerCodeNo, ssl.SubControlLedgerCodeNo, SUBSTRING(a.AccCode, 1, 6))
    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK)
        ON (gl.GeneralLedgerName = c.CustomerID OR gl.GeneralLedgerName LIKE '%(' + c.CustomerID + ')')
    LEFT JOIN dbo.Sales_Def_Supplier s WITH (NOLOCK)
        ON (gl.GeneralLedgerName = s.SupplierID OR gl.GeneralLedgerName LIKE '%(' + s.SupplierID + ')')
    LEFT JOIN dbo.Core_BankAccountInformation b WITH (NOLOCK)
        ON (gl.GeneralLedgerName = b.AccountNO OR gl.GeneralLedgerName LIKE '%(' + b.AccountNO + ')')
    LEFT JOIN dbo.CF_Def_ExpenseHead ex WITH (NOLOCK)
        ON (gl.GeneralLedgerName = ex.ExpenseHeadID OR gl.GeneralLedgerName LIKE '%(' + ex.ExpenseHeadID + ')')
    LEFT JOIN dbo.HRM_Def_Division d WITH (NOLOCK)
        ON (gl.GeneralLedgerName = d.DivisionCode OR gl.GeneralLedgerName LIKE '%(' + d.DivisionCode + ')');

    ------------------------------------------------------------------------------------------
    -- 5. Result Set 1: Detail Lines for Activities
    ------------------------------------------------------------------------------------------
    SELECT 
        ActivityType,
        ActivityOrder,
        GeneralLedgerCodeNo,
        GeneralLedgerName,
        SubSubsidiaryLedgerName,
        Receipts AS TotalReceipts,
        Payments AS TotalPayments,
        NetAmount,
        DisplayLabel
    FROM #GroupedActivityItems
    ORDER BY ActivityOrder, NetAmount DESC, GeneralLedgerName;

    ------------------------------------------------------------------------------------------
    -- 6. Result Set 2: Summary Reconciliation
    ------------------------------------------------------------------------------------------
    DECLARE @OperatingFlow DECIMAL(18, 2) = ISNULL((SELECT SUM(NetAmount) FROM #GroupedActivityItems WHERE ActivityType = 'Operating'), 0);
    DECLARE @InvestingFlow DECIMAL(18, 2) = ISNULL((SELECT SUM(NetAmount) FROM #GroupedActivityItems WHERE ActivityType = 'Investing'), 0);
    DECLARE @FinancingFlow DECIMAL(18, 2) = ISNULL((SELECT SUM(NetAmount) FROM #GroupedActivityItems WHERE ActivityType = 'Financing'), 0);
    DECLARE @NetFlow       DECIMAL(18, 2) = @OperatingFlow + @InvestingFlow + @FinancingFlow;
    DECLARE @ClosingCash   DECIMAL(18, 2) = @OpeningCash + @PeriodNetMovement;
    DECLARE @Diff          DECIMAL(18, 2) = @ClosingCash - (@OpeningCash + @NetFlow);

    SELECT 
        @OpeningCash   AS OpeningCashAndBank,
        @OperatingFlow AS OperatingCashFlow,
        @InvestingFlow AS InvestingCashFlow,
        @FinancingFlow AS FinancingCashFlow,
        @NetFlow       AS NetCashFlow,
        @ClosingCash   AS ClosingCashAndBank,
        @Diff          AS Difference,
        CASE WHEN ABS(@Diff) < 0.01 THEN 1 ELSE 0 END AS IsReconciled;

    -- Cleanup
    DROP TABLE #Acc;
    DROP TABLE #CashBankLedgers;
    DROP TABLE #CashInvolvingVouchers;
    DROP TABLE #GroupedActivityItems;
END;
