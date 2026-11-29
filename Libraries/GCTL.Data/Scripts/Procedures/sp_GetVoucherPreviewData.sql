-- sp_GetVoucherPreviewData
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_GetVoucherPreviewData]
    @Ids NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;

    -- Convert comma-separated IDs into table
    DECLARE @IdTable TABLE (Id DECIMAL(18, 0));
    INSERT INTO @IdTable (Id)
    SELECT value FROM STRING_SPLIT(@Ids, ',');

    -- Select Query
    SELECT 
        c.CompanyName,
        c.Address1 AS CompanyAddress,
        v.VoucherNo,
        v.VoucherDate,
        v.Narration,
        vt.Description AS VoucherTypeName,  -- Added voucher type name
        d.AccCode,
        s.SubSubsidiaryLedgerName,
        d.DebitAmount,
        d.CreditAmount
    FROM Acc_VoucherEntry v
    INNER JOIN Core_Company c ON c.CompanyCode = v.CompanyCode
    INNER JOIN Acc_VoucherType vt ON vt.VoucherType_Code = v.VoucherType_Code -- Join VoucherType
    INNER JOIN Acc_VoucherEntryDetails d ON d.VoucherEntryAutoID = v.autoId
    LEFT JOIN Acc_SubSubsidiaryLedger s ON s.SubSusidiaryLedgerCodeNo = d.AccCode
    WHERE v.autoId IN (SELECT Id FROM @IdTable)
    ORDER BY v.VoucherNo, d.autoId;
END
GO
