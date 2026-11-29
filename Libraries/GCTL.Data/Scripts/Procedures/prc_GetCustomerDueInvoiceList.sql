-- prc_GetCustomerDueInvoiceList
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[prc_GetCustomerDueInvoiceList]
    @CustomerId NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    ;WITH PaymentAgg AS (
        SELECT InvoiceNo, SUM(Amount) AS Received
        FROM PaymentReceiveDetails WITH (NOLOCK)
        GROUP BY InvoiceNo
    )
    SELECT 
        b.CustomerID,
        '' AS CustomerAddress,
        b.BillNo,
        CONVERT(VARCHAR(10), b.BillDate, 103) AS BillDate,
        b.BillAmount,
        ISNULL(p.Received, 0) AS Received,
        (b.BillAmount - ISNULL(p.Received, 0)) AS Due,
        0.00 AS TotalDue
    FROM CF_BillEntry b WITH (NOLOCK)
    LEFT OUTER JOIN PaymentAgg p ON b.BillNo = p.InvoiceNo
    WHERE b.CustomerID = @CustomerId
      AND (b.BillAmount - ISNULL(p.Received, 0)) > 0
    ORDER BY b.BillDate ASC, b.TC ASC;
END
GO
