-- =========================================================================
-- Normalize IsActive to 'Y' (active) / 'N' (archived) on all accounting tables
-- (matches the original database convention)
--   '1' / 'Yes' / 'True' / NULL / ''  -> 'Y'
--   '0' / 'No'  / 'False'             -> 'N'
--
-- Tables: Acc_GroupLedger, Acc_ControlLedger, Acc_SubControlLedger,
--         Acc_SubsidiaryLedger, Acc_GeneralLedger, Acc_VoucherEntry
--         (+ Acc_VoucherEntryDetails / Acc_VoucherInvoicePaymentReceived if they have IsActive)
--
-- Safe to run more than once. Nothing is committed automatically.
-- =========================================================================

SET NOCOUNT ON;

-- 1. PREVIEW: current values per table (check before running step 2)
SELECT 'Acc_GroupLedger'      AS TableName, IsActive, COUNT(*) AS Total FROM dbo.Acc_GroupLedger      GROUP BY IsActive
UNION ALL
SELECT 'Acc_ControlLedger',    IsActive, COUNT(*) FROM dbo.Acc_ControlLedger    GROUP BY IsActive
UNION ALL
SELECT 'Acc_SubControlLedger', IsActive, COUNT(*) FROM dbo.Acc_SubControlLedger GROUP BY IsActive
UNION ALL
SELECT 'Acc_SubsidiaryLedger', IsActive, COUNT(*) FROM dbo.Acc_SubsidiaryLedger GROUP BY IsActive
UNION ALL
SELECT 'Acc_GeneralLedger',    IsActive, COUNT(*) FROM dbo.Acc_GeneralLedger    GROUP BY IsActive
UNION ALL
SELECT 'Acc_VoucherEntry',     IsActive, COUNT(*) FROM dbo.Acc_VoucherEntry     GROUP BY IsActive
ORDER BY TableName, IsActive;

-- 2. UPDATE (inside one transaction)
BEGIN TRANSACTION;

UPDATE dbo.Acc_GroupLedger      SET IsActive = 'Y' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('', '1', 'y', 'Yes', 'True', 'true');
UPDATE dbo.Acc_GroupLedger      SET IsActive = 'N' WHERE LTRIM(RTRIM(IsActive)) IN ('0', 'n', 'No', 'False', 'false');

UPDATE dbo.Acc_ControlLedger    SET IsActive = 'Y' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('', '1', 'y', 'Yes', 'True', 'true');
UPDATE dbo.Acc_ControlLedger    SET IsActive = 'N' WHERE LTRIM(RTRIM(IsActive)) IN ('0', 'n', 'No', 'False', 'false');

UPDATE dbo.Acc_SubControlLedger SET IsActive = 'Y' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('', '1', 'y', 'Yes', 'True', 'true');
UPDATE dbo.Acc_SubControlLedger SET IsActive = 'N' WHERE LTRIM(RTRIM(IsActive)) IN ('0', 'n', 'No', 'False', 'false');

UPDATE dbo.Acc_SubsidiaryLedger SET IsActive = 'Y' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('', '1', 'y', 'Yes', 'True', 'true');
UPDATE dbo.Acc_SubsidiaryLedger SET IsActive = 'N' WHERE LTRIM(RTRIM(IsActive)) IN ('0', 'n', 'No', 'False', 'false');

UPDATE dbo.Acc_GeneralLedger    SET IsActive = 'Y' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('', '1', 'y', 'Yes', 'True', 'true');
UPDATE dbo.Acc_GeneralLedger    SET IsActive = 'N' WHERE LTRIM(RTRIM(IsActive)) IN ('0', 'n', 'No', 'False', 'false');

UPDATE dbo.Acc_VoucherEntry     SET IsActive = 'Y' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('', '1', 'y', 'Yes', 'True', 'true');
UPDATE dbo.Acc_VoucherEntry     SET IsActive = 'N' WHERE LTRIM(RTRIM(IsActive)) IN ('0', 'n', 'No', 'False', 'false');

IF COL_LENGTH('dbo.Acc_VoucherEntryDetails', 'IsActive') IS NOT NULL
    EXEC('UPDATE dbo.Acc_VoucherEntryDetails SET IsActive = ''Y'' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('''', ''1'', ''y'', ''Yes'', ''True'', ''true'');
          UPDATE dbo.Acc_VoucherEntryDetails SET IsActive = ''N'' WHERE LTRIM(RTRIM(IsActive)) IN (''0'', ''n'', ''No'', ''False'', ''false'');');

IF COL_LENGTH('dbo.Acc_VoucherInvoicePaymentReceived', 'IsActive') IS NOT NULL
    EXEC('UPDATE dbo.Acc_VoucherInvoicePaymentReceived SET IsActive = ''Y'' WHERE IsActive IS NULL OR LTRIM(RTRIM(IsActive)) IN ('''', ''1'', ''y'', ''Yes'', ''True'', ''true'');
          UPDATE dbo.Acc_VoucherInvoicePaymentReceived SET IsActive = ''N'' WHERE LTRIM(RTRIM(IsActive)) IN (''0'', ''n'', ''No'', ''False'', ''false'');');

-- 3. VERIFY: only 'Y' and 'N' should remain in every table
SELECT 'Acc_GroupLedger'      AS TableName, IsActive, COUNT(*) AS Total FROM dbo.Acc_GroupLedger      GROUP BY IsActive
UNION ALL
SELECT 'Acc_ControlLedger',    IsActive, COUNT(*) FROM dbo.Acc_ControlLedger    GROUP BY IsActive
UNION ALL
SELECT 'Acc_SubControlLedger', IsActive, COUNT(*) FROM dbo.Acc_SubControlLedger GROUP BY IsActive
UNION ALL
SELECT 'Acc_SubsidiaryLedger', IsActive, COUNT(*) FROM dbo.Acc_SubsidiaryLedger GROUP BY IsActive
UNION ALL
SELECT 'Acc_GeneralLedger',    IsActive, COUNT(*) FROM dbo.Acc_GeneralLedger    GROUP BY IsActive
UNION ALL
SELECT 'Acc_VoucherEntry',     IsActive, COUNT(*) FROM dbo.Acc_VoucherEntry     GROUP BY IsActive
ORDER BY TableName, IsActive;

-- If every table shows only 'Y' / 'N':   COMMIT TRANSACTION;
-- If anything looks wrong:               ROLLBACK TRANSACTION;
