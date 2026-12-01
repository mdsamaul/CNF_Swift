-- =========================================================================
-- Stored Procedure & Performance Indexes for Documentation / Job Entry Dashboard & Reports
-- Feature: Documentation / Job Entry - Swift (SepDocUpdate)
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
    @Search NVARCHAR(100) = NULL,
    @JobStatus NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Normalize inputs
    SET @CustomerID = NULLIF(LTRIM(RTRIM(@CustomerID)), '');
    SET @ExpenseTypeID = NULLIF(LTRIM(RTRIM(@ExpenseTypeID)), '');
    SET @Search = NULLIF(LTRIM(RTRIM(@Search)), '');
    SET @JobStatus = NULLIF(LTRIM(RTRIM(@JobStatus)), '');

    -- Materialize filtered jobs with normalized status once into #FilteredJobs
    SELECT 
        d.TC,
        d.JobNo,
        d.[Date] AS JobDate,
        d.CustomerID,
        ISNULL(c.CustomerName, 'Unknown Customer') AS CustomerName,
        d.ExpenseTypeID,
        ISNULL(et.ExpenseType, 'Other / Unassigned') AS ShipmentMode,
        d.PortNameId,
        ISNULL(p.PortName, '') AS PortName,
        d.DocReceivedDate,
        d.ShipmentStatus,
        d.LCValue,
        d.InvoiceValue,
        CASE WHEN d.BDTRate IS NOT NULL AND d.BDTRate > 0 THEN d.BDTRate ELSE 120 END AS BDTRate,
        COALESCE(d.ETACTGPORT, d.ETA) AS EffectiveETA,
        d.ETA,
        d.ATA,
        d.DateOfClearence,
        (SELECT COUNT(1) FROM dbo.Sep_DocumentInfo doc WITH (NOLOCK) WHERE doc.JobNo = d.JobNo) AS DocCount,
        CASE
            -- 1. Delivered
            WHEN LTRIM(RTRIM(ISNULL(d.ShipmentStatus, ''))) IN ('07', '12', 'DD', 'D')
                 OR d.ShipmentStatus LIKE '%Deliver%'
                 OR d.ShipmentStatus LIKE '%Deiver%'
                 OR d.ShipmentStatus LIKE '%Export done%'
                 OR d.ShipmentStatus LIKE '%Complete%'
                 OR d.ShipmentStatus LIKE '%Handover%'
                 OR d.ShipmentStatus LIKE '%Close%'
                 OR d.ShipmentStatus LIKE '%Shipment%'
                THEN 'Delivered'
            -- 2. In Transit (must be checked BEFORE Customs Clearance so NOT BERTH / NOT DISCHARGED don't match Berth/Discharged)
            WHEN LTRIM(RTRIM(ISNULL(d.ShipmentStatus, ''))) IN ('02', '03', '04')
                 OR d.ShipmentStatus LIKE '%Transit%'
                 OR d.ShipmentStatus LIKE '%Depart%'
                 OR d.ShipmentStatus LIKE '%Shipping%'
                 OR (
                     (d.ShipmentStatus LIKE '%NOT%' OR d.ShipmentStatus LIKE '%NOR%')
                     AND (
                         d.ShipmentStatus LIKE '%BERTH%'
                         OR d.ShipmentStatus LIKE '%EBRTH%'
                         OR d.ShipmentStatus LIKE '%BETRH%'
                         OR d.ShipmentStatus LIKE '%DISCHARG%'
                         OR d.ShipmentStatus LIKE '%DISACHRG%'
                         OR d.ShipmentStatus LIKE '%DISCAHRG%'
                     )
                 )
                 OR LTRIM(RTRIM(ISNULL(d.ShipmentStatus, ''))) LIKE 'ETA%'
                THEN 'In Transit'
            -- 3. Customs Clearance
            WHEN LTRIM(RTRIM(ISNULL(d.ShipmentStatus, ''))) IN ('05', '06', 'W')
                 OR d.ShipmentStatus LIKE '%Clearance%'
                 OR d.ShipmentStatus LIKE '%Custom%'
                 OR d.ShipmentStatus LIKE '%Unstuff%'
                 OR d.ShipmentStatus LIKE '%Unstuuf%'
                 OR d.ShipmentStatus LIKE '%Unstuf%'
                 OR d.ShipmentStatus LIKE '%Discharg%'
                 OR d.ShipmentStatus LIKE '%Dischag%'
                 OR d.ShipmentStatus LIKE '%Discarg%'
                 OR d.ShipmentStatus LIKE '%Diachrg%'
                 OR d.ShipmentStatus LIKE '%Assessment%'
                 OR d.ShipmentStatus LIKE '%Undertak%'
                 OR d.ShipmentStatus LIKE '%Undertal%'
                 OR d.ShipmentStatus LIKE '%Under taking%'
                 OR d.ShipmentStatus LIKE '%Vessel Berth%'
                 OR d.ShipmentStatus LIKE '%Moved to%'
                 OR d.ShipmentStatus LIKE '%Arrived%'
                THEN 'Customs Clearance'
            -- 4. Explicit Pending / Position Not Found
            WHEN LTRIM(RTRIM(ISNULL(d.ShipmentStatus, ''))) = '01'
                 OR d.ShipmentStatus LIKE '%Pending%'
                 OR d.ShipmentStatus LIKE '%Doc%'
                 OR d.ShipmentStatus LIKE '%Position%'
                 OR d.ShipmentStatus LIKE '%Postion%'
                 OR d.ShipmentStatus LIKE '%Psoition%'
                 OR d.ShipmentStatus LIKE '%Positon%'
                 OR d.ShipmentStatus LIKE '%Possition%'
                 OR d.ShipmentStatus LIKE '%Positrion%'
                 OR d.ShipmentStatus LIKE '%Poistion%'
                THEN 'Pending'
            -- 5. Fallback from operational milestone dates/fields when ShipmentStatus is blank/unrecognized
            WHEN d.DateOfClearence IS NOT NULL OR d.CargoHandoverDate IS NOT NULL
                THEN 'Delivered'
            WHEN NULLIF(LTRIM(RTRIM(ISNULL(d.BENo, ''))), '') IS NOT NULL OR d.Dischargedate IS NOT NULL OR d.ATA IS NOT NULL
                THEN 'Customs Clearance'
            WHEN d.ETA IS NOT NULL OR d.ETACTGPORT IS NOT NULL OR d.ETDDate IS NOT NULL
                THEN 'In Transit'
            ELSE 'Pending'
        END AS NormalizedStatus
    INTO #BaseJobs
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
            d.BillNo LIKE '%' + @Search + '%'
        );

    SELECT *
    INTO #FilteredJobs
    FROM #BaseJobs
    WHERE
        @JobStatus IS NULL
        OR (@JobStatus = 'DocsPending' AND DocCount = 0)
        OR (@JobStatus <> 'DocsPending' AND NormalizedStatus = @JobStatus);

    -- Result Set 1: High Level KPI Metrics
    SELECT 
        COUNT(1) AS TotalJobs,
        SUM(CASE WHEN NormalizedStatus = 'Pending' THEN 1 ELSE 0 END) AS PendingJobs,
        SUM(CASE WHEN NormalizedStatus = 'In Transit' THEN 1 ELSE 0 END) AS InTransitJobs,
        SUM(CASE WHEN NormalizedStatus = 'Customs Clearance' THEN 1 ELSE 0 END) AS ClearanceJobs,
        SUM(CASE WHEN NormalizedStatus = 'Delivered' THEN 1 ELSE 0 END) AS DeliveredJobs,
        SUM(CASE WHEN DocCount = 0 THEN 1 ELSE 0 END) AS DocsPendingJobs,
        SUM(CASE WHEN NormalizedStatus <> 'Delivered' AND EffectiveETA >= CAST(GETDATE() AS DATE) AND EffectiveETA < DATEADD(DAY, 8, CAST(GETDATE() AS DATE)) THEN 1 ELSE 0 END) AS ArrivalsNext7Days,
        ISNULL(ROUND(AVG(CASE WHEN DocReceivedDate IS NOT NULL AND (DateOfClearence IS NOT NULL OR ATA IS NOT NULL) 
                   THEN CAST(CASE WHEN DATEDIFF(DAY, DocReceivedDate, ISNULL(DateOfClearence, ATA)) < 0 THEN 0 ELSE DATEDIFF(DAY, DocReceivedDate, ISNULL(DateOfClearence, ATA)) END AS FLOAT) 
                   ELSE NULL END), 1), 0) AS AvgClearanceDays,
        CASE WHEN SUM(CASE WHEN NormalizedStatus = 'Delivered' THEN 1 ELSE 0 END) > 0 THEN 
            ROUND((CAST(SUM(CASE WHEN NormalizedStatus = 'Delivered' AND (ATA IS NULL OR EffectiveETA IS NULL OR ATA <= EffectiveETA) THEN 1 ELSE 0 END) AS FLOAT) / 
                   NULLIF(SUM(CASE WHEN NormalizedStatus = 'Delivered' THEN 1 ELSE 0 END), 0)) * 100, 1) 
            ELSE 100 END AS OnTimeDeliveryRate,
        ISNULL(SUM(ISNULL(InvoiceValue, ISNULL(LCValue, 0)) * BDTRate), 0) AS TotalInvoiceValueBDT
    FROM #FilteredJobs;

    -- Result Set 2: Shipment Mode Distribution
    DECLARE @TotalCount INT = (SELECT COUNT(1) FROM #FilteredJobs);

    SELECT 
        ShipmentMode,
        COUNT(1) AS JobCount,
        ISNULL(SUM(ISNULL(InvoiceValue, ISNULL(LCValue, 0)) * BDTRate), 0) AS TotalBdtValue,
        CASE WHEN @TotalCount > 0 THEN ROUND((CAST(COUNT(1) AS FLOAT) / @TotalCount) * 100, 1) ELSE 0 END AS Percentage
    FROM #FilteredJobs
    GROUP BY ShipmentMode
    ORDER BY COUNT(1) DESC;

    -- Result Set 3: Status Breakdown (always returns all 4 canonical statuses)
    SELECT 
        s.StatusName,
        ISNULL(f.JobCount, 0) AS JobCount,
        CASE WHEN @TotalCount > 0 THEN ROUND((CAST(ISNULL(f.JobCount, 0) AS FLOAT) / @TotalCount) * 100, 1) ELSE 0 END AS Percentage
    FROM (VALUES ('Pending', 1), ('In Transit', 2), ('Customs Clearance', 3), ('Delivered', 4)) AS s(StatusName, SortOrder)
    LEFT JOIN (
        SELECT NormalizedStatus, COUNT(1) AS JobCount
        FROM #FilteredJobs
        GROUP BY NormalizedStatus
    ) f ON s.StatusName = f.NormalizedStatus
    ORDER BY s.SortOrder;

    -- Result Set 4: Upcoming Arrivals (Next 7 days, excluding Delivered)
    SELECT TOP 10
        JobNo,
        CustomerName,
        ShipmentMode,
        EffectiveETA AS ETA,
        PortName,
        DATEDIFF(DAY, CAST(GETDATE() AS DATE), CAST(EffectiveETA AS DATE)) AS DaysLeft
    FROM #FilteredJobs
    WHERE 
        NormalizedStatus <> 'Delivered'
        AND EffectiveETA IS NOT NULL 
        AND EffectiveETA >= CAST(GETDATE() AS DATE) 
        AND EffectiveETA < DATEADD(DAY, 8, CAST(GETDATE() AS DATE))
    ORDER BY EffectiveETA ASC;

    DROP TABLE #FilteredJobs;
    DROP TABLE #BaseJobs;
END
GO
