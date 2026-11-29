-- GetLedgerTree
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

--ALTER   PROCEDURE [dbo].[GetLedgerTree]
CREATE OR ALTER PROCEDURE [dbo].[GetLedgerTree]
AS
BEGIN
    --Group Ledger
    SELECT 
        ControlLedgerCodeNo AS CodeNo,
        ControlLedgerName AS Name,
        NULL AS ParentCodeNo
    FROM Acc_ControlLedger

    UNION ALL

    --Control Ledger
    SELECT 
        SubControlLedgerCodeNo AS CodeNo,
        SubControlLedgerName AS Name,
        ControlLedgerCodeNo AS ParentCodeNo
    FROM Acc_SubControlLedger

    UNION ALL

    --Sub-Control Ledger
    SELECT 
        GeneralLedgerCodeNo AS CodeNo,
        GeneralLedgerName AS Name,
        SubControlLedgerCodeNo AS ParentCodeNo
    FROM Acc_GeneralLedger

    UNION ALL

    --Sub-sidiary Ledger
    SELECT 
        SusidiaryLedgerCodeNo AS CodeNo,
        SubsidiaryLedgerName AS Name,
        GeneralLedgerCodeNo AS ParentCodeNo
    FROM Acc_SubsidiaryLedger

    UNION ALL

    --General Ledger

	SELECT 
		S.SubSusidiaryLedgerCodeNo AS CodeNo,
			CASE 
				WHEN S.SubSubsidiaryLedgerName LIKE 'CUS%' 
				--THEN ISNULL(C.CustomerName, S.SubSubsidiaryLedgerName)
				  THEN CONCAT(ISNULL(C.CustomerName, S.SubSubsidiaryLedgerName), ' (', S.SubSubsidiaryLedgerName, ')')
			ELSE 
				S.SubSubsidiaryLedgerName
			END AS Name,
		S.SubsidiaryLedgerCodeNo AS ParentCodeNo
	FROM Acc_SubSubsidiaryLedger S
	LEFT JOIN Sales_Customer C ON S.SubSubsidiaryLedgerName = C.CustomerID


    --SELECT 
    --    SubSusidiaryLedgerCodeNo AS CodeNo,
    --    SubSubsidiaryLedgerName AS Name,
    --    SubsidiaryLedgerCodeNo AS ParentCodeNo
    --FROM Acc_SubSubsidiaryLedger 
END
GO
