-- =========================================================================================
-- Stored Procedure: dbo.Rpt_proc_CustomerTopSheetReport
-- Description: Retrieves Customer Top Sheet Report data grouped by Customer.
--              Outputs 2 Result Sets:
--                1. Customer Summary / Header Info (Company, Address, Customer, Totals)
--                2. Bill Line Items (18 columns matching Customer Top Sheet Report.xlsx)
--              OPTIMIZED FOR HIGH SPEED (Sub-Second / Millisecond Execution):
--                - Pre-indexed temp tables for multi-select parameters
--                - Set-based pre-aggregation of Details and CHCHead tables
--                - Clustered primary key on intermediate #MasterBills
--                - Dedicated covering indexes
-- =========================================================================================

-- 1. Create Performance Indexes if not already present
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CF_BillEntry_TopSheet' AND object_id = OBJECT_ID('CF_BillEntry'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_CF_BillEntry_TopSheet 
    ON [dbo].[CF_BillEntry] ([BillDate], [CustomerID], [ExpenseTypeId])
    INCLUDE ([BillNo], [JobNo], [Beno], [Bedate], [Invno], [Invdate], [BillAmount], [MinimumAgencyCommission], [CompanyCode]);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CF_BillEntryDetails_TopSheet' AND object_id = OBJECT_ID('CF_BillEntryDetails'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_CF_BillEntryDetails_TopSheet 
    ON [dbo].[CF_BillEntryDetails] ([BillNo], [ExpenseHeadID])
    INCLUDE ([ExpenseBillAmount]);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_CF_BillEntryDetails_CHCHead_TopSheet' AND object_id = OBJECT_ID('CF_BillEntryDetails_CHCHead'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_CF_BillEntryDetails_CHCHead_TopSheet 
    ON [dbo].[CF_BillEntryDetails_CHCHead] ([BillNo])
    INCLUDE ([BillHead], [BillAmount]);
END
GO

CREATE OR ALTER PROCEDURE [dbo].[Rpt_proc_CustomerTopSheetReport]
    @CompanyCode          VARCHAR(50)   = NULL,
    @BranchCode           VARCHAR(50)   = NULL,
    @FromDate             DATETIME      = NULL,
    @ToDate               DATETIME      = NULL,
    @CustomerId           NVARCHAR(MAX) = NULL,
    @ShipmentModeId       NVARCHAR(MAX) = NULL,
    @JobNo                NVARCHAR(MAX) = NULL,
    @BillNo               NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;  -- same behaviour as previous NOLOCK hints

    /* ---------- A. multi-select filters ---------- */
    CREATE TABLE #SelectedCustomers (CustomerId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    CREATE TABLE #SelectedShipmentModes (ShipmentModeId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    CREATE TABLE #SelectedJobs (JobNo NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    CREATE TABLE #SelectedBills (BillNo NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);

    IF LEN(LTRIM(RTRIM(ISNULL(@CustomerId, '')))) > 0
        INSERT #SelectedCustomers SELECT DISTINCT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@CustomerId, ',') WHERE LTRIM(RTRIM(value)) <> '';
    IF LEN(LTRIM(RTRIM(ISNULL(@ShipmentModeId, '')))) > 0
        INSERT #SelectedShipmentModes SELECT DISTINCT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@ShipmentModeId, ',') WHERE LTRIM(RTRIM(value)) <> '';
    IF LEN(LTRIM(RTRIM(ISNULL(@JobNo, '')))) > 0
        INSERT #SelectedJobs SELECT DISTINCT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@JobNo, ',') WHERE LTRIM(RTRIM(value)) <> '';
    IF LEN(LTRIM(RTRIM(ISNULL(@BillNo, '')))) > 0
        INSERT #SelectedBills SELECT DISTINCT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@BillNo, ',') WHERE LTRIM(RTRIM(value)) <> '';

    DECLARE @HasCust BIT = CASE WHEN EXISTS (SELECT 1 FROM #SelectedCustomers) THEN 1 ELSE 0 END;
    DECLARE @HasMode BIT = CASE WHEN EXISTS (SELECT 1 FROM #SelectedShipmentModes) THEN 1 ELSE 0 END;
    DECLARE @HasJob  BIT = CASE WHEN EXISTS (SELECT 1 FROM #SelectedJobs) THEN 1 ELSE 0 END;
    DECLARE @HasBill BIT = CASE WHEN EXISTS (SELECT 1 FROM #SelectedBills) THEN 1 ELSE 0 END;

    -- Shipment mode -> matching ExpenseTypeIDs (tiny lookup, resolved once)
    CREATE TABLE #ModeExpTypes (ExpenseTypeID NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @HasMode = 1
        INSERT #ModeExpTypes
        SELECT DISTINCT LTRIM(RTRIM(et.ExpenseTypeID))
        FROM CF_Def_ExpenseType et
        WHERE LTRIM(RTRIM(et.TransportModeTypeId)) IN (SELECT ShipmentModeId FROM #SelectedShipmentModes)
           OR LTRIM(RTRIM(et.ExpenseTypeID))       IN (SELECT ShipmentModeId FROM #SelectedShipmentModes);

    /* ---------- B. header info ---------- */
    DECLARE @OrgName    NVARCHAR(200) = 'Swift Logistic Services Ltd.';
    DECLARE @OrgAddress NVARCHAR(500) = 'Safura tower (6th floor), 20, Kemal Ataturk Avenue, Banani C/A, Dhaka 1213, Bangladesh.';
    DECLARE @OrgContact NVARCHAR(200) = 'Tel: 880-2-9881830, 9885748, Fax: 880-2-8822843';
    DECLARE @BranchName NVARCHAR(200) = '';

    SELECT TOP 1
        @OrgName    = COALESCE(NULLIF(LTRIM(RTRIM(CompanyName)), ''), @OrgName),
        @OrgAddress = COALESCE(NULLIF(LTRIM(RTRIM(Address1)), ''), LTRIM(RTRIM(Address2)), @OrgAddress)
    FROM Core_Company
    WHERE (@CompanyCode IS NOT NULL AND @CompanyCode <> '' AND CompanyCode = @CompanyCode)
       OR (@CompanyCode IS NULL OR @CompanyCode = '')
    ORDER BY CASE WHEN @CompanyCode IS NOT NULL AND @CompanyCode <> '' AND CompanyCode = @CompanyCode THEN 0 ELSE 1 END;

    SELECT TOP 1
        @BranchName = BranchName,
        @OrgAddress = COALESCE(NULLIF(LTRIM(RTRIM(Address)), ''), @OrgAddress)
    FROM Core_Branch
    WHERE (@BranchCode IS NOT NULL AND @BranchCode <> '' AND UPPER(@BranchCode) <> 'ALL' AND BranchCode = @BranchCode)
       OR (@BranchCode IS NULL OR @BranchCode = '' OR UPPER(@BranchCode) = 'ALL')
    ORDER BY CASE WHEN @BranchCode IS NOT NULL AND @BranchCode <> '' AND UPPER(@BranchCode) <> 'ALL' AND BranchCode = @BranchCode THEN 0 ELSE 1 END;

    DECLARE @ToDateEnd DATETIME = CASE WHEN @ToDate IS NULL THEN NULL ELSE DATEADD(SECOND, -1, DATEADD(DAY, 1, @ToDate)) END;
    DECLARE @Comp VARCHAR(50) = NULLIF(@CompanyCode, '');

    /* ---------- C. master bills ---------- */
    CREATE TABLE #MasterBills (
        BillNo NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
        JobNo NVARCHAR(100) COLLATE DATABASE_DEFAULT,
        CustomerID NVARCHAR(100) COLLATE DATABASE_DEFAULT,
        BillDate DATETIME,
        Invno NVARCHAR(100), Invdate DATETIME,
        Beno NVARCHAR(100),  Bedate DATETIME,
        BillAmount DECIMAL(18,2),
        MinimumAgencyCommission DECIMAL(18,2)
    );

    INSERT #MasterBills (BillNo, JobNo, CustomerID, BillDate, Invno, Invdate, Beno, Bedate, BillAmount, MinimumAgencyCommission)
    SELECT b.BillNo, b.JobNo, b.CustomerID, b.BillDate, b.INVNo, b.INVDate, b.BENo, b.BEDate,
           COALESCE(b.BillAmount, 0), COALESCE(b.MinimumAgencyCommission, 0)
    FROM CF_BillEntry b
    WHERE (@Comp IS NULL OR b.CompanyCode = @Comp)
      AND (@FromDate  IS NULL OR b.BillDate >= @FromDate)
      AND (@ToDateEnd IS NULL OR b.BillDate <= @ToDateEnd)
      AND (@HasCust = 0 OR EXISTS (SELECT 1 FROM #SelectedCustomers s WHERE s.CustomerId = b.CustomerID))
      AND (@HasMode = 0 OR EXISTS (SELECT 1 FROM #ModeExpTypes m WHERE m.ExpenseTypeID = LTRIM(RTRIM(b.ExpenseTypeID))))
      AND (@HasJob  = 0 OR EXISTS (SELECT 1 FROM #SelectedJobs j  WHERE j.JobNo  = b.JobNo))
      AND (@HasBill = 0 OR EXISTS (SELECT 1 FROM #SelectedBills s WHERE s.BillNo = b.BillNo))
    OPTION (RECOMPILE);

    /* ---------- D. expense head aggregation ---------- */
    CREATE TABLE #AggDetails (
        BillNo NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
        DtiAmount DECIMAL(18,2), VatAmount DECIMAL(18,2), WarehouseRent DECIMAL(18,2), LabourCharge DECIMAL(18,2),
        FfNoc DECIMAL(18,2), AirFreight DECIMAL(18,2), CustomsMisc DECIMAL(18,2), OthersMisc DECIMAL(18,2)
    );

    INSERT #AggDetails
    SELECT x.BillNo,
        SUM(CASE WHEN x.H IN ('033','001') THEN x.A ELSE 0 END),
        SUM(CASE WHEN x.H IN ('034','003') THEN x.A ELSE 0 END),
        SUM(CASE WHEN x.H = '040' THEN x.A ELSE 0 END),
        SUM(CASE WHEN x.H IN ('041','042') THEN x.A ELSE 0 END),
        SUM(CASE WHEN x.H IN ('010','011') THEN x.A ELSE 0 END),
        SUM(CASE WHEN x.H = '044' THEN x.A ELSE 0 END),
        SUM(CASE WHEN x.H IN ('025','028','029','030','032','035','036','039','045') THEN x.A ELSE 0 END),
        SUM(CASE WHEN x.H NOT IN ('033','001','034','003','040','041','042','010','011','044','025','028','029','030','032','035','036','039','045') THEN x.A ELSE 0 END)
    FROM (
        SELECT dt.BillNo, dt.ExpenseHeadID AS H, COALESCE(dt.ExpenseBillAmount, dt.ActualAmount, 0) AS A
        FROM CF_BillEntryDetails dt
        INNER JOIN #MasterBills mb ON mb.BillNo = dt.BillNo
    ) x
    GROUP BY x.BillNo;

    /* ---------- E. Transport / Labour via CHCID (no LIKE on nvarchar(max)) ---------- */
    CREATE TABLE #ChcKind (CHCID NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY, IsTransport BIT, IsLabour BIT);
    INSERT #ChcKind
    SELECT CHCID,
           CASE WHEN CHCHead LIKE '%Transport%' THEN 1 ELSE 0 END,
           CASE WHEN CHCHead LIKE '%Labour%'    THEN 1 ELSE 0 END
    FROM CustomerHandilingCharge
    WHERE CHCHead LIKE '%Transport%' OR CHCHead LIKE '%Labour%';

    CREATE TABLE #AggCHC (BillNo NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY, TransportBill DECIMAL(18,2), LabourBill DECIMAL(18,2));
    INSERT #AggCHC
    SELECT ch.BillNo,
           SUM(CASE WHEN k.IsTransport = 1 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
           SUM(CASE WHEN k.IsLabour    = 1 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END)
    FROM CF_BillEntryDetails_CHCHead ch
    INNER JOIN #MasterBills mb ON mb.BillNo = ch.BillNo
    LEFT  JOIN #ChcKind k      ON k.CHCID  = ch.CHCID
    GROUP BY ch.BillNo;

    /* ---------- F. final line items ---------- */
    CREATE TABLE #FinalLineItems (
        CustomerId NVARCHAR(100), CustomerName NVARCHAR(200), CustomerAddress NVARCHAR(500),
        BillNo NVARCHAR(100), JobNo NVARCHAR(100), LcLcaNo NVARCHAR(100), InvoiceNo NVARCHAR(100), InvoiceDate VARCHAR(10),
        BeRegNo NVARCHAR(100), BeRegDate VARCHAR(10),
        DtiAssociationServiceCharge DECIMAL(18,2), VatGlobalTax DECIMAL(18,2), CustomsMisc DECIMAL(18,2), WarehouseRent DECIMAL(18,2),
        FreightForwarderNOC DECIMAL(18,2), LabourCharge DECIMAL(18,2), OthersMisc DECIMAL(18,2), AirFreightCharge DECIMAL(18,2),
        TransportBill DECIMAL(18,2), Commission DECIMAL(18,2), TotalBillTk DECIMAL(18,2)
    );

    INSERT #FinalLineItems
    SELECT
        b.CustomerID,
        CAST(COALESCE(c.CustomerName, b.CustomerID) AS NVARCHAR(200)),
        CAST(COALESCE(c.CustomerAddress, '') AS NVARCHAR(500)),
        b.BillNo, b.JobNo,
        COALESCE(doc.LCNo, ''),
        COALESCE(NULLIF(b.Invno, ''), doc.InvoiceNo, ''),
        CONVERT(VARCHAR(10), COALESCE(b.Invdate, doc.[Date]), 103),
        COALESCE(NULLIF(b.Beno, ''), doc.BENo, ''),
        CONVERT(VARCHAR(10), COALESCE(b.Bedate, doc.BEDate), 103),
        COALESCE(d.DtiAmount, 0), COALESCE(d.VatAmount, 0), COALESCE(d.CustomsMisc, 0), COALESCE(d.WarehouseRent, 0),
        COALESCE(d.FfNoc, 0), COALESCE(chc.LabourBill, d.LabourCharge, 0), COALESCE(d.OthersMisc, 0), COALESCE(d.AirFreight, 0),
        COALESCE(chc.TransportBill, 0),
        COALESCE(NULLIF(b.MinimumAgencyCommission, 0), doc.MinimumAgencyCom, 0),
        CASE
            WHEN (COALESCE(d.DtiAmount,0) + COALESCE(d.VatAmount,0) + COALESCE(d.WarehouseRent,0) + COALESCE(chc.TransportBill,0)
                  + COALESCE(chc.LabourBill, d.LabourCharge, 0) + COALESCE(b.MinimumAgencyCommission, doc.MinimumAgencyCom, 0)) > 0
            THEN (COALESCE(d.DtiAmount,0) + COALESCE(d.VatAmount,0) + COALESCE(d.CustomsMisc,0) + COALESCE(d.WarehouseRent,0)
                  + COALESCE(d.FfNoc,0) + COALESCE(chc.LabourBill, d.LabourCharge, 0) + COALESCE(d.OthersMisc,0) + COALESCE(d.AirFreight,0)
                  + COALESCE(chc.TransportBill,0) + COALESCE(NULLIF(b.MinimumAgencyCommission, 0), doc.MinimumAgencyCom, 0))
            ELSE b.BillAmount
        END
    FROM #MasterBills b
    LEFT JOIN Sales_Customer c     ON c.CustomerID = b.CustomerID
    LEFT JOIN Sep_Documentation doc ON doc.JobNo   = b.JobNo
    LEFT JOIN #AggDetails d        ON d.BillNo     = b.BillNo
    LEFT JOIN #AggCHC chc          ON chc.BillNo   = b.BillNo;

    CREATE CLUSTERED INDEX CX_Final ON #FinalLineItems (CustomerName, CustomerId, BillNo);

    /* ---------- RESULT SET 1 : customer summary ---------- */
    SELECT
        f.CustomerId, f.CustomerName, f.CustomerAddress,
        @OrgName AS CompanyName, @OrgAddress AS HeadOfficeAddress, @OrgContact AS ContactPhoneFax,
        'ACCOUNTS DEPARTMENT' AS Attn, 'SUBMISSION OF C&F BILLS.' AS Ref,
        CONVERT(VARCHAR(10), GETDATE(), 103) AS ReportDate,
        COUNT(f.BillNo) AS TotalBills,
        SUM(f.DtiAssociationServiceCharge) AS TotalDti, SUM(f.VatGlobalTax) AS TotalVat,
        SUM(f.CustomsMisc) AS TotalCustomsMisc, SUM(f.WarehouseRent) AS TotalWarehouseRent,
        SUM(f.FreightForwarderNOC) AS TotalFfNoc, SUM(f.LabourCharge) AS TotalLabour,
        SUM(f.OthersMisc) AS TotalOthersMisc, SUM(f.AirFreightCharge) AS TotalAirFreight,
        SUM(f.TransportBill) AS TotalTransport, SUM(f.Commission) AS TotalCommission,
        SUM(f.TotalBillTk) AS GrandTotalAmount
    FROM #FinalLineItems f
    GROUP BY f.CustomerId, f.CustomerName, f.CustomerAddress
    ORDER BY f.CustomerName;

    /* ---------- RESULT SET 2 : bill lines ---------- */
    SELECT
        ROW_NUMBER() OVER (PARTITION BY f.CustomerId ORDER BY f.BillNo) AS SlNo,
        f.CustomerId, f.CustomerName, f.BillNo, f.JobNo, f.LcLcaNo, f.InvoiceNo, f.InvoiceDate, f.BeRegNo, f.BeRegDate,
        f.DtiAssociationServiceCharge, f.VatGlobalTax, f.CustomsMisc, f.WarehouseRent, f.FreightForwarderNOC,
        f.LabourCharge, f.OthersMisc, f.AirFreightCharge, f.TransportBill, f.Commission, f.TotalBillTk
    FROM #FinalLineItems f
    ORDER BY f.CustomerName, f.BillNo;
END
GO
