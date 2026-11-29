-- sp_GetCustomerReportsInfo
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_GetCustomerReportsInfo]
AS
BEGIN
    SET NOCOUNT ON;

    SELECT 
        C.CompanyName,
        C.Address1,
        Cust.CustomerID,
        Cust.CustomerName,
        Cust.CustomerAddress AS Address,
        Cust.Phone,
        Cust.FAX,
        Cust.Email,
        Cust.CustomerType,

    STRING_AGG(
    LTRIM(RTRIM(
        ISNULL(CP.ContactPersonName,'') 
        + CASE WHEN D.DesignationName IS NOT NULL THEN ' , ' + D.DesignationName ELSE '' END
        + CASE WHEN CP.ContactPersonMobile IS NOT NULL AND CP.ContactPersonMobile <> '' THEN ' , ' + CP.ContactPersonMobile ELSE '' END
        + CASE WHEN CP.ContactPersonEmail IS NOT NULL AND CP.ContactPersonEmail <> '' THEN ' , ' + CP.ContactPersonEmail ELSE '' END
    )), CHAR(10)
) AS ContactPersonDetails


    FROM Sales_Customer Cust
    CROSS JOIN Core_Company C
    CROSS APPLY STRING_SPLIT(Cust.ContactPerson, ',') AS cps
    LEFT JOIN Sales_ContactPerson CP 
        ON cps.value = CP.CPID
    LEFT JOIN HRM_Def_Designation D 
        ON CP.DesignationCode = D.DesignationCode
    GROUP BY 
        C.CompanyName,
        C.Address1,
        Cust.CustomerID,
        Cust.CustomerName,
        Cust.CustomerAddress,
        Cust.Phone,
        Cust.FAX,
        Cust.Email,
        Cust.CustomerType;
END;
GO
