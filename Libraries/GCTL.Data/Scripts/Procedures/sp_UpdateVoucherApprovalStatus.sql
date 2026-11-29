-- sp_UpdateVoucherApprovalStatus
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_UpdateVoucherApprovalStatus]
    @VoucherNos     NVARCHAR(MAX), 
    @Status         NVARCHAR(50),  
    @ApprovedBy     NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE v
    SET 
        v.IsApproved = CASE WHEN @Status = 'Approved' THEN 'Y' ELSE 'Disapproved' END,
        v.ApprovedBy = @ApprovedBy,
        v.ApprovedDate = GETDATE(),
        v.ModifyDate = GETDATE()
    FROM [dbo].[Acc_VoucherEntry] v
    WHERE v.VoucherNo IN (SELECT TRIM(value) FROM STRING_SPLIT(@VoucherNos, ','));

    SELECT @@ROWCOUNT AS UpdatedCount;
END
GO
