CREATE OR ALTER PROCEDURE [dbo].[Rpt_proc_GeneralLedgerReport]
    @CompanyCode   NVARCHAR(50)  = NULL,
    @BranchCode    NVARCHAR(50)  = NULL,
    @AccountCodes  NVARCHAR(MAX) = NULL,
    @FromDate      DATE          = NULL,
    @ToDate        DATE          = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Normalize parameters & date defaults (last 3 months)
    DECLARE @Now DATE = CAST(GETDATE() AS DATE);
    IF @FromDate IS NULL OR YEAR(@FromDate) <= 1900 SET @FromDate = DATEADD(MONTH, -3, @Now);
    IF @ToDate   IS NULL OR YEAR(@ToDate)   <= 1900 SET @ToDate   = @Now;
    DECLARE @ToDateExclusive DATETIME = DATEADD(DAY, 1, CAST(@ToDate AS DATETIME));

    SET @CompanyCode  = NULLIF(LTRIM(RTRIM(@CompanyCode)), '');
    IF @CompanyCode IN ('0', 'All', 'ALL') SET @CompanyCode = NULL;
    DECLARE @CompTrim NVARCHAR(50) = CASE WHEN @CompanyCode IS NOT NULL THEN NULLIF(SUBSTRING(@CompanyCode, PATINDEX('%[^0]%', @CompanyCode + 'a'), LEN(@CompanyCode)), '') ELSE NULL END;

    SET @BranchCode = NULLIF(LTRIM(RTRIM(@BranchCode)), '');
    IF @BranchCode IN ('All', 'ALL') SET @BranchCode = NULL;
    DECLARE @BranchTrim NVARCHAR(50) = CASE WHEN @BranchCode IS NOT NULL THEN NULLIF(SUBSTRING(@BranchCode, PATINDEX('%[^0]%', @BranchCode + 'a'), LEN(@BranchCode)), '') ELSE NULL END;

    -- 2. Parse requested account codes (comma or semicolon separated)
    CREATE TABLE #ReqCodes (Code NVARCHAR(200) COLLATE DATABASE_DEFAULT PRIMARY KEY);

    IF NULLIF(LTRIM(RTRIM(@AccountCodes)), '') IS NOT NULL
    BEGIN
        INSERT INTO #ReqCodes (Code)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(REPLACE(@AccountCodes, ';', ','), ',')
        WHERE LTRIM(RTRIM(value)) <> ''
          AND UPPER(LTRIM(RTRIM(value))) <> 'ALL';
    END

    DECLARE @IsAllAccounts BIT = CASE WHEN NOT EXISTS (SELECT 1 FROM #ReqCodes) THEN 1 ELSE 0 END;

    -- 3. Entity name lookup (Customer -> Bank -> ExpenseHead -> Supplier)
    CREATE TABLE #EntityLookup (
        CodeKey   NVARCHAR(200) COLLATE DATABASE_DEFAULT NOT NULL,
        Priority  INT NOT NULL,
        DispName  NVARCHAR(500) COLLATE DATABASE_DEFAULT NOT NULL
    );

    INSERT INTO #EntityLookup (CodeKey, Priority, DispName)
    SELECT LTRIM(RTRIM(CustomerID)), 1,
           CASE WHEN NULLIF(LTRIM(RTRIM(CustomerName)), '') IS NOT NULL
                THEN LTRIM(RTRIM(CustomerName)) + ' (' + LTRIM(RTRIM(CustomerID)) + ')'
                ELSE LTRIM(RTRIM(CustomerID)) END
    FROM dbo.Sales_Customer WITH (NOLOCK)
    WHERE NULLIF(LTRIM(RTRIM(CustomerID)), '') IS NOT NULL;

    INSERT INTO #EntityLookup (CodeKey, Priority, DispName)
    SELECT LTRIM(RTRIM(AccountNO)), 2,
           CASE WHEN NULLIF(LTRIM(RTRIM(AccountName)), '') IS NOT NULL
                THEN LTRIM(RTRIM(AccountName)) + ' (' + LTRIM(RTRIM(AccountNO)) + ')'
                ELSE LTRIM(RTRIM(AccountNO)) END
    FROM dbo.Core_BankAccountInformation WITH (NOLOCK)
    WHERE NULLIF(LTRIM(RTRIM(AccountNO)), '') IS NOT NULL;

    INSERT INTO #EntityLookup (CodeKey, Priority, DispName)
    SELECT LTRIM(RTRIM(ExpenseHeadID)), 3,
           CASE WHEN NULLIF(LTRIM(RTRIM(ExpenseHead)), '') IS NOT NULL
                THEN LTRIM(RTRIM(ExpenseHead)) + ' (' + LTRIM(RTRIM(ExpenseHeadID)) + ')'
                ELSE LTRIM(RTRIM(ExpenseHeadID)) END
    FROM dbo.CF_Def_ExpenseHead WITH (NOLOCK)
    WHERE NULLIF(LTRIM(RTRIM(ExpenseHeadID)), '') IS NOT NULL;

    INSERT INTO #EntityLookup (CodeKey, Priority, DispName)
    SELECT LTRIM(RTRIM(SupplierId)), 4,
           CASE WHEN NULLIF(LTRIM(RTRIM(SupplierName)), '') IS NOT NULL
                THEN LTRIM(RTRIM(SupplierName)) + ' (' + LTRIM(RTRIM(SupplierId)) + ')'
                ELSE LTRIM(RTRIM(SupplierId)) END
    FROM dbo.RMG_Def_Supplier WITH (NOLOCK)
    WHERE NULLIF(LTRIM(RTRIM(SupplierId)), '') IS NOT NULL;

    CREATE TABLE #EntityBest (
        CodeKey  NVARCHAR(200) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        DispName NVARCHAR(500) COLLATE DATABASE_DEFAULT NOT NULL
    );

    INSERT INTO #EntityBest (CodeKey, DispName)
    SELECT CodeKey, DispName
    FROM (
        SELECT CodeKey, DispName, ROW_NUMBER() OVER (PARTITION BY CodeKey ORDER BY Priority) AS rn
        FROM #EntityLookup
    ) x
    WHERE rn = 1;

    -- 4. Resolve target GL accounts
    CREATE TABLE #TargetGL (
        GeneralLedgerCodeNo     NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL,
        GeneralLedgerName       NVARCHAR(500) COLLATE DATABASE_DEFAULT NULL,
        ResolvedName            NVARCHAR(500) COLLATE DATABASE_DEFAULT NULL,
        GroupLedgerCodeNo       NVARCHAR(100) COLLATE DATABASE_DEFAULT NULL,
        ControlLedgerCodeNo     NVARCHAR(100) COLLATE DATABASE_DEFAULT NULL,
        SubControlLedgerCodeNo  NVARCHAR(100) COLLATE DATABASE_DEFAULT NULL,
        SubsidiaryLedgerCodeNo  NVARCHAR(100) COLLATE DATABASE_DEFAULT NULL
    );

    INSERT INTO #TargetGL (
        GeneralLedgerCodeNo, GeneralLedgerName, ResolvedName,
        GroupLedgerCodeNo, ControlLedgerCodeNo, SubControlLedgerCodeNo, SubsidiaryLedgerCodeNo
    )
    SELECT
        g.GeneralLedgerCodeNo,
        g.GeneralLedgerName,
        COALESCE(
            ebExact.DispName,
            ebParen.DispName,
            LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))
        ),
        g.GroupLedgerCodeNo,
        g.ControlLedgerCodeNo,
        g.SubControlLedgerCodeNo,
        g.SubsidiaryLedgerCodeNo
    FROM dbo.Acc_GeneralLedger g WITH (NOLOCK)
    OUTER APPLY (
        SELECT
            LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, ''))) AS TrimmedName,
            CASE
                WHEN CHARINDEX('(', LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))) > 0
                 AND CHARINDEX(')', LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))) > 0
                 AND LEN(LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))) - CHARINDEX('(', REVERSE(LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, ''))))) + 1
                     < LEN(LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))) - CHARINDEX(')', REVERSE(LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, ''))))) + 1
                THEN LTRIM(RTRIM(SUBSTRING(
                    LTRIM(RTRIM(g.GeneralLedgerName)),
                    LEN(LTRIM(RTRIM(g.GeneralLedgerName))) - CHARINDEX('(', REVERSE(LTRIM(RTRIM(g.GeneralLedgerName)))) + 2,
                    (LEN(LTRIM(RTRIM(g.GeneralLedgerName))) - CHARINDEX(')', REVERSE(LTRIM(RTRIM(g.GeneralLedgerName)))) + 1)
                    - (LEN(LTRIM(RTRIM(g.GeneralLedgerName))) - CHARINDEX('(', REVERSE(LTRIM(RTRIM(g.GeneralLedgerName)))) + 2)
                )))
                ELSE NULL
            END AS InsideParen
    ) p
    LEFT JOIN #EntityBest ebExact ON ebExact.CodeKey = p.TrimmedName
    LEFT JOIN #EntityBest ebParen ON ebParen.CodeKey = p.InsideParen
    WHERE (
        @IsAllAccounts = 1 AND (g.IsActive IS NULL OR g.IsActive IN ('1', 'Y'))
    ) OR (
        @IsAllAccounts = 0 AND (
            EXISTS (SELECT 1 FROM #ReqCodes r WHERE r.Code = g.GeneralLedgerCodeNo)
            OR (NULLIF(LTRIM(RTRIM(g.GeneralLedgerName)), '') IS NOT NULL
                AND EXISTS (SELECT 1 FROM #ReqCodes r WHERE r.Code = g.GeneralLedgerName))
        )
    );

    -- Fallback to first GL account if none matched
    IF NOT EXISTS (SELECT 1 FROM #TargetGL)
    BEGIN
        INSERT INTO #TargetGL (
            GeneralLedgerCodeNo, GeneralLedgerName, ResolvedName,
            GroupLedgerCodeNo, ControlLedgerCodeNo, SubControlLedgerCodeNo, SubsidiaryLedgerCodeNo
        )
        SELECT TOP 1
            g.GeneralLedgerCodeNo,
            g.GeneralLedgerName,
            COALESCE(ebExact.DispName, LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))),
            g.GroupLedgerCodeNo,
            g.ControlLedgerCodeNo,
            g.SubControlLedgerCodeNo,
            g.SubsidiaryLedgerCodeNo
        FROM dbo.Acc_GeneralLedger g WITH (NOLOCK)
        LEFT JOIN #EntityBest ebExact ON ebExact.CodeKey = LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))
        ORDER BY g.GeneralLedgerCodeNo;
    END

    DECLARE @TargetCount INT = (SELECT COUNT(1) FROM #TargetGL);

    -- Build search codes table (codes + raw names)
    CREATE TABLE #SearchCodes (Code NVARCHAR(500) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @IsAllAccounts = 0
    BEGIN
        INSERT INTO #SearchCodes (Code)
        SELECT DISTINCT LTRIM(RTRIM(GeneralLedgerCodeNo)) FROM #TargetGL WHERE NULLIF(LTRIM(RTRIM(GeneralLedgerCodeNo)), '') IS NOT NULL
        UNION
        SELECT DISTINCT LTRIM(RTRIM(GeneralLedgerName)) FROM #TargetGL WHERE NULLIF(LTRIM(RTRIM(GeneralLedgerName)), '') IS NOT NULL;
    END

    -- 5. Build Header Metadata (Company, Branch, Account, Hierarchy)
    DECLARE @CompanyName NVARCHAR(300);
    IF @CompanyCode IS NOT NULL
        SELECT TOP 1 @CompanyName = CompanyName FROM dbo.Core_Company WITH (NOLOCK) WHERE CompanyCode = @CompanyCode;
    ELSE
        SELECT TOP 1 @CompanyName = CompanyName FROM dbo.Core_Company WITH (NOLOCK);
    SET @CompanyName = ISNULL(NULLIF(@CompanyName, ''), CASE WHEN @CompanyCode IS NOT NULL THEN 'All Companies' ELSE 'Swift Logistic Services Ltd' END);

    DECLARE @BranchName NVARCHAR(300) = 'All Branches';
    IF @BranchCode IS NOT NULL
    BEGIN
        SELECT TOP 1 @BranchName = BranchName FROM dbo.Core_Branch WITH (NOLOCK) WHERE BranchCode = @BranchCode;
        SET @BranchName = ISNULL(NULLIF(@BranchName, ''), @BranchCode);
    END

    DECLARE @AccountCode   NVARCHAR(MAX) = '';
    DECLARE @AccountName   NVARCHAR(500) = '';
    DECLARE @HierarchyPath NVARCHAR(MAX) = '';

    IF @IsAllAccounts = 1
    BEGIN
        SET @AccountCode   = 'ALL';
        SET @AccountName   = 'All Account Heads';
        SET @HierarchyPath = 'All Accounts';
    END
    ELSE IF @TargetCount = 1
    BEGIN
        DECLARE @GrpCode NVARCHAR(100), @CtlCode NVARCHAR(100), @SclCode NVARCHAR(100), @SubCode NVARCHAR(100);
        SELECT TOP 1
            @AccountCode = GeneralLedgerCodeNo,
            @AccountName = ResolvedName,
            @GrpCode     = GroupLedgerCodeNo,
            @CtlCode     = ControlLedgerCodeNo,
            @SclCode     = SubControlLedgerCodeNo,
            @SubCode     = SubsidiaryLedgerCodeNo
        FROM #TargetGL;

        DECLARE @P1 NVARCHAR(300) = NULL, @P2 NVARCHAR(300) = NULL, @P3 NVARCHAR(300) = NULL, @P4 NVARCHAR(300) = NULL;
        IF NULLIF(@GrpCode, '') IS NOT NULL SELECT TOP 1 @P1 = GroupLedgerCodeNo + '-' + GroupLedgerName FROM dbo.Acc_GroupLedger WITH (NOLOCK) WHERE GroupLedgerCodeNo = @GrpCode;
        IF NULLIF(@CtlCode, '') IS NOT NULL SELECT TOP 1 @P2 = ControlLedgerCodeNo + '-' + ControlLedgerName FROM dbo.Acc_ControlLedger WITH (NOLOCK) WHERE ControlLedgerCodeNo = @CtlCode;
        IF NULLIF(@SclCode, '') IS NOT NULL SELECT TOP 1 @P3 = SubControlLedgerCodeNo + '-' + SubControlLedgerName FROM dbo.Acc_SubControlLedger WITH (NOLOCK) WHERE SubControlLedgerCodeNo = @SclCode;
        IF NULLIF(@SubCode, '') IS NOT NULL SELECT TOP 1 @P4 = SubsidiaryLedgerCodeNo + '-' + SubsidiaryLedgerName FROM dbo.Acc_SubsidiaryLedger WITH (NOLOCK) WHERE SubsidiaryLedgerCodeNo = @SubCode;

        SET @HierarchyPath = CONCAT_WS(N' › ', @P1, @P2, @P3, @P4);
    END
    ELSE IF @TargetCount > 1
    BEGIN
        SELECT @AccountCode = STRING_AGG(CAST(GeneralLedgerCodeNo AS NVARCHAR(MAX)), ', ')
        FROM (SELECT DISTINCT GeneralLedgerCodeNo FROM #TargetGL WHERE NULLIF(GeneralLedgerCodeNo, '') IS NOT NULL) x;
        SET @AccountName = CAST(@TargetCount AS NVARCHAR(20)) + ' Accounts Selected';
        SELECT @HierarchyPath = STRING_AGG(CAST(GeneralLedgerCodeNo + N' – ' + ISNULL(ResolvedName, '') AS NVARCHAR(MAX)), '; ')
        FROM #TargetGL;
    END

    -- 6. Initial Opening Balance from Acc_Company_Opening_Balance
    CREATE TABLE #InitOp (
        AccCode NVARCHAR(200) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        InitAmt DECIMAL(18, 2) NOT NULL
    );

    INSERT INTO #InitOp (AccCode, InitAmt)
    SELECT
        AccKey,
        SUM(
            ISNULL(OpeningBalance, 0) *
            CASE WHEN LOWER(LTRIM(RTRIM(ISNULL(TrType, '')))) IN ('credit', 'cr', 'c') THEN -1 ELSE 1 END
        )
    FROM (
        SELECT
            LTRIM(RTRIM(COALESCE(NULLIF(LTRIM(RTRIM(GeneralLedgerCodeNo)), ''), SubSusidiaryLedgerCodeNo))) AS AccKey,
            OpeningBalance,
            TrType
        FROM dbo.Acc_Company_Opening_Balance WITH (NOLOCK)
        WHERE DeletedAt IS NULL
          AND (@IsAllAccounts = 1 OR EXISTS (
                SELECT 1 FROM #SearchCodes sc
                WHERE sc.Code = GeneralLedgerCodeNo OR sc.Code = SubSusidiaryLedgerCodeNo
          ))
          AND (@CompanyCode IS NULL OR Main_CompanyCode IN (@CompanyCode, @CompTrim) OR CompanyCode IN (@CompanyCode, @CompTrim))
          AND (@BranchCode IS NULL OR BranchCode IN (@BranchCode, @BranchTrim))
    ) ob
    WHERE NULLIF(AccKey, '') IS NOT NULL
    GROUP BY AccKey;

    -- 7. Pre-period Voucher Summary (VoucherDate < @FromDate)
    CREATE TABLE #PreByAcc (
        AccCode NVARCHAR(200) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        Debit   DECIMAL(18, 2) NOT NULL,
        Credit  DECIMAL(18, 2) NOT NULL
    );

    INSERT INTO #PreByAcc (AccCode, Debit, Credit)
    SELECT
        LTRIM(RTRIM(d.AccCode)),
        SUM(ISNULL(d.DebitAmount, 0)),
        SUM(ISNULL(d.CreditAmount, 0))
    FROM dbo.Acc_VoucherEntryDetails d WITH (NOLOCK)
    INNER JOIN dbo.Acc_VoucherEntry v WITH (NOLOCK) ON d.VoucherEntryCodeNo = v.VoucherEntryCodeNo
    WHERE v.VoucherDate < @FromDate
      AND (v.IsActive IS NULL OR v.IsActive IN ('1', 'Y'))
      AND v.IsApproved IN ('1', 'Y', 'Approved')
      AND NULLIF(LTRIM(RTRIM(d.AccCode)), '') IS NOT NULL
      AND (@IsAllAccounts = 1 OR EXISTS (SELECT 1 FROM #SearchCodes sc WHERE sc.Code = d.AccCode))
      AND (@CompanyCode IS NULL OR v.Main_CompanyCode IN (@CompanyCode, @CompTrim) OR v.CompanyCode IN (@CompanyCode, @CompTrim))
      AND (@BranchCode IS NULL OR v.BranchCode IN (@BranchCode, @BranchTrim))
    GROUP BY LTRIM(RTRIM(d.AccCode));

    DECLARE @OpeningBalance DECIMAL(18, 2) = 0;

    IF @IsAllAccounts = 0 AND @TargetCount <= 1
    BEGIN
        DECLARE @SingleInit DECIMAL(18, 2) = ISNULL((SELECT SUM(InitAmt) FROM #InitOp), 0);
        DECLARE @SinglePre  DECIMAL(18, 2) = ISNULL((SELECT SUM(Debit - Credit) FROM #PreByAcc), 0);
        SET @OpeningBalance = @SingleInit + @SinglePre;
    END
    ELSE
    BEGIN
        DECLARE @TotalOpDr DECIMAL(18, 2) = 0, @TotalOpCr DECIMAL(18, 2) = 0;
        ;WITH AllOpAcc AS (
            SELECT AccCode FROM #InitOp
            UNION
            SELECT AccCode FROM #PreByAcc
        ),
        NetOp AS (
            SELECT
                a.AccCode,
                ISNULL(i.InitAmt, 0) + ISNULL(p.Debit - p.Credit, 0) AS NetAmt
            FROM AllOpAcc a
            LEFT JOIN #InitOp i ON i.AccCode = a.AccCode
            LEFT JOIN #PreByAcc p ON p.AccCode = a.AccCode
        )
        SELECT
            @TotalOpDr = ISNULL(SUM(CASE WHEN NetAmt > 0 THEN NetAmt ELSE 0 END), 0),
            @TotalOpCr = ISNULL(SUM(CASE WHEN NetAmt < 0 THEN -NetAmt ELSE 0 END), 0)
        FROM NetOp;

        SET @OpeningBalance = CASE WHEN @TotalOpDr >= @TotalOpCr THEN @TotalOpDr ELSE @TotalOpCr END;
    END

    -- 8. Period Transactions (@FromDate <= VoucherDate < @ToDateExclusive)
    CREATE TABLE #PeriodTx (
        RowSeq             INT IDENTITY(1,1) PRIMARY KEY,
        VoucherEntryCodeNo NVARCHAR(100) COLLATE DATABASE_DEFAULT,
        [Date]             DATETIME,
        VoucherNo          NVARCHAR(100) COLLATE DATABASE_DEFAULT,
        VoucherType        NVARCHAR(50)  COLLATE DATABASE_DEFAULT,
        InvoiceNo          NVARCHAR(200) COLLATE DATABASE_DEFAULT,
        AccCode            NVARCHAR(200) COLLATE DATABASE_DEFAULT,
        TrType             NVARCHAR(20)  COLLATE DATABASE_DEFAULT,
        Narration          NVARCHAR(MAX) COLLATE DATABASE_DEFAULT,
        Debit              DECIMAL(18, 2) NOT NULL,
        Credit             DECIMAL(18, 2) NOT NULL
    );

    INSERT INTO #PeriodTx (
        VoucherEntryCodeNo, [Date], VoucherNo, VoucherType, InvoiceNo, AccCode, TrType, Narration, Debit, Credit
    )
    SELECT
        v.VoucherEntryCodeNo,
        v.VoucherDate,
        v.VoucherNo,
        v.VoucherType_Code,
        v.InvoiceNo,
        LTRIM(RTRIM(d.AccCode)),
        UPPER(LTRIM(RTRIM(ISNULL(d.TrType, '')))),
        CASE WHEN NULLIF(LTRIM(RTRIM(v.Narration)), '') IS NOT NULL THEN v.Narration ELSE d.[Description] END,
        ISNULL(d.DebitAmount, 0),
        ISNULL(d.CreditAmount, 0)
    FROM dbo.Acc_VoucherEntryDetails d WITH (NOLOCK)
    INNER JOIN dbo.Acc_VoucherEntry v WITH (NOLOCK) ON d.VoucherEntryCodeNo = v.VoucherEntryCodeNo
    WHERE v.VoucherDate >= @FromDate
      AND v.VoucherDate < @ToDateExclusive
      AND (v.IsActive IS NULL OR v.IsActive IN ('1', 'Y'))
      AND v.IsApproved IN ('1', 'Y', 'Approved')
      AND (@IsAllAccounts = 1 OR EXISTS (SELECT 1 FROM #SearchCodes sc WHERE sc.Code = d.AccCode))
      AND (@CompanyCode IS NULL OR v.Main_CompanyCode IN (@CompanyCode, @CompTrim) OR v.CompanyCode IN (@CompanyCode, @CompTrim))
      AND (@BranchCode IS NULL OR v.BranchCode IN (@BranchCode, @BranchTrim))
    ORDER BY v.VoucherDate, v.VoucherNo, d.autoId;

    -- 9. Build opposing line lookup for CounterHead
    CREATE TABLE #VoucherCodes (VoucherEntryCodeNo NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    INSERT INTO #VoucherCodes (VoucherEntryCodeNo)
    SELECT DISTINCT VoucherEntryCodeNo FROM #PeriodTx WHERE VoucherEntryCodeNo IS NOT NULL;

    CREATE TABLE #OppLookup (
        VoucherEntryCodeNo NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL,
        TrType             NVARCHAR(20)  COLLATE DATABASE_DEFAULT NOT NULL,
        AccCode            NVARCHAR(200) COLLATE DATABASE_DEFAULT NULL,
        [Description]      NVARCHAR(MAX) COLLATE DATABASE_DEFAULT NULL,
        PRIMARY KEY (VoucherEntryCodeNo, TrType)
    );

    INSERT INTO #OppLookup (VoucherEntryCodeNo, TrType, AccCode, [Description])
    SELECT VoucherEntryCodeNo, TrType, AccCode, [Description]
    FROM (
        SELECT
            d.VoucherEntryCodeNo,
            UPPER(LTRIM(RTRIM(ISNULL(d.TrType, '')))) AS TrType,
            LTRIM(RTRIM(d.AccCode)) AS AccCode,
            d.[Description],
            ROW_NUMBER() OVER (PARTITION BY d.VoucherEntryCodeNo, UPPER(LTRIM(RTRIM(ISNULL(d.TrType, '')))) ORDER BY d.autoId) AS rn
        FROM dbo.Acc_VoucherEntryDetails d WITH (NOLOCK)
        INNER JOIN #VoucherCodes vc ON vc.VoucherEntryCodeNo = d.VoucherEntryCodeNo
    ) x
    WHERE rn = 1;

    -- Pre-resolve account labels & counter-head labels
    CREATE TABLE #AccLabel (
        CodeKey      NVARCHAR(500) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        ResolvedName NVARCHAR(500) COLLATE DATABASE_DEFAULT
    );

    INSERT INTO #AccLabel (CodeKey, ResolvedName)
    SELECT CodeKey, MAX(ResolvedName)
    FROM (
        SELECT LTRIM(RTRIM(GeneralLedgerCodeNo)) AS CodeKey, ResolvedName FROM #TargetGL WHERE NULLIF(LTRIM(RTRIM(GeneralLedgerCodeNo)), '') IS NOT NULL
        UNION ALL
        SELECT LTRIM(RTRIM(GeneralLedgerName)) AS CodeKey, ResolvedName FROM #TargetGL WHERE NULLIF(LTRIM(RTRIM(GeneralLedgerName)), '') IS NOT NULL
    ) t
    GROUP BY CodeKey;

    -- Pre-resolve GL & SubSubsidiary counter head display names
    CREATE TABLE #CounterHeadMap (
        CodeKey   NVARCHAR(200) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        HeadLabel NVARCHAR(600) COLLATE DATABASE_DEFAULT
    );

    -- SubSubsidiary first (highest priority, matching ResolveCounterHead)
    INSERT INTO #CounterHeadMap (CodeKey, HeadLabel)
    SELECT CodeKey, HeadLabel
    FROM (
        SELECT
            LTRIM(RTRIM(ss.SubSusidiaryLedgerCodeNo)) AS CodeKey,
            CASE
                WHEN NULLIF(LTRIM(RTRIM(sub.SubsidiaryLedgerName)), '') IS NOT NULL
                 AND LTRIM(RTRIM(sub.SubsidiaryLedgerName)) <> COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(ss.SubSubsidiaryLedgerName, ''))))
                THEN COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(ss.SubSubsidiaryLedgerName, '')))) + '(' + LTRIM(RTRIM(sub.SubsidiaryLedgerName)) + ')'
                WHEN NULLIF(LTRIM(RTRIM(pgl.GeneralLedgerName)), '') IS NOT NULL
                 AND LTRIM(RTRIM(pgl.GeneralLedgerName)) <> COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(ss.SubSubsidiaryLedgerName, ''))))
                THEN COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(ss.SubSubsidiaryLedgerName, '')))) + '(' + LTRIM(RTRIM(pgl.GeneralLedgerName)) + ')'
                ELSE COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(ss.SubSubsidiaryLedgerName, ''))))
            END AS HeadLabel,
            ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(ss.SubSusidiaryLedgerCodeNo)) ORDER BY ss.autoId) AS rn
        FROM dbo.Acc_SubSubsidiaryLedger ss WITH (NOLOCK)
        LEFT JOIN #EntityBest eb ON eb.CodeKey = LTRIM(RTRIM(ISNULL(ss.SubSubsidiaryLedgerName, '')))
        LEFT JOIN dbo.Acc_SubsidiaryLedger sub WITH (NOLOCK) ON sub.SubsidiaryLedgerCodeNo = ss.SubsidiaryLedgerCodeNo
        LEFT JOIN dbo.Acc_GeneralLedger pgl WITH (NOLOCK) ON pgl.GeneralLedgerCodeNo = ss.SubsidiaryLedgerCodeNo
        WHERE NULLIF(LTRIM(RTRIM(ss.SubSusidiaryLedgerCodeNo)), '') IS NOT NULL
    ) x
    WHERE rn = 1;

    -- GL accounts (only those not already in #CounterHeadMap)
    INSERT INTO #CounterHeadMap (CodeKey, HeadLabel)
    SELECT CodeKey, HeadLabel
    FROM (
        SELECT
            LTRIM(RTRIM(g.GeneralLedgerCodeNo)) AS CodeKey,
            CASE
                WHEN NULLIF(LTRIM(RTRIM(scl.SubControlLedgerName)), '') IS NOT NULL
                 AND LTRIM(RTRIM(scl.SubControlLedgerName)) <> COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, ''))))
                THEN COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))) + '(' + LTRIM(RTRIM(scl.SubControlLedgerName)) + ')'
                WHEN NULLIF(LTRIM(RTRIM(sub.SubsidiaryLedgerName)), '') IS NOT NULL
                 AND LTRIM(RTRIM(sub.SubsidiaryLedgerName)) <> COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, ''))))
                THEN COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))) + '(' + LTRIM(RTRIM(sub.SubsidiaryLedgerName)) + ')'
                ELSE COALESCE(eb.DispName, LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, ''))))
            END AS HeadLabel,
            ROW_NUMBER() OVER (PARTITION BY LTRIM(RTRIM(g.GeneralLedgerCodeNo)) ORDER BY g.autoId) AS rn
        FROM dbo.Acc_GeneralLedger g WITH (NOLOCK)
        LEFT JOIN #EntityBest eb ON eb.CodeKey = LTRIM(RTRIM(ISNULL(g.GeneralLedgerName, '')))
        LEFT JOIN dbo.Acc_SubControlLedger scl WITH (NOLOCK) ON scl.SubControlLedgerCodeNo = g.SubControlLedgerCodeNo
        LEFT JOIN dbo.Acc_SubsidiaryLedger sub WITH (NOLOCK) ON sub.SubsidiaryLedgerCodeNo = g.SubsidiaryLedgerCodeNo
        WHERE NULLIF(LTRIM(RTRIM(g.GeneralLedgerCodeNo)), '') IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM #CounterHeadMap ch WHERE ch.CodeKey = LTRIM(RTRIM(g.GeneralLedgerCodeNo)))
    ) x
    WHERE rn = 1;

    -- 10. Compute totals & closing balance
    DECLARE @TotalDebit  DECIMAL(18, 2) = ISNULL((SELECT SUM(Debit)  FROM #PeriodTx), 0);
    DECLARE @TotalCredit DECIMAL(18, 2) = ISNULL((SELECT SUM(Credit) FROM #PeriodTx), 0);
    DECLARE @ClosingBalance DECIMAL(18, 2) = 0;

    IF @IsAllAccounts = 0 AND @TargetCount <= 1
    BEGIN
        SET @ClosingBalance = @OpeningBalance + (@TotalDebit - @TotalCredit);
    END
    ELSE
    BEGIN
        DECLARE @TotalClDr DECIMAL(18, 2) = 0, @TotalClCr DECIMAL(18, 2) = 0;
        ;WITH PeriodByAcc AS (
            SELECT AccCode, SUM(Debit) AS Debit, SUM(Credit) AS Credit
            FROM #PeriodTx
            WHERE NULLIF(AccCode, '') IS NOT NULL
            GROUP BY AccCode
        ),
        AllClAcc AS (
            SELECT AccCode FROM #InitOp
            UNION
            SELECT AccCode FROM #PreByAcc
            UNION
            SELECT AccCode FROM PeriodByAcc
        ),
        NetCl AS (
            SELECT
                a.AccCode,
                ISNULL(i.InitAmt, 0) + ISNULL(p.Debit - p.Credit, 0) + ISNULL(per.Debit - per.Credit, 0) AS NetAmt
            FROM AllClAcc a
            LEFT JOIN #InitOp i ON i.AccCode = a.AccCode
            LEFT JOIN #PreByAcc p ON p.AccCode = a.AccCode
            LEFT JOIN PeriodByAcc per ON per.AccCode = a.AccCode
        )
        SELECT
            @TotalClDr = ISNULL(SUM(CASE WHEN NetAmt > 0 THEN NetAmt ELSE 0 END), 0),
            @TotalClCr = ISNULL(SUM(CASE WHEN NetAmt < 0 THEN -NetAmt ELSE 0 END), 0)
        FROM NetCl;

        SET @ClosingBalance = CASE WHEN @TotalClDr >= @TotalClCr THEN @TotalClDr ELSE @TotalClCr END;
    END

    -- Result Set 1: Header & Summary
    SELECT
        @CompanyName    AS CompanyName,
        @BranchName     AS BranchName,
        @AccountCode    AS AccountCode,
        @AccountName    AS AccountName,
        @HierarchyPath  AS HierarchyPath,
        @FromDate       AS FromDate,
        @ToDate         AS ToDate,
        @OpeningBalance AS OpeningBalance,
        @TotalDebit     AS TotalDebit,
        @TotalCredit    AS TotalCredit,
        @ClosingBalance AS ClosingBalance;

    -- Result Set 2: Transaction Detail Rows with Running Balance & CounterHead
    DECLARE @ShowAccPrefix BIT = CASE WHEN @IsAllAccounts = 1 OR @TargetCount > 1 THEN 1 ELSE 0 END;

    SELECT
        tx.[Date],
        tx.VoucherNo,
        tx.VoucherType,
        tx.InvoiceNo,
        CASE
            WHEN @ShowAccPrefix = 1 AND NULLIF(tx.AccCode, '') IS NOT NULL
            THEN CASE
                    WHEN NULLIF(LTRIM(RTRIM(tx.Narration)), '') IS NULL
                    THEN '[' + COALESCE(al.ResolvedName, ebAcc.DispName, tx.AccCode) + ']'
                    ELSE '[' + COALESCE(al.ResolvedName, ebAcc.DispName, tx.AccCode) + '] ' + tx.Narration
                 END
            ELSE tx.Narration
        END AS Narration,
        CASE
            WHEN opp.VoucherEntryCodeNo IS NOT NULL
            THEN COALESCE(
                    ch.HeadLabel,
                    ebOppDesc.DispName,
                    NULLIF(LTRIM(RTRIM(opp.[Description])), ''),
                    opp.AccCode,
                    ''
                 )
            ELSE ''
        END AS CounterHead,
        tx.Debit,
        tx.Credit,
        @OpeningBalance + SUM(tx.Debit - tx.Credit) OVER (ORDER BY tx.RowSeq ROWS UNBOUNDED PRECEDING) AS RunningBalance
    FROM #PeriodTx tx
    LEFT JOIN #AccLabel al ON al.CodeKey = tx.AccCode
    LEFT JOIN #EntityBest ebAcc ON ebAcc.CodeKey = tx.AccCode
    LEFT JOIN #OppLookup opp
           ON opp.VoucherEntryCodeNo = tx.VoucherEntryCodeNo
          AND opp.TrType = CASE WHEN tx.TrType = 'DR' THEN 'CR' ELSE 'DR' END
    LEFT JOIN #CounterHeadMap ch ON ch.CodeKey = opp.AccCode
    LEFT JOIN #EntityBest ebOppDesc ON ebOppDesc.CodeKey = LTRIM(RTRIM(ISNULL(opp.[Description], '')))
    ORDER BY tx.RowSeq;
END
GO
