-- sp_GetAllCustomerDeliveryInfo
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_GetAllCustomerDeliveryInfo]
AS
BEGIN
    SET NOCOUNT ON;

    -- Return one row per delivery
    SELECT 
        co.CompanyName,
        co.Address1 AS CompanyAddress,
        c.CustomerID,
        c.CustomerName,
        c.CustomerAddress,
        c.Phone AS CustomerPhone,
        c.Email AS CustomerEmail,
		c.FAX,
		c.URL,
		c.BIN,
        CASE WHEN c.CustomerType='1' THEN 'In House' ELSE 'General' END AS CustomerType,
        dl.DeliveryLocationCode,
        dl.LocationAddress AS DeliveryAddress,
        --dl.Phone AS DeliveryPhone,
        --dl.Email AS DeliveryEmail,
        -- All contact persons as JSON
        (
            SELECT 
                cp.ContactPersonName AS Name,
                cp.ContactPersonMobile AS Phone,
                cp.ContactPersonEmail AS Email,
                d.DesignationName AS Designation
            FROM STRING_SPLIT(ISNULL(dl.ContactPerson,''), ',') s
            JOIN Sales_ContactPerson cp ON cp.CPID = s.value
            LEFT JOIN HRM_Def_Designation d ON cp.DesignationCode = d.DesignationCode
            FOR JSON PATH
        ) AS ContactPersonsJson
    FROM Sales_Customer c
    LEFT JOIN Sales_DeliveryLocation dl ON c.CustomerID = dl.CustomerID
    CROSS JOIN Core_Company co
    ORDER BY c.CustomerID, dl.DeliveryLocationCode;
END
GO
