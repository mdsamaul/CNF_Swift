-- Proc_CustomerListForPaymentReceive
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[Proc_CustomerListForPaymentReceive]
AS
BEGIN
    SET NOCOUNT ON;

    ;WITH BillAgg AS (
        SELECT CustomerID, SUM(BillAmount) AS TotalBill
        FROM CF_BillEntry WITH (NOLOCK)
        GROUP BY CustomerID
    ),
    ReceivedAgg AS (
        SELECT CustomerID, SUM(Amount) AS TotalReceived
        FROM PaymentReceive WITH (NOLOCK)
        GROUP BY CustomerID
    ),
    LastBill AS (
        SELECT CustomerID, BillAmount, BillDate,
               ROW_NUMBER() OVER (PARTITION BY CustomerID ORDER BY BillDate DESC, TC DESC) AS rn
        FROM CF_BillEntry WITH (NOLOCK)
    ),
    LastPayment AS (
        SELECT CustomerID, Amount, PaymentReceiveDate,
               ROW_NUMBER() OVER (PARTITION BY CustomerID ORDER BY PaymentReceiveDate DESC, AutoID DESC) AS rn
        FROM PaymentReceive WITH (NOLOCK)
    )
    SELECT
        c.CustomerID,
        c.CustomerName,
        c.CustomerAddress,
        ISNULL(bil.TotalBill, 0) AS TotalSales,
        ISNULL(bil.TotalBill, 0) - ISNULL(recv.TotalReceived, 0) AS Due,
        lb.BillAmount AS LastSalesAmount,
        CONVERT(VARCHAR(10), lb.BillDate, 103) AS LastSalesDate,
        lp.Amount AS LastPaymentAmount,
        CONVERT(VARCHAR(10), lp.PaymentReceiveDate, 103) AS LastPaymentDate
    FROM Sales_Customer c WITH (NOLOCK)
    LEFT OUTER JOIN BillAgg bil ON c.CustomerID = bil.CustomerID
    LEFT OUTER JOIN ReceivedAgg recv ON c.CustomerID = recv.CustomerID
    LEFT OUTER JOIN LastBill lb ON c.CustomerID = lb.CustomerID AND lb.rn = 1
    LEFT OUTER JOIN LastPayment lp ON c.CustomerID = lp.CustomerID AND lp.rn = 1
    ORDER BY c.CustomerID;
END
GO
