USE [GCTL_ERP_DB_Copy];
GO

-- =========================================================================
-- PERFORMANCE OPTIMIZATION INDEXES FOR DOCUMENTATION / JOB ENTRY (Formosa)
-- Target Tables: Sep_Documentation, Sep_DocumentInfo
-- =========================================================================

-- 1. Sep_DocumentInfo: Index on JobNo for instant document count & pending checks
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Sep_DocumentInfo_JobNo' AND object_id = OBJECT_ID('dbo.Sep_DocumentInfo'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Sep_DocumentInfo_JobNo
    ON [dbo].[Sep_DocumentInfo] ([JobNo])
    INCLUDE ([DocCode], [DocumentName], [DocumentType]);
    PRINT 'Created index IX_Sep_DocumentInfo_JobNo on Sep_DocumentInfo.';
END
ELSE
BEGIN
    PRINT 'Index IX_Sep_DocumentInfo_JobNo already exists on Sep_DocumentInfo.';
END
GO

-- 2. Sep_Documentation: High-performance covering index for Grid Filtering & Sorting
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Sep_Documentation_Perf_Grid' AND object_id = OBJECT_ID('dbo.Sep_Documentation'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Sep_Documentation_Perf_Grid
    ON [dbo].[Sep_Documentation] ([Date] DESC, [TC] DESC)
    INCLUDE (
        [JobNo], [CustomerID], [ExpenseTypeID], [PortNameId], [ShipmentStatus], 
        [DocReceivedDate], [LCValue], [InvoiceValue], [BDTRate], [ETA], [ATA], [DateOfClearence]
    );
    PRINT 'Created index IX_Sep_Documentation_Perf_Grid on Sep_Documentation.';
END
ELSE
BEGIN
    PRINT 'Index IX_Sep_Documentation_Perf_Grid already exists on Sep_Documentation.';
END
GO

-- 3. Sep_Documentation: Covering index on TC DESC for default sorted pagination
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Sep_Documentation_TC_Desc' AND object_id = OBJECT_ID('dbo.Sep_Documentation'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Sep_Documentation_TC_Desc
    ON [dbo].[Sep_Documentation] ([TC] DESC)
    INCLUDE (
        [JobNo], [Date], [CustomerID], [ExpenseTypeID], [PortNameId], [ShipmentStatus], 
        [DocReceivedDate], [LCValue], [InvoiceValue], [BDTRate], [ETA], [ATA]
    );
    PRINT 'Created index IX_Sep_Documentation_TC_Desc on Sep_Documentation.';
END
ELSE
BEGIN
    PRINT 'Index IX_Sep_Documentation_TC_Desc already exists on Sep_Documentation.';
END
GO
