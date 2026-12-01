-- prc_LoadGridPaymentReceived
-- Exported from database GCTL_ERP_DB_Swift_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[prc_LoadGridPaymentReceived]
    @FromDate DATETIME,
    @ToDate DATETIME
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @StartDate DATETIME = CAST(@FromDate AS DATE);
    DECLARE @EndDate DATETIME = DATEADD(DAY, 1, CAST(@ToDate AS DATE));

    ;WITH FilteredPR AS (
        SELECT
            p.AutoID,
            p.PaymentReceiveID,
            p.PaymentReceiveDate,
            p.CustomerID,
            p.PaymentTypeID,
            p.PaymentModeCode,
            p.Amount,
            p.BankFeeOnlineCharge,
            p.AgainstBillList,
            p.Receivedby,
            p.IsChequeVerified,
            p.AIT,
            p.AITChallanNo,
            p.AITInvoiceNo,
            p.AITChallanUpload
        FROM PaymentReceive p WITH (NOLOCK)
        WHERE p.PaymentReceiveDate >= @StartDate AND p.PaymentReceiveDate < @EndDate
    ),
    DetailsAgg AS (
        SELECT d.PaymentReceiveID, STRING_AGG(CAST(d.InvoiceNo AS NVARCHAR(MAX)), ', ') AS AggBillList
        FROM PaymentReceiveDetails d WITH (NOLOCK)
        INNER JOIN FilteredPR f ON d.PaymentReceiveID = f.PaymentReceiveID
        GROUP BY d.PaymentReceiveID
    ),
    ApprovedVouchers AS (
        SELECT DISTINCT CAST(v.Reference AS NVARCHAR(50)) AS RefId
        FROM Acc_VoucherEntry v WITH (NOLOCK)
        WHERE v.VoucherDate >= DATEADD(DAY, -7, @StartDate)
          AND v.VoucherDate < DATEADD(DAY, 7, @EndDate)
          AND ISNULL(v.IsActive, '1') <> '0'
          AND v.IsApproved IN ('Y', '1', 'True', 'Approved')
          AND v.Reference IS NOT NULL
          AND v.Reference <> ''
    )
    SELECT
        ISNULL(p.PaymentReceiveID, '') AS PaymentReceiveID,
        CONVERT(VARCHAR(10), p.PaymentReceiveDate, 103) AS PaymentReceiveDate,
        ISNULL(c.CustomerID, '') AS CustomerID,
        ISNULL(c.CustomerName, '') AS CustomerName,
        ISNULL(c.CustomerAddress, '') AS CustomerAddress,
        ISNULL(pt.PaymentType, '') AS PaymentType,
        'Mobile Apps' AS ReceiveVia,
        ISNULL(pm.PaymentModeName, '') AS PaymentModeName,
        ISNULL(p.Amount, 0.00) AS Amount,
        ISNULL(p.BankFeeOnlineCharge, 0.00) AS BankCharge,
        COALESCE(NULLIF(p.AgainstBillList, ''), da.AggBillList, '') AS BillList,
        ISNULL(NULLIF(LTRIM(RTRIM(CONCAT(emp.FirstName, ' ', ISNULL(emp.LastName, '')))), ''), ISNULL(p.Receivedby, '')) AS Receivedby,
        CASE
            WHEN UPPER(LTRIM(RTRIM(ISNULL(p.IsChequeVerified, '')))) IN ('Y', '1', 'TRUE', 'APPROVED')
                 OR av.RefId IS NOT NULL
            THEN 'Approved'
            ELSE 'Pending'
        END AS [Status],
        ISNULL(p.AIT, 0.00) AS AIT,
        ISNULL(p.AITChallanNo, '') AS AITChallanNo,
        ISNULL(p.AITInvoiceNo, '') AS AITInvoiceNo,
        ISNULL(p.AITChallanUpload, '') AS AITChallanUpload
    FROM FilteredPR p
    LEFT OUTER JOIN Sales_Customer c WITH (NOLOCK) ON p.CustomerID = c.CustomerID
    LEFT OUTER JOIN Sales_Def_PaymentType pt WITH (NOLOCK) ON p.PaymentTypeID = pt.PaymentTypeID
    LEFT OUTER JOIN Sales_Def_PaymentMode pm WITH (NOLOCK) ON p.PaymentModeCode = pm.PaymentModeID
    LEFT OUTER JOIN HRM_Employee emp WITH (NOLOCK) ON p.Receivedby = emp.EmployeeID
    LEFT OUTER JOIN DetailsAgg da ON p.PaymentReceiveID = da.PaymentReceiveID
    LEFT OUTER JOIN ApprovedVouchers av ON av.RefId = p.PaymentReceiveID
    ORDER BY p.PaymentReceiveDate DESC, p.AutoID DESC;
END
GO
