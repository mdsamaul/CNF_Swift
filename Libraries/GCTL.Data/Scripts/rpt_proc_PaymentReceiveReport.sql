-- =============================================
-- Author:      GCTL Framework Team
-- Create date: 2026-11-10
-- Updated date: 2026-11-15
-- Description: Payment Receive Report Stored Procedure (High-Performance & Dashboard-Aligned)
-- =============================================
CREATE OR ALTER PROCEDURE [dbo].[rpt_proc_PaymentReceiveReport]
    @FromDate           VARCHAR(20) = NULL,
    @ToDate             VARCHAR(20) = NULL,
    @CustomerTypeId     VARCHAR(100) = NULL,
    @District           VARCHAR(100) = NULL,
    @Thana              VARCHAR(100) = NULL,
    @EmployeeId         VARCHAR(100) = NULL,
    @PaymentTypeId      VARCHAR(100) = NULL,
    @PaymentModeId      VARCHAR(100) = NULL,
    @PaymentStatus      VARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Clean placeholder values safely (only empty, '--...', 'All', or 'All ...' / 'Select ...')
    SET @CustomerTypeId = NULLIF(LTRIM(RTRIM(ISNULL(@CustomerTypeId, ''))), '');
    SET @District       = NULLIF(LTRIM(RTRIM(ISNULL(@District, ''))), '');
    SET @Thana          = NULLIF(LTRIM(RTRIM(ISNULL(@Thana, ''))), '');
    SET @EmployeeId     = NULLIF(LTRIM(RTRIM(ISNULL(@EmployeeId, ''))), '');
    SET @PaymentTypeId  = NULLIF(LTRIM(RTRIM(ISNULL(@PaymentTypeId, ''))), '');
    SET @PaymentModeId  = NULLIF(LTRIM(RTRIM(ISNULL(@PaymentModeId, ''))), '');
    SET @PaymentStatus  = NULLIF(LTRIM(RTRIM(ISNULL(@PaymentStatus, ''))), '');

    IF (@CustomerTypeId LIKE '--%' OR @CustomerTypeId = 'All' OR @CustomerTypeId LIKE 'All %' OR @CustomerTypeId LIKE 'Select %') SET @CustomerTypeId = NULL;
    IF (@District       LIKE '--%' OR @District       = 'All' OR @District       LIKE 'All %' OR @District       LIKE 'Select %') SET @District       = NULL;
    IF (@Thana          LIKE '--%' OR @Thana          = 'All' OR @Thana          LIKE 'All %' OR @Thana          LIKE 'Select %') SET @Thana          = NULL;
    IF (@EmployeeId     LIKE '--%' OR @EmployeeId     = 'All' OR @EmployeeId     LIKE 'All %' OR @EmployeeId     LIKE 'Select %') SET @EmployeeId     = NULL;
    IF (@PaymentTypeId  LIKE '--%' OR @PaymentTypeId  = 'All' OR @PaymentTypeId  LIKE 'All %' OR @PaymentTypeId  LIKE 'Select %') SET @PaymentTypeId  = NULL;
    IF (@PaymentModeId  LIKE '--%' OR @PaymentModeId  = 'All' OR @PaymentModeId  LIKE 'All %' OR @PaymentModeId  LIKE 'Select %') SET @PaymentModeId  = NULL;
    IF (@PaymentStatus  LIKE '--%' OR @PaymentStatus  = 'All' OR @PaymentStatus  LIKE 'All %' OR @PaymentStatus  LIKE 'Select %') SET @PaymentStatus  = NULL;

    DECLARE @DtFrom DATETIME = NULL,
            @DtTo   DATETIME = NULL;

    IF (@FromDate IS NOT NULL AND @FromDate <> '')
    BEGIN
        SET @DtFrom = TRY_CONVERT(DATETIME, @FromDate, 103);
        IF @DtFrom IS NULL SET @DtFrom = TRY_CONVERT(DATETIME, @FromDate, 120);
        IF @DtFrom IS NULL SET @DtFrom = TRY_CONVERT(DATETIME, @FromDate);
    END

    IF (@ToDate IS NOT NULL AND @ToDate <> '')
    BEGIN
        SET @DtTo = TRY_CONVERT(DATETIME, @ToDate, 103);
        IF @DtTo IS NULL SET @DtTo = TRY_CONVERT(DATETIME, @ToDate, 120);
        IF @DtTo IS NULL SET @DtTo = TRY_CONVERT(DATETIME, @ToDate);
    END

    -- If @DtTo is provided, set to 23:59:59.997
    IF @DtTo IS NOT NULL
        SET @DtTo = DATEADD(MILLISECOND, -3, DATEADD(DAY, 1, CAST(CAST(@DtTo AS DATE) AS DATETIME)));

    -- Pre-filter base PaymentReceive records
    SELECT 
        pr.AutoID,
        pr.PaymentReceiveID,
        pr.PaymentReceiveDate,
        pr.CustomerID,
        pr.Receivedby,
        pr.EmployeeID,
        pr.AgainstBillList,
        pr.PaymentTypeID,
        pr.PaymentModeCode,
        pr.Amount,
        pr.BankFeeOnlineCharge,
        pr.ChequeNo,
        pr.ChequeDate,
        pr.ChequeBank,
        pr.DepositedACNo,
        pr.IsChequeVerified
    INTO #FilteredPR
    FROM dbo.PaymentReceive pr WITH (NOLOCK)
    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON pr.CustomerID = c.CustomerID
    LEFT JOIN dbo.Sales_Def_CustomerType ct WITH (NOLOCK) ON c.CustomerType = ct.CustomerTypeID
    LEFT JOIN dbo.HRM_Employee e WITH (NOLOCK) ON COALESCE(NULLIF(LTRIM(RTRIM(pr.Receivedby)), ''), pr.EmployeeID) = e.EmployeeID
    LEFT JOIN dbo.Sales_Def_PaymentType pt WITH (NOLOCK) ON pr.PaymentTypeID = pt.PaymentTypeID
    LEFT JOIN dbo.Sales_Def_PaymentMode pm WITH (NOLOCK) ON pr.PaymentModeCode = pm.PaymentModeID
    WHERE 
        (@DtFrom IS NULL OR pr.PaymentReceiveDate >= @DtFrom)
        AND (@DtTo IS NULL OR pr.PaymentReceiveDate <= @DtTo)
        AND (@CustomerTypeId IS NULL
             OR LTRIM(RTRIM(ISNULL(c.CustomerType, ''))) = @CustomerTypeId
             OR ct.CustomerTypeID = @CustomerTypeId
             OR ct.CustomerType = @CustomerTypeId)
        AND (@District IS NULL OR c.CustomerAddress LIKE '%' + @District + '%')
        AND (@Thana IS NULL OR c.CustomerAddress LIKE '%' + @Thana + '%')
        AND (@EmployeeId IS NULL
             OR pr.Receivedby = @EmployeeId
             OR pr.EmployeeID = @EmployeeId
             OR LTRIM(RTRIM(CONCAT(e.FirstName, ' ', ISNULL(e.LastName, '')))) LIKE '%' + @EmployeeId + '%')
        AND (@PaymentTypeId IS NULL OR pr.PaymentTypeID = @PaymentTypeId OR pt.PaymentType = @PaymentTypeId)
        AND (@PaymentModeId IS NULL OR pr.PaymentModeCode = @PaymentModeId OR pm.PaymentModeName = @PaymentModeId);

    CREATE CLUSTERED INDEX IX_FPR_ID ON #FilteredPR(PaymentReceiveID);

    -- Aggregate invoices only for filtered Payment Receives
    SELECT 
        d.PaymentReceiveID,
        STRING_AGG(CAST(RTRIM(LTRIM(d.InvoiceNo)) AS NVARCHAR(MAX)), ', ') WITHIN GROUP (ORDER BY d.InvoiceNo) AS InvoiceNos
    INTO #InvoicesAgg
    FROM (
        SELECT DISTINCT prd.PaymentReceiveID, prd.InvoiceNo
        FROM dbo.PaymentReceiveDetails prd WITH (NOLOCK)
        JOIN #FilteredPR fpr ON prd.PaymentReceiveID = fpr.PaymentReceiveID
        WHERE prd.InvoiceNo IS NOT NULL AND prd.InvoiceNo <> ''
    ) d
    GROUP BY d.PaymentReceiveID;

    CREATE CLUSTERED INDEX IX_IA_ID ON #InvoicesAgg(PaymentReceiveID);

    DECLARE @MinPRDate DATETIME, @MaxPRDate DATETIME;
    SELECT @MinPRDate = MIN(PaymentReceiveDate), @MaxPRDate = MAX(PaymentReceiveDate) FROM #FilteredPR;

    SELECT DISTINCT CAST(v.Reference AS NVARCHAR(50)) AS RefId
    INTO #ApprovedVouchers
    FROM dbo.Acc_VoucherEntry v WITH (NOLOCK)
    WHERE @MinPRDate IS NOT NULL
      AND v.VoucherDate >= DATEADD(DAY, -7, CAST(@MinPRDate AS DATE))
      AND v.VoucherDate < DATEADD(DAY, 8, CAST(@MaxPRDate AS DATE))
      AND ISNULL(v.IsActive, '1') <> '0'
      AND v.IsApproved IN ('Y', '1', 'True', 'Approved')
      AND v.Reference IS NOT NULL
      AND v.Reference <> '';

    CREATE CLUSTERED INDEX IX_AV_Ref ON #ApprovedVouchers(RefId);

    SELECT 
        ROW_NUMBER() OVER(ORDER BY pr.PaymentReceiveDate DESC, pr.AutoID DESC) AS SLNo,
        ISNULL(pr.PaymentReceiveID, '') AS PaymentReceiveNo,
        CONVERT(VARCHAR(10), pr.PaymentReceiveDate, 103) AS PaymentReceiveDate,
        ISNULL(c.CustomerID, '') AS CustomerID,
        ISNULL(c.CustomerName, '') AS Customer,
        CASE 
            WHEN ct.CustomerType IS NOT NULL AND ct.CustomerType <> '' THEN ct.CustomerType
            WHEN LTRIM(RTRIM(c.CustomerType)) = '1' THEN 'In House'
            WHEN LTRIM(RTRIM(c.CustomerType)) = '0' THEN 'General'
            ELSE ISNULL(c.CustomerType, '')
        END AS CustomerType,
        ISNULL(c.CustomerAddress, '') AS BillingAddress,
        ISNULL(
            NULLIF(LTRIM(RTRIM(CONCAT(e.FirstName, ' ', ISNULL(e.LastName, '')))), ''),
            COALESCE(NULLIF(LTRIM(RTRIM(pr.Receivedby)), ''), NULLIF(LTRIM(RTRIM(pr.EmployeeID)), ''), '')
        ) AS Employee,
        COALESCE(NULLIF(pr.AgainstBillList, ''), inv.InvoiceNos, '') AS InvoiceNoList,
        ISNULL(pt.PaymentType, '') AS PaymentType,
        ISNULL(pm.PaymentModeName, '') AS PaymentMode,
        ISNULL(pr.Amount, 0.00) AS PaymentAmount,
        ISNULL(pr.BankFeeOnlineCharge, 0.00) AS BankFeeOnlineCharge,
        ISNULL(pr.ChequeNo, '') AS ChequeNo,
        CASE WHEN pr.ChequeDate IS NOT NULL THEN CONVERT(VARCHAR(10), pr.ChequeDate, 103) ELSE '' END AS ChequeDate,
        ISNULL(pr.ChequeBank, '') AS ChequeBank,
        COALESCE(
            NULLIF(RTRIM(LTRIM(
                ISNULL(ba.AccountName, '') +
                CASE WHEN ba.AccountNO IS NOT NULL AND LTRIM(RTRIM(ba.AccountNO)) <> '' THEN ' - ' + LTRIM(RTRIM(ba.AccountNO)) ELSE '' END
            )), ''),
            ISNULL(LTRIM(RTRIM(pr.DepositedACNo)), '')
        ) AS DepositBankAccount,
        CASE WHEN pr.ChequeDate IS NOT NULL THEN CONVERT(VARCHAR(10), pr.ChequeDate, 103) ELSE '' END AS MaturityDate,
        CASE 
            WHEN UPPER(LTRIM(RTRIM(ISNULL(pr.IsChequeVerified, '')))) IN ('Y', '1', 'TRUE', 'APPROVED')
                 OR av.RefId IS NOT NULL
            THEN 'Approved'
            ELSE 'Pending'
        END AS PaymentStatus
    FROM #FilteredPR pr
    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON pr.CustomerID = c.CustomerID
    LEFT JOIN dbo.Sales_Def_CustomerType ct WITH (NOLOCK) ON c.CustomerType = ct.CustomerTypeID
    LEFT JOIN dbo.HRM_Employee e WITH (NOLOCK) ON COALESCE(NULLIF(LTRIM(RTRIM(pr.Receivedby)), ''), pr.EmployeeID) = e.EmployeeID
    LEFT JOIN dbo.Sales_Def_PaymentType pt WITH (NOLOCK) ON pr.PaymentTypeID = pt.PaymentTypeID
    LEFT JOIN dbo.Sales_Def_PaymentMode pm WITH (NOLOCK) ON pr.PaymentModeCode = pm.PaymentModeID
    OUTER APPLY (
        SELECT TOP 1 b.AccountName, b.AccountNO
        FROM dbo.Core_BankAccountInformation b WITH (NOLOCK)
        WHERE pr.DepositedACNo IS NOT NULL
          AND LTRIM(RTRIM(pr.DepositedACNo)) <> ''
          AND (LTRIM(RTRIM(b.AccountNO)) = LTRIM(RTRIM(pr.DepositedACNo))
               OR LTRIM(RTRIM(b.AccInfoID)) = LTRIM(RTRIM(pr.DepositedACNo)))
        ORDER BY CASE WHEN LTRIM(RTRIM(b.AccountNO)) = LTRIM(RTRIM(pr.DepositedACNo)) THEN 0 ELSE 1 END
    ) ba
    LEFT JOIN #InvoicesAgg inv ON pr.PaymentReceiveID = inv.PaymentReceiveID
    LEFT JOIN #ApprovedVouchers av ON av.RefId = pr.PaymentReceiveID
    WHERE @PaymentStatus IS NULL
       OR (
           CASE
               WHEN UPPER(LTRIM(RTRIM(ISNULL(pr.IsChequeVerified, '')))) IN ('Y', '1', 'TRUE', 'APPROVED')
                    OR av.RefId IS NOT NULL
               THEN 'Approved'
               ELSE 'Pending'
           END
       ) = @PaymentStatus
    ORDER BY pr.PaymentReceiveDate DESC, pr.AutoID DESC;

    DROP TABLE IF EXISTS #ApprovedVouchers;
    DROP TABLE IF EXISTS #InvoicesAgg;
    DROP TABLE IF EXISTS #FilteredPR;
END
GO
