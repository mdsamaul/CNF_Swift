-- sp_ActualAssessmentReport
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_ActualAssessmentReport]
    @DateFrom DATETIME = NULL,
    @DateTo DATETIME = NULL,
    @ModeOfShipment NVARCHAR(MAX) = NULL,
    @TypeOfDoc NVARCHAR(MAX) = NULL,
    @CustomerId NVARCHAR(MAX) = NULL,
    @ImporterName NVARCHAR(MAX) = NULL,
    @JobNo NVARCHAR(MAX) = NULL,
    @SearchTerm NVARCHAR(100) = NULL,
    @SelectedTCs NVARCHAR(MAX) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 10,
    @SortColumn VARCHAR(50) = 'Date',
    @SortOrder VARCHAR(10) = 'DESC',
    @IsExport BIT = 0
AS
BEGIN
    SET NOCOUNT ON;

    SET @DateFrom = CASE WHEN @DateFrom IS NOT NULL THEN CAST(CAST(@DateFrom AS DATE) AS DATETIME) ELSE NULL END;
    SET @DateTo = CASE WHEN @DateTo IS NOT NULL THEN DATEADD(ms, -3, DATEADD(dd, 1, DATEDIFF(dd, 0, @DateTo))) ELSE NULL END;
    SET @ModeOfShipment = NULLIF(LTRIM(RTRIM(@ModeOfShipment)), '');
    SET @TypeOfDoc = NULLIF(LTRIM(RTRIM(@TypeOfDoc)), '');
    SET @CustomerId = NULLIF(LTRIM(RTRIM(@CustomerId)), '');
    SET @ImporterName = NULLIF(LTRIM(RTRIM(@ImporterName)), '');
    SET @JobNo = NULLIF(LTRIM(RTRIM(@JobNo)), '');
    SET @SearchTerm = NULLIF(LTRIM(RTRIM(@SearchTerm)), '');
    SET @SelectedTCs = NULLIF(LTRIM(RTRIM(@SelectedTCs)), '');

    IF @PageNumber IS NULL OR @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize IS NULL OR @PageSize < 1 SET @PageSize = 10;

    DECLARE @HasSelectedTCs BIT = CASE WHEN @SelectedTCs IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @HasCustomer BIT = CASE WHEN @CustomerId IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @HasMode BIT = CASE WHEN @ModeOfShipment IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @HasJob BIT = CASE WHEN @JobNo IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @HasImporter BIT = CASE WHEN @ImporterName IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @HasSearch BIT = CASE WHEN @SearchTerm IS NOT NULL THEN 1 ELSE 0 END;
    DECLARE @HasTypeDoc BIT = CASE WHEN @TypeOfDoc IS NOT NULL THEN 1 ELSE 0 END;

    DECLARE @SelectedTCList TABLE (TC NUMERIC(18,0) PRIMARY KEY);
    IF @HasSelectedTCs = 1
        INSERT INTO @SelectedTCList (TC)
        SELECT DISTINCT TRY_CAST(LTRIM(RTRIM(value)) AS NUMERIC(18,0))
        FROM STRING_SPLIT(@SelectedTCs, ',')
        WHERE TRY_CAST(LTRIM(RTRIM(value)) AS NUMERIC(18,0)) IS NOT NULL;

    DECLARE @CustomerList TABLE (ID NVARCHAR(50) PRIMARY KEY);
    IF @HasCustomer = 1
        INSERT INTO @CustomerList (ID)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@CustomerId, ',')
        WHERE LTRIM(RTRIM(value)) <> '';

    DECLARE @ExpenseTypeList TABLE (ID NVARCHAR(50) PRIMARY KEY);
    IF @HasMode = 1
        INSERT INTO @ExpenseTypeList (ID)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@ModeOfShipment, ',')
        WHERE LTRIM(RTRIM(value)) <> '';

    DECLARE @JobList TABLE (Job NVARCHAR(100) PRIMARY KEY);
    IF @HasJob = 1
        INSERT INTO @JobList (Job)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@JobNo, ',')
        WHERE LTRIM(RTRIM(value)) <> '';

    CREATE TABLE #F (
        TC NUMERIC(18,0) NOT NULL,
        [Date] DATETIME NULL,
        InvoiceValue DECIMAL(28,6) NOT NULL,
        AssessableRate DECIMAL(28,6) NOT NULL,
        AssessableValue DECIMAL(28,6) NOT NULL
    );

    CREATE CLUSTERED INDEX IX_F_Date_TC ON #F ([Date] DESC, TC DESC);

    INSERT INTO #F (TC, [Date], InvoiceValue, AssessableRate, AssessableValue)
    SELECT
        d.TC,
        d.[Date],
        CAST(ISNULL(be.InvoiceValue, 0) AS DECIMAL(28,6)),
        CAST(ISNULL(be.AssessableRate, 0) AS DECIMAL(28,6)),
        CAST(ISNULL(be.InvoiceValue, 0) * ISNULL(be.AssessableRate, 0) AS DECIMAL(28,6))
    FROM dbo.Sep_Documentation d WITH (NOLOCK)
    LEFT JOIN @SelectedTCList s ON d.TC = s.TC
    LEFT JOIN @CustomerList cust ON d.CustomerID = cust.ID
    LEFT JOIN @ExpenseTypeList expT ON d.ExpenseTypeID = expT.ID
    LEFT JOIN @JobList j ON d.JobNo = j.Job
    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON d.CustomerID = c.CustomerID
    LEFT JOIN dbo.Core_ImporterInformation imp1 WITH (NOLOCK) ON d.ImporterID = imp1.ImporterID
    LEFT JOIN dbo.Sales_Def_ImporterInfo imp2 WITH (NOLOCK) ON d.ImporterID = imp2.ImporterID
    LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON d.ExpenseTypeID = et.ExpenseTypeID
    OUTER APPLY (
        SELECT TOP (1) b.InvoiceValue, b.AssessableRate
        FROM dbo.CF_BillEntry b WITH (NOLOCK)
        WHERE b.JobNo = d.JobNo
          AND b.AssessableRate <> 0
        ORDER BY b.BillDate DESC, b.TC DESC
    ) be
    WHERE
        (@HasSelectedTCs = 0 OR s.TC IS NOT NULL)
        AND (@HasSelectedTCs = 1 OR (
            (@DateFrom IS NULL OR d.[Date] >= @DateFrom)
            AND (@DateTo IS NULL OR d.[Date] <= @DateTo)
            AND (@HasCustomer = 0 OR cust.ID IS NOT NULL)
            AND (@HasMode = 0 OR expT.ID IS NOT NULL)
            AND (@HasJob = 0 OR j.Job IS NOT NULL)
        ))
        AND (@HasImporter = 0 OR imp1.ImporterName LIKE '%' + @ImporterName + '%' OR imp2.Name LIKE '%' + @ImporterName + '%')
        AND (@HasTypeDoc = 0 OR (
            (@TypeOfDoc = 'Export' AND et.ExpenseType LIKE '%Export%') OR
            (@TypeOfDoc = 'Import' AND (et.ExpenseType LIKE '%Import%' OR ISNULL(et.ExpenseType, '') NOT LIKE '%Export%'))
        ))
        AND (@HasSearch = 0 OR (
            d.JobNo LIKE '%' + @SearchTerm + '%' OR
            c.CustomerName LIKE '%' + @SearchTerm + '%' OR
            imp1.ImporterName LIKE '%' + @SearchTerm + '%' OR
            d.InvoiceNo LIKE '%' + @SearchTerm + '%' OR
            d.AssessmentNo LIKE '%' + @SearchTerm + '%'
        ))
    OPTION (RECOMPILE);

    SELECT
        COUNT(1) AS TotalRecords,
        ISNULL(SUM(f.InvoiceValue), 0) AS TotalInvoiceUSD,
        ISNULL(SUM(ROUND(f.AssessableValue, 2)), 0) AS TotalAssessmentBDT
    FROM #F f;

    DECLARE @Offset INT = CASE WHEN @IsExport = 1 THEN 0 ELSE (@PageNumber - 1) * @PageSize END;
    DECLARE @Fetch INT = CASE WHEN @IsExport = 1 THEN 2147483647 ELSE @PageSize END;

    SELECT
        d.TC,
        d.[Date],
        d.JobNo,
        ISNULL(c.CustomerName, ISNULL(d.CustomerID, '')) AS CustomerName,
        COALESCE(imp1.ImporterName, imp2.Name, d.ImporterID, '') AS ImporterName,
        ISNULL(et.ExpenseType, '') AS ModeOfShipment,
        CASE WHEN et.ExpenseType LIKE '%Export%' THEN 'Export' ELSE 'Import' END AS TypeOfDoc,
        ISNULL(d.InvoiceNo, '') AS InvoiceNo,
        f.InvoiceValue AS InvoiceValueUSD,          -- CF_BillEntry.InvoiceValue
        d.BLDate,
        ISNULL(d.AssessmentNo, '') AS AssessmentNo,
        f.AssessableRate AS AssessableRateBDT,      -- CF_BillEntry.AssessableRate
        ROUND(f.AssessableValue, 2) AS AssessableValueBDT   -- InvoiceValue * AssessableRate
    FROM #F f
    INNER JOIN dbo.Sep_Documentation d WITH (NOLOCK) ON d.TC = f.TC
    LEFT JOIN dbo.Sales_Customer c WITH (NOLOCK) ON d.CustomerID = c.CustomerID
    LEFT JOIN dbo.Core_ImporterInformation imp1 WITH (NOLOCK) ON d.ImporterID = imp1.ImporterID
    LEFT JOIN dbo.Sales_Def_ImporterInfo imp2 WITH (NOLOCK) ON d.ImporterID = imp2.ImporterID
    LEFT JOIN dbo.CF_Def_ExpenseType et WITH (NOLOCK) ON d.ExpenseTypeID = et.ExpenseTypeID
    ORDER BY f.[Date] DESC, f.TC DESC
    OFFSET @Offset ROWS
    FETCH NEXT @Fetch ROWS ONLY
    OPTION (RECOMPILE);

    DROP TABLE #F;
END
GO
