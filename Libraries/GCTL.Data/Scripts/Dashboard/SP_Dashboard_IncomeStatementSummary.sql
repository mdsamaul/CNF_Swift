SET ANSI_NULLS ON
GO
SET QUOTED_IDENTIFIER ON
GO

CREATE OR ALTER PROCEDURE dbo.SP_Dashboard_IncomeStatementSummary
    @FromDate DATE = NULL,
    @ToDate DATE = NULL,
    @BranchCode NVARCHAR(50) = '',
    @Main_CompanyCode NVARCHAR(50) = ''
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

    IF @FromDate IS NULL SET @FromDate = DATEADD(MONTH, -3, CAST(GETDATE() AS DATE));
    IF @ToDate IS NULL SET @ToDate = CAST(GETDATE() AS DATE);
    SET @BranchCode = LTRIM(RTRIM(ISNULL(@BranchCode, '')));
    IF @BranchCode = 'All' SET @BranchCode = '';
    SET @Main_CompanyCode = LTRIM(RTRIM(ISNULL(@Main_CompanyCode, '')));
    IF @Main_CompanyCode = '0' OR @Main_CompanyCode = 'All' SET @Main_CompanyCode = '';

    DECLARE @FromDateD  DATE = CAST(@FromDate AS DATE);
    DECLARE @ToDateExcl DATE = DATEADD(DAY, 1, CAST(@ToDate AS DATE));

    ------------------------------------------------------------------
    -- 1. Execute Rpt_proc_IncomeStatementReportF2 into Temp Table
    ------------------------------------------------------------------
    CREATE TABLE #IS
    (
        [Level] INT,
        Code NVARCHAR(50),
        ParticularName NVARCHAR(250),
        Particulars NVARCHAR(320),
        ParentCode NVARCHAR(50),
        Section NVARCHAR(20),
        Debit NUMERIC(18,2),
        Credit NUMERIC(18,2),
        Amount NUMERIC(18,2),
        IsTotal BIT,
        BranchCode NVARCHAR(50)
    );

    INSERT INTO #IS
    EXEC dbo.Rpt_proc_IncomeStatementReportF2
        @Main_CompanyCode = @Main_CompanyCode,
        @BranchCode = @BranchCode,
        @FromDate = @FromDate,
        @ToDate = @ToDate;

    ------------------------------------------------------------------
    -- Calculations for KPIs (Matching Income Statement Report)
    ------------------------------------------------------------------
    DECLARE @TotalRev NUMERIC(18,2) = ISNULL((SELECT Amount FROM #IS WHERE Section = 'Income' AND IsTotal = 1), 0);
    DECLARE @OpRev NUMERIC(18,2) = ISNULL((SELECT SUM(Amount) FROM #IS WHERE Section = 'Income' AND [Level] = 2 AND (Code = '401' OR Code LIKE '401%')), 0);
    IF @OpRev = 0 SET @OpRev = @TotalRev;
    DECLARE @NonOpRev NUMERIC(18,2) = @TotalRev - @OpRev;

    DECLARE @DirectExp NUMERIC(18,2) = ISNULL((SELECT SUM(Amount) FROM #IS WHERE Section = 'Expense' AND [Level] = 2 AND (Code = '301' OR Code LIKE '301%' OR Code = '305' OR Code LIKE '305%')), 0);
    DECLARE @IndirectExp NUMERIC(18,2) = ISNULL((SELECT SUM(Amount) FROM #IS WHERE Section = 'Expense' AND [Level] = 2 AND (Code = '302' OR Code LIKE '302%')), 0);
    DECLARE @FinCost NUMERIC(18,2) = ISNULL((SELECT SUM(Amount) FROM #IS WHERE Section = 'Expense' AND [Level] = 2 AND (Code = '303' OR Code LIKE '303%')), 0);
    DECLARE @TaxExp NUMERIC(18,2) = ISNULL((SELECT SUM(Amount) FROM #IS WHERE Section = 'Expense' AND [Level] = 2 AND (Code = '304' OR Code LIKE '304%')), 0);

    DECLARE @TotalExp NUMERIC(18,2) = ISNULL((SELECT Amount FROM #IS WHERE Section = 'Expense' AND IsTotal = 1), 0);
    IF @DirectExp = 0 AND @IndirectExp = 0 AND @TotalExp > 0
    BEGIN
        SET @DirectExp = @TotalExp;
    END

    DECLARE @GrossProfit NUMERIC(18,2) = @OpRev - @DirectExp;
    DECLARE @NetProfit NUMERIC(18,2) = @TotalRev - @TotalExp;

    ---------------------------------------------------------------------
    -- RESULT SET 1: KPIs
    ---------------------------------------------------------------------
    SELECT 
        @TotalRev AS TotalRevenue,
        @OpRev AS OperatingRevenue,
        @NonOpRev AS NonOperatingRevenue,
        @DirectExp AS DirectExpenses,
        @GrossProfit AS GrossProfit,
        @IndirectExp AS IndirectExpenses,
        @FinCost AS FinanceCost,
        @TaxExp AS TaxExpense,
        @NetProfit AS NetProfit,
        CASE WHEN @OpRev <> 0 THEN ROUND((@GrossProfit / @OpRev) * 100.0, 2) ELSE 0 END AS GPMarginPct,
        CASE WHEN @TotalRev <> 0 THEN ROUND((@NetProfit / @TotalRev) * 100.0, 2) ELSE 0 END AS NPMarginPct,
        CASE WHEN @OpRev <> 0 THEN ROUND((@DirectExp / @OpRev) * 100.0, 1) ELSE 0 END AS DirectPctOfRevenue;

    ---------------------------------------------------------------------
    -- RESULT SET 2: Expense Composition (Top 7 Expense Heads with Name)
    ---------------------------------------------------------------------
    SELECT TOP 7
        LTRIM(RTRIM(ParticularName)) AS Label,
        Amount
    FROM #IS
    WHERE Section = 'Expense' AND [Level] = 5 AND Amount > 0
    ORDER BY Amount DESC;

    ---------------------------------------------------------------------
    -- RESULT SET 3: Statement Grid Rows (Exact match with Income Statement Report)
    ---------------------------------------------------------------------
    SELECT 
        CASE 
            WHEN IsTotal = 1 THEN ParticularName
            WHEN [Level] = 1 THEN ParticularName
            ELSE Particulars
        END AS Label,
        CASE 
            WHEN [Level] = 1 AND IsTotal = 0 THEN NULL 
            ELSE Amount 
        END AS Amt,
        CASE 
            WHEN @TotalRev <> 0 AND Amount <> 0 AND [Level] > 1 
                THEN ROUND((ABS(Amount) / @TotalRev) * 100.0, 2)
            ELSE NULL 
        END AS Pct,
        CASE 
            WHEN IsTotal = 1 THEN 'total'
            WHEN [Level] = 1 THEN 'head'
            WHEN [Level] = 2 THEN 'sub'
            ELSE 'item'
        END AS Kind,
        [Level],
        Code,
        IsTotal
    FROM #IS;

    ---------------------------------------------------------------------
    -- RESULT SET 4: Monthly Trends (Revenue vs Expense vs Net)
    ---------------------------------------------------------------------
    -- PERF: revenue/expense ledgers resolved once; aggregate per month/type/TrType on plain columns,
    --       FORMAT() only on the final month rows. Same totals and output as before.
    CREATE TABLE #GlIE (AccCode NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY, IsRev BIT NOT NULL, IsExp BIT NOT NULL);
    INSERT #GlIE (AccCode, IsRev, IsExp)
    SELECT gl.GeneralLedgerCodeNo,
           CASE WHEN gl.GroupLedgerCodeNo IN ('4') OR gl.GroupLedgerCodeNo LIKE '4%' THEN 1 ELSE 0 END,
           CASE WHEN gl.GroupLedgerCodeNo IN ('3') OR gl.GroupLedgerCodeNo LIKE '3%' THEN 1 ELSE 0 END
    FROM dbo.Acc_GeneralLedger gl WITH (NOLOCK)
    WHERE (gl.IsActive IS NULL OR gl.IsActive IN ('1', 'Y', 'True'))
      AND (gl.GroupLedgerCodeNo IN ('3', '4') OR gl.GroupLedgerCodeNo LIKE '3%' OR gl.GroupLedgerCodeNo LIKE '4%');

    SELECT
        FORMAT(m.MonthStart, 'yyyy-MM') AS MonthKey,
        FORMAT(m.MonthStart, 'MMM yy') AS MonthLabel,
        SUM(CASE WHEN m.IsRev = 1 AND m.TrType = 'Cr' THEN m.SumCr
                 WHEN m.IsRev = 1 AND m.TrType = 'Dr' THEN -m.SumDr
                 ELSE 0 END) AS Revenue,
        SUM(CASE WHEN m.IsExp = 1 AND m.TrType = 'Dr' THEN m.SumDr
                 WHEN m.IsExp = 1 AND m.TrType = 'Cr' THEN -m.SumCr
                 ELSE 0 END) AS Expense,
        SUM(CASE WHEN m.IsRev = 1 AND m.TrType = 'Cr' THEN m.SumCr
                 WHEN m.IsRev = 1 AND m.TrType = 'Dr' THEN -m.SumDr
                 ELSE 0 END) -
        SUM(CASE WHEN m.IsExp = 1 AND m.TrType = 'Dr' THEN m.SumDr
                 WHEN m.IsExp = 1 AND m.TrType = 'Cr' THEN -m.SumCr
                 ELSE 0 END) AS NetProfit
    FROM (
        SELECT DATEFROMPARTS(YEAR(ve.VoucherDate), MONTH(ve.VoucherDate), 1) AS MonthStart,
               g.IsRev, g.IsExp, ved.TrType,
               SUM(ISNULL(ved.CreditAmount, 0)) AS SumCr,
               SUM(ISNULL(ved.DebitAmount, 0))  AS SumDr
        FROM dbo.Acc_VoucherEntry ve WITH (NOLOCK)
        INNER JOIN dbo.Acc_VoucherEntryDetails ved WITH (NOLOCK) ON ved.VoucherEntryCodeNo = ve.VoucherEntryCodeNo
        INNER JOIN #GlIE g ON g.AccCode = ved.AccCode
        WHERE (ve.IsApproved IN ('Y', 'Posted', '1') OR ve.IsApproved IS NULL)
          AND (ve.IsActive IS NULL OR ve.IsActive IN ('1', 'Y'))
          AND ve.VoucherDate >= @FromDateD AND ve.VoucherDate < @ToDateExcl
          AND (@Main_CompanyCode = '' OR ve.Main_CompanyCode = @Main_CompanyCode OR ve.CompanyCode = @Main_CompanyCode)
          AND (@BranchCode = '' OR ve.BranchCode = @BranchCode)
        GROUP BY DATEFROMPARTS(YEAR(ve.VoucherDate), MONTH(ve.VoucherDate), 1), g.IsRev, g.IsExp, ved.TrType
    ) m
    GROUP BY m.MonthStart
    ORDER BY MonthKey;

    DROP TABLE #GlIE;

    DROP TABLE #IS;
END;
GO
