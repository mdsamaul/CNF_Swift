-- =========================================================================
-- Stored Procedure & Performance Indexes for Documentation / Job Entry Dashboard & Reports
-- Feature: Documentation / Job Entry - Formosa (SepDocUpdate)
-- =========================================================================

-- 1. Index on Sep_DocumentInfo for rapid JobNo lookup and document counting
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Sep_DocumentInfo_JobNo_Cover' AND object_id = OBJECT_ID('dbo.Sep_DocumentInfo'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Sep_DocumentInfo_JobNo_Cover
    ON [dbo].[Sep_DocumentInfo] ([JobNo])
    INCLUDE ([DocCode], [DocumentName], [DocumentDiscription], [DocumentType], [Ldate]);
    PRINT 'Created index IX_Sep_DocumentInfo_JobNo_Cover on Sep_DocumentInfo.';
END
ELSE
BEGIN
    PRINT 'Index IX_Sep_DocumentInfo_JobNo_Cover already exists on Sep_DocumentInfo.';
END
GO

-- 2. Index on Sep_Documentation for fast search and KPI aggregation
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Sep_Documentation_Dashboard_Perf' AND object_id = OBJECT_ID('dbo.Sep_Documentation'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Sep_Documentation_Dashboard_Perf
    ON [dbo].[Sep_Documentation] ([Date], [CustomerID], [ExpenseTypeID])
    INCLUDE (
        [JobNo], [ShipmentStatus], [PortNameId], [DocReceivedDate], 
        [LCValue], [InvoiceValue], [BDTRate], [ETA], [ATA], [DateOfClearence]
    );
    PRINT 'Created index IX_Sep_Documentation_Dashboard_Perf on Sep_Documentation.';
END
ELSE
BEGIN
    PRINT 'Index IX_Sep_Documentation_Dashboard_Perf already exists on Sep_Documentation.';
END
GO

-- 3. Stored Procedure for Dashboard KPIs & Visual Distribution Panels
CREATE OR ALTER PROCEDURE [dbo].[sp_CF_SepDocumentation_DashboardKPIs]
    @FromDate DATETIME = NULL,
    @ToDate DATETIME = NULL,
    @CustomerID NVARCHAR(50) = NULL,
    @ExpenseTypeID NVARCHAR(50) = NULL,
    @Search NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Normalize inputs
    SET @CustomerID = NULLIF(LTRIM(RTRIM(@CustomerID)), '');
    SET @ExpenseTypeID = NULLIF(LTRIM(RTRIM(@ExpenseTypeID)), '');
    SET @Search = NULLIF(LTRIM(RTRIM(@Search)), '');

    -- Filtered Jobs CTE
    ;WITH FilteredJobs AS (
        SELECT 
            d.TC,
            d.JobNo,
            d.[Date] AS JobDate,
            d.CustomerID,
            c.CustomerName,
            d.ExpenseTypeID,
            et.ExpenseType AS ShipmentMode,
            d.PortNameId,
            p.PortName,
            d.DocReceivedDate,
            d.ShipmentStatus,
            d.LCValue,
            d.InvoiceValue,
            ISNULL(d.BDTRate, 1) AS BDTRate,
            d.ETA,
            d.ATA,
            d.DateOfClearence,
            (SELECT COUNT(1) FROM dbo.Sep_DocumentInfo doc WITH (NOLOCK) WHERE doc.JobNo = d.JobNo) AS DocCount
        FROM dbo.Sep_Documentation d WITH (NOLOCK)
        LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON d.CustomerID = c.CustomerID
        LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON d.ExpenseTypeID = et.ExpenseTypeID
        LEFT JOIN dbo.Sales_Def_PortName p WITH (NOLOCK) ON d.PortNameId = p.PortNameId
        WHERE 
            (@FromDate IS NULL OR d.[Date] >= @FromDate)
            AND (@ToDate IS NULL OR d.[Date] < DATEADD(DAY, 1, @ToDate))
            AND (@CustomerID IS NULL OR d.CustomerID = @CustomerID)
            AND (@ExpenseTypeID IS NULL OR d.ExpenseTypeID = @ExpenseTypeID)
            AND (
                @Search IS NULL OR 
                d.JobNo LIKE '%' + @Search + '%' OR 
                c.CustomerName LIKE '%' + @Search + '%' OR 
                et.ExpenseType LIKE '%' + @Search + '%' OR 
                d.InvoiceNo LIKE '%' + @Search + '%' OR 
                d.LCNo LIKE '%' + @Search + '%' OR 
                d.ContainerNo LIKE '%' + @Search + '%' OR 
                d.BLNo LIKE '%' + @Search + '%'
            )
    )
    -- Result Set 1: High Level KPI Metrics
    SELECT 
        COUNT(1) AS TotalJobs,
        SUM(CASE WHEN ShipmentStatus IS NULL OR ShipmentStatus = '' OR ShipmentStatus LIKE '%Pending%' THEN 1 ELSE 0 END) AS PendingJobs,
        SUM(CASE WHEN ShipmentStatus LIKE '%Transit%' THEN 1 ELSE 0 END) AS InTransitJobs,
        SUM(CASE WHEN ShipmentStatus LIKE '%Clearance%' OR ShipmentStatus LIKE '%Customs%' THEN 1 ELSE 0 END) AS ClearanceJobs,
        SUM(CASE WHEN ShipmentStatus LIKE '%Deliver%' THEN 1 ELSE 0 END) AS DeliveredJobs,
        SUM(CASE WHEN DocCount = 0 THEN 1 ELSE 0 END) AS DocsPendingJobs,
        SUM(CASE WHEN ETA >= CAST(GETDATE() AS DATE) AND ETA < DATEADD(DAY, 8, CAST(GETDATE() AS DATE)) THEN 1 ELSE 0 END) AS ArrivalsNext7Days,
        ISNULL(AVG(CASE WHEN DocReceivedDate IS NOT NULL AND (DateOfClearence IS NOT NULL OR ATA IS NOT NULL) 
                   THEN CAST(DATEDIFF(DAY, DocReceivedDate, ISNULL(DateOfClearence, ATA)) AS FLOAT) 
                   ELSE NULL END), 0) AS AvgClearanceDays,
        CASE WHEN COUNT(1) > 0 THEN 
            ROUND((CAST(SUM(CASE WHEN ShipmentStatus LIKE '%Deliver%' AND (ATA IS NULL OR ETA IS NULL OR ATA <= ETA) THEN 1 ELSE 0 END) AS FLOAT) / 
                   NULLIF(SUM(CASE WHEN ShipmentStatus LIKE '%Deliver%' THEN 1 ELSE 0 END), 0)) * 100, 1) 
            ELSE 0 END AS OnTimeDeliveryRate,
        SUM(ISNULL(InvoiceValue * BDTRate, ISNULL(LCValue * BDTRate, 0))) AS TotalInvoiceValueBDT
    FROM FilteredJobs;

    -- Result Set 2: Shipment Mode Distribution
    ;WITH FilteredJobs AS (
        SELECT 
            ISNULL(et.ExpenseType, 'Other / Unassigned') AS ShipmentMode,
            ISNULL(d.InvoiceValue * ISNULL(d.BDTRate, 1), ISNULL(d.LCValue * ISNULL(d.BDTRate, 1), 0)) AS BdtValue
        FROM dbo.Sep_Documentation d WITH (NOLOCK)
        LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON d.ExpenseTypeID = et.ExpenseTypeID
        LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON d.CustomerID = c.CustomerID
        WHERE 
            (@FromDate IS NULL OR d.[Date] >= @FromDate)
            AND (@ToDate IS NULL OR d.[Date] < DATEADD(DAY, 1, @ToDate))
            AND (@CustomerID IS NULL OR d.CustomerID = @CustomerID)
            AND (@ExpenseTypeID IS NULL OR d.ExpenseTypeID = @ExpenseTypeID)
            AND (
                @Search IS NULL OR 
                d.JobNo LIKE '%' + @Search + '%' OR 
                c.CustomerName LIKE '%' + @Search + '%' OR 
                et.ExpenseType LIKE '%' + @Search + '%'
            )
    )
    SELECT 
        ShipmentMode,
        COUNT(1) AS JobCount,
        SUM(BdtValue) AS TotalBdtValue,
        ROUND((CAST(COUNT(1) AS FLOAT) / (SELECT NULLIF(COUNT(1), 0) FROM FilteredJobs)) * 100, 1) AS Percentage
    FROM FilteredJobs
    GROUP BY ShipmentMode
    ORDER BY COUNT(1) DESC;

    -- Result Set 3: Status Breakdown
    ;WITH FilteredJobs AS (
        SELECT 
            CASE 
                WHEN ShipmentStatus IS NULL OR ShipmentStatus = '' OR ShipmentStatus LIKE '%Pending%' THEN 'Pending'
                WHEN ShipmentStatus LIKE '%Transit%' THEN 'In Transit'
                WHEN ShipmentStatus LIKE '%Clearance%' OR ShipmentStatus LIKE '%Customs%' THEN 'Customs Clearance'
                WHEN ShipmentStatus LIKE '%Deliver%' THEN 'Delivered'
                ELSE ShipmentStatus
            END AS NormalizedStatus
        FROM dbo.Sep_Documentation d WITH (NOLOCK)
        LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON d.ExpenseTypeID = et.ExpenseTypeID
        LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON d.CustomerID = c.CustomerID
        WHERE 
            (@FromDate IS NULL OR d.[Date] >= @FromDate)
            AND (@ToDate IS NULL OR d.[Date] < DATEADD(DAY, 1, @ToDate))
            AND (@CustomerID IS NULL OR d.CustomerID = @CustomerID)
            AND (@ExpenseTypeID IS NULL OR d.ExpenseTypeID = @ExpenseTypeID)
            AND (
                @Search IS NULL OR 
                d.JobNo LIKE '%' + @Search + '%' OR 
                c.CustomerName LIKE '%' + @Search + '%' OR 
                et.ExpenseType LIKE '%' + @Search + '%'
            )
    )
    SELECT 
        NormalizedStatus AS StatusName,
        COUNT(1) AS JobCount,
        ROUND((CAST(COUNT(1) AS FLOAT) / (SELECT NULLIF(COUNT(1), 0) FROM FilteredJobs)) * 100, 1) AS Percentage
    FROM FilteredJobs
    GROUP BY NormalizedStatus
    ORDER BY COUNT(1) DESC;

    -- Result Set 4: Upcoming Arrivals (Next 7 days)
    SELECT TOP 10
        d.JobNo,
        ISNULL(c.CustomerName, 'Unknown Customer') AS CustomerName,
        ISNULL(et.ExpenseType, 'Standard') AS ShipmentMode,
        d.ETA,
        ISNULL(p.PortName, '') AS PortName,
        DATEDIFF(DAY, CAST(GETDATE() AS DATE), CAST(d.ETA AS DATE)) AS DaysLeft
    FROM dbo.Sep_Documentation d WITH (NOLOCK)
    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON d.CustomerID = c.CustomerID
    LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON d.ExpenseTypeID = et.ExpenseTypeID
    LEFT JOIN dbo.Sales_Def_PortName p WITH (NOLOCK) ON d.PortNameId = p.PortNameId
    WHERE 
        d.ETA IS NOT NULL 
        AND d.ETA >= CAST(GETDATE() AS DATE) 
        AND d.ETA < DATEADD(DAY, 8, CAST(GETDATE() AS DATE))
        AND (@CustomerID IS NULL OR d.CustomerID = @CustomerID)
        AND (@ExpenseTypeID IS NULL OR d.ExpenseTypeID = @ExpenseTypeID)
    ORDER BY d.ETA ASC;
END
GO
