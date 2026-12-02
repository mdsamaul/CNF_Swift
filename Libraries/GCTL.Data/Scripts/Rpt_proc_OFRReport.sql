-- =========================================================================================
-- Stored Procedure: dbo.Rpt_proc_OFRReport
-- Description: Retrieves Operational Fund Requisition (OFR) report data including Master
--              Job Information and Detail Expense breakdown. Supports multi-job selection,
--              dynamic Organization (Company) & Branch resolution, and date/status filtering.
--              OPTIMIZED: Clustered primary key on #MasterRecords, static branch resolution,
--              and OPTION (RECOMPILE) for sub-second execution across records.
--              Aligned with Dashboard Overview calculations.
-- =========================================================================================
CREATE OR ALTER PROCEDURE [dbo].[Rpt_proc_OFRReport]
    @CompanyCode          VARCHAR(50)   = NULL,
    @BranchCode           NVARCHAR(MAX) = NULL,   -- Comma-delimited list of multiple Branch Codes
    @FromDate             DATETIME      = NULL,
    @ToDate               DATETIME      = NULL,
    @ShipmentModeId       VARCHAR(500)  = NULL,
    @CustomerId           VARCHAR(500)  = NULL,
    @JobNo                NVARCHAR(MAX) = NULL,   -- Comma-delimited list of multiple Job Nos (e.g. 'JOB-01,JOB-02')
    @ServiceProvidedById  VARCHAR(500)  = NULL,
    @OFRReportType        VARCHAR(100)  = NULL,
    @SelectedOfrNos       NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- 1. Parse Multi-Select Parameters into Indexed Temp Tables
    CREATE TABLE #SelectedOfrs (OFRNo NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @SelectedOfrNos IS NOT NULL AND LTRIM(RTRIM(@SelectedOfrNos)) <> ''
    BEGIN
        INSERT INTO #SelectedOfrs (OFRNo)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@SelectedOfrNos, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END

    CREATE TABLE #SelectedJobs (JobNo NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @JobNo IS NOT NULL AND LTRIM(RTRIM(@JobNo)) <> ''
    BEGIN
        INSERT INTO #SelectedJobs (JobNo)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@JobNo, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END

    CREATE TABLE #SelectedCustomers (CustomerId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @CustomerId IS NOT NULL AND LTRIM(RTRIM(@CustomerId)) <> ''
    BEGIN
        INSERT INTO #SelectedCustomers (CustomerId)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@CustomerId, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END

    CREATE TABLE #SelectedShipmentModes (ShipmentModeId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @ShipmentModeId IS NOT NULL AND LTRIM(RTRIM(@ShipmentModeId)) <> ''
    BEGIN
        INSERT INTO #SelectedShipmentModes (ShipmentModeId)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@ShipmentModeId, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END

    CREATE TABLE #SelectedBranches (BranchCode NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @BranchCode IS NOT NULL AND LTRIM(RTRIM(@BranchCode)) <> '' AND UPPER(LTRIM(RTRIM(@BranchCode))) <> 'ALL'
    BEGIN
        INSERT INTO #SelectedBranches (BranchCode)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@BranchCode, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END

    CREATE TABLE #SelectedServiceTypes (ServiceTypeId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @ServiceProvidedById IS NOT NULL AND LTRIM(RTRIM(@ServiceProvidedById)) <> ''
    BEGIN
        INSERT INTO #SelectedServiceTypes (ServiceTypeId)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@ServiceProvidedById, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END

    -- 2. Resolve Dynamic Organization (Company) and Branch once statically
    DECLARE @OrgName NVARCHAR(200) = 'Formosa Logistics Limited';
    DECLARE @OrgAddress NVARCHAR(500) = '21, Hazaribagh, Dhaka-1209';
    DECLARE @BranchName NVARCHAR(200) = '';

    SELECT TOP 1
        @OrgName = CompanyName,
        @OrgAddress = COALESCE(NULLIF(LTRIM(RTRIM(Address1)), ''), LTRIM(RTRIM(Address2)), @OrgAddress)
    FROM Core_Company
    WHERE (@CompanyCode IS NOT NULL AND @CompanyCode <> '' AND CompanyCode = @CompanyCode)
       OR (@CompanyCode IS NULL OR @CompanyCode = '')
    ORDER BY CASE WHEN @CompanyCode IS NOT NULL AND @CompanyCode <> '' AND CompanyCode = @CompanyCode THEN 0 ELSE 1 END;

    SELECT TOP 1
        @BranchName = BranchName,
        @OrgAddress = COALESCE(NULLIF(LTRIM(RTRIM(Address)), ''), @OrgAddress)
    FROM Core_Branch
    WHERE (@BranchCode IS NOT NULL AND @BranchCode <> '' AND UPPER(@BranchCode) <> 'ALL' AND BranchCode IN (SELECT BranchCode FROM #SelectedBranches))
       OR (@BranchCode IS NULL OR @BranchCode = '' OR UPPER(@BranchCode) = 'ALL')
    ORDER BY CASE WHEN @BranchCode IS NOT NULL AND @BranchCode <> '' AND UPPER(@BranchCode) <> 'ALL' AND BranchCode IN (SELECT BranchCode FROM #SelectedBranches) THEN 0 ELSE 1 END;

    -- Adjust ToDate to end of day
    DECLARE @ToDateEnd DATETIME = NULL;
    IF @ToDate IS NOT NULL
    BEGIN
        SET @ToDateEnd = DATEADD(SECOND, -1, DATEADD(DAY, 1, @ToDate));
    END

    -- 3. Retrieve Master OFR Data into #MasterRecords
    CREATE TABLE #MasterRecords (
        OFRNo NVARCHAR(50) NOT NULL,
        JobNo NVARCHAR(50) NOT NULL,
        CustomerId NVARCHAR(50),
        CustomerName NVARCHAR(200),
        Quantity NVARCHAR(50),
        InvoiceNo NVARCHAR(50),
        [Date] VARCHAR(10),
        LCValue VARCHAR(50),
        BLNo NVARCHAR(100),
        [Weight] NVARCHAR(50),
        ShipmentMode NVARCHAR(100),
        OrganizationName NVARCHAR(200),
        BranchName NVARCHAR(200),
        CompanyAddress NVARCHAR(500),
        OFRReportType VARCHAR(100),
        ApproveBy NVARCHAR(100),
        CustomUser NVARCHAR(100),
        [Status] VARCHAR(30),
        PrintDateTime VARCHAR(50),
        CONSTRAINT PK_MasterRecords PRIMARY KEY CLUSTERED (OFRNo, JobNo)
    );

    ;WITH MasterCTE AS (
        SELECT
            ISNULL(ofr.OFRNo, '') AS OFRNo,
            ISNULL(ofr.JobNo, '') AS JobNo,
            COALESCE(doc.CustomerId, '') AS CustomerId,
            COALESCE(NULLIF(cust.CustomerName, ''), doc.CustomerId, '') AS CustomerName,
            CASE
                WHEN doc.Quntity1 IS NOT NULL THEN CONCAT(CONVERT(VARCHAR(50), doc.Quntity1), ' ', COALESCE(doc.Unit1, 'PKG'))
                ELSE '1.00 PKG'
            END AS Quantity,
            COALESCE(NULLIF(doc.InvoiceNo, ''), ofr.OFRNo, '') AS InvoiceNo,
            CONVERT(VARCHAR(10), COALESCE(ofr.OFRDate, doc.[Date], GETDATE()), 103) AS [Date],
            ISNULL(CONVERT(VARCHAR(50), doc.Lcvalue), '0.00') AS LCValue,
            COALESCE(NULLIF(doc.Hawb, ''), NULLIF(doc.Mawb, ''), NULLIF(doc.Beno, ''), NULLIF(doc.BillNo, ''), '') AS BLNo,
            CASE
                WHEN doc.Quntity2 IS NOT NULL THEN CONCAT(CONVERT(VARCHAR(50), doc.Quntity2), COALESCE(doc.Unit2, 'KG'))
                ELSE '36.00KG'
            END AS [Weight],
            COALESCE(expType.ExpenseType, 'Air Import') AS ShipmentMode,
            @OrgName AS OrganizationName,
            COALESCE(br.BranchName, @BranchName) AS BranchName,
            @OrgAddress AS CompanyAddress,
            COALESCE(@OFRReportType, 'Operational Fund Requisition') AS OFRReportType,
            COALESCE(ofr.ApprovedUser, ofr.BillAdjustApprovalUser, '') AS ApproveBy,
            COALESCE(ofr.ApprovedUser, ofr.BillAdjustApprovalUser, '') AS CustomUser,
            CASE
                WHEN ofr.BillAdjustApprovalUser IS NOT NULL OR ofr.BillAdjustApproveDate IS NOT NULL THEN 'Final'
                WHEN ofr.ApprovedUser IS NOT NULL OR ofr.ApprovedDate IS NOT NULL THEN 'Approved'
                ELSE 'Pending'
            END AS [Status],
            CONVERT(VARCHAR(30), GETDATE(), 103) + ' ' + RIGHT(CONVERT(VARCHAR(30), GETDATE(), 100), 7) AS PrintDateTime,
            ROW_NUMBER() OVER (PARTITION BY ISNULL(ofr.OFRNo, ''), ISNULL(ofr.JobNo, '') ORDER BY ofr.OFRDate DESC, ofr.TC DESC) AS rn
        FROM CF_OperationalFundRequisitionEntry ofr WITH (NOLOCK)
        LEFT JOIN Sep_Documentation doc WITH (NOLOCK) ON ofr.JobNo = doc.JobNo AND NULLIF(LTRIM(RTRIM(ofr.JobNo)), '') IS NOT NULL
        LEFT JOIN Sales_Customer cust WITH (NOLOCK) ON doc.CustomerId = cust.CustomerId
        LEFT JOIN CF_Def_ExpenseType expType WITH (NOLOCK) ON doc.ExpenseTypeId = expType.ExpenseTypeId
        LEFT JOIN HRM_Employee emp WITH (NOLOCK) ON ISNULL(ofr.EmployeeID, doc.EmployeeID) = emp.EmployeeId
        LEFT JOIN Core_Branch br WITH (NOLOCK) ON emp.BranchCode = br.BranchCode
        WHERE (NOT EXISTS (SELECT 1 FROM #SelectedOfrs) OR ofr.OFRNo IN (SELECT OFRNo FROM #SelectedOfrs))
          AND (NOT EXISTS (SELECT 1 FROM #SelectedJobs) OR ofr.JobNo IN (SELECT JobNo FROM #SelectedJobs))
          AND (NOT EXISTS (SELECT 1 FROM #SelectedCustomers) OR doc.CustomerId IN (SELECT CustomerId FROM #SelectedCustomers))
          AND (NOT EXISTS (SELECT 1 FROM #SelectedShipmentModes)
               OR doc.ExpenseTypeId IN (SELECT ShipmentModeId FROM #SelectedShipmentModes)
               OR ofr.ExpenseTypeId IN (SELECT ShipmentModeId FROM #SelectedShipmentModes))
          AND (NOT EXISTS (SELECT 1 FROM #SelectedBranches) OR ISNULL(emp.BranchCode, '01') IN (SELECT BranchCode FROM #SelectedBranches))
          AND (@CompanyCode IS NULL OR @CompanyCode = '' OR ofr.CompanyCode = @CompanyCode OR doc.CompanyCode = @CompanyCode)
          AND (@FromDate IS NULL OR COALESCE(ofr.OFRDate, doc.[Date]) >= CAST(@FromDate AS DATE))
          AND (@ToDateEnd IS NULL OR COALESCE(ofr.OFRDate, doc.[Date]) <= @ToDateEnd)
          AND (
              @OFRReportType IS NULL OR @OFRReportType = ''
              OR (@OFRReportType = 'OFR Report')
              OR (@OFRReportType = 'OFR Approval Report' AND (ofr.ApprovedUser IS NOT NULL OR ofr.ApprovedDate IS NOT NULL OR ofr.BillAdjustApprovalUser IS NOT NULL OR ofr.BillAdjustApproveDate IS NOT NULL))
              OR (@OFRReportType = 'OFR Final Report' AND (ofr.BillAdjustApprovalUser IS NOT NULL OR ofr.BillAdjustApproveDate IS NOT NULL))
          )
    )
    INSERT INTO #MasterRecords
    SELECT
        OFRNo, JobNo, CustomerId, CustomerName, Quantity, InvoiceNo, [Date], LCValue, BLNo, [Weight],
        ShipmentMode, OrganizationName, BranchName, CompanyAddress, OFRReportType, ApproveBy, CustomUser, [Status], PrintDateTime
    FROM MasterCTE
    WHERE rn = 1
    OPTION (RECOMPILE);

    -- Return 1st Result Set: Master Records
    SELECT * FROM #MasterRecords ORDER BY [Date] DESC, OFRNo DESC;

    -- PERF: lookups keyed as NVARCHAR so the join to OFR details (nvarchar) can hash/seek
    --       (varchar vs nvarchar implicit conversion caused millions of lookup reads)
    CREATE TABLE #Heads (ExpenseHeadId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY, ExpenseHead NVARCHAR(500), IsReceiptable NVARCHAR(100));
    INSERT #Heads SELECT ExpenseHeadID, ExpenseHead, IsReceiptable FROM CF_Def_ExpenseHead WITH (NOLOCK) WHERE ExpenseHeadID IS NOT NULL;
    CREATE TABLE #SvcTypes (ServiceTypeId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY, ServiceTypeName NVARCHAR(500));
    INSERT #SvcTypes SELECT ServiceTypeID, ServiceTypeName FROM Core_ServiceType WITH (NOLOCK) WHERE ServiceTypeID IS NOT NULL;

    -- Return 2nd Result Set: Detail Expense Records for the matched jobs
    SELECT
        det.TC,
        det.OFRNo,
        det.JobNo,
        det.ExpenseHeadId,
        COALESCE(head.ExpenseHead, det.ExpenseHeadId, 'Expense') AS ExpenseHead,
        ISNULL(det.EstimatedAmount, 0) AS RequisitionAmount,
        CASE
            WHEN m.[Status] IN ('Approved', 'Final') THEN ISNULL(det.ActualAmount, ISNULL(det.EstimatedAmount, 0))
            ELSE 0
        END AS ApprovalAmount,
        ISNULL(det.BillAdjustAmount, ISNULL(det.ActualAmount, ISNULL(det.EstimatedAmount, 0))) AS FinalAmount,
        CASE
            WHEN UPPER(LTRIM(RTRIM(COALESCE(head.IsReceiptable, '')))) IN ('Y', 'YES', '1', 'TRUE') THEN CAST(1 AS BIT)
            ELSE CAST(0 AS BIT)
        END AS IsReceiptable,
        det.ServiceTypeId,
        COALESCE(st.ServiceTypeName, 'Custom') AS ServiceTypeName,
        det.ExpenseHeadRemarks AS Remarks
    FROM CF_OperationalFundRequisitionDetails det WITH (NOLOCK)
    INNER JOIN #MasterRecords m ON det.JobNo = m.JobNo AND det.OFRNo = m.OFRNo
    LEFT JOIN #Heads head ON det.ExpenseHeadId = head.ExpenseHeadId
    LEFT JOIN #SvcTypes st ON det.ServiceTypeId = st.ServiceTypeId
    WHERE (NOT EXISTS (SELECT 1 FROM #SelectedServiceTypes)
           OR det.ServiceTypeId IN (SELECT ServiceTypeId FROM #SelectedServiceTypes)
           OR st.ServiceTypeName IN (SELECT ServiceTypeId FROM #SelectedServiceTypes))
    ORDER BY det.JobNo, det.TC
    OPTION (RECOMPILE);

    -- Cleanup
    DROP TABLE #MasterRecords;
    DROP TABLE #SelectedOfrs;
    DROP TABLE #SelectedJobs;
    DROP TABLE #SelectedCustomers;
    DROP TABLE #SelectedShipmentModes;
    DROP TABLE #SelectedBranches;
    DROP TABLE #SelectedServiceTypes;
END;

