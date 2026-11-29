-- Rpt_Proc_JobwiseReconcileStatementLong
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- =========================================================================================
-- Stored Procedure: dbo.Rpt_Proc_JobwiseReconcileStatementActual
-- Description: Retrieves Job Number Wise Reconcile Statement (Actual).
--              Pivots all actual expenses per expense head and computes Revenue, TotalExpense, and Profit.
--              Fully aligned with C&F Management Dashboard (SP_Dashboard_JobReconcile).
-- =========================================================================================
CREATE OR ALTER PROCEDURE [dbo].[Rpt_Proc_JobwiseReconcileStatementLong]
    @ExpenseTypeID NVARCHAR(MAX) = '',
    @FromDate      DATETIME      = NULL,
    @ToDate        DATETIME      = NULL,
    @CustomerId    NVARCHAR(MAX) = '',
    @JobNo         NVARCHAR(MAX) = ''
AS
BEGIN
    SET NOCOUNT ON;

    IF @FromDate IS NULL SET @FromDate = DATEADD(MONTH, -3, CAST(GETDATE() AS DATE));
    IF @ToDate IS NULL SET @ToDate = CAST(GETDATE() AS DATE);

    -- 1. Parse Multi-Select / Comma-separated parameters into indexed temp tables
    CREATE TABLE #SelectedJobs (JobNo NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @JobNo IS NOT NULL AND LTRIM(RTRIM(@JobNo)) <> ''
    BEGIN
        INSERT INTO #SelectedJobs (JobNo)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@JobNo, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END;

    CREATE TABLE #SelectedCustomers (CustomerId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @CustomerId IS NOT NULL AND LTRIM(RTRIM(@CustomerId)) <> ''
    BEGIN
        INSERT INTO #SelectedCustomers (CustomerId)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@CustomerId, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END;

    CREATE TABLE #SelectedExpenseTypes (ExpenseTypeId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);
    IF @ExpenseTypeID IS NOT NULL AND LTRIM(RTRIM(@ExpenseTypeID)) <> ''
    BEGIN
        INSERT INTO #SelectedExpenseTypes (ExpenseTypeId)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@ExpenseTypeID, ',')
        WHERE LTRIM(RTRIM(value)) <> '';
    END;

    -- 2. Build distinct dynamic ExpenseHead column list
    DECLARE @cols NVARCHAR(MAX), 
            @colsIsNull NVARCHAR(MAX),
            @sql NVARCHAR(MAX);

    SELECT @cols = STUFF((
        SELECT DISTINCT ',' + QUOTENAME(E.ExpenseHead)
        FROM CF_OperationalFundRequisitionDetails D WITH (NOLOCK)
        INNER JOIN CF_BillEntry B WITH (NOLOCK) ON B.JobNo = D.JobNo
        INNER JOIN CF_Def_ExpenseHead E WITH (NOLOCK) ON D.ExpenseHeadID = E.ExpenseHeadID
        WHERE CAST(B.BillDate AS DATE) >= CAST(@FromDate AS DATE) 
          AND CAST(B.BillDate AS DATE) <= CAST(@ToDate AS DATE)
          AND (NOT EXISTS (SELECT 1 FROM #SelectedExpenseTypes) OR B.ExpenseTypeID IN (SELECT ExpenseTypeId FROM #SelectedExpenseTypes))
          AND (NOT EXISTS (SELECT 1 FROM #SelectedCustomers) OR B.CustomerID IN (SELECT CustomerId FROM #SelectedCustomers))
          AND (NOT EXISTS (SELECT 1 FROM #SelectedJobs) OR B.JobNo IN (SELECT JobNo FROM #SelectedJobs))
        ORDER BY ',' + QUOTENAME(E.ExpenseHead)   -- deterministic alphabetical column order
        FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)'), 1, 1, '');


    -- 3. Extract bills and line item expenses
    SELECT 
        B.BillNo,
        B.JobNo,
        B.CustomerID,
        COALESCE(NULLIF(s.CustomerName, ''), B.CustomerID, 'Unknown') AS CustomerName,
        ISNULL(B.BillAmount, 0) AS BillAmount,
        E.ExpenseHead,
        ISNULL(COALESCE(NULLIF(D.AdjustApprovalAmount, 0), NULLIF(D.BillAdjustAmount, 0), D.ActualAmount, 0), 0) AS HeadAmount
    INTO #TempBillTable
    FROM CF_BillEntry B WITH (NOLOCK)
    LEFT JOIN Sales_Customer s WITH (NOLOCK) ON B.CustomerID = s.CustomerID
    LEFT JOIN CF_OperationalFundRequisitionDetails D WITH (NOLOCK) ON B.JobNo = D.JobNo
    LEFT JOIN CF_Def_ExpenseHead E WITH (NOLOCK) ON D.ExpenseHeadID = E.ExpenseHeadID
    WHERE ISNULL(B.BillNo, '') <> '' 
      AND ISNULL(B.JobNo, '') <> '' 
      AND CAST(B.BillDate AS DATE) >= CAST(@FromDate AS DATE) 
      AND CAST(B.BillDate AS DATE) <= CAST(@ToDate AS DATE) 
      AND (NOT EXISTS (SELECT 1 FROM #SelectedExpenseTypes) OR B.ExpenseTypeID IN (SELECT ExpenseTypeId FROM #SelectedExpenseTypes))
      AND (NOT EXISTS (SELECT 1 FROM #SelectedCustomers) OR B.CustomerID IN (SELECT CustomerId FROM #SelectedCustomers))
      AND (NOT EXISTS (SELECT 1 FROM #SelectedJobs) OR B.JobNo IN (SELECT JobNo FROM #SelectedJobs));

    -- =====================================================================================
    -- LONG FORMAT OUTPUT (the C# service builds the wide pivot table; much faster than a
    -- several-hundred-column PIVOT on single-core SQL Express). Same data as the
    -- Rpt_Proc_JobwiseReconcileStatementActual pivot.
    -- =====================================================================================

    -- RS1: expense head columns, in the exact @cols order (= original pivot column order)
    CREATE TABLE #HeadIds (HeadId INT NOT NULL PRIMARY KEY, ExpenseHead NVARCHAR(200) COLLATE DATABASE_DEFAULT NOT NULL);
    IF @cols IS NOT NULL AND @cols <> ''
    BEGIN
        -- Parse the exact QUOTENAME'd column list from @cols ("[a],[b]]c],..."): same names, same order,
        -- same spelling/case/trailing spaces as the original PIVOT columns.
        DECLARE @p INT = 1, @n INT = LEN(@cols + 'x') - 1, @id INT = 0, @name NVARCHAR(4000), @ch NCHAR(1);
        WHILE @p <= @n
        BEGIN
            IF SUBSTRING(@cols, @p, 1) = '['
            BEGIN
                SET @p += 1; SET @name = N'';
                WHILE @p <= @n
                BEGIN
                    SET @ch = SUBSTRING(@cols, @p, 1);
                    IF @ch = ']'
                    BEGIN
                        IF SUBSTRING(@cols, @p + 1, 1) = ']' BEGIN SET @name += N']'; SET @p += 2; CONTINUE; END;
                        BREAK;
                    END;
                    SET @name += @ch; SET @p += 1;
                END;
                SET @id += 1;
                INSERT #HeadIds (HeadId, ExpenseHead) VALUES (@id, @name);
            END;
            SET @p += 1;
        END;
    END;

    SELECT HeadId, ExpenseHead FROM #HeadIds ORDER BY HeadId;

    -- Group id per pivot group (same grouping as the PIVOT: JobNo, CustomerName, BillAmount),
    -- numbered in BillAmount DESC order in one pass. SELECT INTO keeps #TempBillTable's column types.
    -- CustomerName is NVARCHAR(MAX) in #TempBillTable; sorting/aggregating MAX types is very slow, so a
    -- NVARCHAR(4000) copy is used (customer names are < 100 chars; only a >4000-char name would be cut).
    SELECT t.JobNo, CAST(t.CustomerName AS NVARCHAR(4000)) AS CustomerName, t.BillAmount, t.HeadAmount, hi.HeadId,
           CAST(DENSE_RANK() OVER (ORDER BY t.BillAmount DESC, t.JobNo, CAST(t.CustomerName AS NVARCHAR(4000))) AS INT) AS GroupId
    INTO #Cells
    FROM #TempBillTable t
    LEFT JOIN #HeadIds hi ON hi.ExpenseHead = CAST(t.ExpenseHead AS NVARCHAR(200))   -- varchar->nvarchar once; hash join avoids per-row nested loop
    OPTION (HASH JOIN);

    -- RS2: one row per group, in output row order
    SELECT GroupId, MAX(JobNo) AS JobNo, MAX(CustomerName) AS CustomerName, MAX(BillAmount) AS BillAmount
    FROM #Cells
    GROUP BY GroupId
    ORDER BY GroupId;

    -- RS3: cell amounts per (group, head) = SUM(HeadAmount), only for heads that are pivot columns
    SELECT GroupId, HeadId, SUM(HeadAmount) AS Amount
    FROM #Cells
    WHERE HeadId IS NOT NULL
    GROUP BY GroupId, HeadId;

    DROP TABLE #Cells;    DROP TABLE #HeadIds;
    DROP TABLE #TempBillTable;
    DROP TABLE #SelectedJobs;
    DROP TABLE #SelectedCustomers;
    DROP TABLE #SelectedExpenseTypes;
END;
GO
