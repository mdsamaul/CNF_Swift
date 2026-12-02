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
    DECLARE @OrgName    NVARCHAR(200) = 'Swift Logistic Services Limited.';
    DECLARE @OrgAddress NVARCHAR(500) = '';
    DECLARE @OrgPhone   NVARCHAR(200) = '';
    DECLARE @OrgFax     NVARCHAR(100) = '';
    DECLARE @OrgContact NVARCHAR(300) = '';
    DECLARE @BranchName NVARCHAR(200) = '';
    DECLARE @HasBranch  BIT = CASE WHEN @BranchCode IS NOT NULL AND LTRIM(RTRIM(@BranchCode)) <> '' AND UPPER(LTRIM(RTRIM(@BranchCode))) <> 'ALL' THEN 1 ELSE 0 END;

    SELECT TOP 1
        @OrgName    = COALESCE(NULLIF(LTRIM(RTRIM(CompanyName)), ''), @OrgName),
        @OrgAddress = COALESCE(NULLIF(LTRIM(RTRIM(Address1)), ''), NULLIF(LTRIM(RTRIM(Address2)), ''), @OrgAddress),
        @OrgPhone   = COALESCE(NULLIF(LTRIM(RTRIM(Phone1)), ''), NULLIF(LTRIM(RTRIM(Phone2)), ''), ''),
        @OrgFax     = COALESCE(NULLIF(LTRIM(RTRIM(Fax)), ''), '')
    FROM Core_Company
    WHERE (@CompanyCode IS NOT NULL AND LTRIM(RTRIM(@CompanyCode)) <> '' AND CompanyCode = LTRIM(RTRIM(@CompanyCode)))
       OR (@CompanyCode IS NULL OR LTRIM(RTRIM(@CompanyCode)) = '')
    ORDER BY
        CASE WHEN @CompanyCode IS NOT NULL AND LTRIM(RTRIM(@CompanyCode)) <> '' AND CompanyCode = LTRIM(RTRIM(@CompanyCode)) THEN 0 ELSE 1 END,
        CompanyCode ASC;

    IF @HasBranch = 1
    BEGIN
        SELECT TOP 1
            @BranchName = COALESCE(BranchName, ''),
            @OrgAddress = COALESCE(NULLIF(LTRIM(RTRIM(Address)), ''), @OrgAddress),
            @OrgPhone   = COALESCE(NULLIF(LTRIM(RTRIM(Phone)), ''), @OrgPhone),
            @OrgFax     = COALESCE(NULLIF(LTRIM(RTRIM(Fax)), ''), @OrgFax)
        FROM Core_Branch
        WHERE BranchCode = LTRIM(RTRIM(@BranchCode))
        ORDER BY BranchCode ASC;
    END
    ELSE
    BEGIN
        -- Fallback missing address/phone/fax from Head Office (first branch ordered by BranchCode)
        SELECT TOP 1
            @BranchName = COALESCE(BranchName, ''),
            @OrgAddress = COALESCE(NULLIF(@OrgAddress, ''), NULLIF(LTRIM(RTRIM(Address)), ''), ''),
            @OrgPhone   = COALESCE(NULLIF(@OrgPhone, ''), NULLIF(LTRIM(RTRIM(Phone)), ''), ''),
            @OrgFax     = COALESCE(NULLIF(@OrgFax, ''), NULLIF(LTRIM(RTRIM(Fax)), ''), '')
        FROM Core_Branch
        WHERE (@CompanyCode IS NULL OR LTRIM(RTRIM(@CompanyCode)) = '' OR CompanyCode = LTRIM(RTRIM(@CompanyCode)))
        ORDER BY BranchCode ASC;
    END

    SET @OrgContact =
        CASE
            WHEN @OrgPhone <> '' AND @OrgFax <> '' THEN 'Tel: ' + @OrgPhone + ', Fax: ' + @OrgFax
            WHEN @OrgPhone <> '' THEN 'Tel: ' + @OrgPhone
            WHEN @OrgFax <> '' THEN 'Fax: ' + @OrgFax
            ELSE ''
        END;

    DECLARE @ToDateEnd DATETIME = CASE WHEN @ToDate IS NULL THEN NULL ELSE DATEADD(SECOND, -1, DATEADD(DAY, 1, @ToDate)) END;
    DECLARE @Comp VARCHAR(50) = NULLIF(LTRIM(RTRIM(@CompanyCode)), '');

    /* ---------- C. master bills ---------- */
    CREATE TABLE #MasterBills (
        BillNo NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
        JobNo NVARCHAR(100) COLLATE DATABASE_DEFAULT,
        CustomerID NVARCHAR(100) COLLATE DATABASE_DEFAULT,
        BillDate DATETIME,
        Invno NVARCHAR(100), Invdate DATETIME,
        Beno NVARCHAR(100),  Bedate DATETIME,
        BillAmount DECIMAL(18,2),
        MinimumAgencyCommission DECIMAL(18,2),
        FOBValueUSD DECIMAL(18,4),
        FOBValueBDT DECIMAL(18,4),
        OnInvoiceValue DECIMAL(18,4),
        SpecialDiscount DECIMAL(18,2)
    );

    INSERT #MasterBills (
        BillNo, JobNo, CustomerID, BillDate, Invno, Invdate, Beno, Bedate,
        BillAmount, MinimumAgencyCommission, FOBValueUSD, FOBValueBDT, OnInvoiceValue, SpecialDiscount
    )
    SELECT
        b.BillNo, b.JobNo, b.CustomerID, b.BillDate, b.INVNo, b.INVDate, b.BENo, b.BEDate,
        COALESCE(b.BillAmount, 0),
        COALESCE(b.MinimumAgencyCommission, 0),
        COALESCE(b.FOBValueUSD, 0),
        COALESCE(b.FOBValueBDT, 0),
        COALESCE(b.OnInvoiceValue, 0),
        COALESCE(b.SpecialDiscount, 0)
    FROM CF_BillEntry b
    WHERE (@Comp IS NULL OR b.CompanyCode = @Comp)
      AND (@FromDate  IS NULL OR b.BillDate >= @FromDate)
      AND (@ToDateEnd IS NULL OR b.BillDate <= @ToDateEnd)
      AND (@HasCust = 0 OR EXISTS (SELECT 1 FROM #SelectedCustomers s WHERE s.CustomerId = b.CustomerID))
      AND (@HasMode = 0 OR EXISTS (SELECT 1 FROM #ModeExpTypes m WHERE m.ExpenseTypeID = LTRIM(RTRIM(b.ExpenseTypeID))))
      AND (@HasJob  = 0 OR EXISTS (SELECT 1 FROM #SelectedJobs j  WHERE j.JobNo  = b.JobNo))
      AND (@HasBill = 0 OR EXISTS (SELECT 1 FROM #SelectedBills s WHERE s.BillNo = b.BillNo))
    OPTION (RECOMPILE);

    /* ---------- D. legacy expense head aggregation (CF_BillEntryDetails) ---------- */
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

    /* ---------- E. full CHCHead categorization (CF_BillEntryDetails_CHCHead) ---------- */
    -- Pre-classify each CustomerHandilingCharge into exactly ONE mutually-exclusive bucket (tiny lookup table ~100 rows)
    CREATE TABLE #ChcBucket (
        CHCID NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        Bucket TINYINT NOT NULL
        -- 1=DTI, 2=VatTax, 3=CustomsMisc, 4=WarehouseRent, 5=FfNoc, 6=Labour, 7=AirFreight, 8=Transport, 9=OthersMisc
    );

    INSERT #ChcBucket (CHCID, Bucket)
    SELECT
        c.CHCID,
        CASE
            -- 8. Transport
            WHEN c.CHCHead LIKE '%Transport%'
              OR c.CHCHead LIKE '%Van Charge%'
              OR c.CHCHead LIKE '%On Chassis Permission%'
              OR c.CHCHead LIKE '%Courier%'
              OR (c.CHCHead LIKE '%Delivery%' AND c.CHCHead NOT LIKE '%Delivery Time Examine%')
                THEN 8
            -- 6. Labour
            WHEN c.CHCHead LIKE '%Labour%'
              OR c.CHCHead LIKE '%Labor%'
              OR c.CHCHead LIKE '%Fork Lift%'
              OR c.CHCHead LIKE '%Hyster%'
              OR c.CHCHead LIKE '%Stuffing%'
              OR c.CHCHead LIKE '%Lift off%'
                THEN 6
            -- 7. Air Freight
            WHEN c.CHCHead LIKE '%Air Freight%'
              OR c.CHCHead LIKE '%Airway%'
              OR c.CHCHead LIKE '%AWB%'
                THEN 7
            -- 5. Freight Forwarder NOC / Shipping Line
            WHEN c.CHCHead LIKE '%NOC%'
              OR c.CHCHead LIKE '%Shipping Line%'
              OR c.CHCHead LIKE '%Empty Container%'
              OR c.CHCHead LIKE '%Additional Container%'
              OR c.CHCHead LIKE '%VGM%'
              OR c.CHCHead LIKE '%Freight Forwarder%'
                THEN 5
            -- 1. DTI & Association Service Charge
            WHEN c.CHCHead LIKE '%DTI%'
              OR c.CHCHead LIKE '%Association%'
              OR c.CHCHead LIKE '%Data Entry%'
              OR c.CHCHead LIKE '%Service Charge%'
                THEN 1
            -- 2. Vat & Global Tax / Duty
            WHEN c.CHCHead LIKE '%Duty%'
              OR c.CHCHead LIKE '%Tax%'
              OR c.CHCHead LIKE '%Vat%'
              OR c.CHCHead LIKE '%TR Challan%'
              OR c.CHCHead LIKE '%AIT%'
                THEN 2
            -- 4. Warehouse Rent / Godown / Port & Demurrage
            WHEN c.CHCHead LIKE '%Godown%'
              OR c.CHCHead LIKE '%Warehouse%'
              OR c.CHCHead LIKE '%Rent%'
              OR c.CHCHead LIKE '%Port Charge%'
              OR c.CHCHead LIKE '%Port Demerge%'
              OR c.CHCHead LIKE '%Off Dock%'
              OR c.CHCHead LIKE '%Landing%'
              OR c.CHCHead LIKE '%Demurrage%'
              OR c.CHCHead LIKE '%Dumerage%'
              OR c.CHCHead LIKE '%Detention%'
              OR c.CHCHead LIKE '%River Dues%'
              OR c.CHCHead LIKE '%Keep-Down%'
                THEN 4
            -- 3. Customs Misc
            WHEN c.CHCHead LIKE '%Customs%'
              OR c.CHCHead LIKE '%Handling Charge%'
              OR c.CHCHead LIKE '%Assessment%'
              OR c.CHCHead LIKE '%Examin%'
              OR c.CHCHead LIKE '%Pass Book%'
              OR c.CHCHead LIKE '%Court Fee%'
              OR c.CHCHead LIKE '%Stamp%'
              OR c.CHCHead LIKE '%B/L Verification%'
              OR c.CHCHead LIKE '%EPZ%'
              OR c.CHCHead LIKE '%Permission%'
              OR c.CHCHead LIKE '%Undertaking%'
              OR c.CHCHead LIKE '%Amendment%'
              OR c.CHCHead LIKE '%IGM%'
              OR c.CHCHead LIKE '%BSTI%'
              OR c.CHCHead LIKE '%Auction%'
              OR c.CHCHead LIKE '%Red Cancellation%'
              OR c.CHCHead LIKE '%Risk bond%'
              OR c.CHCHead LIKE '%Bank Guarantee%'
              OR c.CHCHead LIKE '%BIN%'
              OR c.CHCHead LIKE '%File Processing%'
              OR c.CHCHead LIKE '%Random Selection%'
              OR c.CHCHead LIKE '%CO Preparation%'
                THEN 3
            -- 9. Others Misc (catch-all so no charge is ever dropped)
            ELSE 9
        END
    FROM CustomerHandilingCharge c;

    CREATE TABLE #AggCHC (
        BillNo NVARCHAR(100) COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
        DtiAmount DECIMAL(18,2),
        VatAmount DECIMAL(18,2),
        CustomsMisc DECIMAL(18,2),
        WarehouseRent DECIMAL(18,2),
        FfNoc DECIMAL(18,2),
        LabourBill DECIMAL(18,2),
        AirFreight DECIMAL(18,2),
        TransportBill DECIMAL(18,2),
        OthersMisc DECIMAL(18,2)
    );

    INSERT #AggCHC
    SELECT
        ch.BillNo,
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 1 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 2 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 3 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 4 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 5 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 6 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 7 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 8 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END),
        SUM(CASE WHEN COALESCE(k.Bucket, 9) = 9 THEN COALESCE(ch.BillAmount, 0) ELSE 0 END)
    FROM CF_BillEntryDetails_CHCHead ch
    INNER JOIN #MasterBills mb ON mb.BillNo = ch.BillNo
    LEFT  JOIN #ChcBucket k    ON k.CHCID   = ch.CHCID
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
        calc.Dti,
        calc.Vat,
        calc.CustomsMisc,
        calc.WarehouseRent,
        calc.FfNoc,
        calc.Labour,
        calc.OthersMisc,
        calc.AirFreight,
        calc.Transport,
        calc.Commission,
        CASE
            WHEN (calc.Dti + calc.Vat + calc.CustomsMisc + calc.WarehouseRent + calc.FfNoc
                  + calc.Labour + calc.OthersMisc + calc.AirFreight + calc.Transport + calc.Commission) > 0
            THEN (calc.Dti + calc.Vat + calc.CustomsMisc + calc.WarehouseRent + calc.FfNoc
                  + calc.Labour + calc.OthersMisc + calc.AirFreight + calc.Transport + calc.Commission - b.SpecialDiscount)
            ELSE b.BillAmount
        END
    FROM #MasterBills b
    LEFT JOIN Sales_Customer c      ON c.CustomerID = b.CustomerID
    LEFT JOIN Sep_Documentation doc ON doc.JobNo    = b.JobNo
    LEFT JOIN #AggDetails d         ON d.BillNo     = b.BillNo
    LEFT JOIN #AggCHC chc           ON chc.BillNo   = b.BillNo
    CROSS APPLY (
        SELECT
            CAST(COALESCE(d.DtiAmount, 0)     + COALESCE(chc.DtiAmount, 0)     AS DECIMAL(18,2)) AS Dti,
            CAST(COALESCE(d.VatAmount, 0)     + COALESCE(chc.VatAmount, 0)     AS DECIMAL(18,2)) AS Vat,
            CAST(COALESCE(d.CustomsMisc, 0)   + COALESCE(chc.CustomsMisc, 0)   AS DECIMAL(18,2)) AS CustomsMisc,
            CAST(COALESCE(d.WarehouseRent, 0) + COALESCE(chc.WarehouseRent, 0) AS DECIMAL(18,2)) AS WarehouseRent,
            CAST(COALESCE(d.FfNoc, 0)         + COALESCE(chc.FfNoc, 0)         AS DECIMAL(18,2)) AS FfNoc,
            CAST(COALESCE(d.LabourCharge, 0)  + COALESCE(chc.LabourBill, 0)    AS DECIMAL(18,2)) AS Labour,
            CAST(COALESCE(d.OthersMisc, 0)    + COALESCE(chc.OthersMisc, 0)    AS DECIMAL(18,2)) AS OthersMisc,
            CAST(COALESCE(d.AirFreight, 0)    + COALESCE(chc.AirFreight, 0)    AS DECIMAL(18,2)) AS AirFreight,
            CAST(COALESCE(chc.TransportBill, 0)                                AS DECIMAL(18,2)) AS Transport,
            CAST(
                CASE
                    WHEN ROUND(b.FOBValueUSD * b.FOBValueBDT * b.OnInvoiceValue / 100.0, 2) > COALESCE(NULLIF(b.MinimumAgencyCommission, 0), doc.MinimumAgencyCom, 0)
                    THEN ROUND(b.FOBValueUSD * b.FOBValueBDT * b.OnInvoiceValue / 100.0, 2)
                    ELSE COALESCE(NULLIF(b.MinimumAgencyCommission, 0), doc.MinimumAgencyCom, 0)
                END
            AS DECIMAL(18,2)) AS Commission
    ) calc;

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
