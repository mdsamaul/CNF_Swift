CREATE OR ALTER PROCEDURE [dbo].[Rpt_proc_TrialBalanceReportF2]
    @Main_CompanyCode NVARCHAR(50) = '',
    @BranchCode       NVARCHAR(50) = '',
    @FromDate         DATETIME     = NULL,
    @ToDate           DATETIME     = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

    IF @FromDate IS NULL SET @FromDate = DATEADD(MONTH, -3, CAST(GETDATE() AS DATE));
    IF @ToDate IS NULL SET @ToDate = CAST(GETDATE() AS DATE);

    DECLARE @FromDateD  DATE = CAST(@FromDate AS DATE);
    DECLARE @ToDateExcl DATE = DATEADD(DAY, 1, CAST(@ToDate AS DATE));

    SET @Main_CompanyCode = LTRIM(RTRIM(ISNULL(@Main_CompanyCode, '')));
    SET @BranchCode       = LTRIM(RTRIM(ISNULL(@BranchCode, '')));
    IF @BranchCode = 'All' SET @BranchCode = '';

    -- Pad/normalize company and branch for index-seek performance
    DECLARE @CompCodeNorm NVARCHAR(50) = @Main_CompanyCode;
    IF LEN(@CompCodeNorm) = 1 SET @CompCodeNorm = '00' + @CompCodeNorm;
    ELSE IF LEN(@CompCodeNorm) = 2 SET @CompCodeNorm = '0' + @CompCodeNorm;

    DECLARE @BranchCodeNorm NVARCHAR(50) = @BranchCode;
    IF LEN(@BranchCodeNorm) = 1 SET @BranchCodeNorm = '0' + @BranchCodeNorm;

    ------------------------------------------------------------------
    -- 1. Initial Opening from Acc_Company_Opening_Balance
    ------------------------------------------------------------------
    CREATE TABLE #PreOp
    (
        AccCode NVARCHAR(50) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        OpDr    NUMERIC(18,2) NOT NULL,
        OpCr    NUMERIC(18,2) NOT NULL
    );

    INSERT INTO #PreOp (AccCode, OpDr, OpCr)
    SELECT
        LTRIM(RTRIM(COALESCE(NULLIF(ob.GeneralLedgerCodeNo, ''), ob.SubSusidiaryLedgerCodeNo))) AS AccCode,
        SUM(CASE WHEN ob.TrType IN ('Dr', 'Debit', 'D') THEN ISNULL(ob.OpeningBalance, 0) ELSE 0 END),
        SUM(CASE WHEN ob.TrType IN ('Cr', 'Credit', 'C') THEN ISNULL(ob.OpeningBalance, 0) ELSE 0 END)
    FROM dbo.Acc_Company_Opening_Balance ob
    WHERE ob.DeletedAt IS NULL
      AND (@Main_CompanyCode = '' OR ob.Main_CompanyCode = @Main_CompanyCode OR ob.CompanyCode = @Main_CompanyCode OR ob.CompanyCode = @CompCodeNorm)
      AND (@BranchCode = ''       OR ob.BranchCode       = @BranchCode       OR ob.BranchCode       = @BranchCodeNorm)
    GROUP BY LTRIM(RTRIM(COALESCE(NULLIF(ob.GeneralLedgerCodeNo, ''), ob.SubSusidiaryLedgerCodeNo)));

    ------------------------------------------------------------------
    -- 2. Vouchers from Acc_VoucherEntry + Details (Indexed Temp Table)
    ------------------------------------------------------------------
    CREATE TABLE #AppVouchers
    (
        VoucherEntryCodeNo NVARCHAR(50) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        IsPre BIT NOT NULL
    );

    INSERT INTO #AppVouchers (VoucherEntryCodeNo, IsPre)
    SELECT 
        ve.VoucherEntryCodeNo,
        MAX(CASE WHEN ve.VoucherDate < @FromDateD THEN 1 ELSE 0 END)
    FROM dbo.Acc_VoucherEntry ve
    WHERE ve.IsApproved IN ('Y', '1', 'Approved')
      AND ve.VoucherDate < @ToDateExcl
      AND (@Main_CompanyCode = '' OR ve.Main_CompanyCode = @Main_CompanyCode OR ve.CompanyCode = @Main_CompanyCode OR ve.CompanyCode = @CompCodeNorm)
      AND (@BranchCode = ''       OR ve.BranchCode       = @BranchCode       OR ve.BranchCode       = @BranchCodeNorm)
    GROUP BY ve.VoucherEntryCodeNo;

    CREATE TABLE #PreVouchers
    (
        AccCode NVARCHAR(50) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        PreDr   NUMERIC(18,2) NOT NULL,
        PreCr   NUMERIC(18,2) NOT NULL,
        PerDr   NUMERIC(18,2) NOT NULL,
        PerCr   NUMERIC(18,2) NOT NULL
    );

    INSERT INTO #PreVouchers (AccCode, PreDr, PreCr, PerDr, PerCr)
    SELECT
        LTRIM(RTRIM(ved.AccCode)),
        SUM(CASE WHEN av.IsPre = 1 AND ved.TrType IN ('Dr', 'Debit', 'D') THEN ISNULL(ved.DebitAmount, 0)  ELSE 0 END),
        SUM(CASE WHEN av.IsPre = 1 AND ved.TrType IN ('Cr', 'Credit', 'C') THEN ISNULL(ved.CreditAmount, 0) ELSE 0 END),
        SUM(CASE WHEN av.IsPre = 0 AND ved.TrType IN ('Dr', 'Debit', 'D') THEN ISNULL(ved.DebitAmount, 0)  ELSE 0 END),
        SUM(CASE WHEN av.IsPre = 0 AND ved.TrType IN ('Cr', 'Credit', 'C') THEN ISNULL(ved.CreditAmount, 0) ELSE 0 END)
    FROM (
        -- PERF: aggregate on raw AccCode / TrType / IsPre first (cheap hash on plain columns),
        --       then trim + regroup the small result. Same totals.
        SELECT ved.AccCode, ved.TrType, av.IsPre,
               SUM(ISNULL(ved.DebitAmount, 0)) AS DebitAmount, SUM(ISNULL(ved.CreditAmount, 0)) AS CreditAmount
        FROM #AppVouchers av
        JOIN dbo.Acc_VoucherEntryDetails ved ON ved.VoucherEntryCodeNo = av.VoucherEntryCodeNo
        GROUP BY ved.AccCode, ved.TrType, av.IsPre
    ) ved
    CROSS APPLY (SELECT ved.IsPre AS IsPre) av
    GROUP BY LTRIM(RTRIM(ved.AccCode));

    DROP TABLE #AppVouchers;

    ------------------------------------------------------------------
    -- 3. Combine Raw Leaves
    ------------------------------------------------------------------
    CREATE TABLE #RawLeaves
    (
        AccCode NVARCHAR(50) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        InitDr  NUMERIC(18,2) NOT NULL,
        InitCr  NUMERIC(18,2) NOT NULL,
        PerDr   NUMERIC(18,2) NOT NULL,
        PerCr   NUMERIC(18,2) NOT NULL
    );

    INSERT INTO #RawLeaves (AccCode, InitDr, InitCr, PerDr, PerCr)
    SELECT
        COALESCE(o.AccCode, v.AccCode),
        ISNULL(o.OpDr, 0) + ISNULL(v.PreDr, 0),
        ISNULL(o.OpCr, 0) + ISNULL(v.PreCr, 0),
        ISNULL(v.PerDr, 0),
        ISNULL(v.PerCr, 0)
    FROM #PreOp o
    FULL OUTER JOIN #PreVouchers v ON v.AccCode = o.AccCode;

    DROP TABLE #PreOp;
    DROP TABLE #PreVouchers;

    ------------------------------------------------------------------
    -- 4. Chart of Accounts Hierarchy Map from Acc_GeneralLedger & Parents
    ------------------------------------------------------------------
    CREATE TABLE #COAMap
    (
        AccCode       NVARCHAR(50)  COLLATE DATABASE_DEFAULT PRIMARY KEY,
        AccName       NVARCHAR(250) COLLATE DATABASE_DEFAULT,
        GroupCode     NVARCHAR(50)  COLLATE DATABASE_DEFAULT,
        GroupName     NVARCHAR(250) COLLATE DATABASE_DEFAULT,
        ControlCode   NVARCHAR(50)  COLLATE DATABASE_DEFAULT,
        ControlName   NVARCHAR(250) COLLATE DATABASE_DEFAULT,
        SubCode       NVARCHAR(50)  COLLATE DATABASE_DEFAULT,
        SubName       NVARCHAR(250) COLLATE DATABASE_DEFAULT,
        SubSubCode    NVARCHAR(50)  COLLATE DATABASE_DEFAULT,
        SubSubName    NVARCHAR(250) COLLATE DATABASE_DEFAULT
    );

    INSERT INTO #COAMap
    SELECT
        gl.GeneralLedgerCodeNo AS AccCode,
        COALESCE(
            CASE 
                WHEN c.CustomerID IS NOT NULL THEN CONCAT(c.CustomerName, ' (', c.CustomerID, ')')
                WHEN s.SupplierID IS NOT NULL THEN CONCAT(s.SupplierName, ' (', s.SupplierID, ')')
                WHEN b.AccountNO IS NOT NULL THEN CONCAT(b.AccountName, ' (', b.AccountNO, ')')
                WHEN ex.ExpenseHeadID IS NOT NULL THEN CONCAT(ex.ExpenseHead, ' (', ex.ExpenseHeadID, ')')
                WHEN d.DivisionCode IS NOT NULL THEN d.DivisionName
            END,
            NULLIF(gl.GeneralLedgerName, ''),
            gl.GeneralLedgerCodeNo
        ) AS AccName,
        COALESCE(gl.GroupLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 1), '1') AS GroupCode,
        COALESCE(grp.GroupLedgerName, 
            CASE SUBSTRING(gl.GeneralLedgerCodeNo, 1, 1)
                WHEN '1' THEN 'Assets'
                WHEN '2' THEN 'Equities & Liabilities'
                WHEN '3' THEN 'Cost & Expenses'
                ELSE 'Revenues, Incomes & Gain Or Loss'
            END) AS GroupName,
        COALESCE(gl.ControlLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 3), '101') AS ControlCode,
        COALESCE(ctrl.ControlLedgerName, 'Control ' + SUBSTRING(gl.GeneralLedgerCodeNo, 1, 3)) AS ControlName,
        COALESCE(gl.SubControlLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 6), '101001') AS SubCode,
        COALESCE(subc.SubControlLedgerName, 'Sub-Control ' + SUBSTRING(gl.GeneralLedgerCodeNo, 1, 6)) AS SubName,
        COALESCE(gl.SubsidiaryLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 11), '10100100001') AS SubSubCode,
        COALESCE(subs.SubsidiaryLedgerName, 'Subsidiary ' + SUBSTRING(gl.GeneralLedgerCodeNo, 1, 11)) AS SubSubName
    FROM dbo.Acc_GeneralLedger gl
    LEFT JOIN dbo.Acc_GroupLedger grp ON grp.GroupLedgerCodeNo = COALESCE(gl.GroupLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 1))
    LEFT JOIN dbo.Acc_ControlLedger ctrl ON ctrl.ControlLedgerCodeNo = COALESCE(gl.ControlLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 3))
    LEFT JOIN dbo.Acc_SubControlLedger subc ON subc.SubControlLedgerCodeNo = COALESCE(gl.SubControlLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 6))
    LEFT JOIN dbo.Acc_SubsidiaryLedger subs ON subs.SubsidiaryLedgerCodeNo = COALESCE(gl.SubsidiaryLedgerCodeNo, SUBSTRING(gl.GeneralLedgerCodeNo, 1, 11))
    LEFT JOIN dbo.Sales_Customer c ON gl.GeneralLedgerName = c.CustomerID
    LEFT JOIN dbo.Sales_Def_Supplier s ON gl.GeneralLedgerName = s.SupplierID
    LEFT JOIN dbo.Core_BankAccountInformation b ON gl.GeneralLedgerName = b.AccountNO
    LEFT JOIN dbo.CF_Def_ExpenseHead ex ON gl.GeneralLedgerName = ex.ExpenseHeadID
    LEFT JOIN dbo.HRM_Def_Division d ON gl.GeneralLedgerName = d.DivisionCode;

    ------------------------------------------------------------------
    -- 5. Level 5 Leaf Accounts with proper Dr/Cr presentation
    ------------------------------------------------------------------
    CREATE TABLE #Leaf
    (
        GLCode        NVARCHAR(50)  COLLATE DATABASE_DEFAULT PRIMARY KEY,
        GroupCode     NVARCHAR(50)  COLLATE DATABASE_DEFAULT NOT NULL,
        GroupName     NVARCHAR(250) COLLATE DATABASE_DEFAULT NOT NULL,
        ControlCode   NVARCHAR(50)  COLLATE DATABASE_DEFAULT NOT NULL,
        ControlName   NVARCHAR(250) COLLATE DATABASE_DEFAULT NOT NULL,
        SubCode       NVARCHAR(50)  COLLATE DATABASE_DEFAULT NOT NULL,
        SubName       NVARCHAR(250) COLLATE DATABASE_DEFAULT NOT NULL,
        SubSubCode    NVARCHAR(50)  COLLATE DATABASE_DEFAULT NOT NULL,
        SubSubName    NVARCHAR(250) COLLATE DATABASE_DEFAULT NOT NULL,
        GLName        NVARCHAR(250) COLLATE DATABASE_DEFAULT NOT NULL,
        OpeningDebit  NUMERIC(18,2) NOT NULL,
        OpeningCredit NUMERIC(18,2) NOT NULL,
        PeriodDebit   NUMERIC(18,2) NOT NULL,
        PeriodCredit  NUMERIC(18,2) NOT NULL,
        ClosingDebit  NUMERIC(18,2) NOT NULL,
        ClosingCredit NUMERIC(18,2) NOT NULL
    );

    INSERT INTO #Leaf
    SELECT
        rl.AccCode,
        COALESCE(c.GroupCode, SUBSTRING(rl.AccCode, 1, 1), '1'),
        COALESCE(c.GroupName, CASE SUBSTRING(rl.AccCode, 1, 1) WHEN '1' THEN 'Assets' WHEN '2' THEN 'Equities & Liabilities' WHEN '3' THEN 'Cost & Expenses' ELSE 'Revenues, Incomes & Gain Or Loss' END),
        COALESCE(c.ControlCode, SUBSTRING(rl.AccCode, 1, 3), '101'),
        COALESCE(c.ControlName, 'Control ' + SUBSTRING(rl.AccCode, 1, 3)),
        COALESCE(c.SubCode, SUBSTRING(rl.AccCode, 1, 6), '101001'),
        COALESCE(c.SubName, 'Sub-Control ' + SUBSTRING(rl.AccCode, 1, 6)),
        COALESCE(c.SubSubCode, SUBSTRING(rl.AccCode, 1, 11), '10100100001'),
        COALESCE(c.SubSubName, 'Subsidiary ' + SUBSTRING(rl.AccCode, 1, 11)),
        COALESCE(c.AccName, rl.AccCode),
        -- Opening Debit / Credit
        CASE WHEN (rl.InitDr - rl.InitCr) > 0 THEN (rl.InitDr - rl.InitCr) ELSE 0 END,
        CASE WHEN (rl.InitDr - rl.InitCr) < 0 THEN (rl.InitCr - rl.InitDr) ELSE 0 END,
        -- Period
        rl.PerDr,
        rl.PerCr,
        -- Closing Debit / Credit
        CASE WHEN ((rl.InitDr - rl.InitCr) + (rl.PerDr - rl.PerCr)) > 0 THEN ((rl.InitDr - rl.InitCr) + (rl.PerDr - rl.PerCr)) ELSE 0 END,
        CASE WHEN ((rl.InitDr - rl.InitCr) + (rl.PerDr - rl.PerCr)) < 0 THEN -((rl.InitDr - rl.InitCr) + (rl.PerDr - rl.PerCr)) ELSE 0 END
    FROM #RawLeaves rl
    LEFT JOIN #COAMap c ON c.AccCode = rl.AccCode
    WHERE (rl.InitDr <> 0 OR rl.InitCr <> 0 OR rl.PerDr <> 0 OR rl.PerCr <> 0);

    DROP TABLE #RawLeaves;
    DROP TABLE #COAMap;

    ------------------------------------------------------------------
    -- 6. Hierarchical Roll-Up with NETTED Parent Presentation
    -- (Parents show Net Opening and Net Closing matching Server standard)
    ------------------------------------------------------------------
    CREATE TABLE #Out
    (
        [Level]        INT,
        Code           NVARCHAR(50),
        ParticularName NVARCHAR(250),
        Particulars    NVARCHAR(320),
        ParentCode     NVARCHAR(50),
        OpeningDebit   NUMERIC(18,2),
        OpeningCredit  NUMERIC(18,2),
        PeriodDebit    NUMERIC(18,2),
        PeriodCredit   NUMERIC(18,2),
        ClosingDebit   NUMERIC(18,2),
        ClosingCredit  NUMERIC(18,2),
        BranchCode     NVARCHAR(50),
        SortG          NVARCHAR(50),
        SortC          NVARCHAR(50),
        SortS          NVARCHAR(50),
        SortSS         NVARCHAR(50),
        SortGL         NVARCHAR(50),
        IsTotal        BIT
    );

    -- Level 1: Groups (Netted Opening & Closing)
    INSERT INTO #Out
    SELECT
        1,
        l.GroupCode,
        l.GroupName,
        l.GroupCode + ' - ' + l.GroupName,
        NULL,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) > 0 THEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) < 0 THEN (SUM(l.OpeningCredit) - SUM(l.OpeningDebit)) ELSE 0 END,
        SUM(l.PeriodDebit),
        SUM(l.PeriodCredit),
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) > 0 THEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) < 0 THEN (SUM(l.ClosingCredit) - SUM(l.ClosingDebit)) ELSE 0 END,
        @BranchCode,
        l.GroupCode, '', '', '', '',
        0
    FROM #Leaf l
    GROUP BY l.GroupCode, l.GroupName;

    -- Level 2: Control Ledgers (Netted Opening & Closing)
    INSERT INTO #Out
    SELECT
        2,
        l.ControlCode,
        l.ControlName,
        l.ControlCode + ' - ' + l.ControlName,
        l.GroupCode,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) > 0 THEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) < 0 THEN (SUM(l.OpeningCredit) - SUM(l.OpeningDebit)) ELSE 0 END,
        SUM(l.PeriodDebit),
        SUM(l.PeriodCredit),
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) > 0 THEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) < 0 THEN (SUM(l.ClosingCredit) - SUM(l.ClosingDebit)) ELSE 0 END,
        @BranchCode,
        l.GroupCode, l.ControlCode, '', '', '',
        0
    FROM #Leaf l
    GROUP BY l.GroupCode, l.ControlCode, l.ControlName;

    -- Level 3: Sub-Control Ledgers (Netted Opening & Closing)
    INSERT INTO #Out
    SELECT
        3,
        l.SubCode,
        l.SubName,
        l.SubCode + ' - ' + l.SubName,
        l.ControlCode,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) > 0 THEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) < 0 THEN (SUM(l.OpeningCredit) - SUM(l.OpeningDebit)) ELSE 0 END,
        SUM(l.PeriodDebit),
        SUM(l.PeriodCredit),
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) > 0 THEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) < 0 THEN (SUM(l.ClosingCredit) - SUM(l.ClosingDebit)) ELSE 0 END,
        @BranchCode,
        l.GroupCode, l.ControlCode, l.SubCode, '', '',
        0
    FROM #Leaf l
    GROUP BY l.GroupCode, l.ControlCode, l.SubCode, l.SubName;

    -- Level 4: Subsidiary Ledgers (Netted Opening & Closing)
    INSERT INTO #Out
    SELECT
        4,
        l.SubSubCode,
        l.SubSubName,
        l.SubSubCode + ' - ' + l.SubSubName,
        l.SubCode,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) > 0 THEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.OpeningDebit) - SUM(l.OpeningCredit)) < 0 THEN (SUM(l.OpeningCredit) - SUM(l.OpeningDebit)) ELSE 0 END,
        SUM(l.PeriodDebit),
        SUM(l.PeriodCredit),
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) > 0 THEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) ELSE 0 END,
        CASE WHEN (SUM(l.ClosingDebit) - SUM(l.ClosingCredit)) < 0 THEN (SUM(l.ClosingCredit) - SUM(l.ClosingDebit)) ELSE 0 END,
        @BranchCode,
        l.GroupCode, l.ControlCode, l.SubCode, l.SubSubCode, '',
        0
    FROM #Leaf l
    GROUP BY l.GroupCode, l.ControlCode, l.SubCode, l.SubSubCode, l.SubSubName;

    -- Level 5: General Ledgers (Leaf accounts - exact Dr/Cr)
    INSERT INTO #Out
    SELECT
        5,
        l.GLCode,
        l.GLName,
        l.GLCode + ' - ' + l.GLName,
        l.SubSubCode,
        l.OpeningDebit,
        l.OpeningCredit,
        l.PeriodDebit,
        l.PeriodCredit,
        l.ClosingDebit,
        l.ClosingCredit,
        @BranchCode,
        l.GroupCode, l.ControlCode, l.SubCode, l.SubSubCode, l.GLCode,
        0
    FROM #Leaf l;

    -- Level 0: Grand Total (Balanced Sum of Level 1 Groups)
    INSERT INTO #Out
    SELECT
        0,
        '',
        'Grand Total',
        'Grand Total',
        NULL,
        SUM(o.OpeningDebit),
        SUM(o.OpeningCredit),
        SUM(o.PeriodDebit),
        SUM(o.PeriodCredit),
        SUM(o.ClosingDebit),
        SUM(o.ClosingCredit),
        @BranchCode,
        'ZZZZ', 'ZZZZ', 'ZZZZ', 'ZZZZ', 'ZZZZ',
        1
    FROM #Out o
    WHERE o.[Level] = 1;

    DROP TABLE #Leaf;

    ------------------------------------------------------------------
    -- 7. Final Output (guaranteed sorted hierarchical order)
    ------------------------------------------------------------------
    SELECT
        [Level],
        Code,
        ParticularName,
        Particulars,
        ParentCode,
        OpeningDebit,
        OpeningCredit,
        PeriodDebit,
        PeriodCredit,
        ClosingDebit,
        ClosingCredit,
        BranchCode
    FROM #Out
    ORDER BY
        IsTotal ASC,
        SortG ASC,
        SortC ASC,
        SortS ASC,
        SortSS ASC,
        SortGL ASC,
        [Level] ASC;

    DROP TABLE #Out;
END;